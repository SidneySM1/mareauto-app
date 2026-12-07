using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Payments;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// Cobrança com intermediário (FIN-09; INTEGRACOES §7): emite no provedor configurado — <b>PIX,
/// cartão de crédito com parcelas, boleto, ou um link em que o cliente escolhe</b> —, guarda o que o
/// cliente precisa para pagar e dá baixa quando o pagamento é confirmado.
///
/// REGRAS QUE EXPLICAM O CÓDIGO:
///
/// 1. <b>Uma cobrança viva por OS.</b> Antes de emitir, procura cobrança <c>Pending</c> não vencida
///    com o MESMO valor, meio e parcelas, e devolve aquela. Sem isso, abrir a tela duas vezes gera
///    duas cobranças do mesmo saldo — e o cliente pode pagar as duas. O índice único parcial da
///    migration é a segunda trava.
///
/// 2. <b>A baixa é idempotente.</b> Webhook repetido é o normal (todo PSP reenvia quando não recebe
///    200 na hora). Se a cobrança já está <c>Paid</c>, não se cria outro <c>Payment</c>.
///
/// 3. <b>Nada aqui bloqueia o balcão.</b> Provedor fora do ar devolve erro em texto e a tela segue
///    oferecendo dinheiro, maquininha própria e pagamento externo. Receber não pode depender de
///    internet.
///
/// 4. <b>O valor que vale é o CREDITADO</b> e <b>o meio que vale é o USADO.</b> O provedor diz
///    quanto entrou e por qual meio: num link aberto o cliente escolhe cartão quando a oficina
///    esperava PIX, e é o cartão que vai no <c>Payment</c> — senão o resumo do dia mente sobre a
///    taxa. Da mesma forma, valor menor que o cobrado registra o que entrou, nunca o que se pediu.
/// </summary>
public sealed class PaymentChargeService
{
    private readonly AppDbContext _db;
    private readonly IPaymentService _pagamentos;
    private readonly IIntegrationSettingsReader? _integracoes;
    private readonly IEnumerable<IPaymentChargeProvider> _provedores;
    private readonly ServiceOrders.OsLinks? _links;
    private readonly ILogger<PaymentChargeService> _log;

    /// <summary>
    /// <paramref name="integracoes"/>, <paramref name="provedores"/> e <paramref name="links"/> são
    /// opcionais: sem <c>AddIntegracoes()</c> o módulo financeiro sobe e a cobrança automática
    /// simplesmente não aparece; sem <c>AddOs()</c> o link de retorno do checkout fica no padrão do
    /// provedor.
    /// </summary>
    public PaymentChargeService(
        AppDbContext db,
        IPaymentService pagamentos,
        ILogger<PaymentChargeService> log,
        IIntegrationSettingsReader? integracoes = null,
        IEnumerable<IPaymentChargeProvider>? provedores = null,
        ServiceOrders.OsLinks? links = null)
    {
        _db = db;
        _pagamentos = pagamentos;
        _log = log;
        _integracoes = integracoes;
        _provedores = provedores ?? [];
        _links = links;
    }

    /// <summary>Provedor escolhido pela oficina. <see cref="PaymentProvider.Static"/> quando não há intermediário.</summary>
    public async Task<PaymentProvider> ProvedorAsync(Guid tenantId, CancellationToken ct)
    {
        if (_integracoes is null) return PaymentProvider.Static;

        var snap = await _integracoes.GetAsync<PixConfig, PixSecrets>(tenantId, IntegrationProviders.Pix, ct);
        if (snap is null || !snap.Enabled) return PaymentProvider.Static;

        return (snap.Config.Provedor?.Trim().ToLowerInvariant()) switch
        {
            "asaas" => PaymentProvider.Asaas,
            "stripe" => PaymentProvider.Stripe,
            _ => PaymentProvider.Static,
        };
    }

    /// <summary>
    /// Há intermediário configurado E com credencial válida — é o que a tela usa para decidir se
    /// oferece "Cobrar" (o pedido do dono: a opção aparece quando está configurado).
    /// </summary>
    public async Task<bool> TemCobrancaAutomaticaAsync(Guid tenantId, CancellationToken ct)
    {
        var provedor = await ProvedorAsync(tenantId, ct);
        if (provedor == PaymentProvider.Static) return false;
        return Provedor(provedor)?.IsConfigured(tenantId) == true;
    }

    /// <summary>
    /// Meios que a oficina pode cobrar pelo intermediário, na ordem em que o balcão usa. Vazio
    /// quando não há intermediário — a tela então só oferece registrar o que entrou por fora.
    /// </summary>
    public async Task<IReadOnlyList<PaymentMethod>> MeiosAsync(Guid tenantId, CancellationToken ct)
    {
        if (!await TemCobrancaAutomaticaAsync(tenantId, ct)) return [];

        var cfg = await ConfigAsync(tenantId, ct);
        var habilitados = cfg?.Metodos ?? [];

        return MeiosDeCobranca.Todos
            .Where(m => habilitados.Contains(m.ToString(), StringComparer.OrdinalIgnoreCase))
            .ToList();
    }

    /// <summary>Teto de parcelas do cartão configurado pela oficina (1–12).</summary>
    public async Task<int> MaxParcelasAsync(Guid tenantId, CancellationToken ct) =>
        Math.Clamp((await ConfigAsync(tenantId, ct))?.MaxParcelas ?? 1, 1, 12);

    /// <summary>A oficina deixa o cliente escolher o meio na página do provedor.</summary>
    public async Task<bool> PermiteClienteEscolherAsync(Guid tenantId, CancellationToken ct) =>
        (await ConfigAsync(tenantId, ct))?.PermitirClienteEscolher ?? false;

    /// <summary>
    /// Emite (ou reaproveita) a cobrança do saldo de uma OS. Commita quando cria.
    /// </summary>
    /// <param name="metodo">
    /// <c>Pix</c>, <c>Credit</c>, <c>Boleto</c> — ou <c>null</c> para o cliente escolher na página do
    /// provedor (é o caso do link mandado por WhatsApp).
    /// </param>
    /// <param name="parcelas">Parcelas do cartão; apertado ao teto configurado pela oficina.</param>
    public async Task<(PaymentCharge? Cobranca, string? Erro)> CriarAsync(
        Guid tenantId, Guid osId, decimal valor, Guid? atorId, CancellationToken ct,
        PaymentMethod? metodo = PaymentMethod.Pix, int parcelas = 1)
    {
        valor = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
        if (valor <= 0m) return (null, "Informe um valor maior que zero.");

        if (!MeiosDeCobranca.EhCobravel(metodo))
            return (null, $"{metodo} não é cobrado por intermediário — registre como pagamento recebido.");

        var provedor = await ProvedorAsync(tenantId, ct);
        if (provedor == PaymentProvider.Static)
            return (null, "Nenhum intermediário está configurado. Em Integrações › Pagamentos online, escolha Asaas ou Stripe.");

        var cliente = Provedor(provedor);
        if (cliente is null || !cliente.IsConfigured(tenantId))
            return (null, "A integração de pagamentos está incompleta. Confira a chave em Integrações › Pagamentos online.");

        if (!cliente.Suporta(metodo))
            return (null, $"O {provedor} não cobra por este meio.");

        // O meio tem de estar habilitado pela oficina: desligar cartão no card e ele aparecer no
        // balcão seria a configuração não valer para nada.
        var habilitados = await MeiosAsync(tenantId, ct);
        if (metodo is { } pedido && !habilitados.Contains(pedido))
            return (null, "Este meio está desligado em Integrações › Pagamentos online.");
        if (metodo is null && !await PermiteClienteEscolherAsync(tenantId, ct))
            return (null, "A escolha pelo cliente está desligada em Integrações › Pagamentos online.");

        parcelas = metodo == PaymentMethod.Credit
            ? Math.Clamp(parcelas, 1, await MaxParcelasAsync(tenantId, ct))
            : 1;

        var agora = DateTime.UtcNow;

        // 1. Cobrança viva do mesmo valor E do mesmo meio: devolve a que existe (regra 1 da classe).
        var vivas = await _db.PaymentCharges
            .Where(c => c.TenantId == tenantId && c.ServiceOrderId == osId && c.Status == PaymentChargeStatus.Pending)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        var reaproveitavel = vivas.FirstOrDefault(c =>
            c.Amount == valor && c.Provider == provedor && c.Method == metodo
            && c.Installments == parcelas && c.EstaViva(agora));
        if (reaproveitavel is not null) return (reaproveitavel, null);

        var os = await _db.ServiceOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return (null, "OS não encontrada.");
        if (os.Status == ServiceOrderStatus.Cancelled) return (null, "Esta OS está cancelada.");

        var dono = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == os.CustomerId && c.TenantId == tenantId, ct);

        var minutos = await ExpiraMinutosAsync(tenantId, ct);

        var resultado = await cliente.CriarAsync(tenantId, new PedidoDeCobranca(
            Valor: valor,
            Referencia: $"OS{os.Number}",
            Descricao: $"OS {os.Number} — serviços automotivos",
            Metodo: metodo,
            Parcelas: parcelas,
            ExpiraEm: agora.AddMinutes(minutos),
            NomeDoCliente: dono?.Name,
            DocumentoDoCliente: dono?.Document,
            EmailDoCliente: dono?.Email,
            UrlDeRetorno: _links?.Acompanhamento(os)), ct);

        if (!resultado.Ok) return (null, resultado.Erro ?? "Não deu para emitir a cobrança.");

        // 2. As cobranças antigas da OS ficam canceladas: duas abertas é o que a regra 1 evita.
        foreach (var antiga in vivas)
        {
            antiga.Status = PaymentChargeStatus.Cancelled;
            antiga.ProviderStatus = "substituida";
        }

        var cobranca = new PaymentCharge
        {
            TenantId = tenantId,
            ServiceOrderId = os.Id,
            CustomerId = os.CustomerId,
            Provider = provedor,
            Status = PaymentChargeStatus.Pending,
            Method = metodo,
            Installments = parcelas,
            Amount = valor,
            NetAmount = resultado.ValorLiquido,
            ProviderChargeId = resultado.ProviderChargeId,
            ProviderStatus = resultado.StatusCru,
            TxId = resultado.TxId,
            CopyPaste = resultado.CopiaECola,
            QrImageBase64 = resultado.QrImageBase64,
            CheckoutUrl = resultado.CheckoutUrl,
            ExpiresAt = resultado.ExpiraEm,
            CreatedById = atorId,
        };

        _db.PaymentCharges.Add(cobranca);
        await _db.SaveChangesAsync(ct);

        _log.LogInformation("Cobrança {Id} ({Meio}{Parcelas}) criada no {Provedor} para a OS #{Numero} ({Valor}).",
            cobranca.Id, metodo?.ToString() ?? "cliente escolhe", parcelas > 1 ? $" {parcelas}×" : "",
            provedor, os.Number, valor);

        return (cobranca, null);
    }

    /// <summary>
    /// Situação da cobrança agora: se continua pendente, pergunta ao provedor; se ele disser que caiu,
    /// registra o pagamento. É o que a tela chama enquanto o cliente está no balcão com o celular.
    /// </summary>
    public async Task<PaymentCharge?> AtualizarAsync(Guid tenantId, Guid cobrancaId, CancellationToken ct)
    {
        var cobranca = await _db.PaymentCharges
            .FirstOrDefaultAsync(c => c.Id == cobrancaId && c.TenantId == tenantId, ct);
        if (cobranca is null) return null;
        if (cobranca.Status != PaymentChargeStatus.Pending) return cobranca;

        var cliente = Provedor(cobranca.Provider);
        if (cliente is null || string.IsNullOrWhiteSpace(cobranca.ProviderChargeId))
        {
            await VencerSePassouAsync(cobranca, ct);
            return cobranca;
        }

        var situacao = await cliente.ConsultarAsync(tenantId, cobranca.ProviderChargeId, ct);
        if (situacao is null)
        {
            await VencerSePassouAsync(cobranca, ct);
            return cobranca;
        }

        await AplicarAsync(cobranca, situacao, ct);
        return cobranca;
    }

    /// <summary>
    /// Cancela a cobrança do nosso lado (o cliente pagou de outra forma). Não cancela no provedor: se
    /// o PIX cair depois, o webhook ainda encontra a cobrança e o dinheiro não fica órfão — quem
    /// recebeu em dobro resolve com estorno, que é reversível; perder um crédito não é.
    /// </summary>
    public async Task<bool> CancelarAsync(Guid tenantId, Guid cobrancaId, CancellationToken ct)
    {
        var cobranca = await _db.PaymentCharges
            .FirstOrDefaultAsync(c => c.Id == cobrancaId && c.TenantId == tenantId, ct);
        if (cobranca is null || cobranca.Status != PaymentChargeStatus.Pending) return false;

        cobranca.Status = PaymentChargeStatus.Cancelled;
        await _db.SaveChangesAsync(ct);
        return true;
    }

    /// <summary>
    /// Processa um webhook já atribuído a um tenant e a um provedor. Devolve <c>true</c> quando o
    /// evento foi válido e aplicado — o endpoint responde 200 de qualquer jeito.
    /// </summary>
    public async Task<bool> ProcessarWebhookAsync(Guid tenantId, PaymentProvider provedor, string corpo,
        IReadOnlyDictionary<string, string> headers, CancellationToken ct)
    {
        var cliente = Provedor(provedor);
        if (cliente is null) return false;

        var evento = await cliente.LerWebhook(tenantId, corpo, headers, ct);
        if (evento is null) return false;

        var cobranca = await _db.PaymentCharges.FirstOrDefaultAsync(
            c => c.TenantId == tenantId && c.ProviderChargeId == evento.ProviderChargeId, ct);

        if (cobranca is null)
        {
            // Pagamento de uma cobrança que não é nossa (ou de outro tenant no mesmo provedor).
            // Não é erro: registra para investigar e segue.
            _log.LogInformation("Webhook do {Provedor} sem cobrança correspondente ({Id}) no tenant {TenantId}.",
                provedor, evento.ProviderChargeId, tenantId);
            return false;
        }

        await AplicarAsync(cobranca, evento.Situacao, ct);
        return true;
    }

    /// <summary>Cobrança viva da OS, para a tela reabrir o QR em vez de emitir outro.</summary>
    public async Task<PaymentCharge?> VivaDaOsAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;
        var candidatas = await _db.PaymentCharges.AsNoTracking()
            .Where(c => c.TenantId == tenantId && c.ServiceOrderId == osId && c.Status == PaymentChargeStatus.Pending)
            .OrderByDescending(c => c.CreatedAt)
            .Take(5)
            .ToListAsync(ct);

        return candidatas.FirstOrDefault(c => c.EstaViva(agora));
    }

    // ───────────────────────── Interno ─────────────────────────

    private IPaymentChargeProvider? Provedor(PaymentProvider provedor) =>
        _provedores.FirstOrDefault(p => p.Provider == provedor);

    /// <summary>Configuração de pagamentos do tenant; <c>null</c> sem o módulo de integrações.</summary>
    private async Task<PixConfig?> ConfigAsync(Guid tenantId, CancellationToken ct)
    {
        if (_integracoes is null) return null;
        var snap = await _integracoes.GetAsync<PixConfig, PixSecrets>(tenantId, IntegrationProviders.Pix, ct);
        return snap is null || !snap.Enabled ? null : snap.Config;
    }

    private async Task<int> ExpiraMinutosAsync(Guid tenantId, CancellationToken ct)
    {
        // 5 min a 24 h: menos que isso o cliente não consegue abrir o app; mais que isso o QR
        // sobrevive ao dia de trabalho e alguém paga um saldo que já foi quitado no balcão.
        var cfg = await ConfigAsync(tenantId, ct);
        return Math.Clamp(cfg?.ExpiraMinutos ?? 60, 5, 1440);
    }

    /// <summary>
    /// Tarifa do provedor em % sobre o bruto, a partir do líquido que ele informou. <c>null</c>
    /// quando não há líquido ou ele é igual ao bruto — melhor nulo que uma taxa de 0,00% inventada.
    /// </summary>
    private static decimal? TaxaPercent(decimal bruto, decimal? liquido)
    {
        if (bruto <= 0m || liquido is not { } net || net <= 0m || net >= bruto) return null;
        return decimal.Round((bruto - net) / bruto * 100m, 2, MidpointRounding.AwayFromZero);
    }

    private async Task VencerSePassouAsync(PaymentCharge cobranca, CancellationToken ct)
    {
        if (cobranca.ExpiresAt is not { } ate || ate > DateTime.UtcNow) return;

        cobranca.Status = PaymentChargeStatus.Expired;
        await _db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Aplica a situação vinda do provedor. Só o caminho "pagou" tem efeito colateral: nasce o
    /// <c>Payment</c>, que é quem mexe no saldo da OS (via <see cref="IPaymentService"/>, com o
    /// <c>payment.received</c> e o recibo que ele já dispara).
    /// </summary>
    private async Task AplicarAsync(PaymentCharge cobranca, SituacaoDaCobranca situacao, CancellationToken ct)
    {
        cobranca.ProviderStatus = situacao.StatusCru ?? cobranca.ProviderStatus;

        if (situacao.Status != PaymentChargeStatus.Paid)
        {
            if (situacao.Status != PaymentChargeStatus.Pending) cobranca.Status = situacao.Status;
            await _db.SaveChangesAsync(ct);
            return;
        }

        // Idempotência (regra 2): webhook repetido não vira segundo pagamento.
        if (cobranca.Status == PaymentChargeStatus.Paid && cobranca.PaymentId is not null) return;

        var valor = situacao.ValorPago is > 0m ? situacao.ValorPago.Value : cobranca.Amount;

        // Regra 4: o meio que vale é o que o cliente USOU. Num link aberto ele escolhe, e a cobrança
        // nasceu sem meio; se nem o provedor informar, sobra PIX, que é o padrão da cobrança.
        var metodo = situacao.Metodo ?? cobranca.Method ?? PaymentMethod.Pix;
        var parcelas = metodo == PaymentMethod.Credit
            ? Math.Clamp(situacao.Parcelas ?? cobranca.Installments, 1, 12)
            : 1;

        // Guarda o que o provedor diz que vai cair, para o pagamento registrar a TARIFA real em vez
        // de um líquido igual ao bruto. No cartão isso é a diferença entre o resumo do dia bater com
        // o extrato ou não.
        cobranca.NetAmount = situacao.ValorLiquido ?? cobranca.NetAmount;
        var taxaPercent = TaxaPercent(valor, cobranca.NetAmount);

        var (pagamento, erro) = await _pagamentos.RegistrarAsync(new PedidoDePagamento(
            TenantId: cobranca.TenantId,
            OsId: cobranca.ServiceOrderId,
            Kind: PaymentKind.Settlement,
            Method: metodo,
            Valor: valor,
            Parcelas: parcelas,
            TaxaPercent: taxaPercent,
            Referencia: cobranca.TxId ?? cobranca.ProviderChargeId,
            Observacao: $"Baixa automática ({cobranca.Provider}).",
            ReceivableId: cobranca.ReceivableId,
            AtorNome: cobranca.Provider.ToString(),
            PagoEm: situacao.PagoEm ?? DateTime.UtcNow,
            PaymentChargeId: cobranca.Id), ct);

        if (erro is not null || pagamento is null)
        {
            // A cobrança FOI paga: marcar como paga mesmo sem o lançamento é melhor que esconder o
            // crédito — a tela mostra "pago, sem lançamento" e alguém registra à mão.
            _log.LogError("PIX confirmado na cobrança {Id} mas o lançamento falhou: {Erro}",
                cobranca.Id, erro?.Mensagem ?? "sem pagamento");
            cobranca.Status = PaymentChargeStatus.Paid;
            cobranca.PaidAt = situacao.PagoEm ?? DateTime.UtcNow;
            await _db.SaveChangesAsync(ct);
            return;
        }

        cobranca.Status = PaymentChargeStatus.Paid;
        cobranca.PaidAt = pagamento.PaidAt;
        cobranca.PaymentId = pagamento.Id;
        await _db.SaveChangesAsync(ct);

        _log.LogInformation("PIX da cobrança {Id} confirmado: pagamento {Pagamento} de {Valor}.",
            cobranca.Id, pagamento.Id, pagamento.Amount);
    }
}
