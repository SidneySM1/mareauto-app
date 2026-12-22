using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Contas a receber (FIN-02/FIN-03).
///
/// O "pagar depois" é o ponto mais delicado do módulo: é a única porta que deixa um carro sair sem
/// pagamento. Por isso três coisas andam juntas aqui e em nenhum outro lugar:
/// <list type="number">
///   <item>as parcelas nascem com <c>AuthorizedById</c> — a liberação tem nome (RN-26);</item>
///   <item>a OS vai para <c>PaymentStatus=Later</c>, que é o que a entrega lê para liberar T26;</item>
///   <item>sai <c>payment.pending</c> ao cliente com o vencimento e o PIX, para a cobrança começar
///   combinada em vez de surpresa.</item>
/// </list>
///
/// IDEMPOTÊNCIA sem índice único: o acordo é por OS, e "já existe parcela em aberto nesta OS" devolve
/// o que existe. Um único em (OS, número) bloquearia refazer o acordo depois de cancelá-lo, que é
/// caso real de balcão.
/// </summary>
public sealed class ReceivableService : IReceivableService
{
    /// <summary>Dias do primeiro vencimento quando a tela não informa nada.</summary>
    public const int DiasPadraoDoPrimeiroVencimento = 30;

    /// <summary>Teto de parcelas de um acordo (um ano de prazo já é generoso para oficina).</summary>
    public const int MaxParcelas = 24;

    /// <summary>Dias de atraso em que o aviso sai (FIN-03). Máximo 2 avisos por parcela.</summary>
    public static readonly int[] DiasDeAviso = [3, 10];

    public const int MaxAvisos = 2;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IPaymentService _pagamentos;
    private readonly FinancePix _pix;

    /// <summary>
    /// Opcional como no <see cref="PaymentService"/>: <c>OsLinks</c> é registrado pelo módulo
    /// <c>os</c>, e os testes do financeiro montam este serviço sem ele.
    /// </summary>
    private readonly OsLinks? _links;

    public ReceivableService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IPaymentService pagamentos,
        FinancePix pix, OsLinks? links = null)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _pagamentos = pagamentos;
        _pix = pix;
        _links = links;
    }

    /// <summary>
    /// Link público da OS, que vira o BOTÃO do template na Meta. Sem ele os dois avisos de dinheiro
    /// (<c>payment.pending</c> e <c>receivable.overdue</c>) são recusados pela Meta e caem na uazapi
    /// — o canal que, por decisão do dono, é só do grupo.
    /// </summary>
    private string? Link(ServiceOrder os)
    {
        if (_links is null) return null;
        try { return _links.Acompanhamento(os); }
        catch { return null; }  // sem chave de assinatura o link não sai; a cobrança vale sem ele
    }

    // ───────────────────────── pagar depois ─────────────────────────

    public async Task<(IReadOnlyList<Receivable> Parcelas, FinanceErro? Erro)> PagarDepoisAsync(
        PedidoDePagarDepois pedido, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return ([], new FinanceErro(CodigosDoFinanceiro.NaoEncontrado, "OS não encontrada."));

        if (os.Status == ServiceOrderStatus.Cancelled)
            return ([], new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida, "Esta OS está cancelada."));

        // Já combinado: devolve o acordo existente (o POST pode repetir).
        var existentes = await _db.Receivables
            .Where(r => r.TenantId == pedido.TenantId && r.ServiceOrderId == os.Id
                        && (r.Status == ReceivableStatus.Pending || r.Status == ReceivableStatus.Overdue))
            .OrderBy(r => r.DueDate).ThenBy(r => r.InstallmentNumber)
            .ToListAsync(ct);
        if (existentes.Count > 0) return (existentes, null);

        var saldo = await SaldoAbertoAsync(os, ct);
        if (saldo <= 0m)
            return ([], new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                "Esta OS já está paga. Não há saldo para combinar para depois."));

        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var (parcelas, erro) = MontarParcelas(pedido, saldo, hoje);
        if (erro is not null) return ([], erro);

        var novas = parcelas.Select((p, i) => new Receivable
        {
            TenantId = pedido.TenantId,
            ServiceOrderId = os.Id,
            CustomerId = os.CustomerId,
            InstallmentNumber = i + 1,
            InstallmentCount = parcelas.Count,
            DueDate = p.Vencimento,
            Amount = p.Valor,
            PaidAmount = 0m,
            Status = p.Vencimento < hoje ? ReceivableStatus.Overdue : ReceivableStatus.Pending,
            AuthorizedById = pedido.AtorId,
            Notes = PaymentService.Corta(pedido.Observacao, 500),
        }).ToList();

        _db.Receivables.AddRange(novas);

        // A OS vai para Later NA MESMA TRANSAÇÃO: é esta linha que libera a entrega em RN-26.
        var situacao = await _pagamentos.RecalcularAsync(pedido.TenantId, os.Id, ct);

        var total = Math.Round(novas.Sum(r => r.Amount), 2, MidpointRounding.AwayFromZero);

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário", FinanceiroEventKeys.EntidadeParcela,
            novas[0].Id, "receber.combinado", new
            {
                osId = os.Id,
                osNumero = os.Number,
                parcelas = novas.Count,
                total,
                primeiroVencimento = novas[0].DueDate,
                observacao = novas[0].Notes,
                situacao = situacao.ToString(),
            }, highlight: true);

        var cliente = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == os.CustomerId && c.TenantId == os.TenantId, ct);
        var pix = await _pix.CopiaEColaAsync(pedido.TenantId, total, os.Number, ct);

        _db.AddEvent(new PaymentPendingEvent(novas[0], total, os.Number, pix, pedido.AtorNome, cliente?.Name, Link(os)));

        await _uow.CommitAsync(ct);
        return (novas, null);
    }

    /// <summary>
    /// Resolve as parcelas: as explícitas da tela (API §18) ou a divisão do saldo em
    /// <c>Quantidade</c> vezes. A divisão joga o CENTAVO DA SOBRA na ÚLTIMA parcela — somar as
    /// parcelas tem de dar exatamente o saldo, senão a OS nunca fecha.
    /// </summary>
    internal static (List<ParcelaPedida> Parcelas, FinanceErro? Erro) MontarParcelas(
        PedidoDePagarDepois pedido, decimal saldo, DateOnly hoje)
    {
        if (pedido.Parcelas is { Count: > 0 } informadas)
        {
            if (informadas.Count > MaxParcelas)
                return ([], new FinanceErro(CodigosDoFinanceiro.Validacao, $"No máximo {MaxParcelas} parcelas."));
            if (informadas.Any(p => p.Valor <= 0m))
                return ([], new FinanceErro(CodigosDoFinanceiro.Validacao, "Toda parcela precisa de um valor maior que zero."));

            var somado = Math.Round(informadas.Sum(p => p.Valor), 2, MidpointRounding.AwayFromZero);
            // Tolerância de 1 centavo: a tela divide em JavaScript e pode arredondar diferente.
            if (Math.Abs(somado - saldo) > 0.01m)
                return ([], new FinanceErro(CodigosDoFinanceiro.Validacao,
                    $"As parcelas somam {somado:N2} e o saldo é {saldo:N2}. Ajuste os valores."));

            return (informadas.OrderBy(p => p.Vencimento)
                .Select(p => new ParcelaPedida(p.Vencimento, Math.Round(p.Valor, 2, MidpointRounding.AwayFromZero)))
                .ToList(), null);
        }

        var quantidade = pedido.Quantidade is { } q ? q : 1;
        if (quantidade < 1 || quantidade > MaxParcelas)
            return ([], new FinanceErro(CodigosDoFinanceiro.Validacao, $"Informe de 1 a {MaxParcelas} parcelas."));

        var primeiro = pedido.PrimeiroVencimento ?? hoje.AddDays(DiasPadraoDoPrimeiroVencimento);
        var valorBase = Math.Round(saldo / quantidade, 2, MidpointRounding.ToZero);

        var lista = new List<ParcelaPedida>(quantidade);
        for (var i = 0; i < quantidade; i++)
        {
            var ultima = i == quantidade - 1;
            var valor = ultima ? Math.Round(saldo - valorBase * (quantidade - 1), 2, MidpointRounding.AwayFromZero) : valorBase;
            lista.Add(new ParcelaPedida(primeiro.AddMonths(i), valor));
        }
        return (lista, null);
    }

    // ───────────────────────── quitar ─────────────────────────

    public async Task<(Receivable? Parcela, Payment? Pagamento, FinanceErro? Erro)> QuitarAsync(
        PedidoDeQuitacao pedido, CancellationToken ct)
    {
        var parcela = await _db.Receivables.FirstOrDefaultAsync(r => r.Id == pedido.ParcelaId && r.TenantId == pedido.TenantId, ct);
        if (parcela is null) return (null, null, new FinanceErro(CodigosDoFinanceiro.NaoEncontrado, "Parcela não encontrada."));

        if (ConflitoDeEdicao(parcela, pedido.RowVersion))
            return (null, null, new FinanceErro(CodigosDoFinanceiro.ConflitoEdicao,
                "Esta parcela foi alterada por outra pessoa. Recarregue a página e tente de novo."));

        if (parcela.Status == ReceivableStatus.Cancelled)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida, "Esta parcela foi cancelada."));
        if (parcela.Saldo <= 0m)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida, "Esta parcela já está quitada."));

        var valor = Math.Round(pedido.Valor ?? parcela.Saldo, 2, MidpointRounding.AwayFromZero);
        if (valor <= 0m)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.Validacao, "Informe um valor maior que zero."));
        if (valor > parcela.Saldo)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.Validacao,
                $"O valor é maior que o saldo da parcela ({parcela.Saldo:N2}). Para receber mais, use o pagamento da OS."));

        // A baixa é um Payment como qualquer outro: entra no resumo do dia e gera recibo ao cliente.
        var (pagamento, erro) = await _pagamentos.RegistrarAsync(new PedidoDePagamento(
            TenantId: pedido.TenantId,
            OsId: parcela.ServiceOrderId,
            Kind: PaymentKind.Settlement,
            Method: pedido.Metodo,
            Valor: valor,
            Referencia: pedido.Referencia,
            ReceivableId: parcela.Id,
            AtorId: pedido.AtorId,
            AtorNome: pedido.AtorNome), ct);

        if (erro is not null) return (null, null, erro);

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário", FinanceiroEventKeys.EntidadeParcela,
            parcela.Id, "receber.quitado", new
            {
                valor,
                forma = pedido.Metodo.ToString(),
                saldoRestante = parcela.Saldo,
                situacao = parcela.Status.ToString(),
            });

        await _uow.CommitAsync(ct);
        return (parcela, pagamento, null);
    }

    // ───────────────────────── cobrar e cancelar ─────────────────────────

    public async Task<(Receivable? Parcela, FinanceErro? Erro)> CobrarAsync(Guid tenantId, Guid parcelaId,
        Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var parcela = await _db.Receivables.FirstOrDefaultAsync(r => r.Id == parcelaId && r.TenantId == tenantId, ct);
        if (parcela is null) return (null, new FinanceErro(CodigosDoFinanceiro.NaoEncontrado, "Parcela não encontrada."));
        if (!parcela.EstaAberta)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                $"Esta parcela está {FinanceTextos.SituacaoDaParcela(parcela.Status).ToLowerInvariant()}: não há o que cobrar."));

        if (!await PrepararAvisoAsync(parcela, manual: true, ct))
            return (null, new FinanceErro(CodigosDoFinanceiro.NaoEncontrado, "OS da parcela não encontrada."));

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", FinanceiroEventKeys.EntidadeParcela, parcela.Id,
            "receber.cobrado", new { avisos = parcela.RemindersSent, vencimento = parcela.DueDate, valor = parcela.Saldo });

        await _uow.CommitAsync(ct);
        return (parcela, null);
    }

    public async Task<(Receivable? Parcela, FinanceErro? Erro)> CancelarAsync(Guid tenantId, Guid parcelaId,
        string motivo, Guid? atorId, string? atorNome, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length < 3)
            return (null, new FinanceErro(CodigosDoFinanceiro.Validacao, "Diga o motivo do cancelamento."));

        var parcela = await _db.Receivables.FirstOrDefaultAsync(r => r.Id == parcelaId && r.TenantId == tenantId, ct);
        if (parcela is null) return (null, new FinanceErro(CodigosDoFinanceiro.NaoEncontrado, "Parcela não encontrada."));
        if (parcela.Status == ReceivableStatus.Paid)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                "Esta parcela está quitada. Para devolver o valor, estorne o pagamento."));

        parcela.Status = ReceivableStatus.Cancelled;
        parcela.Notes = PaymentService.Corta($"{parcela.Notes} · Cancelada: {motivo.Trim()}".TrimStart(' ', '·'), 500);

        // Sem parcela em aberto a OS deixa de ser "Later" e volta a Pending/Partial/Paid (RN-26).
        var situacao = await _pagamentos.RecalcularAsync(tenantId, parcela.ServiceOrderId, ct);

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", FinanceiroEventKeys.EntidadeParcela, parcela.Id,
            "receber.cancelado", new { motivo = motivo.Trim(), situacaoDaOs = situacao.ToString() }, highlight: true);

        await _uow.CommitAsync(ct);
        return (parcela, null);
    }

    // ───────────────────────── job ─────────────────────────

    public async Task<int> MarcarVencidasAsync(Guid tenantId, DateOnly hoje, CancellationToken ct)
    {
        var aVencer = await _db.Receivables
            .Where(r => r.TenantId == tenantId && r.Status == ReceivableStatus.Pending && r.DueDate < hoje)
            .ToListAsync(ct);

        foreach (var parcela in aVencer)
            parcela.RecalcularStatus(hoje);

        return aVencer.Count;
    }

    public async Task<IReadOnlyList<Receivable>> ParaAvisarAsync(Guid tenantId, DateOnly hoje, CancellationToken ct)
    {
        // Datas exatas de vencimento que fazem hoje ser D+3 ou D+10.
        var alvos = DiasDeAviso.Select(d => hoje.AddDays(-d)).ToList();

        var candidatas = await _db.Receivables
            .Where(r => r.TenantId == tenantId
                        && (r.Status == ReceivableStatus.Overdue || r.Status == ReceivableStatus.Pending)
                        && r.RemindersSent < MaxAvisos
                        && alvos.Contains(r.DueDate))
            .OrderBy(r => r.DueDate)
            .ToListAsync(ct);

        // Dois ticks no mesmo dia não mandam dois avisos: o último aviso é a segunda guarda (a
        // primeira é o dedupe de 3 dias da regra semeada em NOTIFICACOES §3).
        //
        // DOIS CRITÉRIOS, E NÃO SÓ O DIA: `hoje` é o dia LOCAL do tenant (o `SchedulerWorker` passa
        // `localNow`) e `LastReminderAt` é um instante UTC. Os dois caem em dias diferentes sempre
        // que o aviso sai perto da virada — e, num tenant em fuso À FRENTE do UTC, o dia UTC gravado
        // fica ANTES do dia local inteiro, então a comparação por dia nunca morde e o cliente recebe
        // o mesmo aviso de hora em hora. A janela de <see cref="JanelaDoAviso"/> fecha esse buraco
        // sem risco: D+3 e D+10 estão a sete dias um do outro, então nenhuma cobrança legítima cabe
        // dentro dela.
        var agora = DateTime.UtcNow;
        return candidatas
            .Where(r => r.Saldo > 0m)
            .Where(r => r.LastReminderAt is not { } ultimo
                        || (DateOnly.FromDateTime(ultimo) < hoje && ultimo <= agora - JanelaDoAviso))
            .ToList();
    }

    /// <summary>
    /// Tempo mínimo entre dois avisos da MESMA parcela. Cobre a divergência de fuso entre o dia local
    /// do tenant e o instante UTC gravado em <c>Receivable.LastReminderAt</c> (ver
    /// <see cref="ParaAvisarAsync"/>), com folga sobre o tick de 1 h do job.
    /// </summary>
    public static readonly TimeSpan JanelaDoAviso = TimeSpan.FromHours(20);

    public async Task<bool> PrepararAvisoAsync(Receivable parcela, bool manual, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == parcela.ServiceOrderId && o.TenantId == parcela.TenantId, ct);
        if (os is null) return false;

        var cliente = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == parcela.CustomerId && c.TenantId == parcela.TenantId, ct);

        var pix = await _pix.CopiaEColaAsync(parcela.TenantId, parcela.Saldo, os.Number, ct);

        parcela.RemindersSent += 1;
        parcela.LastReminderAt = DateTime.UtcNow;

        _db.AddEvent(new ReceivableOverdueEvent(parcela, os.Number, pix, cliente?.Name, manual, Link(os)));
        return true;
    }

    // ───────────────────────── utilitários ─────────────────────────

    /// <summary>
    /// Saldo que sobra para combinar: total da OS menos o já recebido. Lê os pagamentos em vez do
    /// <c>PaidTotal</c> gravado para o acordo nunca nascer com um centavo de diferença se a OS ficou
    /// desatualizada por um instante.
    /// </summary>
    private async Task<decimal> SaldoAbertoAsync(ServiceOrder os, CancellationToken ct)
    {
        var pago = await _db.Payments.AsNoTracking()
            .Where(p => p.TenantId == os.TenantId && p.ServiceOrderId == os.Id
                        && p.Status == PaymentRecordStatus.Paid && p.Kind != PaymentKind.Refund)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        return Math.Max(0m, Math.Round(os.Total - pago, 2, MidpointRounding.AwayFromZero));
    }

    /// <summary><c>xmin</c> da parcela (API §0); nulo fora do PostgreSQL (SQLite dos testes).</summary>
    private uint? RowVersion(Receivable parcela)
    {
        var entry = _db.Entry(parcela);
        return entry.Metadata.FindProperty("xmin") is null ? null : entry.Property<uint>("xmin").CurrentValue;
    }

    private bool ConflitoDeEdicao(Receivable parcela, uint? recebido)
    {
        if (recebido is null) return false;
        var atual = RowVersion(parcela);
        return atual is not null && atual != recebido;
    }

    /// <summary>Exposto para o endpoint devolver o <c>rowVersion</c> na resposta.</summary>
    public uint? RowVersionDe(Receivable parcela) => RowVersion(parcela);
}
