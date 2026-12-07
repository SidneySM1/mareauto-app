using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Schedule;

/// <summary>Pedido de novo agendamento (corpo do <c>POST /api/agenda</c>, API §10).</summary>
public sealed record NovoAgendamento(
    Guid TenantId,
    DateOnly Data,
    TimeOnly Inicio,
    int Minutos,
    Guid? OsId = null,
    Guid? ClienteId = null,
    Guid? VeiculoId = null,
    string? ContatoNome = null,
    string? ContatoTelefone = null,
    IReadOnlyList<Guid>? ServicoIds = null,
    Guid? BaiaId = null,
    Guid? MecanicoId = null,
    Guid? FilialId = null,
    string? Motivo = null,
    AppointmentSource Origem = AppointmentSource.Phone,
    string? Observacao = null,
    bool EnviarConfirmacao = true,
    bool Forcar = false,
    bool PodeSobreReservar = false);

/// <summary>Edição/reagendamento (corpo do <c>PUT /api/agenda/{id}</c>).</summary>
public sealed record EdicaoDeAgendamento(
    DateOnly? Data = null,
    TimeOnly? Inicio = null,
    int? Minutos = null,
    Guid? BaiaId = null,
    bool LimparBaia = false,
    Guid? MecanicoId = null,
    bool LimparMecanico = false,
    IReadOnlyList<Guid>? ServicoIds = null,
    string? Motivo = null,
    string? Observacao = null,
    uint? RowVersion = null,
    bool Forcar = false,
    bool PodeSobreReservar = false);

/// <summary>
/// Resultado de qualquer operação do serviço. Não lança para erro de regra: devolve
/// <see cref="Erro"/> + <see cref="Codigo"/> + <see cref="Status"/> e o endpoint vira isso no HTTP
/// de API §24 — assim a regra de negócio fica num lugar só e o endpoint só traduz.
/// </summary>
public sealed class ResultadoDaAgenda
{
    public Appointment? Agendamento { get; init; }
    public List<string> Avisos { get; init; } = [];
    public string? Erro { get; init; }
    public string? Codigo { get; init; }
    public int Status { get; init; } = StatusOk;
    public Dictionary<string, string> Campos { get; init; } = [];

    /// <summary>Extras da resposta: <c>osId</c>, <c>osNumero</c>, <c>wizardUrl</c>.</summary>
    public Guid? OsId { get; init; }
    public int? OsNumero { get; init; }
    public string? WizardUrl { get; init; }

    public const int StatusOk = 200;

    public bool Ok => Erro is null;

    public static ResultadoDaAgenda Falha(string erro, string codigo, int status) =>
        new() { Erro = erro, Codigo = codigo, Status = status };

    public static ResultadoDaAgenda Validacao(Dictionary<string, string> campos) =>
        new()
        {
            Erro = "Confira os campos destacados.",
            Codigo = "validacao",
            Status = 400,
            Campos = campos,
        };
}

/// <summary>
/// Regras de agendamento (PLANO §3.9; AGE-02; decisão 16 do PLANO). O que este serviço garante:
/// <list type="bullet">
/// <item>agendamento com cliente+veículo cria (ou vincula) a OS pela porta
///   <see cref="IAgendaServiceOrderPort"/> — T02 sem <c>osId</c>, T04 com <c>osId</c>, nunca duas OS
///   para o mesmo veículo;</item>
/// <item>agendamento só com nome e telefone NÃO cria OS: ela nasce quando alguém "dá entrada";</item>
/// <item>"Chegou" aplica T07 quando a OS existe e devolve a URL do wizard quando não existe;</item>
/// <item>conflito de baia/mecânico/bloqueio/horário vira aviso; sobre-reservar exige
///   <c>agenda.sobre_reservar</c> ou confirmação explícita (<c>forcar</c>).</item>
/// </list>
/// Nada é salvo aqui: quem chama confirma com <c>IUnitOfWork.CommitAsync</c>, para a OS, o
/// agendamento, o <c>ActivityLog</c> e os eventos entrarem na MESMA transação (NOTIFICACOES §7).
/// </summary>
public interface IAppointmentService
{
    Task<ResultadoDaAgenda> CriarAsync(NovoAgendamento pedido, Guid? actorId, CancellationToken ct);

    Task<ResultadoDaAgenda> AtualizarAsync(Guid tenantId, Guid id, EdicaoDeAgendamento pedido, Guid? actorId, CancellationToken ct);

    Task<ResultadoDaAgenda> ConfirmarAsync(Guid tenantId, Guid id, Guid? actorId, CancellationToken ct);

    /// <summary>"Chegou": T07 quando há OS; senão devolve <c>wizardUrl</c> para a Nova entrada.</summary>
    Task<ResultadoDaAgenda> ChegouAsync(Guid tenantId, Guid id, Guid? actorId, CancellationToken ct);

    Task<ResultadoDaAgenda> NaoCompareceuAsync(Guid tenantId, Guid id, Guid? actorId, CancellationToken ct);

    Task<ResultadoDaAgenda> CancelarAsync(Guid tenantId, Guid id, string? motivo, Guid? actorId, CancellationToken ct);

    /// <summary>
    /// <c>rowVersion</c> do agendamento (coluna de sistema <c>xmin</c>, API §0); <c>null</c> fora do
    /// PostgreSQL ou para entidade não rastreada. O <c>PUT</c> exige o mesmo valor de volta.
    /// </summary>
    uint? RowVersionDe(Appointment agendamento);

    /// <summary>Duração sugerida pela soma de <c>StandardMinutes</c> dos serviços, arredondada para a grade de 30 min.</summary>
    Task<int> DuracaoSugeridaAsync(Guid tenantId, IReadOnlyCollection<Guid>? servicoIds, CancellationToken ct);
}

public sealed class AppointmentService : IAppointmentService
{
    /// <summary>Motivos de cancelamento aceitos (DOMINIO §3, T08).</summary>
    public const string MotivoNoShow = "no_show";
    public const string MotivoDesistiu = "cliente_desistiu";
    public const string MotivoOutro = "outro";

    public const int MinimoDeMinutos = 15;
    public const int MaximoDeMinutos = 12 * 60;

    private readonly AppDbContext _db;
    private readonly IAvailabilityService _disponibilidade;
    private readonly IAgendaServiceOrderPort _os;
    private readonly IActivityLogger _log;

    public AppointmentService(
        AppDbContext db, IAvailabilityService disponibilidade, IAgendaServiceOrderPort os, IActivityLogger log)
    {
        _db = db;
        _disponibilidade = disponibilidade;
        _os = os;
        _log = log;
    }

    // ───────────────────────── Criar ─────────────────────────

    public async Task<ResultadoDaAgenda> CriarAsync(NovoAgendamento p, Guid? actorId, CancellationToken ct)
    {
        var campos = new Dictionary<string, string>();

        var minutos = p.Minutos > 0 ? p.Minutos : await DuracaoSugeridaAsync(p.TenantId, p.ServicoIds, ct);
        if (minutos is < MinimoDeMinutos or > MaximoDeMinutos)
            campos["minutos"] = $"A duração deve ficar entre {MinimoDeMinutos} minutos e {MaximoDeMinutos / 60} horas.";

        if (p.Data < DateOnly.FromDateTime(DateTime.UtcNow).AddYears(-1) || p.Data > DateOnly.FromDateTime(DateTime.UtcNow).AddYears(2))
            campos["data"] = "Confira a data do agendamento.";

        // Identificação: ou cliente+veículo cadastrados, ou nome+telefone (RN-01).
        var temCadastro = p.ClienteId is not null && p.VeiculoId is not null;
        var nome = p.ContatoNome?.Trim();
        var telefone = Telefone.Normalizar(p.ContatoTelefone);
        var temContato = !string.IsNullOrWhiteSpace(nome) && !string.IsNullOrWhiteSpace(telefone);

        if (!temCadastro && !temContato)
        {
            if (p.ClienteId is not null && p.VeiculoId is null)
                campos["veiculoId"] = "Escolha o veículo do cliente.";
            else if (!string.IsNullOrWhiteSpace(nome) && string.IsNullOrWhiteSpace(telefone))
                campos["contatoTelefone"] = "Informe um telefone válido com DDD.";
            else
                campos["clienteId"] = "Escolha o cliente e o veículo, ou informe nome e telefone.";
        }

        if (p.OsId is not null && !temCadastro)
            campos["clienteId"] = "Para agendar numa OS existente, escolha o cliente e o veículo dela.";

        if (campos.Count > 0) return ResultadoDaAgenda.Validacao(campos);

        // Cliente, veículo, baia e mecânico têm de ser desta oficina.
        var (cliente, veiculo, erroDeVinculo) = await CarregarVinculosAsync(p.TenantId, p.ClienteId, p.VeiculoId, ct);
        if (erroDeVinculo is not null) return erroDeVinculo;
        if (await RecursoInvalidoAsync(p.TenantId, p.BaiaId, p.MecanicoId, ct) is { } erroRecurso) return erroRecurso;

        var motivo = MotivoFinal(p.Motivo, await NomesDeServicoAsync(p.TenantId, p.ServicoIds, ct));
        if (motivo.Length == 0)
            return ResultadoDaAgenda.Validacao(new Dictionary<string, string> { ["motivo"] = "Diga o motivo do agendamento." });

        // ── Conflitos (AGE-01) ─────────────────────────────────────────────
        var conflitos = await _disponibilidade.ConflitosAsync(
            new ConsultaDeConflito(p.TenantId, p.Data, p.Inicio, minutos, p.BaiaId, p.MecanicoId, p.FilialId), ct);
        if (BloqueiaPorConflito(conflitos, p.Forcar, p.PodeSobreReservar) is { } erroConflito) return erroConflito;

        // ── OS aberta para o veículo (409 os_aberta_para_veiculo) ──────────
        if (temCadastro && p.OsId is null)
        {
            var aberta = await _os.OsAbertaDoVeiculoAsync(p.TenantId, p.VeiculoId!.Value, ct);
            if (aberta is not null)
                return new ResultadoDaAgenda
                {
                    Erro = $"Este veículo já tem a OS #{aberta.Numero} aberta. Agende nela em vez de abrir outra.",
                    Codigo = CodigosDaAgenda.OsAbertaParaVeiculo,
                    Status = 409,
                    OsId = aberta.Id,
                    OsNumero = aberta.Numero,
                };
        }

        var agendamento = new Appointment
        {
            TenantId = p.TenantId,
            CustomerId = temCadastro ? p.ClienteId : null,
            VehicleId = temCadastro ? p.VeiculoId : null,
            // Nome/telefone avulsos só quando NÃO há cadastro (DOMINIO §2.9).
            ContactName = temCadastro ? null : nome,
            ContactPhone = temCadastro ? null : telefone,
            BayId = p.BaiaId,
            MechanicId = p.MecanicoId,
            BranchId = p.FilialId,
            Date = p.Data,
            StartTime = p.Inicio,
            EndTime = AvailabilityService.Somar(p.Inicio, minutos),
            EstimatedMinutes = minutos,
            Status = AppointmentStatus.Scheduled,
            Reason = motivo,
            ServiceCatalogItemIds = (p.ServicoIds ?? []).Distinct().ToArray(),
            Source = p.Origem,
            Notes = Limpar(p.Observacao),
        };
        _db.Appointments.Add(agendamento);

        // ── OS: T02 (nova) ou T04 (vincula a OS em Contato) ────────────────
        int? osNumero = null;
        if (temCadastro)
        {
            if (!_os.Disponivel)
                return ResultadoDaAgenda.Falha(
                    AgendaServiceOrderPortIndisponivel.Mensagem, AgendaServiceOrderPortIndisponivel.Codigo, 503);

            var contexto = new AgendaOsContexto(
                p.TenantId, agendamento.Id, p.ClienteId!.Value, p.VeiculoId!.Value,
                p.Data, p.Inicio, minutos, p.BaiaId, p.MecanicoId, p.FilialId,
                agendamento.ServiceCatalogItemIds, motivo, p.Origem, actorId);

            var resultado = await _os.GarantirOsAgendadaAsync(contexto, p.OsId, ct);
            if (!resultado.Ok)
                return ResultadoDaAgenda.Falha(resultado.Erro!, resultado.Codigo ?? CodigosDaAgenda.OsNaoDisponivel,
                    resultado.Codigo == CodigosDeErro.TransicaoInvalida ? 409 : 400);

            agendamento.ServiceOrderId = resultado.OsId;
            osNumero = resultado.Numero;
        }

        _log.Log(nameof(Appointment), agendamento.Id, "agenda.agendamento.criado", new
        {
            data = p.Data,
            inicio = p.Inicio.ToString("HH\\:mm"),
            minutos,
            clienteId = agendamento.CustomerId,
            veiculoId = agendamento.VehicleId,
            contato = agendamento.CustomerId is null ? agendamento.ContactName : null,
            osId = agendamento.ServiceOrderId,
            baiaId = p.BaiaId,
            mecanicoId = p.MecanicoId,
            origem = p.Origem.ToString(),
            conflitos = conflitos.Select(x => x.Mensagem).ToArray(),
        });

        // appointment.created é SEMPRE da agenda (a porta não republica) — NOTIFICACOES §3.
        if (p.EnviarConfirmacao)
            _db.AddEvent(new AppointmentCreatedEvent(
                p.TenantId, agendamento.Id, agendamento.CustomerId, actorId,
                Variaveis(agendamento, veiculo, motivo, osNumero)));

        return new ResultadoDaAgenda
        {
            Agendamento = agendamento,
            Avisos = conflitos.Select(x => x.Mensagem).ToList(),
            OsId = agendamento.ServiceOrderId,
            OsNumero = osNumero,
        };
    }

    // ───────────────────────── Atualizar (remarcar/editar) ─────────────────────────

    public async Task<ResultadoDaAgenda> AtualizarAsync(
        Guid tenantId, Guid id, EdicaoDeAgendamento p, Guid? actorId, CancellationToken ct)
    {
        var agendamento = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (agendamento is null) return NaoEncontrado();

        if (agendamento.Status is AppointmentStatus.Cancelled or AppointmentStatus.NoShow)
            return ResultadoDaAgenda.Falha(
                "Este agendamento foi encerrado. Crie um novo horário em vez de editar este.",
                CodigosDeErro.TransicaoInvalida, 409);

        if (ConferirRowVersion(agendamento, p.RowVersion) is { } conflitoEdicao) return conflitoEdicao;

        var servicoIds = p.ServicoIds?.Distinct().ToArray() ?? agendamento.ServiceCatalogItemIds;
        var data = p.Data ?? agendamento.Date;
        var inicio = p.Inicio ?? agendamento.StartTime;
        var minutos = p.Minutos ?? agendamento.EstimatedMinutes;
        if (p.Minutos is null && p.ServicoIds is not null)
            minutos = await DuracaoSugeridaAsync(tenantId, servicoIds, ct);

        if (minutos is < MinimoDeMinutos or > MaximoDeMinutos)
            return ResultadoDaAgenda.Validacao(new Dictionary<string, string>
            {
                ["minutos"] = $"A duração deve ficar entre {MinimoDeMinutos} minutos e {MaximoDeMinutos / 60} horas.",
            });

        var baiaId = p.LimparBaia ? null : p.BaiaId ?? agendamento.BayId;
        var mecanicoId = p.LimparMecanico ? null : p.MecanicoId ?? agendamento.MechanicId;
        if (await RecursoInvalidoAsync(tenantId, baiaId, mecanicoId, ct) is { } erroRecurso) return erroRecurso;

        var conflitos = await _disponibilidade.ConflitosAsync(
            new ConsultaDeConflito(tenantId, data, inicio, minutos, baiaId, mecanicoId, agendamento.BranchId, id), ct);
        if (BloqueiaPorConflito(conflitos, p.Forcar, p.PodeSobreReservar) is { } erroConflito) return erroConflito;

        var mudouHorario = data != agendamento.Date || inicio != agendamento.StartTime || minutos != agendamento.EstimatedMinutes;
        var antes = new
        {
            data = agendamento.Date,
            inicio = agendamento.StartTime.ToString("HH\\:mm"),
            minutos = agendamento.EstimatedMinutes,
            baiaId = agendamento.BayId,
            mecanicoId = agendamento.MechanicId,
        };

        agendamento.Date = data;
        agendamento.StartTime = inicio;
        agendamento.EstimatedMinutes = minutos;
        agendamento.EndTime = AvailabilityService.Somar(inicio, minutos);
        agendamento.BayId = baiaId;
        agendamento.MechanicId = mecanicoId;
        agendamento.ServiceCatalogItemIds = servicoIds;
        if (p.Motivo is not null)
        {
            var motivo = MotivoFinal(p.Motivo, await NomesDeServicoAsync(tenantId, servicoIds, ct));
            if (motivo.Length == 0)
                return ResultadoDaAgenda.Validacao(new Dictionary<string, string> { ["motivo"] = "Diga o motivo do agendamento." });
            agendamento.Reason = motivo;
        }
        if (p.Observacao is not null) agendamento.Notes = Limpar(p.Observacao);

        // Remarcado pela oficina: o ASSENTO do link público era do horário antigo. Zerar é seguro —
        // a capacidade da faixa pública conta TODO agendamento ativo que a cruza, com assento ou sem.
        if (mudouHorario) agendamento.PublicBookingSlotKey = null;

        // Remarcar derruba a confirmação: o cliente confirmou o horário anterior.
        if (mudouHorario && agendamento.Status == AppointmentStatus.Confirmed)
        {
            agendamento.Status = AppointmentStatus.Scheduled;
            agendamento.ConfirmedAt = null;
            agendamento.ReminderSentAt = null;
        }

        _log.Log(nameof(Appointment), agendamento.Id, "agenda.agendamento.editado", new
        {
            antes,
            depois = new
            {
                data = agendamento.Date,
                inicio = agendamento.StartTime.ToString("HH\\:mm"),
                minutos = agendamento.EstimatedMinutes,
                baiaId = agendamento.BayId,
                mecanicoId = agendamento.MechanicId,
            },
            conflitos = conflitos.Select(x => x.Mensagem).ToArray(),
        });

        // Só avisa o cliente quando o horário mudou de verdade (trocar a baia não é notícia para ele).
        if (mudouHorario)
        {
            var veiculo = await VeiculoAsync(tenantId, agendamento.VehicleId, ct);
            _db.AddEvent(new AppointmentRescheduledOrCancelledEvent(
                tenantId, agendamento.Id, agendamento.CustomerId, actorId,
                Variaveis(agendamento, veiculo, agendamento.Reason, null,
                    AppointmentRescheduledOrCancelledEvent.AcaoRemarcado)));
        }

        return new ResultadoDaAgenda
        {
            Agendamento = agendamento,
            Avisos = conflitos.Select(x => x.Mensagem).ToList(),
            OsId = agendamento.ServiceOrderId,
        };
    }

    // ───────────────────────── Confirmar ─────────────────────────

    public async Task<ResultadoDaAgenda> ConfirmarAsync(Guid tenantId, Guid id, Guid? actorId, CancellationToken ct)
    {
        var agendamento = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (agendamento is null) return NaoEncontrado();

        if (agendamento.Status == AppointmentStatus.Confirmed)
            return new ResultadoDaAgenda { Agendamento = agendamento };

        if (agendamento.Status != AppointmentStatus.Scheduled)
            return ResultadoDaAgenda.Falha(
                "Só dá para confirmar um agendamento que ainda está marcado.", CodigosDeErro.TransicaoInvalida, 409);

        // Pedido do link público no modo manual: o cliente marcou sozinho e NINGUÉM confirmou com
        // ele ainda — `appointment.created` (o "Agendado ✅" que vai no WhatsApp dele) não saiu na
        // chegada do pedido justamente para não prometer horário que a oficina não olhou. Sai agora.
        var pedidoPublicoPendente = agendamento.PedidoPublico && agendamento.ConfirmedAt is null;

        agendamento.Status = AppointmentStatus.Confirmed;
        agendamento.ConfirmedAt = DateTime.UtcNow;

        _log.Log(nameof(Appointment), agendamento.Id, "agenda.agendamento.confirmado",
            new
            {
                data = agendamento.Date,
                inicio = agendamento.StartTime.ToString("HH\\:mm"),
                pedidoPublico = agendamento.PedidoPublico,
            });

        var veiculo = await VeiculoAsync(tenantId, agendamento.VehicleId, ct);
        var vars = Variaveis(agendamento, veiculo, agendamento.Reason, null);

        if (pedidoPublicoPendente)
            _db.AddEvent(new AppointmentCreatedEvent(tenantId, agendamento.Id, agendamento.CustomerId, actorId, vars));

        _db.AddEvent(new AppointmentConfirmedEvent(
            tenantId, agendamento.Id, agendamento.CustomerId, actorId, vars));

        return new ResultadoDaAgenda { Agendamento = agendamento, OsId = agendamento.ServiceOrderId };
    }

    // ───────────────────────── Chegou (T07 ou wizard) ─────────────────────────

    public async Task<ResultadoDaAgenda> ChegouAsync(Guid tenantId, Guid id, Guid? actorId, CancellationToken ct)
    {
        var agendamento = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (agendamento is null) return NaoEncontrado();

        if (agendamento.Status is AppointmentStatus.Cancelled or AppointmentStatus.NoShow)
            return ResultadoDaAgenda.Falha(
                "Este agendamento foi encerrado. Faça uma nova entrada para receber o veículo.",
                CodigosDeErro.TransicaoInvalida, 409);

        var jaChegou = agendamento.Status == AppointmentStatus.Arrived;
        agendamento.Status = AppointmentStatus.Arrived;
        agendamento.ArrivedAt ??= DateTime.UtcNow;

        // Sem OS vinculada (agendamento só com nome e telefone): o wizard de Nova entrada cria tudo
        // em CheckedIn (T03) com os dados do agendamento pré-preenchidos.
        if (agendamento.ServiceOrderId is null)
        {
            if (!jaChegou)
                _log.Log(nameof(Appointment), agendamento.Id, "agenda.agendamento.chegou",
                    new { semOs = true, contato = agendamento.ContactName });

            return new ResultadoDaAgenda
            {
                Agendamento = agendamento,
                WizardUrl = $"/os/nova?agendamento={agendamento.Id}",
            };
        }

        // Com OS: T07 (Scheduled → CheckedIn) na OS existente, sem criar outra.
        var resultado = await _os.AplicarChegadaAsync(tenantId, agendamento.ServiceOrderId.Value, agendamento.Id, actorId, ct);
        if (!resultado.Ok)
            return ResultadoDaAgenda.Falha(resultado.Erro!, resultado.Codigo ?? CodigosDaAgenda.OsNaoDisponivel,
                resultado.Codigo == CodigosDeErro.TransicaoInvalida ? 409 : 400);

        if (!jaChegou)
            _log.Log(nameof(Appointment), agendamento.Id, "agenda.agendamento.chegou",
                new { osId = agendamento.ServiceOrderId, osNumero = resultado.Numero });

        return new ResultadoDaAgenda
        {
            Agendamento = agendamento,
            OsId = resultado.OsId,
            OsNumero = resultado.Numero,
        };
    }

    // ───────────────────────── Não compareceu / cancelar (T08) ─────────────────────────

    public Task<ResultadoDaAgenda> NaoCompareceuAsync(Guid tenantId, Guid id, Guid? actorId, CancellationToken ct) =>
        EncerrarAsync(tenantId, id, AppointmentStatus.NoShow, MotivoNoShow, null, actorId, ct);

    public Task<ResultadoDaAgenda> CancelarAsync(Guid tenantId, Guid id, string? motivo, Guid? actorId, CancellationToken ct)
    {
        var codigo = (motivo ?? string.Empty).Trim();
        var conhecido = codigo is MotivoNoShow or MotivoDesistiu or MotivoOutro;
        return EncerrarAsync(
            tenantId, id, AppointmentStatus.Cancelled,
            conhecido ? codigo : MotivoOutro,
            conhecido ? null : Limpar(motivo),
            actorId, ct);
    }

    private async Task<ResultadoDaAgenda> EncerrarAsync(
        Guid tenantId, Guid id, AppointmentStatus destino, string motivo, string? observacao, Guid? actorId, CancellationToken ct)
    {
        var agendamento = await _db.Appointments.FirstOrDefaultAsync(a => a.Id == id, ct);
        if (agendamento is null) return NaoEncontrado();

        if (agendamento.Status == AppointmentStatus.Arrived)
            return ResultadoDaAgenda.Falha(
                "O cliente já chegou: a história agora é da OS. Cancele a OS, se for o caso.",
                CodigosDeErro.TransicaoInvalida, 409);

        if (agendamento.Status == destino)
            return new ResultadoDaAgenda { Agendamento = agendamento };

        if (destino == AppointmentStatus.NoShow && agendamento.Status == AppointmentStatus.Cancelled)
            return ResultadoDaAgenda.Falha(
                "Este agendamento já foi cancelado.", CodigosDeErro.TransicaoInvalida, 409);

        agendamento.Status = destino;
        agendamento.CancelReason = string.IsNullOrWhiteSpace(observacao) ? motivo : $"{motivo}: {observacao}";
        if (agendamento.CancelReason.Length > 120) agendamento.CancelReason = agendamento.CancelReason[..120];

        // Pedido do link público cancelado ou não comparecido devolve o ASSENTO da faixa (AGE-06):
        // sem isto o índice único guardaria o horário para sempre e o link nunca mais o ofereceria.
        agendamento.PublicBookingSlotKey = null;

        var avisos = new List<string>();

        // T08: a OS vinculada é cancelada com o mesmo motivo. Falha da porta não impede o
        // cancelamento do horário (a baia tem de ficar livre de qualquer jeito): vira aviso.
        if (agendamento.ServiceOrderId is { } osId)
        {
            var resultado = await _os.CancelarOsDoAgendamentoAsync(tenantId, osId, motivo, observacao, actorId, ct);
            if (!resultado.Ok)
                avisos.Add($"O horário foi liberado, mas a OS vinculada não mudou: {resultado.Erro}");
        }

        _log.Log(nameof(Appointment), agendamento.Id,
            destino == AppointmentStatus.NoShow ? "agenda.agendamento.nao_compareceu" : "agenda.agendamento.cancelado",
            new { motivo, observacao, osId = agendamento.ServiceOrderId, data = agendamento.Date },
            highlight: destino == AppointmentStatus.NoShow);

        var veiculo = await VeiculoAsync(tenantId, agendamento.VehicleId, ct);
        var vars = Variaveis(agendamento, veiculo, agendamento.Reason, null,
            AppointmentRescheduledOrCancelledEvent.AcaoCancelado);

        if (destino == AppointmentStatus.NoShow)
            _db.AddEvent(new AppointmentNoShowEvent(tenantId, agendamento.Id, agendamento.CustomerId, actorId, vars));
        else
            _db.AddEvent(new AppointmentRescheduledOrCancelledEvent(
                tenantId, agendamento.Id, agendamento.CustomerId, actorId, vars));

        return new ResultadoDaAgenda { Agendamento = agendamento, Avisos = avisos, OsId = agendamento.ServiceOrderId };
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>Soma de <c>StandardMinutes</c> dos serviços escolhidos, arredondada para 30 min (a grade da agenda).</summary>
    public async Task<int> DuracaoSugeridaAsync(Guid tenantId, IReadOnlyCollection<Guid>? servicoIds, CancellationToken ct)
    {
        if (servicoIds is null || servicoIds.Count == 0) return AvailabilityService.DuracaoPadraoEmMinutos;

        var soma = await _db.ServiceCatalogItems.AsNoTracking()
            .Where(s => s.TenantId == tenantId && servicoIds.Contains(s.Id))
            .SumAsync(s => (int?)s.StandardMinutes, ct) ?? 0;

        if (soma <= 0) return AvailabilityService.DuracaoPadraoEmMinutos;

        var passo = AvailabilityService.PassoEmMinutos;
        return (int)Math.Ceiling(soma / (double)passo) * passo;
    }

    private async Task<IReadOnlyList<string>> NomesDeServicoAsync(Guid tenantId, IReadOnlyCollection<Guid>? ids, CancellationToken ct)
    {
        if (ids is null || ids.Count == 0) return [];
        return await _db.ServiceCatalogItems.AsNoTracking()
            .Where(s => s.TenantId == tenantId && ids.Contains(s.Id))
            .OrderBy(s => s.Name)
            .Select(s => s.Name)
            .ToListAsync(ct);
    }

    /// <summary>Motivo digitado; em branco, os serviços escolhidos viram o motivo ("Troca de óleo, Alinhamento").</summary>
    private static string MotivoFinal(string? motivo, IReadOnlyList<string> servicos)
    {
        var texto = motivo?.Trim();
        if (!string.IsNullOrWhiteSpace(texto)) return texto.Length > 200 ? texto[..200] : texto;
        var juntos = string.Join(", ", servicos);
        return juntos.Length > 200 ? juntos[..200] : juntos;
    }

    private static string? Limpar(string? texto) => string.IsNullOrWhiteSpace(texto) ? null : texto.Trim();

    private static ResultadoDaAgenda NaoEncontrado() =>
        ResultadoDaAgenda.Falha("Agendamento não encontrado.", CodigosDeErro.NaoEncontrado, 404);

    /// <summary>
    /// Conflito → 200 com avisos quando quem agenda tem <c>agenda.sobre_reservar</c> ou já confirmou
    /// (<c>forcar</c>); senão 409 <c>conflito_agenda</c> com a lista, para a tela mostrar o aviso
    /// amarelo e oferecer "Agendar mesmo assim" (API §10).
    /// </summary>
    private static ResultadoDaAgenda? BloqueiaPorConflito(
        IReadOnlyList<ConflitoDeAgenda> conflitos, bool forcar, bool podeSobreReservar)
    {
        if (conflitos.Count == 0 || forcar || podeSobreReservar) return null;
        return new ResultadoDaAgenda
        {
            Erro = "Esse horário tem conflito: " + string.Join(" ", conflitos.Select(c => c.Mensagem)),
            Codigo = CodigosDaAgenda.ConflitoAgenda,
            Status = 409,
            Avisos = conflitos.Select(c => c.Mensagem).ToList(),
        };
    }

    private ResultadoDaAgenda? ConferirRowVersion(Appointment agendamento, uint? esperado)
    {
        if (esperado is null) return null;
        var atual = RowVersionDe(agendamento);
        // Sem xmin (SQLite dos testes) não há o que conferir.
        return atual is null || atual == esperado
            ? null
            : ResultadoDaAgenda.Falha(
                "Este agendamento foi alterado por outra pessoa. Recarregue a agenda e tente de novo.",
                CodigosDeErro.ConflitoEdicao, 409);
    }

    /// <summary><c>rowVersion</c> da API §0; <c>null</c> fora do PostgreSQL (o token é a coluna de sistema <c>xmin</c>).</summary>
    public uint? RowVersionDe(Appointment agendamento)
    {
        try
        {
            return _db.Entry(agendamento).Property<uint>("xmin").CurrentValue;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    private async Task<(Customer? Cliente, Vehicle? Veiculo, ResultadoDaAgenda? Erro)> CarregarVinculosAsync(
        Guid tenantId, Guid? clienteId, Guid? veiculoId, CancellationToken ct)
    {
        if (clienteId is null || veiculoId is null) return (null, null, null);

        // Customer e Vehicle estão no MESMO AppDbContext (módulos clientes/veiculos da Onda 1):
        // leitura tipada, sem SQL solto e sem risco de errar o nome da coluna em snake_case.
        var cliente = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == clienteId, ct);
        if (cliente is null)
            return (null, null, ResultadoDaAgenda.Falha("Cliente não encontrado.", CodigosDeErro.NaoEncontrado, 404));

        var veiculo = await _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == veiculoId, ct);
        if (veiculo is null)
            return (null, null, ResultadoDaAgenda.Falha("Veículo não encontrado.", CodigosDeErro.NaoEncontrado, 404));

        if (veiculo.CustomerId != cliente.Id)
            return (null, null, ResultadoDaAgenda.Validacao(new Dictionary<string, string>
            {
                ["veiculoId"] = "Este veículo é de outro cliente. Escolha um veículo do cliente ou transfira o veículo.",
            }));

        return (cliente, veiculo, null);
    }

    private async Task<ResultadoDaAgenda?> RecursoInvalidoAsync(Guid tenantId, Guid? baiaId, Guid? mecanicoId, CancellationToken ct)
    {
        if (baiaId is { } b && !await _db.Bays.AsNoTracking().AnyAsync(x => x.Id == b && x.IsActive, ct))
            return ResultadoDaAgenda.Validacao(new Dictionary<string, string> { ["baiaId"] = "Baia não encontrada ou desativada." });

        if (mecanicoId is { } m && !await _db.AppUsers.AsNoTracking().AnyAsync(x => x.Id == m && x.IsActive, ct))
            return ResultadoDaAgenda.Validacao(new Dictionary<string, string> { ["mecanicoId"] = "Mecânico não encontrado ou inativo." });

        return null;
    }

    private Task<Vehicle?> VeiculoAsync(Guid tenantId, Guid? veiculoId, CancellationToken ct) =>
        veiculoId is null
            ? Task.FromResult<Vehicle?>(null)
            : _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == veiculoId, ct);

    private static AgendaVariaveis Variaveis(
        Appointment a, Vehicle? veiculo, string servico, int? osNumero, string? acao = null) =>
        new(a.Date, a.StartTime, servico,
            // Sem veículo cadastrado (contato avulso, pedido do link), vale o que a pessoa escreveu.
            VeiculoModelo: veiculo is not null ? DescricaoDoVeiculo(veiculo) : a.ContactVehicleDescription,
            VeiculoPlaca: Placa.Formatar(veiculo?.Plate ?? a.ContactVehiclePlate),
            VeiculoId: a.VehicleId,
            Acao: acao,
            OsNumero: osNumero,
            // Só quando NÃO há cliente cadastrado: com cadastro, o nome bom é o do cadastro, e é o
            // dispatcher que o resolve (junto com o consentimento).
            ContatoNome: a.CustomerId is null ? a.ContactName : null,
            ContatoTelefone: a.CustomerId is null ? Telefone.Formatar(a.ContactPhone) : null);

    private static string DescricaoDoVeiculo(Vehicle v) =>
        v.ModelYear is { } ano ? $"{v.ModelFamily} {ano}" : v.ModelFamily;
}

/// <summary>Códigos de erro próprios da agenda (API §24) — ninguém digita a string solta.</summary>
public static class CodigosDaAgenda
{
    public const string ConflitoAgenda = "conflito_agenda";
    public const string OsAbertaParaVeiculo = "os_aberta_para_veiculo";
    public const string OsNaoDisponivel = AgendaServiceOrderPortIndisponivel.Codigo;
}

/// <summary>
/// Códigos da fundação de que o serviço precisa. Repetidos aqui porque <c>Erros</c> vive em
/// <c>MareAuto.API.Common</c> e a Infrastructure não referencia a API.
/// </summary>
internal static class CodigosDeErro
{
    public const string NaoEncontrado = "nao_encontrado";
    public const string TransicaoInvalida = "transicao_invalida";
    public const string ConflitoEdicao = "conflito_edicao";
}
