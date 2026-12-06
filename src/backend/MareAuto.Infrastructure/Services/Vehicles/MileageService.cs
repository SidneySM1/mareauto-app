using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Vehicles;

/// <summary>
/// Quilometragem do veículo (VEI-06 / RN-06, decisão PLANO §6.33).
///
/// Regra central: km menor que o último registro NÃO bloqueia. Primeiro a resposta traz um AVISO e
/// nada é gravado; se a pessoa confirmar (<c>correcao=true</c>), grava com <c>IsCorrection=true</c> e
/// motivo — auditado e FORA da média diária, porque odômetro trocado ou erro de digitação
/// contaminariam a projeção de km que o plano preventivo e o Radar usam.
/// </summary>
public sealed class MileageService
{
    /// <summary>Distância mínima entre dois registros para a média diária fazer sentido (RN-06).</summary>
    public const int DiasMinimosParaMedia = 30;

    private readonly AppDbContext _db;

    public MileageService(AppDbContext db) => _db = db;

    public sealed record Registro(bool Gravado, string? Aviso, VehicleMileageLog? Log, int KmAtual, decimal? MediaDiaria);

    /// <summary>
    /// Registra uma leitura. Devolve <c>Gravado=false</c> + <c>Aviso</c> quando o km é menor que o
    /// último e <paramref name="correcao"/> é falso (nada é gravado: quem chama mostra o aviso e
    /// pergunta o motivo).
    /// </summary>
    public async Task<Registro> RegistrarAsync(
        Vehicle veiculo,
        int km,
        MileageSource origem,
        Guid? usuarioId,
        bool correcao = false,
        string? motivoCorrecao = null,
        Guid? osId = null,
        DateTime? quando = null,
        CancellationToken ct = default)
    {
        var ultimo = await UltimoAsync(veiculo.Id, ct);
        var referencia = ultimo?.Mileage ?? veiculo.CurrentMileage;

        if (km < referencia && !correcao)
            return new Registro(false, Aviso(referencia), null, veiculo.CurrentMileage, veiculo.AverageDailyKm);

        var ehCorrecao = correcao && km < referencia;

        var log = new VehicleMileageLog
        {
            TenantId = veiculo.TenantId,
            VehicleId = veiculo.Id,
            Mileage = km,
            RecordedAt = quando ?? DateTime.UtcNow,
            Source = origem,
            ServiceOrderId = osId,
            RecordedById = usuarioId,
            IsCorrection = ehCorrecao,
            CorrectionReason = ehCorrecao ? Recortar(motivoCorrecao, 60) : null,
        };
        _db.VehicleMileageLogs.Add(log);

        // O km do veículo é sempre o da leitura mais recente, inclusive numa correção para baixo.
        veiculo.CurrentMileage = km;
        veiculo.MileageUpdatedAt = log.RecordedAt;
        veiculo.AverageDailyKm = await RecalcularMediaAsync(veiculo.Id, log, ct);
        veiculo.AtualizarSearchText();

        return new Registro(true, null, log, km, veiculo.AverageDailyKm);
    }

    /// <summary>
    /// Mensagem do aviso não bloqueante, igual à de <c>utils/km.ts</c> no front. Cultura pt-BR
    /// explícita: o processo roda em InvariantCulture e "146,900" confundiria o usuário.
    /// </summary>
    public static string Aviso(int ultimoKm) =>
        $"Km menor que o último registrado ({ultimoKm.ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("pt-BR"))}).";

    public Task<VehicleMileageLog?> UltimoAsync(Guid veiculoId, CancellationToken ct) =>
        _db.VehicleMileageLogs
            .Where(l => l.VehicleId == veiculoId)
            .OrderByDescending(l => l.RecordedAt)
            .ThenByDescending(l => l.Id)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Média diária = (km₂ − km₁) / dias, usando os dois últimos registros NÃO-correção com ao menos
    /// 30 dias de distância (RN-06). Sem esse par, <c>null</c> — quem projeta usa o
    /// <c>DefaultDailyKm</c> do tenant.
    /// </summary>
    public async Task<decimal?> RecalcularMediaAsync(Guid veiculoId, VehicleMileageLog? recemAdicionado, CancellationToken ct)
    {
        var leituras = await _db.VehicleMileageLogs
            .Where(l => l.VehicleId == veiculoId && !l.IsCorrection)
            .OrderByDescending(l => l.RecordedAt)
            .Select(l => new LeituraSimples(l.Mileage, l.RecordedAt))
            .Take(20)
            .ToListAsync(ct);

        if (recemAdicionado is { IsCorrection: false })
            leituras.Insert(0, new LeituraSimples(recemAdicionado.Mileage, recemAdicionado.RecordedAt));

        return Media(leituras);
    }

    /// <summary>Leitura reduzida ao essencial da média: km e data.</summary>
    public sealed record LeituraSimples(int Mileage, DateTime RecordedAt);

    /// <summary>Parte pura da média (ordem: mais recente primeiro), para os testes medirem sem banco.</summary>
    public static decimal? Media(IReadOnlyList<LeituraSimples> maisRecentePrimeiro)
    {
        if (maisRecentePrimeiro.Count < 2) return null;

        var atual = maisRecentePrimeiro[0];
        foreach (var anterior in maisRecentePrimeiro.Skip(1))
        {
            var dias = (atual.RecordedAt - anterior.RecordedAt).TotalDays;
            if (dias < DiasMinimosParaMedia) continue;

            var delta = atual.Mileage - anterior.Mileage;
            if (delta <= 0) continue;

            return Math.Round((decimal)(delta / dias), 1);
        }
        return null;
    }

    private static string? Recortar(string? valor, int max) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim().Length <= max ? valor.Trim() : valor.Trim()[..max];
}
