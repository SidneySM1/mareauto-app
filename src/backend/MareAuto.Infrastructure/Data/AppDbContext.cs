using System.Reflection;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Events;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// Contexto único do Maré Auto (CONTEXTO §4.2). Este arquivo é da fundação e NÃO é editado por
/// módulo nenhum: cada módulo declara seus DbSets em <c>AppDbContext.&lt;Modulo&gt;.cs</c> (partial)
/// e sua configuração em <c>Configurations/&lt;Entidade&gt;Configuration.cs</c>.
///
/// O que acontece aqui, uma vez para todo mundo:
/// <list type="bullet">
/// <item>schema <c>auto</c>, extensões <c>pg_trgm</c> e <c>unaccent</c> (só no Npgsql);</item>
/// <item>filtro global <c>e.TenantId == tenant atual</c> em TODA entidade que herda <see cref="TenantEntity"/>
///   — as três exceções de DOMINIO §1 herdam <see cref="BaseEntity"/> e ficam de fora sozinhas;</item>
/// <item>anotações <c>jsonb</c>/<c>xmin</c> resolvidas conforme o provedor (ver <see cref="ConfiguracaoExtensions"/>);</item>
/// <item><see cref="PendingEvents"/> para o outbox de eventos de domínio (despachados pelo <c>UnitOfWork</c>);</item>
/// <item><c>UpdatedAt</c> e <c>TenantId</c> preenchidos no SaveChanges, com guarda contra escrita cruzada de tenant.</item>
/// </list>
/// </summary>
public partial class AppDbContext : DbContext
{
    private readonly ICurrentTenant? _currentTenant;

    public AppDbContext(DbContextOptions<AppDbContext> options, ICurrentTenant? currentTenant = null)
        : base(options)
    {
        _currentTenant = currentTenant;
    }

    /// <summary>
    /// Tenant que recorta as consultas. <c>null</c> = filtro desligado (rota anônima, worker antes de
    /// escolher o tenant, design-time). O EF avalia esta propriedade a cada consulta.
    /// </summary>
    public Guid? TenantIdAtual => _currentTenant?.TenantId;

    private bool FiltroAtivo => _currentTenant?.TenantId is not null;

    /// <summary>Eventos publicados pela mutação em curso; o <c>UnitOfWork.CommitAsync</c> despacha e limpa.</summary>
    public List<IDomainEvent> PendingEvents { get; } = new();

    public void AddEvent(IDomainEvent evento) => PendingEvents.Add(evento);

    /// <summary>
    /// O modelo depende do provedor (jsonb/xmin/text[] só no Npgsql), então a chave do cache de modelo
    /// inclui o provedor — testes em SQLite e a API em PostgreSQL podem coexistir no mesmo processo.
    /// </summary>
    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder) =>
        optionsBuilder.ReplaceService<IModelCacheKeyFactory, ModelCacheKeyPorProvedor>();

    private sealed class ModelCacheKeyPorProvedor : IModelCacheKeyFactory
    {
        public object Create(DbContext context, bool designTime) =>
            (context.GetType(), designTime, context.Database.ProviderName);
    }

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        var npgsql = Database.IsNpgsql();

        b.HasDefaultSchema("auto");
        if (npgsql)
        {
            b.HasPostgresExtension("pg_trgm");
            b.HasPostgresExtension("unaccent");
        }

        b.ApplyConfigurationsFromAssembly(typeof(AppDbContext).Assembly);

        var filtro = typeof(AppDbContext).GetMethod(nameof(AplicarFiltroDeTenant), BindingFlags.Instance | BindingFlags.NonPublic)!;
        var xmin = typeof(AppDbContext).GetMethod(nameof(AplicarXmin), BindingFlags.Static | BindingFlags.NonPublic)!;

        foreach (var et in b.Model.GetEntityTypes().ToList())
        {
            if (et.IsOwned()) continue;

            // Filtro global: só na raiz da hierarquia (derivadas herdam).
            if (typeof(TenantEntity).IsAssignableFrom(et.ClrType) && et.BaseType is null)
                filtro.MakeGenericMethod(et.ClrType).Invoke(this, [b]);

            // xmin: só PostgreSQL tem a coluna de sistema.
            if (et.FindAnnotation(ConfiguracaoExtensions.AnotacaoXmin) is not null && npgsql)
                xmin.MakeGenericMethod(et.ClrType).Invoke(null, [b]);

            foreach (var p in et.GetProperties())
            {
                // Colunas em snake_case (tenant_id, created_at…), salvo HasColumnName explícito.
                if (p.FindAnnotation(RelationalAnnotationNames.ColumnName) is null)
                    p.SetColumnName(SnakeCase(p.Name));

                if (p.FindAnnotation(ConfiguracaoExtensions.AnotacaoJsonb) is not null && npgsql)
                    p.SetColumnType("jsonb");

                // string[] é nativo no PostgreSQL (text[]); em outros provedores guarda como JSON.
                if (p.ClrType == typeof(string[]) && !npgsql)
                {
                    p.SetValueConverter(ConversorDeArray);
                    p.SetValueComparer(ComparadorDeArray);
                }
            }
        }
    }

    /// <summary><c>TenantId</c> → <c>tenant_id</c>; <c>LogoUrl</c> → <c>logo_url</c>; <c>xmin</c> → <c>xmin</c>.</summary>
    public static string SnakeCase(string nome)
    {
        if (string.IsNullOrEmpty(nome)) return nome;
        var sb = new System.Text.StringBuilder(nome.Length + 8);
        for (var i = 0; i < nome.Length; i++)
        {
            var c = nome[i];
            if (char.IsUpper(c))
            {
                var anteriorMinusculaOuDigito = i > 0 && (char.IsLower(nome[i - 1]) || char.IsDigit(nome[i - 1]));
                var proximaMinuscula = i + 1 < nome.Length && char.IsLower(nome[i + 1]);
                if (i > 0 && (anteriorMinusculaOuDigito || (proximaMinuscula && nome[i - 1] != '_')))
                    sb.Append('_');
                sb.Append(char.ToLowerInvariant(c));
            }
            else sb.Append(c);
        }
        return sb.ToString();
    }

    private void AplicarFiltroDeTenant<TEntity>(ModelBuilder b) where TEntity : TenantEntity =>
        b.Entity<TEntity>().HasQueryFilter(e => !FiltroAtivo || e.TenantId == TenantIdAtual);

    /// <summary>
    /// Npgsql 10 não tem mais <c>UseXminAsConcurrencyToken()</c>: a convenção do provedor mapeia para a
    /// coluna de sistema <c>xmin</c> toda propriedade <c>uint</c> marcada como row version. Lê-se com
    /// <c>ctx.Entry(e).Property&lt;uint&gt;("xmin").CurrentValue</c> (é o <c>rowVersion</c> da API §0).
    /// </summary>
    private static void AplicarXmin<TEntity>(ModelBuilder b) where TEntity : class =>
        b.Entity<TEntity>().Property<uint>("xmin").IsRowVersion();

    private static readonly ValueConverter<string[]?, string?> ConversorDeArray = new(
        v => v == null ? null : JsonSerializer.Serialize(v, (JsonSerializerOptions?)null),
        v => v == null ? null : JsonSerializer.Deserialize<string[]>(v, (JsonSerializerOptions?)null));

    private static readonly ValueComparer<string[]?> ComparadorDeArray = new(
        (a, c) => (a == null && c == null) || (a != null && c != null && a.SequenceEqual(c)),
        v => v == null ? 0 : v.Aggregate(0, (h, s) => HashCode.Combine(h, s.GetHashCode())),
        v => v == null ? null : v.ToArray());

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        PrepararEntradas();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        PrepararEntradas();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    /// <summary>
    /// UpdatedAt nas modificadas; TenantId nas novas <see cref="TenantEntity"/> quando vier vazio.
    /// Uma nova entidade com TenantId diferente do tenant atual é bug de código — lança em vez de gravar.
    /// </summary>
    private void PrepararEntradas()
    {
        var agora = DateTime.UtcNow;
        var tenantAtual = TenantIdAtual;

        foreach (var entry in ChangeTracker.Entries())
        {
            if (entry.State == EntityState.Modified && entry.Entity is BaseEntity be)
                be.UpdatedAt = agora;

            if (entry.State == EntityState.Added && entry.Entity is TenantEntity te)
            {
                if (te.TenantId == Guid.Empty)
                {
                    te.TenantId = tenantAtual ?? throw new InvalidOperationException(
                        $"{entry.Metadata.ClrType.Name} sem TenantId e sem tenant atual. Preencha TenantId na mão (worker/rota pública).");
                }
                else if (tenantAtual is not null && te.TenantId != tenantAtual)
                {
                    throw new InvalidOperationException(
                        $"Tentativa de gravar {entry.Metadata.ClrType.Name} do tenant {te.TenantId} dentro do tenant {tenantAtual}.");
                }
            }
        }
    }
}
