using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Meta;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// Decide POR ONDE cada linha da fila sai, agora que existem dois provedores de WhatsApp
/// (<c>docs/meta-templates.md</c> §7.6). Não é substituição de um pelo outro, é roteamento por canal:
///
/// <list type="bullet">
///   <item><b>Cliente</b> → Cloud API da Meta, por TEMPLATE aprovado, quando a
///   <see cref="ConfiguracaoDaMeta"/> está preenchida no AMBIENTE (o número oficial é da
///   plataforma, não da oficina); senão, uazapi em texto livre. O sistema não pode parar de mandar
///   mensagem porque a Meta não foi configurada.</item>
///   <item><b>Grupo</b> → SEMPRE uazapi, porque a Cloud API não envia para grupo
///   (<see cref="IWhatsAppSender.AtendeGrupo"/> é falso nela). Sem uazapi atendendo, a mensagem é
///   suprimida com o motivo escrito — nunca tentada na Meta, que é erro garantido.</item>
///   <item><b>Equipe</b> → uazapi. São números de funcionário e não há template aprovado para eles;
///   o catálogo da Meta cobre só as 28 mensagens ao cliente.</item>
/// </list>
///
/// <para>
/// A escolha é por <see cref="IWhatsAppSender.Provedor"/> sobre <c>IEnumerable&lt;IWhatsAppSender&gt;</c>,
/// como <c>PlateLookupService</c> e <c>PaymentChargeService</c> já fazem com os provedores deles:
/// com duas implementações registradas, injetar uma só deixa de servir.
/// </para>
/// </summary>
public sealed class RoteadorDeWhatsApp
{
    /// <summary>
    /// Quem recebe. <c>OutboxChannel</c> diz só a FORMA (texto, mídia, e-mail), então a audiência sai
    /// de onde a linha foi gravada: JID de grupo no destino → grupo; <c>CustomerId</c> preenchido →
    /// cliente; o resto → equipe. É a mesma leitura que o <c>NotificationDispatcher</c> grava na
    /// chave de dedupe.
    /// </summary>
    public enum Audiencia
    {
        Cliente,
        Equipe,
        Grupo,
    }

    /// <summary>
    /// O caminho escolhido. <see cref="Enviador"/> nulo significa SUPRIMIR, e <see cref="Motivo"/>
    /// é a frase que a Fila mostra — ninguém descobre depois por que a mensagem não saiu.
    /// </summary>
    public sealed record Rota(IWhatsAppSender? Enviador, Audiencia Audiencia, string? NomeDoTemplate, string Motivo)
    {
        /// <summary>Envia com <c>SendTemplateAsync</c> e o nome aprovado (único jeito na Meta).</summary>
        public bool PorTemplate => Enviador is not null && NomeDoTemplate is not null;

        /// <summary>Não há por onde mandar: a linha nasce (ou morre) suprimida com o motivo.</summary>
        public bool Suprimir => Enviador is null;
    }

    private readonly IReadOnlyList<IWhatsAppSender> _enviadores;
    private readonly IIntegrationSettingsReader? _integracoes;
    private readonly ConfiguracaoDaMeta? _meta;
    private readonly ILogger<RoteadorDeWhatsApp> _log;

    /// <summary>
    /// <paramref name="integracoes"/> responde pela uazapi, que é por tenant (é no banco que está
    /// dito se a oficina ligou a sessão). <paramref name="meta"/> responde pela Cloud API, que é da
    /// plataforma e vem do ambiente. Os dois são opcionais: sem eles o roteador continua funcionando
    /// e manda tudo pela sessão, que é o caminho que não depende de template aprovado.
    /// </summary>
    public RoteadorDeWhatsApp(
        IEnumerable<IWhatsAppSender> enviadores,
        ILogger<RoteadorDeWhatsApp> log,
        IIntegrationSettingsReader? integracoes = null,
        ConfiguracaoDaMeta? meta = null)
    {
        _enviadores = enviadores as IReadOnlyList<IWhatsAppSender> ?? enviadores.ToList();
        _log = log;
        _integracoes = integracoes;
        _meta = meta;
    }

    /// <summary>Há algum provedor registrado (sem o módulo <c>integracoes</c> não há nenhum).</summary>
    public bool TemEnviador => _enviadores.Count > 0;

    /// <summary>
    /// <b>Existe algum canal capaz de falar com o CLIENTE?</b> É a pergunta do banner do Radar
    /// ("WhatsApp desconectado: o Match continua e a mensagem fica na fila de envio") e de qualquer
    /// tela que avise a oficina sobre o canal do cliente.
    ///
    /// <para>
    /// Não é a mesma pergunta que "a sessão está pareada". O Radar perguntava a sessão (pedia um
    /// <c>IWhatsAppSender</c> só, que por ordem de registro é a uazapi) e por isso o banner
    /// continuaria avisando "desconectado" numa plataforma com a Meta configurada e funcionando —
    /// mentindo para a oficina sobre o próprio sistema. Quem fala com o cliente é a Meta OU a
    /// sessão, e é essa a conta feita aqui, no mesmo lugar em que <see cref="Escolher"/> faz a dela.
    /// </para>
    ///
    /// <para>
    /// <b>Custo.</b> A Meta não é consultada: <see cref="ConfiguracaoDaMeta.Configurado"/> é leitura
    /// de ambiente, e <c>MetaWhatsAppSender.GetStatusAsync</c> bate na Graph API — uma chamada por
    /// requisição da fila do Radar seria rede no caminho de uma tela que a recepção abre o dia
    /// inteiro. Só a sessão é consultada, e o <c>UazapiWhatsAppSender</c> guarda o estado em cache
    /// por 60 s.
    /// </para>
    /// </summary>
    public async Task<bool> AtendeClienteAsync(Guid tenantId, CancellationToken ct)
    {
        if (MetaHabilitada() is not null) return true;

        if (Sessao() is not { } sessao) return false;

        var status = await sessao.GetStatusAsync(tenantId, ct);
        return status.Connected;
    }

    public static Audiencia AudienciaDe(OutboxMessage mensagem) =>
        AudienciaDe(mensagem.Destination, mensagem.CustomerId);

    public static Audiencia AudienciaDe(string destino, Guid? customerId) =>
        Telefone.EhGrupo(destino) ? Audiencia.Grupo
        : customerId is not null ? Audiencia.Cliente
        : Audiencia.Equipe;

    /// <summary>
    /// O enviador de SESSÃO (uazapi), quando há um ativo. Público para o <c>OutboxWorker</c> poder
    /// cair nele quando a Meta recusa o TEMPLATE: o roteador já desvia para cá antes de enviar
    /// (evento sem template, template sem parâmetro), e não fazia sentido a mesma mensagem morrer
    /// quando a recusa vem depois, da própria Meta.
    /// </summary>
    public IWhatsAppSender? EnviadorDeSessao() => Sessao();

    public Rota Escolher(OutboxMessage mensagem) =>
        Escolher(mensagem.TenantId, mensagem.Destination, mensagem.CustomerId, mensagem.EventKey, mensagem.TemplateParamsJson);

    /// <summary>
    /// A decisão. <paramref name="templateParamsJson"/> entra porque template sem parâmetro é envio
    /// recusado pela Meta: linha gravada antes desta migração (ou por um caminho que não passa pelo
    /// despachante) não tem os valores, e sai pela uazapi, onde o <c>Body</c> renderizado basta.
    /// </summary>
    public Rota Escolher(Guid tenantId, string destino, Guid? customerId, string eventKey, string? templateParamsJson)
    {
        var audiencia = AudienciaDe(destino, customerId);
        var sessao = Sessao();

        if (audiencia is Audiencia.Grupo)
        {
            if (sessao is null || !sessao.AtendeGrupo)
                return Suprimida(audiencia,
                    "O grupo da oficina só recebe pela uazapi, e nenhum provedor de sessão está ativo. " +
                    "A Cloud API da Meta não envia para grupo.");

            if (_integracoes is not null && !_integracoes.IsConfigured(tenantId, IntegrationProviders.Uazapi))
                return Suprimida(audiencia,
                    "A integração uazapi está desligada nesta oficina, e o grupo só sai por ela — " +
                    "a Cloud API da Meta não envia para grupo. Ligue a uazapi em Integrações › WhatsApp.");

            return new Rota(sessao, audiencia, null, "Grupo da oficina pela uazapi.");
        }

        if (audiencia is Audiencia.Cliente && MetaHabilitada() is { } meta)
        {
            var template = TemplatesDaMeta.PorEventKey(eventKey);
            if (template is null)
            {
                // Evento sem template aprovado NÃO pode sumir em silêncio. Cai na uazapi, que manda
                // texto livre e já mandava este evento antes da migração: o cliente recebe o aviso.
                // Suprimir aqui seria apagar a mensagem por causa de uma lacuna do catálogo, e um
                // aviso de OS pronta não pode depender de um ciclo de aprovação da Meta.
                _log.LogWarning(
                    "Evento {EventKey} não tem template aprovado na Meta: a mensagem ao cliente sai pela uazapi.",
                    eventKey);
            }
            else if (ParametrosDaMeta.Ler(templateParamsJson).Count == 0)
            {
                _log.LogWarning(
                    "Mensagem de {EventKey} sem TemplateParamsJson: sai pela uazapi, porque template sem parâmetro a Meta recusa.",
                    eventKey);
            }
            else
            {
                return new Rota(meta, audiencia, template.Nome, $"Cliente pela Meta, template {template.Nome}.");
            }
        }

        if (sessao is null)
            return Suprimida(audiencia,
                audiencia is Audiencia.Cliente
                    ? "Nenhum provedor de WhatsApp atende o cliente: a Meta não está configurada e não há sessão uazapi ativa."
                    : "Nenhum provedor de WhatsApp atende a equipe: o aviso da equipe sai pela uazapi, que não está ativa.");

        return new Rota(sessao, audiencia, null,
            audiencia is Audiencia.Cliente
                ? "Cliente pela uazapi (a Meta não está configurada ou o evento não tem template)."
                : "Equipe pela uazapi.");
    }

    /// <summary>
    /// O enviador da Meta, só quando a PLATAFORMA tem a Cloud API configurada — id do número e
    /// token no ambiente (<see cref="ConfiguracaoDaMeta.Configurado"/>). Não há consulta ao banco
    /// aqui: o número oficial não é da oficina, e não existe mais linha de integração <c>meta</c>
    /// para ligar ou desligar. Sem a configuração (ou sem ela injetada) a resposta é não, e na
    /// dúvida vale a uazapi, que manda texto livre e não depende de template aprovado.
    /// </summary>
    private IWhatsAppSender? MetaHabilitada()
    {
        if (_meta is null || !_meta.Configurado) return null;

        return _enviadores.FirstOrDefault(e =>
            string.Equals(e.Provedor, IntegrationProviders.Meta, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// O provedor de sessão: a uazapi pelo nome e, se um dia houver outra, qualquer um que atenda
    /// grupo — é o que caracteriza uma sessão de WhatsApp comum.
    /// </summary>
    private IWhatsAppSender? Sessao() =>
        _enviadores.FirstOrDefault(e => string.Equals(e.Provedor, IntegrationProviders.Uazapi, StringComparison.OrdinalIgnoreCase))
        ?? _enviadores.FirstOrDefault(e => e.AtendeGrupo);

    private static Rota Suprimida(Audiencia audiencia, string motivo) => new(null, audiencia, null, motivo);
}
