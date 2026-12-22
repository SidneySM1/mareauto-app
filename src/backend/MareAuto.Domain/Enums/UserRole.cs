namespace MareAuto.Domain.Enums;

/// <summary>
/// Papéis da equipe (CONTEXTO §4.3). Gravado como string (<c>HasConversion&lt;string&gt;()</c>)
/// e carregado no claim <c>role</c> do JWT com o mesmo nome. Rótulos pt-BR em
/// <c>MareAuto.API.Common.Rotulos.Papel</c> (fonte única de rótulos do back).
/// </summary>
public enum UserRole
{
    Owner,
    Manager,
    Receptionist,
    Sales,
    Mechanic,
    MechanicAssistant,
    Finance,
    Stock,
}

/// <summary>
/// Constantes string dos papéis — para comparar claims e chaves de configuração sem
/// <c>ToString()</c> espalhado — e utilitários de conversão.
/// </summary>
public static class UserRoles
{
    public const string Owner = nameof(UserRole.Owner);
    public const string Manager = nameof(UserRole.Manager);
    public const string Receptionist = nameof(UserRole.Receptionist);
    public const string Sales = nameof(UserRole.Sales);
    public const string Mechanic = nameof(UserRole.Mechanic);
    public const string MechanicAssistant = nameof(UserRole.MechanicAssistant);
    public const string Finance = nameof(UserRole.Finance);
    public const string Stock = nameof(UserRole.Stock);

    /// <summary>Ordem canônica (a mesma das colunas O G R C M A F E da matriz de REQUISITOS §3).</summary>
    public static readonly IReadOnlyList<UserRole> Todos =
    [
        UserRole.Owner, UserRole.Manager, UserRole.Receptionist, UserRole.Sales,
        UserRole.Mechanic, UserRole.MechanicAssistant, UserRole.Finance, UserRole.Stock,
    ];

    public static bool TryParse(string? valor, out UserRole papel) =>
        Enum.TryParse(valor, ignoreCase: false, out papel) && Enum.IsDefined(papel);

    public static UserRole? Parse(string? valor) => TryParse(valor, out var p) ? p : null;

    /// <summary>Papéis que podem conduzir o trabalho no pátio (apontamento de tempo).</summary>
    /// <summary>
    /// Papel DO PÁTIO: vê apenas as OS em que é o responsável, aqui e na busca.
    ///
    /// <para>
    /// Não confundir com <see cref="PodeSerResponsavel"/>. São perguntas opostas, e misturá-las é
    /// o defeito que esperava acontecer: alargar ESTA para incluir o Dono faria o Dono enxergar
    /// só as próprias OS — o contrário do que se quer.
    /// </para>
    /// </summary>
    public static bool EhDoPatio(UserRole papel) => papel is UserRole.Mechanic or UserRole.MechanicAssistant;

    /// <summary>
    /// Pode ser o RESPONSÁVEL por uma OS: aparece na lista de mecânicos, na agenda por pessoa e
    /// nas métricas por mecânico.
    ///
    /// <para>
    /// Mecânico e Auxiliar sempre. Dono e Gerente quando a oficina marcar
    /// <see cref="Entities.AppUser.AtendeNoPatio"/> — o caso do sócio que também é mecânico.
    /// Recepção, Comercial, Financeiro e Estoquista nunca: marcar isso neles só confundiria a
    /// agenda, e nenhum deles executa serviço.
    /// </para>
    /// </summary>
    public static bool PodeSerResponsavel(UserRole papel, bool atendeNoPatio) =>
        EhDoPatio(papel) || (atendeNoPatio && papel is UserRole.Owner or UserRole.Manager);

    /// <summary>Papéis em que o marcador "também atende no pátio" faz sentido.</summary>
    public static bool AceitaAtenderNoPatio(UserRole papel) => papel is UserRole.Owner or UserRole.Manager;

    /// <summary>Gerência (Owner/Manager): aprova desconto acima do limite, reabre OS etc.</summary>
    public static bool EhGerencia(UserRole papel) => papel is UserRole.Owner or UserRole.Manager;
}
