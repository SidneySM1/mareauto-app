using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo <c>portfolio</c> (PLANO §4.1): a vitrine do tenant de demonstração.
///
/// <para>
/// SÓ NO DEMO, e isso é decisão de produto, não economia de código. Pela entidade, uma vitrine nasce
/// FORA DO AR (<c>IsPublished=false</c>) e sem preço (<c>ShowPrices=false</c>): publicar é decisão da
/// oficina, com o catálogo dela já revisado. Semear uma vitrine publicada em TODO provisionamento
/// colocaria no ar, no primeiro arranque, o texto padrão e os preços que ninguém conferiu — o
/// contrário do que os comentários de <see cref="PortfolioSettings"/> pedem.
/// </para>
///
/// <para>
/// A demonstração é o caso inverso: ela existe para ser aberta. Sem esta linha, quem sobe o sistema
/// clica no link da vitrine e recebe "página fora do ar", e conclui que o módulo não funciona.
/// </para>
///
/// <para>
/// IDEMPOTENTE (o hook roda a CADA arranque com <c>Seed:Demo=true</c>): se o tenant já tem uma
/// <see cref="PortfolioSettings"/>, sai sem tocar em nada — nem cria a segunda linha, nem
/// sobrescreve o texto, os destaques ou o slug que a oficina editou na tela.
/// </para>
/// </summary>
public static partial class SeedData
{
    /// <summary>Registrado em <c>AddPortfolio()</c>/<c>PortfolioModule</c>; guarda contra registro duplicado.</summary>
    private static bool _hooksPortfolioRegistrados;

    public static void RegistrarHooksPortfolio()
    {
        if (_hooksPortfolioRegistrados) return;
        _hooksPortfolioRegistrados = true;

        Demo.Add(SeedPortfolioDemoAsync);
    }

    /// <summary>Primeira linha da vitrine de demonstração.</summary>
    public const string PortfolioDemoHeadline = "Mecânica completa no Mucuripe, com orçamento no WhatsApp";

    /// <summary>Horário de funcionamento da vitrine de demonstração (texto livre, como na entidade).</summary>
    public const string PortfolioDemoHorario = "Seg a sex, 8h às 18h · Sáb, 8h às 12h";

    /// <summary>
    /// Três destaques — bem abaixo de <see cref="PortfolioSettings.MaximoDeDestaques"/>, porque
    /// destaque demais deixa de destacar. Cada um é uma promessa que a demo consegue sustentar nas
    /// outras telas: garantia é o módulo de garantias, scanner é o check-in, acompanhamento é a OS
    /// no WhatsApp.
    /// </summary>
    public static readonly string[] PortfolioDemoDestaques =
    [
        "Garantia de 90 dias no serviço",
        "Diagnóstico com scanner antes do orçamento",
        "Você acompanha a ordem de serviço pelo WhatsApp",
    ];

    public static async Task SeedPortfolioDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var jaTem = await db.PortfolioSettings.IgnoreQueryFilters()
            .AnyAsync(p => p.TenantId == tenantId, ct);
        if (jaTem) return;

        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null) return;

        // O slug da vitrine começa igual ao da oficina: é o endereço que o dono já conhece e o que
        // ele escreveria. Trocar depois é decisão dele (e quebra os links já enviados — ver a
        // entidade), então o padrão nunca é inventado aqui.
        var slug = string.IsNullOrWhiteSpace(tenant.Slug) ? Slugificar(tenant.NomeExibicao) : tenant.Slug;

        db.PortfolioSettings.Add(new PortfolioSettings
        {
            TenantId = tenantId,
            // Nulo de propósito: a oficina de demonstração tem um endereço só, e a entidade reserva
            // BranchId preenchido para o caso multifilial (TenantSettings.MultiBranchEnabled).
            BranchId = null,
            Slug = slug,
            // Publicada e com preço à mostra — ao contrário do padrão da entidade — porque é uma
            // DEMONSTRAÇÃO: a página precisa abrir e mostrar o catálogo inteiro, com valor.
            IsPublished = true,
            ShowPrices = true,
            Headline = PortfolioDemoHeadline,
            About =
                "A Maré Auto é uma oficina de bairro em Fortaleza que cuida de carro de passeio e " +
                "utilitário leve: revisão programada, freio, suspensão, ar-condicionado, alinhamento " +
                "e injeção eletrônica. Nada é trocado antes de você aprovar o orçamento, e cada " +
                "serviço sai com a garantia por escrito.",
            Hours = PortfolioDemoHorario,
            Highlights = [.. PortfolioDemoDestaques],
            // WhatsApp nulo de propósito: a vitrine cai no telefone da filial e, sem ele, no da
            // oficina (5585999990000 no demo) — é o caminho que a entidade descreve, e deixar o
            // campo vazio é o que exercita esse caminho na demonstração.
            WhatsappNumber = null,
            // Listas de EXCLUSÃO vazias: a vitrine do demo mostra o catálogo ativo inteiro, que é o
            // comportamento que a oficina herda sem configurar nada.
            CategoriesHidden = [],
            ServiceIdsHidden = [],
        });

        await db.SaveChangesAsync(ct);
    }
}
