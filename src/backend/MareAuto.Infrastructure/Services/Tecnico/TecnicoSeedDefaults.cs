using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Tecnico;

/// <summary>
/// Semente de demonstração do acervo técnico.
///
/// <b>Só no tenant demo.</b> Uma oficina de verdade nasce com o acervo VAZIO, e isso está certo: o
/// valor do módulo é guardar o que ELA achou. Nascer com dez links de outra pessoa seria ruído que o
/// dono teria de limpar antes de começar a usar — e, pior, daria a impressão de que o sistema traz
/// manual de fábrica, que é exatamente o que ele não faz (APIS-EXTERNAS-VERIFICADAS §8).
///
/// No demo existe pelo motivo oposto: a gaveta "Manuais e diagramas" aberta vazia não demonstra
/// nada. As linhas abaixo são os quatro recortes que o módulo precisa MOSTRAR funcionando, e cada
/// uma existe para provar um caso da regra "campo nulo = serve para qualquer veículo":
/// <list type="number">
///   <item>torque de roda — nenhum campo preenchido: aparece para todo veículo da oficina;</item>
///   <item>procedimento da casa com marca e sem família: aparece para toda Volkswagen;</item>
///   <item>diagrama com marca, família e faixa de ano: aparece só no recorte;</item>
///   <item>link de moto por categoria: aparece em qualquer moto, de qualquer marca.</item>
/// </list>
///
/// As URLs apontam para BUSCA em buscador público (nunca para um PDF de terceiro): link de
/// demonstração que aponta para arquivo alheio apodrece em um mês e, pior, ensina o jeito errado de
/// usar o módulo justamente na tela que o dono vê primeiro.
///
/// IDEMPOTENTE: o hook <c>Demo</c> roda a cada arranque com <c>Seed:Demo=true</c>. Se o tenant já
/// tem algum <c>TechnicalLink</c>, sai sem tocar em nada.
/// </summary>
public static class TecnicoSeedDefaults
{
    private static bool _registrado;

    /// <summary>Chamado por <c>AddTecnico()</c>; guarda contra registro duplicado.</summary>
    public static void RegistrarHooks()
    {
        if (_registrado) return;
        _registrado = true;
        SeedData.Demo.Add(SemearDemoAsync);
    }

    private sealed record LinkDemo(
        string Titulo,
        string Url,
        TechnicalLinkKind Tipo,
        string? Marca = null,
        string? Familia = null,
        int? AnoDe = null,
        int? AnoAte = null,
        VehicleCategory? Categoria = null,
        string? Sistema = null,
        string? Observacao = null,
        int Usos = 0);

    /// <summary>
    /// Os links do demo. Os <c>Usos</c> são o que faz a ordem "mais usados primeiro" APARECER na
    /// primeira abertura da tela — com tudo em zero, a lista pareceria ordenada por data e a regra
    /// do módulo ficaria invisível na demonstração.
    /// </summary>
    private static readonly LinkDemo[] Links =
    [
        new("Tabela de torque de roda (todos)",
            "https://duckduckgo.com/?q=tabela+de+torque+roda+carro+kgfm",
            TechnicalLinkKind.Torque,
            Sistema: "chassi",
            Observacao: "Serve para qualquer veículo. Confira sempre o manual do fabricante quando houver.",
            Usos: 23),

        new("Diagrama elétrico Gol G5 2008–2013",
            "https://duckduckgo.com/?q=diagrama+esquema+el%C3%A9trico+Volkswagen+Gol+G5&iax=images&ia=images",
            TechnicalLinkKind.Diagrama,
            Marca: "Volkswagen",
            Familia: "Gol",
            AnoDe: 2008,
            AnoAte: 2013,
            Sistema: "elétrica",
            Observacao: "Chicote do painel na segunda página.",
            Usos: 14),

        new("Procedimento da casa: correia dentada EA111",
            "https://duckduckgo.com/?q=correia+dentada+EA111+1.0+procedimento+sincronismo",
            TechnicalLinkKind.ProcedimentoProprio,
            Marca: "Volkswagen",
            Sistema: "motor",
            Observacao: "Do jeito que a gente faz aqui: marcar polia antes de soltar o tensor.",
            Usos: 9),

        new("Manual de serviço Honda CG 160",
            "https://duckduckgo.com/?q=manual+de+servi%C3%A7o+Honda+CG+160",
            TechnicalLinkKind.Manual,
            Marca: "Honda",
            Familia: "CG 160",
            Categoria: VehicleCategory.Motorcycle,
            Usos: 7),

        new("Torque de moto: roda, coroa e cabeçote",
            "https://duckduckgo.com/?q=tabela+de+torque+moto+roda+coroa+cabe%C3%A7ote",
            TechnicalLinkKind.Torque,
            Categoria: VehicleCategory.Motorcycle,
            Observacao: "Vale para qualquer moto; o do modelo prevalece.",
            Usos: 5),

        new("Vista explodida de freio dianteiro",
            "https://duckduckgo.com/?q=cat%C3%A1logo+de+pe%C3%A7as+vista+explodida+freio+dianteiro&iax=images&ia=images",
            TechnicalLinkKind.VistaExplodida,
            Sistema: "freios",
            Usos: 3),
    ];

    public static async Task SemearDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var jaTem = await db.TechnicalLinks.IgnoreQueryFilters().AnyAsync(l => l.TenantId == tenantId, ct);
        if (jaTem) return;

        // `CreatedAt` à mão e decrescente: o relógio real estampa todas as linhas no mesmo instante
        // e o desempate por data da consulta ficaria indefinido (e a página 2 repetiria linha).
        var agora = DateTime.UtcNow;
        var passo = 0;

        foreach (var l in Links)
        {
            db.TechnicalLinks.Add(new TechnicalLink
            {
                TenantId = tenantId,
                Title = l.Titulo,
                Url = l.Url,
                Kind = l.Tipo,
                Brand = l.Marca,
                ModelFamily = l.Familia,
                YearFrom = l.AnoDe,
                YearTo = l.AnoAte,
                Category = l.Categoria,
                System = l.Sistema,
                Notes = l.Observacao,
                UsageCount = l.Usos,
                LastUsedAt = l.Usos > 0 ? agora.AddDays(-passo) : null,
                IsActive = true,
                CreatedAt = agora.AddMinutes(-passo++),
            });
        }

        await db.SaveChangesAsync(ct);
    }
}
