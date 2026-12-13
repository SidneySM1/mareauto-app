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

        var ordenados = itens.OrderBy(i => i.CreatedAt).ToList();

        var dados = new OrcamentoPdf.Dados(
            OficinaNome: tenant?.NomeExibicao ?? "Oficina",
            // Razão social E nome fantasia: num orçamento é a razão social que identifica a
            // empresa, e o fantasia é o que o cliente reconhece. O documento mostra os dois.
            OficinaRazaoSocial: tenant?.Name,
            OficinaCnpj: Documentos.Formatar(tenant?.Document),
            // Formatado, não os dígitos crus do banco: é um documento que o cliente lê e
            // encaminha, e "5585999990000" num papel timbrado parece defeito.
            OficinaTelefone: Telefone.Formatar(tenant?.Phone),
            OficinaEmail: Vazio(tenant?.Email),
            OficinaEndereco: Endereco(tenant?.Street, tenant?.Number, tenant?.District, tenant?.City, tenant?.State, tenant?.ZipCode),
            NumeroDaOs: os.Number,
            Versao: quote.Version,
            ClienteNome: cliente?.NomeExibicao ?? "Cliente",
            // CPF ou CNPJ do cliente: e o que liga o documento a uma pessoa. Sem ele o orcamento
            // vale como estimativa de balcao, nao como peca que alguem leva ao seguro ou a frota.
            ClienteDocumento: DocumentoDoCliente(cliente),
            ClienteTelefone: Telefone.Formatar(cliente?.Phone),
            ClienteEmail: Vazio(cliente?.Email),
            ClienteEndereco: Endereco(cliente?.Street, cliente?.Number, cliente?.District, cliente?.City, cliente?.State, cliente?.ZipCode),
            VeiculoDescricao: Veiculo(veiculo),
            VeiculoPlaca: veiculo?.Plate is null ? null : veiculo.PlacaFormatada,
            VeiculoCor: Vazio(veiculo?.Color),
            VeiculoChassi: Vazio(veiculo?.Vin),
            VeiculoKm: veiculo?.CurrentMileage,
            EmitidoEm: quote.SentAt ?? DateTime.UtcNow,
            ValidoAte: quote.ValidUntil,
            PrazoPrometido: os.PromisedAt,
            Estimativa: quote.IsEstimate,
            Itens: [.. ordenados.Select(Linha)],
            Totais: Somar(quote, ordenados),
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
        Descricao: i.Description.Trim(),
        // A explicacao e o que o cliente usa para DECIDIR. Sem ela o PDF vira uma lista de precos,
        // e lista de preco nao convence ninguem a autorizar um servico.
        Explicacao: Vazio(i.Explanation),
        Tipo: Tipo(i.Type),
        Quantidade: i.Quantity,
        PrecoUnitario: i.UnitPrice,
        Desconto: i.Discount,
        Total: i.Total,
        Urgencia: i.Type == QuoteItemType.Discount ? "desconto" : Urgencia(i.Urgency),
        Decidido: Decidido(i.ApprovalStatus));

    /// <summary>
    /// A soma aberta por natureza. Mao de obra separada de material e exigencia do art. 40 do CDC,
    /// e e tambem o que a oficina usa para conferir a margem.
    ///
    /// <para>
    /// Vem dos ITENS, e nao dos campos gravados na Quote: o PDF do envio e gerado com o orcamento
    /// ainda nao salvo (ver a sobrecarga acima), e ali os totais da entidade podem estar um passo
    /// atras. Somar o que esta sendo impresso e o que faz a conta do papel fechar com as linhas
    /// dele, que e o unico lugar onde o cliente vai conferir.
    /// </para>
    /// </summary>
    private static OrcamentoPdf.Totais Somar(Quote quote, IReadOnlyList<QuoteItem> itens)
    {
        decimal Soma(QuoteItemType tipo) => itens.Where(i => i.Type == tipo).Sum(i => i.Total);

        var total = itens.Sum(i => i.Total);

        return new OrcamentoPdf.Totais(
            MaoDeObra: Soma(QuoteItemType.Labor),
            Pecas: Soma(QuoteItemType.Part),
            Taxas: Soma(QuoteItemType.Fee),
            Terceiros: Soma(QuoteItemType.ThirdParty),
            Desconto: Soma(QuoteItemType.Discount),
            // O total impresso e o do documento: se a entidade ja fechou a conta (`Recalcular`),
            // e ela que manda, e as parcelas acima sao a abertura dela.
            Total: quote.Total != 0 ? quote.Total : total);
    }

    private static string Tipo(QuoteItemType t) => t switch
    {
        QuoteItemType.Labor => "Serviço",
        QuoteItemType.Part => "Peça",
        QuoteItemType.Fee => "Taxa",
        QuoteItemType.ThirdParty => "Terceiro",
        QuoteItemType.Discount => "Desconto",
        _ => "—",
    };

    /// <summary>Marca, familia e ano: o que identifica o carro num documento.</summary>
    private static string? Veiculo(Vehicle? v)
    {
        if (v is null) return null;
        var texto = string.Join(" ", new[] { v.Brand, v.ModelFamily, v.ModelYear?.ToString() }
            .Where(p => !string.IsNullOrWhiteSpace(p)));
        return Vazio(texto);
    }

    /// <summary>CPF ou CNPJ formatado, com o rotulo na frente: 11 digitos sozinhos nao dizem o que sao.</summary>
    private static string? DocumentoDoCliente(Customer? c)
    {
        if (Documentos.Formatar(c?.Document) is not { } formatado) return null;
        var rotulo = Documentos.TipoDe(c!.Document) == Documentos.Tipo.Cnpj ? "CNPJ" : "CPF";
        return rotulo + " " + formatado;
    }

    private static string? Vazio(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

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

    /// <summary>
    /// Endereco numa linha. Serve para a oficina e para o cliente: os dois tem os mesmos campos, e
    /// escrever isto duas vezes e como um lado passa a mostrar o CEP e o outro nao.
    /// </summary>
    private static string? Endereco(string? rua, string? numero, string? bairro, string? cidade, string? uf, string? cep)
    {
        var logradouro = string.Join(", ", new[] { rua, numero, bairro }.Where(p => !string.IsNullOrWhiteSpace(p)));
        var municipio = string.Join("/", new[] { cidade, uf }.Where(p => !string.IsNullOrWhiteSpace(p)));
        var texto = string.Join(" · ", new[] { logradouro, municipio, Cep(cep) }.Where(p => !string.IsNullOrWhiteSpace(p)));
        return string.IsNullOrWhiteSpace(texto) ? null : texto;
    }

    /// <summary>CEP com o hifen que todo mundo espera ver. Oito digitos ou nada.</summary>
    private static string? Cep(string? valor)
    {
        var digitos = new string((valor ?? string.Empty).Where(char.IsDigit).ToArray());
        return digitos.Length == 8 ? "CEP " + digitos[..5] + "-" + digitos[5..] : null;
    }
}
