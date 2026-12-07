using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Tests.Execucao;

namespace MareAuto.Tests.EfeitosDeNivel;

/// <summary>
/// Autonomia do nível em "marcar Pronto" (NIVEIS §3.3).
///
/// <para>
/// O que o efeito dispensa, concretamente, está escrito no <c>ReadyService.AutonomiaAsync</c>: não
/// existe etapa de conferência por terceiro nesta base, e a "outra pessoa" do documento é o MECÂNICO
/// RESPONSÁVEL pela OS — <c>execucao.marcar_pronto</c> é modo "p (responsável)" para o Mecânico. O
/// gate em si vive no endpoint (<c>OsPermitidaAsync</c>); aqui se testa a PORTA que ele consulta e a
/// explicação que a tela recebe.
/// </para>
/// </summary>
public class ExecucaoComNivelTests
{
    [Fact]
    public async Task Modulo_desligado_nao_concede_autonomia()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);

        var autonomia = await s.Pronto.AutonomiaAsync(banco.TenantId, banco.MecanicoId, default);

        Assert.False(autonomia.SemConferencia);
        Assert.Null(autonomia.NivelNome);
    }

    [Fact]
    public async Task Degrau_base_nao_concede_autonomia_mesmo_com_o_modulo_ligado()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            // Auxiliar e Mecânico nascem SEM a autonomia no padrão semeado.
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeMecanico);
        }

        var autonomia = await s.Pronto.AutonomiaAsync(banco.TenantId, banco.MecanicoId, default);

        Assert.False(autonomia.SemConferencia);
    }

    [Fact]
    public async Task Mecanico_II_recebe_a_autonomia_com_o_nome_do_nivel()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeMecanicoII);
        }

        var autonomia = await s.Pronto.AutonomiaAsync(banco.TenantId, banco.MecanicoId, default);

        Assert.True(autonomia.SemConferencia);
        Assert.Equal(NiveisEquipeSeedDefaults.NomeMecanicoII, autonomia.NivelNome);
    }

    [Fact]
    public async Task Flag_do_lado_equipe_desligada_tira_a_autonomia_sem_tirar_o_lado_cliente()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId, cliente: true, equipe: false);
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeMecanicoII);
        }

        var autonomia = await s.Pronto.AutonomiaAsync(banco.TenantId, banco.MecanicoId, default);

        Assert.False(autonomia.SemConferencia);
    }

    [Fact]
    public async Task Sem_usuario_nao_ha_autonomia_de_nivel()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeMecanicoII);
        }

        // Job e worker não têm nível: nível é de pessoa.
        var autonomia = await s.Pronto.AutonomiaAsync(banco.TenantId, null, default);

        Assert.False(autonomia.SemConferencia);
    }

    [Fact]
    public async Task Pre_conferencia_leva_a_autonomia_para_a_tela_explicar_o_botao()
    {
        using var banco = new ExecucaoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeEspecialista);
        }

        var os = await banco.CriarOsAsync(db, ServiceOrderStatus.InProgress);

        var semUsuario = await s.Pronto.ConferirAsync(banco.TenantId, os.Id, UserRole.Mechanic, default);
        var comUsuario = await s.Pronto.ConferirAsync(banco.TenantId, os.Id, UserRole.Mechanic, default,
            banco.MecanicoId);

        // Sem saber QUEM está olhando, a pré-conferência não inventa autonomia.
        Assert.False(semUsuario.AutonomiaDoNivel);
        Assert.True(comUsuario.AutonomiaDoNivel);
        Assert.Equal(NiveisEquipeSeedDefaults.NomeEspecialista, comUsuario.NivelNome);

        // E o resto da pré-conferência não mudou: autonomia não dispensa pendência de execução.
        Assert.Equal(semUsuario.PodeMarcar, comUsuario.PodeMarcar);
        Assert.Equal(semUsuario.Motivos, comUsuario.Motivos);
    }
}
