using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Payments;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// PIX do financeiro num lugar só (INTEGRACOES §7). Três consumidores precisam do mesmo BR Code — a
/// aba Financeiro da OS (<c>GET /api/financeiro/os/{osId}</c>), o aviso de "pagar depois"
/// (<c>payment.pending</c>) e a cobrança de parcela vencida (<c>receivable.overdue</c>) —, e nenhum
/// deles pode exigir <c>integracoes.ver</c> do usuário: a recepção precisa mostrar o QR no balcão com
/// <c>os.entregar</c> (API §18).
///
/// Degrada em silêncio: sem linha de PIX, sem a linha habilitada ou sem os três campos obrigatórios
/// (chave, nome, cidade) devolve <c>null</c> e a forma PIX simplesmente não aparece na tela.
/// </summary>
public sealed class FinancePix
{
    private readonly IIntegrationSettingsReader? _integracoes;
    private readonly IPixPayloadBuilder? _pix;

    /// <summary>
    /// As duas dependências são OPCIONAIS: o módulo <c>integracoes</c> é quem as registra, e o
    /// financeiro tem de subir sem ele (cada módulo é instalável sozinho — PLANO §3).
    /// </summary>
    public FinancePix(IIntegrationSettingsReader? integracoes = null, IPixPayloadBuilder? pix = null)
    {
        _integracoes = integracoes;
        _pix = pix;
    }

    /// <summary>
    /// BR Code com o VALOR pedido e txid <c>OS{numero}</c>. <c>null</c> sem PIX configurado.
    /// Valor zero ou negativo também devolve <c>null</c>: QR de saldo quitado não serve a ninguém.
    /// </summary>
    public async Task<PixPayload?> MontarAsync(Guid tenantId, decimal valor, int osNumero, CancellationToken ct)
    {
        if (_integracoes is null || _pix is null || valor <= 0m) return null;

        var snap = await _integracoes.GetAsync<PixConfig, SegredosVazios>(tenantId, IntegrationProviders.Pix, ct);
        if (snap is null || !snap.Enabled) return null;

        return _pix.Montar(
            new PixDados(snap.Config.Chave, snap.Config.NomeRecebedor, snap.Config.Cidade, snap.Config.GerarComValor),
            valor, $"OS{osNumero}");
    }

    /// <summary>Só o copia-e-cola, que é o que vai dentro das mensagens de WhatsApp.</summary>
    public async Task<string?> CopiaEColaAsync(Guid tenantId, decimal valor, int osNumero, CancellationToken ct) =>
        (await MontarAsync(tenantId, valor, osNumero, ct))?.CopiaECola;
}
