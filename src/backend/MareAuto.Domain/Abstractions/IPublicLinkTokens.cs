namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Tokens de link público assinados, não persistidos (FUN-11; PLANO §6 item 8):
/// <c>base64url(id(16 bytes) ‖ HMAC-SHA256(chave, "escopo‖id‖versão")[0..16])</c>.
/// Validação: lê o id do token, carrega a entidade, confere com a <c>PublicTokenVersion</c> atual.
/// Rotacionar = incrementar a versão. Escopos: <c>os</c>, <c>survey</c>, <c>optout</c>.
/// </summary>
public interface IPublicLinkTokens
{
    string Create(string scope, Guid id, int version);

    /// <summary>Extrai o id sem validar a assinatura (para buscar a entidade e sua versão).</summary>
    bool TryReadId(string? token, out Guid id);

    /// <summary>Confere a assinatura para o escopo e a versão atual da entidade cujo id está no token.</summary>
    bool Validate(string? token, string scope, int currentVersion);
}

/// <summary>Escopos de link público (FUN-11).</summary>
public static class PublicLinkScopes
{
    public const string ServiceOrder = "os";
    public const string Survey = "survey";
    public const string OptOut = "optout";
}
