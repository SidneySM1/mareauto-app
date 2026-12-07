using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Niveis;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.NiveisEquipe;

/// <summary>
/// A escada da equipe que a oficina ENCONTRA pronta, e a mesma rotina do botão "Restaurar padrão"
/// das Configurações — como o catálogo, os checklists e a agenda fazem (o seed e o restaurar nunca
/// podem divergir, senão a oficina que apagou um degrau não consegue trazê-lo de volta).
///
/// <para>
/// <b>Os requisitos padrão são conservadores de propósito.</b> Um número alto demais faz a oficina
/// inteira nascer no degrau 1 e o recurso parecer quebrado; baixo demais promove todo mundo na
/// primeira semana e o nível perde sentido. Os valores abaixo saem das métricas de NIVEIS §3.2 numa
/// janela de 90 dias, e a oficina muda tudo: nome, cor, quantidade de degraus e cada número.
/// </para>
///
/// <para>
/// <b>Nenhum degrau padrão concede comissão.</b> Comissão depende do módulo financeiro e é dinheiro
/// — nasce em branco para o dono preencher de olhos abertos. O que os padrões concedem é AUTONOMIA
/// (limite de desconto, "Pronto" sem conferência) e preferência na sugestão de atribuição, que é o
/// que a pessoa percebe no dia a dia e não mexe no bolso de ninguém sem decisão.
/// </para>
/// </summary>
public static class NiveisEquipeSeedDefaults
{
    public const string NomeAuxiliar = "Auxiliar";
    public const string NomeMecanico = "Mecânico";
    public const string NomeMecanicoII = "Mecânico II";
    public const string NomeEspecialista = "Especialista";

    /// <summary>Um degrau padrão, pronto para virar <see cref="TeamLevel"/>.</summary>
    /// <param name="Requisitos">JSON do <c>RegrasDeNivel</c>; <c>null</c> no degrau base.</param>
    public sealed record NivelPadrao(string Nome, int Ordem, string Cor, string? Requisitos, EfeitosDoNivel Efeitos);

    /// <summary>
    /// Os quatro degraus padrão. O de ordem 1 é a base: sem requisito, é onde todo mundo começa e de
    /// onde ninguém é removido pelo cálculo.
    /// </summary>
    public static readonly IReadOnlyList<NivelPadrao> Niveis =
    [
        new(NomeAuxiliar, 1, "#667085", null,
            new EfeitosDoNivel(ComissaoPercentual: null, LimiteDeDesconto: 0m,
                PodeMarcarProntoSemConferencia: false, PesoNaAtribuicao: 0)),

        // Mecânico: já entrega sozinho e não deixa checklist pela metade.
        new(NomeMecanico, 2, "#175cd3",
            """
            {"modo":"e","condicoes":[
              {"campo":"ordensConcluidas","op":">=","valor":15},
              {"campo":"checklistsCompletos","op":">=","valor":80},
              {"campo":"retornoGarantia","op":"<=","valor":5}
            ]}
            """,
            new EfeitosDoNivel(null, LimiteDeDesconto: 5m,
                PodeMarcarProntoSemConferencia: false, PesoNaAtribuicao: 10)),

        // Mecânico II: além do volume, o serviço VOLTA pouco e o cliente percebe. A aderência entra
        // como FAIXA (duas condições, piso e teto) — é assim que "faixa saudável" se escreve numa
        // regra, e é o que impede o requisito de premiar quem corre.
        new(NomeMecanicoII, 3, "#0e7490",
            """
            {"modo":"e","condicoes":[
              {"campo":"ordensConcluidas","op":">=","valor":30},
              {"campo":"retornoGarantia","op":"<=","valor":3},
              {"campo":"aderenciaTempoPadrao","op":">=","valor":85},
              {"campo":"aderenciaTempoPadrao","op":"<=","valor":115},
              {"campo":"npsMedio","op":">=","valor":9}
            ]}
            """,
            new EfeitosDoNivel(null, LimiteDeDesconto: 10m,
                PodeMarcarProntoSemConferencia: true, PesoNaAtribuicao: 20)),

        // Especialista: o serviço difícil cai aqui, então o peso na atribuição é o maior.
        new(NomeEspecialista, 4, "#b54708",
            """
            {"modo":"e","condicoes":[
              {"campo":"ordensConcluidas","op":">=","valor":45},
              {"campo":"retornoGarantia","op":"<=","valor":2},
              {"campo":"aderenciaTempoPadrao","op":">=","valor":90},
              {"campo":"aderenciaTempoPadrao","op":"<=","valor":110},
              {"campo":"npsMedio","op":">=","valor":9},
              {"campo":"prazoCumprido","op":">=","valor":90}
            ]}
            """,
            new EfeitosDoNivel(null, LimiteDeDesconto: 15m,
                PodeMarcarProntoSemConferencia: true, PesoNaAtribuicao: 30)),
    ];

    /// <summary>
    /// Garante os degraus padrão da oficina. Idempotente e CONSERVADOR: compara pelo nome e só
    /// ACRESCENTA o que falta — nunca sobrescreve requisito, cor ou efeito que a oficina editou.
    /// É o que o hook de seed por tenant chama a cada arranque e o que o botão "Restaurar padrão"
    /// chama quando alguém apagou um degrau.
    ///
    /// <para>
    /// Não chama <c>SaveChanges</c>: quem chama decide quando gravar (o hook de seed grava, o
    /// endpoint grava junto com o <c>ActivityLog</c>). Devolve quantos degraus criou.
    /// </para>
    /// </summary>
    public static async Task<int> GarantirPadroesAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var existentes = await db.TeamLevels.IgnoreQueryFilters().AsNoTracking()
            .Where(n => n.TenantId == tenantId)
            .Select(n => n.Name)
            .ToListAsync(ct);

        var jaTem = new HashSet<string>(existentes, StringComparer.OrdinalIgnoreCase);

        var criados = 0;
        foreach (var padrao in Niveis)
        {
            if (jaTem.Contains(padrao.Nome)) continue;

            db.TeamLevels.Add(new TeamLevel
            {
                TenantId = tenantId,
                Name = padrao.Nome,
                Order = padrao.Ordem,
                Color = padrao.Cor,
                // Passa pelo `RegrasDeNivel` na ida e na volta: normaliza o JSON escrito à mão aqui
                // e, se um dia um requisito padrão nascer torto, o degrau vem sem regra (ou seja,
                // não promove ninguém) em vez de gravar texto que o avaliador não entende.
                RequirementsJson = padrao.Requisitos is null
                    ? null
                    : RegrasDeNivel.Gravar(RegrasDeNivel.Ler(padrao.Requisitos)),
                EffectsJson = EfeitosDoNivel.Gravar(padrao.Efeitos),
                IsActive = true,
            });
            criados++;
        }

        return criados;
    }
}
