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
/// Cobrança PIX com intermediário (FIN-09; INTEGRACOES §7): emite no provedor configurado, guarda o
/// QR e dá baixa quando o pagamento é confirmado.
///
/// REGRAS QUE EXPLICAM O CÓDIGO:
///
/// 1. <b>Uma cobrança viva por OS.</b> Antes de emitir, procura cobrança <c>Pending</c> não vencida
///    com o MESMO valor e devolve aquela. Sem isso, abrir a tela duas vezes gera dois QR do mesmo
///    saldo — e o cliente pode pagar os dois. O índice único parcial da migration é a segunda trava.
///
/// 2. <b>A baixa é idempotente.</b> Webhook repetido é o normal (todo PSP reenvia quando não recebe
///    200 na hora). Se a cobrança já está <c>Paid</c>, não se cria outro <c>Payment</c>.
///
/// 3. <b>Nada aqui bloqueia o balcão.</b> Provedor fora do ar devolve erro em texto e a tela segue
///    oferecendo dinheiro, cartão e pagamento externo. Receber não pode depender de internet.
///
/// 4. <b>O valor que vale é o COBRADO.</b> O provedor devolve o valor creditado; se ele vier menor
///    (pagamento parcial, taxa descontada na origem), registra-se o que ele diz ter entrado, nunca o
///    que se pediu — senão o saldo da OS zera com dinheiro que não chegou.
/// </summary>
public sealed class PixChargeService
{
    private readonly AppDbContext _db;
    private readonly IPaymentService _pagamentos;
    private readonly IIntegrationSettingsReader? _integracoes;
    private readonly IEnumerable<IPixChargeProvider> _provedores;
    private readonly ILogger<PixChargeService> _log;

    /// <summary>
    /// <paramref name="integracoes"/> e <paramref name="provedores"/> são opcionais: sem
    /// <c>AddIntegracoes()</c> o módulo financeiro sobe e o PIX dinâmico simplesmente não aparece.
    /// </summary>
    public PixChargeService(
        AppDbContext db,
        IPaymentService pagamentos,
        ILogger<PixChargeService> log,
        IIntegrationSettingsReader? integracoes = null,
        IEnumerable<IPixChargeProvider>? provedores = null)
    {
        _db = db;
        _pagamentos = pagamentos;
        _log = log;
        _integracoes = integracoes;
        _provedores = provedores ?? [];
    }

    /// <summary>Provedor escolhido pela oficina. <see cref="PixProvider.Static"/> quando não há intermediário.</summary>
    public async Task<PixProvider> ProvedorAsync(Guid tenantId, CancellationToken ct)
    {
        if (_integracoes is null) return PixProvider.Static;

        var snap = await _integracoes.GetAsync<PixConfig, PixSecrets>(tenantId, IntegrationProviders.Pix, ct);
        if (snap is null || !snap.Enabled) return PixProvider.Static;

        return (snap.Config.Provedor?.Trim().ToLowerInvariant()) switch
        {
            "asaas" => PixProvider.Asaas,
            "stripe" => PixProvider.Stripe,
            _ => PixProvider.Static,
        };
    }

    /// <summary>
    /// Há intermediário configurado E com credencial válida — é o que a tela usa para decidir se
    /// mostra o botão "Gerar cobrança PIX" (o pedido do dono: a opção aparece quando está configurado).
    /// </summary>
    public async Task<bool> TemCobrancaAutomaticaAsync(Guid tenantId, CancellationToken ct)
    {
        var provedor = await ProvedorAsync(tenantId, ct);
        if (provedor == PixProvider.Static) return false;
        return Provedor(provedor)?.IsConfigured(tenantId) == true;
    }

    /// <summary>
    /// Emite (ou reaproveita) a cobrança do saldo de uma OS. Commita quando cria.
    /// </summary>
    public async Task<(PaymentCharge? Cobranca, string? Erro)> CriarAsync(
        Guid tenantId, Guid osId, decimal valor, Guid? atorId, CancellationToken ct)
    {
        valor = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
        if (valor <= 0m) return (null, "Informe um valor maior que zero.");

        var provedor = await ProvedorAsync(tenantId, ct);
        if (provedor == PixProvider.Static)
            return (null, "Nenhum intermediário de PIX está configurado. Em Integrações › PIX, escolha Asaas ou Stripe.");

        var cliente = Provedor(provedor);
        if (cliente is null || !cliente.IsConfigured(tenantId))
            return (null, "A integração de PIX está incompleta. Confira a chave em Integrações › PIX.");

        var agora = DateTime.UtcNow;

        // 1. Cobrança viva do mesmo valor: devolve a que existe (ver regra 1 na classe).
        var vivas = await _db.PaymentCharges
            .Where(c => c.TenantId == tenantId && c.ServiceOrderId == osId && c.Status == PaymentChargeStatus.Pending)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        var reaproveitavel = vivas.FirstOrDefault(c => c.Amount == valor && c.Provider == provedor && c.EstaViva(agora));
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
            ExpiraEm: agora.AddMinutes(minutos),
            NomeDoCliente: dono?.Name,
            DocumentoDoCliente: dono?.Document,
            EmailDoCliente: dono?.Email), ct);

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
            Amount = valor,
            ProviderChargeId = resultado.ProviderChargeId,
            ProviderStatus = resultado.StatusCru,
            TxId = resultado.TxId,
            CopyPaste = resultado.CopiaECola,
            QrImageBase64 = resultado.QrImageBase64,
            ExpiresAt = resultado.ExpiraEm,
            CreatedById = atorId,
        };

        _db.PaymentCharges.Add(cobranca);
        await _db.SaveChangesAsync(ct);

        _log.LogInformation("Cobrança PIX {Id} criada no {Provedor} para a OS #{Numero} ({Valor}).",
            cobranca.Id, provedor, os.Number, valor);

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
    public async Task<bool> ProcessarWebhookAsync(Guid tenantId, PixProvider provedor, string corpo,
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

    private IPixChargeProvider? Provedor(PixProvider provedor) =>
        _provedores.FirstOrDefault(p => p.Provider == provedor);

    private async Task<int> ExpiraMinutosAsync(Guid tenantId, CancellationToken ct)
    {
        if (_integracoes is null) return 60;
        var snap = await _integracoes.GetAsync<PixConfig, PixSecrets>(tenantId, IntegrationProviders.Pix, ct);
        // 5 min a 24 h: menos que isso o cliente não consegue abrir o app; mais que isso o QR
        // sobrevive ao dia de trabalho e alguém paga um saldo que já foi quitado no balcão.
        return Math.Clamp(snap?.Config.ExpiraMinutos ?? 60, 5, 1440);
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

        var (pagamento, erro) = await _pagamentos.RegistrarAsync(new PedidoDePagamento(
            TenantId: cobranca.TenantId,
            OsId: cobranca.ServiceOrderId,
            Kind: PaymentKind.Settlement,
            Method: PaymentMethod.Pix,
            Valor: valor,
            Referencia: cobranca.TxId ?? cobranca.ProviderChargeId,
            Observacao: $"Baixa automática do PIX ({cobranca.Provider}).",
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
