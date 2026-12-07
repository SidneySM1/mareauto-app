using System.Globalization;
using System.Net;
using System.Text;
using MareAuto.API.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Financeiro;

/// <summary>
/// Recibo de pagamento em HTML (API §18, <c>GET /api/financeiro/recibo/{pagamentoId}</c>).
///
/// É HTML, e não PDF, pelo mesmo motivo da impressão da OS (<c>PrintService</c>): o navegador imprime
/// e salva em PDF sem dependência nova. Sem CSS externo, sem fonte remota e sem JavaScript — imprime
/// igual offline e dentro de um <c>iframe</c>.
///
/// Todo texto de usuário passa por <see cref="WebUtility.HtmlEncode"/>: observação do balcão e nome de
/// cliente são texto livre e não podem virar marcação.
/// </summary>
internal static class ReciboHtml
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    internal static async Task<string> MontarAsync(AppDbContext db, Payment pagamento, CancellationToken ct)
    {
        var tenant = await db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == pagamento.TenantId, ct);
        var os = await db.ServiceOrders.AsNoTracking()
            .FirstOrDefaultAsync(o => o.Id == pagamento.ServiceOrderId, ct);
        var cliente = await db.Customers.AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == pagamento.CustomerId, ct);
        var veiculo = os is null
            ? null
            : await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);
        var recebidoPor = pagamento.ReceivedById is { } id
            ? await db.AppUsers.AsNoTracking().Where(u => u.Id == id).Select(u => u.Name).FirstOrDefaultAsync(ct)
            : null;

        var pago = await db.Payments.AsNoTracking()
            .Where(p => p.TenantId == pagamento.TenantId && p.ServiceOrderId == pagamento.ServiceOrderId
                        && p.Status == PaymentRecordStatus.Paid && p.Kind != PaymentKind.Refund)
            .SumAsync(p => (decimal?)p.Amount, ct) ?? 0m;

        var total = os?.Total ?? pagamento.Amount;
        var saldo = Math.Max(0m, total - pago);

        var sb = new StringBuilder(4096);
        sb.Append("<!DOCTYPE html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\">");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.Append($"<title>Recibo · OS {os?.Number ?? 0}</title>");
        sb.Append(Estilo());
        sb.Append("</head><body>");

        sb.Append("<header><div>");
        sb.Append($"<h1>{E(tenant?.NomeExibicao ?? "Oficina")}</h1>");
        if (!string.IsNullOrWhiteSpace(tenant?.Phone))
            sb.Append($"<p class=\"fraco\">{E(Domain.Common.Telefone.Formatar(tenant!.Phone))}</p>");
        sb.Append("</div><div class=\"direita\">");
        sb.Append("<p class=\"etiqueta\">Recibo de pagamento</p>");
        sb.Append($"<p class=\"numero\">OS {os?.Number ?? 0}</p>");
        sb.Append("</div></header>");

        // O valor em destaque: é o que a pessoa confere antes de guardar o papel.
        sb.Append("<section class=\"destaque\">");
        sb.Append($"<p class=\"valor\">{Dinheiro(pagamento.Amount)}</p>");
        sb.Append($"<p>{E(Rotulos.NaturezaDoPagamento(pagamento.Kind))} em {E(Rotulos.FormaDePagamento(pagamento.Method))}");
        if (pagamento.Installments > 1) sb.Append($" em {pagamento.Installments}×");
        // Hora NO FUSO DA OFICINA (FUN-07), não do servidor: em Docker o processo roda em UTC e o
        // recibo de um pagamento das 18h de Fortaleza sairia como 21h.
        sb.Append($" · {Local(pagamento.PaidAt, tenant?.Timezone).ToString("dd/MM/yyyy 'às' HH:mm", PtBr)}</p>");
        if (pagamento.Status != PaymentRecordStatus.Paid)
            sb.Append($"<p class=\"aviso\">Este pagamento está {E(Rotulos.SituacaoDoPagamento(pagamento.Status).ToLowerInvariant())}.</p>");
        sb.Append("</section>");

        sb.Append("<table>");
        Linha(sb, "Cliente", cliente?.Name);
        Linha(sb, "Veículo", veiculo is null ? null : $"{veiculo.Brand} {veiculo.ModelFamily ?? veiculo.Model} · {Domain.Common.Placa.Formatar(veiculo.Plate)}");
        Linha(sb, "Total da OS", Dinheiro(total));
        Linha(sb, "Pago até aqui", Dinheiro(pago));
        Linha(sb, "Saldo", Dinheiro(saldo));
        if (pagamento.ChangeGiven is { } troco && troco > 0m) Linha(sb, "Troco devolvido", Dinheiro(troco));
        if (pagamento.FeeAmount is { } taxa && taxa > 0m)
            Linha(sb, "Taxa da operadora", $"{Dinheiro(taxa)} ({pagamento.FeePercent!.Value.ToString("0.##", PtBr)} %)");
        Linha(sb, "Referência", pagamento.Reference);
        Linha(sb, "Recebido por", recebidoPor);
        Linha(sb, "Observação", pagamento.Notes);
        sb.Append("</table>");

        sb.Append("<footer><p class=\"fraco\">Documento gerado pelo sistema em ");
        sb.Append(Local(DateTime.UtcNow, tenant?.Timezone).ToString("dd/MM/yyyy 'às' HH:mm", PtBr));
        sb.Append(". Não substitui documento fiscal.</p></footer>");

        sb.Append("</body></html>");
        return sb.ToString();
    }

    private static void Linha(StringBuilder sb, string rotulo, string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return;
        sb.Append($"<tr><th>{E(rotulo)}</th><td>{E(valor)}</td></tr>");
    }

    private static string Dinheiro(decimal valor) => valor.ToString("C2", PtBr);

    /// <summary>UTC → hora local da oficina (<c>Tenant.Timezone</c>), nunca a do servidor.</summary>
    private static DateTime Local(DateTime utc, string? timezone) =>
        MareAuto.Infrastructure.Services.Common.FusoHorario.ParaLocal(utc, timezone);

    private static string E(string? texto) => WebUtility.HtmlEncode(texto ?? string.Empty);

    /// <summary>
    /// Estilo inline, pensado para papel 80 mm (bobina de balcão) e para A4: largura máxima em
    /// <c>ch</c> e nada de cor de fundo, que a impressora térmica não imprime.
    /// </summary>
    private static string Estilo() => """
        <style>
          :root { color-scheme: light; }
          * { box-sizing: border-box; }
          body { margin: 0; padding: 16px; font: 14px/1.45 system-ui, -apple-system, "Segoe UI", Roboto, sans-serif;
                 color: #101828; max-width: 64ch; }
          header { display: flex; justify-content: space-between; gap: 16px; align-items: flex-start;
                   border-bottom: 1px solid #d0d5dd; padding-bottom: 12px; }
          h1 { font-size: 18px; margin: 0; }
          .direita { text-align: right; }
          .etiqueta { margin: 0; font-size: 11px; text-transform: uppercase; letter-spacing: .06em; color: #475467; }
          .numero { margin: 2px 0 0; font-size: 18px; font-weight: 600; font-variant-numeric: tabular-nums; }
          .fraco { color: #475467; font-size: 12px; margin: 2px 0 0; }
          .destaque { padding: 16px 0; border-bottom: 1px solid #eaecf0; }
          .destaque p { margin: 0; }
          .valor { font-size: 28px; font-weight: 700; font-variant-numeric: tabular-nums; }
          .aviso { margin-top: 6px; font-weight: 600; }
          table { width: 100%; border-collapse: collapse; margin-top: 12px; }
          th, td { text-align: left; vertical-align: top; padding: 6px 0; border-bottom: 1px solid #f2f4f7; }
          th { width: 40%; font-weight: 500; color: #475467; }
          td { font-variant-numeric: tabular-nums; }
          footer { margin-top: 20px; }
          @media print {
            body { padding: 0; max-width: none; }
            @page { margin: 10mm; }
          }
        </style>
        """;
}
