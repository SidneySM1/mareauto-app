using System.Text.Json;
using MareAuto.Infrastructure.Services.Team;

namespace MareAuto.API.Endpoints.Equipe;

// DTOs de /api/equipe (API §2). JSON camelCase e enums como string (FundacaoModule).

/// <summary>Linha da lista de equipe (TELAS §3.25) e corpo do detalhe.</summary>
public sealed record MembroDto(
    Guid Id,
    string Nome,
    string Email,
    string Papel,
    string PapelRotulo,
    MembroStatus Status,
    string StatusRotulo,
    bool Ativo,
    string? Telefone,
    string? TelefoneFormatado,
    string? AvatarUrl,
    string? Cor,
    string[] Especialidades,
    /// <summary>Dono ou Gerente que também põe a mão no carro (AppUser.AtendeNoPatio).</summary>
    bool AtendeNoPatio,
    /// <summary>
    /// Salário ou pró-labore mensal (FIN-05). DADO SENSÍVEL: vem nulo para quem NÃO tem
    /// <c>financeiro.ver</c>, e nulo aqui significa "não dá para saber", não "não tem".
    /// </summary>
    decimal? SalarioMensal,
    /// <summary>Dia do mês do pagamento (1–31). Mesma regra de visibilidade do salário.</summary>
    int? DiaDoPagamento,
    /// <summary>Já existe conta fixa do salário desta pessoa, ativa ou pausada.</summary>
    bool TemContaFixaDeSalario,
    /// <summary>
    /// O papel como a EQUIPE lê: "Dono · Mecânico" quando o marcador está ligado, só "Dono"
    /// quando não. O cliente nunca vê nenhum dos dois — nenhuma tela ou mensagem pública
    /// expõe cargo (<c>CargoVisivelAoClienteTests</c>).
    /// </summary>
    string PapelRotuloCompleto,
    decimal? ComissaoPercentual,
    bool NotificarPorWhatsApp,
    Guid? FilialId,
    string? Filial,
    // UltimoAcesso = AppUser.LastLoginAt (API §2 "último acesso"); nulo para quem nunca entrou.
    DateTime? UltimoAcesso,
    DateTime? ConviteExpiraEm,
    DateTime CriadoEm);

public sealed record ConvidarRequest(string? Nome, string? Email, string? Telefone, string? Papel);

/// <summary>Resposta do convite e do reenvio: o link aparece na tela para copiar/enviar (EQP-02, sem SMTP).</summary>
public sealed record ConviteCriadoResponse(Guid UsuarioId, string ConviteUrl, DateTime ExpiraEm, MembroDto Membro);

/// <summary>
/// <c>PUT /api/equipe/{id}</c>: campos ausentes (<c>null</c>) ficam como estão, menos
/// <see cref="Especialidades"/> com array vazio, que limpa a lista.
/// </summary>
public sealed record AtualizarMembroRequest(
    string? Nome,
    string? Papel,
    string? Telefone,
    string[]? Especialidades,
    decimal? ComissaoPercentual,
    string? Cor,
    Guid? FilialId,
    bool? NotificarPorWhatsApp,
    /// <summary>Só aceito para Dono e Gerente; nos outros papéis o servidor recusa.</summary>
    bool? AtendeNoPatio,
    /// <summary>Salário mensal (FIN-05). Exige <c>financeiro.pagar</c>; 0 limpa o campo.</summary>
    decimal? SalarioMensal = null,
    /// <summary>Dia do pagamento, 1–31. Exige <c>financeiro.pagar</c>.</summary>
    int? DiaDoPagamento = null);

/// <summary>
/// O que a conta fixa do salário recebe quando é gerada da ficha da pessoa. Tudo opcional: sem
/// nada, usa o salário e o dia já gravados.
/// </summary>
public sealed record ContaFixaDeSalarioRequest(decimal? Valor = null, int? DiaDoPagamento = null);

public sealed record AtivoRequest(bool Ativo);

/// <summary>Preferências de interface do próprio usuário (<c>AppUser.PreferencesJson</c>).</summary>
public sealed record PreferenciasDto(string? Tema, string? Densidade)
{
    public static readonly string[] TemasValidos = ["light", "dark", "system"];
    public static readonly string[] DensidadesValidas = ["confortavel", "compacta"];
}

public sealed record PerfilResponse(
    Guid Id,
    string Nome,
    string Email,
    string Papel,
    string PapelRotulo,
    string? Telefone,
    string? TelefoneFormatado,
    string? AvatarUrl,
    string? Cor,
    string[] Especialidades,
    bool NotificarPorWhatsApp,
    PreferenciasDto Preferencias,
    Guid? FilialId,
    string? Filial,
    DateTime? UltimoAcesso);

/// <summary>
/// <c>PUT /api/equipe/perfil</c>: nome, telefone, foto (chave devolvida por <c>POST /api/arquivos</c>),
/// tema/densidade e aviso por WhatsApp. Papel e e-mail NÃO entram aqui (são de <c>equipe.editar</c>).
/// </summary>
public sealed record AtualizarPerfilRequest(
    string? Nome,
    string? Telefone,
    string? AvatarUrl,
    bool? NotificarPorWhatsApp,
    PreferenciasDto? Preferencias);

public sealed record TrocarSenhaPerfilRequest(string? SenhaAtual, string? NovaSenha);

/// <summary>
/// <c>POST /api/equipe/{id}/reatribuir-os</c> (EQP-04, P1). O contrato fica declarado aqui porque a
/// tela é da equipe, mas a EXECUÇÃO é do módulo <c>execucao</c>/<c>os</c> (mexe em <c>ServiceOrder</c>).
/// </summary>
public sealed record ReatribuirOsRequest(Guid ParaUsuarioId, DateOnly? Data);

internal static class PreferenciasJson
{
    private static readonly JsonSerializerOptions Opcoes = new() { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    /// <summary>Lê o jsonb do usuário; conteúdo inválido vira preferências vazias (nunca derruba a tela).</summary>
    public static PreferenciasDto Ler(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return new PreferenciasDto(null, null);
        try
        {
            return JsonSerializer.Deserialize<PreferenciasDto>(json, Opcoes) ?? new PreferenciasDto(null, null);
        }
        catch (JsonException)
        {
            return new PreferenciasDto(null, null);
        }
    }

    public static string Gravar(PreferenciasDto p) => JsonSerializer.Serialize(p, Opcoes);
}
