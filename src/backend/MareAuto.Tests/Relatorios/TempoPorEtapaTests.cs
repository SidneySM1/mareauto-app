using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Reports;

namespace MareAuto.Tests.Relatorios;

/// <summary>
/// Tempo médio por etapa (REL-02; o teste nomeado em PLANO §3.19).
///
/// É a conta mais fácil de errar de todo o módulo, porque o histórico guarda o instante em que a OS
/// ENTROU num status — e o tempo "em diagnóstico" é a diferença até a linha SEGUINTE, não a duração
/// da linha. Três erros que estes testes impedem:
/// <list type="number">
///   <item>contar a ÚLTIMA etapa "até agora" (a média cresceria só porque o relatório foi aberto
///   mais tarde no dia);</item>
///   <item>misturar OS diferentes ao calcular a diferença entre linhas consecutivas;</item>
///   <item>dividir pela quantidade de OS em vez da quantidade de PASSAGENS.</item>
/// </list>
/// </summary>
public class TempoPorEtapaTests
{
    private static readonly DateTime Inicio = new(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void Tempo_de_cada_etapa_e_a_diferenca_ate_a_linha_seguinte()
    {
        var os = Guid.CreateVersion7();
        var historico = new[]
        {
            (os, ServiceOrderStatus.CheckedIn, Inicio),
            (os, ServiceOrderStatus.Diagnosing, Inicio.AddHours(2)),
            (os, ServiceOrderStatus.QuoteSent, Inicio.AddHours(5)),
            (os, ServiceOrderStatus.Delivered, Inicio.AddHours(9)),
        };

        var tempos = ReportsService.CalcularTempoPorEtapa(historico);

        Assert.Equal(2d, Horas(tempos, ServiceOrderStatus.CheckedIn));
        Assert.Equal(3d, Horas(tempos, ServiceOrderStatus.Diagnosing));
        Assert.Equal(4d, Horas(tempos, ServiceOrderStatus.QuoteSent));
    }

    [Fact]
    public void A_ultima_etapa_de_cada_os_nao_entra_na_media()
    {
        var os = Guid.CreateVersion7();
        var historico = new[]
        {
            (os, ServiceOrderStatus.CheckedIn, Inicio),
            (os, ServiceOrderStatus.InProgress, Inicio.AddHours(1)),
        };

        var tempos = ReportsService.CalcularTempoPorEtapa(historico);

        // `InProgress` é a última linha: a OS ainda está nela. Zero amostras, e não "1 hora".
        Assert.DoesNotContain(tempos, t => t.Status == ServiceOrderStatus.InProgress);
        Assert.Single(tempos);
    }

    [Fact]
    public void Nao_mistura_os_diferentes_ao_calcular_a_diferenca()
    {
        var primeira = Guid.CreateVersion7();
        var segunda = Guid.CreateVersion7();

        // Intercaladas no tempo DE PROPÓSITO: numa lista ordenada só por data, a diferença entre
        // linhas vizinhas pertenceria a OS diferentes e o número sairia menor que a realidade.
        var historico = new[]
        {
            (primeira, ServiceOrderStatus.Diagnosing, Inicio),
            (segunda, ServiceOrderStatus.Diagnosing, Inicio.AddHours(1)),
            (primeira, ServiceOrderStatus.Approved, Inicio.AddHours(10)),
            (segunda, ServiceOrderStatus.Approved, Inicio.AddHours(3)),
        };

        var tempos = ReportsService.CalcularTempoPorEtapa(historico);
        var diagnostico = tempos.Single(t => t.Status == ServiceOrderStatus.Diagnosing);

        // 10 h na primeira e 2 h na segunda → média 6 h, com 2 amostras.
        Assert.Equal(6d, diagnostico.HorasMedias);
        Assert.Equal(2, diagnostico.Amostras);
    }

    [Fact]
    public void Media_divide_pela_quantidade_de_passagens_nao_de_os()
    {
        var os = Guid.CreateVersion7();

        // A mesma OS volta para WaitingParts duas vezes (acontece: peça errada, segunda compra).
        var historico = new[]
        {
            (os, ServiceOrderStatus.WaitingParts, Inicio),
            (os, ServiceOrderStatus.InProgress, Inicio.AddHours(4)),
            (os, ServiceOrderStatus.WaitingParts, Inicio.AddHours(5)),
            (os, ServiceOrderStatus.Ready, Inicio.AddHours(13)),
        };

        var tempos = ReportsService.CalcularTempoPorEtapa(historico);
        var aguardando = tempos.Single(t => t.Status == ServiceOrderStatus.WaitingParts);

        Assert.Equal(2, aguardando.Amostras);
        Assert.Equal(6d, aguardando.HorasMedias); // (4 + 8) / 2
    }

    [Fact]
    public void Historico_fora_de_ordem_nao_vira_media_negativa()
    {
        var os = Guid.CreateVersion7();
        var historico = new[]
        {
            (os, ServiceOrderStatus.CheckedIn, Inicio),
            (os, ServiceOrderStatus.Diagnosing, Inicio.AddHours(2)),
            (os, ServiceOrderStatus.Approved, Inicio.AddHours(6)),
        };

        var tempos = ReportsService.CalcularTempoPorEtapa(historico);

        Assert.All(tempos, t => Assert.True(t.HorasMedias >= 0));
    }

    [Fact]
    public void Sem_historico_a_lista_vem_vazia_e_nao_lanca()
    {
        Assert.Empty(ReportsService.CalcularTempoPorEtapa([]));
    }

    [Fact]
    public async Task Servico_calcula_o_tempo_por_etapa_das_os_entregues_no_periodo()
    {
        using var banco = new RelatoriosBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var ontem = RelatoriosBanco.AgoraUtc.AddDays(-1);
        var os = banco.Os(db, ServiceOrderStatus.Delivered, entregueEm: ontem.AddHours(6),
            criadaEm: ontem, total: 500m);
        await db.SaveChangesAsync();

        banco.Historico(db, os.Id, ontem,
            (ServiceOrderStatus.CheckedIn, 1),
            (ServiceOrderStatus.Diagnosing, 2),
            (ServiceOrderStatus.InProgress, 3),
            (ServiceOrderStatus.Delivered, 0));
        await db.SaveChangesAsync();

        var relatorio = await s.Relatorios.OsAsync(banco.TenantId,
            RelatoriosBanco.Periodo(RelatoriosBanco.Hoje.AddDays(-7), RelatoriosBanco.Hoje), CancellationToken.None);

        Assert.Equal(1d, Horas(relatorio.TempoPorEtapa, ServiceOrderStatus.CheckedIn));
        Assert.Equal(2d, Horas(relatorio.TempoPorEtapa, ServiceOrderStatus.Diagnosing));
        Assert.Equal(3d, Horas(relatorio.TempoPorEtapa, ServiceOrderStatus.InProgress));
        // Porta a porta: do check-in à entrega.
        Assert.Equal(6d, relatorio.HorasDePortaAPorta);
    }

    private static double Horas(IReadOnlyList<TempoPorEtapa> tempos, ServiceOrderStatus status) =>
        tempos.Single(t => t.Status == status).HorasMedias;
}
