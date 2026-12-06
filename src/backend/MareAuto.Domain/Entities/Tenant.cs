using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Oficina (DOMINIO §2.1). Herda só <see cref="BaseEntity"/>: é a raiz do tenant e fica fora do
/// filtro global (exceção nominal de DOMINIO §1).
/// </summary>
public class Tenant : BaseEntity
{
    /// <summary>Razão social ou nome da oficina.</summary>
    public string Name { get; set; } = string.Empty;
    /// <summary>Nome fantasia (usado em <c>{{oficina.nome}}</c> quando houver).</summary>
    public string? TradeName { get; set; }
    /// <summary>CNPJ só dígitos.</summary>
    public string? Document { get; set; }
    /// <summary>E.164 sem <c>+</c> — WhatsApp da oficina para <c>wa.me</c>.</summary>
    public string? Phone { get; set; }
    public string? Email { get; set; }
    public string? Street { get; set; }
    public string? Number { get; set; }
    public string? Complement { get; set; }
    public string? District { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? ZipCode { get; set; }
    public string? LogoUrl { get; set; }
    /// <summary>IANA; padrão <c>America/Sao_Paulo</c> (FUN-07).</summary>
    public string Timezone { get; set; } = FusoPadrao;
    /// <summary>Único; usado no <c>tenantKey</c> do webhook da uazapi.</summary>
    public string Slug { get; set; } = string.Empty;
    public bool IsActive { get; set; } = true;
    /// <summary>Rotaciona o <c>tenantKey</c> do webhook (API §15.4). Padrão 1.</summary>
    public int PublicTokenVersion { get; set; } = 1;

    public TenantSettings? Settings { get; set; }

    public const string FusoPadrao = "America/Sao_Paulo";

    /// <summary>Nome exibido ao cliente: fantasia quando houver, senão a razão social.</summary>
    public string NomeExibicao => string.IsNullOrWhiteSpace(TradeName) ? Name : TradeName;
}
