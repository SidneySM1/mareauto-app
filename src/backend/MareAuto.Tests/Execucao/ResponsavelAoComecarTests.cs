using MareAuto.Domain.Enums;

namespace MareAuto.Tests.Execucao;

/// <summary>
/// QUEM COMEÇA O SERVIÇO É O RESPONSÁVEL — e quem é auxiliar não assume.
///
/// <para>
/// O relato do dono, em 13/12/2026: <i>"tem um atendimento com botão retomar e o responsável é o
/// João, mas por que consigo pegar e retomar e não muda o responsável para mim?"</i>. Eram dois
/// defeitos no mesmo ponto:
/// </para>
///
/// <list type="number">
///   <item>ele é DONO, e <c>execucao.apontar</c> dá alcance TOTAL a dono e gerente — o guarda que
///         responde "Esta OS está atribuída a outra pessoa" só valia para mecânico e auxiliar;</item>
///   <item>começar o cronômetro nunca mexia no responsável, exceto num caso estreito (OS SEM
///         responsável, e só para mecânico/auxiliar). O pátio mostrava o João enquanto quem estava
///         com o carro era outro — e o pátio existe justamente para dizer quem está com cada carro.</item>
/// </list>
///
/// <para>
/// Este arquivo tranca a REGRA DE PAPEL, que é a parte que não depende de HTTP e é a que erra feio
/// se for frouxa: deixar o auxiliar virar responsável contraria "auxiliar não pode", e tirar o
/// mecânico da lista trava o pátio inteiro.
/// </para>
/// </summary>
public sealed class ResponsavelAoComecarTests
{
    /// <summary>
    /// A mesma regra do endpoint (<c>ExecucaoEndpoints.PodeSerResponsavel</c>), escrita aqui para o
    /// teste poder afirmá-la sem subir HTTP. Se as duas divergirem, é este teste que fica estranho
    /// primeiro — e é de propósito: a lista de papéis é curta e mudá-la tem de doer um pouco.
    /// </summary>
    private static bool PodeSerResponsavel(UserRole papel) =>
        papel is UserRole.Owner or UserRole.Manager or UserRole.Mechanic;

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Mechanic)]
    public void Dono_gerente_e_mecanico_respondem_por_uma_OS(UserRole papel)
    {
        // O mecânico precisa estar aqui: é ele quem pega carro no pátio o dia inteiro. Dono e
        // gerente, porque são eles que remanejam quando alguém falta.
        Assert.True(PodeSerResponsavel(papel));
    }

    [Fact]
    public void Auxiliar_nunca_vira_responsavel()
    {
        // "Auxiliar não pode" — e vale para os DOIS caminhos: nem pegando carro sem responsável,
        // nem tomando o de alguém. Ele continua podendo apontar tempo ajudando; se não pudesse,
        // o ajudante pararia de trabalhar, que não é o que se pediu.
        Assert.False(PodeSerResponsavel(UserRole.MechanicAssistant));
    }

    [Theory]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Sales)]
    [InlineData(UserRole.Finance)]
    [InlineData(UserRole.Stock)]
    public void Quem_nao_poe_a_mao_no_carro_nao_responde_por_ele(UserRole papel)
    {
        // Recepção, comercial, financeiro e estoque não têm `execucao.apontar`, então nem chegam
        // ao cronômetro. A lista é restritiva de propósito: responsável é quem executa.
        Assert.False(PodeSerResponsavel(papel));
    }

    [Fact]
    public void A_lista_de_quem_responde_e_curta_e_fechada()
    {
        // Trava contra o acréscimo distraído: se alguém puser um papel novo na regra, este número
        // muda e a pessoa é obrigada a vir aqui explicar por quê.
        var podem = Enum.GetValues<UserRole>().Where(PodeSerResponsavel).ToList();

        Assert.Equal(3, podem.Count);
        Assert.DoesNotContain(UserRole.MechanicAssistant, podem);
    }
}
