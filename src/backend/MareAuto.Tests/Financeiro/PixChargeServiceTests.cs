using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Finance;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Payments;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Financeiro;

/// <summary>
/// Cobrança PIX com intermediário (FIN-09): emissão, reaproveitamento, baixa automática e webhook.
///
/// O provedor é um dublê — nenhum teste fala com o Asaas nem com o Stripe. O que se mede aqui é a
/// ORQUESTRAÇÃO, que é onde mora o dinheiro: cobrança duplicada, baixa duplicada e baixa que não
/// acontece. Os clientes HTTP de verdade têm teste próprio para o contrato de cada API.
/// </summary>
public sealed class PixChargeServiceTests : IDisposable
{
    private readonly FinanceiroBanco _banco = new();

    public void Dispose() => _banco.Dispose();

    /// <summary>Provedor de mentira: devolve o que o teste mandar e conta as chamadas.</summary>
    private sealed class ProvedorFake(PixProvider provider) : IPixChargeProvider
    {
        public PixProvider Provider => provider;
        public bool Configurado { get; set; } = true;
        public int Criacoes { get; private set; }
        public ResultadoDaCobranca Resultado { get; set; } = new("pay_1", "00020126…", null, "OS1", null, "PENDING");
        public SituacaoDaCobranca? Situacao { get; set; }
        public EventoDeCobranca? Evento { get; set; }
        public PedidoDeCobranca? UltimoPedido { get; private set; }

        public bool IsConfigured(Guid tenantId) => Configurado;

        public Task<ResultadoDaCobranca> CriarAsync(Guid tenantId, PedidoDeCobranca pedido, CancellationToken ct)
        {
            Criacoes++;
            UltimoPedido = pedido;
            return Task.FromResult(Resultado);
        }

        public Task<SituacaoDaCobranca?> ConsultarAsync(Guid tenantId, string providerChargeId, CancellationToken ct) =>
            Task.FromResult(Situacao);

        public Task<EventoDeCobranca?> LerWebhook(Guid tenantId, string corpo,
            IReadOnlyDictionary<string, string> headers, CancellationToken ct) =>
            Task.FromResult(Evento);
    }

    /// <summary>Leitor de integração que devolve a configuração de PIX que o teste pedir.</summary>
    private sealed class IntegracoesFake(string provedor) : IIntegrationSettingsReader
    {
        public bool Habilitado { get; set; } = true;

        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new()
        {
            var config = new TConfig();
            if (config is PixConfig pix) pix.Provedor = provedor;

            return Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(
                new IntegrationSnapshot<TConfig, TSecrets>(
                    Habilitado, config, new TSecrets(), IntegrationStatus.Ok, null, null));
        }

        public bool IsConfigured(Guid tenantId, string provider) => Habilitado;

        public void Invalidate(Guid tenantId, string provider) { }
    }

    private async Task<(PixChargeService Servico, ProvedorFake Provedor, FinanceiroBanco.Servicos S, ServiceOrder Os)>
        MontarAsync(AppDbContext db, string provedor = "asaas", decimal total = 500m)
    {
        var s = _banco.Montar(db);
        var os = _banco.OsPronta(db, numero: 1, total: total);
        await db.SaveChangesAsync();

        var fake = new ProvedorFake(provedor == "stripe" ? PixProvider.Stripe : PixProvider.Asaas);
        var servico = new PixChargeService(db, s.Pagamentos, NullLogger<PixChargeService>.Instance,
            new IntegracoesFake(provedor), [fake]);

        return (servico, fake, s, os);
    }

    // ───────────────────────── emissão ─────────────────────────

    [Fact]
    public async Task Emite_a_cobranca_e_guarda_o_qr()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (cobranca, erro) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);

        Assert.Null(erro);
        Assert.NotNull(cobranca);
        Assert.Equal(PixProvider.Asaas, cobranca!.Provider);
        Assert.Equal(PaymentChargeStatus.Pending, cobranca.Status);
        Assert.Equal(500m, cobranca.Amount);
        Assert.Equal("00020126…", cobranca.CopyPaste);
        Assert.Equal("pay_1", cobranca.ProviderChargeId);

        // A referência é a OS: é o que aparece no extrato do provedor e casa a conciliação manual.
        Assert.Equal($"OS{os.Number}", provedor.UltimoPedido!.Referencia);
    }

    [Fact]
    public async Task Duas_chamadas_do_mesmo_valor_reaproveitam_a_cobranca_viva()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (primeira, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);
        var (segunda, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);

        // Dois QR do mesmo saldo é o cliente pagando duas vezes: a segunda chamada devolve a mesma.
        Assert.Equal(primeira!.Id, segunda!.Id);
        Assert.Equal(1, provedor.Criacoes);
    }

    [Fact]
    public async Task Valor_diferente_emite_outra_e_cancela_a_anterior()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (primeira, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);
        provedor.Resultado = new ResultadoDaCobranca("pay_2", "00020127…", null, "OS1", null, "PENDING");
        var (segunda, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 300m, null, default);

        Assert.NotEqual(primeira!.Id, segunda!.Id);
        Assert.Equal(2, provedor.Criacoes);

        // A antiga NÃO fica aberta: duas cobranças vivas na mesma OS é o que o índice único proíbe.
        var antiga = await db.PaymentCharges.FindAsync(primeira.Id);
        Assert.Equal(PaymentChargeStatus.Cancelled, antiga!.Status);
    }

    [Fact]
    public async Task Sem_intermediario_configurado_nao_emite_e_explica()
    {
        using var db = _banco.Novo();
        var (servico, _, _, os) = await MontarAsync(db, provedor: "estatico");

        var (cobranca, erro) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);

        Assert.Null(cobranca);
        Assert.Contains("Integrações", erro);
        Assert.False(await servico.TemCobrancaAutomaticaAsync(_banco.TenantId, default));
    }

    [Fact]
    public async Task Provedor_fora_do_ar_devolve_o_erro_e_nao_grava_nada()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);
        provedor.Resultado = ResultadoDaCobranca.Falha("O Asaas não respondeu agora.");

        var (cobranca, erro) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);

        Assert.Null(cobranca);
        Assert.Equal("O Asaas não respondeu agora.", erro);
        Assert.Empty(db.PaymentCharges);
    }

    [Fact]
    public async Task Valor_zero_ou_negativo_nao_vira_cobranca()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        Assert.NotNull((await servico.CriarAsync(_banco.TenantId, os.Id, 0m, null, default)).Erro);
        Assert.NotNull((await servico.CriarAsync(_banco.TenantId, os.Id, -10m, null, default)).Erro);
        Assert.Equal(0, provedor.Criacoes);
    }

    // ───────────────────────── baixa ─────────────────────────

    [Fact]
    public async Task Pagamento_confirmado_vira_recebimento_e_abate_o_saldo()
    {
        using var db = _banco.Novo();
        var (servico, provedor, s, os) = await MontarAsync(db);

        var (cobranca, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);
        provedor.Situacao = new SituacaoDaCobranca(PaymentChargeStatus.Paid, "RECEIVED", DateTime.UtcNow, 500m);

        var atualizada = await servico.AtualizarAsync(_banco.TenantId, cobranca!.Id, default);

        Assert.Equal(PaymentChargeStatus.Paid, atualizada!.Status);
        Assert.NotNull(atualizada.PaymentId);

        var pagamento = await db.Payments.FindAsync(atualizada.PaymentId!.Value);
        Assert.Equal(PaymentMethod.Pix, pagamento!.Method);
        Assert.Equal(500m, pagamento.Amount);
        Assert.Equal(cobranca.Id, pagamento.PaymentChargeId);

        // E o saldo da OS some, que é o efeito que a entrega lê (RN-26).
        var saldo = await s.Pagamentos.SaldoAsync(_banco.TenantId, os.Id, default);
        Assert.Equal(0m, saldo!.Saldo);
        Assert.Contains("payment.received", s.Despachante.Chaves);
    }

    [Fact]
    public async Task Webhook_repetido_nao_gera_dois_recebimentos()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (cobranca, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);
        provedor.Evento = new EventoDeCobranca("pay_1",
            new SituacaoDaCobranca(PaymentChargeStatus.Paid, "RECEIVED", DateTime.UtcNow, 500m));

        // Todo PSP reenvia o webhook quando não recebe 200 na hora: três vezes é o normal, não o raro.
        await servico.ProcessarWebhookAsync(_banco.TenantId, PixProvider.Asaas, "{}", Vazio, default);
        await servico.ProcessarWebhookAsync(_banco.TenantId, PixProvider.Asaas, "{}", Vazio, default);
        await servico.ProcessarWebhookAsync(_banco.TenantId, PixProvider.Asaas, "{}", Vazio, default);

        Assert.Single(db.Payments);
        Assert.Equal(PaymentChargeStatus.Paid, (await db.PaymentCharges.FindAsync(cobranca!.Id))!.Status);
    }

    [Fact]
    public async Task Webhook_sem_evento_valido_nao_muda_nada()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);
        await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);

        // Assinatura inválida: o provedor devolve `null` em LerWebhook.
        provedor.Evento = null;

        var aplicou = await servico.ProcessarWebhookAsync(_banco.TenantId, PixProvider.Asaas, "{}", Vazio, default);

        Assert.False(aplicou);
        Assert.Empty(db.Payments);
    }

    [Fact]
    public async Task Valor_pago_menor_registra_o_que_entrou_e_nao_o_que_se_pediu()
    {
        using var db = _banco.Novo();
        var (servico, provedor, s, os) = await MontarAsync(db);

        var (cobranca, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);
        provedor.Situacao = new SituacaoDaCobranca(PaymentChargeStatus.Paid, "RECEIVED", DateTime.UtcNow, 450m);

        await servico.AtualizarAsync(_banco.TenantId, cobranca!.Id, default);

        var pagamento = Assert.Single(db.Payments);
        Assert.Equal(450m, pagamento.Amount);

        // Zerar o saldo com dinheiro que não chegou é o defeito que isto evita.
        var saldo = await s.Pagamentos.SaldoAsync(_banco.TenantId, os.Id, default);
        Assert.Equal(50m, saldo!.Saldo);
    }

    [Fact]
    public async Task Cobranca_cancelada_na_oficina_ainda_aceita_a_baixa_do_webhook()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (cobranca, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);
        Assert.True(await servico.CancelarAsync(_banco.TenantId, cobranca!.Id, default));

        // O cliente pagou de outra forma, a recepção cancelou — e o PIX cai depois. O crédito existe
        // no provedor: perder o lançamento é pior que ter de estornar.
        provedor.Evento = new EventoDeCobranca("pay_1",
            new SituacaoDaCobranca(PaymentChargeStatus.Paid, "RECEIVED", DateTime.UtcNow, 500m));
        await servico.ProcessarWebhookAsync(_banco.TenantId, PixProvider.Asaas, "{}", Vazio, default);

        Assert.Single(db.Payments);
    }

    [Fact]
    public async Task Qr_vencido_vira_expirada_quando_alguem_abre_a_tela()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        provedor.Resultado = new ResultadoDaCobranca("pay_1", "0002…", null, "OS1",
            ExpiraEm: DateTime.UtcNow.AddMinutes(-1), StatusCru: "PENDING");

        var (cobranca, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);
        provedor.Situacao = null; // provedor não respondeu

        var atualizada = await servico.AtualizarAsync(_banco.TenantId, cobranca!.Id, default);

        Assert.Equal(PaymentChargeStatus.Expired, atualizada!.Status);
        Assert.Null(await servico.VivaDaOsAsync(_banco.TenantId, os.Id, default));
    }

    // ───────────────────────── comprovante do pagamento externo ─────────────────────────

    [Fact]
    public async Task Pagamento_externo_guarda_o_comprovante_quando_existe()
    {
        using var db = _banco.Novo();
        var s = _banco.Montar(db);
        var os = _banco.OsPronta(db, numero: 7, total: 200m);
        await db.SaveChangesAsync();

        var (comComprovante, _) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            _banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Other, 100m,
            Observacao: "Depósito em conta",
            ComprovanteChave: "tenants/x/comprovantes/abc.jpg"), default);

        var (semComprovante, _) = await s.Pagamentos.RegistrarAsync(new PedidoDePagamento(
            _banco.TenantId, os.Id, PaymentKind.Settlement, PaymentMethod.Cash, 100m), default);

        Assert.Equal("tenants/x/comprovantes/abc.jpg", comComprovante!.ReceiptFileKey);
        // Opcional de propósito: exigir o papel travaria a fila do balcão.
        Assert.Null(semComprovante!.ReceiptFileKey);
    }

    private static readonly IReadOnlyDictionary<string, string> Vazio =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
