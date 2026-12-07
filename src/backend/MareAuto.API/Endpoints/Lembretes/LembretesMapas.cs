using MareAuto.API.Common;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Lembretes;

/// <summary>
/// Entidade → DTO num lugar só: a fila, a criação e as ações devolvem o MESMO
/// <see cref="LembreteItem"/>, com os mesmos nomes de campo — o front tipa uma vez.
///
/// Cliente, veículo, usuário e número da OS são de OUTROS módulos (<c>clientes</c>, <c>veiculos</c>,
/// <c>equipe</c>, <c>os</c>) e a mensagem gerada é do <c>mensagens</c>. Tudo é lido pelo mesmo
/// <c>AppDbContext</c>, de uma vez por página (<see cref="CarregarAsync"/>) — nunca uma consulta por
/// linha, que numa fila de 20 cards seriam 100 idas ao banco.
/// </summary>
public static class LembretesMapas
{
    /// <summary>Tudo o que uma página da fila precisa dos outros módulos, carregado junto.</summary>
    /// <param name="Clientes">Clientes dos lembretes.</param>
    /// <param name="Veiculos">Veículos dos lembretes.</param>
    /// <param name="Usuarios">Nome do responsável.</param>
    /// <param name="Ordens">Número da OS de origem.</param>
    /// <param name="Mensagens">Horário agendado e motivo da supressão, por <c>OutboxMessageId</c>.</param>
    /// <param name="TelefoneCompleto">Quem tem <c>clientes.telefone_completo</c> vê o número inteiro.</param>
    /// <param name="HojeLocal">Hoje no fuso da oficina — base do "atrasado 3 dias".</param>
    /// <param name="Fuso">Fuso da oficina, para converter <c>DueAt</c> (UTC) em dia local.</param>
    public sealed record Contexto(
        IReadOnlyDictionary<Guid, Customer> Clientes,
        IReadOnlyDictionary<Guid, Vehicle> Veiculos,
        IReadOnlyDictionary<Guid, string> Usuarios,
        IReadOnlyDictionary<Guid, int> Ordens,
        IReadOnlyDictionary<Guid, (DateTime ScheduledFor, OutboxStatus Status, SuppressedReason? Motivo)> Mensagens,
        bool TelefoneCompleto,
        DateOnly HojeLocal,
        TimeZoneInfo Fuso)
    {
        public static Contexto Vazio(bool telefoneCompleto, TimeZoneInfo fuso) => new(
            new Dictionary<Guid, Customer>(), new Dictionary<Guid, Vehicle>(),
            new Dictionary<Guid, string>(), new Dictionary<Guid, int>(),
            new Dictionary<Guid, (DateTime, OutboxStatus, SuppressedReason?)>(),
            telefoneCompleto,
            DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso)),
            fuso);
    }

    /// <summary>Carrega de uma vez o que os lembretes informados referenciam em outros módulos.</summary>
    public static async Task<Contexto> CarregarAsync(AppDbContext db, IReadOnlyCollection<Reminder> lembretes,
        bool telefoneCompleto, TimeZoneInfo fuso, CancellationToken ct)
    {
        if (lembretes.Count == 0) return Contexto.Vazio(telefoneCompleto, fuso);

        var clienteIds = lembretes.Select(r => r.CustomerId).Distinct().ToList();
        var clientes = await db.Customers.AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var veiculoIds = lembretes.Where(r => r.VehicleId != null).Select(r => r.VehicleId!.Value).Distinct().ToList();
        Dictionary<Guid, Vehicle> veiculos = [];
        if (veiculoIds.Count > 0)
            veiculos = await db.Vehicles.AsNoTracking()
                .Where(v => veiculoIds.Contains(v.Id))
                .ToDictionaryAsync(v => v.Id, ct);

        var usuarioIds = lembretes.Where(r => r.AssignedUserId != null).Select(r => r.AssignedUserId!.Value).Distinct().ToList();
        Dictionary<Guid, string> usuarios = [];
        if (usuarioIds.Count > 0)
            usuarios = await db.AppUsers.AsNoTracking()
                .Where(u => usuarioIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        var osIds = lembretes.Where(r => r.ServiceOrderId != null).Select(r => r.ServiceOrderId!.Value).Distinct().ToList();
        Dictionary<Guid, int> ordens = [];
        if (osIds.Count > 0)
            ordens = await db.ServiceOrders.AsNoTracking()
                .Where(o => osIds.Contains(o.Id))
                .ToDictionaryAsync(o => o.Id, o => o.Number, ct);

        var mensagemIds = lembretes.Where(r => r.OutboxMessageId != null).Select(r => r.OutboxMessageId!.Value).Distinct().ToList();
        Dictionary<Guid, (DateTime, OutboxStatus, SuppressedReason?)> mensagens = [];
        if (mensagemIds.Count > 0)
            mensagens = await db.OutboxMessages.AsNoTracking()
                .Where(m => mensagemIds.Contains(m.Id))
                .Select(m => new { m.Id, m.ScheduledFor, m.Status, m.SuppressedReason })
                .ToDictionaryAsync(m => m.Id, m => (m.ScheduledFor, m.Status, m.SuppressedReason), ct);

        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso));

        return new Contexto(clientes, veiculos, usuarios, ordens, mensagens, telefoneCompleto, hoje, fuso);
    }

    public static LembreteItem Item(Reminder r, Contexto ctx)
    {
        var diaDoVencimento = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(r.DueAt, DateTimeKind.Utc), ctx.Fuso));
        var dias = diaDoVencimento.DayNumber - ctx.HojeLocal.DayNumber;

        DateTime? agendadaPara = null;
        SuppressedReason? supressao = null;
        if (r.OutboxMessageId is { } mensagemId && ctx.Mensagens.TryGetValue(mensagemId, out var mensagem))
        {
            if (mensagem.Status == OutboxStatus.Suppressed) supressao = mensagem.Motivo;
            else agendadaPara = mensagem.ScheduledFor;
        }

        return new LembreteItem(
            Id: r.Id,
            Tipo: r.Type,
            TipoRotulo: Rotulos.TipoDeLembrete(r.Type),
            Status: r.Status,
            StatusRotulo: Rotulos.StatusDoLembrete(r.Status),
            Canal: r.Channel,
            CanalRotulo: Rotulos.CanalDoLembrete(r.Channel),
            Vencimento: DateTime.SpecifyKind(r.DueAt, DateTimeKind.Utc),
            DiasAteVencer: dias,
            VencimentoRotulo: Rotulos.VencimentoDoLembrete(dias),
            Atrasado: r.NaFila && dias < 0,
            Motivo: r.Message,
            Cliente: Cliente(ctx.Clientes.GetValueOrDefault(r.CustomerId), ctx.TelefoneCompleto),
            Veiculo: Veiculo(r.VehicleId is { } v ? ctx.Veiculos.GetValueOrDefault(v) : null),
            Responsavel: r.AssignedUserId is { } u && ctx.Usuarios.TryGetValue(u, out var nome)
                ? new ResponsavelDoLembrete(u, nome)
                : null,
            OsId: r.ServiceOrderId,
            OsNumero: r.ServiceOrderId is { } os && ctx.Ordens.TryGetValue(os, out var numero) ? numero : null,
            AgendamentoId: r.AppointmentId,
            PlanoId: r.MaintenancePlanId,
            GarantiaId: r.ServiceWarrantyId,
            EnviadoEm: r.SentAt,
            MensagemId: r.OutboxMessageId,
            AgendadaPara: agendadaPara,
            MotivoSupressao: supressao,
            MotivoSupressaoRotulo: supressao is { } motivo ? Rotulos.MotivoDeSupressao(motivo) : null,
            PodeEnviar: PodeEnviar(r),
            CriadoEm: r.CreatedAt);
    }

    /// <summary>
    /// Há o que enviar? Precisa estar na fila, falar com o cliente e ser de um tipo que ESTE módulo
    /// despacha. <c>MileageUpdate</c> é tarefa interna; <c>QuoteFollowUp</c>, <c>ReadyNotCollected</c>
    /// e <c>ContactFollowUp</c> são disparados pelos módulos donos (<c>orcamento</c>, <c>os</c>,
    /// <c>radar</c>) — "enviar" aqui seria publicar evento de dono alheio.
    /// </summary>
    public static bool PodeEnviar(Reminder r) =>
        r.NaFila && r.FalaComOCliente && r.Type is
            ReminderType.MaintenanceDue or
            ReminderType.PostDeliveryFollowUp or
            ReminderType.WarrantyExpiring or
            ReminderType.Birthday or
            ReminderType.AppointmentReminder or
            ReminderType.Custom;

    public static ClienteDoLembrete? Cliente(Customer? c, bool telefoneCompleto) => c is null
        ? null
        : new ClienteDoLembrete(c.Id, c.NomeExibicao, telefoneCompleto ? c.Phone : null,
            Telefone.Mascarar(c.Phone), c.PhoneIsWhatsApp);

    public static VeiculoDoLembrete? Veiculo(Vehicle? v) => v is null
        ? null
        : new VeiculoDoLembrete(v.Id, v.Plate, v.PlacaFormatada, v.PlateFormat, v.Brand, v.Model,
            v.ModelFamily, v.ModelYear, v.CurrentMileage);
}
