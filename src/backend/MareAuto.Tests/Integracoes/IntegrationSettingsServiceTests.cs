using System.Text.Json.Nodes;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace MareAuto.Tests.Integracoes;

/// <summary>
/// Regras do <c>PUT /api/integracoes/{provider}</c> (INTEGRACOES §0 e §12): mesclagem de config,
/// <b>segredo em branco não apaga</b>, <c>limparSegredos</c> apaga, e o valor do segredo nunca sai
/// (só <c>final4</c>).
/// </summary>
public sealed class IntegrationSettingsServiceTests : IDisposable
{
    private sealed class TenantFake : ICurrentTenant
    {
        public Guid? TenantId { get; set; }
        public Guid? BranchId => null;
        public Guid? UserId => null;
        public string? Role => null;
        public string? UserName => null;
        public string? Email => null;
        public bool IsAuthenticated => false;
    }

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();
    private readonly Guid _tenantId = Guid.CreateVersion7();
    private readonly EncryptionService _cripto = new(new string('k', 40));
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    public IntegrationSettingsServiceTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        using var db = Novo();
        db.Database.EnsureCreated();
        db.Tenants.Add(new Tenant { Id = _tenantId, Name = "Oficina Teste", Slug = "teste" });
        db.SaveChanges();
        _tenant.TenantId = _tenantId;
    }

    private AppDbContext Novo() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options, _tenant);

    private (AppDbContext Db, IntegrationSettingsService Servico) Abrir()
    {
        var db = Novo();
        var reader = new IntegrationSettingsReader(db, _cripto, _cache);
        return (db, new IntegrationSettingsService(db, _cripto, reader));
    }

    private static JsonObject Cfg(params (string Chave, string? Valor)[] campos)
    {
        var o = new JsonObject();
        foreach (var (chave, valor) in campos) o[chave] = valor;
        return o;
    }

    // ── Lista ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task Lista_sempre_traz_os_nove_cards_mesmo_sem_linha_no_banco()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            var lista = await servico.ListarAsync(_tenantId, default);

            // NOVE desde 13/12/2026. Três coisas que já foram card hoje são da PLATAFORMA, lidas
            // do ambiente, e saíram daqui pelo MESMO critério: configurar cada uma exige trabalho
            // que ninguém numa oficina mecânica faz.
            //
            //  · `meta`    — id de número, token de usuário de sistema, app secret, verify token,
            //                e o número é UM SÓ para todos os tenants (12/12/2026).
            //  · `storage` — usuário IAM e política de bucket. E o card nem mandava: a escolha
            //                Local/S3 sempre veio do ambiente (`IntegracoesModule`).
            //  · `email`   — domínio verificado com DKIM no provedor, senão a mensagem vira spam.
            //
            // O número cravado é o ponto: ele obriga quem mexe no catálogo a passar por aqui.
            // Provedor que falta na lista faz o PUT da tela responder 404 "Integração não
            // encontrada" e a tela não salva nada; provedor que sobra aparece como card que a
            // oficina não deveria nem ver.
            Assert.Equal(9, lista.Count);
            Assert.DoesNotContain(lista, v => v.Provider == IntegrationProviders.Meta);
            Assert.DoesNotContain(lista, v => v.Provider is "storage" or "email");
            Assert.All(lista, v => Assert.False(v.Enabled));
            Assert.All(lista, v => Assert.Equal(IntegrationStatus.Unknown, v.Status));
            Assert.Contains(lista, v => v.Provider == IntegrationProviders.Uazapi);
            Assert.Contains(lista, v => v.Provider == IntegrationProviders.Fiscal && !v.Disponivel);
        }
    }

    /// <summary>
    /// Banco EXISTENTE (inclusive a produção) tem linha de <c>storage</c> e de <c>email</c>, com
    /// segredo cifrado, gravada quando aquilo ainda era card. A migration
    /// <c>IntegracoesDaPlataforma</c> apaga essas linhas, mas uma base que ainda não migrou — ou
    /// um backup restaurado — vai chegar com elas. Nada pode quebrar por causa disso: a lista vem
    /// do catálogo, o GET responde 404 e o PUT responde 404.
    /// </summary>
    [Fact]
    public async Task Linha_orfa_de_provider_que_saiu_do_catalogo_nao_quebra_nem_aparece()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            db.IntegrationSettings.Add(new IntegrationSetting
            {
                TenantId = _tenantId,
                Provider = "storage",
                Enabled = true,
                ConfigJson = """{"provider":"S3","bucket":"mare-auto"}""",
                SecretsEncrypted = _cripto.Encrypt("""{"accessKey":"AKIA000","secretKey":"s3cr3t"}"""),
                SecretHints = """{"accessKey":"A000"}""",
            });
            db.IntegrationSettings.Add(new IntegrationSetting
            {
                TenantId = _tenantId,
                Provider = "email",
                Enabled = true,
                ConfigJson = """{"host":"smtp.exemplo.com","remetente":"oficina@exemplo.com"}""",
            });
            await db.SaveChangesAsync();

            var lista = await servico.ListarAsync(_tenantId, default);

            // A linha existe no banco e NÃO virou card: a tela não oferece o que ninguém deveria
            // configurar, e nenhum caso especial foi preciso para isso.
            Assert.Equal(9, lista.Count);
            Assert.DoesNotContain(lista, v => v.Provider is "storage" or "email");

            // O detalhe também não abre — é o 404 que o `GET`/`PUT /api/integracoes/storage` devolve.
            Assert.Null(await servico.ObterAsync(_tenantId, "storage", default));
            Assert.Null(await servico.ObterAsync(_tenantId, "email", default));

            // E o leitor responde "não configurado" em vez de lançar, mesmo com a linha ligada e
            // com todos os campos que a versão antiga exigia.
            var reader = new IntegrationSettingsReader(db, _cripto, new MemoryCache(new MemoryCacheOptions()));
            Assert.False(reader.IsConfigured(_tenantId, "storage"));
            Assert.False(reader.IsConfigured(_tenantId, "email"));
        }
    }

    [Fact]
    public async Task Provider_desconhecido_nao_existe()
    {
        var (db, servico) = Abrir();
        using (db) Assert.Null(await servico.ObterAsync(_tenantId, "telepatia", default));
    }

    // ── Segredos ────────────────────────────────────────────────────────────

    [Fact]
    public async Task Segredo_salvo_volta_so_com_os_quatro_ultimos_caracteres()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            await servico.SalvarAsync(_tenantId, IntegrationProviders.Uazapi, new IntegrationSettingsService.Pedido(
                Enabled: true,
                Config: Cfg(("baseUrl", "https://minha.uazapi.com")),
                Segredos: new Dictionary<string, string?> { ["token"] = "4f1c0000000000c9e2" },
                LimparSegredos: null), null, default);
            await db.SaveChangesAsync();

            var visao = await servico.ObterAsync(_tenantId, IntegrationProviders.Uazapi, default);

            Assert.NotNull(visao);
            Assert.True(visao.Segredos["token"].Configurado);
            Assert.Equal("c9e2", visao.Segredos["token"].Final4);
            // O valor completo não aparece em lugar nenhum da visão.
            Assert.DoesNotContain("4f1c0000000000c9e2", visao.Config.ToJsonString());
        }
    }

    [Fact]
    public async Task Segredo_em_branco_nao_apaga_o_que_esta_salvo()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            await servico.SalvarAsync(_tenantId, IntegrationProviders.Uazapi, new IntegrationSettingsService.Pedido(
                true, Cfg(("baseUrl", "https://a.uazapi.com")),
                new Dictionary<string, string?> { ["token"] = "token-original-abcd" }, null), null, default);
            await db.SaveChangesAsync();

            // É exatamente o que a tela manda quando o usuário só muda a URL: campo de segredo vazio.
            foreach (var vazio in new string?[] { "", "   ", null })
            {
                await servico.SalvarAsync(_tenantId, IntegrationProviders.Uazapi, new IntegrationSettingsService.Pedido(
                    null, Cfg(("baseUrl", "https://b.uazapi.com")),
                    new Dictionary<string, string?> { ["token"] = vazio }, null), null, default);
                await db.SaveChangesAsync();
            }

            var visao = await servico.ObterAsync(_tenantId, IntegrationProviders.Uazapi, default);
            Assert.True(visao!.Segredos["token"].Configurado);
            Assert.Equal("abcd", visao.Segredos["token"].Final4);
            Assert.Equal("https://b.uazapi.com", visao.Config["baseUrl"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task Limpar_segredos_apaga_de_verdade()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            await servico.SalvarAsync(_tenantId, IntegrationProviders.Uazapi, new IntegrationSettingsService.Pedido(
                true, null, new Dictionary<string, string?> { ["token"] = "abc1234" }, null), null, default);
            await db.SaveChangesAsync();

            await servico.SalvarAsync(_tenantId, IntegrationProviders.Uazapi, new IntegrationSettingsService.Pedido(
                null, null, null, ["token"]), null, default);
            await db.SaveChangesAsync();

            var visao = await servico.ObterAsync(_tenantId, IntegrationProviders.Uazapi, default);
            Assert.False(visao!.Segredos["token"].Configurado);
            Assert.Null(visao.Segredos["token"].Final4);

            var linha = await db.IntegrationSettings.IgnoreQueryFilters()
                .FirstAsync(s => s.TenantId == _tenantId && s.Provider == IntegrationProviders.Uazapi);
            Assert.Null(linha.SecretsEncrypted);
        }
    }

    [Fact]
    public async Task Segredo_de_outro_provedor_e_ignorado()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            // "apiKey" não é campo do uazapi: não deve virar segredo dele.
            await servico.SalvarAsync(_tenantId, IntegrationProviders.Uazapi, new IntegrationSettingsService.Pedido(
                true, null, new Dictionary<string, string?> { ["apiKey"] = "kyllm_live_x" }, null), null, default);
            await db.SaveChangesAsync();

            var linha = await db.IntegrationSettings.IgnoreQueryFilters()
                .FirstAsync(s => s.TenantId == _tenantId && s.Provider == IntegrationProviders.Uazapi);
            Assert.Null(linha.SecretsEncrypted);
        }
    }

    [Fact]
    public async Task Segredo_fica_cifrado_no_banco()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            await servico.SalvarAsync(_tenantId, IntegrationProviders.KyLlm, new IntegrationSettingsService.Pedido(
                true, null, new Dictionary<string, string?> { ["apiKey"] = "kyllm_live_segredo" }, null), null, default);
            await db.SaveChangesAsync();

            var linha = await db.IntegrationSettings.IgnoreQueryFilters()
                .FirstAsync(s => s.TenantId == _tenantId && s.Provider == IntegrationProviders.KyLlm);

            Assert.NotNull(linha.SecretsEncrypted);
            Assert.DoesNotContain("kyllm_live_segredo", linha.SecretsEncrypted);
            Assert.True(_cripto.TryDecrypt(linha.SecretsEncrypted!, out var claro));
            Assert.Contains("kyllm_live_segredo", claro);
        }
    }

    // ── Config ──────────────────────────────────────────────────────────────

    [Fact]
    public void Mesclagem_de_config_respeita_null_e_string_vazia()
    {
        var tocados = new List<string>();
        var resultado = IntegrationSettingsService.Mesclar(
            """{"baseUrl":"https://a.com","grupoJid":"120@g.us","delayMinMs":2000}""",
            Cfg(("baseUrl", "https://b.com"), ("grupoJid", ""), ("delayMinMs", null)),
            tocados);

        Assert.Equal("https://b.com", resultado["baseUrl"]!.GetValue<string>());   // substituiu
        Assert.Equal("", resultado["grupoJid"]!.GetValue<string>());               // "" limpa
        Assert.Equal(2000, resultado["delayMinMs"]!.GetValue<int>());              // null não mexe
        Assert.Equal(["baseUrl", "grupoJid"], tocados);
    }

    [Fact]
    public async Task Mudar_configuracao_zera_o_status_anterior()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            await servico.SalvarAsync(_tenantId, IntegrationProviders.Uazapi, new IntegrationSettingsService.Pedido(
                true, Cfg(("baseUrl", "https://a.uazapi.com")), null, null), null, default);
            await db.SaveChangesAsync();
            await servico.AtualizarStatusAsync(_tenantId, IntegrationProviders.Uazapi, IntegrationStatus.Ok,
                "Sessão conectada.", "5585999990000", default);

            await servico.SalvarAsync(_tenantId, IntegrationProviders.Uazapi, new IntegrationSettingsService.Pedido(
                null, Cfg(("baseUrl", "https://outra.uazapi.com")), null, null), null, default);
            await db.SaveChangesAsync();

            var visao = await servico.ObterAsync(_tenantId, IntegrationProviders.Uazapi, default);
            Assert.Equal(IntegrationStatus.Unknown, visao!.Status);
            Assert.Null(visao.StatusDetail);
        }
    }

    [Fact]
    public async Task Salvar_cria_a_linha_quando_nao_existe_e_reaproveita_depois()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            await servico.SalvarAsync(_tenantId, IntegrationProviders.Pix, new IntegrationSettingsService.Pedido(
                true, Cfg(("chave", "demo@x.com")), null, null), null, default);
            await db.SaveChangesAsync();
            await servico.SalvarAsync(_tenantId, IntegrationProviders.Pix, new IntegrationSettingsService.Pedido(
                null, Cfg(("cidade", "FORTALEZA")), null, null), null, default);
            await db.SaveChangesAsync();

            var linhas = await db.IntegrationSettings.IgnoreQueryFilters()
                .Where(s => s.TenantId == _tenantId && s.Provider == IntegrationProviders.Pix).ToListAsync();

            Assert.Single(linhas);
            var cfg = IntegrationSettingsService.LerObjeto(linhas[0].ConfigJson);
            Assert.Equal("demo@x.com", cfg["chave"]!.GetValue<string>());
            Assert.Equal("FORTALEZA", cfg["cidade"]!.GetValue<string>());
        }
    }

    [Fact]
    public async Task O_log_de_mudancas_nao_carrega_valor_de_segredo()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            var (_, mudancas) = await servico.SalvarAsync(_tenantId, IntegrationProviders.KyLlm,
                new IntegrationSettingsService.Pedido(true, Cfg(("modeloPadrao", "kyllm-rapido")),
                    new Dictionary<string, string?> { ["apiKey"] = "kyllm_live_naovazar" }, null), null, default);

            var json = System.Text.Json.JsonSerializer.Serialize(mudancas);
            Assert.DoesNotContain("naovazar", json);
            Assert.Contains("apiKey", json);        // o NOME do campo pode (e deve) aparecer
        }
    }

    // ── Dicas ───────────────────────────────────────────────────────────────

    [Fact]
    public void Dica_de_segredo_curto_nao_revela_o_valor()
    {
        var dicas = IntegrationSettingsService.Dicas(new JsonObject { ["token"] = "abc" });
        Assert.Equal("•••", dicas["token"]!.GetValue<string>());
    }

    [Fact]
    public void Dica_de_segredo_longo_sao_os_quatro_ultimos()
    {
        var dicas = IntegrationSettingsService.Dicas(new JsonObject { ["token"] = "0123456789abcdef" });
        Assert.Equal("cdef", dicas["token"]!.GetValue<string>());
    }

    // ── Reader ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task Reader_decifra_e_responde_is_configured()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            var reader = new IntegrationSettingsReader(db, _cripto, _cache);

            Assert.False(reader.IsConfigured(_tenantId, IntegrationProviders.Uazapi));

            await servico.SalvarAsync(_tenantId, IntegrationProviders.Uazapi, new IntegrationSettingsService.Pedido(
                true, Cfg(("baseUrl", "https://minha.uazapi.com")),
                new Dictionary<string, string?> { ["token"] = "tok-1234" }, null), null, default);
            await db.SaveChangesAsync();
            reader.Invalidate(_tenantId, IntegrationProviders.Uazapi);

            Assert.True(reader.IsConfigured(_tenantId, IntegrationProviders.Uazapi));

            var snap = await reader.GetAsync<UazapiConfig, UazapiSecrets>(_tenantId, IntegrationProviders.Uazapi, default);
            Assert.NotNull(snap);
            Assert.Equal("https://minha.uazapi.com", snap.Config.BaseUrl);
            Assert.Equal("tok-1234", snap.Secrets.Token);
        }
    }

    [Fact]
    public async Task Sem_token_a_uazapi_nao_conta_como_configurada()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            var reader = new IntegrationSettingsReader(db, _cripto, _cache);
            await servico.SalvarAsync(_tenantId, IntegrationProviders.Uazapi, new IntegrationSettingsService.Pedido(
                true, Cfg(("baseUrl", "https://minha.uazapi.com")), null, null), null, default);
            await db.SaveChangesAsync();
            reader.Invalidate(_tenantId, IntegrationProviders.Uazapi);

            Assert.False(reader.IsConfigured(_tenantId, IntegrationProviders.Uazapi));
        }
    }

    [Fact]
    public async Task Ia_em_janela_de_indisponibilidade_nao_e_configurada()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            var reader = new IntegrationSettingsReader(db, _cripto, _cache);
            await servico.SalvarAsync(_tenantId, IntegrationProviders.KyLlm, new IntegrationSettingsService.Pedido(
                true, null, new Dictionary<string, string?> { ["apiKey"] = "kyllm_live_x" }, null), null, default);
            await db.SaveChangesAsync();
            reader.Invalidate(_tenantId, IntegrationProviders.KyLlm);
            Assert.True(reader.IsConfigured(_tenantId, IntegrationProviders.KyLlm));

            var linha = await db.IntegrationSettings.IgnoreQueryFilters()
                .FirstAsync(s => s.TenantId == _tenantId && s.Provider == IntegrationProviders.KyLlm);
            linha.UnavailableUntil = DateTime.UtcNow.AddMinutes(30);
            await db.SaveChangesAsync();
            reader.Invalidate(_tenantId, IntegrationProviders.KyLlm);

            Assert.False(reader.IsConfigured(_tenantId, IntegrationProviders.KyLlm));
        }
    }

    [Fact]
    public async Task Segredo_cifrado_com_outra_chave_nao_derruba_a_leitura()
    {
        var (db, servico) = Abrir();
        using (db)
        {
            await servico.SalvarAsync(_tenantId, IntegrationProviders.KyLlm, new IntegrationSettingsService.Pedido(
                true, null, new Dictionary<string, string?> { ["apiKey"] = "kyllm_live_x" }, null), null, default);
            await db.SaveChangesAsync();

            var outra = new IntegrationSettingsReader(db, new EncryptionService(new string('z', 40)), new MemoryCache(new MemoryCacheOptions()));
            var snap = await outra.GetAsync<KyLlmConfig, KyLlmSecrets>(_tenantId, IntegrationProviders.KyLlm, default);

            Assert.NotNull(snap);
            Assert.Null(snap.Secrets.ApiKey);   // não abriu, mas também não lançou
        }
    }

    [Fact]
    public async Task Seed_cria_as_nove_linhas_e_e_idempotente()
    {
        using var db = Novo();
        await MareAuto.Infrastructure.Data.Seed.SeedData.SeedIntegracoesAsync(db, _tenantId, default);
        await MareAuto.Infrastructure.Data.Seed.SeedData.SeedIntegracoesAsync(db, _tenantId, default);

        var linhas = await db.IntegrationSettings.IgnoreQueryFilters()
            .Where(s => s.TenantId == _tenantId).ToListAsync();

        // NOVE: `meta`, `storage` e `email` são configuração de PLATAFORMA (ambiente) e portanto
        // não ganham linha de `IntegrationSetting` por oficina. O número cravado existe para
        // obrigar quem mexer no catálogo a passar por este teste.
        //
        // Provisionamento NOVO não grava mais `storage`/`email`; base antiga tem as linhas e a
        // migration `IntegracoesDaPlataforma` as apaga (ver `Linha_orfa_…` para o que acontece
        // enquanto não apagou).
        Assert.Equal(9, linhas.Count);
        Assert.Equal(9, linhas.Select(l => l.Provider).Distinct().Count());
        Assert.DoesNotContain(linhas, l => l.Provider == IntegrationProviders.Meta);
        Assert.DoesNotContain(linhas, l => l.Provider is "storage" or "email");
        // FIPE e imagens funcionam sem chave: nascem ligados.
        Assert.True(linhas.Single(l => l.Provider == IntegrationProviders.Fipe).Enabled);
        Assert.True(linhas.Single(l => l.Provider == IntegrationProviders.Images).Enabled);
        Assert.False(linhas.Single(l => l.Provider == IntegrationProviders.Uazapi).Enabled);
    }

    public void Dispose()
    {
        _cache.Dispose();
        _conn.Dispose();
    }
}
