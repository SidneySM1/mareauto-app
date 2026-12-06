using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// Marcas que as <c>Configuration</c>s usam sem saber o provedor. O <see cref="AppDbContext"/>
/// resolve as anotações no <c>OnModelCreating</c>: <c>jsonb</c> e <c>xmin</c> só quando o banco é
/// Npgsql (nos testes em SQLite ficam como texto / sem token), <c>string[]</c> vira JSON fora do Npgsql.
/// </summary>
public static class ConfiguracaoExtensions
{
    public const string AnotacaoJsonb = "MareAuto:Jsonb";
    public const string AnotacaoXmin = "MareAuto:Xmin";

    /// <summary>Coluna <c>jsonb</c> no PostgreSQL; texto comum em outros provedores.</summary>
    public static PropertyBuilder<TProp> ComoJsonb<TProp>(this PropertyBuilder<TProp> builder) =>
        builder.HasAnnotation(AnotacaoJsonb, true);

    /// <summary>
    /// Usa a coluna de sistema <c>xmin</c> como token de concorrência (DOMINIO §1; FUN-12). Prefira este
    /// helper ao <c>UseXminAsConcurrencyToken()</c> direto do Npgsql: ele só é aplicado quando o
    /// provedor é PostgreSQL, então os testes em SQLite continuam funcionando.
    /// </summary>
    public static EntityTypeBuilder<TEntity> ComXmin<TEntity>(this EntityTypeBuilder<TEntity> builder)
        where TEntity : class =>
        builder.HasAnnotation(AnotacaoXmin, true);
}
