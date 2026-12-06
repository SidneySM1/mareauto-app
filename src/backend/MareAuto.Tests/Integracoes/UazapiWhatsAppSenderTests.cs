using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Uazapi;
using Microsoft.Extensions.Caching.Memory;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Integracoes;

/// <summary>
/// <c>UazapiWhatsAppSender</c> cumprindo o contrato neutro <see cref="IWhatsAppSender"/>
/// (INTEGRACOES §12): mapa de erro 401/4xx/5xx → <see cref="SendResult"/> e cache de 60 s do status.
/// </summary>
public sealed class UazapiWhatsAppSenderTests
{
    private readonly Guid _tenant = Guid.CreateVersion7();

    /// <summary>Dublê do cliente: responde o que o teste mandar e conta as chamadas.</summary>
    private sealed class UazapiFake : IUazapiClient
    {
        public bool Configurado = true;
        public Func<UazapiSendResponse>? AoEnviar;
        public Func<UazapiInstanceStatus>? AoLerStatus;
        public int ChamadasDeStatus;
        public int ChamadasDeEnvio;
        public string? UltimoDestino;

        public bool IsConfigured(Guid tenantId) => Configurado;

        public Task<UazapiSendResponse> SendTextAsync(Guid tenantId, string number, string text, CancellationToken ct)
        {
            ChamadasDeEnvio++;
            UltimoDestino = number;
            return Task.FromResult(AoEnviar?.Invoke() ?? new UazapiSendResponse("id", "PENDING", 200));
        }

        public Task<UazapiSendResponse> SendMediaAsync(Guid tenantId, string number, MediaMessage media, CancellationToken ct) =>
            SendTextAsync(tenantId, number, media.Caption ?? string.Empty, ct);

        public Task<UazapiInstanceStatus> GetInstanceStatusAsync(Guid tenantId, CancellationToken ct)
        {
            ChamadasDeStatus++;
            return Task.FromResult(AoLerStatus?.Invoke() ?? new UazapiInstanceStatus("connected", "5585999990000", null));
        }

        public Task<UazapiInstanceStatus> GetInstanceStatusAsync(string baseUrl, string token, CancellationToken ct) =>
            GetInstanceStatusAsync(Guid.Empty, ct);

        public Task<IReadOnlyList<WhatsAppGroup>> ListGroupsAsync(Guid tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<WhatsAppGroup>>([new WhatsAppGroup("120363@g.us", "Equipe")]);
    }

    private static (UazapiWhatsAppSender Sender, UazapiFake Fake) Montar()
    {
        var fake = new UazapiFake();
        var cache = new MemoryCache(new MemoryCacheOptions());
        return (new UazapiWhatsAppSender(fake, cache, NullLogger<UazapiWhatsAppSender>.Instance), fake);
    }

    [Fact]
    public async Task Envio_ok_devolve_provider_message_id()
    {
        var (sender, _) = Montar();
        var r = await sender.SendTextAsync(_tenant, "5585999990000", "oi", default);

        Assert.True(r.Ok);
        Assert.Equal("id", r.ProviderMessageId);
        Assert.False(r.Retryable);
    }

    [Fact]
    public async Task Token_invalido_401_nao_se_repete()
    {
        var (sender, fake) = Montar();
        fake.AoEnviar = () => throw new UazapiException(401, "{\"error\":\"unauthorized\"}",
            "Token inválido. Confira se é o token da INSTÂNCIA (não o token de servidor/admintoken).");

        var r = await sender.SendTextAsync(_tenant, "5585999990000", "oi", default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Equal(401, r.StatusCode);
        Assert.Contains("INSTÂNCIA", r.Error);
    }

    [Theory]
    [InlineData(400, false)]
    [InlineData(403, false)]
    [InlineData(404, false)]
    [InlineData(422, false)]
    [InlineData(429, true)]
    [InlineData(500, true)]
    [InlineData(502, true)]
    [InlineData(503, true)]
    public async Task Status_http_define_se_o_worker_repete(int status, bool repetivel)
    {
        var (sender, fake) = Montar();
        fake.AoEnviar = () => throw new UazapiException(status, null, "falhou");

        var r = await sender.SendTextAsync(_tenant, "5585999990000", "oi", default);

        Assert.False(r.Ok);
        Assert.Equal(repetivel, r.Retryable);
    }

    [Fact]
    public async Task Timeout_e_falha_de_rede_sao_repetiveis()
    {
        var (sender, fake) = Montar();
        fake.AoEnviar = () => throw new UazapiException(null, null, "O servidor do WhatsApp não respondeu em 15 segundos.");

        var r = await sender.SendTextAsync(_tenant, "5585999990000", "oi", default);

        Assert.True(r.Retryable);
    }

    [Fact]
    public async Task Sem_configuracao_nao_chama_o_provedor_e_nao_repete()
    {
        var (sender, fake) = Montar();
        fake.Configurado = false;

        var r = await sender.SendTextAsync(_tenant, "5585999990000", "oi", default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Equal(0, fake.ChamadasDeEnvio);
    }

    [Fact]
    public async Task Status_fica_em_cache_por_60_segundos()
    {
        var (sender, fake) = Montar();

        var a = await sender.GetStatusAsync(_tenant, default);
        var b = await sender.GetStatusAsync(_tenant, default);

        Assert.True(a.Connected);
        Assert.True(b.Connected);
        Assert.Equal(1, fake.ChamadasDeStatus);
    }

    [Fact]
    public async Task Invalidar_status_forca_nova_leitura()
    {
        var (sender, fake) = Montar();

        await sender.GetStatusAsync(_tenant, default);
        sender.InvalidarStatus(_tenant);
        await sender.GetStatusAsync(_tenant, default);

        Assert.Equal(2, fake.ChamadasDeStatus);
    }

    [Fact]
    public async Task Sem_configuracao_o_status_e_nao_configurado()
    {
        var (sender, fake) = Montar();
        fake.Configurado = false;

        var r = await sender.GetStatusAsync(_tenant, default);

        Assert.False(r.Configured);
        Assert.False(r.Connected);
        Assert.Equal("unknown", r.State);
    }

    [Fact]
    public async Task Falha_ao_ler_status_nao_lanca_e_vira_unknown()
    {
        var (sender, fake) = Montar();
        fake.AoLerStatus = () => throw new UazapiException(500, null, "servidor fora");

        var r = await sender.GetStatusAsync(_tenant, default);

        Assert.True(r.Configured);
        Assert.Equal("unknown", r.State);
        Assert.False(r.Connected);
    }

    [Fact]
    public async Task Listar_grupos_sem_configuracao_devolve_lista_vazia()
    {
        var (sender, fake) = Montar();
        fake.Configurado = false;

        Assert.Empty(await sender.ListGroupsAsync(_tenant, default));
    }

    [Theory]
    [InlineData("connected", "Sessão conectada")]
    [InlineData("connecting", "conectando")]
    [InlineData("disconnected", "desconectada")]
    [InlineData("hibernated", "hibernada")]
    [InlineData("unknown", "Não foi possível")]
    public void Detalhe_do_estado_sai_em_portugues(string estado, string trecho) =>
        Assert.Contains(trecho, UazapiWhatsAppSender.Detalhe(estado, null), StringComparison.OrdinalIgnoreCase);
}
