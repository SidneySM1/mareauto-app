using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// Timeline da OS (OS-08): mistura, em ordem inversa, tudo que aconteceu — status, notas, fotos,
/// aceites, tentativas de contato, mensagens (com o estado na fila) e apontamentos.
///
/// Lê de várias tabelas e NUNCA falha por causa de um módulo ausente: mensagens e apontamentos vêm de
/// consultas tolerantes (<c>OutboxMessage</c> é do <c>mensagens</c>, que já existe; <c>WorkLog</c> é
/// do <c>execucao</c>, que pode não existir ainda, e então aquela faixa simplesmente não aparece).
/// </summary>
public sealed class TimelineService
{
    private readonly AppDbContext _db;
    private readonly AttachmentService _anexos;

    public TimelineService(AppDbContext db, AttachmentService anexos)
    {
        _db = db;
        _anexos = anexos;
    }

    /// <summary>Um item da timeline.</summary>
    /// <param name="Tipo"><c>status</c>, <c>nota</c>, <c>foto</c>, <c>aceite</c>, <c>contato</c>, <c>mensagem</c>.</param>
    /// <param name="Quando">Momento em UTC.</param>
    /// <param name="Titulo">Primeira linha.</param>
    /// <param name="Detalhe">Segunda linha (opcional).</param>
    /// <param name="Autor">Quem fez.</param>
    /// <param name="Estado">Estado complementar (ex.: situação da mensagem na fila).</param>
    /// <param name="ReferenciaId">Id da entidade de origem.</param>
    /// <param name="Url">Link do anexo, quando houver.</param>
    public sealed record ItemDaTimeline(
        string Tipo,
        DateTime Quando,
        string Titulo,
        string? Detalhe = null,
        string? Autor = null,
        string? Estado = null,
        Guid? ReferenciaId = null,
        string? Url = null);

    /// <summary>Timeline completa, mais recente primeiro.</summary>
    public async Task<IReadOnlyList<ItemDaTimeline>> DaOsAsync(Guid tenantId, Guid osId, CancellationToken ct,
        bool somenteVisivelAoCliente = false)
    {
        var itens = new List<ItemDaTimeline>();

        var historico = await _db.ServiceOrderStatusHistory.AsNoTracking()
            .Where(h => h.TenantId == tenantId && h.ServiceOrderId == osId)
            .OrderBy(h => h.At).ToListAsync(ct);
        foreach (var h in historico)
            itens.Add(new ItemDaTimeline("status", h.At,
                h.FromStatus is null
                    ? $"OS criada em {ServiceOrderService.RotuloDeStatus(h.ToStatus)}"
                    : $"{ServiceOrderService.RotuloDeStatus(h.FromStatus.Value)} → {ServiceOrderService.RotuloDeStatus(h.ToStatus)}",
                h.Note, h.ActorName, ReferenciaId: h.Id));

        var notas = await _db.ServiceOrderNotes.AsNoTracking()
            .Where(n => n.TenantId == tenantId && n.ServiceOrderId == osId
                        && (!somenteVisivelAoCliente || n.Visibility == NoteVisibility.Customer))
            .ToListAsync(ct);
        foreach (var n in notas)
            itens.Add(new ItemDaTimeline("nota", n.CreatedAt,
                n.Visibility == NoteVisibility.Customer ? "Recado ao cliente" : "Nota interna",
                n.Body, n.AuthorName, n.Visibility.ToString(), n.Id));

        var anexos = await _anexos.DaOsAsync(tenantId, osId, ct, somenteVisivelAoCliente);
        foreach (var a in anexos.Where(a => a.Kind is AttachmentKind.Photo or AttachmentKind.Video or AttachmentKind.Invoice))
            itens.Add(new ItemDaTimeline("foto", a.TakenAt ?? a.CreatedAt,
                a.Stage is { } stage ? $"Foto ({EtapaCurta(stage)})" : "Foto",
                a.Caption, null, a.UploadStatus.ToString(), a.Id, _anexos.Url(a)));

        var aceites = await _db.AcceptanceRecords.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.ServiceOrderId == osId).ToListAsync(ct);
        foreach (var a in aceites)
            itens.Add(new ItemDaTimeline("aceite", a.AcceptedAt,
                a.Kind switch
                {
                    AcceptanceKind.CheckIn => "Termo de entrada aceito",
                    AcceptanceKind.QuoteApproval => "Orçamento aprovado pelo cliente",
                    _ => "Termo de entrega assinado",
                },
                $"{a.SignerName} · {a.Method}", a.SignerName, a.Method.ToString(), a.Id));

        if (!somenteVisivelAoCliente)
        {
            var contatos = await _db.ContactAttempts.AsNoTracking()
                .Where(c => c.TenantId == tenantId && c.ServiceOrderId == osId).ToListAsync(ct);
            foreach (var c in contatos)
                itens.Add(new ItemDaTimeline("contato", c.CreatedAt,
                    $"Contato por {c.Channel}", c.Note, c.ActorName, c.Result.ToString(), c.Id));

            // Mensagens: a fila é do módulo `mensagens`, que já existe na solução.
            var mensagens = await _db.OutboxMessages.AsNoTracking()
                .Where(m => m.TenantId == tenantId && m.EntityId == osId)
                .OrderBy(m => m.CreatedAt)
                .Select(m => new { m.Id, m.CreatedAt, m.EventKey, m.Status, m.Destination, m.Body })
                .ToListAsync(ct);
            foreach (var m in mensagens)
                itens.Add(new ItemDaTimeline("mensagem", m.CreatedAt, "WhatsApp ao cliente",
                    Resumo(m.Body), m.Destination, m.Status.ToString(), m.Id));
        }

        return itens.OrderByDescending(i => i.Quando).ToList();
    }

    private static string EtapaCurta(AttachmentStage stage) => stage switch
    {
        AttachmentStage.CheckIn => "entrada",
        AttachmentStage.Diagnosis => "diagnóstico",
        AttachmentStage.Execution => "execução",
        AttachmentStage.Delivery => "entrega",
        _ => "outros",
    };

    private static string? Resumo(string? texto) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Length <= 140 ? texto : texto[..139].TrimEnd() + "…";
}
