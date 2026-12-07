using MareAuto.API.Endpoints.Agenda;
using MareAuto.API.Endpoints.Execucao;
using MareAuto.API.Endpoints.Financeiro;
using MareAuto.API.Endpoints.Niveis;
using MareAuto.API.Endpoints.NiveisEquipe;
using MareAuto.API.Endpoints.Orcamento;
using MareAuto.API.Endpoints.Radar;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using Microsoft.Extensions.DependencyInjection;

namespace MareAuto.Tests.EfeitosDeNivel;

/// <summary>
/// A ARMADILHA DE ORDEM do registro das portas de nível, travada por teste.
///
/// <para>
/// <c>AddNiveisCliente()</c> registra <see cref="ITierReader"/> com <c>TryAddScoped</c> e, no
/// <c>Program.cs</c>, roda DEPOIS de <c>AddAgenda()</c>, <c>AddOrcamento()</c>, <c>AddExecucao()</c>,
/// <c>AddFinanceiro()</c> e <c>AddRadar()</c>. Se um desses módulos registrar a porta NEUTRA (com
/// <c>TryAdd</c>, que é o que a documentação da porta sugere), a neutra entra primeiro, o
/// <c>TryAdd</c> da real passa a ser no-op e o módulo de níveis inteiro volta a ser selo decorativo
/// — sem erro, sem log, sem teste falhando. É exatamente a falha que este arquivo existe para pegar.
/// </para>
///
/// <para>
/// Por isso os consumidores recebem a porta como PARÂMETRO OPCIONAL de construtor (nulo = neutra) em
/// vez de registrá-la: assim a ordem dos <c>Add</c> deixa de decidir se os níveis fazem efeito.
/// </para>
/// </summary>
public class PortasDeNivelNoDiTests
{
    /// <summary>A ordem do <c>Program.cs</c>: consumidores primeiro, níveis depois.</summary>
    private static ServiceCollection NaOrdemDoPrograma()
    {
        var services = new ServiceCollection();

        services.AddAgenda();
        services.AddOrcamento();
        services.AddExecucao();
        services.AddFinanceiro();
        services.AddRadar();

        services.AddNiveisCliente();
        services.AddNiveisEquipe();

        return services;
    }

    [Fact]
    public void A_porta_do_cliente_que_vale_e_a_REAL_mesmo_com_os_consumidores_registrados_antes()
    {
        var services = NaOrdemDoPrograma();

        // O container entrega o ÚLTIMO descriptor do tipo de serviço.
        var vencedor = services.Last(d => d.ServiceType == typeof(ITierReader));

        Assert.Equal(typeof(TierReader), vencedor.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, vencedor.Lifetime);
    }

    [Fact]
    public void A_porta_da_equipe_que_vale_e_a_REAL_mesmo_com_os_consumidores_registrados_antes()
    {
        var services = NaOrdemDoPrograma();

        var vencedor = services.Last(d => d.ServiceType == typeof(ITeamLevelReader));

        Assert.Equal(typeof(TeamLevelReader), vencedor.ImplementationType);
        Assert.Equal(ServiceLifetime.Scoped, vencedor.Lifetime);
    }


    [Fact]
    public void A_porta_NEUTRA_registrada_ANTES_nao_vence_a_real()
    {
        // Este é o caso que a armadilha produzia. `AddNiveisCliente()` registrava a porta real com
        // `TryAddScoped`, e no `Program.cs` ele roda DEPOIS dos consumidores: bastava um módulo
        // chamar `AddNiveisClienteNeutro()` no próprio `Add<Modulo>()` — que é o que a documentação
        // da porta sugere — para o `TryAdd` virar no-op e o lado cliente inteiro (selo, desconto,
        // prioridade, peso no Radar) desligar sem erro, sem log e sem teste vermelho.
        //
        // Com `Replace` a ordem deixa de importar, e é isso que este teste trava: nenhuma ordem de
        // registro pode deixar a oficina sem níveis por acidente.
        var services = new ServiceCollection();

        services.AddNiveisClienteNeutro();
        services.AddNiveisEquipeNeutro();
        services.AddNiveisCliente();
        services.AddNiveisEquipe();

        Assert.Equal(typeof(TierReader), services.Last(d => d.ServiceType == typeof(ITierReader)).ImplementationType);
        Assert.Equal(typeof(TeamLevelReader), services.Last(d => d.ServiceType == typeof(ITeamLevelReader)).ImplementationType);
    }

    [Fact]
    public void A_porta_neutra_SOZINHA_continua_valendo_para_quem_nao_liga_o_modulo()
    {
        // O outro lado da moeda: `Replace` não pode atropelar quem de fato só quer a neutra.
        var services = new ServiceCollection();

        services.AddNiveisClienteNeutro();
        services.AddNiveisEquipeNeutro();

        Assert.Equal(typeof(TierReaderNeutro), services.Last(d => d.ServiceType == typeof(ITierReader)).ImplementationType);
        Assert.Equal(typeof(TeamLevelReaderNeutro), services.Last(d => d.ServiceType == typeof(ITeamLevelReader)).ImplementationType);
    }
    [Fact]
    public void Nenhum_consumidor_registra_porta_de_nivel_por_conta_propria()
    {
        var services = new ServiceCollection();

        services.AddAgenda();
        services.AddOrcamento();
        services.AddExecucao();
        services.AddFinanceiro();
        services.AddRadar();

        // Sem os `AddNiveis*`, nenhuma das duas portas existe no container: os consumidores caem no
        // parâmetro opcional (porta neutra) e continuam funcionando.
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(ITierReader));
        Assert.DoesNotContain(services, d => d.ServiceType == typeof(ITeamLevelReader));
    }
}
