namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Cifra segredos gravados no banco (<c>IntegrationSetting.SecretsEncrypted</c>). Chave derivada
/// de <c>Encryption:Key</c> (≥ 32 chars; arranque falha sem ela), rotação por <c>Encryption:PreviousKey</c>.
/// Implementação: <c>Services.Security.EncryptionService</c> (AES-GCM, nonce por valor).
/// </summary>
public interface IEncryptionService
{
    string Encrypt(string plainText);
    string Decrypt(string cipherText);

    /// <summary>Falso quando o texto não foi cifrado por este serviço ou a chave não bate.</summary>
    bool TryDecrypt(string cipherText, out string plainText);
}
