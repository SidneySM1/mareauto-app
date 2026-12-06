using MareAuto.Infrastructure.Services.Team;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo <c>equipe</c> (CONTEXTO §6). <c>Rotulos.Papel</c> já é da fundação; aqui
/// entra só o que é do módulo: o estado do membro na lista (TELAS §3.25) e as preferências do perfil.
/// Espelhado em <c>src/lib/labels/equipe.ts</c>.
/// </summary>
public static partial class Rotulos
{
    public static string StatusMembro(MembroStatus status) => status switch
    {
        MembroStatus.Ativo => "Ativo",
        MembroStatus.Inativo => "Inativo",
        MembroStatus.ConvitePendente => "Convite pendente",
        MembroStatus.ConviteVencido => "Convite vencido",
        _ => status.ToString(),
    };

    /// <summary>Tema da interface (<c>AppUser.PreferencesJson.tema</c>).</summary>
    public static string Tema(string? tema) => tema switch
    {
        "light" => "Claro",
        "dark" => "Escuro",
        "system" => "Do sistema",
        _ => "Do sistema",
    };

    /// <summary>Densidade da interface (<c>AppUser.PreferencesJson.densidade</c>).</summary>
    public static string Densidade(string? densidade) => densidade switch
    {
        "compacta" => "Compacta",
        _ => "Confortável",
    };
}
