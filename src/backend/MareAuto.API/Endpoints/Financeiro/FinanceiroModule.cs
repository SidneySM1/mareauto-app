using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Finance;
using MareAuto.Infrastructure.Services.Finance.Jobs;

namespace MareAuto.API.Endpoints.Financeiro;

/// <summary>
/// Registro de DI do módulo <c>financeiro</c> (PLANO §3.17). O integrador chama
/// <c>services.AddFinanceiro();</c> em <c>Program.cs</c>, DEPOIS de <c>AddOs()</c> e
/// <c>AddIntegracoes()</c> — não por dependência de DI (tudo aqui aceita as duas coisas ausentes),
/// mas pela ordem dos HOOKS DE SEED: os pagamentos demo saem das OS entregues, que precisam existir
/// primeiro. As rotas se mapeiam sozinhas pela varredura de <c>IEndpointModule</c>.
///
/// TUDO COM ESCOPO, NADA SINGLETON: cada serviço aqui resolve <c>AppDbContext</c>. Um singleton cuja
/// fábrica pede serviço com escopo compila e estoura na primeira chamada (notas da Onda 1).
///
/// DEPENDÊNCIAS OPCIONAIS, de propósito:
/// <list type="bullet">
///   <item><c>IPixPayloadBuilder</c> e <c>IIntegrationSettingsReader</c> vêm de <c>AddIntegracoes()</c>;
///   sem eles o <see cref="FinancePix"/> devolve <c>null</c> e a forma PIX não aparece (INTEGRACOES §7
///   manda exatamente isso);</item>
///   <item><c>IServiceOrderService</c> e <c>OsLinks</c> vêm de <c>AddOs()</c>; sem eles o
///   <c>PaymentService</c> escreve os campos derivados na OS que ele mesmo carrega e o recibo sai sem
///   link público.</item>
/// </list>
/// Assim este módulo sobe sozinho num teste de integração, e a ausência de outro módulo nunca vira
/// <c>InvalidOperationException</c> no primeiro request.
/// </summary>
public static class FinanceiroModule
{
    public static IServiceCollection AddFinanceiro(this IServiceCollection services)
    {
        // PIX num lugar só (endpoint, aviso de "pagar depois" e cobrança de parcela).
        services.AddScoped<FinancePix>();

        // Cobrança PIX com intermediário (Asaas/Stripe). Os provedores vêm de AddIntegracoes(); sem
        // eles o serviço sobe com a lista vazia e a tela só oferece o PIX estático e o externo.
        services.AddScoped<PaymentChargeService>();

        // Chave da URL do webhook de PIX. Singleton: deriva de configuração e não toca no banco.
        services.AddSingleton<PagamentoWebhookTenantKey>();

        // Porta de leitura do módulo `orcamento` (quote_items pode não existir ainda; degrada em
        // silêncio). O integrador pode trocar por uma implementação tipada sem mexer no serviço.
        services.AddScoped<IFinanceQuotePort, FinanceQuotePort>();

        services.AddScoped<IPaymentService, PaymentService>();
        services.AddScoped<IReceivableService, ReceivableService>();
        services.AddScoped<ICommissionService, CommissionService>();

        // Contas a pagar (FIN-05) — o outro lado do caixa.
        services.AddScoped<IPayableService, PayableService>();
        services.AddScoped<IPayableScheduleService, PayableScheduleService>();

        // A porta que os OUTROS módulos chamam para a conta nascer sozinha (pedido de compra
        // recebido, comissão aprovada). Eles a resolvem como OPCIONAL, então sem este registro o
        // estoque e as comissões funcionam idênticos — é o que mantém os módulos independentes.
        services.AddScoped<IPayableAutomationPort, PayableAutomation>();

        // Regras de tempo (IScheduledJob) — executadas pelo SchedulerWorker da fundação, tick de 1 min.
        // `finance.receivable_overdue` vira Pending→Overdue e manda a cobrança de D+3/D+10 (FIN-03);
        // `finance.commission_generation` é a rede de segurança da comissão da entrega (FIN-04), já
        // que o gatilho de T26 vive em arquivo do módulo `os`.
        services.AddScoped<IScheduledJob, ReceivableOverdueJob>();
        services.AddScoped<IScheduledJob, CommissionGenerationJob>();

        // `finance.payable_due` (FIN-05): vira as vencidas e gera as ocorrências das contas fixas a
        // cada tick, e manda o briefing das contas de hoje só na janela das 9h.
        services.AddScoped<IScheduledJob, PayableDueJob>();

        // Hook de seed idempotente: pagamentos, parcelas (uma vencida) e comissões de demonstração.
        // NÃO liga a flag FinanceEnabled — isso é de Configurações › Módulos (PLANO §4.2, passo 10).
        SeedData.RegistrarHooksFinanceiro();

        // ── O outro lado do caixa (FIN-05) ──────────────────────────────────────────────────
        // As categorias de despesa entram em `PorTenant` e não em `Demo`: categoria é conteúdo
        // inicial que qualquer oficina quer ter, como os tipos de manutenção.
        SeedData.RegistrarHooksContasAPagar();

        return services;
    }
}
