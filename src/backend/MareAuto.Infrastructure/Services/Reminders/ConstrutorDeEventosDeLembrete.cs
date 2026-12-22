using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Reminders;

/// <summary>
/// O ÚNICO lugar que traduz <see cref="ReminderType"/> em <see cref="IDomainEvent"/> (NOTIFICACOES
/// §3). Duas portas de entrada para o mesmo mapa, de propósito:
/// <list type="bullet">
///   <item>os métodos TIPADOS, usados pelos jobs — que já carregaram plano, garantia, OS ou
///   agendamento para escolher os candidatos e não devem consultar o banco de novo;</item>
///   <item><see cref="ParaAsync"/>, que RECONSTRÓI o evento a partir de um <c>Reminder</c> gravado —
///   é o que o botão "Enviar agora" da fila precisa (TELAS §3.22; API §13), horas ou dias depois.</item>
/// </list>
/// Um mapa só evita o defeito clássico: o job manda a mensagem certa e o botão da tela manda outra.
///
/// Os records dos eventos pertencem aos módulos DONOS DO DADO (<c>MaintenanceDueEvent</c> em
/// <c>manutencao</c>, <c>WarrantyExpiringEvent</c> em <c>garantia</c>, <c>CustomerBirthdayEvent</c>
/// em <c>clientes</c>); este módulo só os publica, que é o que NOTIFICACOES §7 atribui a ele.
/// </summary>
public sealed class ConstrutorDeEventosDeLembrete
{
    private readonly AppDbContext _db;
    private readonly IPublicLinkTokens _tokens;
    private readonly IConfiguration _cfg;

    /// <summary>Opcional: registrado pelo módulo <c>os</c>, e os testes montam este sem ele.</summary>
    private readonly OsLinks? _links;

    public ConstrutorDeEventosDeLembrete(AppDbContext db, IPublicLinkTokens tokens, IConfiguration cfg,
        OsLinks? links = null)
    {
        _db = db;
        _tokens = tokens;
        _cfg = cfg;
        _links = links;
    }

    /// <summary>Link público da OS (o botão do template); <c>null</c> sem o módulo <c>os</c>.</summary>
    private string? LinkDaOs(ServiceOrder os)
    {
        if (_links is null) return null;
        try { return _links.Acompanhamento(os); }
        catch { return null; }
    }

    // ───────────────────────── Métodos tipados (jobs) ─────────────────────────

    /// <summary>
    /// <c>maintenance.due</c>. Acrescenta <c>{{manutencao.previsao}}</c> e o deep link ao que o record
    /// do módulo <c>manutencao</c> monta: o template de NOTIFICACOES §4 cita essa variável e o record
    /// (que não é deste módulo, e não se edita) entrega <c>proximoKm</c>/<c>proximoEm</c> separados.
    /// Sem isto o cliente receberia "está perto da Troca de óleo ()".
    /// </summary>
    public static IDomainEvent Preventiva(MaintenancePlan plano, MaintenanceType? tipo, Vehicle? veiculo,
        Guid customerId, DateOnly hoje)
    {
        var nome = tipo?.Name ?? plano.Type?.Name ?? "manutenção preventiva";
        var previsao = TextosDeLembrete.PrevisaoDaPreventiva(plano, veiculo?.CurrentMileage ?? 0, hoje);

        var evento = new MaintenanceDueEvent(
            plano.TenantId, plano.Id, customerId, plano.VehicleId,
            nome,
            TextosDeLembrete.Veiculo(veiculo),
            Placa.Formatar(veiculo?.Plate),
            plano.NextDueKm, plano.NextDueAt,
            TextosDeLembrete.StatusDoPlano(plano.Status));

        var vars = new Dictionary<string, object?>(evento.Variables)
        {
            ["manutencao.previsao"] = previsao,
            [DomainEventKeys.Link] = LembretesEventKeys.LinkDaTela,
        };
        return evento with { Variables = vars };
    }

    /// <summary>
    /// <c>post_delivery.follow_up</c>.
    ///
    /// <para>
    /// O <paramref name="linkDaOs"/> é o do BOTÃO do template (15/12/2026) e vem de quem chama,
    /// porque é <c>OsLinks</c> quem monta URL pública neste sistema — um lugar só. Sem ele a Meta
    /// recusa o template e a mensagem cai na uazapi sem ninguém perceber.
    /// </para>
    /// </summary>
    public static IDomainEvent PosEntrega(ServiceOrder os, Vehicle? veiculo, string? linkDaOs = null) =>
        new PostDeliveryFollowUpEvent(os.TenantId, os.Id, os.CustomerId, os.Number,
            TextosDeLembrete.Veiculo(veiculo), Placa.Formatar(veiculo?.Plate), linkDaOs);

    /// <summary><c>warranty.expiring</c> — o record é do módulo <c>garantia</c>.</summary>
    public static IDomainEvent Garantia(ServiceWarranty garantia, Vehicle? veiculo) =>
        new WarrantyExpiringEvent(garantia, TextosDeLembrete.Veiculo(veiculo));

    /// <summary><c>appointment.reminder_24h</c>.</summary>
    public static IDomainEvent Agendamento(Appointment agendamento, Vehicle? veiculo)
    {
        var vars = new AgendaVariaveis(
            agendamento.Date, agendamento.StartTime,
            string.IsNullOrWhiteSpace(agendamento.Reason) ? "seu atendimento" : agendamento.Reason,
            VeiculoModelo: veiculo is null ? null : TextosDeLembrete.Veiculo(veiculo),
            VeiculoPlaca: Placa.Formatar(veiculo?.Plate),
            VeiculoId: agendamento.VehicleId);

        return new AppointmentReminder24hEvent(agendamento.TenantId, agendamento.Id,
            agendamento.CustomerId!.Value, vars);
    }

    /// <summary>
    /// <c>customer.birthday</c>. O record exige o nome da oficina e o link de opt-out, que o
    /// despachante também monta sozinho a partir do <c>CustomerId</c> (NOTIFICACOES §7) — mas as
    /// variáveis do EVENTO sobrescrevem as dele, então passar vazio apagaria o link de verdade.
    /// Montados aqui com o mesmo token e a mesma <c>App:BaseUrl</c> que ele usa.
    /// </summary>
    public IDomainEvent Aniversario(Customer cliente, string oficinaNome)
    {
        var baseUrl = (_cfg["App:BaseUrl"] is { Length: > 0 } url ? url : string.Empty).TrimEnd('/');
        var token = _tokens.Create(PublicLinkScopes.OptOut, cliente.Id, cliente.PublicTokenVersion);
        var evento = new CustomerBirthdayEvent(cliente, oficinaNome, $"{baseUrl}/p/optout/{token}");

        var vars = new Dictionary<string, object?>(evento.Variables)
        {
            [DomainEventKeys.Link] = $"/clientes/{cliente.Id}",
        };
        return evento with { Variables = vars };
    }

    /// <summary>
    /// Lembrete manual (<see cref="ReminderType.Custom"/>): mensagem avulsa com o texto escrito pela
    /// pessoa (<c>service_order.manual_message</c>, dedupe 0, sem coalescência — NOTIFICACOES §3).
    /// É o evento certo porque o catálogo não tem regra para "lembrete livre", e esta tem exatamente
    /// a semântica de "texto humano ao cliente".
    /// </summary>
    public static IDomainEvent Manual(Reminder lembrete, string telefone, Guid? atorId) =>
        new ServiceOrderManualMessageEvent(lembrete.TenantId, lembrete.CustomerId,
            lembrete.Message ?? string.Empty, telefone, lembrete.ServiceOrderId, atorId);

    // ───────────────────────── Reconstrução pela fila ─────────────────────────

    /// <summary>
    /// Monta o evento de um lembrete JÁ GRAVADO (botão "Enviar agora"). Devolve erro quando o motivo
    /// deixou de existir (plano apagado, garantia anulada) ou quando o tipo não gera mensagem ao
    /// cliente — caso de <see cref="ReminderType.MileageUpdate"/>, que é tarefa interna, e dos três
    /// tipos cujo disparo é de outro módulo (<c>QuoteFollowUp</c>, <c>ReadyNotCollected</c>,
    /// <c>ContactFollowUp</c>): para esses, "enviar" seria publicar evento de dono alheio.
    /// </summary>
    public async Task<(IDomainEvent? Evento, LembreteErro? Erro)> ParaAsync(Reminder lembrete, Guid? atorId, CancellationToken ct)
    {
        var tenantId = lembrete.TenantId;

        switch (lembrete.Type)
        {
            case ReminderType.MaintenanceDue:
            {
                if (lembrete.MaintenancePlanId is not { } planoId)
                    return (null, Falta("o plano preventivo"));
                var plano = await _db.MaintenancePlans.AsNoTracking()
                    .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.Id == planoId, ct);
                if (plano is null) return (null, Falta("o plano preventivo"));

                var tipo = await _db.MaintenanceTypes.AsNoTracking()
                    .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Id == plano.MaintenanceTypeId, ct);
                var veiculo = await VeiculoAsync(tenantId, plano.VehicleId, ct);
                var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
                return (Preventiva(plano, tipo, veiculo, lembrete.CustomerId, hoje), null);
            }

            case ReminderType.PostDeliveryFollowUp:
            {
                if (lembrete.ServiceOrderId is not { } osId) return (null, Falta("a ordem de serviço"));
                var os = await _db.ServiceOrders.AsNoTracking()
                    .FirstOrDefaultAsync(o => o.TenantId == tenantId && o.Id == osId, ct);
                if (os is null) return (null, Falta("a ordem de serviço"));
                var veiculo = await VeiculoAsync(tenantId, os.VehicleId, ct);
                return (PosEntrega(os, veiculo, LinkDaOs(os)), null);
            }

            case ReminderType.WarrantyExpiring:
            {
                if (lembrete.ServiceWarrantyId is not { } garantiaId) return (null, Falta("a garantia"));
                var garantia = await _db.ServiceWarranties.AsNoTracking()
                    .FirstOrDefaultAsync(g => g.TenantId == tenantId && g.Id == garantiaId, ct);
                if (garantia is null) return (null, Falta("a garantia"));
                if (garantia.Status != WarrantyStatus.Active)
                    return (null, new LembreteErro(CodigosDeLembrete.OperacaoInvalida,
                        "Esta garantia não está mais vigente. Conclua o lembrete em vez de enviar."));
                var veiculo = await VeiculoAsync(tenantId, garantia.VehicleId, ct);
                return (Garantia(garantia, veiculo), null);
            }

            case ReminderType.Birthday:
            {
                var cliente = await _db.Customers.AsNoTracking()
                    .FirstOrDefaultAsync(c => c.TenantId == tenantId && c.Id == lembrete.CustomerId, ct);
                if (cliente is null) return (null, Falta("o cliente"));
                var oficina = await NomeDaOficinaAsync(tenantId, ct);
                return (Aniversario(cliente, oficina), null);
            }

            case ReminderType.AppointmentReminder:
            {
                if (lembrete.AppointmentId is not { } agendamentoId) return (null, Falta("o agendamento"));
                var agendamento = await _db.Appointments.AsNoTracking()
                    .FirstOrDefaultAsync(a => a.TenantId == tenantId && a.Id == agendamentoId, ct);
                if (agendamento is null) return (null, Falta("o agendamento"));
                if (agendamento.CustomerId is null)
                    return (null, new LembreteErro(CodigosDeLembrete.OperacaoInvalida,
                        "Este agendamento não tem cliente cadastrado. Cadastre o cliente para enviar a mensagem."));
                var veiculo = await VeiculoAsync(tenantId, agendamento.VehicleId, ct);
                return (Agendamento(agendamento, veiculo), null);
            }

            case ReminderType.Custom:
            {
                if (string.IsNullOrWhiteSpace(lembrete.Message))
                    return (null, new LembreteErro(CodigosDeLembrete.Validacao,
                        "Escreva a mensagem do lembrete antes de enviar."));
                var telefone = await TelefoneAsync(tenantId, lembrete.CustomerId, ct);
                if (telefone is null)
                    return (null, new LembreteErro(CodigosDeLembrete.TelefoneInvalido,
                        "O cliente não tem um telefone de WhatsApp válido. Atualize o cadastro."));
                return (Manual(lembrete, telefone, atorId), null);
            }

            default:
                return (null, new LembreteErro(CodigosDeLembrete.OperacaoInvalida,
                    "Este lembrete é uma tarefa interna e não gera mensagem ao cliente. Use Concluir quando resolver."));
        }
    }

    // ───────────────────────── Apoio ─────────────────────────

    private Task<Vehicle?> VeiculoAsync(Guid tenantId, Guid? veiculoId, CancellationToken ct) =>
        veiculoId is null
            ? Task.FromResult<Vehicle?>(null)
            : _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.TenantId == tenantId && v.Id == veiculoId, ct);

    private async Task<string> NomeDaOficinaAsync(Guid tenantId, CancellationToken ct)
    {
        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        return tenant?.NomeExibicao ?? "a oficina";
    }

    private async Task<string?> TelefoneAsync(Guid tenantId, Guid customerId, CancellationToken ct)
    {
        var bruto = await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.Id == customerId)
            .Select(c => new { c.Phone, c.PhoneIsWhatsApp })
            .FirstOrDefaultAsync(ct);
        if (bruto is null || !bruto.PhoneIsWhatsApp) return null;
        return Telefone.Normalizar(bruto.Phone);
    }

    private static LembreteErro Falta(string oQue) =>
        new(CodigosDeLembrete.NaoEncontrado, $"Não foi possível encontrar {oQue} deste lembrete. Cancele o lembrete.");
}
