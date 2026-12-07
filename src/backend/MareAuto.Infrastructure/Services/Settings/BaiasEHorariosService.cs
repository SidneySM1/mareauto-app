using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Schedule;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Settings;

/// <summary>
/// Implementação de <see cref="IBaiasEHorariosService"/>. Não comita: quem chama grava o
/// <c>ActivityLog</c> e fecha com o <c>IUnitOfWork</c>, na mesma transação.
/// </summary>
public sealed class BaiasEHorariosService : IBaiasEHorariosService
{
    private readonly AppDbContext _db;

    public BaiasEHorariosService(AppDbContext db) => _db = db;

    public async Task<IReadOnlyList<Bay>> ListarBaiasAsync(Guid tenantId, bool apenasAtivas, CancellationToken ct)
    {
        var q = _db.Bays.IgnoreQueryFilters().AsNoTracking().Where(b => b.TenantId == tenantId);
        if (apenasAtivas) q = q.Where(b => b.IsActive);
        return await q.OrderBy(b => b.SortOrder).ThenBy(b => b.Name).ToListAsync(ct);
    }

    public async Task<ResultadoDeBaia> CriarBaiaAsync(Guid tenantId, BaiaParaSalvar p, CancellationToken ct)
    {
        var nome = p.Nome?.Trim();
        if (string.IsNullOrEmpty(nome) || nome.Length > 60)
            return ResultadoDeBaia.Falha(ConfiguracaoErro.Campo("nome", "Dê um nome de até 60 caracteres para a baia."));

        if (!TipoDeBaia(p.Tipo, BayType.Lift, out var tipo))
            return ResultadoDeBaia.Falha(ConfiguracaoErro.Campo("tipo", TextoDeTipoInvalido));

        if (await ExisteNomeAsync(tenantId, nome, null, ct))
            return ResultadoDeBaia.Falha(ConfiguracaoErro.Campo("nome", $"Já existe uma baia chamada \"{nome}\"."));

        // Nova baia vai para o fim da fila da agenda (passo de 10 como no seed).
        var ultima = await _db.Bays.IgnoreQueryFilters().Where(b => b.TenantId == tenantId)
            .Select(b => (int?)b.SortOrder).MaxAsync(ct) ?? 0;

        var baia = new Bay
        {
            TenantId = tenantId,
            Name = nome,
            Type = tipo,
            IsActive = p.Ativa ?? true,
            SortOrder = p.Ordem ?? ultima + 10,
        };
        _db.Bays.Add(baia);
        return new ResultadoDeBaia(true, baia);
    }

    public async Task<ResultadoDeBaia> AtualizarBaiaAsync(Guid tenantId, Guid baiaId, BaiaParaSalvar p, CancellationToken ct)
    {
        var baia = await _db.Bays.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.Id == baiaId && b.TenantId == tenantId, ct);
        if (baia is null) return ResultadoDeBaia.Falha(ConfiguracaoErro.NaoAchou("Baia não encontrada."));

        var nome = p.Nome?.Trim();
        if (nome is not null && (nome.Length == 0 || nome.Length > 60))
            return ResultadoDeBaia.Falha(ConfiguracaoErro.Campo("nome", "Dê um nome de até 60 caracteres para a baia."));

        if (!TipoDeBaia(p.Tipo, baia.Type, out var tipo))
            return ResultadoDeBaia.Falha(ConfiguracaoErro.Campo("tipo", TextoDeTipoInvalido));

        if (nome is { Length: > 0 } && await ExisteNomeAsync(tenantId, nome, baiaId, ct))
            return ResultadoDeBaia.Falha(ConfiguracaoErro.Campo("nome", $"Já existe uma baia chamada \"{nome}\"."));

        var avisos = new List<string>();
        if (baia.IsActive && p.Ativa == false)
        {
            var futuros = await ContarAgendamentosFuturosAsync(tenantId, baiaId, ct);
            if (futuros > 0)
                avisos.Add($"Esta baia tem {futuros} agendamento(s) futuro(s); eles continuam na agenda, mas a baia não aceita novos.");
        }

        if (nome is { Length: > 0 }) baia.Name = nome;
        baia.Type = tipo;
        if (p.Ativa is { } ativa) baia.IsActive = ativa;
        if (p.Ordem is { } ordem) baia.SortOrder = ordem;
        baia.UpdatedAt = DateTime.UtcNow;

        return new ResultadoDeBaia(true, baia, null, avisos);
    }

    public async Task<ResultadoDeBaia> RemoverBaiaAsync(Guid tenantId, Guid baiaId, CancellationToken ct)
    {
        var baia = await _db.Bays.IgnoreQueryFilters().FirstOrDefaultAsync(b => b.Id == baiaId && b.TenantId == tenantId, ct);
        if (baia is null) return ResultadoDeBaia.Falha(ConfiguracaoErro.NaoAchou("Baia não encontrada."));

        var usada = await _db.Appointments.IgnoreQueryFilters().AnyAsync(a => a.TenantId == tenantId && a.BayId == baiaId, ct)
                 || await _db.ScheduleBlocks.IgnoreQueryFilters().AnyAsync(b => b.TenantId == tenantId && b.BayId == baiaId, ct);

        if (usada)
        {
            // Desativa em vez de excluir: a agenda de meses atrás mostra o nome da baia.
            if (!baia.IsActive) return new ResultadoDeBaia(true, baia, null, ["Esta baia já estava desativada."]);
            baia.IsActive = false;
            baia.UpdatedAt = DateTime.UtcNow;
            return new ResultadoDeBaia(true, baia, null,
                ["A baia foi desativada porque já tem agendamentos no histórico. Ela sai da agenda e o histórico fica."]);
        }

        _db.Bays.Remove(baia);
        return new ResultadoDeBaia(true, baia);
    }

    // ───────────────────────── Horários ─────────────────────────

    public async Task<ResultadoDeHorarios> ListarHorariosAsync(Guid tenantId, Guid? filialId, CancellationToken ct)
    {
        var existentes = await _db.WorkingHours.IgnoreQueryFilters()
            .Where(h => h.TenantId == tenantId && h.BranchId == filialId)
            .ToListAsync(ct);

        // Dia sem linha viraria "fechado" silencioso na agenda; aqui ele nasce com o padrão.
        var faltantes = AgendaSeedDefaults.HorariosFaltantes(tenantId, existentes.Select(h => h.DayOfWeek).ToList(), filialId);
        if (faltantes.Count > 0)
        {
            _db.WorkingHours.AddRange(faltantes);
            existentes.AddRange(faltantes);
        }

        return new ResultadoDeHorarios(existentes.OrderBy(h => h.DayOfWeek).ToList(), faltantes.Count);
    }

    public async Task<ResultadoDeConfiguracao> SalvarHorariosAsync(
        Guid tenantId, Guid? filialId, IReadOnlyList<HorarioParaSalvar>? dias, CancellationToken ct)
    {
        if (dias is null || dias.Count == 0)
            return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.Campo("dias", "Envie pelo menos um dia da semana."));

        var erros = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var d in dias)
        {
            var prefixo = $"dias[{d.DiaSemana}]";
            if (d.DiaSemana is < 0 or > 6)
            {
                erros[prefixo] = "Dia da semana inválido. Use 0 (domingo) a 6 (sábado).";
                continue;
            }
            if (d.Fechado) continue;

            var abre = SettingsFaixas.LerHora(d.Abre);
            var fecha = SettingsFaixas.LerHora(d.Fecha);
            if (abre is null || fecha is null)
            {
                erros[$"{prefixo}.abre"] = "Informe a hora de abrir e de fechar, ou marque o dia como fechado.";
                continue;
            }
            if (abre >= fecha)
            {
                erros[$"{prefixo}.fecha"] = "A hora de fechar precisa ser depois da hora de abrir.";
                continue;
            }

            var ini = SettingsFaixas.LerHora(d.AlmocoInicio);
            var fim = SettingsFaixas.LerHora(d.AlmocoFim);
            if ((ini is null) != (fim is null))
                erros[$"{prefixo}.almoco"] = "Informe o início e o fim do almoço, ou deixe os dois em branco.";
            else if (ini is { } i && fim is { } f)
            {
                if (i >= f) erros[$"{prefixo}.almoco"] = "O fim do almoço precisa ser depois do início.";
                else if (i < abre || f > fecha) erros[$"{prefixo}.almoco"] = "O almoço precisa ficar dentro do horário de funcionamento.";
            }
        }

        if (erros.Count > 0)
            return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.Invalido("Confira os horários destacados.", erros));

        var linhas = await _db.WorkingHours.IgnoreQueryFilters()
            .Where(h => h.TenantId == tenantId && h.BranchId == filialId)
            .ToListAsync(ct);

        var mudancas = new Dictionary<string, string>(StringComparer.Ordinal);

        foreach (var d in dias)
        {
            var linha = linhas.FirstOrDefault(h => h.DayOfWeek == d.DiaSemana);
            if (linha is null)
            {
                linha = new WorkingHours { TenantId = tenantId, BranchId = filialId, DayOfWeek = d.DiaSemana };
                _db.WorkingHours.Add(linha);
                linhas.Add(linha);
            }

            var antes = Resumo(linha);

            linha.IsClosed = d.Fechado;
            if (d.Fechado)
            {
                linha.OpensAt = null;
                linha.ClosesAt = null;
                linha.BreakStart = null;
                linha.BreakEnd = null;
            }
            else
            {
                linha.OpensAt = SettingsFaixas.LerHora(d.Abre);
                linha.ClosesAt = SettingsFaixas.LerHora(d.Fecha);
                linha.BreakStart = SettingsFaixas.LerHora(d.AlmocoInicio);
                linha.BreakEnd = SettingsFaixas.LerHora(d.AlmocoFim);
            }
            linha.UpdatedAt = DateTime.UtcNow;

            var depois = Resumo(linha);
            if (antes != depois) mudancas[$"dia{d.DiaSemana}"] = $"{antes} → {depois}";
        }

        var avisos = new List<string>();
        if (linhas.All(h => h.IsClosed))
            avisos.Add("Todos os dias estão fechados: a agenda não vai oferecer nenhum horário.");

        return ResultadoDeConfiguracao.Sucesso(mudancas, avisos);
    }

    public async Task<(int BaiasCriadas, int DiasCriados)> RestaurarPadraoAsync(Guid tenantId, Guid? filialId, CancellationToken ct)
    {
        var nomes = await _db.Bays.IgnoreQueryFilters().Where(b => b.TenantId == tenantId).Select(b => b.Name).ToListAsync(ct);
        var baias = AgendaSeedDefaults.BaiasFaltantes(tenantId, nomes, filialId);
        if (baias.Count > 0) _db.Bays.AddRange(baias);

        var dias = await _db.WorkingHours.IgnoreQueryFilters()
            .Where(h => h.TenantId == tenantId && h.BranchId == filialId)
            .Select(h => h.DayOfWeek).ToListAsync(ct);
        var horarios = AgendaSeedDefaults.HorariosFaltantes(tenantId, dias, filialId);
        if (horarios.Count > 0) _db.WorkingHours.AddRange(horarios);

        return (baias.Count, horarios.Count);
    }

    // ───────────────────────── Auxiliares ─────────────────────────

    internal static readonly string TextoDeTipoInvalido =
        $"Tipo de baia inválido. Use um destes: {string.Join(", ", Enum.GetNames<BayType>())}.";

    private static bool TipoDeBaia(string? valor, BayType padrao, out BayType tipo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            tipo = padrao;
            return true;
        }
        return Enum.TryParse(valor, ignoreCase: true, out tipo);
    }

    private Task<bool> ExisteNomeAsync(Guid tenantId, string nome, Guid? exceto, CancellationToken ct) =>
        _db.Bays.IgnoreQueryFilters()
            .AnyAsync(b => b.TenantId == tenantId && b.Id != exceto && b.Name.ToLower() == nome.ToLower(), ct);

    private Task<int> ContarAgendamentosFuturosAsync(Guid tenantId, Guid baiaId, CancellationToken ct)
    {
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        return _db.Appointments.IgnoreQueryFilters()
            .CountAsync(a => a.TenantId == tenantId && a.BayId == baiaId && a.Date >= hoje
                             && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow, ct);
    }

    /// <summary>Resumo de um dia em uma linha, para o diff da auditoria ficar legível.</summary>
    private static string Resumo(WorkingHours h)
    {
        if (h.IsClosed || h.OpensAt is null || h.ClosesAt is null) return "fechado";
        var texto = $"{SettingsFaixas.Escrever(h.OpensAt.Value)}–{SettingsFaixas.Escrever(h.ClosesAt.Value)}";
        if (h.BreakStart is { } i && h.BreakEnd is { } f)
            texto += $" (almoço {SettingsFaixas.Escrever(i)}–{SettingsFaixas.Escrever(f)})";
        return texto;
    }
}
