using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;

namespace MareAuto.Tests.Fundacao;

public class JwtServiceTests
{
    private static IConfiguration Config(string? secret = "segredo-de-teste-do-jwt-com-mais-de-32-caracteres") =>
        new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Jwt:Issuer"] = "mare-auto",
            ["Jwt:Audience"] = "mare-auto",
            ["Jwt:Secret"] = secret,
            ["Jwt:AccessHours"] = "8",
            ["Jwt:RefreshDays"] = "30",
        }).Build();

    private static (AppUser Usuario, Tenant Tenant) Cenario()
    {
        var tenant = new Tenant { Name = "Oficina Teste", Slug = "teste" };
        var filial = Guid.CreateVersion7();
        var usuario = new AppUser
        {
            TenantId = tenant.Id, Name = "Ana Mecânica", Email = "ana@teste.local", Role = UserRole.Mechanic, BranchId = filial,
        };
        return (usuario, tenant);
    }

    [Fact]
    public void Emite_token_com_os_claims_curtos_e_sem_ClaimTypes()
    {
        var cfg = Config();
        var jwt = new JwtService(cfg);
        var (usuario, tenant) = Cenario();

        var (token, expiresIn) = jwt.GerarAccessToken(usuario, tenant);

        Assert.Equal(8 * 3600, expiresIn);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        var principal = handler.ValidateToken(token, JwtService.ParametrosDeValidacao(cfg), out var validado);

        Assert.Equal(usuario.Id.ToString(), principal.FindFirst("sub")?.Value);
        Assert.Equal(tenant.Id.ToString(), principal.FindFirst("tenant_id")?.Value);
        Assert.Equal(usuario.BranchId.ToString(), principal.FindFirst("branch_id")?.Value);
        Assert.Equal("Mechanic", principal.FindFirst("role")?.Value);
        Assert.Equal("Ana Mecânica", principal.FindFirst("name")?.Value);
        Assert.Equal("ana@teste.local", principal.FindFirst("email")?.Value);
        Assert.False(string.IsNullOrEmpty(principal.FindFirst("jti")?.Value));
        // Sem MapInboundClaims os nomes longos do .NET não aparecem.
        Assert.Null(principal.FindFirst("http://schemas.xmlsoap.org/ws/2005/05/identity/claims/nameidentifier"));
        Assert.Null(principal.FindFirst(ClaimTypes.Role));

        var jws = (JwtSecurityToken)validado;
        Assert.Equal("mare-auto", jws.Issuer);
        Assert.InRange(jws.ValidTo - DateTime.UtcNow, TimeSpan.FromHours(7.9), TimeSpan.FromHours(8.1));
    }

    [Fact]
    public void Token_sem_filial_nao_tem_branch_id()
    {
        var jwt = new JwtService(Config());
        var (usuario, tenant) = Cenario();
        usuario.BranchId = null;

        var (token, _) = jwt.GerarAccessToken(usuario, tenant);
        var jws = new JwtSecurityTokenHandler().ReadJwtToken(token);
        Assert.DoesNotContain(jws.Claims, c => c.Type == "branch_id");
    }

    [Fact]
    public void Token_expirado_e_rejeitado_sem_tolerancia()
    {
        var cfg = Config();
        var jwt = new JwtService(cfg);
        var (usuario, tenant) = Cenario();

        var (token, _) = jwt.GerarAccessToken(usuario, tenant, agoraUtc: DateTime.UtcNow.AddHours(-9));
        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        Assert.Throws<SecurityTokenExpiredException>(() => handler.ValidateToken(token, JwtService.ParametrosDeValidacao(cfg), out _));
    }

    [Fact]
    public void Token_de_outro_segredo_e_rejeitado()
    {
        var (usuario, tenant) = Cenario();
        var (token, _) = new JwtService(Config("outro-segredo-de-teste-com-mais-de-32-caracteres")).GerarAccessToken(usuario, tenant);

        var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
        Assert.ThrowsAny<SecurityTokenException>(() => handler.ValidateToken(token, JwtService.ParametrosDeValidacao(Config()), out _));
    }

    [Fact]
    public void Segredo_curto_falha_no_arranque() =>
        Assert.Throws<InvalidOperationException>(() => new JwtService(Config("curto")));

    [Fact]
    public void Refresh_token_opaco_com_hash_sha256()
    {
        var senhas = new PasswordService();
        var (token, hash) = senhas.NovoToken();
        Assert.True(token.Length >= 40);
        Assert.Equal(64, hash.Length);
        Assert.Equal(hash, senhas.HashToken(token));
        Assert.NotEqual(hash, senhas.NovoToken().Hash);
    }

    [Fact]
    public void Senha_com_PasswordHasher_e_politica_minima()
    {
        var senhas = new PasswordService();
        var u = new AppUser { Name = "x", Email = "x@x" };
        u.PasswordHash = senhas.Hash(u, SeedData.DemoSenha);
        Assert.True(senhas.Verify(u, SeedData.DemoSenha));
        Assert.False(senhas.Verify(u, "demo@123"));
        Assert.Null(senhas.ValidarPolitica(SeedData.DemoSenha));
        Assert.NotNull(senhas.ValidarPolitica("curta"));
        Assert.NotNull(senhas.ValidarPolitica("semnumeros"));
        Assert.NotNull(senhas.ValidarPolitica(""));
    }

    [Fact]
    public void Cifra_e_decifra_com_AES_GCM_e_rotacao_de_chave()
    {
        var atual = new EncryptionService("chave-atual-de-teste-com-mais-de-32-caracteres!!");
        var cifrado = atual.Encrypt("token-da-instancia-uazapi");
        Assert.StartsWith("v1.", cifrado);
        Assert.NotEqual(cifrado, atual.Encrypt("token-da-instancia-uazapi"));   // nonce por valor
        Assert.Equal("token-da-instancia-uazapi", atual.Decrypt(cifrado));

        var rotacionado = new EncryptionService("chave-nova-de-teste-com-mais-de-32-caracteres!!!", "chave-atual-de-teste-com-mais-de-32-caracteres!!");
        Assert.Equal("token-da-instancia-uazapi", rotacionado.Decrypt(cifrado));

        var estranho = new EncryptionService("chave-estranha-de-teste-com-mais-de-32-caracteres");
        Assert.False(estranho.TryDecrypt(cifrado, out _));
        Assert.False(atual.TryDecrypt("lixo", out _));
        Assert.Throws<InvalidOperationException>(() => new EncryptionService("curta"));
    }
}
