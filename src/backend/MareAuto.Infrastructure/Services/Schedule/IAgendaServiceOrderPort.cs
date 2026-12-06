using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Schedule;

/// <summary>
/// PORTA DA AGENDA PARA O MÓDULO <c>os</c>. A agenda precisa criar, vincular e mover ordens de
/// serviço (T02, T04, T07 e T08 de DOMINIO §3), mas <c>ServiceOrder</c> e <c>IServiceOrderService</c>
/// são do módulo <c>os</c> e a regra de propriedade (PLANO §3) proíbe referenciá-los daqui.
///
/// Então a agenda declara o MÍNIMO de que precisa nesta interface e o integrador escreve um
/// adaptador que a liga ao <c>IServiceOrderService</c> real. Enquanto o adaptador não existe, vale a
/// implementação <see cref="AgendaServiceOrderPortIndisponivel"/> (registrada com
/// <c>TryAddScoped</c>): leituras devolvem vazio e mutações devolvem um erro claro em pt-BR, em vez
/// de uma exceção obscura.
///
/// Contrato que o adaptador DEVE respeitar:
/// <list type="number">
/// <item>tudo roda no MESMO <c>AppDbContext</c>/transação do chamador — nada de <c>SaveChanges</c>
///   próprio nem de transação nova; a agenda chama <c>IUnitOfWork.CommitAsync</c> no fim;</item>
/// <item>o adaptador NÃO publica <c>appointment.created</c> (a agenda publica, uma vez só); ele
///   publica os eventos da OS que a transição exigir (<c>service_order.checked_in</c> em T07,
///   <c>service_order.cancelled</c> em T08);</item>
/// <item>o adaptador grava o <c>ServiceOrderStatusHistory</c> e o <c>ActivityLog</c> da OS; a agenda
///   grava o do agendamento.</item>
/// </list>
/// </summary>
public interface IAgendaServiceOrderPort
{
    /// <summary>
    /// <c>false</c> na implementação indisponível. A agenda usa isto para só recusar a operação que
    /// realmente depende da OS (agendar com cliente+veículo), deixando passar o agendamento avulso.
    /// </summary>
    bool Disponivel { get; }

    /// <summary>
    /// OS aberta (qualquer status que não seja <c>Delivered</c>/<c>Cancelled</c>) do veículo, para a
    /// agenda responder <c>409 os_aberta_para_veiculo</c> e o front oferecer "Agendar nesta OS"
    /// (API §10). <c>null</c> = veículo livre.
    /// </summary>
    Task<AgendaOsAberta?> OsAbertaDoVeiculoAsync(Guid tenantId, Guid veiculoId, CancellationToken ct);

    /// <summary>
    /// Garante a OS do agendamento, sem nunca criar uma segunda para o mesmo veículo:
    /// <list type="bullet">
    /// <item><paramref name="osId"/> informado (OS em <c>Contact</c>) → aplica <b>T04</b>
    ///   (<c>Contact → Scheduled</c>) na OS existente e devolve o id dela;</item>
    /// <item><paramref name="osId"/> nulo → aplica <b>T02</b> e cria a OS em <c>Scheduled</c>.</item>
    /// </list>
    /// </summary>
    Task<AgendaOsResultado> GarantirOsAgendadaAsync(AgendaOsContexto contexto, Guid? osId, CancellationToken ct);

    /// <summary>
    /// <b>T07</b> (<c>Scheduled → CheckedIn</c>) quando o cliente chega e a OS já existe. Devolve a
    /// OS para a tela abrir o check-in; recusa (com código <c>transicao_invalida</c>) quando a OS
    /// não está mais em <c>Scheduled</c>.
    /// </summary>
    Task<AgendaOsResultado> AplicarChegadaAsync(Guid tenantId, Guid osId, Guid agendamentoId, Guid? actorId, CancellationToken ct);

    /// <summary>
    /// <b>T08</b> (<c>Scheduled → Cancelled</c>) quando o agendamento é cancelado ou vira no-show.
    /// <paramref name="motivo"/> é o código do motivo (<c>no_show</c>, <c>cliente_desistiu</c>,
    /// <c>outro</c>). Falha não deve impedir o cancelamento do agendamento: a agenda registra o
    /// aviso e segue.
    /// </summary>
    Task<AgendaOsResultado> CancelarOsDoAgendamentoAsync(
        Guid tenantId, Guid osId, string motivo, string? observacao, Guid? actorId, CancellationToken ct);

    /// <summary>
    /// Número, status e se dá para "Dar entrada" das OS vinculadas aos agendamentos de um período —
    /// é o que o card da agenda mostra (<c>osNumero</c>, <c>podeDarEntrada</c>). Ids sem OS
    /// simplesmente não aparecem no dicionário.
    /// </summary>
    Task<IReadOnlyDictionary<Guid, AgendaOsResumo>> ResumosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> osIds, CancellationToken ct);

    /// <summary>
    /// Quantas OS abertas há em cada status, para a segunda metade do <c>team.daily_agenda</c>
    /// ("No pátio: 3 em execução, 1 aguardando peças" — NOTIFICACOES §6). Vazio = sem informação,
    /// e o resumo sai só com a agenda.
    /// </summary>
    Task<IReadOnlyDictionary<ServiceOrderStatus, int>> PatioPorStatusAsync(Guid tenantId, CancellationToken ct);
}

/// <summary>
/// O que a OS precisa saber do agendamento para nascer (T02) ou ser movida (T04). Tudo em tipos da
/// fundação ou do próprio módulo agenda — nenhum tipo do módulo <c>os</c>.
/// </summary>
public sealed record AgendaOsContexto(
    Guid TenantId,
    Guid AgendamentoId,
    Guid ClienteId,
    Guid VeiculoId,
    DateOnly Data,
    TimeOnly Inicio,
    int Minutos,
    Guid? BaiaId,
    Guid? MecanicoId,
    Guid? FilialId,
    IReadOnlyList<Guid> ServicoIds,
    string Motivo,
    AppointmentSource Origem,
    Guid? ActorId)
{
    /// <summary>Instante local do início, para a OS gravar o prazo prometido se quiser.</summary>
    public DateTime InicioLocal => Data.ToDateTime(Inicio);
}

/// <summary>OS já aberta para o veículo (o que o <c>409 os_aberta_para_veiculo</c> devolve).</summary>
public sealed record AgendaOsAberta(Guid Id, int Numero, ServiceOrderStatus Status);

/// <summary>Resumo da OS vinculada, para o card da agenda.</summary>
public sealed record AgendaOsResumo(Guid Id, int Numero, ServiceOrderStatus Status, bool PodeDarEntrada);

/// <summary>
/// Resposta das operações da porta. <see cref="Codigo"/> usa os códigos de API §24
/// (<c>transicao_invalida</c>, <c>nao_encontrado</c>…) para o endpoint repassar o HTTP certo.
/// </summary>
public sealed record AgendaOsResultado(Guid? OsId, int? Numero, string? Erro = null, string? Codigo = null)
{
    public bool Ok => Erro is null;

    public static AgendaOsResultado Sucesso(Guid osId, int? numero = null) => new(osId, numero);

    public static AgendaOsResultado Falha(string erro, string codigo) => new(null, null, erro, codigo);
}
