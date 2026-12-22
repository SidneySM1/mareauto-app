using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Contas a pagar (FIN-05). Molde de <see cref="ReceivableService"/>: valida, mexe, registra em
/// <c>activity_logs</c> e dá UM commit por operação — com o log e o evento dentro da mesma
/// transação, para não existir conta paga sem rastro nem aviso sem conta.
/// </summary>
public sealed class PayableService : IPayableService
{
    /// <summary>Máximo de avisos por conta vencida. Mesmo número da cobrança ao cliente (FIN-03).</summary>
    private const int MaxAvisos = 2;

    /// <summary>
    /// Janela mínima entre dois avisos da mesma conta. Não é "um por dia": dia LOCAL e instante UTC
    /// divergem na virada, e numa oficina a leste do UTC a comparação por dia nunca morderia.
    /// </summary>
    private static readonly TimeSpan JanelaDoAviso = TimeSpan.FromHours(20);

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly INumberSequence _numeros;

    public PayableService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, INumberSequence numeros)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _numeros = numeros;
    }

    // ───────────────────────────── lançar e editar ─────────────────────────────

    public async Task<(Payable? Conta, FinanceErro? Erro)> CriarAsync(PedidoDeConta pedido, CancellationToken ct)
    {
        if (Invalido(pedido) is { } erro) return (null, erro);
        if (await CategoriaInvalidaAsync(pedido.TenantId, pedido.CategoriaId, ct) is { } erroCategoria)
            return (null, erroCategoria);

        var conta = new Payable
        {
            TenantId = pedido.TenantId,
            Number = await _numeros.NextAsync(pedido.TenantId, NumberSequenceKeys.Payable, ct),
            Origin = PayableOrigin.Manual,
        };
        Aplicar(conta, pedido);
        conta.RecalcularStatus(DateOnly.FromDateTime(DateTime.UtcNow));

        _db.Payables.Add(conta);
        _log.Log(FinanceiroEventKeys.EntidadeConta, conta.Id, "conta.lancada",
            new { conta.Number, conta.Description, conta.Amount, conta.DueDate, conta.ExpenseCategoryId });

        await _uow.CommitAsync(ct);
        return (conta, null);
    }

    public async Task<(Payable? Conta, FinanceErro? Erro)> AtualizarAsync(PedidoDeConta pedido, CancellationToken ct)
    {
        if (pedido.Id is not { } id)
            return (null, new FinanceErro(CodigosDoFinanceiro.Validacao, "Informe a conta a editar."));

        var conta = await Carregar(pedido.TenantId, id, ct);
        if (conta is null) return (null, NaoEncontrada);
        if (ConflitoDeEdicao(conta, pedido.RowVersion)) return (null, Conflito);
        if (conta.Status == PayableStatus.Cancelled)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida, "Esta conta está cancelada."));

        if (Invalido(pedido) is { } erro) return (null, erro);
        if (await CategoriaInvalidaAsync(pedido.TenantId, pedido.CategoriaId, ct) is { } erroCategoria)
            return (null, erroCategoria);

        // O valor não pode cair abaixo do que já foi pago: o saldo ficaria negativo e a conta
        // viraria "paga" sem ninguém ter quitado a diferença.
        if (pedido.Valor < conta.PaidAmount)
            return (null, new FinanceErro(CodigosDoFinanceiro.Validacao,
                $"Esta conta já tem {conta.PaidAmount:N2} pago. O valor não pode ser menor que isso."));

        var antes = new { conta.Amount, conta.DueDate, conta.ExpenseCategoryId, conta.Description };
        Aplicar(conta, pedido);
        conta.RecalcularStatus(DateOnly.FromDateTime(DateTime.UtcNow));

        _log.Log(FinanceiroEventKeys.EntidadeConta, conta.Id, "conta.editada",
            new { antes, depois = new { conta.Amount, conta.DueDate, conta.ExpenseCategoryId, conta.Description } });

        await _uow.CommitAsync(ct);
        return (conta, null);
    }

    // ───────────────────────────── baixa ─────────────────────────────

    public async Task<(Payable? Conta, PayablePayment? Baixa, FinanceErro? Erro)> PagarAsync(
        PedidoDeBaixa pedido, CancellationToken ct)
    {
        var conta = await Carregar(pedido.TenantId, pedido.ContaId, ct);
        if (conta is null) return (null, null, NaoEncontrada);
        if (ConflitoDeEdicao(conta, pedido.RowVersion)) return (null, null, Conflito);

        if (conta.Status == PayableStatus.Cancelled)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                "Esta conta está cancelada e não aceita pagamento."));

        if (conta.Saldo <= 0m)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                "Esta conta já está quitada.", conta.Saldo));

        var valor = Arredondar(pedido.Valor ?? conta.Saldo);
        if (valor <= 0m)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.Validacao, "Informe um valor maior que zero."));

        if (valor > conta.Saldo)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.Validacao,
                $"Maior que o saldo desta conta ({conta.Saldo:N2}). Se pagou juros ou multa, lance "
                + "a diferença no campo de juros.", conta.Saldo));

        var baixa = new PayablePayment
        {
            TenantId = pedido.TenantId,
            PayableId = conta.Id,
            Amount = valor,
            LateFee = pedido.Juros is > 0m ? Arredondar(pedido.Juros.Value) : null,
            Discount = pedido.Desconto is > 0m ? Arredondar(pedido.Desconto.Value) : null,
            Method = pedido.Metodo,
            PaidOn = pedido.PagoEm ?? DateOnly.FromDateTime(DateTime.UtcNow),
            Reference = Cortar(pedido.Referencia, 120),
            PaidById = pedido.AtorId,
            ReceiptFileKey = Cortar(pedido.ComprovanteChave, 400),
            Status = PaymentRecordStatus.Paid,
            Notes = Cortar(pedido.Observacao, 500),
        };
        baixa.RecalcularDesembolso();
        _db.PayablePayments.Add(baixa);

        conta.PaidAmount = Arredondar(conta.PaidAmount + valor);
        conta.ApprovedById ??= pedido.AtorId;
        conta.ApprovedAt ??= DateTime.UtcNow;
        conta.RecalcularStatus(DateOnly.FromDateTime(DateTime.UtcNow));

        _log.Log(FinanceiroEventKeys.EntidadeConta, conta.Id, "conta.paga",
            new { valor, forma = pedido.Metodo.ToString(), baixa.LateFee, baixa.Discount,
                  desembolso = baixa.CashOut, saldoRestante = conta.Saldo, situacao = conta.Status.ToString() });

        await _uow.CommitAsync(ct);
        return (conta, baixa, null);
    }

    public async Task<(Payable? Conta, PayablePayment? Estorno, FinanceErro? Erro)> EstornarBaixaAsync(
        Guid tenantId, Guid baixaId, string motivo, Guid? atorId, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length < 3)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.Validacao, "Diga por que está estornando."));

        var baixa = await _db.PayablePayments.FirstOrDefaultAsync(
            b => b.Id == baixaId && b.TenantId == tenantId, ct);
        if (baixa is null)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.NaoEncontrado, "Pagamento não encontrado."));

        if (baixa.Status != PaymentRecordStatus.Paid)
            return (null, null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                "Este pagamento já foi estornado ou cancelado."));

        var conta = await Carregar(tenantId, baixa.PayableId, ct);
        if (conta is null) return (null, null, NaoEncontrada);

        baixa.Status = PaymentRecordStatus.Refunded;

        // Linha nova, nunca exclusão: é o histórico que a conciliação bancária lê, e apagar a
        // original faria o extrato do dia deixar de bater sem explicação.
        var estorno = new PayablePayment
        {
            TenantId = tenantId,
            PayableId = conta.Id,
            Amount = -baixa.Amount,
            Method = baixa.Method,
            PaidOn = DateOnly.FromDateTime(DateTime.UtcNow),
            PaidById = atorId,
            Status = PaymentRecordStatus.Paid,
            ReversalOfId = baixa.Id,
            Notes = Cortar($"Estorno: {motivo.Trim()}", 500),
        };
        estorno.RecalcularDesembolso();
        _db.PayablePayments.Add(estorno);

        conta.PaidAmount = Arredondar(Math.Max(0m, conta.PaidAmount - baixa.Amount));
        conta.RecalcularStatus(DateOnly.FromDateTime(DateTime.UtcNow));

        _log.Log(FinanceiroEventKeys.EntidadeConta, conta.Id, "conta.estornada",
            new { baixaId, valor = baixa.Amount, motivo = motivo.Trim(), situacao = conta.Status.ToString() },
            highlight: true);

        await _uow.CommitAsync(ct);
        return (conta, estorno, null);
    }

    // ───────────────────────────── cancelar e adiar ─────────────────────────────

    public async Task<(Payable? Conta, FinanceErro? Erro)> CancelarAsync(Guid tenantId, Guid contaId,
        string motivo, Guid? atorId, uint? rowVersion, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(motivo) || motivo.Trim().Length < 3)
            return (null, new FinanceErro(CodigosDoFinanceiro.Validacao, "Diga por que está cancelando."));

        var conta = await Carregar(tenantId, contaId, ct);
        if (conta is null) return (null, NaoEncontrada);
        if (ConflitoDeEdicao(conta, rowVersion)) return (null, Conflito);

        if (conta.Status == PayableStatus.Cancelled) return (conta, null);

        // Conta paga não se cancela: estorna-se a baixa. Cancelar aqui apagaria do relatório um
        // desembolso que de fato saiu do caixa.
        if (conta.PaidAmount > 0m)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                "Esta conta já tem pagamento registrado. Estorne o pagamento antes de cancelar."));

        conta.Status = PayableStatus.Cancelled;
        conta.Notes = Cortar($"{conta.Notes} · Cancelada: {motivo.Trim()}".TrimStart(' ', '·'), 500);

        _log.Log(FinanceiroEventKeys.EntidadeConta, conta.Id, "conta.cancelada",
            new { conta.Number, motivo = motivo.Trim() }, highlight: true);

        await _uow.CommitAsync(ct);
        return (conta, null);
    }

    public async Task<(Payable? Conta, FinanceErro? Erro)> AdiarAsync(Guid tenantId, Guid contaId,
        DateOnly novoVencimento, Guid? atorId, uint? rowVersion, CancellationToken ct)
    {
        var conta = await Carregar(tenantId, contaId, ct);
        if (conta is null) return (null, NaoEncontrada);
        if (ConflitoDeEdicao(conta, rowVersion)) return (null, Conflito);

        if (!conta.EstaAberta)
            return (null, new FinanceErro(CodigosDoFinanceiro.OperacaoInvalida,
                "Só dá para mudar o vencimento de conta em aberto."));

        var antes = conta.DueDate;
        conta.DueDate = novoVencimento;
        conta.RecalcularStatus(DateOnly.FromDateTime(DateTime.UtcNow));

        _log.Log(FinanceiroEventKeys.EntidadeConta, conta.Id, "conta.adiada",
            new { de = antes, para = novoVencimento });

        await _uow.CommitAsync(ct);
        return (conta, null);
    }

    // ───────────────────────────── o que o job usa ─────────────────────────────

    public async Task<int> MarcarVencidasAsync(Guid tenantId, DateOnly hoje, CancellationToken ct)
    {
        var abertas = await _db.Payables.IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId && p.Status == PayableStatus.Pending && p.DueDate < hoje)
            .ToListAsync(ct);

        foreach (var conta in abertas) conta.RecalcularStatus(hoje);
        return abertas.Count;
    }

    public async Task<IReadOnlyList<Payable>> ParaAvisarAsync(Guid tenantId, DateOnly hoje, CancellationToken ct)
    {
        var limite = DateTime.UtcNow - JanelaDoAviso;

        return await _db.Payables.IgnoreQueryFilters()
            .Where(p => p.TenantId == tenantId
                && p.Status == PayableStatus.Overdue
                && p.Amount > p.PaidAmount
                && p.RemindersSent < MaxAvisos
                && (p.LastReminderAt == null || p.LastReminderAt < limite))
            .OrderBy(p => p.DueDate)
            .ToListAsync(ct);
    }

    public async Task PrepararAvisoAsync(Payable conta, CancellationToken ct)
    {
        var favorecido = await FavorecidoAsync(conta, ct);
        var categoria = await NomeDaCategoriaAsync(conta.TenantId, conta.ExpenseCategoryId, ct);

        conta.RemindersSent++;
        conta.LastReminderAt = DateTime.UtcNow;

        _db.AddEvent(new PayableOverdueEvent(conta, favorecido, categoria));
    }

    // ───────────────────────────── bastidores ─────────────────────────────

    private static readonly FinanceErro NaoEncontrada =
        new(CodigosDoFinanceiro.NaoEncontrado, "Conta não encontrada.");

    private static readonly FinanceErro Conflito =
        new(CodigosDoFinanceiro.ConflitoEdicao, "Alguém mexeu nesta conta enquanto você editava. Abra de novo.");

    private Task<Payable?> Carregar(Guid tenantId, Guid id, CancellationToken ct) =>
        _db.Payables.FirstOrDefaultAsync(p => p.Id == id && p.TenantId == tenantId, ct);

    private static FinanceErro? Invalido(PedidoDeConta pedido)
    {
        if (string.IsNullOrWhiteSpace(pedido.Descricao) || pedido.Descricao.Trim().Length < 2)
            return new FinanceErro(CodigosDoFinanceiro.Validacao, "Diga o que é esta conta.");

        if (pedido.Valor <= 0m)
            return new FinanceErro(CodigosDoFinanceiro.Validacao, "O valor tem de ser maior que zero.");

        // Fornecedor OU favorecido: sem nenhum dos dois, a lista mostra uma dívida sem dono.
        if (pedido.FornecedorId is null && string.IsNullOrWhiteSpace(pedido.Favorecido))
            return new FinanceErro(CodigosDoFinanceiro.Validacao, "Diga para quem é o pagamento.");

        if (pedido.Competencia is { } c && c.Length > 0 && !System.Text.RegularExpressions.Regex.IsMatch(c, @"^\d{4}-\d{2}$"))
            return new FinanceErro(CodigosDoFinanceiro.Validacao, "A competência vai no formato AAAA-MM.");

        return null;
    }

    private async Task<FinanceErro?> CategoriaInvalidaAsync(Guid tenantId, Guid categoriaId, CancellationToken ct)
    {
        var existe = await _db.ExpenseCategories.IgnoreQueryFilters()
            .AnyAsync(c => c.Id == categoriaId && c.TenantId == tenantId && c.IsActive, ct);

        return existe ? null : new FinanceErro(CodigosDoFinanceiro.Validacao, "Escolha uma categoria ativa.");
    }

    private static void Aplicar(Payable conta, PedidoDeConta pedido)
    {
        conta.ExpenseCategoryId = pedido.CategoriaId;
        conta.Description = pedido.Descricao.Trim();
        conta.DueDate = pedido.Vencimento;
        conta.Amount = Arredondar(pedido.Valor);
        conta.SupplierId = pedido.FornecedorId;
        conta.PayeeName = Cortar(pedido.Favorecido, 120);
        conta.IssueDate = pedido.Emissao;
        conta.Competence = Cortar(pedido.Competencia, 7);
        conta.BarcodeLine = Cortar(pedido.LinhaDigitavel, 60);
        conta.DocumentFileKey = Cortar(pedido.DocumentoChave, 400);
        conta.Notes = Cortar(pedido.Observacao, 500);
    }

    /// <summary>Para quem se paga, em texto: o fornecedor quando há, o texto livre quando não.</summary>
    private async Task<string> FavorecidoAsync(Payable conta, CancellationToken ct)
    {
        if (conta.SupplierId is { } id)
        {
            var nome = await _db.Suppliers.IgnoreQueryFilters()
                .Where(s => s.Id == id && s.TenantId == conta.TenantId)
                .Select(s => s.Name)
                .FirstOrDefaultAsync(ct);
            if (!string.IsNullOrWhiteSpace(nome)) return nome;
        }
        return conta.PayeeName ?? conta.Description;
    }

    private async Task<string> NomeDaCategoriaAsync(Guid tenantId, Guid categoriaId, CancellationToken ct) =>
        await _db.ExpenseCategories.IgnoreQueryFilters()
            .Where(c => c.Id == categoriaId && c.TenantId == tenantId)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(ct) ?? "Outras despesas";

    private static decimal Arredondar(decimal valor) => Math.Round(valor, 2, MidpointRounding.AwayFromZero);

    private static string? Cortar(string? texto, int max)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var limpo = texto.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }

    private uint? RowVersion(Payable conta)
    {
        var entry = _db.Entry(conta);
        return entry.Metadata.FindProperty("xmin") is null ? null : entry.Property<uint>("xmin").CurrentValue;
    }

    private bool ConflitoDeEdicao(Payable conta, uint? recebido)
    {
        if (recebido is null) return false;
        var atual = RowVersion(conta);
        return atual is not null && atual != recebido;
    }

    public uint? RowVersionDe(Payable conta) => RowVersion(conta);
}
