using MareAuto.Infrastructure.Services.Aws;
using MareAuto.Infrastructure.Services.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace MareAuto.Tests.Fundacao;

/// <summary>
/// S3 É OBRIGATÓRIO FORA DE DESENVOLVIMENTO — decisão do dono em 13/12/2026: "não existe modo sem
/// S3, nada disso".
///
/// <para>
/// Até aqui, faltar credencial fazia o sistema cair no disco do container <b>em silêncio</b>. Isso
/// era tratado como degradação elegante e é, na verdade, a pior forma de perder arquivo: o volume é
/// de UMA máquina, sem backup automático (<c>docs/DEPLOY.md</c> §10), e um deploy com o env
/// incompleto passaria a gravar foto e vídeo lá sem ninguém notar. Pior: as fotos que já estão no
/// bucket somem da tela no mesmo instante, porque a chave passa a ser procurada no disco — o
/// sintoma seria "as fotos sumiram", longe da causa, que é uma variável de ambiente.
/// </para>
///
/// <para>
/// Recusar subir troca um estrago mudo por um deploy vermelho, que é o jeito certo de errar.
/// </para>
/// </summary>
public sealed class ArmazenamentoObrigatorioTests
{
    private sealed class Ambiente : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Production";
        public string ApplicationName { get; set; } = "MareAuto";
        public string ContentRootPath { get; set; } = "/app";
        public Microsoft.Extensions.FileProviders.IFileProvider ContentRootFileProvider { get; set; } = null!;
    }

    private static ConfiguracaoDaAws Aws(params (string Chave, string Valor)[] valores)
    {
        var cfg = new ConfigurationBuilder()
            .AddInMemoryCollection(valores.Select(v => new KeyValuePair<string, string?>(v.Chave, v.Valor)))
            .Build();
        return new ConfiguracaoDaAws(cfg);
    }

    private static ConfiguracaoDaAws Completa() => Aws(
        (ConfiguracaoDaAws.ChaveAccessKey, "AKIAEXEMPLO"),
        (ConfiguracaoDaAws.ChaveSecretKey, "segredo-de-teste"),
        (ConfiguracaoDaAws.ChaveS3Bucket, "amzn-ma-auto"));

    [Theory]
    [InlineData("Production")]
    [InlineData("Staging")] // é como a EC2 sobe (DEPLOY §5)
    [InlineData("")]
    public void Fora_de_desenvolvimento_o_S3_e_obrigatorio(string ambiente)
    {
        Assert.True(ArmazenamentoDoAmbiente.ExigeS3(new Ambiente { EnvironmentName = ambiente }));
    }

    [Fact]
    public void Ambiente_indefinido_tambem_obriga()
    {
        // Errar para o lado de recusar custa um arranque vermelho; errar para o outro custa os
        // arquivos. `null` é quase sempre processo real mal configurado, não máquina de ninguém.
        Assert.True(ArmazenamentoDoAmbiente.ExigeS3(null));
    }

    [Fact]
    public void So_desenvolvimento_escapa()
    {
        // A máquina do desenvolvedor continua subindo sem conta na AWS — é o que permite rodar a
        // pilha local inteira sem credencial nenhuma.
        Assert.False(ArmazenamentoDoAmbiente.ExigeS3(new Ambiente { EnvironmentName = "Development" }));
    }

    [Fact]
    public void A_recusa_diz_exatamente_o_que_falta()
    {
        // Quem lê isto está com a API fora do ar. "Storage não configurado" não resolve nada;
        // o nome da chave que falta, sim.
        var texto = ArmazenamentoDoAmbiente.Recusa(Aws((ConfiguracaoDaAws.ChaveAccessKey, "AKIAEXEMPLO")));

        Assert.Contains(ConfiguracaoDaAws.ChaveSecretKey, texto);
        Assert.Contains(ConfiguracaoDaAws.ChaveS3Bucket, texto);
        // O que já está preenchido NÃO é listado: mandar conferir o que está certo é ruído.
        Assert.DoesNotContain($"Falta: {ConfiguracaoDaAws.ChaveAccessKey}", texto);
    }

    [Fact]
    public void A_recusa_ensina_onde_se_poe_e_como_conferir()
    {
        var texto = ArmazenamentoDoAmbiente.Recusa(Aws());

        // Os dois nomes importam e são DIFERENTES: o arquivo na EC2 usa `MAREAUTO_AWS_*` e o
        // container recebe `Aws__*`. Já se perdeu tempo com essa diferença.
        Assert.Contains("MAREAUTO_AWS_", texto);
        Assert.Contains("Aws__", texto);
        Assert.Contains("printenv", texto);
    }

    [Fact]
    public void A_recusa_nunca_mostra_o_segredo()
    {
        // ISTO É O QUE NÃO PODE VAZAR. A mensagem vai para o log do container e para o log do job
        // do GitHub Actions, que é lido por quem tiver acesso ao repositório.
        var texto = ArmazenamentoDoAmbiente.Recusa(Completa());

        Assert.DoesNotContain("segredo-de-teste", texto);
        Assert.DoesNotContain("AKIAEXEMPLO", texto);
    }

    [Fact]
    public void Com_tudo_configurado_nao_ha_recusa_nenhuma()
    {
        // O caminho feliz, que é o da EC2 hoje: bucket `amzn-ma-auto` em sa-east-1.
        Assert.True(Completa().S3Configurado);
    }

    [Fact]
    public void Credencial_sem_bucket_nao_conta_como_configurado()
    {
        // Este caso já aconteceu e é traiçoeiro: chave preenchida e bucket vazio caía no disco
        // local em silêncio, parecendo configurado. Agora ele RECUSA em vez de enganar.
        var meio = Aws(
            (ConfiguracaoDaAws.ChaveAccessKey, "AKIAEXEMPLO"),
            (ConfiguracaoDaAws.ChaveSecretKey, "segredo-de-teste"));

        Assert.False(meio.S3Configurado);
        Assert.Contains(ConfiguracaoDaAws.ChaveS3Bucket, ArmazenamentoDoAmbiente.Recusa(meio));
    }
}
