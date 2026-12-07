using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Configuração do LINK PÚBLICO de agendamento (AGE-06) — uma linha por oficina. É o que a oficina
/// divulga no Instagram, no status do WhatsApp ou no Google: o cliente abre
/// <c>/p/agendar/{token}</c>, escolhe serviço, veículo e horário, e o pedido cai na Agenda.
///
/// O token do link é assinado pelo <c>IPublicLinkTokens</c> no escopo <see cref="EscopoDoLink"/>
/// sobre o <see cref="Id"/> desta linha e a <see cref="PublicTokenVersion"/> (FUN-11): nada é
/// persistido além da versão, e "gerar outro link" é incrementá-la — o link antigo morre na hora.
///
/// Nenhum campo aqui é um segundo conceito de agendamento: o que o cliente manda nasce como
/// <see cref="Appointment"/> com <c>Source = Portal</c>, igual ao que a recepção cria no balcão.
///
/// Por que uma tabela própria e não mais colunas em <c>TenantSettings</c>: esta configuração é do
/// módulo <c>agenda</c> (PLANO §3.9) e <c>TenantSettings</c> é do módulo <c>configuracoes</c> —
/// módulos diferentes não editam a mesma entidade. O <see cref="Id"/> separado também é o que
/// permite assinar o token sobre ESTA linha, sem expor o <c>TenantId</c> na URL.
/// </summary>
public class PublicBookingSettings : TenantEntity
{
    /// <summary>Escopo do token do link público (FUN-11), ao lado de <c>os</c>, <c>survey</c> e <c>optout</c>.</summary>
    public const string EscopoDoLink = "booking";

    public const int MinimoDeAntecedenciaEmHoras = 0;
    public const int MaximoDeAntecedenciaEmHoras = 720;
    public const int MinimoDeJanelaEmDias = 1;
    public const int MaximoDeJanelaEmDias = 180;
    public const int MinimoDeMinutosPorEncaixe = 15;
    public const int MaximoDeMinutosPorEncaixe = 480;
    public const int MaximoPorFaixa = 20;

    /// <summary>Link ligado. Desligado, quem abre o link vê o telefone da oficina e nada mais.</summary>
    public bool Enabled { get; set; }

    /// <summary>Versão do token (FUN-11). Incrementar = "gerar outro link" e matar o anterior.</summary>
    public int PublicTokenVersion { get; set; } = 1;

    /// <summary>
    /// Serviços do catálogo (<c>service_catalog_items.id</c>) que podem ser escolhidos no link.
    /// Escolha EXPLÍCITA: vazio significa vazio, não "todos" — o link não liga sem nenhum serviço.
    /// </summary>
    public Guid[] AllowedServiceIds { get; set; } = [];

    /// <summary>Nomes de <see cref="VehicleCategory"/> aceitos (pedido do dono: a oficina diz se pega moto).</summary>
    public string[] AllowedVehicleCategories { get; set; } = [];

    /// <summary>Antecedência mínima: ninguém agenda para "agora" (2 h por padrão).</summary>
    public int MinLeadHours { get; set; } = 2;

    /// <summary>Até quantos dias à frente o link oferece horário.</summary>
    public int MaxLeadDays { get; set; } = 30;

    /// <summary>Duração do encaixe oferecido quando os serviços escolhidos não somam nada.</summary>
    public int SlotDurationMinutes { get; set; } = 60;

    /// <summary>Quantos pedidos cabem na MESMA faixa de horário (o teto de encaixes simultâneos).</summary>
    public int SlotCapacity { get; set; } = 1;

    /// <summary>
    /// <c>true</c>: o pedido nasce <c>Confirmed</c> e o cliente recebe a confirmação na hora.
    /// <c>false</c>: nasce <c>Scheduled</c> como PEDIDO e a recepção confirma (o cliente só recebe
    /// o WhatsApp de confirmação quando alguém olha).
    /// </summary>
    public bool AutoConfirm { get; set; }

    /// <summary>Avisar no grupo da oficina (JID de Integrações › WhatsApp).</summary>
    public bool NotifyGroup { get; set; } = true;

    /// <summary>Avisar um número específico (o celular do dono), em E.164 sem <c>+</c>; nulo = não avisa.</summary>
    public string? NotifyPhone { get; set; }

    /// <summary>Nomes de <see cref="UserRole"/> avisados pelo sino e pelo WhatsApp da equipe.</summary>
    public string[] NotifyRoles { get; set; } = [nameof(UserRole.Receptionist)];

    /// <summary>Exigir a placa no formulário (algumas oficinas querem; outras afugentam o cliente).</summary>
    public bool RequirePlate { get; set; }

    /// <summary>Pedidos em aberto por telefone — trava o engraçadinho que marca dez horários.</summary>
    public int MaxOpenRequestsPerPhone { get; set; } = 2;

    /// <summary>Pedidos por IP em 24 h (a rota é anônima; sem CAPTCHA, o teto é a defesa).</summary>
    public int MaxRequestsPerIpPerDay { get; set; } = 8;

    /// <summary>Recado da oficina no topo da página ("Trabalhamos só com agendamento").</summary>
    public string? WelcomeText { get; set; }

    // ── Acesso tipado (o mesmo padrão de NotificationRule: string[] na coluna, enum no código) ──

    public IReadOnlyList<VehicleCategory> Categorias => Converter<VehicleCategory>(AllowedVehicleCategories);

    public IReadOnlyList<UserRole> Papeis => Converter<UserRole>(NotifyRoles);

    public void DefinirCategorias(IEnumerable<VehicleCategory> categorias) =>
        AllowedVehicleCategories = categorias.Distinct().Select(c => c.ToString()).ToArray();

    public void DefinirPapeis(IEnumerable<UserRole> papeis) =>
        NotifyRoles = papeis.Distinct().Select(p => p.ToString()).ToArray();

    public bool PermiteCategoria(VehicleCategory categoria) =>
        Array.IndexOf(AllowedVehicleCategories, categoria.ToString()) >= 0;

    public bool PermiteServico(Guid servicoId) => Array.IndexOf(AllowedServiceIds, servicoId) >= 0;

    /// <summary>Todo serviço pedido está na lista permitida (lista vazia reprova qualquer um).</summary>
    public bool PermiteServicos(IEnumerable<Guid> servicoIds) => servicoIds.All(PermiteServico);

    /// <summary>
    /// Tem o mínimo para ligar: pelo menos um serviço, uma categoria e um destino de aviso. Sem
    /// destino o pedido entraria em silêncio e ninguém atenderia o cliente — é falha de configuração,
    /// não de capricho.
    /// </summary>
    public bool PodeLigar => AllowedServiceIds.Length > 0 && AllowedVehicleCategories.Length > 0 && TemDestinoDeAviso;

    public bool TemDestinoDeAviso => NotifyGroup || !string.IsNullOrWhiteSpace(NotifyPhone) || NotifyRoles.Length > 0;

    /// <summary>Primeiro instante que o cliente pode escolher (antecedência mínima), em hora local.</summary>
    public DateTime PrimeiroInstante(DateTime agoraLocal) => agoraLocal.AddHours(MinLeadHours);

    /// <summary>Último dia oferecido pelo link, em data local.</summary>
    public DateOnly UltimoDia(DateTime agoraLocal) => DateOnly.FromDateTime(agoraLocal.AddDays(MaxLeadDays));

    private static IReadOnlyList<TEnum> Converter<TEnum>(string[]? valores) where TEnum : struct, Enum
    {
        if (valores is null || valores.Length == 0) return [];
        var saida = new List<TEnum>(valores.Length);
        foreach (var v in valores)
            if (Enum.TryParse<TEnum>(v, ignoreCase: true, out var e) && Enum.IsDefined(e))
                saida.Add(e);
        return saida;
    }
}
