using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace MareAuto.Infrastructure.Data.Configurations.Tecnico;

/// <summary>
/// <c>technical_links</c> — o acervo de links da oficina (API §26).
///
/// Sem FK nenhuma para fora (PLANO §3): não há <c>vehicle_id</c> aqui, porque um link do acervo não
/// pertence a um veículo — ele SERVE para um recorte (marca, família, faixa de ano, categoria,
/// sistema), e é essa generalidade que faz dez linhas atenderem trezentos carros.
/// <see cref="TechnicalLink.CreatedByUserId"/> é Guid solto; o integrador acrescenta a FK para
/// <c>app_users</c> na migration única se quiser.
///
/// <b>Nenhum índice único.</b> A mesma URL salva duas vezes com recortes diferentes é caso legítimo
/// ("vale para o 1.0 8v" e "vale para o 1.6"), e um único em <c>(tenant_id, url)</c> transformaria
/// isso em erro de servidor na cara de quem está salvando. Duplicata de verdade (mesma URL, mesmo
/// recorte) é avisada pelo serviço ANTES de gravar, com o link existente em mãos.
///
/// Os índices são os dois <c>ORDER BY</c>/<c>WHERE</c> que de fato rodam:
/// <list type="number">
///   <item><c>(tenant_id, is_active, usage_count desc, created_at desc)</c> — a consulta da gaveta,
///   que é "o que serve para este carro, mais usado primeiro". O recorte por marca/família é feito
///   em cima disso; a tabela de uma oficina tem dezenas de linhas, não milhões, e índice composto
///   por marca só acrescentaria escrita;</item>
///   <item><c>(tenant_id, brand, model_family)</c> — a tela de gestão filtrando por marca.</item>
/// </list>
///
/// Índice PARCIAL (<c>HasFilter</c>) seria o natural para <c>is_active</c>. Aqui ficou o comum com a
/// coluna dentro porque as notas do integrador afirmavam que o SQLite dos testes não aceita
/// <c>HasFilter</c> — **afirmação falsa, corrigida em 07/12/2026**: o SQLite tem índice parcial desde
/// a 3.8.0 e a própria base já usa em `CustomerConfiguration` e `NotificationConfiguration`, sem
/// guarda de provedor. O índice comum está correto (a coluna de recorte é a primeira útil); trocar
/// por parcial é melhoria de tamanho, não conserto.
/// </summary>
public sealed class TechnicalLinkConfiguration : IEntityTypeConfiguration<TechnicalLink>
{
    public void Configure(EntityTypeBuilder<TechnicalLink> b)
    {
        b.ToTable("technical_links");
        b.HasKey(l => l.Id);

        b.Property(l => l.Title).HasMaxLength(TechnicalLink.TamanhoMaximoDoTitulo).IsRequired();
        b.Property(l => l.Url).HasMaxLength(TechnicalLink.TamanhoMaximoDaUrl).IsRequired();

        // Enum como string, nunca int (CONTEXTO §4.2). A coluna guarda o nome C#
        // ("VistaExplodida"); o snake_case do contrato (API §26) é da borda HTTP.
        b.Property(l => l.Kind).HasConversion<string>().HasMaxLength(24).IsRequired();
        b.Property(l => l.Category).HasConversion<string>().HasMaxLength(16);

        b.Property(l => l.Brand).HasMaxLength(TechnicalLink.TamanhoMaximoDaMarca);
        b.Property(l => l.ModelFamily).HasMaxLength(TechnicalLink.TamanhoMaximoDaFamilia);
        b.Property(l => l.System).HasMaxLength(TechnicalLink.TamanhoMaximoDoSistema);
        b.Property(l => l.Notes).HasMaxLength(TechnicalLink.TamanhoMaximoDaObservacao);

        // Sem `HasDefaultValue(true)` em `IsActive` de propósito: com default de banco, o EF entende
        // o default do CLR (`false`) como "não informado" e manda o default — ou seja, gravar um link
        // inativo passaria a ser impossível, em silêncio. O padrão está na entidade.

        b.HasIndex(l => new { l.TenantId, l.IsActive, l.UsageCount, l.CreatedAt })
            .HasDatabaseName("ix_technical_links_tenant_uso");

        b.HasIndex(l => new { l.TenantId, l.Brand, l.ModelFamily })
            .HasDatabaseName("ix_technical_links_tenant_marca");
    }
}
