using MareAuto.API.Common;
using MareAuto.API.Endpoints.Os;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Execution;

namespace MareAuto.API.Endpoints.Execucao;

/// <summary>
/// Entidade → DTO num lugar só. Reaproveita <see cref="OsMapas"/> para cliente, veículo, usuário e
/// <c>OsResumo</c>: o pátio, a lista de OS e o detalhe devolvem os MESMOS objetos de API §0, então o
/// front tipa uma vez (<c>lib/api/types.ts</c>) e usa em todas as telas.
/// </summary>
public static class ExecucaoMapas
{
    public static CronometroDto Cronometro(WorkLog? aberto, int minutosAcumulados, DateTime agora) =>
        new(aberto is not null, aberto?.StartedAt, minutosAcumulados);

    public static PatioCardDto Card(PatioService.Card card, bool telefoneCompleto, string? fotoDoCarro = null,
        string? avatarDoMecanico = null)
    {
        var os = OsMapas.Resumo(card.Os, card.Cliente, card.Veiculo, card.Mecanico, telefoneCompleto,
            fotoDoCarro: fotoDoCarro, avatarDoMecanico: avatarDoMecanico);
        return new PatioCardDto(
            os,
            card.AcaoPrimaria,
            Rotulos.AcaoDoPatio(card.AcaoPrimaria),
            new CronometroDto(card.Cronometro is not null, card.Cronometro?.StartedAt, card.MinutosAcumulados),
            new ItensResumoDto(card.ItensTotal, card.ItensConcluidos, card.ItensBloqueados),
            new PedidosPecaResumoDto(card.Pedidos.Abertos, card.Pedidos.Bloqueantes),
            card.Os.CustomerComplaint,
            card.Veiculo?.CurrentMileage);
    }

    public static CargaDto Carga(PatioService.Carga c) => new(c.MecanicoId, c.Nome, c.Cor, c.Abertas, c.EmExecucao);

    public static ApontamentoDto Apontamento(WorkLog w, string? nomeDoUsuario, DateTime agora) => new(
        w.Id,
        w.QuoteItemId,
        w.UserId,
        nomeDoUsuario,
        w.Type,
        Rotulos.TipoDeApontamento(w.Type),
        w.Source,
        Rotulos.OrigemDoApontamento(w.Source),
        w.StartedAt,
        w.EndedAt,
        // Apontamento aberto mostra o decorrido: zero num cronômetro rodando confundiria.
        w.EstaAberto ? w.MinutosDecorridos(agora) : w.Minutes,
        w.EstaAberto,
        w.PauseReason,
        w.PauseReason is { } motivo ? Rotulos.MotivoDePausa(motivo) : null,
        w.Notes);

    public static ItemDeExecucaoDto Item(ExecucaoBridge.ItemDaExecucao i, int minutosApontados) => new(
        i.Id,
        i.Round,
        i.Tipo,
        i.Origem,
        i.Descricao,
        i.Explicacao,
        i.Urgencia,
        i.Aprovacao,
        i.Execucao,
        Rotulos.StatusDeExecucao(i.Execucao),
        i.MotivoBloqueio,
        i.MotivoBloqueio is null ? null : Rotulos.MotivoDeBloqueio(i.MotivoBloqueio),
        i.MotivoSkip,
        i.ExecutorId,
        i.MinutosEstimados,
        minutosApontados,
        i.Quantidade);

    public static PedidoDePecaDto Pedido(PartRequest p, int? osNumero, string? solicitante, string? atendidoPor,
        Vehicle? veiculo = null, string? clienteNome = null) => new(
        p.Id,
        p.ServiceOrderId,
        osNumero,
        p.QuoteItemId,
        p.PartId,
        p.Description,
        p.Quantity,
        p.Urgency,
        Rotulos.UrgenciaDePedido(p.Urgency),
        p.Status,
        Rotulos.StatusDePedido(p.Status),
        p.ExpectedAt,
        p.SupplierNote,
        p.RequestedById,
        solicitante,
        p.HandledById,
        atendidoPor,
        p.HandledAt,
        p.CreatedAt,
        OsMapas.Veiculo(veiculo),
        clienteNome);

    public static ItemDeChecklistDto ItemDeChecklist(ChecklistItem item, ChecklistResult? resultado)
    {
        var estado = resultado?.State ?? ChecklistState.NotChecked;
        var achado = estado is ChecklistState.Attention or ChecklistState.Replace;
        return new ItemDeChecklistDto(
            item.Id,
            item.Label,
            item.Group,
            item.SortOrder,
            item.MaintenanceTypeId,
            item.SuggestedCatalogItemId,
            item.TirePosition,
            item.TirePosition is null ? null : Rotulos.PosicaoDePneu(item.TirePosition),
            resultado?.Id,
            estado,
            Rotulos.EstadoDeChecklist(estado),
            resultado?.Note,
            resultado?.TwiOk,
            resultado?.PressurePsi,
            resultado?.CheckedAt,
            resultado?.CheckedById,
            resultado?.AddedToQuoteItemId,
            achado && item.PodeVirarOrcamento && resultado?.AddedToQuoteItemId is null);
    }

    public static ChecklistDaOsDto Checklist(ChecklistDaOs c) => new(
        c.Template.Id,
        c.Template.Name,
        c.Template.Kind,
        Rotulos.TipoDeChecklist(c.Template.Kind),
        c.Template.IsDefault,
        c.Template.IsRequiredOnReady,
        c.Respondidos,
        c.Total,
        c.Progresso,
        c.Template.Items
            .OrderBy(i => i.SortOrder)
            .Select(i => ItemDeChecklist(i, c.Resultados.GetValueOrDefault(i.Id)))
            .ToList());

    public static PreProntoDto PrePronto(PreConferenciaDePronto p) => new(
        p.PodeMarcar,
        p.Motivos,
        p.ItensAprovados,
        p.ItensEmAberto,
        p.PedidosDePecaAbertos,
        p.ChecklistPendente,
        p.CronometrosAbertos,
        p.ExigeFotoDepois,
        p.TemFotoDepois,
        p.AutonomiaDoNivel,
        p.NivelNome);

    public static FotoDaEtapaDto Foto(Attachment a, string? url) => new(
        a.Id, a.Stage, a.Slot, url, a.Caption, a.VisibleToCustomer, a.TakenAt ?? a.CreatedAt);

    public static ChecklistTemplateDto Template(ChecklistTemplate t) => new(
        t.Id,
        t.Name,
        t.Kind,
        Rotulos.TipoDeChecklist(t.Kind),
        t.IsDefault,
        t.IsRequiredOnReady,
        t.IsActive,
        t.IsSystemDefault,
        t.SortOrder,
        t.Items.OrderBy(i => i.SortOrder).Select(i => new ChecklistTemplateItemDto(
            i.Id, i.Label, i.Group, i.SortOrder, i.MaintenanceTypeId, i.SuggestedCatalogItemId, i.TirePosition)).ToList());

    // ───────────────────────── leitura de enum vindo do corpo ─────────────────────────

    /// <summary>
    /// Enum do corpo JSON: aceita o valor canônico (<c>Work</c>) e ignora caixa. Valor desconhecido
    /// devolve <c>null</c>, e o endpoint responde 400 dizendo quais existem — não assume um padrão
    /// silencioso, porque "tipo errado" e "tipo ausente" pedem respostas diferentes.
    /// </summary>
    public static T? Enum<T>(string? valor) where T : struct, Enum =>
        System.Enum.TryParse<T>(valor, ignoreCase: true, out var v) ? v : null;

    /// <summary>Valores válidos de um enum, em texto, para a mensagem de erro.</summary>
    public static string Valores<T>() where T : struct, Enum => string.Join(", ", System.Enum.GetNames<T>());
}
