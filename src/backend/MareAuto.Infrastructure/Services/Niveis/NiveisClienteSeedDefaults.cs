using MareAuto.Domain.Entities;

namespace MareAuto.Infrastructure.Services.Niveis;

/// <summary>
/// A escada padrão do cliente e a marca Cliente+ recém-nascida (NIVEIS §1.3 e §2.2). Ponto de
/// partida, não lei: a oficina muda nome, cor, quantidade de degraus e cada número.
///
/// <b>A escada é Cliente → Prata → Ouro, com TRÊS degraus.</b> O antigo degrau "Cliente+" saiu em
/// 07/12/2026 (NIVEIS §2, decisão 8): virou marca à parte, em <see cref="CustomerVipSettings"/>.
/// Quem acrescentar um degrau chamado "Cliente+" aqui desfaz essa decisão.
///
/// <b>A regra padrão se ADAPTA aos módulos ligados, e isso não é capricho.</b> O avaliador trata
/// campo ausente do dicionário como condição FALSA (é o que mantém o cálculo de pé com o Financeiro
/// desligado). Então semear <c>inadimplente = false</c> dentro de um grupo "e" numa oficina sem
/// Financeiro travaria a escada inteira no degrau base: ninguém jamais chegaria a Prata, e o sintoma
/// seria "o módulo não funciona", sem nenhuma pista. Como <c>FinanceEnabled</c> nasce desligado, esse
/// seria o caso COMUM. Por isso <see cref="Escada"/> recebe as flags e só põe a condição que a
/// oficina consegue medir.
/// </summary>
public static class NiveisClienteSeedDefaults
{
    public const string NomeBase = "Cliente";
    public const string NomePrata = "Cliente Prata";
    public const string NomeOuro = "Cliente Ouro";

    /// <summary>Cinza: o degrau de todo mundo não compete visualmente com nada.</summary>
    public const string CorBase = "#64748b";

    /// <summary>Cinza-azulado (NIVEIS §1.3).</summary>
    public const string CorPrata = "#94a3b8";

    /// <summary>Âmbar (NIVEIS §1.3).</summary>
    public const string CorOuro = "#f59e0b";

    // Números da tabela de NIVEIS §1.3, nomeados para a regra abaixo ficar legível.
    public const int ServicosPrata = 3;
    public const decimal GastoPrata = 2000m;
    public const int ServicosOuro = 6;
    public const int VeiculosOuro = 2;
    public const int AderenciaOuro = 70;
    public const decimal NpsOuro = 9m;

    /// <summary>
    /// A escada padrão. <paramref name="financeiro"/> e <paramref name="pesquisa"/> são as flags do
    /// tenant: campo de módulo desligado não entra na regra (ver o resumo da classe).
    /// </summary>
    public static List<CustomerTier> Escada(Guid tenantId, bool financeiro, bool pesquisa) =>
    [
        new()
        {
            TenantId = tenantId,
            Name = NomeBase,
            Order = CustomerTier.OrdemBase,
            Color = CorBase,
            IsDefault = true,
            IsActive = true,
            // O degrau base é "todo mundo" por definição e não passa pelo avaliador.
            RulesJson = "{}",
            BenefitsJson = "{}",
        },
        new()
        {
            TenantId = tenantId,
            Name = NomePrata,
            Order = 2,
            Color = CorPrata,
            IsActive = true,
            RulesJson = RegrasDeNivel.Gravar(RegraPrata(financeiro)),
            BenefitsJson = BeneficiosDeNivel.Gravar(new BeneficiosDeNivel
            {
                DescontoPercentual = 5m,
                PrioridadeAgenda = 1,
            }),
        },
        new()
        {
            TenantId = tenantId,
            Name = NomeOuro,
            Order = 3,
            Color = CorOuro,
            IsActive = true,
            RulesJson = RegrasDeNivel.Gravar(RegraOuro(financeiro, pesquisa)),
            BenefitsJson = BeneficiosDeNivel.Gravar(new BeneficiosDeNivel
            {
                DescontoPercentual = 10m,
                PrioridadeAgenda = 2,
                GarantiaDias = 30,
                PesoRadar = 10,
                Cortesias = ["Leva-e-traz"],
            }),
        },
    ];

    /// <summary>
    /// "3 serviços em 12 meses <b>ou</b> gasto ≥ R$ 2.000 em 12 meses; e não inadimplente"
    /// (NIVEIS §1.3). O grupo "ou" aninhado é exatamente o que o avaliador aceita: um nível de
    /// aninhamento, sem linguagem de script.
    /// </summary>
    public static RegrasDeNivel.No RegraPrata(bool financeiro)
    {
        var condicoes = new List<RegrasDeNivel.No>
        {
            new()
            {
                Modo = "ou",
                Condicoes =
                [
                    Condicao(CamposDeMetrica.Servicos12m, ">=", ServicosPrata),
                    Condicao(CamposDeMetrica.ValorGasto12m, ">=", GastoPrata),
                ],
            },
        };

        if (financeiro) condicoes.Add(Condicao(CamposDeMetrica.Inadimplente, "=", false));

        return new RegrasDeNivel.No { Modo = "e", Condicoes = condicoes };
    }

    /// <summary>
    /// "6 serviços em 12 meses, 2+ veículos ativos <b>ou</b> aderência ≥ 70%, NPS ≥ 9; e não
    /// inadimplente" (NIVEIS §1.3).
    /// </summary>
    public static RegrasDeNivel.No RegraOuro(bool financeiro, bool pesquisa)
    {
        var condicoes = new List<RegrasDeNivel.No>
        {
            Condicao(CamposDeMetrica.Servicos12m, ">=", ServicosOuro),
            new()
            {
                Modo = "ou",
                Condicoes =
                [
                    Condicao(CamposDeMetrica.VeiculosAtivos, ">=", VeiculosOuro),
                    Condicao(CamposDeMetrica.AderenciaPreventiva, ">=", AderenciaOuro),
                ],
            },
        };

        if (pesquisa) condicoes.Add(Condicao(CamposDeMetrica.NpsMedio, ">=", NpsOuro));
        if (financeiro) condicoes.Add(Condicao(CamposDeMetrica.Inadimplente, "=", false));

        return new RegrasDeNivel.No { Modo = "e", Condicoes = condicoes };
    }

    public static RegrasDeNivel.No Condicao(string campo, string op, object? valor) =>
        new() { Campo = campo, Op = op, Valor = valor };

    /// <summary>
    /// A marca Cliente+ recém-nascida: <b>desligada</b>, <b>manual</b> e <b>sem regra</b>
    /// (NIVEIS §2.2 e decisão 9). Os três de propósito:
    /// <list type="bullet">
    ///   <item><c>Enabled = false</c> — oficina que não quiser nunca vê a palavra;</item>
    ///   <item><c>AutomaticEnabled = false</c> — VIP é relação, não conta; ligar o automático é
    ///     decisão do dono;</item>
    ///   <item><c>RulesJson = "{}"</c> — e regra vazia NÃO bate, então ligar o automático sem
    ///     escrever a condição não marca a oficina inteira de Cliente+.</item>
    /// </list>
    /// Os benefícios padrão existem para a tela nascer com algo plausível para editar; nenhum deles
    /// age enquanto <c>Enabled</c> é falso.
    /// </summary>
    public static CustomerVipSettings Vip(Guid tenantId) => new()
    {
        TenantId = tenantId,
        Enabled = false,
        Name = CustomerVipSettings.NomePadrao,
        Color = CustomerVipSettings.CorPadrao,
        AutomaticEnabled = false,
        RulesJson = "{}",
        GraceDays = CustomerTier.CarenciaPadraoEmDias,
        AnnounceToCustomer = false,
        BenefitsJson = BeneficiosDeNivel.Gravar(new BeneficiosDeNivel
        {
            DescontoPercentual = 10m,
            PrioridadeAgenda = 3,
            PesoRadar = 15,
            Cortesias = ["Atendimento prioritário no balcão"],
        }),
    };
}
