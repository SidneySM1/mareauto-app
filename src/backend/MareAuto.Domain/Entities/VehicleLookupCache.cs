using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Resposta de uma consulta de placa, por tenant (DOMINIO §2.4; INTEGRACOES §3). Cache de 30 dias
/// porque os provedores são PAGOS por consulta. <see cref="RawJson"/> guarda a resposta CRUA e íntegra
/// (decisão PLANO §6.27) para reprocessar quando o provedor mudar o formato, sem pagar de novo.
/// </summary>
public class VehicleLookupCache : TenantEntity
{
    /// <summary>Placa normalizada (maiúscula, sem hífen).</summary>
    public string Plate { get; set; } = string.Empty;

    /// <summary><c>apiplacas</c> | <c>apibrasil</c>.</summary>
    public string Provider { get; set; } = string.Empty;

    /// <summary><c>VehicleLookupResult</c> serializado (o normalizado que a API devolve).</summary>
    public string ResultJson { get; set; } = "{}";

    /// <summary>Resposta crua do provedor, sem recorte.</summary>
    public string RawJson { get; set; } = "{}";

    public DateTime FetchedAt { get; set; } = DateTime.UtcNow;

    public DateTime ExpiresAt { get; set; } = DateTime.UtcNow.AddDays(30);

    public static readonly TimeSpan Validade = TimeSpan.FromDays(30);

    public bool Expirado(DateTime agora) => ExpiresAt <= agora;
}
