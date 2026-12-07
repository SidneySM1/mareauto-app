using System.Net;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Vehicles.Fipe;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Veiculos;

/// <summary>
/// O que a tela de Integrações › FIPE promete e este cliente tem de cumprir (INTEGRACOES §4):
/// o <c>subscriptionToken</c> vai no header <c>X-Subscription-Token</c> da Parallelum, e
/// <c>cacheHoras</c> manda na validade do cache.
///
/// Os dois campos existiam na tela e eram IGNORADOS pelo cliente — configuração que não faz nada é
/// pior que campo ausente, porque quem configurou acredita que fez. Estes testes fecham a porta.
/// </summary>
public class FipeAssinaturaTests
{
    private const string Marcas = """[{"code":"1","name":"Honda"}]""";

    private sealed class TenantFake(Guid? id) : ICurrentTenant
    {
        public Guid? TenantId => id;
        public Guid? BranchId => null;
        public Guid? UserId => null;
        public string? Role => null;
        public string? UserName => null;
        public string? Email => null;
        public bool IsAuthenticated => id is not null;
    }

    private sealed class IntegracoesFake(FipeConfig config, FipeSecrets segredos) : IIntegrationSettingsReader
    {
        public Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
            Guid tenantId, string provider, CancellationToken ct)
            where TConfig : class, new()
            where TSecrets : class, new() =>
            Task.FromResult<IntegrationSnapshot<TConfig, TSecrets>?>(
                new IntegrationSnapshot<TConfig, TSecrets>(
                    true, (TConfig)(object)config, (TSecrets)(object)segredos, IntegrationStatus.Ok, null, null));

        public bool IsConfigured(Guid tenantId, string provider) => true;

        public void Invalidate(Guid tenantId, string provider) { }
    }

    private static (FipeClient Cliente, HandlerFalso Handler) Montar(
        FipeSecrets? segredos = null, FipeConfig? config = null, bool comTenant = true)
    {
        var handler = new HandlerFalso(_ => new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(Marcas, System.Text.Encoding.UTF8, "application/json"),
        });

        var cliente = new FipeClient(
            new FabricaFalsa(handler),
            new MemoryCache(new MemoryCacheOptions()),
            NullLogger<FipeClient>.Instance,
            new IntegracoesFake(config ?? new FipeConfig(), segredos ?? new FipeSecrets()),
            new TenantFake(comTenant ? Guid.CreateVersion7() : null));

        return (cliente, handler);
    }

    [Fact]
    public async Task Token_de_assinatura_vai_no_header_da_parallelum()
    {
        var (cliente, handler) = Montar(new FipeSecrets { SubscriptionToken = "  tok_123  " });

        await cliente.GetBrandsAsync(VehicleCategory.Car, default);

        var pedido = Assert.Single(handler.Pedidos);
        Assert.True(pedido.Headers.TryGetValues("X-Subscription-Token", out var valores));
        // Espaços em volta são erro de quem colou a chave, não parte dela.
        Assert.Equal("tok_123", Assert.Single(valores));
    }

    [Fact]
    public async Task Sem_token_a_consulta_sai_sem_header_e_funciona_igual()
    {
        var (cliente, handler) = Montar();

        var marcas = await cliente.GetBrandsAsync(VehicleCategory.Car, default);

        Assert.NotEmpty(marcas);
        Assert.False(Assert.Single(handler.Pedidos).Headers.Contains("X-Subscription-Token"));
    }

    [Fact]
    public async Task Token_vazio_na_tela_nao_vira_header_vazio()
    {
        var (cliente, handler) = Montar(new FipeSecrets { SubscriptionToken = "   " });

        await cliente.GetBrandsAsync(VehicleCategory.Car, default);

        Assert.False(Assert.Single(handler.Pedidos).Headers.Contains("X-Subscription-Token"));
    }

    [Fact]
    public async Task Cache_horas_zero_ou_absurdo_fica_dentro_de_limites_sensatos()
    {
        // Duas chamadas iguais: a segunda vem do cache, não da rede — com cacheHoras fora de faixa
        // o valor é apertado para 1..720 h em vez de desligar o cache ou guardar para sempre.
        var (cliente, handler) = Montar(config: new FipeConfig { CacheHoras = 0 });

        await cliente.GetBrandsAsync(VehicleCategory.Car, default);
        await cliente.GetBrandsAsync(VehicleCategory.Car, default);

        Assert.Single(handler.Pedidos);
    }

    [Fact]
    public async Task Fora_de_requisicao_a_fipe_segue_funcionando_sem_configuracao()
    {
        // Worker (sem tenant no escopo): a FIPE não exige chave, então não pode falhar por isso.
        var (cliente, handler) = Montar(new FipeSecrets { SubscriptionToken = "tok_123" }, comTenant: false);

        var marcas = await cliente.GetBrandsAsync(VehicleCategory.Car, default);

        Assert.NotEmpty(marcas);
        Assert.False(Assert.Single(handler.Pedidos).Headers.Contains("X-Subscription-Token"));
    }
}
