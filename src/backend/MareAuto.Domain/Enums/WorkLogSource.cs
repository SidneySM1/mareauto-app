namespace MareAuto.Domain.Enums;

/// <summary>Como o apontamento nasceu (DOMINIO §7).</summary>
public enum WorkLogSource
{
    /// <summary>Cronômetro do pátio: início e fim marcados pelo RELÓGIO DO SERVIDOR (RN-21).</summary>
    Timer,

    /// <summary>Lançado à mão depois do fato (exige <c>Notes</c> e a permissão <c>execucao.apontar_manual</c>).</summary>
    Manual,
}
