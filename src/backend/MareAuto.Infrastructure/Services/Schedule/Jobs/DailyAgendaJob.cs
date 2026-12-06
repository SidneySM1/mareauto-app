using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Schedule.Jobs;

/// <summary>
/// "Agenda de hoje" às 07:30 do fuso da oficina (NOTIFICACOES §6; AGE-05; P1): in-app para a
/// Recepção, mecânicos e auxiliares, e no grupo do WhatsApp quando houver. Executado pelo
/// <c>SchedulerWorker</c> da fundação, que já entrega <paramref name="localNow"/> no fuso do tenant
/// e o <c>AppDbContext</c> recortado.
///
/// Idempotência em duas camadas, porque o <c>SchedulerWorker</c> guarda a última execução em
/// memória (reiniciar o processo roda tudo de novo):
/// <list type="number">
/// <item>só dispara na janela 07:30–07:59, uma vez por data por tenant (memória do processo);</item>
/// <item>o dedupe de 1 dia da regra <c>team.daily_agenda</c> (catálogo de NOTIFICACOES §3) é o que
///   garante de fato uma mensagem por dia, mesmo com dois processos ou reinício.</item>
/// </list>
/// Dia sem agendamento NÃO manda mensagem: resumo vazio todo dia treina a equipe a ignorar o aviso.
/// </summary>
public sealed class DailyAgendaJob : IScheduledJob
{
    /// <summary>Hora local do disparo (NOTIFICACOES §6). Sem parâmetro em <c>TenantSettings</c> ainda.</summary>
    public static readonly TimeOnly Horario = new(7, 30);

    /// <summary>Quantos agendamentos entram no texto antes do "e mais N".</summary>
    public const int MaximoNoTexto = 8;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IAgendaServiceOrderPort _os;

    /// <summary>Última data já resumida por tenant (guarda do processo; o dedupe real é do dispatcher).</summary>
    private static readonly Dictionary<Guid, DateOnly> UltimoEnvio = new();
    private static readonly object Trava = new();

    public DailyAgendaJob(AppDbContext db, IUnitOfWork uow, IAgendaServiceOrderPort os)
    {
        _db = db;
        _uow = uow;
        _os = os;
    }

    public string Key => "agenda.daily";

    /// <summary>De 10 em 10 min: a janela de 30 min do disparo nunca escapa, e o custo é um SELECT.</summary>
    public TimeSpan Interval => TimeSpan.FromMinutes(10);

    public async Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct)
    {
        var hoje = DateOnly.FromDateTime(localNow);
        var agora = TimeOnly.FromDateTime(localNow);

        // Janela de meia hora: o tick é de 10 min e um atraso pontual não faz o dia inteiro ser perdido.
        if (agora < Horario || agora >= Horario.AddMinutes(30)) return;

        lock (Trava)
        {
            if (UltimoEnvio.TryGetValue(tenantId, out var ultima) && ultima == hoje) return;
            UltimoEnvio[tenantId] = hoje;
        }

        var agendamentos = await _db.Appointments.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.Date == hoje
                        && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow)
            .OrderBy(a => a.StartTime)
            .ToListAsync(ct);

        if (agendamentos.Count == 0) return;

        var clientes = await NomesDeClienteAsync(tenantId, agendamentos, ct);
        var veiculos = await DescricoesDeVeiculoAsync(tenantId, agendamentos, ct);

        var lista = MontarLista(agendamentos, clientes, veiculos);
        var patio = MontarPatio(await _os.PatioPorStatusAsync(tenantId, ct));

        _db.AddEvent(new TeamDailyAgendaEvent(tenantId, hoje, lista, patio, agendamentos.Count));
        await _uow.CommitAsync(ct);
    }

    /// <summary>"08:00 Sidney (Civic) — troca de óleo · 09:30 Ana (Onix) — revisão" (NOTIFICACOES §6).</summary>
    public static string MontarLista(
        IReadOnlyList<Appointment> agendamentos,
        IReadOnlyDictionary<Guid, string> clientes,
        IReadOnlyDictionary<Guid, string> veiculos)
    {
        var partes = new List<string>();
        foreach (var a in agendamentos.Take(MaximoNoTexto))
        {
            var nome = a.CustomerId is { } cid && clientes.TryGetValue(cid, out var n) ? PrimeiroNome(n) : PrimeiroNome(a.ContactName);
            var veiculo = a.VehicleId is { } vid && veiculos.TryGetValue(vid, out var v) ? v : null;
            var alvo = veiculo is null ? nome : $"{nome} ({veiculo})";
            partes.Add($"{a.StartTime:HH\\:mm} {alvo} — {a.Reason}");
        }

        var texto = string.Join(" · ", partes);
        var restantes = agendamentos.Count - Math.Min(agendamentos.Count, MaximoNoTexto);
        return restantes > 0 ? $"{texto} · e mais {restantes}" : texto;
    }

    /// <summary>"3 em execução, 1 aguardando peças" ou "sem carros no pátio".</summary>
    public static string MontarPatio(IReadOnlyDictionary<ServiceOrderStatus, int> porStatus)
    {
        var itens = porStatus.Where(p => p.Value > 0)
            .OrderBy(p => (int)p.Key)
            .Select(p => $"{p.Value} {RotuloDoStatus(p.Key)}")
            .ToList();
        return itens.Count == 0 ? "sem carros no pátio" : string.Join(", ", itens);
    }

    /// <summary>
    /// Rótulo em minúsculas para caber na frase. Fica aqui (e não em <c>Rotulos</c>) porque o job vive
    /// na Infrastructure, que não referencia a API.
    /// </summary>
    private static string RotuloDoStatus(ServiceOrderStatus status) => status switch
    {
        ServiceOrderStatus.Contact => "em contato",
        ServiceOrderStatus.Scheduled => "agendado(s)",
        ServiceOrderStatus.CheckedIn => "recebido(s)",
        ServiceOrderStatus.Diagnosing => "em diagnóstico",
        ServiceOrderStatus.QuoteSent => "com orçamento enviado",
        ServiceOrderStatus.Approved => "aprovado(s)",
        ServiceOrderStatus.InProgress => "em execução",
        ServiceOrderStatus.WaitingParts => "aguardando peças",
        ServiceOrderStatus.Ready => "pronto(s)",
        ServiceOrderStatus.Delivered => "entregue(s)",
        _ => status.ToString().ToLowerInvariant(),
    };

    private static string PrimeiroNome(string? nome)
    {
        var limpo = nome?.Trim();
        if (string.IsNullOrEmpty(limpo)) return "Cliente";
        var espaco = limpo.IndexOf(' ');
        return espaco > 0 ? limpo[..espaco] : limpo;
    }

    private async Task<Dictionary<Guid, string>> NomesDeClienteAsync(
        Guid tenantId, IReadOnlyList<Appointment> agendamentos, CancellationToken ct)
    {
        var ids = agendamentos.Where(a => a.CustomerId is not null).Select(a => a.CustomerId!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];
        return await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == tenantId && ids.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);
    }

    private async Task<Dictionary<Guid, string>> DescricoesDeVeiculoAsync(
        Guid tenantId, IReadOnlyList<Appointment> agendamentos, CancellationToken ct)
    {
        var ids = agendamentos.Where(a => a.VehicleId is not null).Select(a => a.VehicleId!.Value).Distinct().ToList();
        if (ids.Count == 0) return [];
        return await _db.Vehicles.AsNoTracking()
            .Where(v => v.TenantId == tenantId && ids.Contains(v.Id))
            .Select(v => new { v.Id, v.ModelFamily, v.ModelYear })
            .ToDictionaryAsync(v => v.Id, v => v.ModelYear is { } ano ? $"{v.ModelFamily} {ano}" : v.ModelFamily, ct);
    }
}
