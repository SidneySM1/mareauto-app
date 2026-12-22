using System.Text.Json;

namespace MareAuto.Tests.Fundacao;

/// <summary>
/// A IMAGEM DE PRODUÇÃO NÃO PODE SEMEAR DADOS DE DEMONSTRAÇÃO.
///
/// <para>
/// 22/12/2026, oficina do Rubens em operação há dois dias: abrir uma OS dava tela branca. Na
/// apuração, 91 ordens de serviço tinham nascido no banco <b>no mesmo segundo</b>, com
/// <c>created_at</c> forjado ao longo de dois anos, todas no mesmo carro e todas apontando para um
/// cliente que não existia mais.
/// </para>
///
/// <para>
/// A cadeia: a limpeza dos dados de demonstração (21/12) apagou TODA OS do tenant; o seed de
/// demonstração decide se já rodou perguntando <c>if (jaTemOs) return;</c>; sem OS nenhuma, a
/// resposta virou "não rodei" — e no arranque seguinte da API ele semeou tudo de novo, puxando o
/// <c>CustomerId</c> do único carro que sobrevivera à limpeza, que era órfão.
/// </para>
///
/// <para>
/// O que tornou isso possível em PRODUÇÃO foi esta linha, no <c>appsettings.json</c> que vai dentro
/// da imagem: <c>"Seed": { "Demo": true }</c>. O compose passa
/// <c>Seed__Demo=${MAREAUTO_SEED_DEMO:-false}</c> e desligava — mas o padrão do arquivo era ligado,
/// então bastava a variável não chegar ao contêiner (compose antigo, `docker run` à mão, outro
/// orquestrador) para a oficina ganhar 90 OS inventadas. Padrão perigoso é o que cobra caro: só
/// falha quando alguém esquece, e aí já aconteceu.
/// </para>
///
/// <para>
/// Produção ganha o padrão seguro; quem quer demonstração pede, e
/// <c>appsettings.Development.json</c> continua pedindo.
/// </para>
/// </summary>
public sealed class SeedDemoNaoVemLigadoTests
{
    /// <summary>Sobe de `bin/Debug/netX` até achar a pasta que tem o `.sln`.</summary>
    private static DirectoryInfo RaizDoBackend()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "MareAuto.slnx")))
            dir = dir.Parent;

        Assert.True(dir is not null, "não achei MareAuto.slnx subindo a partir do diretório do teste");
        return dir!;
    }

    private static bool? SeedDemoDe(string arquivo)
    {
        var caminho = Path.Combine(RaizDoBackend().FullName, "MareAuto.Host", arquivo);
        Assert.True(File.Exists(caminho), $"{arquivo} não existe em MareAuto.Host");

        using var doc = JsonDocument.Parse(File.ReadAllText(caminho));
        if (!doc.RootElement.TryGetProperty("Seed", out var seed)) return null;
        if (!seed.TryGetProperty("Demo", out var demo)) return null;
        return demo.GetBoolean();
    }

    [Fact]
    public void O_appsettings_que_vai_na_imagem_nao_semeia_demonstracao()
    {
        Assert.False(SeedDemoDe("appsettings.json"),
            "appsettings.json com Seed:Demo=true põe 90 OS inventadas na oficina de quem esquecer a variável de ambiente");
    }

    [Fact]
    public void O_ambiente_de_desenvolvimento_continua_semeando()
    {
        // Sem isto o conserto acima vira uma pedra no caminho de todo dia: `docker compose up` sem
        // cliente, sem carro e sem OS, e cada pessoa descobrindo sozinha que falta uma variável.
        Assert.True(SeedDemoDe("appsettings.Development.json"),
            "sem demonstração no Development a stack local sobe vazia");
    }
}
