using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Storage;

namespace MareAuto.Tests.Fundacao;

/// <summary>
/// <see cref="EnderecoDeArquivo"/> — a ponte entre o que o banco guarda e o que o DTO devolve para
/// imagem enviada pela oficina (logo, foto de perfil, prévia trocada à mão).
///
/// <para>
/// O defeito que estes testes trancam: as colunas guardavam a URL que o upload devolveu. No disco
/// local o logo sobrevivia por acidente (a URL tem o caminho <c>/api/arquivos/{chave}</c> por baixo
/// do <c>?t=</c>, e <c>logo</c> é escopo público); no S3 a mesma chamada devolve URL PRÉ-ASSINADA de
/// uma hora, e uma hora depois de salvar a imagem desaparece de toda página pública sem erro
/// nenhum. Daí a forma destes testes: o dublê de storage é <b>S3</b>, não disco — era no S3 que o
/// defeito aparecia.
/// </para>
/// </summary>
public class EnderecoDeArquivoTests
{
    private static readonly Guid Tenant = Guid.Parse("0199a1b2-c3d4-7e5f-8a9b-0c1d2e3f4a5b");

    private static string ChaveDe(string escopo) => IFileStorage.NovaChave(Tenant, escopo, "foto.png");

    /// <summary>
    /// Dublê com a forma do S3: URL pré-assinada, com validade na própria query. É o que torna o
    /// teste capaz de ver o vencimento — no dublê que devolve <c>/api/arquivos/{chave}</c> sem token
    /// o defeito fica invisível, que é exatamente por que ele passou meses sem ser notado.
    /// </summary>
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

    // ═════════════════════ o que vai para o banco ═════════════════════

    /// <summary>
    /// O que o front devolve ao servidor é a <c>url</c> que o upload deu — e no S3 ela é
    /// pré-assinada. Gravada, o logo da oficina some de toda página pública uma hora depois.
    /// </summary>
    [Fact]
    public void Url_pre_assinada_do_bucket_e_gravada_como_chave()
    {
        var chave = ChaveDe(EscoposDeArquivo.Logo);
        var url = new S3Falso().GetUrl(chave);

        Assert.Contains("X-Amz-Expires", url, StringComparison.Ordinal);
        Assert.Equal(chave, EnderecoDeArquivo.ParaGravar(url));
    }

    /// <summary>A URL da rota com <c>?t=</c> de 1 h é o que está gravado hoje em produção.</summary>
    [Theory]
    [InlineData("/api/arquivos/{chave}?t=1765000000.AAAA")]
    [InlineData("/api/arquivos/{chave}")]
    [InlineData("https://app.mareauto.local/api/arquivos/{chave}?t=1765000000.AAAA")]
    [InlineData("{chave}")]
    public void Todo_formato_ja_gravado_vira_a_mesma_chave(string molde)
    {
        var chave = ChaveDe(EscoposDeArquivo.Logo);
        Assert.Equal(chave, EnderecoDeArquivo.ParaGravar(molde.Replace("{chave}", chave, StringComparison.Ordinal)));
    }

    /// <summary>
    /// URL de fora passa intacta, query e tudo: é a oficina que já hospeda o logo em outro lugar, e
    /// o caminho do próprio front (<c>/brand/mare.svg</c>). Não é nossa, não há chave, não há o que
    /// assinar.
    /// </summary>
    [Theory]
    [InlineData("https://cdn.oficina.com.br/logo.png?v=3")]
    [InlineData("/brand/mare.svg")]
    [InlineData("data:image/png;base64,AAAA")]
    public void Url_de_fora_passa_intacta_nas_duas_pontas(string url)
    {
        Assert.Equal(url, EnderecoDeArquivo.ParaGravar(url));
        Assert.Equal(url, EnderecoDeArquivo.Estavel(url));
        Assert.Equal(url, EnderecoDeArquivo.Assinada(new S3Falso(), url));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Vazio_continua_vazio(string? valor)
    {
        Assert.Equal(valor, EnderecoDeArquivo.ParaGravar(valor));
        Assert.Null(EnderecoDeArquivo.Estavel(valor));
        Assert.Null(EnderecoDeArquivo.Assinada(new S3Falso(), valor));
    }

    // ═════════════════════ o que vai para o DTO ═════════════════════

    /// <summary>
    /// O teste que importa para o logo: a URL devolvida NÃO vence. Sem token, sem assinatura, sem
    /// validade — e aponta para a rota que <c>ArquivosEndpoints.Baixar</c> serve sem autenticação,
    /// o que a última asserção amarra pelo próprio catálogo.
    /// </summary>
    [Fact]
    public void Escopo_publico_sai_pela_rota_estavel_que_nao_vence()
    {
        var chave = ChaveDe(EscoposDeArquivo.Logo);

        var url = EnderecoDeArquivo.Estavel(chave);

        Assert.Equal($"/api/arquivos/{chave}", url);
        Assert.DoesNotContain("?", url, StringComparison.Ordinal);
        Assert.True(IFileStorage.EhChavePublica(chave));
    }

    /// <summary>A linha antiga, com a URL vencida gravada, se cura na leitura — sem esperar migration.</summary>
    [Fact]
    public void Linha_antiga_com_url_vencida_sai_pela_rota_estavel()
    {
        var chave = ChaveDe(EscoposDeArquivo.Logo);

        Assert.Equal($"/api/arquivos/{chave}", EnderecoDeArquivo.Estavel($"/api/arquivos/{chave}?t=1.AAAA"));
        Assert.Equal($"/api/arquivos/{chave}",
            EnderecoDeArquivo.Estavel($"https://s3.local/amzn-ma-auto/{chave}?X-Amz-Expires=3600"));
    }

    /// <summary>
    /// Foto de perfil é escopo PRIVADO (o catálogo decide isso, não esta função): sai assinada, e
    /// assinada DE NOVO a cada leitura — é o que torna legítimo ela vencer.
    /// </summary>
    [Fact]
    public void Escopo_privado_e_assinado_na_leitura_a_cada_chamada()
    {
        var storage = new S3Falso();
        var chave = ChaveDe(EscoposDeArquivo.Usuarios);
        Assert.False(IFileStorage.EhChavePublica(chave));

        var primeira = EnderecoDeArquivo.Assinada(storage, chave, TimeSpan.FromDays(7));
        var segunda = EnderecoDeArquivo.Assinada(storage, chave, TimeSpan.FromDays(7));

        Assert.NotEqual(primeira, segunda);                                  // assinatura nova a cada leitura
        Assert.All(storage.UrlsPedidas, p => Assert.Equal(chave, p.Chave));  // sempre pela chave
        Assert.All(storage.UrlsPedidas, p => Assert.Equal(TimeSpan.FromDays(7), p.Validade));
    }

    /// <summary>
    /// O escopo do upload genérico (<c>uploads</c>) é por onde o avatar sobe hoje — <c>api.auth.upload</c>
    /// não declara escopo. Também privado, também assinado: se um dia ele fosse pela rota estável, a
    /// foto de quem trabalha na oficina ficaria aberta a quem soubesse a URL.
    /// </summary>
    [Fact]
    public void Upload_generico_tambem_e_assinado()
    {
        var storage = new S3Falso();
        var chave = ChaveDe(EscoposDeArquivo.Uploads);

        Assert.False(IFileStorage.EhChavePublica(chave));
        Assert.Contains("X-Amz-Signature", EnderecoDeArquivo.Assinada(storage, chave)!, StringComparison.Ordinal);
    }

    // ═════════════════════ limites do reconhecimento ═════════════════════

    /// <summary>
    /// Só é chave o que tem FORMATO de chave e escopo do catálogo. Sem a segunda metade, um caminho
    /// qualquer de URL de terceiro viraria "chave" e o DTO passaria a apontar para
    /// <c>/api/arquivos/</c> de um arquivo que não existe.
    /// </summary>
    [Theory]
    [InlineData("tenants/0199a1b2c3d47e5f8a9b0c1d2e3f4a5b/pasta-inventada/x.png")]
    [InlineData("tenants/nao-e-guid/logo/x.png")]
    [InlineData("logo.png")]
    [InlineData("https://cdn.oficina.com.br/tenants/logo/x.png")]
    public void Nao_e_chave_nossa(string valor) => Assert.Null(EnderecoDeArquivo.Chave(valor));

    /// <summary>O cache global de imagem (sem tenant) também é nosso, e também é público.</summary>
    [Fact]
    public void Cache_global_de_imagem_e_chave_nossa_e_estavel()
    {
        const string chave = "vehicle-images/honda/civic/2013.webp";

        Assert.Equal(chave, EnderecoDeArquivo.Chave($"/api/arquivos/{chave}?t=1.AAA"));
        Assert.Equal($"/api/arquivos/{chave}", EnderecoDeArquivo.Estavel(chave));
    }

    /// <summary>
    /// Ler pela POSIÇÃO e não por "contém": <c>os/logo/</c> não pode passar por logo. É o mesmo
    /// cuidado de <c>IFileStorage.EscopoDaChave</c>, conferido aqui porque é esta função que decide
    /// se a URL do DTO precisa de assinatura.
    /// </summary>
    [Fact]
    public void Pasta_chamada_logo_dentro_de_escopo_privado_nao_vira_publica()
    {
        var chave = $"tenants/{Tenant:N}/os/logo/contrato.pdf";

        Assert.Equal(chave, EnderecoDeArquivo.Chave(chave));
        Assert.False(IFileStorage.EhChavePublica(chave));
    }
}
