using MareAuto.API.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Tests.Equipe;

/// <summary>
/// O SÓCIO QUE TAMBÉM É MECÂNICO.
///
/// <para>
/// O papel dizia duas coisas ao mesmo tempo — <i>o quanto a pessoa pode</i> e <i>se ela faz o
/// serviço</i> — e numa oficina de três sócios que são os três mecânicos não havia escolha certa:
/// como Dono eles sumiam da lista de responsável pela OS, da agenda por pessoa e das métricas por
/// mecânico; como Mecânico passavam a ver <b>só as próprias OS</b> e perdiam cancelar, reabrir,
/// relatório gerencial, equipe e configurações.
/// </para>
///
/// <para>
/// É o caso do Rubens, do Levi e do Neto, e é o arranjo mais comum de oficina no Brasil. Pedido
/// pelo dono em 21/12/2026, no dia seguinte ao sistema entrar em operação.
/// </para>
/// </summary>
public sealed class TambemMecanicoTests
{
    [Theory]
    [InlineData(UserRole.Mechanic)]
    [InlineData(UserRole.MechanicAssistant)]
    public void Quem_e_do_patio_e_responsavel_sem_precisar_de_marcador(UserRole papel)
    {
        Assert.True(UserRoles.PodeSerResponsavel(papel, atendeNoPatio: false));
        Assert.True(UserRoles.PodeSerResponsavel(papel, atendeNoPatio: true));
    }

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Manager)]
    public void Dono_e_gerente_so_entram_na_lista_com_o_marcador_ligado(UserRole papel)
    {
        Assert.False(UserRoles.PodeSerResponsavel(papel, atendeNoPatio: false));
        Assert.True(UserRoles.PodeSerResponsavel(papel, atendeNoPatio: true));
    }

    [Theory]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Sales)]
    [InlineData(UserRole.Finance)]
    [InlineData(UserRole.Stock)]
    public void Nos_outros_papeis_o_marcador_nao_vale_nem_se_for_gravado(UserRole papel)
    {
        // Defesa em profundidade: o endpoint RECUSA gravar, mas se a coluna for mexida no banco a
        // regra continua valendo. Recepção na lista de mecânicos bagunçaria a agenda por pessoa.
        Assert.False(UserRoles.PodeSerResponsavel(papel, atendeNoPatio: false));
        Assert.False(UserRoles.PodeSerResponsavel(papel, atendeNoPatio: true));
        Assert.False(UserRoles.AceitaAtenderNoPatio(papel));
    }

    [Fact]
    public void Ser_responsavel_e_ver_so_as_proprias_sao_perguntas_OPOSTAS()
    {
        // ESTE É O TESTE QUE IMPORTA, e a razão de existirem duas funções.
        //
        // Dez lugares do código perguntavam "o papel é Mechanic ou MechanicAssistant?", e metade
        // queria dizer "pode ser responsável" e a outra metade "vê só as próprias". Alargar a
        // segunda para incluir o Dono faria o Dono enxergar só as OS dele — nem na busca o resto
        // apareceria. É o conserto que estraga mais do que o defeito.
        Assert.True(UserRoles.PodeSerResponsavel(UserRole.Owner, atendeNoPatio: true));
        Assert.False(UserRoles.EhDoPatio(UserRole.Owner));

        Assert.True(UserRoles.PodeSerResponsavel(UserRole.Mechanic, atendeNoPatio: false));
        Assert.True(UserRoles.EhDoPatio(UserRole.Mechanic));
    }

    [Fact]
    public void O_rotulo_diz_as_duas_coisas_para_a_equipe()
    {
        Assert.Equal("Dono · Mecânico", Rotulos.PapelCompleto(UserRole.Owner, atendeNoPatio: true));
        Assert.Equal("Gerente · Mecânico", Rotulos.PapelCompleto(UserRole.Manager, atendeNoPatio: true));
    }

    [Fact]
    public void Sem_o_marcador_o_rotulo_e_o_papel_puro()
    {
        Assert.Equal("Dono", Rotulos.PapelCompleto(UserRole.Owner, atendeNoPatio: false));
        Assert.Equal(Rotulos.Papel(UserRole.Mechanic), Rotulos.PapelCompleto(UserRole.Mechanic, atendeNoPatio: true));
    }

    [Fact]
    public void O_rotulo_composto_nao_aparece_em_papel_que_nao_aceita_o_marcador()
    {
        // Mesmo com a coluna ligada no banco: "Recepção · Mecânico" seria um cargo inventado.
        Assert.Equal(Rotulos.Papel(UserRole.Receptionist), Rotulos.PapelCompleto(UserRole.Receptionist, atendeNoPatio: true));
    }

    [Fact]
    public void O_separador_e_ponto_medio_e_nao_barra()
    {
        // "Dono/Mecânico" se lê como UM cargo, inventado. O ponto médio diz que são duas coisas
        // verdadeiras ao mesmo tempo — que é exatamente o caso do sócio que põe a mão no carro.
        var rotulo = Rotulos.PapelCompleto(UserRole.Owner, atendeNoPatio: true);

        Assert.Contains(" · ", rotulo);
        Assert.DoesNotContain("/", rotulo);
    }
}
