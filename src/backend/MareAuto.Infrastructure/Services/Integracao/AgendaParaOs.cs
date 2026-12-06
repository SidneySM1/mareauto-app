using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Schedule;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Integracao;

/// <summary>
/// Liga a agenda ao módulo de ordens de serviço: implementa a porta que a agenda declarou
/// (<see cref="IAgendaServiceOrderPort"/>) chamando o <see cref="IServiceOrderService"/>.
/// </summary>
/// <remarks>
/// ── POR QUE ESTE ARQUIVO EXISTE, E POR QUE É DO INTEGRADOR ──────────────────
///
/// `agenda` e `os` foram escritos ao mesmo tempo, e as regras de propriedade impedem um de
/// referenciar o outro. A agenda então declarou o MÍNIMO de que precisa — uma porta com seis
/// métodos — e registrou uma implementação que só responde "o módulo de ordens de serviço ainda
/// não está ligado". Este adaptador é o que troca aquela resposta pelo comportamento real, e ele
/// mora aqui, em `Services/Integracao`, porque não pertence a nenhum dos dois: é a costura.
///
/// ── AS QUATRO REGRAS DO CONTRATO QUE A AGENDA ESCREVEU ──────────────────────
///
/// 1. MESMA TRANSAÇÃO do chamador: nada de `SaveChanges` nem transação própria aqui. Quem confirma
///    é a agenda, com `IUnitOfWork.CommitAsync`, depois de gravar o próprio agendamento. É isso que
///    faz "agendar" ser um ato só: ou nascem o agendamento e a OS, ou não nasce nenhum dos dois.
/// 2. O adaptador NÃO publica `appointment.created` — quem publica é a agenda, uma vez só. Aqui
///    saem apenas os eventos da transição da OS, que o próprio `ServiceOrderService` dispara.
/// 3. Histórico de status e auditoria DA OS são do serviço de OS; o do agendamento é da agenda.
/// 4. O `Codigo` devolvido usa os códigos de `API.md` §24, porque a agenda os traduz em HTTP
///    (`transicao_invalida` vira 409, o resto vira 400).
/// </remarks>
public sealed class AgendaParaOs : IAgendaServiceOrderPort
{
    private readonly AppDbContext _db;
    private readonly IServiceOrderService _os;

    public AgendaParaOs(AppDbContext db, IServiceOrderService os)
    {
        _db = db;
        _os = os;
    }

    public bool Disponivel => true;

    public async Task<AgendaOsAberta?> OsAbertaDoVeiculoAsync(Guid tenantId, Guid veiculoId, CancellationToken ct)
    {
        var abertos = Domain.ServiceOrders.ServiceOrderStateMachine.Abertos;
        var os = await _db.ServiceOrders
            .Where(o => o.TenantId == tenantId && o.VehicleId == veiculoId && abertos.Contains(o.Status))
            .OrderByDescending(o => o.CreatedAt)
            .Select(o => new AgendaOsAberta(o.Id, o.Number, o.Status))
            .FirstOrDefaultAsync(ct);
        return os;
    }

    public async Task<AgendaOsResultado> GarantirOsAgendadaAsync(AgendaOsContexto contexto, Guid? osId, CancellationToken ct)
    {
        // `OsId` preenchido significa T04 (a OS já existe em Contato e passa a Agendada); nulo
        // significa T02 (nasce Agendada). Quem sabe disso é o serviço de OS — aqui só repassamos.
        var r = await _os.GarantirOsAgendadaAsync(new OsDeAgendamento(
            TenantId: contexto.TenantId,
            AppointmentId: contexto.AgendamentoId,
            CustomerId: contexto.ClienteId,
            VehicleId: contexto.VeiculoId,
            OsId: osId,
            Queixa: contexto.Motivo,
            // O prazo prometido sai do fim da janela agendada: é a hora em que a oficina se
            // comprometeu a estar com o carro na mão, e é o que o alerta de atraso usa.
            PrazoPrometido: contexto.InicioLocal.AddMinutes(contexto.Minutos),
            MecanicoId: contexto.MecanicoId,
            BaiaId: contexto.BaiaId,
            BranchId: contexto.FilialId,
            AtorId: contexto.ActorId), ct);

        return Converter(r.Os, r.Erro);
    }

    public async Task<AgendaOsResultado> AplicarChegadaAsync(Guid tenantId, Guid osId, Guid agendamentoId, Guid? actorId, CancellationToken ct)
    {
        // T07: Agendada → Recebida. `Papel` nulo marca ator sistema; a agenda já conferiu a
        // permissão `os.criar` de quem clicou em "Chegou".
        var r = await _os.AplicarTransicaoAsync(new PedidoDeTransicao(
            TenantId: tenantId,
            OsId: osId,
            Para: ServiceOrderStatus.CheckedIn,
            Dados: new DadosDaTransicao(Papel: null, AtorId: actorId, AppointmentId: agendamentoId)), ct);

        return Converter(r.Os, r.Erro);
    }

    public async Task<AgendaOsResultado> CancelarOsDoAgendamentoAsync(
        Guid tenantId, Guid osId, string motivo, string? observacao, Guid? actorId, CancellationToken ct)
    {
        var r = await _os.AplicarTransicaoAsync(new PedidoDeTransicao(
            TenantId: tenantId,
            OsId: osId,
            Para: ServiceOrderStatus.Cancelled,
            Dados: new DadosDaTransicao(Papel: null, AtorId: actorId, Motivo: motivo, Justificativa: observacao)), ct);

        return Converter(r.Os, r.Erro);
    }

    public async Task<IReadOnlyDictionary<Guid, AgendaOsResumo>> ResumosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> osIds, CancellationToken ct)
    {
        if (osIds.Count == 0) return new Dictionary<Guid, AgendaOsResumo>();

        var linhas = await _db.ServiceOrders
            .Where(o => o.TenantId == tenantId && osIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Number, o.Status })
            .ToListAsync(ct);

        // "Pode dar entrada" é só na OS agendada: é o botão "Chegou" da agenda.
        return linhas.ToDictionary(
            l => l.Id,
            l => new AgendaOsResumo(l.Id, l.Number, l.Status, l.Status == ServiceOrderStatus.Scheduled));
    }

    public async Task<IReadOnlyDictionary<ServiceOrderStatus, int>> PatioPorStatusAsync(Guid tenantId, CancellationToken ct)
    {
        var noPatio = Domain.ServiceOrders.ServiceOrderStateMachine.NoPatio;
        var linhas = await _db.ServiceOrders
            .Where(o => o.TenantId == tenantId && noPatio.Contains(o.Status))
            .GroupBy(o => o.Status)
            .Select(g => new { Status = g.Key, Qtd = g.Count() })
            .ToListAsync(ct);

        return linhas.ToDictionary(l => l.Status, l => l.Qtd);
    }

    /// <summary>Resultado do serviço de OS no formato que a agenda espera.</summary>
    private static AgendaOsResultado Converter(ServiceOrder? os, OsErro? erro) =>
        erro is not null
            ? AgendaOsResultado.Falha(erro.Mensagem, erro.Code)
            : os is not null
                ? AgendaOsResultado.Sucesso(os.Id, os.Number)
                // Não deveria acontecer: sem erro e sem OS. Falha nomeada é melhor que
                // devolver sucesso com id vazio, que quebraria depois e longe daqui.
                : AgendaOsResultado.Falha("A ordem de serviço não foi devolvida pelo módulo de OS.", "erro_interno");
}
