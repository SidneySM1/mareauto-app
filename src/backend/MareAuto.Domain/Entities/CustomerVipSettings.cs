using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// A marca <b>Cliente+ (VIP)</b> — uma linha por oficina (NIVEIS §2.2), como
/// <see cref="PublicBookingSettings"/>.
///
/// <b>Por que não é uma linha de <see cref="CustomerTier"/> com um discriminador</b> (NIVEIS §2.1,
/// decisão 8 de 07/12/2026): nível é histórico, VIP é relação. Na mesma escada, o melhor amigo do
/// dono — cliente novo — teria que "merecer" o degrau 2 para ser tratado como VIP, e o cliente de dez
/// anos que sumiu continuaria VIP por inércia. Separados, as duas marcas convivem no mesmo cliente,
/// cada uma com condição e benefícios próprios. E a tela precisa de um lugar óbvio para responder
/// "qual é a condição para ser Cliente+".
///
/// <b>Nasce manual</b> (<see cref="AutomaticEnabled"/> = <c>false</c>, NIVEIS decisão 9): a condição
/// automática existe e é configurável, mas ligar é decisão do dono. Combina com o avaliador, onde
/// regra vazia não bate: a marca nasce sem regra e sem marcar ninguém.
/// </summary>
public class CustomerVipSettings : TenantEntity
{
    public const string NomePadrao = "Cliente+";

    /// <summary>Âmbar-violeta: o selo de VIP é VISUALMENTE DISTINTO do degrau (NIVEIS §2.5) — não é
    /// "um degrau acima", é outra coisa.</summary>
    public const string CorPadrao = "#7c3aed";

    public const int TamanhoNome = 40;
    public const int TamanhoCor = 20;
    public const int MaximoDeCarenciaEmDias = 365;

    /// <summary>Liga a marca. Desligada, a oficina nunca vê a palavra.</summary>
    public bool Enabled { get; set; }

    /// <summary>"Cliente+" por padrão, editável ("VIP", "Parceiro", "Cliente Especial").</summary>
    public string Name { get; set; } = NomePadrao;

    public string Color { get; set; } = CorPadrao;

    /// <summary>
    /// A condição automática está valendo? <b>Nasce <c>false</c></b>: por padrão VIP é só na mão —
    /// é o que o dono descreveu, relação e não conta (NIVEIS §2.2).
    /// </summary>
    public bool AutomaticEnabled { get; set; }

    /// <summary>A condição, no mesmo formato do <c>RegrasDeNivel</c> da escada e com as mesmas métricas.</summary>
    public string RulesJson { get; set; } = "{}";

    /// <summary>Benefícios próprios, independentes do degrau (NIVEIS §2.4).</summary>
    public string BenefitsJson { get; set; } = "{}";

    /// <summary>Carência para PERDER a marca automática — 60 dias, como a escada.</summary>
    public int GraceDays { get; set; } = CustomerTier.CarenciaPadraoEmDias;

    /// <summary>
    /// Avisar o cliente quando ganha a marca. Só isso: perder a marca nunca é avisado (NIVEIS §2.6),
    /// e o aviso ainda passa pelo consentimento de marketing do cliente, porque é mensagem de
    /// relacionamento e não transacional.
    /// </summary>
    public bool AnnounceToCustomer { get; set; }
}
