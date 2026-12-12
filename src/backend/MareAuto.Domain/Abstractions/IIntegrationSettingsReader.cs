using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Leitura tipada de <c>IntegrationSetting</c> por tenant e provider (INTEGRACOES §0): decifra os
/// segredos só dentro de Infrastructure, cache em memória 60 s invalidado no <c>PUT</c>.
/// <typeparamref name="TConfig"/> e <typeparamref name="TSecrets"/> são as classes de cada provedor
/// (ex.: <c>UazapiConfig</c>/<c>UazapiSecrets</c>) desserializadas de <c>ConfigJson</c> e <c>SecretsEncrypted</c>.
/// Implementação no módulo <c>integracoes</c>.
/// </summary>
public interface IIntegrationSettingsReader
{
    /// <summary><c>null</c> quando o tenant não tem linha para o provider.</summary>
    Task<IntegrationSnapshot<TConfig, TSecrets>?> GetAsync<TConfig, TSecrets>(
        Guid tenantId, string provider, CancellationToken ct)
        where TConfig : class, new()
        where TSecrets : class, new();

    /// <summary>
    /// Há linha habilitada com os campos obrigatórios do provider. Síncrono para servir os
    /// <c>IsConfigured(tenantId)</c> dos clientes (IA.md §0); a implementação usa o cache de 60 s.
    /// </summary>
    bool IsConfigured(Guid tenantId, string provider);

    /// <summary>Invalida o cache do par (tenant, provider) — chamado pelo <c>PUT /api/integracoes/{provider}</c>.</summary>
    void Invalidate(Guid tenantId, string provider);
}

/// <summary>Fotografia da configuração: flags, config não secreta, segredos decifrados e saúde.</summary>
public sealed record IntegrationSnapshot<TConfig, TSecrets>(
    bool Enabled,
    TConfig Config,
    TSecrets Secrets,
    IntegrationStatus Status,
    string? StatusDetail,
    DateTime? UnavailableUntil)
    where TConfig : class
    where TSecrets : class;

/// <summary>Nomes dos 11 providers (INTEGRACOES §0), para ninguém digitar a string solta.</summary>
public static class IntegrationProviders
{
    public const string Uazapi = "uazapi";

    /// <summary>
    /// WhatsApp Cloud API oficial da Meta. CONVIVE com a uazapi, não a substitui: a Cloud API
    /// não envia para GRUPO, então o canal de grupo e o de equipe continuam na uazapi de
    /// qualquer jeito. O que migra é a mensagem para o CLIENTE.
    ///
    /// A diferença que manda no desenho: na uazapi (sessão) qualquer texto vai a qualquer hora;
    /// na Meta, toda mensagem que a oficina INICIA precisa de um template aprovado. Os 27
    /// eventos de cliente são todos proativos, logo todos passam por template.
    /// </summary>
    public const string Meta = "meta";
    public const string KyLlm = "kyllm";
    public const string Plate = "plate";
    public const string Fipe = "fipe";
    public const string Images = "images";
    public const string Pix = "pix";
    public const string Storage = "storage";
    public const string Email = "email";
    public const string Fiscal = "fiscal";
    public const string Webhooks = "webhooks";
    public const string WebPush = "webpush";

    public static readonly IReadOnlyList<string> Todos =
        [Uazapi, Meta, KyLlm, Plate, Fipe, Images, Pix, Storage, Email, Fiscal, Webhooks, WebPush];
}
