using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Reminders;

namespace MareAuto.Tests.Lembretes;

/// <summary>
/// Textos e fuso: as duas peças que entram em MENSAGEM ao cliente e em consulta por dia. Erro aqui
/// não quebra nada visível no servidor — só manda "está perto da Troca de óleo ()" ao cliente ou
/// consulta o dia errado em Manaus.
/// </summary>
public sealed class TextosEHorariosTests
{
    private static MaintenancePlan Plano(PlanStatus status, int? proximoKm = null, DateOnly? proximoEm = null) => new()
    {
        TenantId = Guid.CreateVersion7(),
        VehicleId = Guid.CreateVersion7(),
        MaintenanceTypeId = Guid.CreateVersion7(),
        NextDueKm = proximoKm,
        NextDueAt = proximoEm,
        Status = status,
    };

    private static readonly DateOnly Hoje = new(2026, 12, 6);

    [Fact]
    public void Previsao_VencidaPorKm_DizDesdeQuandoEmKm()
    {
        var texto = TextosDeLembrete.PrevisaoDaPreventiva(Plano(PlanStatus.Overdue, proximoKm: 146_000), 146_900, Hoje);
        Assert.Equal("vencida desde 146.000 km", texto);
    }

    [Fact]
    public void Previsao_VencidaPorData_DizDesdeQuandoEmData()
    {
        var plano = Plano(PlanStatus.Overdue, proximoEm: new DateOnly(2026, 11, 1));
        var texto = TextosDeLembrete.PrevisaoDaPreventiva(plano, kmAtual: 0, Hoje);
        Assert.Equal("vencida desde 01/11/2026", texto);
    }

    [Fact]
    public void Previsao_PorVencerEmKm_DizQuantosKmFaltam()
    {
        var texto = TextosDeLembrete.PrevisaoDaPreventiva(Plano(PlanStatus.DueSoon, proximoKm: 147_700), 146_900, Hoje);
        Assert.Equal("em 800 km", texto);
    }

    [Theory]
    [InlineData(0, "vence hoje")]
    [InlineData(1, "amanhã")]
    [InlineData(12, "em 12 dias")]
    public void Previsao_PorVencerEmData_DizQuantosDiasFaltam(int dias, string esperado)
    {
        var plano = Plano(PlanStatus.DueSoon, proximoEm: Hoje.AddDays(dias));
        var texto = TextosDeLembrete.PrevisaoDaPreventiva(plano, kmAtual: 0, Hoje);
        Assert.Equal(esperado, texto);
    }

    [Fact]
    public void Previsao_SemNadaCalculado_NaoFicaVazia()
    {
        var texto = TextosDeLembrete.PrevisaoDaPreventiva(Plano(PlanStatus.DueSoon), kmAtual: 0, Hoje);
        Assert.False(string.IsNullOrWhiteSpace(texto));
    }

    [Fact]
    public void Veiculo_UsaFamiliaEAno()
    {
        var veiculo = new Vehicle { Brand = "Honda", Model = "Civic Sed. LXL", ModelFamily = "Civic", ModelYear = 2008 };
        Assert.Equal("Civic 2008", TextosDeLembrete.Veiculo(veiculo));
    }

    [Fact]
    public void Veiculo_SemFamilia_CaiNoModelo()
    {
        var veiculo = new Vehicle { Brand = "Fiat", Model = "Uno Mille", ModelFamily = "", ModelYear = null };
        Assert.Equal("Uno Mille", TextosDeLembrete.Veiculo(veiculo));
    }

    [Fact]
    public void Veiculo_Nulo_NaoQuebraOTemplate()
    {
        Assert.Equal("veículo", TextosDeLembrete.Veiculo(null));
    }

    [Fact]
    public void MotivoDoOdometro_SemKmInformado_DizIsso()
    {
        var veiculo = new Vehicle { Brand = "Honda", ModelFamily = "Civic", ModelYear = 2008 };
        var texto = TextosDeLembrete.MotivoDoOdometro(TextosDeLembrete.Veiculo(veiculo), 0, 0);
        Assert.Contains("nunca foi informado", texto);
    }

    // ───────────────────────── Fuso ─────────────────────────

    [Fact]
    public void InicioDoDiaUtc_EmFusoNegativo_VoltaParaODiaAnterior()
    {
        // Manaus (UTC-4): 06/12 às 09:00 locais = 13:00 UTC; a meia-noite local é 04:00 UTC do dia 6.
        var agoraUtc = new DateTime(2026, 12, 6, 13, 0, 0, DateTimeKind.Utc);
        var localNow = agoraUtc.AddHours(-4);

        var inicio = HorariosDeLembrete.InicioDoDiaUtc(localNow, agoraUtc);

        Assert.Equal(new DateTime(2026, 12, 6, 4, 0, 0, DateTimeKind.Utc), inicio);
    }

    [Fact]
    public void ParaUtc_ConverteOHorarioDoLote()
    {
        var agoraUtc = new DateTime(2026, 12, 6, 13, 0, 0, DateTimeKind.Utc);
        var localNow = agoraUtc.AddHours(-3);

        var utc = HorariosDeLembrete.ParaUtc(new DateOnly(2026, 12, 6), new TimeOnly(9, 0), localNow, agoraUtc);

        Assert.Equal(new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc), utc);
    }

    [Theory]
    [InlineData(8, 59, false)]
    [InlineData(9, 0, true)]
    [InlineData(9, 59, true)]
    [InlineData(10, 0, false)]
    [InlineData(15, 0, false)]
    public void NaJanelaDoLote_SoDisparaNaHoraCombinada(int hora, int minuto, bool esperado)
    {
        var localNow = new DateTime(2026, 12, 6, hora, minuto, 0);
        Assert.Equal(esperado, HorariosDeLembrete.NaJanelaDoLote(localNow, HorariosDeLembrete.HorarioDoLote));
    }

    [Fact]
    public void DiaLocal_UsaOLocalNowEntregadoPeloAgendador()
    {
        var localNow = new DateTime(2026, 12, 6, 23, 30, 0);
        Assert.Equal(new DateOnly(2026, 12, 6), HorariosDeLembrete.DiaLocal(localNow));
    }

    // ───────────────────────── Chaves ─────────────────────────

    [Fact]
    public void Chaves_PreventivaTemSeloDeDia_EOdometroTambem()
    {
        var veiculoId = Guid.CreateVersion7();
        var hoje = new DateOnly(2026, 12, 6);
        var amanha = hoje.AddDays(1);

        // Selo de dia: a chave PODE repetir em outro dia (a janela de recorrência é que decide).
        Assert.NotEqual(ChavesDeLembrete.Preventiva(veiculoId, hoje), ChavesDeLembrete.Preventiva(veiculoId, amanha));
        Assert.NotEqual(ChavesDeLembrete.Odometro(veiculoId, hoje), ChavesDeLembrete.Odometro(veiculoId, amanha));
    }

    [Fact]
    public void Chaves_UmaVezPorEntidade_NaoTemSeloDeDia()
    {
        var osId = Guid.CreateVersion7();
        var garantiaId = Guid.CreateVersion7();
        var agendamentoId = Guid.CreateVersion7();

        Assert.EndsWith($"|{ChavesDeLembrete.SemSelo}", ChavesDeLembrete.PosEntrega(osId));
        Assert.EndsWith($"|{ChavesDeLembrete.SemSelo}", ChavesDeLembrete.Garantia(garantiaId));
        Assert.EndsWith($"|{ChavesDeLembrete.SemSelo}", ChavesDeLembrete.Agendamento(agendamentoId));
    }

    [Fact]
    public void Chaves_AniversarioEhUmaPorAno()
    {
        var clienteId = Guid.CreateVersion7();
        Assert.NotEqual(ChavesDeLembrete.Aniversario(clienteId, 2026), ChavesDeLembrete.Aniversario(clienteId, 2027));
    }

    [Fact]
    public void Chaves_TiposDiferentesNaoColidem()
    {
        var id = Guid.CreateVersion7();
        Assert.NotEqual(ChavesDeLembrete.PosEntrega(id), ChavesDeLembrete.Garantia(id));
    }

    [Fact]
    public void Chaves_CabemNaColuna()
    {
        var chave = ChavesDeLembrete.Preventiva(Guid.CreateVersion7(), new DateOnly(2026, 12, 6));
        Assert.True(chave.Length <= Reminder.TamanhoDaChave);
    }
}
