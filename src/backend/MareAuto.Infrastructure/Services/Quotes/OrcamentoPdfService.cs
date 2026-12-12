using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// Monta o PDF do orçamento (ORC-13) e o guarda no storage.
///
/// O arquivo precisa EXISTIR no storage, e não ser gerado na hora da resposta HTTP, por um motivo
/// prático: a uazapi BUSCA a mídia pela URL quando vai enviar — e isso acontece depois, dentro da
/// janela de envio e dos retries. Por isso a URL sai com validade longa, a mesma regra já usada
/// pelas fotos que vão para o WhatsApp.
/// </summary>
public sealed class OrcamentoPdfService
{
    /// <summary>
    /// Validade da URL que vai para a uazapi. Uma hora não basta: a mensagem espera a janela
    /// (08h–20h para cliente) e pode ser retentada em 1, 5 e 30 minutos. Sete dias é a mesma
    /// validade que as fotos do check-in já usam.
    /// </summary>
    public static readonly TimeSpan ValidadeDaUrl = TimeSpan.FromDays(7);

    private readonly AppDbContext _db;
    private readonly IFileStorage _storage;

    public OrcamentoPdfService(AppDbContext db, IFileStorage storage)
    {
        _db = db;
        _storage = storage;
    }

    /// <param name="ComoAprovar">Frase final do documento, com o link e (quando vale) o "ou responda APROVO".</param>
    public sealed record Arquivo(string Chave, string Url, string Nome, int Bytes);

    /// <summary>
    /// Lê a OS do banco e gera. Para o botão de baixar na tela. Devolve <c>null</c> quando não há
    /// orçamento — não é erro: nem toda OS tem um.
    /// </summary>
    public async Task<Arquivo?> GerarAsync(Guid tenantId, Guid osId, string? comoAprovar, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return null;

        var quote = await _db.Quotes.AsNoTracking()
            .Where(q => q.TenantId == tenantId && q.ServiceOrderId == osId && q.Status != QuoteStatus.Superseded)
            .OrderByDescending(q => q.Version)
            .FirstOrDefaultAsync(ct);
        if (quote is null) return null;

        var itens = await _db.QuoteItems.AsNoTracking()
            .Where(i => i.QuoteId == quote.Id && i.TenantId == tenantId)
            .OrderBy(i => i.CreatedAt)
            .ToListAsync(ct);

        return await GerarAsync(tenantId, os, quote, itens, comoAprovar, ct);
    }

    /// <summary>
    /// Gera a partir do que o chamador JÁ TEM em memória. É esta que o envio usa: lá o orçamento
    /// acabou de ser mutado e ainda não foi gravado, então reler do banco daria o estado anterior —
    /// um PDF do orçamento de antes, anexado à mensagem do orçamento de agora.
    /// </summary>
    public async Task<Arquivo?> GerarAsync(Guid tenantId, ServiceOrder os, Quote quote,
        IReadOnlyCollection<QuoteItem> itens, string? comoAprovar, CancellationToken ct)
    {
        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var cliente = await _db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == os.CustomerId && c.TenantId == tenantId, ct);
        var veiculo = await _db.Vehicles.AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == os.VehicleId && v.TenantId == tenantId, ct);

        var dados = new OrcamentoPdf.Dados(
            OficinaNome: tenant?.NomeExibicao ?? "Oficina",
            // Formatado, não os dígitos crus do banco: é um documento que o cliente lê e
            // encaminha, e "5585999990000" num papel timbrado parece defeito.
            OficinaTelefone: Telefone.Formatar(tenant?.Phone),
            OficinaEndereco: Endereco(tenant),
            NumeroDaOs: os.Number,
            ClienteNome: cliente?.NomeExibicao ?? "Cliente",
            VeiculoDescricao: veiculo is null ? null : $"{veiculo.Brand} {veiculo.ModelFamily}".Trim(),
            VeiculoPlaca: veiculo?.Plate is null ? null : veiculo.PlacaFormatada,
            VeiculoKm: veiculo?.CurrentMileage,
            EmitidoEm: quote.SentAt ?? DateTime.UtcNow,
            ValidoAte: quote.ValidUntil,
            Estimativa: quote.IsEstimate,
            Itens: [.. itens.OrderBy(i => i.CreatedAt).Select(Linha)],
            Total: quote.Total,
            ComoAprovar: comoAprovar,
            Observacoes: quote.Notes);

        var bytes = OrcamentoPdf.Gerar(dados);

        var nome = $"orcamento-os-{os.Number}.pdf";
        var chave = IFileStorage.NovaChave(tenantId, "orcamentos", nome, quote.Id);
        using var conteudo = new MemoryStream(bytes, writable: false);
        var salvo = await _storage.SaveAsync(chave, "application/pdf", conteudo, ct);

        return new Arquivo(salvo.Key, _storage.GetUrl(salvo.Key, ValidadeDaUrl), nome, bytes.Length);
    }

    /// <summary>
    /// Desconto vira linha negativa com a mesma cara das outras — é o que faz a soma fechar com o
    /// total impresso embaixo.
    /// </summary>
    private static OrcamentoPdf.Linha Linha(QuoteItem i) => new(
        i.Description.Trim(),
        i.Quantity,
        i.Total,
        i.Type == QuoteItemType.Discount ? "desconto" : Urgencia(i.Urgency),
        Decidido(i.ApprovalStatus));

    private static string? Urgencia(Urgency u) => u switch
    {
        Urgency.Safety => "segurança",
        Urgency.Recommended => null,          // o normal não precisa de etiqueta
        Urgency.Optional => "opcional",
        _ => null,
    };

    /// <summary>
    /// O que o cliente já decidiu. Importa no PDF de um orçamento parcialmente aprovado: sem isso,
    /// o documento parece cobrar de novo o que ele recusou.
    /// </summary>
    private static string? Decidido(ApprovalStatus s) => s switch
    {
        ApprovalStatus.Approved => "aprovado",
        ApprovalStatus.Rejected => "recusado",
        ApprovalStatus.Deferred => "adiado",
        _ => null,
    };

    private static string? Endereco(Tenant? t)
    {
        if (t is null) return null;
        var texto = string.Join(", ", new[] { t.Street, t.Number, t.District, t.City, t.State }
            .Where(p => !string.IsNullOrWhiteSpace(p)));
        return string.IsNullOrWhiteSpace(texto) ? null : texto;
    }
}
