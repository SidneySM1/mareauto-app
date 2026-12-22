using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.ServiceOrders;

/// <summary>
/// FONTE ÚNICA das transições da OS — a tabela T01–T29 de DOMINIO §3 transcrita em código.
/// Endpoints, Kanban, jobs e testes perguntam aqui; nenhum serviço decide transição por conta própria
/// (DOMINIO §3, regra geral 1). Transição inexistente ou com pré-condição aberta → 409
/// <c>transicao_invalida</c>; papel sem direito → 403 <c>sem_permissao</c>.
///
/// Três perguntas, três respostas:
/// <list type="bullet">
///   <item><see cref="CanTransition(ServiceOrderStatus?,ServiceOrderStatus,UserRole?,TenantSettings?)"/> —
///   "este papel pode, em princípio?" (é a assinatura pedida em DOMINIO §3);</item>
///   <item><see cref="Avaliar"/> — "pode AGORA, com estes fatos?" devolve os motivos em português
///   para o corpo do 409;</item>
///   <item><see cref="TransicoesPermitidas"/> — o que o botão/Kanban deve oferecer.</item>
/// </list>
/// Fica em <c>MareAuto.Domain</c> de propósito: sem EF, sem HTTP, testável direto.
/// </summary>
public static class ServiceOrderStateMachine
{
    // ───────────────────────── papéis, por grupo ─────────────────────────

    private const UserRole O = UserRole.Owner;
    private const UserRole G = UserRole.Manager;
    private const UserRole R = UserRole.Receptionist;
    private const UserRole C = UserRole.Sales;
    private const UserRole M = UserRole.Mechanic;
    private const UserRole A = UserRole.MechanicAssistant;
    private const UserRole F = UserRole.Finance;
    private const UserRole E = UserRole.Stock;

    /// <summary>Gerência: só ela cancela OS já aprovada e reverte entrega/cancelamento.</summary>
    private static readonly UserRole[] Gerencia = [O, G];

    /// <summary>Atendimento (balcão) + gerência: abre, agenda, recebe e cancela no início.</summary>
    private static readonly UserRole[] Atendimento = [O, G, R, C];

    // ───────────────────────── a tabela ─────────────────────────

    /// <summary>
    /// Uma transição da tabela de DOMINIO §3.
    /// </summary>
    /// <param name="Codigo">T01…T29 (T25b incluído) — o mesmo código do documento.</param>
    /// <param name="De"><c>null</c> = criação da OS.</param>
    /// <param name="Para"><c>null</c> = restaura o status anterior (só T29).</param>
    /// <param name="Papeis">Papéis que podem aplicar sem depender de flag.</param>
    /// <param name="Sistema">O sistema (job, worker, webhook) pode aplicar em nome de alguém.</param>
    /// <param name="Publico">O cliente pode aplicar pelo link público (T15).</param>
    /// <param name="PapeisPorFlag">Papéis liberados só quando <paramref name="Flag"/> está ligada.</param>
    /// <param name="Flag">Flag de <c>TenantSettings</c> que libera <paramref name="PapeisPorFlag"/>.</param>
    /// <param name="NomeDaFlag">Nome do campo da flag, para explicar o 403 ao usuário.</param>
    /// <param name="ExigeMotivo">Motivo/justificativa obrigatório no corpo.</param>
    /// <param name="Eventos">Eventos documentados; o módulo <c>os</c> publica só os <c>service_order.*</c>.</param>
    /// <param name="Descricao">Para a timeline e a mensagem de erro.</param>
    public sealed record Transicao(
        string Codigo,
        ServiceOrderStatus? De,
        ServiceOrderStatus? Para,
        UserRole[] Papeis,
        bool Sistema = false,
        bool Publico = false,
        UserRole[]? PapeisPorFlag = null,
        Func<TenantSettings, bool>? Flag = null,
        string? NomeDaFlag = null,
        bool ExigeMotivo = false,
        string[]? Eventos = null,
        string Descricao = "")
    {
        public UserRole[] PapeisPorFlag { get; init; } = PapeisPorFlag ?? [];
        public string[] Eventos { get; init; } = Eventos ?? [];

        /// <summary>T29: o alvo é o status que a OS tinha antes do cancelamento.</summary>
        public bool RestauraStatusAnterior => Para is null;

        /// <summary>Eventos que o próprio módulo <c>os</c> publica (os demais são dos módulos donos).</summary>
        public IEnumerable<string> EventosDoModulo =>
            Eventos.Where(e => e.StartsWith("service_order.", StringComparison.Ordinal));
    }

    /// <summary>A tabela T01–T29 (DOMINIO §3), na ordem do documento.</summary>
    public static readonly IReadOnlyList<Transicao> Todas =
    [
        new("T01", null, ServiceOrderStatus.Contact, Atendimento, Sistema: true,
            Eventos: ["service_order.contact_opened", "radar.matched"],
            Descricao: "Abertura de atendimento (match do Radar ou contato manual)"),

        new("T02", null, ServiceOrderStatus.Scheduled, Atendimento,
            Eventos: ["appointment.created"],
            Descricao: "Agendamento criado com cliente e veículo identificados"),

        new("T03", null, ServiceOrderStatus.CheckedIn, [O, G, R, C, M],
            Eventos: ["service_order.checked_in", "service_order.assigned"],
            Descricao: "Nova entrada (veículo recebido)"),

        new("T04", ServiceOrderStatus.Contact, ServiceOrderStatus.Scheduled, Atendimento,
            Eventos: ["appointment.created"],
            Descricao: "Atendimento virou agendamento"),

        new("T05", ServiceOrderStatus.Contact, ServiceOrderStatus.CheckedIn, [O, G, R, C, M],
            Eventos: ["service_order.checked_in"],
            Descricao: "Cliente trouxe o carro depois do contato"),

        new("T06", ServiceOrderStatus.Contact, ServiceOrderStatus.Cancelled, Atendimento, Sistema: true,
            ExigeMotivo: true, Eventos: ["service_order.cancelled"],
            Descricao: "Atendimento cancelado (sem retorno, não quer)"),

        new("T07", ServiceOrderStatus.Scheduled, ServiceOrderStatus.CheckedIn, [O, G, R, C, M],
            Eventos: ["service_order.checked_in"],
            Descricao: "Chegou para o horário agendado"),

        new("T08", ServiceOrderStatus.Scheduled, ServiceOrderStatus.Cancelled, Atendimento,
            ExigeMotivo: true,
            Eventos: ["service_order.cancelled", "appointment.no_show", "appointment.rescheduled_or_cancelled"],
            Descricao: "Agendamento cancelado ou não comparecimento"),

        new("T09", ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Approved, [], Sistema: true,
            Eventos: ["quote.approved"],
            Descricao: "Estimativa pré-aprovada confirmada na entrada"),

        new("T10", ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Diagnosing, [O, G, M, A],
            Descricao: "Diagnóstico iniciado"),

        new("T11", ServiceOrderStatus.CheckedIn, ServiceOrderStatus.QuoteSent, Atendimento,
            PapeisPorFlag: [M], Flag: s => s.MechanicCanSendQuote, NomeDaFlag: nameof(TenantSettings.MechanicCanSendQuote),
            Eventos: ["quote.sent"],
            Descricao: "Orçamento enviado ao cliente"),

        new("T12", ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Cancelled, [O, G, R],
            ExigeMotivo: true, Eventos: ["service_order.cancelled"],
            Descricao: "OS cancelada depois da entrada"),

        new("T13", ServiceOrderStatus.Diagnosing, ServiceOrderStatus.QuoteSent, Atendimento,
            PapeisPorFlag: [M], Flag: s => s.MechanicCanSendQuote, NomeDaFlag: nameof(TenantSettings.MechanicCanSendQuote),
            Eventos: ["quote.sent", "service_order.diagnosis_done"],
            Descricao: "Diagnóstico concluído e orçamento enviado"),

        new("T14", ServiceOrderStatus.Diagnosing, ServiceOrderStatus.Cancelled, [O, G, R],
            ExigeMotivo: true, Eventos: ["service_order.cancelled"],
            Descricao: "OS cancelada durante o diagnóstico"),

        new("T15", ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Approved, Atendimento, Publico: true,
            Eventos: ["quote.approved", "quote.partially_approved"],
            Descricao: "Orçamento aprovado (total ou parcial)"),

        new("T16", ServiceOrderStatus.QuoteSent, ServiceOrderStatus.QuoteSent, Atendimento,
            PapeisPorFlag: [M], Flag: s => s.MechanicCanSendQuote, NomeDaFlag: nameof(TenantSettings.MechanicCanSendQuote),
            Eventos: ["quote.sent"],
            Descricao: "Nova versão ou reenvio do orçamento"),

        new("T17", ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Ready, [O, G, R],
            Eventos: ["service_order.ready"],
            Descricao: "Liberar sem serviço (orçamento recusado e carro no pátio)"),

        new("T18", ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Cancelled, Atendimento,
            ExigeMotivo: true, Eventos: ["quote.rejected", "service_order.cancelled"],
            Descricao: "Orçamento recusado por completo"),

        new("T19", ServiceOrderStatus.Approved, ServiceOrderStatus.InProgress, [O, G, M, A],
            Eventos: ["service_order.in_progress"],
            Descricao: "Execução iniciada"),

        new("T20", ServiceOrderStatus.Approved, ServiceOrderStatus.WaitingParts, [O, G, R, M, A, E], Sistema: true,
            Eventos: ["service_order.waiting_parts"],
            Descricao: "Aguardando peça ou terceiro antes de começar"),

        new("T21", ServiceOrderStatus.Approved, ServiceOrderStatus.Cancelled, Gerencia,
            ExigeMotivo: true, Eventos: ["service_order.cancelled"],
            Descricao: "OS aprovada cancelada"),

        new("T22", ServiceOrderStatus.InProgress, ServiceOrderStatus.WaitingParts, [O, G, R, M, A, E], Sistema: true,
            Eventos: ["service_order.waiting_parts"],
            Descricao: "Serviço parado esperando peça ou terceiro"),

        new("T23", ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready, [O, G, M],
            Eventos: ["service_order.ready"],
            Descricao: "Serviço concluído: pronto para retirada"),

        new("T24", ServiceOrderStatus.InProgress, ServiceOrderStatus.Cancelled, Gerencia,
            ExigeMotivo: true, Eventos: ["service_order.cancelled"],
            Descricao: "OS em execução cancelada"),

        new("T25", ServiceOrderStatus.WaitingParts, ServiceOrderStatus.InProgress, [O, G, R, M, A, E], Sistema: true,
            Eventos: ["service_order.parts_received"],
            Descricao: "Peça chegou ou terceiro retornou: serviço retomado"),

        new("T25b", ServiceOrderStatus.WaitingParts, ServiceOrderStatus.Cancelled, Gerencia,
            ExigeMotivo: true, Eventos: ["service_order.cancelled"],
            Descricao: "OS cancelada enquanto aguardava peças"),

        new("T26", ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered, [O, G, R, F],
            PapeisPorFlag: [M], Flag: s => s.MechanicCanDeliver, NomeDaFlag: nameof(TenantSettings.MechanicCanDeliver),
            Eventos: ["service_order.delivered", "survey.sent", "post_delivery.follow_up", "payment.pending"],
            Descricao: "Veículo entregue ao cliente"),

        new("T27", ServiceOrderStatus.Ready, ServiceOrderStatus.InProgress, [O, G, M],
            Descricao: "Retrabalho antes da entrega"),

        new("T28", ServiceOrderStatus.Delivered, ServiceOrderStatus.InProgress, Gerencia,
            ExigeMotivo: true, Eventos: ["service_order.reopened"],
            Descricao: "OS entregue reaberta (até 7 dias)"),

        new("T29", ServiceOrderStatus.Cancelled, null, Gerencia,
            ExigeMotivo: true, Eventos: ["service_order.reopened"],
            Descricao: "Cancelamento desfeito (até 24 h)"),
    ];

    /// <summary>Prazo de T28: reabrir OS entregue.</summary>
    public static readonly TimeSpan PrazoDeReabertura = TimeSpan.FromDays(7);

    /// <summary>Prazo de T29: desfazer cancelamento.</summary>
    public static readonly TimeSpan PrazoDeDesfazerCancelamento = TimeSpan.FromHours(24);

    /// <summary>Status em que o veículo está fisicamente na oficina ("carros no pátio", OS-06).</summary>
    public static readonly IReadOnlyList<ServiceOrderStatus> NoPatio =
    [
        ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Diagnosing, ServiceOrderStatus.QuoteSent,
        ServiceOrderStatus.Approved, ServiceOrderStatus.InProgress, ServiceOrderStatus.WaitingParts,
        ServiceOrderStatus.Ready,
    ];

    /// <summary>Os 9 status abertos (colunas do Kanban; as duas finais vão para a aba "Fechadas").</summary>
    public static readonly IReadOnlyList<ServiceOrderStatus> Abertos =
    [
        ServiceOrderStatus.Contact, ServiceOrderStatus.Scheduled, ServiceOrderStatus.CheckedIn,
        ServiceOrderStatus.Diagnosing, ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Approved,
        ServiceOrderStatus.InProgress, ServiceOrderStatus.WaitingParts, ServiceOrderStatus.Ready,
    ];

    public static readonly IReadOnlyList<ServiceOrderStatus> Finais =
    [
        ServiceOrderStatus.Delivered, ServiceOrderStatus.Cancelled,
    ];

    public static bool EhFinal(ServiceOrderStatus status) => Finais.Contains(status);

    /// <summary>Status possíveis de criação (T01, T02, T03).</summary>
    public static readonly IReadOnlyList<ServiceOrderStatus> DeCriacao =
    [
        ServiceOrderStatus.Contact, ServiceOrderStatus.Scheduled, ServiceOrderStatus.CheckedIn,
    ];

    // ───────────────────────── consulta ─────────────────────────

    public static Transicao? PorCodigo(string codigo) =>
        Todas.FirstOrDefault(t => string.Equals(t.Codigo, codigo, StringComparison.OrdinalIgnoreCase));

    /// <summary>
    /// A transição que leva <paramref name="de"/> a <paramref name="para"/>; <c>null</c> se não existe.
    /// <c>Cancelled → qualquer status aberto</c> casa com T29 (restaura o anterior).
    /// </summary>
    public static Transicao? Buscar(ServiceOrderStatus? de, ServiceOrderStatus para)
    {
        var exata = Todas.FirstOrDefault(t => t.De == de && t.Para == para);
        if (exata is not null) return exata;

        if (de == ServiceOrderStatus.Cancelled && Abertos.Contains(para))
            return Todas.First(t => t.Codigo == "T29");

        return null;
    }

    /// <summary>
    /// Validação de papel pedida em DOMINIO §3 (regra 1): o papel chega a esta transição?
    /// <paramref name="papel"/> <c>null</c> = sistema (job/worker). Não olha pré-condição — para isso
    /// existe o <see cref="Avaliar"/>.
    /// </summary>
    public static bool CanTransition(ServiceOrderStatus? de, ServiceOrderStatus para, UserRole? papel, TenantSettings? settings,
        bool atorPublico = false)
    {
        var t = Buscar(de, para);
        return t is not null && PapelPode(t, papel, settings, atorPublico);
    }

    /// <summary>Como <see cref="CanTransition(ServiceOrderStatus?,ServiceOrderStatus,UserRole?,TenantSettings?,bool)"/>, lendo o papel como string do claim.</summary>
    public static bool CanTransition(ServiceOrderStatus? de, ServiceOrderStatus para, string? papel, TenantSettings? settings,
        bool atorPublico = false) =>
        CanTransition(de, para, UserRoles.Parse(papel), settings, atorPublico);

    /// <summary>
    /// Papel pode aplicar a transição. Papel por flag (o <c>M*</c> do documento) entra só com a flag
    /// do tenant ligada. Com <paramref name="papel"/> nulo há DOIS atores sem papel, e eles não são
    /// a mesma coisa: o SISTEMA (job/worker), que aplica onde o documento marca <c>S</c>, e o
    /// CLIENTE por link público, que aplica onde o documento marca <c>Pub</c> — informado por
    /// <paramref name="atorPublico"/>.
    /// </summary>
    /// <remarks>
    /// A coluna <c>Pub</c> de DOMINIO §3 e a flag <see cref="Transicao.Publico"/> existiam desde o
    /// começo, mas NADA as consultava: com papel nulo este método só olhava <c>Sistema</c>. Como
    /// T15 é <c>Publico: true</c> e não <c>Sistema</c>, a aprovação de orçamento pelo link do
    /// cliente era recusada com "Seu papel não pode fazer esta mudança de status" — na rota
    /// <c>POST /api/public/os/{token}/orcamento/decidir</c>, em produção, não só em teste. Passou
    /// batido porque o módulo <c>os</c> não exercita a flag em nenhum caminho seu: a assinatura de
    /// entrega pelo link não aplica T26 (quem conclui é a tela interna, com o aceite na mão).
    /// O padrão <c>false</c> mantém o comportamento de todos os chamadores antigos.
    /// </remarks>
    public static bool PapelPode(Transicao t, UserRole? papel, TenantSettings? settings, bool atorPublico = false)
    {
        if (papel is null) return atorPublico ? t.Publico : t.Sistema;
        if (t.Papeis.Contains(papel.Value)) return true;
        if (t.PapeisPorFlag.Contains(papel.Value) && t.Flag is not null && settings is not null)
            return t.Flag(settings);
        return false;
    }

    /// <summary>Alvos que este papel pode acionar a partir de <paramref name="de"/> (botões e Kanban).</summary>
    public static IReadOnlyList<ServiceOrderStatus> TransicoesPermitidas(
        ServiceOrderStatus de, UserRole? papel, TenantSettings? settings, ServiceOrderStatus? statusAnterior = null,
        bool atorPublico = false)
    {
        var alvos = new List<ServiceOrderStatus>();
        foreach (var t in Todas.Where(t => t.De == de))
        {
            if (!PapelPode(t, papel, settings, atorPublico)) continue;
            var alvo = t.Para ?? statusAnterior;
            if (alvo is null) continue;
            if (!alvos.Contains(alvo.Value)) alvos.Add(alvo.Value);
        }
        return alvos;
    }

    // ───────────────────────── fatos e avaliação ─────────────────────────

    /// <summary>
    /// O que a máquina precisa saber sobre a OS para julgar as pré-condições. Quem monta é o
    /// <c>ServiceOrderService</c> (que lê banco); a máquina continua sem dependência de infraestrutura
    /// e o teste monta os fatos na mão. Os padrões são "nada impede".
    /// </summary>
    public sealed record Fatos
    {
        // Criação (T01–T03)
        public bool ClienteEVeiculoAtivos { get; init; } = true;
        public bool TemOsAbertaParaVeiculo { get; init; }
        public bool TemClienteEVeiculo { get; init; } = true;
        public bool TemQueixa { get; init; } = true;

        // Motivo / justificativa
        public bool TemMotivo { get; init; } = true;

        // Check-in e gates de orçamento (T11/T13)
        public bool CheckInCompleto { get; init; } = true;
        public int FotosDeCheckIn { get; init; } = int.MaxValue;

        // Orçamento
        public int ItensNoOrcamento { get; init; } = 1;
        public bool TemOrcamentoAberto { get; init; } = true;
        public int ItensAprovados { get; init; } = 1;
        public bool ItemDeSegurancaRecusadoSemConfirmar { get; init; }
        public bool OrcamentoRecusadoOuExpirado { get; init; } = true;
        public bool EstimativaPreAprovada { get; init; } = true;

        // Agendamento (T04)
        public bool TemDadosDeAgendamento { get; init; } = true;

        // Pronto (T23)
        public IReadOnlyList<string> ItensAprovadosEmAberto { get; init; } = [];
        public bool RoundPendenteSemDecisao { get; init; }
        public bool ChecklistObrigatorioCompleto { get; init; } = true;
        public bool TemFotoDepois { get; init; } = true;

        // Peças (T20/T22/T25)
        public bool TemPendenciaDePeca { get; init; } = true;
        public bool PecasResolvidas { get; init; } = true;

        // Entrega (T26)
        public int? KmEntrada { get; init; }
        public int? KmSaida { get; init; }
        public bool CorrecaoDeKmAutorizada { get; init; }
        public bool TemAceiteDeEntrega { get; init; } = true;
        public bool PagamentoEmOrdem { get; init; } = true;

        // Reversões (T28/T29)
        public DateTime? EntregueEm { get; init; }
        public DateTime? CanceladaEm { get; init; }
        public ServiceOrderStatus? StatusAnterior { get; init; }
        public DateTime Agora { get; init; } = DateTime.UtcNow;

        /// <summary>Flags e parâmetros da oficina (gates de foto/check-in, prazos).</summary>
        public TenantSettings? Settings { get; init; }
    }

    /// <summary>
    /// Veredicto da máquina. <see cref="SemPermissao"/> separa o 403 do 409: papel que não alcança a
    /// transição é permissão; pré-condição aberta é conflito (API §0).
    /// </summary>
    public sealed record Resultado(
        bool Permitida,
        Transicao? Transicao,
        ServiceOrderStatus? Alvo,
        IReadOnlyList<string> Motivos,
        bool SemPermissao = false,
        string? FlagFaltante = null)
    {
        public static Resultado Ok(Transicao t, ServiceOrderStatus alvo) => new(true, t, alvo, []);
        public static Resultado Inexistente() => new(false, null, null, ["Esta mudança de status não existe no fluxo da OS."]);
        public static Resultado Negada(Transicao t, string? flag = null) =>
            new(false, t, t.Para, ["Seu papel não pode fazer esta mudança de status."], SemPermissao: true, FlagFaltante: flag);
        public static Resultado Bloqueada(Transicao t, ServiceOrderStatus? alvo, IReadOnlyList<string> motivos) =>
            new(false, t, alvo, motivos);
    }

    /// <summary>
    /// Julga a transição por completo: existe? o papel pode? as pré-condições de DOMINIO §3 estão
    /// satisfeitas? Devolve os motivos já em português, do jeito que o 409 os publica.
    /// </summary>
    public static Resultado Avaliar(ServiceOrderStatus? de, ServiceOrderStatus para, UserRole? papel, Fatos fatos,
        bool atorPublico = false)
    {
        var t = Buscar(de, para);
        if (t is null) return Resultado.Inexistente();

        var settings = fatos.Settings;
        if (!PapelPode(t, papel, settings, atorPublico))
        {
            var flag = papel is not null && t.PapeisPorFlag.Contains(papel.Value) ? t.NomeDaFlag : null;
            return Resultado.Negada(t, flag);
        }

        // T29 restaura o status anterior: sem histórico não há para onde voltar.
        var alvo = t.RestauraStatusAnterior ? fatos.StatusAnterior : t.Para;
        if (t.RestauraStatusAnterior)
        {
            if (alvo is null)
                return Resultado.Bloqueada(t, null, ["Não há status anterior registrado para restaurar."]);
            if (alvo != para)
                return Resultado.Bloqueada(t, alvo,
                    [$"O cancelamento só pode ser desfeito para o status anterior ({alvo})."]);
        }

        var motivos = PreCondicoes(t, fatos);
        return motivos.Count == 0 ? Resultado.Ok(t, alvo!.Value) : Resultado.Bloqueada(t, alvo, motivos);
    }

    /// <summary>Pré-condições abertas, em português. Lista vazia = pode seguir.</summary>
    public static IReadOnlyList<string> PreCondicoes(Transicao t, Fatos f)
    {
        var motivos = new List<string>();
        var s = f.Settings;

        if (t.ExigeMotivo && !f.TemMotivo)
            motivos.Add("Informe o motivo desta mudança.");

        switch (t.Codigo)
        {
            case "T01":
                if (!f.ClienteEVeiculoAtivos) motivos.Add("Cliente ou veículo inativo.");
                if (f.TemOsAbertaParaVeiculo) motivos.Add("Já existe uma OS aberta para este veículo.");
                break;

            case "T02":
                if (!f.TemClienteEVeiculo) motivos.Add("Informe o cliente e o veículo do agendamento.");
                break;

            case "T03":
            case "T05":
            case "T07":
                if (!f.TemClienteEVeiculo) motivos.Add("Informe o cliente (nome e telefone) e o veículo.");
                if (!f.TemQueixa) motivos.Add("Descreva a queixa do cliente.");
                break;

            case "T04":
                if (!f.TemDadosDeAgendamento) motivos.Add("Informe data, hora e duração do agendamento.");
                break;

            case "T09":
                if (!f.EstimativaPreAprovada)
                    motivos.Add("Não há estimativa pré-aprovada com itens para confirmar.");
                break;

            case "T11":
            case "T13":
            case "T16":
                if (f.ItensNoOrcamento < 1) motivos.Add("O orçamento está vazio: adicione pelo menos um item.");
                if (!f.TemOrcamentoAberto) motivos.Add("Não há orçamento aberto nesta OS.");
                if (s is not null && s.RequireFullCheckIn && !f.CheckInCompleto)
                    motivos.Add("Complete o check-in antes de enviar o orçamento.");
                if (s is not null && s.RequireCheckInPhotos && f.FotosDeCheckIn < s.MinCheckInPhotos)
                    motivos.Add($"São necessárias {s.MinCheckInPhotos} fotos na entrada (há {f.FotosDeCheckIn}).");
                break;

            case "T15":
                if (f.ItensAprovados < 1) motivos.Add("Aprove pelo menos um item do orçamento.");
                if (f.ItemDeSegurancaRecusadoSemConfirmar)
                    motivos.Add("A recusa de um item de segurança precisa de confirmação explícita do cliente.");
                break;

            case "T17":
                if (!f.OrcamentoRecusadoOuExpirado)
                    motivos.Add("Só é possível liberar sem serviço quando o orçamento foi recusado ou expirou.");
                break;

            case "T20":
            case "T22":
                if (!f.TemPendenciaDePeca)
                    motivos.Add("Registre o pedido de peça (ou o item de terceiro) antes de parar a OS.");
                break;

            case "T23":
                if (f.ItensAprovadosEmAberto.Count > 0) motivos.Add(ItensQueFaltam(f.ItensAprovadosEmAberto));
                if (f.RoundPendenteSemDecisao)
                    motivos.Add("Há itens adicionais aguardando decisão do cliente.");
                if (s is not null && s.RequireChecklistOnReady && !f.ChecklistObrigatorioCompleto)
                    motivos.Add("Complete o checklist obrigatório antes de marcar como pronto.");
                if (s is not null && s.RequireAfterPhotoOnReady && !f.TemFotoDepois)
                    motivos.Add("Anexe a foto do serviço concluído antes de marcar como pronto.");
                break;

            case "T25":
                if (!f.PecasResolvidas)
                    motivos.Add("Marque a peça como entregue (ou o retorno do terceiro) para retomar.");
                break;

            case "T26":
                if (f.KmSaida is null) motivos.Add("Informe o km de saída do veículo.");
                else if (f.KmEntrada is { } entrada && f.KmSaida < entrada && !f.CorrecaoDeKmAutorizada)
                    motivos.Add($"O km de saída ({f.KmSaida}) é menor que o de entrada ({entrada}). Confirme a correção.");
                if (!f.TemAceiteDeEntrega)
                    motivos.Add("Falta o aceite do termo de entrega (assinatura, link, terceiro ou recusa com testemunha).");
                if (!f.PagamentoEmOrdem)
                    motivos.Add("Com o módulo Financeiro ligado, a entrega exige pagamento total ou 'Pagar depois' autorizado.");
                break;

            case "T28":
                if (f.EntregueEm is null) motivos.Add("Esta OS não tem data de entrega registrada.");
                else if (f.Agora - f.EntregueEm.Value > PrazoDeReabertura)
                    motivos.Add("A OS só pode ser reaberta até 7 dias após a entrega.");
                break;

            case "T29":
                if (f.CanceladaEm is null) motivos.Add("Esta OS não tem data de cancelamento registrada.");
                else if (f.Agora - f.CanceladaEm.Value > PrazoDeDesfazerCancelamento)
                    motivos.Add("O cancelamento só pode ser desfeito até 24 h depois.");
                break;
        }

        return motivos;
    }

    // ───────────────────────── consistência da tabela ─────────────────────────

    /// <summary>
    /// Confere que a tabela não tem duplicata nem buraco (usado pelos testes): dois registros com o
    /// mesmo par De→Para tornariam o <see cref="Buscar"/> dependente da ordem de declaração.
    /// </summary>
    public static IReadOnlyList<string> Inconsistencias()
    {
        var erros = new List<string>();

        var duplicadas = Todas.GroupBy(t => (t.De, t.Para)).Where(g => g.Count() > 1);
        foreach (var g in duplicadas)
            erros.Add($"Par duplicado {g.Key.De} → {g.Key.Para}: {string.Join(", ", g.Select(t => t.Codigo))}");

        var codigos = Todas.GroupBy(t => t.Codigo).Where(g => g.Count() > 1);
        foreach (var g in codigos) erros.Add($"Código repetido: {g.Key}");

        foreach (var t in Todas)
        {
            if (t.PapeisPorFlag.Length > 0 && (t.Flag is null || t.NomeDaFlag is null))
                erros.Add($"{t.Codigo}: papel por flag sem a flag declarada.");
            if (t.De is null && !DeCriacao.Contains(t.Para!.Value))
                erros.Add($"{t.Codigo}: criação para status inesperado {t.Para}.");
        }

        return erros;
    }

    /// <summary>
    /// Um motivo só para TODOS os itens que faltam, e não um por item.
    ///
    /// <para>
    /// Era <c>motivos.Add($"item: {item}")</c> dentro de um laço, e isso produzia duas coisas ruins
    /// ao mesmo tempo (vistas em 15/12/2026, na OS #98): a tela monta a frase juntando os motivos
    /// E lista cada um embaixo, então três itens apareciam SEIS vezes; e o texto trazia
    /// <c>(NotStarted)</c>, nome cru do enum em inglês, num sistema todo em português.
    /// </para>
    ///
    /// <para>
    /// Corta em três porque o aviso é um balão de alerta, não um relatório: quem tem vinte itens
    /// em aberto precisa saber QUE faltam vinte e onde resolver, não ler os vinte ali.
    /// </para>
    /// </summary>
    private static string ItensQueFaltam(IReadOnlyList<string> itens)
    {
        const int Mostra = 3;

        var lista = string.Join(", ", itens.Take(Mostra));
        if (itens.Count > Mostra) lista += $" e mais {itens.Count - Mostra}";

        return itens.Count == 1
            ? $"Falta concluir {lista}. Marque como feito (ou pule) na aba Execução."
            : $"Faltam concluir {itens.Count} itens: {lista}. Marque cada um como feito (ou pule) na aba Execução.";
    }

}
