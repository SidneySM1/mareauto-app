using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Um degrau da escada da equipe (NIVEIS §3.1): "Auxiliar", "Mecânico II", "Especialista". O nome, a
/// cor, a quantidade de degraus, os requisitos e os efeitos são todos da oficina — aqui não há nível
/// fixo em código, só o que o <c>NiveisEquipeSeedDefaults</c> semeia como ponto de partida.
///
/// <para>
/// <see cref="Order"/> é a posição na escada e <b>1 é a base</b>: o degrau de todo mundo, que não tem
/// requisito e não pode ser apagado. Os demais são avaliados do MAIOR para o menor, e a pessoa fica
/// no mais alto cujo <see cref="RequirementsJson"/> bate.
/// </para>
///
/// <para>
/// <see cref="RequirementsJson"/> é lido pelo <c>RegrasDeNivel</c> — o MESMO avaliador da escada do
/// cliente e da marca Cliente+. Regra vazia <b>não bate</b> (decisão registrada em NIVEIS §1.3): um
/// degrau criado antes de alguém escrever a condição não promove ninguém, em vez de promover a
/// oficina inteira.
/// </para>
///
/// <para>
/// <see cref="EffectsJson"/> guarda os efeitos de NIVEIS §3.3 (percentual de comissão, limite de
/// desconto, "Pronto" sem conferência, peso na sugestão de atribuição). Quem LÊ os efeitos é a porta
/// <c>ITeamLevelReader</c>; os módulos que agem sobre eles (<c>orcamento</c>, <c>financeiro</c>,
/// <c>execucao</c>) nunca tocam nesta entidade.
/// </para>
/// </summary>
public class TeamLevel : TenantEntity
{
    /// <summary>Ordem na escada; <c>1</c> é a base (sem requisito, não se apaga).</summary>
    public const int OrdemDaBase = 1;

    /// <summary>Nome que a equipe lê ("Mecânico II"). Único por oficina — conferido no serviço.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Posição na escada, 1 = base. Quanto maior, mais alto o degrau.</summary>
    public int Order { get; set; } = OrdemDaBase;

    /// <summary><c>#RRGGBB</c> do selo; nulo usa a cor neutra da tela.</summary>
    public string? Color { get; set; }

    /// <summary>
    /// Condição para estar neste degrau, no formato do <c>RegrasDeNivel</c>
    /// (<c>{"modo":"e","condicoes":[{"campo":"ordensConcluidas","op":"&gt;=","valor":15}]}</c>).
    /// Nulo ou vazio = ninguém é promovido por cálculo (só na mão).
    /// </summary>
    public string? RequirementsJson { get; set; }

    /// <summary>Efeitos do degrau (NIVEIS §3.3), jsonb — ver <c>EfeitosDoNivel</c>.</summary>
    public string? EffectsJson { get; set; }

    public bool IsActive { get; set; } = true;

    /// <summary>Degrau base: o "todo mundo" da escada, que não passa pelo avaliador de regra.</summary>
    public bool EhBase => Order <= OrdemDaBase;
}
