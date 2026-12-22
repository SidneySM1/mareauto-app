using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// O MOTOR DAS CONTAS FIXAS (FIN-05).
///
/// <para>
/// Três camadas impedem conta duplicada, e as três são necessárias: a consulta por
/// <c>GeneratedCount</c> (barata, pega o caso normal), o avanço de <c>NextDueDate</c> na MESMA
/// transação que insere, e o índice único <c>(tenant, regra, ocorrência)</c> — que é o único que
/// sobrevive a dois ticks concorrentes.
/// </para>
/// </summary>
public sealed class PayableScheduleService : IPayableScheduleService
{
    /// <summary>Teto por regra num tick. Regra criada com início em 2020 não despeja 80 contas de uma vez.</summary>
    public const int MaxOcorrenciasPorRegra = 12;

    /// <summary>Teto da janela de adiantamento, em dias.</summary>
    public const int MaxLeadDays = 90;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly INumberSequence _numeros;

    public PayableScheduleService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, INumberSequence numeros)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _numeros = numeros;
    }

    // ───────────────────────────── criar e editar ─────────────────────────────

    public async Task<(PayableSchedule? Regra, IReadOnlyList<Payable> Geradas, FinanceErro? Erro)> CriarAsync(
        PedidoDeContaFixa pedido, CancellationToken ct)
    {
        if (Invalido(pedido) is { } erro) return (null, [], erro);
        if (await CategoriaInvalidaAsync(pedido.TenantId, pedido.CategoriaId, ct) is { } erroCategoria)
            return (null, [], erroCategoria);

        // Idempotência das regras que nascem de um fato do sistema: devolve a que já existe em vez
        // de criar a segunda. Dois cliques no "Gerar conta fixa do salário" fariam o mesmo salário
        // sair duas vezes todo mês — e ninguém confere duas linhas iguais numa lista de uma.
        if (pedido.ChaveDeOrigem is { Length: > 0 } chave)
        {
            var existente = await _db.PayableSchedules.IgnoreQueryFilters()
                .FirstOrDefaultAsync(r => r.TenantId == pedido.TenantId && r.SourceKey == chave
                    && r.Status != PayableScheduleStatus.Ended, ct);
            if (existente is not null) return (existente, [], null);
        }

        var regra = new PayableSchedule { TenantId = pedido.TenantId, StartDate = pedido.Inicio };
        Aplicar(regra, pedido);
        regra.SourceKey = pedido.ChaveDeOrigem;

        // A primeira data é a própria âncora quando ela serve; `ProximaData(null)` respeita fim e
        // número de ocorrências desde o começo.
        regra.NextDueDate = regra.ProximaData(null);
        _db.PayableSchedules.Add(regra);

        _log.Log(FinanceiroEventKeys.EntidadeConta, regra.Id, "conta_fixa.criada",
            new { regra.Description, regra.Amount, regra.Frequency, regra.StartDate, regra.DayOfMonth });

        // Gera já: a pessoa acabou de cadastrar o aluguel e precisa ver as próximas na tela.
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var geradas = await GerarDaRegraAsync(regra, hoje, MaxOcorrenciasPorRegra, pedido.Origem, ct);

        await _uow.CommitAsync(ct);
        return (regra, geradas, null);
    }

    public async Task<(PayableSchedule? Regra, int Atualizadas, int Regeradas, FinanceErro? Erro)> AtualizarAsync(
        PedidoDeContaFixa pedido, CancellationToken ct)
    {
        if (pedido.Id is not { } id)
            return (null, 0, 0, new FinanceErro(CodigosDoFinanceiro.Validacao, "Informe a conta fixa a editar."));

        var regra = await _db.PayableSchedules.FirstOrDefaultAsync(s => s.Id == id && s.TenantId == pedido.TenantId, ct);
        if (regra is null) return (null, 0, 0, NaoEncontrada);
        if (ConflitoDeEdicao(regra, pedido.RowVersion)) return (null, 0, 0, Conflito);
        if (regra.Status == PayableScheduleStatus.Ended)
            return (null, 0, 0, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida, "Esta conta fixa já foi encerrada."));

        if (Invalido(pedido) is { } erro) return (null, 0, 0, erro);
        if (await CategoriaInvalidaAsync(pedido.TenantId, pedido.CategoriaId, ct) is { } erroCategoria)
            return (null, 0, 0, erroCategoria);

        // O CALENDÁRIO mudou? Só então vale cancelar e regerar — mudar o valor do aluguel não pode
        // bagunçar os números de ocorrência nem o histórico.
        var mudouCalendario = regra.Frequency != pedido.Frequencia
            || regra.Interval != Intervalo(pedido.Intervalo)
            || regra.DayOfMonth != DiaDoMes(pedido)
            || regra.UseLastDayOfMonth != pedido.UltimoDiaDoMes
            || regra.WeekendRule != pedido.AjusteDeVencimento
            || regra.EndDate != pedido.Fim
            || regra.MaxOccurrences != pedido.Ocorrencias;

        var antes = new { regra.Amount, regra.DayOfMonth, regra.Frequency, regra.Interval };
        Aplicar(regra, pedido);

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var futuras = await FuturasIntocadasAsync(regra, hoje, ct);

        var atualizadas = 0;
        var regeradas = 0;

        if (mudouCalendario)
        {
            // CANCELA, não apaga: "por que a ocorrência 7 sumiu" fica legível em activity_logs, e o
            // número não se reaproveita — senão o índice único deixaria de proteger.
            foreach (var conta in futuras)
            {
                conta.Status = PayableStatus.Cancelled;
                conta.Notes = Cortar($"{conta.Notes} · Cancelada: regra alterada em {hoje:dd/MM/yyyy}"
                    .TrimStart(' ', '·'), 500);
            }

            // A partir de ONTEM: a primeira ocorrência nova tem de poder cair HOJE. Com `null` a
            // busca voltaria ao início da série e traria datas que já passaram.
            regra.NextDueDate = regra.ProximaData(hoje.AddDays(-1));
            var novas = await GerarDaRegraAsync(regra, hoje, MaxOcorrenciasPorRegra, PayableOrigin.Recurrence, ct);
            regeradas = novas.Count;
        }
        else
        {
            foreach (var conta in futuras)
            {
                conta.Amount = regra.Amount;
                conta.ExpenseCategoryId = regra.ExpenseCategoryId;
                conta.SupplierId = regra.SupplierId;
                conta.PayeeName = regra.PayeeName;
                conta.Description = regra.Description;
                atualizadas++;
            }
        }

        _log.Log(FinanceiroEventKeys.EntidadeConta, regra.Id, "conta_fixa.editada",
            new { antes, depois = new { regra.Amount, regra.DayOfMonth, regra.Frequency, regra.Interval },
                  mudouCalendario, atualizadas, regeradas });

        await _uow.CommitAsync(ct);
        return (regra, atualizadas, regeradas, null);
    }

    // ───────────────────────────── pausar, retomar, encerrar ─────────────────────────────

    public async Task<(PayableSchedule? Regra, FinanceErro? Erro)> PausarAsync(Guid tenantId, Guid regraId,
        string? motivo, Guid? atorId, CancellationToken ct)
    {
        var regra = await _db.PayableSchedules.FirstOrDefaultAsync(s => s.Id == regraId && s.TenantId == tenantId, ct);
        if (regra is null) return (null, NaoEncontrada);
        if (regra.Status == PayableScheduleStatus.Ended)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida, "Esta conta fixa já foi encerrada."));

        regra.Status = PayableScheduleStatus.Paused;
        regra.PausedAt = DateTime.UtcNow;
        regra.PauseReason = Cortar(motivo, 200);

        _log.Log(FinanceiroEventKeys.EntidadeConta, regra.Id, "conta_fixa.pausada", new { motivo });
        await _uow.CommitAsync(ct);
        return (regra, null);
    }

    public async Task<(PayableSchedule? Regra, FinanceErro? Erro)> RetomarAsync(Guid tenantId, Guid regraId,
        DateOnly hoje, Guid? atorId, CancellationToken ct)
    {
        var regra = await _db.PayableSchedules.FirstOrDefaultAsync(s => s.Id == regraId && s.TenantId == tenantId, ct);
        if (regra is null) return (null, NaoEncontrada);
        if (regra.Status != PayableScheduleStatus.Paused)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida, "Esta conta fixa não está pausada."));

        regra.Status = PayableScheduleStatus.Active;
        regra.PausedAt = null;
        regra.PauseReason = null;

        // NÃO cobra o período pausado. Se cobrasse, uma pausa de dois meses viraria duas contas
        // vencidas no instante em que alguém religasse a regra — e ninguém pausa esperando isso.
        var proxima = regra.ProximaData(hoje.AddDays(-1));
        regra.NextDueDate = proxima;

        _log.Log(FinanceiroEventKeys.EntidadeConta, regra.Id, "conta_fixa.retomada", new { proxima });
        await _uow.CommitAsync(ct);
        return (regra, null);
    }

    public async Task<(PayableSchedule? Regra, int Canceladas, FinanceErro? Erro)> EncerrarAsync(Guid tenantId,
        Guid regraId, bool cancelarFuturas, DateOnly hoje, Guid? atorId, CancellationToken ct)
    {
        var regra = await _db.PayableSchedules.FirstOrDefaultAsync(s => s.Id == regraId && s.TenantId == tenantId, ct);
        if (regra is null) return (null, 0, NaoEncontrada);

        regra.Status = PayableScheduleStatus.Ended;
        regra.EndedAt = DateTime.UtcNow;
        regra.NextDueDate = null;

        var canceladas = 0;
        if (cancelarFuturas)
        {
            foreach (var conta in await FuturasIntocadasAsync(regra, hoje, ct))
            {
                conta.Status = PayableStatus.Cancelled;
                conta.Notes = Cortar($"{conta.Notes} · Cancelada: conta fixa encerrada".TrimStart(' ', '·'), 500);
                canceladas++;
            }
        }

        _log.Log(FinanceiroEventKeys.EntidadeConta, regra.Id, "conta_fixa.encerrada",
            new { cancelarFuturas, canceladas }, highlight: true);

        await _uow.CommitAsync(ct);
        return (regra, canceladas, null);
    }

    // ───────────────────────────── geração (o job) ─────────────────────────────

    public async Task<IReadOnlyList<Payable>> GerarOcorrenciasAsync(Guid tenantId, DateOnly hoje, int teto,
        CancellationToken ct)
    {
        var regras = await _db.PayableSchedules.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId
                && s.Status == PayableScheduleStatus.Active
                && s.NextDueDate != null)
            .OrderBy(s => s.NextDueDate)
            .ToListAsync(ct);

        var todas = new List<Payable>();
        foreach (var regra in regras)
        {
            if (todas.Count >= teto) break;
            var cabem = Math.Min(MaxOcorrenciasPorRegra, teto - todas.Count);
            todas.AddRange(await GerarDaRegraAsync(regra, hoje, cabem, PayableOrigin.Recurrence, ct));
        }
        return todas;
    }

    public async Task<int> EncerrarRegrasVencidasAsync(Guid tenantId, DateOnly hoje, CancellationToken ct)
    {
        var ativas = await _db.PayableSchedules.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && s.Status == PayableScheduleStatus.Active)
            .ToListAsync(ct);

        var encerradas = 0;
        foreach (var regra in ativas)
        {
            var acabou = regra.NextDueDate is null
                || (regra.MaxOccurrences is { } teto && await VivasAsync(regra, ct) >= teto);
            if (!acabou) continue;

            regra.Status = PayableScheduleStatus.Ended;
            regra.EndedAt = DateTime.UtcNow;
            regra.NextDueDate = null;
            encerradas++;
        }
        return encerradas;
    }

    /// <summary>
    /// O coração: gera o que vence até <c>hoje + LeadDays</c>, no máximo <paramref name="limite"/>.
    /// NÃO commita.
    /// </summary>
    private async Task<List<Payable>> GerarDaRegraAsync(PayableSchedule regra, DateOnly hoje, int limite,
        PayableOrigin origem, CancellationToken ct)
    {
        var geradas = new List<Payable>();
        if (limite <= 0 || !regra.PodeGerar) return geradas;

        var janela = hoje.AddDays(Math.Clamp(regra.LeadDays, 0, MaxLeadDays));

        // As VIVAS, não as geradas: uma edição de calendário cancela e regera, e contar as
        // canceladas encurtaria um carnê de 12 para 10 sem ninguém pedir.
        var vivas = regra.MaxOccurrences is null ? 0 : await VivasAsync(regra, ct);

        while (geradas.Count < limite && regra.NextDueDate is { } vencimento && vencimento <= janela)
        {
            if (regra.MaxOccurrences is { } teto && vivas + geradas.Count >= teto) break;

            var numero = regra.GeneratedCount + 1;

            var conta = new Payable
            {
                TenantId = regra.TenantId,
                Number = await _numeros.NextAsync(regra.TenantId, NumberSequenceKeys.Payable, ct),
                ExpenseCategoryId = regra.ExpenseCategoryId,
                Description = regra.Description,
                SupplierId = regra.SupplierId,
                PayeeName = regra.PayeeName,
                DueDate = vencimento,
                Amount = regra.Amount,
                Origin = origem,
                PayableScheduleId = regra.Id,
                OccurrenceNumber = numero,
                OccurrenceCount = regra.MaxOccurrences,
            };
            conta.RecalcularStatus(hoje);

            _db.Payables.Add(conta);
            geradas.Add(conta);

            // Avança NA MESMA transação que insere: é o que faz o reinício do processo não recomeçar
            // do zero. A garantia dura é o índice único, mas esta é a que evita chegar nele.
            regra.GeneratedCount = numero;
            regra.NextDueDate = regra.ProximaData(vencimento);
        }

        return geradas;
    }

    /// <summary>
    /// As ocorrências futuras que ninguém tocou: em aberto, sem nenhum pagamento e com vencimento
    /// de hoje em diante. É o único alvo que uma edição de regra pode reescrever.
    /// </summary>
    /// <summary>
    /// Quantas ocorrências da regra estão VIVAS, enxergando o que esta transação já fez.
    ///
    /// <para>
    /// Contar por <c>CountAsync</c> direto no banco estaria errado em dois caminhos reais, e os
    /// dois acontecem antes do commit: o job GERA e ENCERRA no mesmo tick (as recém-criadas ainda
    /// não existem no banco), e a edição de regra CANCELA e regera (as canceladas ainda constam
    /// vivas lá). <c>LoadAsync</c> + <c>Local</c> dá a visão mesclada — o rastreador preserva o
    /// estado em memória de quem já está sendo editado.
    /// </para>
    /// </summary>
    private async Task<int> VivasAsync(PayableSchedule regra, CancellationToken ct)
    {
        await _db.Payables.IgnoreQueryFilters()
            .Where(p => p.TenantId == regra.TenantId && p.PayableScheduleId == regra.Id)
            .LoadAsync(ct);

        return _db.Payables.Local.Count(p => p.TenantId == regra.TenantId
            && p.PayableScheduleId == regra.Id
            && p.Status != PayableStatus.Cancelled);
    }

    private Task<List<Payable>> FuturasIntocadasAsync(PayableSchedule regra, DateOnly hoje, CancellationToken ct) =>
        _db.Payables.IgnoreQueryFilters()
            .Where(p => p.TenantId == regra.TenantId
                && p.PayableScheduleId == regra.Id
                && p.Status == PayableStatus.Pending
                && p.PaidAmount == 0m
                && p.DueDate >= hoje)
            .ToListAsync(ct);

    // ───────────────────────────── bastidores ─────────────────────────────

    private static readonly FinanceErro NaoEncontrada =
        new(CodigosDoFinanceiro.NaoEncontrado, "Conta fixa não encontrada.");

    private static readonly FinanceErro Conflito =
        new(CodigosDoFinanceiro.ConflitoEdicao, "Alguém mexeu nesta conta fixa enquanto você editava. Abra de novo.");

    private static int Intervalo(int pedido) => Math.Clamp(pedido <= 0 ? 1 : pedido, 1, CalendarioDeRecorrencia.MaxIntervalo);

    private static int DiaDoMes(PedidoDeContaFixa pedido) =>
        Math.Clamp(pedido.DiaDoMes ?? pedido.Inicio.Day, 1, 31);

    private static FinanceErro? Invalido(PedidoDeContaFixa pedido)
    {
        if (string.IsNullOrWhiteSpace(pedido.Descricao) || pedido.Descricao.Trim().Length < 2)
            return new FinanceErro(CodigosDoFinanceiro.Validacao, "Diga o que é esta conta.");

        if (pedido.Valor <= 0m)
            return new FinanceErro(CodigosDoFinanceiro.Validacao, "O valor tem de ser maior que zero.");

        if (pedido.FornecedorId is null && string.IsNullOrWhiteSpace(pedido.Favorecido))
            return new FinanceErro(CodigosDoFinanceiro.Validacao, "Diga para quem é o pagamento.");

        if (pedido.Ocorrencias is { } n && n < 2)
            return new FinanceErro(CodigosDoFinanceiro.Validacao,
                "Conta fixa de uma vez só é lançamento avulso — use Nova conta.");

        if (pedido.Fim is { } fim && fim < pedido.Inicio)
            return new FinanceErro(CodigosDoFinanceiro.Validacao, "A data final é anterior ao início.");

        return null;
    }

    private async Task<FinanceErro?> CategoriaInvalidaAsync(Guid tenantId, Guid categoriaId, CancellationToken ct)
    {
        var existe = await _db.ExpenseCategories.IgnoreQueryFilters()
            .AnyAsync(c => c.Id == categoriaId && c.TenantId == tenantId && c.IsActive, ct);

        return existe ? null : new FinanceErro(CodigosDoFinanceiro.Validacao, "Escolha uma categoria ativa.");
    }

    private static void Aplicar(PayableSchedule regra, PedidoDeContaFixa pedido)
    {
        regra.ExpenseCategoryId = pedido.CategoriaId;
        regra.Description = pedido.Descricao.Trim();
        regra.Amount = Math.Round(pedido.Valor, 2, MidpointRounding.AwayFromZero);
        regra.Frequency = pedido.Frequencia;
        regra.Interval = Intervalo(pedido.Intervalo);
        regra.DayOfMonth = DiaDoMes(pedido);
        regra.UseLastDayOfMonth = pedido.UltimoDiaDoMes;
        regra.WeekendRule = pedido.AjusteDeVencimento;
        regra.EndDate = pedido.Fim;
        regra.MaxOccurrences = pedido.Ocorrencias;
        regra.SupplierId = pedido.FornecedorId;
        regra.PayeeName = Cortar(pedido.Favorecido, 120);
        regra.CreatedById ??= pedido.AtorId;
    }

    private static string? Cortar(string? texto, int max)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var limpo = texto.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }

    private uint? RowVersion(PayableSchedule regra)
    {
        var entry = _db.Entry(regra);
        return entry.Metadata.FindProperty("xmin") is null ? null : entry.Property<uint>("xmin").CurrentValue;
    }

    private bool ConflitoDeEdicao(PayableSchedule regra, uint? recebido)
    {
        if (recebido is null) return false;
        var atual = RowVersion(regra);
        return atual is not null && atual != recebido;
    }

    public uint? RowVersionDe(PayableSchedule regra) => RowVersion(regra);
}
