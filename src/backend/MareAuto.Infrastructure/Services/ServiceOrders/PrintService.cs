using System.Globalization;
using System.Net;
using System.Text;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// Impressão da OS (OS-14): HTML autocontido com <c>@media print</c>, servido igual na rota interna
/// (<c>GET /api/os/{id}/imprimir</c>) e na pública (<c>GET /api/public/os/{token}/imprimir</c>).
///
/// É HTML, e não PDF, por decisão de produto: o navegador imprime e salva em PDF sem dependência
/// nova (PDF server-side com QuestPDF é P2). Sem CSS externo, sem fonte remota e sem JavaScript —
/// imprime igual offline e dentro de um <c>iframe</c>.
///
/// Todo texto de usuário passa por <see cref="WebUtility.HtmlEncode"/>: a queixa do cliente é texto
/// livre e não pode virar marcação.
/// </summary>
public sealed class PrintService
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    private readonly AppDbContext _db;
    private readonly OsBridge _ponte;
    private readonly AttachmentService _anexos;
    private readonly OsTermos _termos;

    public PrintService(AppDbContext db, OsBridge ponte, AttachmentService anexos, OsTermos termos)
    {
        _db = db;
        _ponte = ponte;
        _anexos = anexos;
        _termos = termos;
    }

    /// <summary>
    /// HTML da OS. <paramref name="paraCliente"/> esconde o que é interno (notas internas, custo) —
    /// é a versão servida pelo link público.
    /// </summary>
    public async Task<string?> HtmlAsync(Guid tenantId, Guid osId, bool paraCliente, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return null;

        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var cliente = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);
        var veiculo = await _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);
        var inspecao = await _db.CheckInInspections.AsNoTracking().FirstOrDefaultAsync(i => i.ServiceOrderId == osId, ct);
        var avarias = inspecao is null
            ? []
            : await _db.VehicleDamages.AsNoTracking().Where(d => d.InspectionId == inspecao.Id).ToListAsync(ct);
        var itens = await _ponte.ItensAsync(tenantId, osId, ct);
        var aceites = await _db.AcceptanceRecords.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.ServiceOrderId == osId)
            .OrderBy(a => a.AcceptedAt).ToListAsync(ct);
        var garantias = veiculo is null ? [] : await _ponte.GarantiasDoVeiculoAsync(tenantId, veiculo.Id, ct);

        var sb = new StringBuilder(8192);
        sb.Append("<!DOCTYPE html><html lang=\"pt-BR\"><head><meta charset=\"utf-8\">");
        sb.Append("<meta name=\"viewport\" content=\"width=device-width, initial-scale=1\">");
        sb.Append($"<title>OS {os.Number} · {E(tenant?.NomeExibicao)}</title>");
        sb.Append(Estilo());
        sb.Append("</head><body>");

        // Cabeçalho: oficina + número da OS.
        sb.Append("<header class=\"cab\"><div>");
        sb.Append($"<h1>{E(tenant?.NomeExibicao ?? "Oficina")}</h1>");
        if (!string.IsNullOrWhiteSpace(tenant?.Phone)) sb.Append($"<p class=\"m\">{E(tenant!.Phone)}</p>");
        sb.Append("</div><div class=\"dir\">");
        sb.Append($"<p class=\"os\">OS #{os.Number}</p>");
        sb.Append($"<p class=\"m\">{E(ServiceOrderService.RotuloDeStatus(os.Status))}</p>");
        sb.Append($"<p class=\"m\">Emitida em {DateTime.UtcNow.ToString("dd/MM/yyyy HH:mm", PtBr)}</p>");
        sb.Append("</div></header>");

        // Cliente e veículo.
        sb.Append("<section class=\"grid2\">");
        sb.Append("<div class=\"box\"><h2>Cliente</h2>");
        sb.Append($"<p><b>{E(cliente?.Name)}</b></p>");
        if (!paraCliente && !string.IsNullOrWhiteSpace(cliente?.Phone)) sb.Append($"<p class=\"m\">{E(cliente!.Phone)}</p>");
        if (!string.IsNullOrWhiteSpace(cliente?.Document)) sb.Append($"<p class=\"m\">Doc.: {E(cliente!.Document)}</p>");
        sb.Append("</div>");

        sb.Append("<div class=\"box\"><h2>Veículo</h2>");
        sb.Append($"<p><b>{E(veiculo?.Brand)} {E(veiculo?.ModelFamily)}</b> {E(veiculo?.ModelYear?.ToString())}</p>");
        sb.Append($"<p class=\"m\">Placa {E(veiculo?.PlacaFormatada)} · {E(veiculo?.Color)}</p>");
        sb.Append($"<p class=\"m\">Km entrada: {Num(os.MileageIn)}{(os.MileageOut is null ? string.Empty : $" · saída: {Num(os.MileageOut)}")}</p>");
        sb.Append("</div></section>");

        // Queixa e diagnóstico.
        sb.Append("<section class=\"box\"><h2>Queixa do cliente</h2>");
        sb.Append($"<p>{E(os.CustomerComplaint)}</p>");
        if (!string.IsNullOrWhiteSpace(os.Diagnosis))
            sb.Append($"<h2>Diagnóstico</h2><p>{E(os.Diagnosis)}</p>");
        sb.Append("</section>");

        // Check-in.
        if (inspecao is not null)
        {
            sb.Append("<section class=\"box\"><h2>Recepção do veículo</h2>");
            sb.Append($"<p class=\"m\">Km {Num(inspecao.Mileage)} · combustível {inspecao.FuelLevel}/8 · ");
            sb.Append($"{(inspecao.CustomerPresent ? "cliente presente" : "cliente ausente")}</p>");
            if (!string.IsNullOrWhiteSpace(os.ItemsLeftInVehicle))
                sb.Append($"<p>Itens deixados: {E(os.ItemsLeftInVehicle)}</p>");
            if (!string.IsNullOrWhiteSpace(inspecao.GeneralNotes))
                sb.Append($"<p>{E(inspecao.GeneralNotes)}</p>");

            if (avarias.Count > 0)
            {
                sb.Append("<table><thead><tr><th>Local</th><th>Avaria</th><th>Gravidade</th><th>Observação</th></tr></thead><tbody>");
                foreach (var d in avarias)
                    sb.Append($"<tr><td>{E(Zona(d.Zone))}</td><td>{E(d.DamageType.ToString())}</td>" +
                              $"<td>{E(d.Severity.ToString())}</td><td>{E(d.Description)}" +
                              $"{(d.PreExisting ? " <i>(pré-existente)</i>" : string.Empty)}</td></tr>");
                sb.Append("</tbody></table>");
            }
            sb.Append("</section>");
        }

        // Itens do orçamento (só os aprovados na versão do cliente).
        var itensParaMostrar = paraCliente ? itens.Where(i => i.Aprovacao == "Approved").ToList() : itens;
        if (itensParaMostrar.Count > 0)
        {
            sb.Append("<section class=\"box\"><h2>Serviços e peças</h2>");
            sb.Append("<table><thead><tr><th>Item</th><th>Tipo</th><th>Situação</th><th class=\"dir\">Valor</th></tr></thead><tbody>");
            foreach (var i in itensParaMostrar)
                sb.Append($"<tr><td>{E(i.Descricao)}{(i.MotivoDeNaoFeito is null ? string.Empty : $"<br><i class=\"m\">{E(i.MotivoDeNaoFeito)}</i>")}</td>" +
                          $"<td>{E(i.Tipo)}</td><td>{E(i.Execucao)}</td><td class=\"dir\">{Dinheiro(i.Total)}</td></tr>");
            sb.Append("</tbody></table>");
            sb.Append($"<p class=\"total\">Total: {Dinheiro(os.Total)}");
            if (os.Saldo > 0) sb.Append($" · <b>Saldo: {Dinheiro(os.Saldo)}</b>");
            sb.Append("</p></section>");
        }

        // Garantias.
        if (garantias.Count > 0)
        {
            sb.Append("<section class=\"box\"><h2>Garantias</h2><ul>");
            foreach (var g in garantias)
                sb.Append($"<li>{E(g.Descricao)} — até {(g.Fim is null ? "—" : g.Fim.Value.ToString("dd/MM/yyyy", PtBr))}" +
                          $"{(g.FimKm is null ? string.Empty : $" ou {Num(g.FimKm)} km")}</li>");
            sb.Append("</ul></section>");
        }

        // Termos e aceites.
        var termo = os.DeliveryTermText;
        if (string.IsNullOrWhiteSpace(termo) && os.Status == ServiceOrderStatus.Delivered)
            termo = await _termos.TermoDeEntregaAsync(os, ct);
        if (!string.IsNullOrWhiteSpace(termo))
            sb.Append($"<section class=\"box termo\"><h2>Termo de entrega</h2><p>{E(termo)}</p></section>");

        if (aceites.Count > 0)
        {
            sb.Append("<section class=\"box\"><h2>Aceites</h2><table><thead><tr><th>Documento</th><th>Quem</th><th>Como</th><th>Quando</th></tr></thead><tbody>");
            foreach (var a in aceites)
                sb.Append($"<tr><td>{E(a.Kind.ToString())}</td><td>{E(a.SignerName)}</td><td>{E(a.Method.ToString())}</td>" +
                          $"<td>{a.AcceptedAt.ToString("dd/MM/yyyy HH:mm", PtBr)}</td></tr>");
            sb.Append("</tbody></table>");

            var assinatura = aceites.LastOrDefault(a => a.SignatureAttachmentId is not null);
            if (assinatura?.SignatureAttachmentId is { } anexoId)
            {
                var anexo = await _db.Attachments.AsNoTracking().FirstOrDefaultAsync(x => x.Id == anexoId, ct);
                var url = anexo is null ? null : _anexos.Url(anexo);
                if (url is not null) sb.Append($"<img class=\"ass\" src=\"{E(url)}\" alt=\"Assinatura\">");
            }
            sb.Append("</section>");
        }

        // Documento fiscal.
        if (os.FiscalDocumentType != FiscalDocumentType.None)
            sb.Append($"<section class=\"box\"><h2>Documento fiscal</h2><p>{E(os.FiscalDocumentType.ToString())} " +
                      $"{E(os.FiscalDocumentNumber)}{(os.FiscalDocumentIssuedAt is null ? string.Empty : $" · {os.FiscalDocumentIssuedAt.Value.ToString("dd/MM/yyyy", PtBr)}")}</p></section>");

        sb.Append("<footer class=\"m\">Documento gerado pelo Maré Auto. Confira os dados antes de assinar.</footer>");
        // Nenhum <script>: a impressão é disparada pelo próprio navegador (Ctrl+P / botão da tela).
        sb.Append("</body></html>");
        return sb.ToString();
    }

    /// <summary>CSS embutido: uma folha A4, cinzas suaves na tela e tinta econômica na impressão.</summary>
    private static string Estilo() => """
        <style>
          :root { color-scheme: light; }
          * { box-sizing: border-box; }
          body { margin: 0; padding: 24px; font: 14px/1.5 -apple-system, "Segoe UI", Roboto, Arial, sans-serif; color: #101828; background: #f9fafb; }
          h1 { font-size: 20px; margin: 0; }
          h2 { font-size: 13px; text-transform: uppercase; letter-spacing: .04em; color: #475467; margin: 0 0 8px; }
          p { margin: 0 0 6px; }
          .m { color: #475467; font-size: 12px; }
          .dir { text-align: right; }
          .os { font-size: 18px; font-weight: 700; margin: 0; }
          .cab { display: flex; justify-content: space-between; align-items: flex-start; gap: 16px;
                 padding-bottom: 12px; border-bottom: 2px solid #0e7490; margin-bottom: 16px; }
          .box { background: #fff; border: 1px solid #eaecf0; border-radius: 8px; padding: 14px; margin-bottom: 12px; }
          .grid2 { display: grid; grid-template-columns: 1fr 1fr; gap: 12px; margin-bottom: 12px; }
          table { width: 100%; border-collapse: collapse; margin-top: 8px; }
          th, td { text-align: left; padding: 6px 8px; border-bottom: 1px solid #eaecf0; vertical-align: top; }
          th { font-size: 11px; text-transform: uppercase; color: #475467; }
          .total { margin-top: 10px; font-size: 16px; font-weight: 600; text-align: right; }
          .termo p { font-size: 12px; color: #344054; }
          .ass { max-width: 260px; margin-top: 10px; border-bottom: 1px solid #98a2b3; }
          footer { margin-top: 16px; text-align: center; }
          ul { margin: 0; padding-left: 18px; }
          @media (max-width: 640px) { .grid2 { grid-template-columns: 1fr; } body { padding: 12px; } }
          @media print {
            body { background: #fff; padding: 0; font-size: 11pt; }
            .box { border: none; padding: 0 0 8px; margin-bottom: 8px; break-inside: avoid; }
            .cab { border-bottom: 1px solid #000; }
            table { break-inside: avoid; }
            @page { size: A4; margin: 14mm; }
          }
        </style>
        """;

    private static string Zona(string zona) => zona switch
    {
        "front_bumper" => "Para-choque dianteiro",
        "hood" => "Capô",
        "windshield" => "Para-brisa",
        "roof" => "Teto",
        "door_fl" => "Porta diant. esq.",
        "door_fr" => "Porta diant. dir.",
        "door_rl" => "Porta tras. esq.",
        "door_rr" => "Porta tras. dir.",
        "fender_fl" => "Para-lama diant. esq.",
        "fender_fr" => "Para-lama diant. dir.",
        "quarter_rl" => "Lateral tras. esq.",
        "quarter_rr" => "Lateral tras. dir.",
        "trunk" => "Tampa do porta-malas",
        "rear_bumper" => "Para-choque traseiro",
        "glass_left" => "Vidros esq.",
        "glass_right" => "Vidros dir.",
        "mirrors" => "Retrovisores",
        "wheels" => "Rodas",
        _ => zona,
    };

    private static string E(string? texto) => WebUtility.HtmlEncode(texto ?? string.Empty);

    private static string Num(int? valor) => valor is null ? "—" : valor.Value.ToString("N0", PtBr);

    private static string Dinheiro(decimal valor) => valor.ToString("C2", PtBr);
}
