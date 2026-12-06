using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Roteamento de UM evento no tenant (DOMINIO §2.14; MSG-02). Semeada com o catálogo de
/// NOTIFICACOES §3 (58 regras) e EDITÁVEL pela oficina em Mensagens › Regras: ela liga/desliga,
/// escolhe canais, papéis, janela e dedupe sem ninguém mexer em código.
///
/// Canais e papéis são <c>string[]</c> (coluna <c>text[]</c> no PostgreSQL, JSON nos testes em SQLite —
/// o <c>AppDbContext</c> da fundação só sabe converter <c>string[]</c>) com acesso tipado pelas
/// propriedades <see cref="Canais"/>/<see cref="Papeis"/>. Nenhuma consulta filtra por canal em SQL:
/// a regra é carregada pelo <c>EventKey</c> e filtrada em memória.
/// </summary>
public class NotificationRule : TenantEntity
{
    /// <summary>Chave <c>entidade.acao</c> em inglês (ex.: <c>service_order.ready</c>). <c>UX(TenantId, EventKey)</c>.</summary>
    public string EventKey { get; set; } = string.Empty;

    public bool Enabled { get; set; } = true;

    /// <summary>Nomes de <see cref="NotificationChannel"/>. Vazio = nada sai (equivale a desligado).</summary>
    public string[] Channels { get; set; } = [];

    /// <summary>Nomes de <see cref="UserRole"/> que recebem in-app / WhatsApp de equipe.</summary>
    public string[] Roles { get; set; } = [];

    /// <summary>
    /// Entram SÓ quando nenhum usuário ativo de <see cref="Roles"/> existe no tenant
    /// (ex.: <c>Roles=[Stock]</c>, <c>FallbackRoles=[Receptionist]</c> em oficina sem estoquista).
    /// </summary>
    public string[]? FallbackRoles { get; set; }

    /// <summary>JID do grupo da oficina; nulo = grupo padrão configurado em Integrações.</summary>
    public string? GroupJid { get; set; }

    public WindowKind WindowKind { get; set; } = WindowKind.None;

    /// <summary><c>null</c> = 1× por entidade (janela infinita); <c>0</c> = sem dedupe (MSG-05).</summary>
    public int? DedupeWindowMinutes { get; set; }

    /// <summary>Coalescência por OS em minutos; <c>0</c> = não coalesce.</summary>
    public int CoalesceMinutes { get; set; }

    /// <summary>Marketing exige opt-in, conta no teto semanal e carrega <c>{{link.optout}}</c>.</summary>
    public bool IsMarketing { get; set; }

    public NotificationSeverity Severity { get; set; } = NotificationSeverity.Info;

    /// <summary>Nunca foi editada pela oficina — o seed atualiza o padrão sem pisar em ajuste humano.</summary>
    public bool IsSystemDefault { get; set; } = true;

    // ── Acesso tipado ──

    public IReadOnlyList<NotificationChannel> Canais => Converter<NotificationChannel>(Channels);

    public IReadOnlyList<UserRole> Papeis => Converter<UserRole>(Roles);

    public IReadOnlyList<UserRole> PapeisFallback => Converter<UserRole>(FallbackRoles);

    public bool TemCanal(NotificationChannel canal) =>
        Array.IndexOf(Channels, canal.ToString()) >= 0;

    public void DefinirCanais(IEnumerable<NotificationChannel> canais) =>
        Channels = canais.Distinct().Select(c => c.ToString()).ToArray();

    public void DefinirPapeis(IEnumerable<UserRole> papeis) =>
        Roles = papeis.Distinct().Select(p => p.ToString()).ToArray();

    public void DefinirPapeisFallback(IEnumerable<UserRole>? papeis)
    {
        var lista = papeis?.Distinct().Select(p => p.ToString()).ToArray();
        FallbackRoles = lista is { Length: > 0 } ? lista : null;
    }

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
