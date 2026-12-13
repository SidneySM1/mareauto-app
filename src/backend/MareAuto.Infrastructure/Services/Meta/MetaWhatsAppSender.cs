using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Integrations;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Meta;

/// <summary>
/// <see cref="IWhatsAppSender"/> sobre a WhatsApp Cloud API oficial (PLANO §6 decisão 55 previu a
/// segunda implementação; INTEGRACOES §1-b). Convive com o <c>UazapiWhatsAppSender</c>: o roteador
/// por audiência manda CLIENTE para cá e EQUIPE/GRUPO para a uazapi, porque a Cloud API não envia
/// para grupo.
///
/// <para>
/// A diferença que organiza esta classe inteira: na uazapi qualquer texto vai a qualquer hora; na
/// Meta <b>toda mensagem que a oficina INICIA exige template aprovado</b>. Logo o caminho normal
/// do sistema aqui é <see cref="SendTemplateAsync"/> — <see cref="SendTextAsync"/> existe para a
/// janela de 24 h e para a mensagem avulsa do balcão.
/// </para>
///
/// <para>
/// Registro no DI (módulo de Integrações, junto do <c>AddHttpClient(MetaCloudClient.HttpClientName)</c>):
/// o roteador recebe as duas implementações de <see cref="IWhatsAppSender"/> e escolhe por
/// <see cref="Provedor"/> e <see cref="AtendeGrupo"/>.
/// </para>
///
/// <para>
/// O <c>tenantId</c> dos métodos vem da interface e NÃO escolhe credencial: o número oficial é da
/// plataforma e vive na <see cref="ConfiguracaoDaMeta"/> (ambiente). Quem é por oficina é a uazapi.
/// </para>
/// </summary>
public sealed class MetaWhatsAppSender : IWhatsAppSender
{
    /// <summary>Mesma validade do status da uazapi: o worker consulta antes de cada lote.</summary>
    public static readonly TimeSpan ValidadeDoStatus = TimeSpan.FromSeconds(60);

    private readonly MetaCloudClient _meta;
    private readonly IMemoryCache _cache;
    private readonly ILogger<MetaWhatsAppSender> _log;

    public MetaWhatsAppSender(MetaCloudClient meta, IMemoryCache cache, ILogger<MetaWhatsAppSender> log)
    {
        _meta = meta;
        _cache = cache;
        _log = log;
    }

    public string Provedor => IntegrationProviders.Meta;

    /// <summary>
    /// Falso, e não é limitação de implementação: a Cloud API <b>não tem</b> envio para grupo e não
    /// vai ter — a Meta não expõe grupo na API de negócios. É exatamente por isso que a uazapi
    /// continua no sistema (não é redundância: é o único provedor do canal de grupo).
    /// </summary>
    public bool AtendeGrupo => false;

    /// <summary>
    /// Texto LIVRE. Só é aceito DENTRO da janela de 24 h aberta por uma mensagem <b>do cliente</b>;
    /// fora dela a Meta recusa com <c>131047</c> e não há repetição que resolva — a mensagem tem de
    /// sair por template. Por isso o caminho normal do sistema é <see cref="SendTemplateAsync"/>, e
    /// este método serve a dois casos: resposta do balcão dentro da janela, e mensagem avulsa de
    /// uma conversa que o cliente começou.
    ///
    /// <para>
    /// Quem decide se a janela está aberta é o despachante (último <c>InboundMessage</c> do
    /// cliente), não este método: aqui não há como saber, e perguntar à Meta não é possível.
    /// </para>
    /// </summary>
    public Task<SendResult> SendTextAsync(Guid tenantId, string destination, string text, CancellationToken ct) =>
        ExecutarAsync(tenantId, destination, destino =>
            _meta.SendAsync(tenantId, MetaCloudClient.CorpoDeTexto(destino, text), ct));

    /// <summary>
    /// Envio por TEMPLATE aprovado — o único jeito de iniciar conversa na Meta.
    /// <paramref name="pedido"/>.<c>CorpoRenderizado</c> NÃO vai para a Meta (ela monta o texto a
    /// partir do template aprovado); ele continua valendo como o que foi dito ao cliente, para o
    /// histórico e para a tela de Mensagens.
    /// </summary>
    public Task<SendResult> SendTemplateAsync(Guid tenantId, string destination, PedidoDeTemplate pedido, CancellationToken ct)
    {
        var meta = TemplatesDaMeta.PorNomeDoTemplate(pedido.Nome);

        if (Impedimento(pedido, meta) is { } erro)
        {
            // Falha ANTES da rede, e definitiva: a Meta recusaria com 132xxx e nenhuma repetição
            // conserta template sem o anexo ou sem o sufixo do botão que ele exige.
            _log.LogWarning("Template {Template} não pode ser enviado: {Erro}", pedido.Nome, erro);
            // `problemaDeTemplate`: é do template, não da mensagem — o texto ainda pode sair pela
            // sessão. Quem decide é o `OutboxWorker`.
            return Task.FromResult(SendResult.Falha(null, erro, retryable: false, problemaDeTemplate: true));
        }

        if (meta is not null && meta.Parametros != pedido.Parametros.Count)
        {
            // Aviso, não bloqueio: o que vale é o template APROVADO na Meta, e o catálogo local pode
            // estar atrás dele. A Meta recusa com 132000 e o log já diz onde olhar.
            _log.LogWarning(
                "Template {Template} espera {Esperados} parâmetros e recebeu {Recebidos}. A Meta deve recusar com 132000.",
                pedido.Nome, meta.Parametros, pedido.Parametros.Count);
        }

        return ExecutarAsync(tenantId, destination, destino =>
            _meta.SendAsync(tenantId, MetaCloudClient.CorpoDeTemplate(destino, pedido, meta), ct));
    }

    public Task<SendResult> SendMediaAsync(Guid tenantId, string destination, MediaMessage media, CancellationToken ct) =>
        ExecutarAsync(tenantId, destination, destino =>
            _meta.SendAsync(tenantId, MetaCloudClient.CorpoDeMidia(destino, media), ct));

    /// <summary>
    /// Estado do número. Não existe "sessão" aqui (não há QR Code nem pareamento): se a Graph API
    /// responde pelo <c>phone_number_id</c>, o número está apto — <c>connected</c>. O que importa
    /// de verdade no card é a NOTA DE QUALIDADE, que vai no <c>Detail</c>: a Meta limita o número
    /// depois de ele ficar em vermelho, e esse é o único aviso que a oficina recebe antes.
    /// </summary>
    public async Task<WhatsAppStatus> GetStatusAsync(Guid tenantId, CancellationToken ct)
    {
        if (!_meta.IsConfigured(tenantId)) return WhatsAppStatus.NaoConfigurado;

        var chave = ChaveDoStatus(tenantId);
        if (_cache.TryGetValue<WhatsAppStatus>(chave, out var emCache) && emCache is not null) return emCache;

        WhatsAppStatus status;
        try
        {
            var numero = await _meta.GetNumberAsync(tenantId, ct);
            status = new WhatsAppStatus(true, "connected", numero.DisplayPhoneNumber, Detalhe(numero));
        }
        catch (MetaException ex)
        {
            // 401/403 é token: o número pode estar ótimo, mas o sistema não fala com ele — para a
            // oficina isso é "desconectado", e é o que o card precisa dizer.
            var estado = ex.StatusCode is 401 or 403 || ex.Codigo is 190 or 0 or 200 ? "disconnected" : "unknown";
            _log.LogWarning("Status da Meta indisponível para o tenant {TenantId}: {Erro}", tenantId, ex.Message);
            status = new WhatsAppStatus(true, estado, null, ex.Message);
        }

        _cache.Set(chave, status, ValidadeDoStatus);
        return status;
    }

    /// <summary>
    /// Lista VAZIA, sempre — e isso não é erro nem falta de implementação: a WhatsApp Cloud API não
    /// tem o conceito de grupo. Lançar exceção aqui faria a tela de Integrações e o
    /// <c>IntegrationHealthWorker</c> mostrarem falha onde existe só um fato do provedor. Quem
    /// precisa de grupo usa o <c>UazapiWhatsAppSender</c>, que é o provedor desse canal
    /// (<see cref="AtendeGrupo"/>).
    /// </summary>
    public Task<IReadOnlyList<WhatsAppGroup>> ListGroupsAsync(Guid tenantId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<WhatsAppGroup>>([]);

    /// <summary>Invalida o cache do status — botão "Atualizar" e depois do <c>PUT</c> de Integrações.</summary>
    public void InvalidarStatus(Guid tenantId) => _cache.Remove(ChaveDoStatus(tenantId));

    private static string ChaveDoStatus(Guid tenantId) => $"meta:status:{tenantId:N}";

    /// <summary>
    /// O que o card mostra: número verificado + nota de qualidade em português. A nota vem em
    /// inglês da Meta (<c>GREEN</c>…) e ninguém na oficina lê isso como "o número vai ser limitado".
    /// </summary>
    public static string Detalhe(MetaNumberInfo numero)
    {
        var qualidade = (numero.QualityRating ?? string.Empty).ToUpperInvariant() switch
        {
            "GREEN" => "qualidade alta",
            "YELLOW" => "qualidade média — já há reclamação de cliente; evite envio em massa",
            "RED" => "qualidade BAIXA — a Meta pode limitar o envio deste número a qualquer momento",
            _ => "qualidade ainda sem medição",
        };

        var nome = string.IsNullOrWhiteSpace(numero.VerifiedName) ? null : numero.VerifiedName!.Trim();
        var telefone = string.IsNullOrWhiteSpace(numero.DisplayPhoneNumber) ? null : numero.DisplayPhoneNumber!.Trim();

        var partes = new List<string>(3) { "Número oficial ativo" };
        if (telefone is not null) partes.Add(telefone);
        if (nome is not null) partes.Add(nome);
        partes.Add(qualidade);

        return string.Join(" · ", partes) + ".";
    }

    /// <summary>
    /// A recusa da Meta é DO TEMPLATE, e não da mensagem?
    ///
    /// <para>
    /// A família <c>132xxx</c> é toda de template: nome que não existe na conta (132001), ainda em
    /// aprovação, pausado por qualidade, ou parâmetro diferente do aprovado (132000/132012).
    /// Separar importa porque o remédio é outro: repetir não aprova template nenhum, mas o TEXTO
    /// ainda pode sair pela sessão (uazapi) — é o plano B do <c>OutboxWorker</c>.
    /// </para>
    ///
    /// <para>
    /// O que NÃO entra aqui, e é o ponto: 131047 (fora da janela de 24 h), 131026 (número sem
    /// WhatsApp), 190 (token), 131031 (conta bloqueada). Nenhum melhora trocando de provedor, e
    /// cair na sessão nesses casos seria insistir onde a resposta foi não.
    /// </para>
    ///
    /// <para>Público para ter teste: <c>MareAuto.Tests</c> não tem <c>InternalsVisibleTo</c>.</para>
    /// </summary>
    public static bool RecusaDeTemplate(int? codigoDaMeta) => codigoDaMeta is >= 132000 and <= 132999;

    /// <summary>
    /// O que torna o envio IMPOSSÍVEL antes de sair da máquina, em português. Só o que a Meta
    /// recusa com certeza: template com cabeçalho de mídia e nenhum arquivo, template com botão de
    /// URL e nenhum sufixo, e parâmetro vazio (a Meta não aceita valor vazio em <c>{{n}}</c>).
    /// </summary>
    private static string? Impedimento(PedidoDeTemplate pedido, TemplateDaMeta? meta)
    {
        if (string.IsNullOrWhiteSpace(pedido.Nome))
            return "Envio por template sem nome de template.";

        if (meta?.CabecalhoDeMidia is { } midia && pedido.Midia is null)
        {
            return midia == TemplatesDaMeta.MidiaDocumento
                ? $"O template {pedido.Nome} tem cabeçalho de documento: sem o PDF a Meta recusa a mensagem inteira."
                : $"O template {pedido.Nome} tem cabeçalho de imagem: sem a foto a Meta recusa a mensagem inteira.";
        }

        if (meta?.CabecalhoDeMidia is not null && pedido.Midia is { } arquivo && string.IsNullOrWhiteSpace(arquivo.Url))
            return $"O template {pedido.Nome} tem cabeçalho de mídia e o arquivo veio sem link.";

        if (meta?.TemBotaoUrl == true && string.IsNullOrWhiteSpace(pedido.ParametroDoBotao))
            return $"O template {pedido.Nome} tem botão de link e o token do endereço não veio.";

        for (var i = 0; i < pedido.Parametros.Count; i++)
        {
            if (string.IsNullOrWhiteSpace(MetaCloudClient.NormalizarParametro(pedido.Parametros[i])))
                return $"O parâmetro {{{{{i + 1}}}}} do template {pedido.Nome} está vazio, e a Meta não aceita parâmetro vazio.";
        }

        return null;
    }

    /// <summary>
    /// Caminho comum dos três envios: confere configuração, normaliza o destino e traduz
    /// <see cref="MetaException"/> em <see cref="SendResult"/> preservando o código da Meta.
    /// </summary>
    private async Task<SendResult> ExecutarAsync(
        Guid tenantId, string destination, Func<string, Task<MetaSendResponse>> envio)
    {
        // Plataforma, não oficina: a credencial vem do ambiente (ver ConfiguracaoDaMeta), então
        // "não configurado" aqui é problema de quem hospeda — e a oficina segue pela uazapi.
        if (!_meta.IsConfigured(tenantId))
            return SendResult.Falha(null, "WhatsApp oficial (Meta) não configurado neste servidor.", retryable: false);

        try
        {
            var destino = MetaCloudClient.NormalizarDestino(destination);
            var r = await envio(destino);
            return SendResult.Sucesso(r.MessageId, r.HttpStatus);
        }
        catch (MetaException ex)
        {
            return SendResult.Falha(ex.StatusCode, ex.Message, ex.Retryable, RecusaDeTemplate(ex.Codigo));
        }
    }
}
