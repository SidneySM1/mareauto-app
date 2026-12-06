using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo <c>os</c> (NOTIFICACOES §3) — as chaves são EXATAMENTE as do catálogo, porque a
/// seed de <c>mensagens</c> tem uma <c>NotificationRule</c> e um <c>MessageTemplate</c> com cada um
/// desses nomes; errar uma letra significa evento sem regra (o despachante loga e não manda nada).
///
/// Os records vivem aqui, mas três módulos PUBLICAM: <c>os</c> (criação, transições, entrega, jobs),
/// <c>execucao</c> (apontamento, peças, pronto) e <c>agenda</c>/<c>radar</c> (criação em
/// <c>Scheduled</c>/<c>Contact</c> via <c>IServiceOrderService</c>). Um record por chave, dono só um.
///
/// Toda publicação é <c>AppDbContext.AddEvent(...)</c> + <c>IUnitOfWork.CommitAsync</c> — mesma
/// transação da mutação (NOTIFICACOES §7).
/// </summary>
public static class OsEventKeys
{
    public const string ContactOpened = "service_order.contact_opened";
    public const string CheckedIn = "service_order.checked_in";
    public const string CheckInPhotos = "service_order.checkin_photos";
    public const string Assigned = "service_order.assigned";
    public const string DiagnosisDone = "service_order.diagnosis_done";
    public const string InProgress = "service_order.in_progress";
    public const string WaitingParts = "service_order.waiting_parts";
    public const string PartsRequested = "service_order.parts_requested";
    public const string PartsReceived = "service_order.parts_received";
    public const string EtaChanged = "service_order.eta_changed";
    public const string Ready = "service_order.ready";
    public const string ReadyNotCollected = "service_order.ready_not_collected";
    public const string Delivered = "service_order.delivered";
    public const string Cancelled = "service_order.cancelled";
    public const string PromisedAtOverdue = "service_order.promised_at_overdue";
    public const string Stale = "service_order.stale";
    public const string Reopened = "service_order.reopened";

    /// <summary>Mensagem avulsa: o record é <see cref="ServiceOrderManualMessageEvent"/> (módulo <c>mensagens</c>).</summary>
    public const string ManualMessage = ServiceOrderManualMessageEvent.Key;

    /// <summary>Tipo de entidade nos eventos e no <c>ActivityLog</c> da OS.</summary>
    public const string EntidadeOs = "ServiceOrder";
}

/// <summary>
/// Dados do cliente, veículo e OS que os templates de NOTIFICACOES §4 citam. Montado uma vez pelo
/// serviço e reaproveitado por todos os eventos da mesma mutação — é o que garante que
/// <c>{{veiculo.placa}}</c> saia igual em todas as mensagens da OS.
/// </summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="ServiceOrderId">Id da OS.</param>
/// <param name="CustomerId">Cliente (destinatário quando o evento fala com ele).</param>
/// <param name="Numero">Número da OS.</param>
/// <param name="Status">Status atual.</param>
/// <param name="StatusRotulo">Status em português.</param>
/// <param name="ClienteNome">Nome completo.</param>
/// <param name="ClientePrimeiroNome">Primeiro nome, para as saudações.</param>
/// <param name="VeiculoModelo">Família do modelo ("Civic").</param>
/// <param name="VeiculoMarca">Marca.</param>
/// <param name="VeiculoVersao">Versão/modelo completo.</param>
/// <param name="VeiculoAno">Ano do modelo.</param>
/// <param name="VeiculoPlaca">Placa formatada (<c>ABC-1D23</c>).</param>
/// <param name="VeiculoPlacaParcial">Placa parcial, para o grupo da oficina.</param>
/// <param name="VeiculoKm">Km atual.</param>
/// <param name="Queixa">Queixa nas palavras do cliente.</param>
/// <param name="Total">Total da OS.</param>
/// <param name="Saldo">Saldo em aberto.</param>
/// <param name="Previsao">Previsão em texto já formatado pt-BR.</param>
/// <param name="Prazo">Prazo prometido em texto pt-BR.</param>
/// <param name="LinkPublico">URL de <c>/p/os/{token}</c>.</param>
/// <param name="MecanicoNome">Mecânico responsável.</param>
/// <param name="MecanicoId">Id do mecânico (destinatário extra).</param>
/// <param name="AuxiliarId">Auxiliar vinculado, quando houver.</param>
/// <param name="AgenteId">Recepção/Comercial responsável pelo atendimento.</param>
/// <param name="FilaPapel">Papel da fila da OS em <c>Contact</c>.</param>
/// <param name="UsuarioNome">Quem fez a ação.</param>
/// <param name="OrigemRadar">A OS nasceu de um match do Radar.</param>
public sealed record OsContexto(
    Guid TenantId,
    Guid ServiceOrderId,
    Guid CustomerId,
    int Numero,
    ServiceOrderStatus Status,
    string StatusRotulo,
    string ClienteNome,
    string ClientePrimeiroNome,
    string VeiculoModelo,
    string? VeiculoMarca = null,
    string? VeiculoVersao = null,
    int? VeiculoAno = null,
    string? VeiculoPlaca = null,
    string? VeiculoPlacaParcial = null,
    int? VeiculoKm = null,
    string? Queixa = null,
    decimal Total = 0m,
    decimal Saldo = 0m,
    string? Previsao = null,
    string? Prazo = null,
    string? LinkPublico = null,
    string? MecanicoNome = null,
    Guid? MecanicoId = null,
    Guid? AuxiliarId = null,
    Guid? AgenteId = null,
    UserRole? FilaPapel = null,
    string? UsuarioNome = null,
    bool OrigemRadar = false)
{
    /// <summary>Variáveis comuns de template; cada evento acrescenta as suas.</summary>
    public Dictionary<string, object?> Variaveis() => new(StringComparer.Ordinal)
    {
        ["cliente.nome"] = ClienteNome,
        ["cliente.primeiroNome"] = ClientePrimeiroNome,
        ["veiculo.modelo"] = VeiculoModelo,
        ["veiculo.marca"] = VeiculoMarca,
        ["veiculo.versao"] = VeiculoVersao,
        ["veiculo.ano"] = VeiculoAno,
        ["veiculo.placa"] = VeiculoPlaca,
        ["veiculo.placaParcial"] = VeiculoPlacaParcial ?? VeiculoPlaca,
        ["veiculo.km"] = VeiculoKm,
        ["os.numero"] = Numero,
        ["os.status"] = StatusRotulo,
        ["os.queixa"] = Queixa,
        ["os.total"] = Total,
        ["os.saldo"] = Saldo,
        ["os.previsao"] = Previsao,
        ["os.prazo"] = Prazo,
        ["os.link"] = LinkPublico,
        ["os.origemRadar"] = OrigemRadar,
        ["mecanico.nome"] = MecanicoNome,
        ["usuario.nome"] = UsuarioNome,
        [DomainEventKeys.Link] = $"/os/{ServiceOrderId}",
    };

    /// <summary>Usuários que também recebem (mecânico, auxiliar, agente) na chave reservada do despachante.</summary>
    public Guid[] UsuariosExtras(bool mecanico = false, bool auxiliar = false, bool agente = false)
    {
        var ids = new List<Guid>();
        if (mecanico && MecanicoId is { } m) ids.Add(m);
        if (auxiliar && AuxiliarId is { } a) ids.Add(a);
        if (agente && AgenteId is { } g) ids.Add(g);
        return [.. ids.Distinct()];
    }
}

/// <summary>
/// Base dos eventos da OS: já chega com o contexto montado nas variáveis. O <c>ajuste</c> é aplicado
/// DENTRO DO CONSTRUTOR porque <c>Variables</c> é <c>init</c> — um método comum não escreve nela.
/// </summary>
public abstract record OsEvent : DomainEvent
{
    protected OsEvent(string key, OsContexto os, bool avisaCliente, Action<Dictionary<string, object?>>? ajuste = null)
        : base(key, os.TenantId, OsEventKeys.EntidadeOs, os.ServiceOrderId)
    {
        Os = os;
        if (avisaCliente) CustomerId = os.CustomerId;
        var v = os.Variaveis();
        ajuste?.Invoke(v);
        Variables = v;
    }

    public OsContexto Os { get; }
}

/// <summary>T01 — OS aberta em <c>Contact</c>. Avisa a FILA (Recepção/Comercial) e o agente, nunca o cliente.</summary>
public sealed record ServiceOrderContactOpenedEvent : OsEvent
{
    public ServiceOrderContactOpenedEvent(OsContexto os, Guid? actorId)
        : base(OsEventKeys.ContactOpened, os, avisaCliente: false, ajuste: v =>
        {
            if (os.FilaPapel is { } papel) v[DomainEventKeys.DestinatariosPapeis] = new[] { papel.ToString() };
            var extras = os.UsuariosExtras(agente: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        }) =>
        ActorId = actorId;
}

/// <summary>T03/T05/T07 — veículo recebido. Cliente, mecânico atribuído e grupo da oficina.</summary>
public sealed record ServiceOrderCheckedInEvent : OsEvent
{
    public ServiceOrderCheckedInEvent(OsContexto os, Guid? actorId)
        : base(OsEventKeys.CheckedIn, os, avisaCliente: true, ajuste: v =>
        {
            var extras = os.UsuariosExtras(mecanico: true, auxiliar: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        }) =>
        ActorId = actorId;
}

/// <summary>Fotos do check-in enviadas ao cliente (OS-04, P1): uma vez por OS.</summary>
public sealed record ServiceOrderCheckInPhotosEvent : OsEvent
{
    public ServiceOrderCheckInPhotosEvent(OsContexto os, Guid? actorId, string? midiaUrl, string? midiaNome)
        : base(OsEventKeys.CheckInPhotos, os, avisaCliente: true, ajuste: v =>
        {
            if (string.IsNullOrWhiteSpace(midiaUrl)) return;
            v[DomainEventKeys.MidiaUrl] = midiaUrl;
            v[DomainEventKeys.MidiaTipo] = "image";
            v[DomainEventKeys.MidiaNome] = midiaNome;
        }) =>
        ActorId = actorId;
}

/// <summary>Mecânico atribuído ou trocado (também usado pela reatribuição em lote de <c>equipe</c>).</summary>
public sealed record ServiceOrderAssignedEvent : OsEvent
{
    public ServiceOrderAssignedEvent(OsContexto os, Guid? actorId)
        : base(OsEventKeys.Assigned, os, avisaCliente: false, ajuste: v =>
        {
            var extras = os.UsuariosExtras(mecanico: true, auxiliar: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        }) =>
        ActorId = actorId;
}

/// <summary>Diagnóstico salvo / T13 — Recepção e Comercial montam o orçamento.</summary>
public sealed record ServiceOrderDiagnosisDoneEvent : OsEvent
{
    public ServiceOrderDiagnosisDoneEvent(OsContexto os, Guid? actorId)
        : base(OsEventKeys.DiagnosisDone, os, avisaCliente: false) =>
        ActorId = actorId;
}

/// <summary>T19 — execução começou (coalesce de 30 min com os outros avisos de andamento).</summary>
public sealed record ServiceOrderInProgressEvent : OsEvent
{
    public ServiceOrderInProgressEvent(OsContexto os, Guid? actorId)
        : base(OsEventKeys.InProgress, os, avisaCliente: true) =>
        ActorId = actorId;
}

/// <summary>T20/T22 — parou esperando peça/terceiro. Cliente, estoquista (fallback Recepção) e Recepção.</summary>
public sealed record ServiceOrderWaitingPartsEvent : OsEvent
{
    public ServiceOrderWaitingPartsEvent(OsContexto os, Guid? actorId, string? pecaNome = null)
        : base(OsEventKeys.WaitingParts, os, avisaCliente: true,
            ajuste: v => v["peca.nome"] = pecaNome ?? "a peça do serviço") =>
        ActorId = actorId;
}

/// <summary>Pedido de peça criado (o módulo <c>execucao</c> publica; o record é da OS).</summary>
public sealed record ServiceOrderPartsRequestedEvent : OsEvent
{
    public ServiceOrderPartsRequestedEvent(OsContexto os, Guid? actorId, string pecaNome, decimal quantidade, bool bloqueante)
        : base(OsEventKeys.PartsRequested, os, avisaCliente: false, ajuste: v =>
        {
            v["peca.nome"] = pecaNome;
            v["peca.qtd"] = quantidade;
            v["peca.bloqueante"] = bloqueante;
        }) =>
        ActorId = actorId;
}

/// <summary>T25 / peça entregue — avisa mecânico, auxiliar e Recepção.</summary>
public sealed record ServiceOrderPartsReceivedEvent : OsEvent
{
    public ServiceOrderPartsReceivedEvent(OsContexto os, Guid? actorId, string? pecaNome = null)
        : base(OsEventKeys.PartsReceived, os, avisaCliente: false, ajuste: v =>
        {
            v["peca.nome"] = pecaNome ?? "as peças";
            var extras = os.UsuariosExtras(mecanico: true, auxiliar: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        }) =>
        ActorId = actorId;
}

/// <summary>Prazo prometido alterado (motivo obrigatório).</summary>
public sealed record ServiceOrderEtaChangedEvent : OsEvent
{
    public ServiceOrderEtaChangedEvent(OsContexto os, Guid? actorId, string motivo)
        : base(OsEventKeys.EtaChanged, os, avisaCliente: true, ajuste: v => v["os.motivo"] = motivo) =>
        ActorId = actorId;
}

/// <summary>T23/T17 — pronto para retirada. Sai sempre (não é coalescido).</summary>
public sealed record ServiceOrderReadyEvent : OsEvent
{
    public ServiceOrderReadyEvent(OsContexto os, Guid? actorId)
        : base(OsEventKeys.Ready, os, avisaCliente: true) =>
        ActorId = actorId;
}

/// <summary>Pronto e não retirado (RN-31): 24 h no sino da Recepção, 48 h no WhatsApp e a cada 3 dias.</summary>
public sealed record ServiceOrderReadyNotCollectedEvent : OsEvent
{
    public ServiceOrderReadyNotCollectedEvent(OsContexto os, string prontoEm)
        : base(OsEventKeys.ReadyNotCollected, os, avisaCliente: true, ajuste: v => v["os.prontoEm"] = prontoEm)
    {
    }
}

/// <summary>T26 — entregue. Cliente (janela reativa), Financeiro quando há saldo, e o grupo.</summary>
public sealed record ServiceOrderDeliveredEvent : OsEvent
{
    public ServiceOrderDeliveredEvent(OsContexto os, Guid? actorId)
        : base(OsEventKeys.Delivered, os, avisaCliente: true)
    {
        ActorId = actorId;
        // O cliente acabou de estar no balcão: a mensagem pode usar a janela reativa (até 22 h).
        IsReactive = true;
    }
}

/// <summary>
/// T06/T08/T12/T14/T18/T21/T24/T25b — cancelada. <c>avisarCliente</c> é falso quando a OS nunca
/// passou de <c>Contact</c>/<c>Scheduled</c>: avisar o cancelamento de algo que o cliente nem sabia
/// que existia é ruído (NOTIFICACOES §3).
/// </summary>
public sealed record ServiceOrderCancelledEvent : OsEvent
{
    public ServiceOrderCancelledEvent(OsContexto os, Guid? actorId, string motivo, bool avisarCliente)
        : base(OsEventKeys.Cancelled, os, avisaCliente: avisarCliente, ajuste: v => v["os.motivo"] = motivo) =>
        ActorId = actorId;
}

/// <summary>Prazo vencido + tolerância (RN-32): 1× por OS, só para a equipe.</summary>
public sealed record ServiceOrderPromisedAtOverdueEvent : OsEvent
{
    public ServiceOrderPromisedAtOverdueEvent(OsContexto os)
        : base(OsEventKeys.PromisedAtOverdue, os, avisaCliente: false, ajuste: v =>
        {
            var extras = os.UsuariosExtras(mecanico: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        })
    {
    }
}

/// <summary>OS paradas (OS-16): um aviso AGREGADO por dia, com a contagem e um exemplo.</summary>
public sealed record ServiceOrderStaleEvent : OsEvent
{
    public ServiceOrderStaleEvent(OsContexto exemplo, int quantidade, int horas)
        : base(OsEventKeys.Stale, exemplo, avisaCliente: false, ajuste: v =>
        {
            v["resumo.qtdParadas"] = quantidade;
            v["resumo.horas"] = horas;
            var extras = exemplo.UsuariosExtras(mecanico: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        })
    {
    }
}

/// <summary>T28/T29 — reabertura ou cancelamento desfeito (ActivityLog em destaque).</summary>
public sealed record ServiceOrderReopenedEvent : OsEvent
{
    public ServiceOrderReopenedEvent(OsContexto os, Guid? actorId, string justificativa)
        : base(OsEventKeys.Reopened, os, avisaCliente: false, ajuste: v =>
        {
            v["os.motivo"] = justificativa;
            var extras = os.UsuariosExtras(mecanico: true);
            if (extras.Length > 0) v[DomainEventKeys.DestinatariosUsuarios] = extras;
        })
    {
    }
}
