using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Survey;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo pesquisa (PLANO §4.1: "4 NPS (1 ≤ 6)"). Só no tenant demo — uma oficina nova nasce
/// sem pesquisa, que é o certo.
///
/// Idempotente (roda a cada arranque com <c>Seed:Demo=true</c>): se o tenant já tem pesquisa, sai sem
/// tocar em nada. As OS vêm da porta <see cref="IPesquisaOsPort"/>, que degrada em silêncio enquanto
/// <c>auto.service_orders</c> não existir — neste caso o hook não inventa OS e simplesmente não
/// semeia, porque uma pesquisa sem OS não tem número nem veículo para mostrar na tela.
/// </summary>
public static partial class SeedData
{
    /// <summary>Registrado em <c>AddPesquisa()</c>; guarda contra registro duplicado.</summary>
    private static bool _hooksPesquisaRegistrados;

    public static void RegistrarHooksPesquisa()
    {
        if (_hooksPesquisaRegistrados) return;
        _hooksPesquisaRegistrados = true;
        Demo.Add(SeedPesquisaDemoAsync);
    }

    /// <summary>(nota, comentário, dias atrás) — a de nota 4 é a "≤ 6" que abre tarefa de retorno.</summary>
    private static readonly (short Nota, string? Comentario, int DiasAtras)[] PesquisasDemo =
    [
        (10, "Atendimento rápido e honesto. Explicaram tudo antes de fazer.", 4),
        (9, "Carro entregue no prazo e lavado. Recomendo.", 11),
        (7, null, 19),
        (4, "Demorou mais que o combinado e ninguém me avisou.", 26),
    ];

    /// <summary>
    /// Cria 4 pesquisas respondidas sobre as OS entregues mais recentes do tenant demo, uma delas com
    /// nota 4 (nota baixa com retorno pendente, para o destaque da tela aparecer no primeiro acesso).
    /// </summary>
    public static async Task SeedPesquisaDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var jaTem = await db.SatisfactionSurveys.IgnoreQueryFilters().AnyAsync(s => s.TenantId == tenantId, ct);
        if (jaTem) return;

        // A porta lê auto.service_orders por SQL; sem o módulo os integrado volta vazio (com aviso).
        var porta = new PesquisaOsPort(db, NullLogger<PesquisaOsPort>.Instance);
        var agora = DateTime.UtcNow;
        var entregues = await porta.EntreguesAsync(tenantId, agora.AddYears(-2), agora, ct);
        if (entregues.Count == 0) return;

        // Mais recentes primeiro: a pesquisa de 4 dias atrás cai na OS entregue mais recente.
        var candidatas = entregues.OrderByDescending(e => e.EntregueEm).Take(PesquisasDemo.Length).ToList();

        for (var i = 0; i < candidatas.Count; i++)
        {
            var os = candidatas[i];
            var (nota, comentario, diasAtras) = PesquisasDemo[i];
            var respondidaEm = agora.AddDays(-diasAtras);

            db.SatisfactionSurveys.Add(new SatisfactionSurvey
            {
                TenantId = tenantId,
                ServiceOrderId = os.OsId,
                CustomerId = os.ClienteId,
                MechanicId = os.MecanicoId,
                SentAt = respondidaEm.AddHours(-20),
                AnsweredAt = respondidaEm,
                Score = nota,
                Comment = comentario,
                Sentiment = SurveyService.SentimentoPelaNota(nota),
                FollowUpRequired = NpsCategorias.De(nota) == NpsCategory.Detractor,
                CreatedAt = respondidaEm.AddHours(-20),
                UpdatedAt = respondidaEm,
            });
        }

        await db.SaveChangesAsync(ct);
    }
}
