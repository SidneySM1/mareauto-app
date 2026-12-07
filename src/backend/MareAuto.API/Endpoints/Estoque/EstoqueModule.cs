using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Stock;
using MareAuto.Infrastructure.Services.Stock.Jobs;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MareAuto.API.Endpoints.Estoque;

/// <summary>
/// Registro de DI do módulo <c>estoque</c> (PLANO §3.16). O integrador chama
/// <c>builder.Services.AddEstoque();</c> em <c>Program.cs</c>. As rotas se mapeiam sozinhas pela
/// varredura de <see cref="IEndpointModule"/>, então este método existe para os serviços, o job e o
/// HOOK DE SEED.
///
/// ── ONDE CHAMAR, NA ORDEM DO Program.cs ─────────────────────────────────────
/// DEPOIS de <c>AddCatalogo()</c> (fornecedor e peça são do catálogo), <c>AddOs()</c> e
/// <c>AddExecucao()</c>. Não por dependência de DI — tudo aqui aceita a ausência do pátio —, mas pela
/// ordem dos HOOKS DE SEED: as peças e as compras de demonstração saem dos fornecedores do catálogo e
/// as compras se ligam a OS que precisam existir primeiro. Um bom lugar é ao lado do
/// <c>AddFinanceiro()</c>, que é o outro módulo opcional de gestão.
///
/// TUDO COM ESCOPO, NADA SINGLETON: cada serviço aqui resolve <c>AppDbContext</c>. Um singleton cuja
/// fábrica pede serviço com escopo compila e estoura na primeira chamada.
///
/// DEPENDÊNCIA OPCIONAL, de propósito: <c>IPartRequestService</c> (a porta do módulo <c>execucao</c>)
/// é resolvido por <c>IServiceProvider.GetService</c> dentro do <see cref="StockService"/>. Sem o
/// pátio na árvore, a fila de pedidos de peça vem vazia e as três ações devolvem
/// <c>operacao_invalida</c> com a mensagem certa — nunca <c>InvalidOperationException</c> no primeiro
/// request. É isto que deixa o estoque subir sozinho num teste de integração.
/// </summary>
public static class EstoqueModule
{
    public static IServiceCollection AddEstoque(this IServiceCollection services)
    {
        services.AddScoped<IStockService, StockService>();
        services.AddScoped<IPurchaseService, PurchaseService>();

        // Fornecedor é do catálogo, e é de lá que vem a normalização de CPF/CNPJ e telefone. O
        // TryAdd cobre a instalação que registre o estoque sem o catálogo: a rota de atalho
        // `/api/estoque/fornecedores` continua funcionando em vez de dar 500 ao resolver o serviço.
        services.TryAddScoped<SupplierService>();

        // Regra de tempo (IScheduledJob) — executada pelo SchedulerWorker da fundação, tick de 1 min.
        // `stock.below_minimum` roda de hora em hora; o dedupe de 24 h por peça é do despachante
        // (NOTIFICACOES §5), não daqui.
        services.AddScoped<IScheduledJob, StockBelowMinimumJob>();

        // Hook de seed idempotente: peças de demonstração com saldo, movimentos que explicam esse
        // saldo e duas compras (uma a caminho, uma recebida).
        // NÃO liga a flag StockEnabled — isso é de Configurações › Módulos (PLANO §4.2, passo 10).
        SeedData.RegistrarHooksEstoque();

        return services;
    }
}
