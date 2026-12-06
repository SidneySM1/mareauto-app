using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// Links públicos da OS (FUN-11; API §7.1). UM lugar só monta e resolve o token de escopo <c>os</c>:
/// o <see cref="IPublicLinkTokens"/> da fundação assina sobre <c>ServiceOrder.PublicTokenVersion</c>,
/// então "rotacionar o link" é incrementar essa versão — nada é persistido.
///
/// Existe para ninguém reimplementar a montagem da URL (armadilha 3 das notas da Onda 1): o
/// despachante de mensagens, a tela interna, a impressão e o próprio link do cliente usam este serviço.
/// </summary>
public sealed class OsLinks
{
    private readonly IPublicLinkTokens _tokens;
    private readonly IConfiguration _cfg;
    private readonly AppDbContext _db;

    public OsLinks(IPublicLinkTokens tokens, IConfiguration cfg, AppDbContext db)
    {
        _tokens = tokens;
        _cfg = cfg;
        _db = db;
    }

    /// <summary>Base do front (<c>App:BaseUrl</c>), sem barra no fim.</summary>
    public string BaseDoFront => (_cfg["App:BaseUrl"] ?? "http://localhost:5173").TrimEnd('/');

    /// <summary>Token assinado do acompanhamento desta OS.</summary>
    public string Token(ServiceOrder os) =>
        _tokens.Create(PublicLinkScopes.ServiceOrder, os.Id, os.PublicTokenVersion);

    /// <summary><c>{base}/p/os/{token}</c> — a página de acompanhamento do cliente.</summary>
    public string Acompanhamento(ServiceOrder os) => $"{BaseDoFront}/p/os/{Token(os)}";

    /// <summary><c>{base}/p/os/{token}/entrega</c> — "Assinar termo de entrega" no celular do cliente.</summary>
    public string AssinaturaDeEntrega(ServiceOrder os) => $"{Acompanhamento(os)}/entrega";

    /// <summary><c>{base}/p/os/{token}/orcamento</c> — aprovação do orçamento (módulo <c>orcamento</c>).</summary>
    public string AprovacaoDeOrcamento(ServiceOrder os) => $"{Acompanhamento(os)}/orcamento";

    /// <summary>
    /// Resolve o token do link público: lê o id, carrega a OS e só então confere a assinatura contra a
    /// versão ATUAL. Devolve <c>null</c> para token inválido, de outro escopo ou de versão antiga — e
    /// quem chama responde sempre a MESMA mensagem genérica, sem revelar se a OS existe (FUN-11).
    /// </summary>
    public async Task<ServiceOrder?> ResolverAsync(string? token, CancellationToken ct, bool rastrear = false)
    {
        if (!_tokens.TryReadId(token, out var id)) return null;

        // IgnoreQueryFilters: a rota é anônima, não há tenant nos claims; o recorte vem do token.
        var consulta = _db.ServiceOrders.IgnoreQueryFilters().Where(o => o.Id == id);
        var os = rastrear ? await consulta.FirstOrDefaultAsync(ct) : await consulta.AsNoTracking().FirstOrDefaultAsync(ct);
        if (os is null) return null;

        return _tokens.Validate(token, PublicLinkScopes.ServiceOrder, os.PublicTokenVersion) ? os : null;
    }
}
