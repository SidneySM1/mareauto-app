using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Schedule;

/// <summary>
/// Implementação padrão de <see cref="IAgendaServiceOrderPort"/> para quando o módulo <c>os</c>
/// ainda não está ligado (registrada com <c>TryAddScoped</c> em <c>AddAgenda()</c>, então o
/// adaptador real do integrador vence sem precisar remover nada).
///
/// Leitura degrada em silêncio (sem OS para listar, nenhum veículo tem OS aberta) para a agenda
/// funcionar inteira no agendamento avulso; mutação devolve erro explícito em pt-BR, porque criar
/// um agendamento "com OS" que não criou OS seria pior do que recusar.
/// </summary>
public sealed class AgendaServiceOrderPortIndisponivel : IAgendaServiceOrderPort
{
    public const string Codigo = "os_nao_disponivel";

    public const string Mensagem =
        "O módulo de ordens de serviço ainda não está ligado, então não dá para abrir a OS deste agendamento. " +
        "Marque o horário só com nome e telefone e dê entrada quando o cliente chegar.";

    public bool Disponivel => false;

    public Task<AgendaOsAberta?> OsAbertaDoVeiculoAsync(Guid tenantId, Guid veiculoId, CancellationToken ct) =>
        Task.FromResult<AgendaOsAberta?>(null);

    public Task<AgendaOsResultado> GarantirOsAgendadaAsync(AgendaOsContexto contexto, Guid? osId, CancellationToken ct) =>
        Task.FromResult(AgendaOsResultado.Falha(Mensagem, Codigo));

    public Task<AgendaOsResultado> AplicarChegadaAsync(
        Guid tenantId, Guid osId, Guid agendamentoId, Guid? actorId, CancellationToken ct) =>
        Task.FromResult(AgendaOsResultado.Falha(Mensagem, Codigo));

    public Task<AgendaOsResultado> CancelarOsDoAgendamentoAsync(
        Guid tenantId, Guid osId, string motivo, string? observacao, Guid? actorId, CancellationToken ct) =>
        Task.FromResult(AgendaOsResultado.Falha(Mensagem, Codigo));

    public Task<IReadOnlyDictionary<Guid, AgendaOsResumo>> ResumosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> osIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, AgendaOsResumo>>(new Dictionary<Guid, AgendaOsResumo>());

    public Task<IReadOnlyDictionary<ServiceOrderStatus, int>> PatioPorStatusAsync(Guid tenantId, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<ServiceOrderStatus, int>>(new Dictionary<ServiceOrderStatus, int>());
}
