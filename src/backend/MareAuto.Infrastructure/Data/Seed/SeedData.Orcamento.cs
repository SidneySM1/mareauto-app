using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Quotes;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo <c>orcamento</c> (PLANO §4.1): dá ORÇAMENTO às OS que o seed do módulo <c>os</c>
/// criou. Sem isto a oficina de demonstração abre com 90 OS entregues e nenhuma linha de serviço —
/// a aba Orçamento, o relatório de ticket médio, a margem de terceiros e o link público de aprovação
/// ficariam todos vazios.
///
/// O que cada OS recebe:
/// <list type="bullet">
///   <item><b>entregue</b> → Quote v1 <c>Approved</c>, itens <c>Approved</c>/<c>Done</c>, prova de
///   aprovação (<c>AcceptanceRecord</c> <c>QuoteApproval</c>) e validade já vencida no passado;</item>
///   <item><b>recebida</b> → Quote v1 <c>Draft</c> com itens <c>Pending</c>: é o estado em que o
///   botão "Enviar para aprovação" existe para ser usado;</item>
///   <item><b>orçamento enviado</b> → Quote v1 <c>Sent</c> com validade correndo (a tela mostra
///   "aguardando cliente há 26 h");</item>
///   <item><b>em execução</b> → Quote v1 <c>Approved</c> MAIS um item de <c>Round 2</c> pendente, que
///   é o serviço adicional de RN-14 (e deixa <c>HasPendingQuote</c> ligado para a tela mostrar).</item>
/// </list>
///
/// IDEMPOTENTE, e isso não é detalhe: o hook <c>Demo</c> roda a CADA ARRANQUE com
/// <c>Seed:Demo=true</c>. A guarda é definitiva — se o tenant já tem alguma Quote, o hook não faz
/// nada. Determinístico também: a mesma oficina sai igual em qualquer máquina.
///
/// Os itens saem do DIAGNÓSTICO que a OS já guarda ("Conferido: troca de óleo e filtro; …") casado
/// com o catálogo pelo nome sem acento — não de uma segunda tabela de serviços aqui, que sairia do ar
/// no dia em que o catálogo mudasse. O que não casa vira item avulso com o preço rateado.
/// </summary>
public static partial class SeedData
{
    /// <summary>Como o seed da OS escreve o diagnóstico; é por aqui que os itens são reconstruídos.</summary>
    private const string PrefixoDoDiagnostico = "Conferido: ";

    /// <summary>Rateio do preço do catálogo entre mão de obra e peça (o mesmo do seed da OS).</summary>
    private const decimal FatiaDeMaoDeObra = 0.55m;

    /// <summary>Item adicional do round 2 na OS em execução (RN-14).</summary>
    private const string ServicoAdicionalDemo = "Troca do fluido de freio";

    private static readonly decimal ValorDoAdicionalDemo = 149.90m;

    public static async Task SeedOrcamentoDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        // Idempotência: oficina que já tem orçamento não recebe mais nenhum.
        var jaTem = await db.Quotes.IgnoreQueryFilters().AnyAsync(q => q.TenantId == tenantId, ct);
        if (jaTem) return;

        var ordens = await db.ServiceOrders.IgnoreQueryFilters()
            .Where(o => o.TenantId == tenantId)
            .OrderBy(o => o.Number)
            .ToListAsync(ct);
        if (ordens.Count == 0) return;

        var servicos = await db.ServiceCatalogItems.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId)
            .Select(s => new ServicoDoCatalogo(s.Id, s.Price, s.StandardMinutes, s.WarrantyDays, s.WarrantyKm,
                s.MaintenanceTypeId, s.SearchText))
            .ToListAsync(ct);

        var notas = await db.ServiceOrderNotes.IgnoreQueryFilters()
            .Where(n => n.TenantId == tenantId && n.Body.StartsWith("Serviços executados:"))
            .ToDictionaryAsync(n => n.ServiceOrderId, n => n.Body, ct);

        var nomesDeClientes = await db.Customers.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId)
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var sorteio = new Random(20261207);

        foreach (var os in ordens)
        {
            var descricoes = DescricoesDosServicos(os, notas.GetValueOrDefault(os.Id));
            if (descricoes.Count == 0) continue;

            var quote = new Quote
            {
                TenantId = tenantId,
                ServiceOrderId = os.Id,
                Version = 1,
                CurrentRound = 1,
                IsEstimate = false,
                CreatedAt = os.CheckedInAt ?? os.CreatedAt,
            };

            var itens = new List<QuoteItem>();
            var ordem = 0;

            foreach (var descricao in descricoes)
            {
                var catalogo = CasarNoCatalogo(servicos, descricao);
                var preco = catalogo?.Price is > 0m ? catalogo.Price : 189.90m;

                // Cada serviço vira DUAS linhas (mão de obra + peça): é como a oficina cobra de
                // verdade, e é o que faz os totais por tipo da TotalsBar terem conteúdo.
                itens.Add(new QuoteItem
                {
                    TenantId = tenantId,
                    QuoteId = quote.Id,
                    Round = 1,
                    Type = QuoteItemType.Labor,
                    Source = QuoteItemSource.Manual,
                    ServiceCatalogItemId = catalogo?.Id,
                    MaintenanceTypeId = catalogo?.MaintenanceTypeId,
                    Description = descricao,
                    Explanation = ExplicacaoDe(descricao),
                    Quantity = 1m,
                    UnitPrice = QuoteTotals.Centavos(preco * FatiaDeMaoDeObra),
                    EstimatedMinutes = catalogo?.StandardMinutes is > 0 ? catalogo.StandardMinutes : 60,
                    Urgency = UrgenciaDe(descricao),
                    WarrantyDays = catalogo?.WarrantyDays,
                    WarrantyKm = catalogo?.WarrantyKm,
                    SortOrder = ++ordem,
                    CreatedAt = quote.CreatedAt,
                });

                itens.Add(new QuoteItem
                {
                    TenantId = tenantId,
                    QuoteId = quote.Id,
                    Round = 1,
                    Type = QuoteItemType.Part,
                    Source = QuoteItemSource.Manual,
                    Description = "Peças de " + PrimeiraLetraMinuscula(descricao),
                    // A peça também é explicada ao cliente: no link de aprovação cada linha é uma
                    // decisão dele, e linha sem explicação é linha que ele só compara por preço.
                    Explanation = ExplicacaoDaPeca(descricao),
                    Quantity = 1m,
                    UnitPrice = QuoteTotals.Centavos(preco * (1m - FatiaDeMaoDeObra)),
                    PartSourcing = PartSourcing.Stock,
                    Urgency = UrgenciaDe(descricao),
                    SortOrder = ++ordem,
                    CreatedAt = quote.CreatedAt,
                });
            }

            AjustarPorStatus(db, os, quote, itens, sorteio, nomesDeClientes.GetValueOrDefault(os.CustomerId), ref ordem);

            db.Quotes.Add(quote);
            db.QuoteItems.AddRange(itens);

            // A Quote é a fonte dos totais da OS (RN-12): recalcula para os dois nunca discordarem.
            QuoteTotals.Recalcular(quote, itens);
            QuoteTotals.AplicarNaOs(os, itens);
            os.HasPendingQuote = itens.Any(i => i.ApprovalStatus == ApprovalStatus.Pending && i.Type != QuoteItemType.Discount);
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Ajusta a Quote e os itens ao status da OS, e acrescenta o que cada estado precisa ter: prova
    /// de aprovação nas entregues, round pendente na que está em execução.
    /// </summary>
    private static void AjustarPorStatus(AppDbContext db, ServiceOrder os, Quote quote, List<QuoteItem> itens,
        Random sorteio, string? nomeDoCliente, ref int ordem)
    {
        var nome = nomeDoCliente ?? "Cliente Demo";
        var recebidoEm = os.CheckedInAt ?? os.CreatedAt;
        var enviadoEm = recebidoEm.AddHours(1);
        var decididoEm = recebidoEm.AddHours(2);

        switch (os.Status)
        {
            // Carro recebido: orçamento em montagem, nada enviado ainda.
            case ServiceOrderStatus.CheckedIn or ServiceOrderStatus.Diagnosing:
                quote.Status = QuoteStatus.Draft;
                break;

            // Enviado e esperando o cliente: validade correndo (ORC-04 mostra "aguardando há Xh").
            case ServiceOrderStatus.QuoteSent:
                quote.Status = QuoteStatus.Sent;
                quote.SentAt = enviadoEm;
                quote.ValidUntil = enviadoEm.AddDays(7);
                break;

            // Aprovado, em execução, aguardando peça, pronto ou entregue: decidido pelo cliente.
            default:
                var pelaInternet = os.Number % 7 == 0;
                quote.Status = QuoteStatus.Approved;
                quote.SentAt = enviadoEm;
                quote.ValidUntil = enviadoEm.AddDays(7);
                quote.DecidedAt = decididoEm;
                quote.DecisionChannel = pelaInternet ? DecisionChannel.PublicLink : DecisionChannel.Counter;

                foreach (var item in itens)
                {
                    item.ApprovalStatus = ApprovalStatus.Approved;
                    item.ApprovalAt = decididoEm;
                    item.ExecutionStatus = os.Status is ServiceOrderStatus.Delivered or ServiceOrderStatus.Ready
                        ? ExecutionStatus.Done
                        : ExecutionStatus.InProgress;
                    item.CompletedAt = item.ExecutionStatus == ExecutionStatus.Done ? os.ReadyAt ?? os.DeliveredAt : null;
                    item.AssignedUserId = os.LeadMechanicId;
                }

                // ORC-03: a prova de que o cliente autorizou. Fica no mesmo lugar dos outros aceites
                // (uma tabela, três momentos — DOMINIO §2.6), com hash do conteúdo aprovado.
                var aceite = new AcceptanceRecord
                {
                    TenantId = os.TenantId,
                    ServiceOrderId = os.Id,
                    QuoteId = quote.Id,
                    Kind = AcceptanceKind.QuoteApproval,
                    Method = pelaInternet ? AcceptanceMethod.PublicLink : AcceptanceMethod.ScreenSignature,
                    SignerName = nome,
                    DecisionChannel = quote.DecisionChannel,
                    Ip = pelaInternet ? $"191.{sorteio.Next(1, 254)}.{sorteio.Next(1, 254)}.{sorteio.Next(1, 254)}" : null,
                    UserAgent = pelaInternet ? "Mozilla/5.0 (Linux; Android 13) AppleWebKit/537.36" : null,
                    DocumentHash = AcceptanceRecord.Hash(
                        [nameof(AcceptanceKind.QuoteApproval), os.Number.ToString(), nome,
                         .. itens.Select(i => $"{i.Description} {i.Quantity:0.###}x{i.UnitPrice:0.00}")]),
                    TermTextSnapshot = QuoteApprovalService.TextoDeConsentimento,
                    AcceptedAt = decididoEm,
                    CreatedAt = decididoEm,
                };
                db.AcceptanceRecords.Add(aceite);
                quote.AcceptanceRecordId = aceite.Id;

                // RN-14 — serviço adicional descoberto na execução: entra no Round 2, Pending, e deixa
                // a OS com `HasPendingQuote`. É o estado que a aba Orçamento mostra agrupado por round.
                if (os.Status == ServiceOrderStatus.InProgress)
                {
                    quote.Status = QuoteStatus.PartiallyApproved;
                    itens.Add(new QuoteItem
                    {
                        TenantId = os.TenantId,
                        QuoteId = quote.Id,
                        Round = 2,
                        Type = QuoteItemType.Labor,
                        Source = QuoteItemSource.Manual,
                        Description = ServicoAdicionalDemo,
                        Explanation = "Fluido escuro e abaixo do mínimo; recomendado trocar junto com as pastilhas.",
                        Quantity = 1m,
                        UnitPrice = ValorDoAdicionalDemo,
                        EstimatedMinutes = 45,
                        Urgency = Urgency.Safety,
                        ApprovalStatus = ApprovalStatus.Pending,
                        SortOrder = ++ordem,
                        CreatedAt = (os.CheckedInAt ?? os.CreatedAt).AddHours(4),
                    });
                    quote.CurrentRound = 2;
                }
                break;
        }
    }

    /// <summary>
    /// Descrições dos serviços da OS: do diagnóstico ("Conferido: a; b.") ou da nota de execução
    /// ("Serviços executados: A, B."). Vazio quando a OS não tem nenhum dos dois — aí a OS fica sem
    /// orçamento em vez de ganhar um item inventado.
    /// </summary>
    private static List<string> DescricoesDosServicos(ServiceOrder os, string? nota)
    {
        var diagnostico = os.Diagnosis ?? string.Empty;
        if (diagnostico.StartsWith(PrefixoDoDiagnostico, StringComparison.OrdinalIgnoreCase))
            return Separar(diagnostico[PrefixoDoDiagnostico.Length..], ';');

        if (!string.IsNullOrWhiteSpace(nota))
        {
            var corte = nota.IndexOf(':');
            if (corte >= 0) return Separar(nota[(corte + 1)..], ',');
        }

        // OS aberta (sem diagnóstico ainda): usa a queixa como uma linha a orçar.
        return string.IsNullOrWhiteSpace(os.CustomerComplaint)
            ? []
            : [Capitalizar(os.CustomerComplaint.Length <= 190 ? os.CustomerComplaint : os.CustomerComplaint[..190])];
    }

    private static List<string> Separar(string texto, char separador) =>
        texto.Split(separador, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(p => Capitalizar(p.TrimEnd('.')))
            .Where(p => p.Length > 2)
            .Take(4)
            .ToList();

    /// <summary>Projeção do catálogo usada pelo seed (só o que vira item de orçamento).</summary>
    private sealed record ServicoDoCatalogo(Guid Id, decimal Price, int StandardMinutes, int? WarrantyDays,
        int? WarrantyKm, Guid? MaintenanceTypeId, string SearchText);

    /// <summary>Casa a descrição com o catálogo pelo <c>SearchText</c> (já minúsculo e sem acento).</summary>
    private static ServicoDoCatalogo? CasarNoCatalogo(IReadOnlyList<ServicoDoCatalogo> servicos, string descricao)
    {
        var alvo = CatalogText.Normalizar(descricao);
        if (alvo.Length == 0) return null;

        var palavras = alvo.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Where(p => p.Length >= 4)
            .ToList();
        if (palavras.Count == 0) return null;

        // Melhor casamento = mais palavras da descrição presentes no SearchText do item.
        ServicoDoCatalogo? melhor = null;
        var melhorPontos = 0;
        foreach (var servico in servicos)
        {
            var pontos = palavras.Count(p => servico.SearchText.Contains(p, StringComparison.Ordinal));
            if (pontos > melhorPontos)
            {
                melhorPontos = pontos;
                melhor = servico;
            }
        }
        return melhorPontos >= 1 ? melhor : null;
    }

    /// <summary>Urgência coerente com o serviço: freio e segurança primeiro (DOMINIO §5).</summary>
    private static Urgency UrgenciaDe(string descricao)
    {
        var texto = CatalogText.Normalizar(descricao);
        if (texto.Contains("freio", StringComparison.Ordinal) || texto.Contains("pastilha", StringComparison.Ordinal)
            || texto.Contains("disco", StringComparison.Ordinal) || texto.Contains("pneu", StringComparison.Ordinal)
            || texto.Contains("correia", StringComparison.Ordinal))
            return Urgency.Safety;

        if (texto.Contains("palheta", StringComparison.Ordinal) || texto.Contains("ar condicionado", StringComparison.Ordinal)
            || texto.Contains("higieniza", StringComparison.Ordinal))
            return Urgency.Optional;

        return Urgency.Recommended;
    }

    /// <summary>Explicação curta, visível ao cliente — o que o editor do balcão escreveria.</summary>
    private static string ExplicacaoDe(string descricao) => UrgenciaDe(descricao) switch
    {
        Urgency.Safety => "Item de segurança: conferido na inspeção e fora do limite recomendado.",
        Urgency.Optional => "Pode esperar, mas melhora o conforto e a vida útil do componente.",
        _ => "Recomendado agora para evitar desgaste maior e custo mais alto depois.",
    };

    /// <summary>Explicação da linha de peça que acompanha o serviço.</summary>
    private static string ExplicacaoDaPeca(string descricao) => UrgenciaDe(descricao) switch
    {
        Urgency.Safety => "Peças necessárias para o serviço, com garantia de oficina.",
        Urgency.Optional => "Peças do serviço; dá para deixar para a próxima visita.",
        _ => "Peças aplicadas no serviço, com garantia de oficina.",
    };

    private static string Capitalizar(string texto)
    {
        var limpo = texto.Trim();
        if (limpo.Length == 0) return limpo;
        return char.ToUpperInvariant(limpo[0]) + limpo[1..];
    }

    private static string PrimeiraLetraMinuscula(string texto)
    {
        var limpo = texto.Trim();
        if (limpo.Length == 0) return limpo;
        return char.ToLowerInvariant(limpo[0]) + limpo[1..];
    }
}
