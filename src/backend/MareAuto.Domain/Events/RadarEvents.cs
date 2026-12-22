using System.Security.Cryptography;
using System.Text;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Events;

/// <summary>
/// Os quatro eventos que o módulo <c>radar</c> publica (NOTIFICACOES §3). O quinto evento do Match,
/// <c>service_order.contact_opened</c>, é do módulo <c>os</c> e sai de dentro de
/// <c>IServiceOrderService.CriarEmContatoAsync</c> — o Radar NÃO o publica, senão a fila receberia
/// duas notificações da mesma T01.
///
/// Errar uma letra na chave significa evento sem regra: o despachante loga um aviso e não manda
/// nada. Por isso as constantes, e por isso elas repetem exatamente as strings de
/// <c>MessagingSeedDefaults</c>.
/// </summary>
public static class RadarEventKeys
{
    /// <summary>Lote do dia gerado — in-app ao Gerente/Dono/Comercial, 1×/dia.</summary>
    public const string QueueReady = "radar.queue_ready";

    /// <summary>Match: SÓ o cliente recebe (WhatsApp, marketing, 1×/sugestão).</summary>
    public const string Matched = "radar.matched";

    /// <summary><c>RadarContactNoReplyHours</c> sem resposta — in-app à fila da OS.</summary>
    public const string NoReply = "radar.no_reply";

    /// <summary>3º "não se aplica" seguido no mesmo sinal — in-app ao Gerente/Dono, dedupe 30 dias por sinal.</summary>
    public const string RuleReview = "radar.rule_review";

    /// <summary>Entidade do Radar no <c>ActivityLog</c> e nos eventos.</summary>
    public const string EntidadeSugestao = nameof(RadarSuggestion);

    /// <summary>Entidade do lote (um por dia e por "gerar mais"), para o dedupe de <see cref="QueueReady"/>.</summary>
    public const string EntidadeLote = "RadarBatch";

    /// <summary>Entidade de uma REGRA de sinal, para o dedupe de 30 dias por sinal de <see cref="RuleReview"/>.</summary>
    public const string EntidadeRegra = "RadarRule";

    /// <summary>Deep link do sino para o deck (TELAS §3.11).</summary>
    public const string LinkDoDeck = "/radar";

    /// <summary>Deep link da revisão de intervalos (TELAS §3.29, aba Manutenção).</summary>
    public const string LinkDaRevisao = "/configuracoes?aba=manutencao";

    /// <summary>
    /// Guid ESTÁVEL para um código de sinal. O dedupe do despachante é por <c>(evento, entidade,
    /// entidadeId)</c> e exige Guid; o "3º não se aplica" precisa deduplicar por SINAL, que é texto.
    /// MD5 do código resolve: mesmo código → mesmo Guid, em qualquer processo e depois de reiniciar.
    /// Não é hash de segurança — é só um identificador determinístico.
    /// </summary>
    public static Guid IdDaRegra(string codigoDoSinal) =>
        new(MD5.HashData(Encoding.UTF8.GetBytes($"radar.rule:{codigoDoSinal}")));
}

/// <summary>
/// <c>radar.queue_ready</c>: o lote da madrugada terminou. In-app ao Gerente, Dono e Comercial, com
/// o total — é o aviso de "tem trabalho novo no deck". Dedupe 1×/dia, pela entidade do lote.
/// </summary>
public sealed record RadarQueueReadyEvent : DomainEvent
{
    public const string Key = RadarEventKeys.QueueReady;

    /// <param name="tenantId">Oficina.</param>
    /// <param name="batchId">Lote gerado — é a entidade do dedupe diário.</param>
    /// <param name="quantidade">Quantas sugestões entraram na fila.</param>
    /// <param name="criticas">Quantas são de faixa Crítica (o que a equipe deve ver primeiro).</param>
    public RadarQueueReadyEvent(Guid tenantId, Guid batchId, int quantidade, int criticas)
        : base(Key, tenantId, RadarEventKeys.EntidadeLote, batchId)
    {
        Variables = new Dictionary<string, object?>
        {
            ["resumo.qtdSugestoes"] = quantidade,
            ["resumo.criticas"] = criticas,
            [DomainEventKeys.Link] = RadarEventKeys.LinkDoDeck,
        };
    }
}

/// <summary>
/// <c>radar.matched</c>: a mensagem aprovada por uma PESSOA vai para o cliente (WhatsApp, marketing,
/// janela do cliente, 1×/sugestão).
///
/// O texto editado viaja em <c>radar.sugestao</c> e NÃO em <c>_texto</c>: o template padrão é
/// <c>"{{radar.sugestao}} Para não receber sugestões: {{link.optout}}"</c>, então o rodapé de
/// opt-out é anexado pelo despachante, com o token do cliente, fora do alcance de quem revisou o
/// texto. Com <c>_texto</c> a mensagem sairia sem o opt-out — e marketing sem saída é o caminho
/// mais curto para o número da oficina ser bloqueado.
/// </summary>
public sealed record RadarMatchedEvent : DomainEvent
{
    public const string Key = RadarEventKeys.Matched;

    /// <param name="tenantId">Oficina.</param>
    /// <param name="sugestaoId">Sugestão — entidade do dedupe (1×/sugestão).</param>
    /// <param name="customerId">Cliente que recebe.</param>
    /// <param name="mensagem">Texto aprovado na prévia, sem o rodapé de opt-out.</param>
    /// <param name="veiculo">Família + ano ("Civic 2008"), para o modelo do sino e do histórico.</param>
    /// <param name="osId">OS em <c>Contact</c> criada no mesmo Match.</param>
    /// <param name="osNumero">Número da OS.</param>
    /// <param name="atorId">Quem deu o Match.</param>
    /// <param name="linkDaOs">
    /// Link público de acompanhamento. Chegou em 15/12/2026, e o motivo é o mesmo que fez os
    /// avisos de OS ganharem botão: a mensagem sai do número da PLATAFORMA, não do da oficina.
    /// Quem responde ali não está falando com a oficina, e a oficina não fica sabendo.
    ///
    /// <para>
    /// No Radar isso pesa mais que nos outros. O único endereço que a mensagem levava era o de
    /// OPT-OUT — ou seja, o cliente tinha caminho para sair e nenhum para dizer "quero agendar".
    /// Com a variável publicada, o template da oficina pode oferecer os dois.
    /// </para>
    /// </param>
    public RadarMatchedEvent(Guid tenantId, Guid sugestaoId, Guid customerId, string mensagem,
        string veiculo, Guid osId, int osNumero, Guid? atorId, string? linkDaOs = null)
        : base(Key, tenantId, RadarEventKeys.EntidadeSugestao, sugestaoId)
    {
        CustomerId = customerId;
        ActorId = atorId;
        var vars = new Dictionary<string, object?>
        {
            ["radar.sugestao"] = mensagem,
            ["veiculo.modelo"] = veiculo,
            ["os.numero"] = osNumero,
            ["radar.osId"] = osId,
            [DomainEventKeys.Link] = $"/os/{osId}",
        };
        // Só entra quando existe: chave presente e vazia esconderia a falta de quem a procura.
        if (!string.IsNullOrWhiteSpace(linkDaOs)) vars["os.link"] = linkDaOs;
        Variables = vars;
    }
}

/// <summary>
/// <c>radar.no_reply</c>: passaram <c>RadarContactNoReplyHours</c> (72) desde o Match e o cliente não
/// respondeu nem houve tentativa de contato registrada. In-app para a FILA da OS (Recepção ou
/// Comercial, conforme <c>QueueRole</c>) e para o responsável, com link para a OS. Dedupe 1×/OS.
///
/// A regra do catálogo tem <c>Roles</c> vazio de propósito: quem recebe depende da OS, então os
/// destinatários vêm nas chaves reservadas <c>_destinatarios.papeis</c>/<c>_destinatarios.usuarios</c>.
/// </summary>
public sealed record RadarNoReplyEvent : DomainEvent
{
    public const string Key = RadarEventKeys.NoReply;

    /// <param name="tenantId">Oficina.</param>
    /// <param name="osId">OS em <c>Contact</c> sem resposta — entidade do dedupe (1×/OS).</param>
    /// <param name="osNumero">Número da OS.</param>
    /// <param name="customerId">Cliente que não respondeu (entra nas variáveis do texto).</param>
    /// <param name="primeiroNome">Primeiro nome do cliente.</param>
    /// <param name="veiculo">Família + ano do veículo.</param>
    /// <param name="fila">Papel da fila da OS.</param>
    /// <param name="responsavelId">Responsável nomeado no Match, quando houver.</param>
    /// <param name="horas">Quantas horas sem resposta (texto do sino).</param>
    public RadarNoReplyEvent(Guid tenantId, Guid osId, int osNumero, Guid customerId, string primeiroNome,
        string veiculo, UserRole? fila, Guid? responsavelId, int horas)
        : base(Key, tenantId, nameof(ServiceOrder), osId)
    {
        // CustomerId fica NULO: este evento fala com a equipe. Preenchê-lo faria o despachante
        // procurar telefone e consentimento do cliente para um aviso que nunca sai no WhatsApp dele.
        var vars = new Dictionary<string, object?>
        {
            ["cliente.primeiroNome"] = primeiroNome,
            ["veiculo.modelo"] = veiculo,
            ["os.numero"] = osNumero,
            ["radar.horasSemResposta"] = horas,
            ["radar.clienteId"] = customerId,
            [DomainEventKeys.Link] = $"/os/{osId}",
        };
        if (fila is { } papel) vars[DomainEventKeys.DestinatariosPapeis] = new[] { papel.ToString() };
        if (responsavelId is { } responsavel) vars[DomainEventKeys.DestinatariosUsuarios] = responsavel;
        Variables = vars;
    }
}

/// <summary>
/// <c>radar.rule_review</c>: o mesmo código de sinal foi marcado como "não se aplica" três vezes
/// seguidas no tenant — o intervalo cadastrado provavelmente não vale para esta oficina. In-app ao
/// Gerente/Dono com link para Configurações › Manutenção; dedupe de 30 dias POR SINAL.
///
/// É o passo 13 do pipeline (IA.md §9): a parte do Radar que aprende. Sem ele, a mesma regra errada
/// voltaria todo mês e a equipe pararia de confiar no deck.
/// </summary>
public sealed record RadarRuleReviewEvent : DomainEvent
{
    public const string Key = RadarEventKeys.RuleReview;

    /// <param name="tenantId">Oficina.</param>
    /// <param name="codigoDoSinal">Código de DOMINIO §5.2 (<c>oil_overdue</c>…).</param>
    /// <param name="rotuloDoSinal">Nome do sinal em pt-BR, para o texto do sino.</param>
    /// <param name="vezes">Quantas marcações seguidas (3 no disparo).</param>
    /// <param name="tipoDeManutencaoId">Tipo de manutenção a revisar, quando o sinal aponta para um.</param>
    public RadarRuleReviewEvent(Guid tenantId, string codigoDoSinal, string rotuloDoSinal, int vezes,
        Guid? tipoDeManutencaoId)
        : base(Key, tenantId, RadarEventKeys.EntidadeRegra, RadarEventKeys.IdDaRegra(codigoDoSinal))
    {
        Variables = new Dictionary<string, object?>
        {
            ["radar.sinal"] = rotuloDoSinal,
            ["radar.sinalCodigo"] = codigoDoSinal,
            ["radar.vezes"] = vezes,
            ["radar.tipoManutencaoId"] = tipoDeManutencaoId,
            [DomainEventKeys.Link] = RadarEventKeys.LinkDaRevisao,
        };
    }
}
