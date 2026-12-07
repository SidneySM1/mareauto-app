using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Um DEGRAU da escada do cliente (NIVEIS §1.1): "Cliente", "Cliente Prata", "Cliente Ouro". A
/// oficina muda nome, cor, quantidade de degraus e cada número da regra — o que está semeado em
/// <c>NiveisClienteSeedDefaults</c> é ponto de partida, não lei.
///
/// <b>"Cliente+" NÃO é degrau</b> (NIVEIS §2, decisão 8 de 07/12/2026): a marca VIP é
/// <see cref="CustomerVipSettings"/>, uma linha por oficina, e CONVIVE com qualquer degrau. Nível é
/// histórico (quantas ordens, quanto gastou, quanto tempo de casa); VIP é relação (o amigo do dono, a
/// frota). Quem tentar representar VIP como uma linha desta tabela recria a ordenação falsa que a
/// separação desfez.
///
/// A regra fica em <see cref="RulesJson"/> no formato do <c>RegrasDeNivel</c> (campo, operador, valor,
/// e/ou) — não é linguagem de script, de propósito: o que a oficina digita na tela não pode virar
/// código. <b>Regra vazia não bate</b>, então degrau recém-criado não engole a oficina antes de alguém
/// escrever a condição; o degrau base (<see cref="Order"/> = 1) é o "todo mundo" por definição e não
/// passa pelo avaliador.
/// </summary>
public class CustomerTier : TenantEntity
{
    /// <summary>Ordem do degrau base: "todo mundo" começa aqui e não tem regra.</summary>
    public const int OrdemBase = 1;

    public const int TamanhoNome = 40;
    public const int TamanhoCor = 20;

    /// <summary>Teto de degraus por oficina. Escada com dez degraus não é escada, é decoração.</summary>
    public const int MaximoDeDegraus = 8;

    /// <summary>
    /// Carência padrão para CAIR de degrau (NIVEIS §1.3, decisão 3): 60 dias fora da regra. Quem
    /// passou um mês sem vir não perde o selo no dia seguinte.
    /// </summary>
    public const int CarenciaPadraoEmDias = 60;

    public const int MaximoDeCarenciaEmDias = 365;

    /// <summary>Nome livre: "Prata", "Ouro", "Cliente da casa". Aparece no selo.</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>1 = base. Degrau maior vence quando mais de uma regra bate (sobe-se o quanto dá).</summary>
    public int Order { get; set; } = OrdemBase;

    /// <summary>Cor do selo em hexadecimal (<c>#64748b</c>). A tela não inventa cor de degrau.</summary>
    public string Color { get; set; } = "#64748b";

    /// <summary>
    /// O degrau onde todo mundo entra. Só o de <see cref="Order"/> 1 é padrão, ele não pode ser
    /// apagado (<c>400 degrau_base_obrigatorio</c>) e a regra dele é ignorada.
    /// </summary>
    public bool IsDefault { get; set; }

    /// <summary>Regra no formato do <c>RegrasDeNivel</c>. Vazia (<c>{}</c>) = nunca bate.</summary>
    public string RulesJson { get; set; } = "{}";

    /// <summary>Benefícios do degrau (NIVEIS §1.4), no formato de <c>BeneficiosDeNivel</c>.</summary>
    public string BenefitsJson { get; set; } = "{}";

    /// <summary>
    /// Dias fora da regra antes de cair DESTE degrau (NIVEIS §1.3). Por degrau e não por oficina
    /// porque <c>TenantSettings</c> é do módulo <c>configuracoes</c> e níveis não edita entidade de
    /// outro dono — e, de quebra, dá para amortecer mais a queda do degrau mais alto.
    /// </summary>
    public int GraceDays { get; set; } = CarenciaPadraoEmDias;

    /// <summary>Degrau desativado sai do cálculo, mas o histórico que o cita continua legível.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>O degrau base não é avaliado: ele é o piso da escada.</summary>
    public bool EhBase => IsDefault || Order <= OrdemBase;
}
