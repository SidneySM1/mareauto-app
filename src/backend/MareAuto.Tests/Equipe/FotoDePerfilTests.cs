using MareAuto.API.Common;
using MareAuto.API.Endpoints.Os;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Storage;

namespace MareAuto.Tests.Equipe;

/// <summary>
/// A foto de perfil da equipe (<c>AppUser.AvatarUrl</c>) no caminho de LEITURA.
///
/// <para>
/// A coluna guardava a URL que o upload devolveu. Foto de perfil é escopo PRIVADO no catálogo
/// (<see cref="EscoposDeArquivo"/>) — <c>usuarios</c> e <c>uploads</c>, por onde o avatar sobe hoje
/// —, então a URL dela é assinada e TEM validade: uma hora no disco, uma hora pré-assinada no S3.
/// Gravada, ela envelhecia na linha do banco e o avatar sumia do cabeçalho do app e da lista da
/// equipe sem erro nenhum — só o círculo com as iniciais no lugar.
/// </para>
///
/// <para>
/// Agora a coluna guarda a CHAVE (gravada por <c>EnderecoDeArquivo.ParaGravar</c> em
/// <c>PUT /api/equipe/perfil</c>) e a URL nasce a cada resposta, aqui.
/// </para>
/// </summary>
public class FotoDePerfilTests
{
    private static readonly Guid Tenant = Guid.Parse("0199a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");

    private static string Chave() => IFileStorage.NovaChave(Tenant, EscoposDeArquivo.Uploads, "eu.png");

    private static AppUser Usuario(string? avatar) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = Tenant,
        Name = "Sidney Mota",
        Email = "sidney@mare.local",
        Role = UserRole.Owner,
        AvatarUrl = avatar,
    };

    /// <summary>Dublê com a forma do S3: a validade e a assinatura aparecem na URL.</summary>
    private sealed class S3Falso : IFileStorage
    {
        public List<(string Chave, TimeSpan? Validade)> UrlsPedidas { get; } = [];

        public string Provider => "S3";

        public string GetUrl(string key, TimeSpan? ttl = null)
        {
            UrlsPedidas.Add((key, ttl));
            var segundos = (int)(ttl ?? TimeSpan.FromHours(1)).TotalSeconds;
            return $"https://s3.local/amzn-ma-auto/{key}?X-Amz-Expires={segundos}&X-Amz-Signature=abc{UrlsPedidas.Count}";
        }

        public Task<StoredFile> SaveAsync(string key, string contentType, Stream content, CancellationToken ct) =>
            Task.FromResult(new StoredFile(key, GetUrl(key), contentType, 0));

        public Task<FileContent?> OpenAsync(string key, CancellationToken ct) => Task.FromResult<FileContent?>(null);

        public Task<bool> ExistsAsync(string key, CancellationToken ct) => Task.FromResult(true);

        public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;

        public bool ValidateAccessToken(string key, string? token) => false;
    }

    /// <summary>
    /// Sete dias, e não a hora padrão do provedor: a aba do app fica aberta o dia inteiro na oficina
    /// e a lista da equipe é desenhada uma vez. É esta validade que faz a foto continuar lá à tarde.
    /// </summary>
    [Fact]
    public void Foto_e_assinada_na_leitura_com_sete_dias()
    {
        var storage = new S3Falso();
        var chave = Chave();

        var url = FotoDePerfil.Url(storage, Usuario(chave));

        Assert.Equal((chave, TimeSpan.FromDays(7)), Assert.Single(storage.UrlsPedidas));
        Assert.Contains("X-Amz-Signature", url!, StringComparison.Ordinal);
        Assert.Equal(TimeSpan.FromDays(7), FotoDePerfil.Validade);
    }

    /// <summary>
    /// A assinatura é NOVA a cada leitura — é o que torna legítimo ela vencer, e é a diferença entre
    /// assinar na leitura e guardar a URL assinada.
    /// </summary>
    [Fact]
    public void Cada_leitura_assina_de_novo()
    {
        var storage = new S3Falso();
        var usuario = Usuario(Chave());

        Assert.NotEqual(FotoDePerfil.Url(storage, usuario), FotoDePerfil.Url(storage, usuario));
    }

    /// <summary>
    /// A linha antiga — gravada com a URL de uma hora, hoje vencida — se cura na leitura: a chave é
    /// reconhecida dentro da URL e a assinatura sai nova. Banco que ainda não recebeu a migration
    /// <c>ChaveDeImagemNoBanco</c> mostra a foto do mesmo jeito.
    /// </summary>
    [Theory]
    [InlineData("/api/arquivos/{chave}?t=1765000000.AAAA")]
    [InlineData("https://app.mareauto.local/api/arquivos/{chave}?t=1765000000.AAAA")]
    [InlineData("https://s3.local/amzn-ma-auto/{chave}?X-Amz-Expires=3600&X-Amz-Signature=velha")]
    public void Linha_antiga_com_url_vencida_sai_assinada_de_novo(string molde)
    {
        var storage = new S3Falso();
        var chave = Chave();

        var url = FotoDePerfil.Url(storage, Usuario(molde.Replace("{chave}", chave, StringComparison.Ordinal)));

        Assert.Equal((chave, TimeSpan.FromDays(7)), Assert.Single(storage.UrlsPedidas));
        Assert.DoesNotContain("t=1765000000", url!, StringComparison.Ordinal);
        Assert.DoesNotContain("velha", url!, StringComparison.Ordinal);
    }

    [Fact]
    public void Quem_nao_tem_foto_sai_sem_url_e_sem_chamar_o_storage()
    {
        var storage = new S3Falso();

        Assert.Null(FotoDePerfil.Url(storage, Usuario(null)));
        Assert.Null(FotoDePerfil.Url(storage, (AppUser?)null));
        Assert.Empty(storage.UrlsPedidas);
    }

    /// <summary>Foto hospedada fora passa intacta — não é nossa, não há o que assinar.</summary>
    [Fact]
    public void Foto_de_fora_passa_intacta()
    {
        var storage = new S3Falso();

        Assert.Equal("https://avatares.exemplo.com/eu.png",
            FotoDePerfil.Url(storage, Usuario("https://avatares.exemplo.com/eu.png")));
        Assert.Empty(storage.UrlsPedidas);
    }

    // ═════════════ o resumo da OS, que é o fundo da pilha ═════════════

    /// <summary>
    /// <c>UsuarioResumo</c> é o mecânico na lista de OS, no Kanban, no pátio e na busca. O mapeador
    /// NÃO devolve mais o que está na coluna: chave crua num <c>&lt;img&gt;</c> volta 404, e a URL
    /// assinada que ficava lá já vinha vencida. Sem a foto pronta, vai nulo — e a tela mostra as
    /// iniciais, que é o que ela já mostrava.
    /// </summary>
    [Fact]
    public void Resumo_do_usuario_nao_leva_o_que_esta_na_coluna()
    {
        var usuario = Usuario($"https://s3.local/amzn-ma-auto/{Chave()}?X-Amz-Expires=3600&X-Amz-Signature=velha");

        var resumo = OsMapas.Usuario(usuario);

        Assert.NotNull(resumo);
        Assert.Null(resumo!.AvatarUrl);
    }

    /// <summary>Quem tem o storage à mão (o pátio) passa a foto pronta, e ela chega ao DTO.</summary>
    [Fact]
    public void Resumo_do_usuario_leva_a_foto_assinada_quando_o_chamador_a_passa()
    {
        var storage = new S3Falso();
        var usuario = Usuario(Chave());

        var resumo = OsMapas.Usuario(usuario, FotoDePerfil.Url(storage, usuario));

        Assert.Contains("X-Amz-Signature", resumo!.AvatarUrl!, StringComparison.Ordinal);
    }

    // ═════════════ o que vai para o banco ═════════════

    /// <summary>
    /// O mesmo que <c>PUT /api/equipe/perfil</c> faz com o <c>avatarUrl</c> recebido: grava a CHAVE.
    /// O front manda a <c>url</c> que o upload devolveu — no S3, pré-assinada de uma hora.
    /// </summary>
    [Fact]
    public void Perfil_grava_a_chave_da_foto_e_nao_a_url_do_upload()
    {
        var chave = Chave();
        var urlDoUpload = new S3Falso().GetUrl(chave);

        Assert.Equal(chave, EnderecoDeArquivo.ParaGravar(urlDoUpload));
    }
}
