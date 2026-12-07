using System.Globalization;
using System.Text.Json;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Reports;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo relatorios (PLANO §4.1). Só no tenant demo, e só uma coisa: o HISTÓRICO de
/// resumos já enviados (<c>ScheduledReportRun</c>), para a sub-rota <c>/relatorios/resumos</c> abrir
/// com conteúdo em vez de um <c>EmptyState</c> que faz parecer que o recurso não funciona.
///
/// Uma oficina NOVA nasce com esta tabela vazia, e está certo: resumo é consequência de um dia de
/// trabalho, e os dois jobs começam a produzir no primeiro dia de uso.
///
/// Registrado em <c>DemoAposPlano</c> e não em <c>Demo</c> (armadilha já paga pelo módulo
/// <c>lembretes</c>): os números do histórico são CONTADOS das OS, pagamentos e orçamentos que os
/// outros seeds criam, e a fila <c>Demo</c> roda na ordem dos <c>Add&lt;Modulo&gt;()</c> — num banco
/// novo o histórico sairia com zeros, sem erro e sem segunda chance, porque a guarda de
/// idempotência já consideraria o seed feito.
///
/// IDEMPOTENTE: roda a cada arranque com <c>Seed:Demo=true</c>; se o tenant já tem qualquer linha,
/// sai sem tocar em nada. As chaves são as mesmas de <see cref="ChavesDeRelatorio"/>, então quando
/// o <c>DailySummaryJob</c> rodar de verdade ele reconhece o dia já enviado e não repete a mensagem.
/// </summary>
public static partial class SeedData
{
    private static bool _hooksRelatoriosRegistrados;

    /// <summary>Registrado em <c>AddRelatorios()</c>; guarda contra registro duplicado.</summary>
    public static void RegistrarHooksRelatorios()
    {
        if (_hooksRelatoriosRegistrados) return;
        _hooksRelatoriosRegistrados = true;

        DemoAposPlano.Add(SeedRelatoriosDemoAsync);
    }

    /// <summary>Quantos dias de histórico de resumo diário a demonstração cria.</summary>
    public const int DiasDeResumoDemo = 5;

    public static async Task SeedRelatoriosDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var jaTem = await db.ScheduledReportRuns.IgnoreQueryFilters()
            .AnyAsync(r => r.TenantId == tenantId, ct);
        if (jaTem) return;

        var ptBr = CultureInfo.GetCultureInfo("pt-BR");
        var fusoId = await db.Tenants.AsNoTracking()
            .Where(t => t.Id == tenantId).Select(t => t.Timezone).FirstOrDefaultAsync(ct);
        var fuso = Services.Common.FusoHorario.Obter(fusoId);
        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso));

        // As OS entregues de cada dia saem do seed do módulo `os`; o resumo histórico conta as de
        // verdade, para o número da tela bater com o número do relatório.
        var entregas = await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .Where(o => o.TenantId == tenantId && o.DeliveredAt != null)
            .Select(o => new { Em = o.DeliveredAt!.Value, o.Total })
            .ToListAsync(ct);

        var abertas = await db.ServiceOrders.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(o => o.TenantId == tenantId
                             && o.Status != ServiceOrderStatus.Delivered
                             && o.Status != ServiceOrderStatus.Cancelled, ct);

        var novos = new List<ScheduledReportRun>();

        for (var i = 1; i <= DiasDeResumoDemo; i++)
        {
            var dia = hoje.AddDays(-i);
            var doDia = entregas
                .Where(e => DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(e.Em, fuso)) == dia)
                .ToList();

            var resumo = new Dictionary<string, object?>
            {
                ["resumo.data"] = dia.ToString("dd/MM/yyyy", ptBr),
                ["resumo.entregues"] = doDia.Count,
                ["resumo.faturamento"] = doDia.Sum(e => e.Total).ToString("C2", ptBr),
                ["resumo.abertas"] = abertas,
            };

            if (doDia.Count == 0) resumo["resumo.semMovimento"] = SummaryService.SemMovimento;

            novos.Add(new ScheduledReportRun
            {
                TenantId = tenantId,
                ReportKey = ChavesDeRelatorio.ResumoDiario,
                RunDate = dia,
                // 19:00 local do dia, convertido para UTC: é o horário em que o job teria rodado.
                SentAt = Services.Common.FusoHorario.ParaUtc(dia.ToDateTime(new TimeOnly(19, 0)), fuso.Id),
                Destination = "Dono, Gerente + grupo da oficina",
                SummaryJson = JsonSerializer.Serialize(resumo),
            });
        }

        // Um semanal na última segunda, para a tela mostrar os dois tipos de resumo.
        var ultimaSegunda = hoje.AddDays(-(((int)hoje.DayOfWeek + 6) % 7) - 7);
        var daSemana = entregas
            .Where(e =>
            {
                var d = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(e.Em, fuso));
                return d >= ultimaSegunda.AddDays(-7) && d <= ultimaSegunda.AddDays(-1);
            })
            .ToList();

        novos.Add(new ScheduledReportRun
        {
            TenantId = tenantId,
            ReportKey = ChavesDeRelatorio.ResumoSemanal,
            RunDate = ultimaSegunda,
            SentAt = Services.Common.FusoHorario.ParaUtc(ultimaSegunda.ToDateTime(new TimeOnly(8, 0)), fuso.Id),
            Destination = "Dono, Gerente, Comercial + grupo da oficina",
            SummaryJson = JsonSerializer.Serialize(new Dictionary<string, object?>
            {
                ["resumo.periodo"] = $"{ultimaSegunda.AddDays(-7):dd/MM} a {ultimaSegunda.AddDays(-1):dd/MM}",
                ["resumo.entregues"] = daSemana.Count,
                ["resumo.faturamento"] = daSemana.Sum(e => e.Total).ToString("C2", ptBr),
                ["resumo.ticket"] = (daSemana.Count == 0 ? 0m : daSemana.Sum(e => e.Total) / daSemana.Count)
                    .ToString("C2", ptBr),
            }),
        });

        db.ScheduledReportRuns.AddRange(novos);
        await db.SaveChangesAsync(ct);
    }
}
