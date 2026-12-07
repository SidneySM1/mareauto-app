using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Estado de nível de UM cliente (NIVEIS §1.1) — uma linha por cliente, com o degrau atual, a marca
/// Cliente+ e as métricas congeladas do último cálculo.
///
/// <b>Entidade própria e não colunas em <c>Customer</c></b> (NIVEIS decisão 2): <c>Customer</c> é do
/// módulo <c>clientes</c> e a regra de propriedade proíbe o módulo <c>niveis</c> de editá-lo. O
/// 1:1 é garantido pelo índice único <c>(tenant_id, customer_id)</c>.
///
/// As métricas ficam CONGELADAS aqui de propósito: a ficha do cliente precisa mostrar a conta aberta
/// ("4 serviços em 12 meses, R$ 2.340, NPS 9,5") sem rodar sete agregações a cada abertura de tela, e
/// o histórico precisa ser explicável com os números que valiam na hora da decisão.
///
/// <b>Duas marcas independentes convivem aqui</b> (NIVEIS §2.1): o degrau
/// (<see cref="TierId"/>/<see cref="ManualTierId"/>) e o VIP (<see cref="IsVip"/>). Dá para ser
/// `Cliente` e Cliente+, `Cliente Ouro` e Cliente+, ou `Cliente Ouro` sem ser Cliente+.
/// </summary>
public class CustomerTierState : TenantEntity
{
    public const int TamanhoMotivo = 400;

    public Guid CustomerId { get; set; }

    // ───────────────────────── Degrau ─────────────────────────

    /// <summary>Degrau que o CÁLCULO deu. <c>null</c> antes do primeiro recálculo.</summary>
    public Guid? TierId { get; set; }

    /// <summary>
    /// Degrau fixado na mão (NIVEIS §1.3, override auditado). Enquanto vale, é ele que aparece no
    /// selo — serve para o cliente antigo que todo mundo conhece e que a conta ainda não alcançou.
    /// </summary>
    public Guid? ManualTierId { get; set; }

    /// <summary>Validade do override; <c>null</c> = sem prazo (sai só na mão).</summary>
    public DateTime? ManualUntil { get; set; }

    /// <summary>Motivo do override — OBRIGATÓRIO na rota (<c>400 motivo_obrigatorio</c>).</summary>
    public string? ManualReason { get; set; }

    public Guid? ManualById { get; set; }

    public DateTime? TierSince { get; set; }

    /// <summary>
    /// Quando o cliente DEIXOU de bater a regra do degrau atual. É daqui que sai a carência de 60
    /// dias (NIVEIS §1.3): o worker só rebaixa depois de <c>CustomerTier.GraceDays</c> desta data.
    /// Volta a <c>null</c> no primeiro recálculo em que a regra bate de novo.
    /// </summary>
    public DateTime? OutOfRuleSince { get; set; }

    // ───────────────────────── Cliente+ (VIP) ─────────────────────────

    /// <summary>A marca está valendo agora (NIVEIS §2.2).</summary>
    public bool IsVip { get; set; }

    public DateTime? VipSince { get; set; }

    /// <summary>
    /// A DECISÃO HUMANA sobre a marca, e não só a marca (NIVEIS §2.3):
    /// <list type="bullet">
    ///   <item><c>null</c> — ninguém decidiu; quem manda é a regra automática (se estiver ligada);</item>
    ///   <item><c>true</c> — uma pessoa marcou. <b>Nenhum worker tira</b>, nem quando a condição
    ///     automática deixa de bater: sai na mão ou quando <see cref="VipUntil"/> vence;</item>
    ///   <item><c>false</c> — uma pessoa DESMARCOU. Fica desmarcado até alguém reverter, mesmo que a
    ///     regra automática bata.</item>
    /// </list>
    /// Guardar só <see cref="IsVip"/> perderia o terceiro caso: no recálculo seguinte o worker
    /// remarcaria quem o dono acabou de tirar.
    /// </summary>
    public bool? VipManual { get; set; }

    /// <summary>Validade da decisão manual; <c>null</c> = sem prazo.</summary>
    public DateTime? VipUntil { get; set; }

    public string? VipReason { get; set; }

    public Guid? VipById { get; set; }

    /// <summary>Quando a condição automática de VIP deixou de bater (carência de <c>CustomerVipSettings.GraceDays</c>).</summary>
    public DateTime? VipOutOfRuleSince { get; set; }

    // ───────────────────────── Métricas congeladas (NIVEIS §1.2) ─────────────────────────

    /// <summary>Janela móvel de 12 meses. Com o Financeiro ligado é o recebido; sem ele, o total da OS.</summary>
    public decimal SpentLast12m { get; set; }

    public int ServicesLast12m { get; set; }

    /// <summary>Meses desde a PRIMEIRA ordem entregue (não é janela: é tempo de casa).</summary>
    public int MonthsAsCustomer { get; set; }

    public int ActiveVehicles { get; set; }

    /// <summary>% dos itens do plano preventivo em dia; <c>null</c> quando o cliente não tem plano.</summary>
    public int? PreventiveAdherence { get; set; }

    /// <summary>Média das notas respondidas (0 a 10); <c>null</c> sem resposta — e sem resposta não há NPS.</summary>
    public decimal? NpsAverage { get; set; }

    public int ConvertedReferrals { get; set; }

    /// <summary>Contas a receber vencidas. Sem o módulo financeiro é sempre <c>false</c>.</summary>
    public bool Overdue { get; set; }

    /// <summary>
    /// Pontuação de ordenação dos relatórios (não decide degrau: quem decide é a regra). É soma
    /// ponderada das métricas, só para "quem são os melhores clientes" ter um critério estável.
    /// </summary>
    public int Score { get; set; }

    public DateTime CalculatedAt { get; set; } = DateTime.UtcNow;

    // ───────────────────────── Leitura ─────────────────────────

    /// <summary>O override manual ainda vale em <paramref name="agoraUtc"/>?</summary>
    public bool ManualValido(DateTime agoraUtc) =>
        ManualTierId is not null && (ManualUntil is null || ManualUntil > agoraUtc);

    /// <summary>Degrau EFETIVO: o fixado na mão enquanto vale, senão o calculado.</summary>
    public Guid? DegrauEfetivo(DateTime agoraUtc) => ManualValido(agoraUtc) ? ManualTierId : TierId;

    /// <summary>A decisão manual de VIP ainda vale em <paramref name="agoraUtc"/>?</summary>
    public bool VipManualValido(DateTime agoraUtc) =>
        VipManual is not null && (VipUntil is null || VipUntil > agoraUtc);
}
