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
public sealed class PaymentChargeServiceTests : IDisposable
{
    private readonly FinanceiroBanco _banco = new();

    public void Dispose() => _banco.Dispose();

    /// <summary>Provedor de mentira: devolve o que o teste mandar e conta as chamadas.</summary>
    private sealed class ProvedorFake(PaymentProvider provider) : IPaymentChargeProvider
    {
        public PaymentProvider Provider => provider;
        public bool Configurado { get; set; } = true;
        public int Criacoes { get; private set; }
        public ResultadoDaCobranca Resultado { get; set; } =
            new(ProviderChargeId: "pay_1", CopiaECola: "00020126…", TxId: "OS1", StatusCru: "PENDING");
        public SituacaoDaCobranca? Situacao { get; set; }
        public EventoDeCobranca? Evento { get; set; }
        public PedidoDeCobranca? UltimoPedido { get; private set; }

        public bool IsConfigured(Guid tenantId) => Configurado;

        public bool Suporta(PaymentMethod? metodo) => MeiosDeCobranca.EhCobravel(metodo);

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
    private sealed class IntegracoesFake(string provedor, string[]? metodos = null, int maxParcelas = 6,
        bool clienteEscolhe = true) : IIntegrationSettingsReader
    {
        public bool Habilitado { get; set; } = true;

        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new()
        {
            var config = new TConfig();
            if (config is PixConfig pix)
            {
                pix.Provedor = provedor;
                pix.Metodos = metodos ?? ["Pix", "Credit", "Boleto"];
                pix.MaxParcelas = maxParcelas;
                pix.PermitirClienteEscolher = clienteEscolhe;
            }

            return Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(
                new IntegrationSnapshot<TConfig, TSecrets>(
                    Habilitado, config, new TSecrets(), IntegrationStatus.Ok, null, null));
        }

        public bool IsConfigured(Guid tenantId, string provider) => Habilitado;

        public void Invalidate(Guid tenantId, string provider) { }
    }

    private async Task<(PaymentChargeService Servico, ProvedorFake Provedor, FinanceiroBanco.Servicos S, ServiceOrder Os)>
        MontarAsync(AppDbContext db, string provedor = "asaas", decimal total = 500m,
            string[]? metodos = null, int maxParcelas = 6, bool clienteEscolhe = true)
    {
        var s = _banco.Montar(db);
        var os = _banco.OsPronta(db, numero: 1, total: total);
        await db.SaveChangesAsync();

        var fake = new ProvedorFake(provedor == "stripe" ? PaymentProvider.Stripe : PaymentProvider.Asaas);
        var servico = new PaymentChargeService(db, s.Pagamentos, NullLogger<PaymentChargeService>.Instance,
            new IntegracoesFake(provedor, metodos, maxParcelas, clienteEscolhe), [fake]);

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
        Assert.Equal(PaymentProvider.Asaas, cobranca!.Provider);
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
        provedor.Resultado = new ResultadoDaCobranca(ProviderChargeId: "pay_2", CopiaECola: "00020127…", TxId: "OS1", StatusCru: "PENDING");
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
        await servico.ProcessarWebhookAsync(_banco.TenantId, PaymentProvider.Asaas, "{}", Vazio, default);
        await servico.ProcessarWebhookAsync(_banco.TenantId, PaymentProvider.Asaas, "{}", Vazio, default);
        await servico.ProcessarWebhookAsync(_banco.TenantId, PaymentProvider.Asaas, "{}", Vazio, default);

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

        var aplicou = await servico.ProcessarWebhookAsync(_banco.TenantId, PaymentProvider.Asaas, "{}", Vazio, default);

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
        await servico.ProcessarWebhookAsync(_banco.TenantId, PaymentProvider.Asaas, "{}", Vazio, default);

        Assert.Single(db.Payments);
    }

    [Fact]
    public async Task Qr_vencido_vira_expirada_quando_alguem_abre_a_tela()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        provedor.Resultado = new ResultadoDaCobranca(ProviderChargeId: "pay_1", CopiaECola: "0002…", TxId: "OS1",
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


    // ───────────────────────── os meios além do PIX ─────────────────────────

    [Theory]
    [InlineData(PaymentMethod.Pix)]
    [InlineData(PaymentMethod.Credit)]
    [InlineData(PaymentMethod.Boleto)]
    public async Task Cobra_por_qualquer_meio_habilitado(PaymentMethod metodo)
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (cobranca, erro) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, metodo);

        Assert.Null(erro);
        Assert.Equal(metodo, cobranca!.Method);
        Assert.Equal(metodo, provedor.UltimoPedido!.Metodo);
    }

    [Fact]
    public async Task Link_aberto_nasce_sem_meio_para_o_cliente_escolher()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (cobranca, erro) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, metodo: null);

        Assert.Null(erro);
        Assert.Null(cobranca!.Method);
        Assert.Null(provedor.UltimoPedido!.Metodo);
    }

    [Fact]
    public async Task Meio_desligado_em_integracoes_nao_e_cobrado()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db, metodos: ["Pix"]);

        var (cobranca, erro) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, PaymentMethod.Credit);

        Assert.Null(cobranca);
        Assert.Contains("desligado", erro);
        // Nem chega ao provedor: desligar no card e cobrar de qualquer jeito seria a configuração
        // não valer para nada.
        Assert.Equal(0, provedor.Criacoes);
    }

    [Fact]
    public async Task Escolha_do_cliente_desligada_tambem_e_recusada()
    {
        using var db = _banco.Novo();
        var (servico, _, _, os) = await MontarAsync(db, clienteEscolhe: false);

        var (cobranca, erro) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, metodo: null);

        Assert.Null(cobranca);
        Assert.Contains("escolha pelo cliente", erro, StringComparison.OrdinalIgnoreCase);
    }

    [Theory]
    [InlineData(PaymentMethod.Cash)]
    [InlineData(PaymentMethod.Debit)]
    [InlineData(PaymentMethod.Check)]
    [InlineData(PaymentMethod.Transfer)]
    public async Task Meio_de_balcao_nao_vira_cobranca_online(PaymentMethod metodo)
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (cobranca, erro) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, metodo);

        Assert.Null(cobranca);
        Assert.Contains("registre", erro, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(0, provedor.Criacoes);
    }

    [Fact]
    public async Task Parcelas_sao_apertadas_ao_teto_da_oficina()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db, maxParcelas: 3);

        var (cobranca, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, PaymentMethod.Credit, parcelas: 12);

        Assert.Equal(3, cobranca!.Installments);
        Assert.Equal(3, provedor.UltimoPedido!.Parcelas);
    }

    [Fact]
    public async Task Parcelas_fora_do_cartao_sao_sempre_uma()
    {
        using var db = _banco.Novo();
        var (servico, _, _, os) = await MontarAsync(db);

        var (cobranca, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, PaymentMethod.Boleto, parcelas: 6);

        Assert.Equal(1, cobranca!.Installments);
    }

    [Fact]
    public async Task Meio_diferente_nao_reaproveita_a_cobranca_do_outro()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (pix, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, PaymentMethod.Pix);
        provedor.Resultado = new ResultadoDaCobranca(ProviderChargeId: "pay_2", CheckoutUrl: "https://prov/2", StatusCru: "PENDING");
        var (cartao, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, PaymentMethod.Credit);

        Assert.NotEqual(pix!.Id, cartao!.Id);
        Assert.Equal(2, provedor.Criacoes);
        // E a de PIX é fechada: duas vivas na mesma OS é o que o índice único proíbe.
        Assert.Equal(PaymentChargeStatus.Cancelled, (await db.PaymentCharges.FindAsync(pix.Id))!.Status);
    }

    // ───────────────────────── a baixa sabe o meio real ─────────────────────────

    [Fact]
    public async Task O_pagamento_registrado_usa_o_meio_que_o_cliente_usou()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        // Cobrança de link aberto: a oficina não escolheu meio nenhum.
        var (cobranca, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, metodo: null);

        // O cliente escolheu CARTÃO em 3× na página do provedor.
        provedor.Situacao = new SituacaoDaCobranca(PaymentChargeStatus.Paid, "CONFIRMED", DateTime.UtcNow, 500m, 482.50m,
            PaymentMethod.Credit, 3);

        await servico.AtualizarAsync(_banco.TenantId, cobranca!.Id, default);

        var pagamento = Assert.Single(db.Payments);
        Assert.Equal(PaymentMethod.Credit, pagamento.Method);
        Assert.Equal(3, pagamento.Installments);
        // 500 bruto, 482,50 líquido = 3,5% de tarifa. Sem isso o resumo do dia mostraria líquido
        // igual ao bruto e não bateria com o extrato do provedor.
        Assert.Equal(3.5m, pagamento.FeePercent);
        Assert.Equal(17.50m, pagamento.FeeAmount);
        Assert.Equal(482.50m, pagamento.NetAmount);
    }

    [Fact]
    public async Task Sem_liquido_do_provedor_nao_inventa_tarifa()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (cobranca, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default);
        provedor.Situacao = new SituacaoDaCobranca(PaymentChargeStatus.Paid, "RECEIVED", DateTime.UtcNow, 500m);

        await servico.AtualizarAsync(_banco.TenantId, cobranca!.Id, default);

        var pagamento = Assert.Single(db.Payments);
        // Nulo e não 0,00%: "não sabemos a tarifa" é diferente de "não houve tarifa".
        Assert.Null(pagamento.FeePercent);
        Assert.Equal(500m, pagamento.NetAmount);
    }

    [Fact]
    public async Task Sem_meio_informado_pelo_provedor_vale_o_meio_cobrado()
    {
        using var db = _banco.Novo();
        var (servico, provedor, _, os) = await MontarAsync(db);

        var (cobranca, _) = await servico.CriarAsync(_banco.TenantId, os.Id, 500m, null, default, PaymentMethod.Boleto);
        provedor.Situacao = new SituacaoDaCobranca(PaymentChargeStatus.Paid, "RECEIVED", DateTime.UtcNow, 500m);

        await servico.AtualizarAsync(_banco.TenantId, cobranca!.Id, default);

        Assert.Equal(PaymentMethod.Boleto, Assert.Single(db.Payments).Method);
    }

    [Fact]
    public async Task Meios_e_teto_vem_da_configuracao_da_oficina()
    {
        using var db = _banco.Novo();
        var (servico, _, _, _) = await MontarAsync(db, metodos: ["Pix", "Boleto"], maxParcelas: 4);

        var meios = await servico.MeiosAsync(_banco.TenantId, default);

        Assert.Equal([PaymentMethod.Pix, PaymentMethod.Boleto], meios);
        Assert.Equal(4, await servico.MaxParcelasAsync(_banco.TenantId, default));
    }

    [Fact]
    public async Task Sem_intermediario_nao_ha_meio_nenhum_para_cobrar()
    {
        using var db = _banco.Novo();
        var (servico, _, _, _) = await MontarAsync(db, provedor: "estatico");

        Assert.Empty(await servico.MeiosAsync(_banco.TenantId, default));
    }
    private static readonly IReadOnlyDictionary<string, string> Vazio =
        new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
}
