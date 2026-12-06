using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Schedule;

/// <summary>
/// Baias e horário de funcionamento padrão de uma oficina nova (PLANO §4.1). Mesma rotina usada pelo
/// seed por tenant e pelo "restaurar padrão" das Configurações: só cria o que falta e nunca
/// sobrescreve o que a oficina ajustou (os hooks de seed rodam a cada arranque).
/// </summary>
public static class AgendaSeedDefaults
{
    public sealed record BaiaPadrao(string Nome, BayType Tipo, int Ordem);

    /// <summary>Quatro posições que toda oficina pequena tem; a oficina renomeia e acrescenta depois.</summary>
    public static readonly IReadOnlyList<BaiaPadrao> Baias =
    [
        new("Rampa 1", BayType.Lift, 10),
        new("Rampa 2", BayType.Lift, 20),
        new("Alinhamento", BayType.Alignment, 30),
        new("Pátio", BayType.Outdoor, 40),
    ];

    public sealed record HorarioPadrao(int Dia, TimeOnly? Abre, TimeOnly? Fecha, TimeOnly? AlmocoInicio, TimeOnly? AlmocoFim, bool Fechado);

    /// <summary>Seg–sex 08:00–18:00 com almoço 12:00–13:00; sábado 08:00–12:00; domingo fechado.</summary>
    public static readonly IReadOnlyList<HorarioPadrao> Horarios =
    [
        new(0, null, null, null, null, true),
        new(1, new(8, 0), new(18, 0), new(12, 0), new(13, 0), false),
        new(2, new(8, 0), new(18, 0), new(12, 0), new(13, 0), false),
        new(3, new(8, 0), new(18, 0), new(12, 0), new(13, 0), false),
        new(4, new(8, 0), new(18, 0), new(12, 0), new(13, 0), false),
        new(5, new(8, 0), new(18, 0), new(12, 0), new(13, 0), false),
        new(6, new(8, 0), new(12, 0), null, null, false),
    ];

    /// <summary>Baias que faltam no tenant, pelo nome (comparação sem diferenciar maiúsculas).</summary>
    public static List<Bay> BaiasFaltantes(Guid tenantId, IReadOnlyCollection<string> nomesExistentes, Guid? filialId = null)
    {
        var existentes = nomesExistentes.Select(n => n.Trim()).ToHashSet(StringComparer.OrdinalIgnoreCase);
        return Baias
            .Where(b => !existentes.Contains(b.Nome))
            .Select(b => new Bay
            {
                TenantId = tenantId,
                BranchId = filialId,
                Name = b.Nome,
                Type = b.Tipo,
                IsActive = true,
                SortOrder = b.Ordem,
            })
            .ToList();
    }

    /// <summary>Dias da semana que o tenant ainda não tem cadastrados.</summary>
    public static List<WorkingHours> HorariosFaltantes(Guid tenantId, IReadOnlyCollection<int> diasExistentes, Guid? filialId = null)
    {
        var existentes = diasExistentes.ToHashSet();
        return Horarios
            .Where(h => !existentes.Contains(h.Dia))
            .Select(h => new WorkingHours
            {
                TenantId = tenantId,
                BranchId = filialId,
                DayOfWeek = h.Dia,
                OpensAt = h.Abre,
                ClosesAt = h.Fecha,
                BreakStart = h.AlmocoInicio,
                BreakEnd = h.AlmocoFim,
                IsClosed = h.Fechado,
            })
            .ToList();
    }
}
