namespace MareAuto.Domain.Enums;

/// <summary>
/// Público do template (DOMINIO §7): o que o cliente lê é diferente do que a equipe lê — por isso a
/// chave única de <c>MessageTemplate</c> é (tenant, evento, canal, audiência).
/// </summary>
public enum Audience
{
    Customer,
    Team,
}
