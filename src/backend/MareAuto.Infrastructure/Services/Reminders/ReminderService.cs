using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reminders;

/// <inheritdoc cref="IReminderService"/>
public sealed class ReminderService : IReminderService
{
    /// <summary>Recorrência da preventiva: 30 dias por veículo (NOTIFICACOES §3, <c>43200/veículo</c>).</summary>
    public static readonly TimeSpan JanelaDaPreventiva = TimeSpan.FromDays(30);

    /// <summary>Recorrência da tarefa de odômetro: 6 meses por veículo (LEM-01).</summary>
    public static readonly TimeSpan JanelaDoOdometro = TimeSpan.FromDays(180);

    /// <summary>Teto de ids aceitos num <c>POST /api/lembretes/enviar-lote</c> (API §13).</summary>
    public const int MaximoPorLote = 100;

    /// <summary>Quanto para trás procurar a mensagem que o despachante acabou de gerar.</summary>
    private static readonly TimeSpan FolgaDoVinculo = TimeSpan.FromMinutes(5);

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly ConstrutorDeEventosDeLembrete _eventos;
    private readonly IActivityLogger _log;
    private readonly ILogger<ReminderService> _logger;
    private readonly TimeProvider _relogio;

    /// <summary>
    /// Chaves já usadas NESTE escopo. Duas mutações da mesma transação não enxergam as linhas uma da
    /// outra pelo banco (nada foi salvo ainda), então a memória segura a repetição dentro do lote —
    /// é a primeira das três camadas de dedupe descritas em <see cref="IReminderService"/>.
    /// </summary>
    private readonly HashSet<string> _chavesDoEscopo = new(StringComparer.Ordinal);

    public ReminderService(AppDbContext db, IUnitOfWork uow, ConstrutorDeEventosDeLembrete eventos,
        IActivityLogger log, ILogger<ReminderService> logger, TimeProvider? relogio = null)
    {
        _db = db;
        _uow = uow;
        _eventos = eventos;
        _log = log;
        _logger = logger;
        _relogio = relogio ?? TimeProvider.System;
    }

    private DateTime AgoraUtc => _relogio.GetUtcNow().UtcDateTime;

    // ───────────────────────── Nascimento com dedupe ─────────────────────────

    public async Task<Reminder?> GarantirAsync(NovoLembrete pedido, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pedido.DedupeKey))
            throw new ArgumentException("Lembrete automático sem DedupeKey: seria uma mensagem repetida esperando acontecer.",
                nameof(pedido));

        // Camada 1: o próprio lote.
        if (!_chavesDoEscopo.Add(pedido.DedupeKey)) return null;

        // Camada 2: o banco. IgnoreQueryFilters porque o job roda com o tenant recortado, mas o seed
        // e os testes chamam sem recorte — e aqui o tenant vem explícito no pedido.
        var jaExiste = await _db.Reminders.IgnoreQueryFilters()
            .AnyAsync(r => r.TenantId == pedido.TenantId && r.DedupeKey == pedido.DedupeKey, ct);
        if (jaExiste) return null;

        var lembrete = new Reminder
        {
            TenantId = pedido.TenantId,
            CustomerId = pedido.CustomerId,
            VehicleId = pedido.VehicleId,
            Type = pedido.Tipo,
            DueAt = DateTime.SpecifyKind(pedido.DueAtUtc, DateTimeKind.Utc),
            Channel = pedido.Canal,
            Status = ReminderStatus.Pending,
            MaintenancePlanId = pedido.MaintenancePlanId,
            ServiceOrderId = pedido.ServiceOrderId,
            AppointmentId = pedido.AppointmentId,
            QuoteId = pedido.QuoteId,
            ServiceWarrantyId = pedido.ServiceWarrantyId,
            Message = Corta(pedido.Mensagem),
            AssignedUserId = pedido.AssignedUserId,
            DedupeKey = pedido.DedupeKey,
        };

        _db.Reminders.Add(lembrete);

        // O evento vai na MESMA transação (NOTIFICACOES §7): se o INSERT do lembrete falhar — por
        // exemplo porque a camada 3 (índice único) barrou uma corrida —, nenhuma mensagem nasce.
        if (pedido.Evento is not null) _db.AddEvent(pedido.Evento);

        _log.Log(pedido.TenantId, null, ActivityLogger.AtorSistema,
            LembretesEventKeys.EntidadeLembrete, lembrete.Id, "lembrete.gerado",
            new { tipo = pedido.Tipo.ToString(), chave = pedido.DedupeKey, evento = pedido.Evento?.EventKey });

        return lembrete;
    }

    public async Task<IReadOnlyCollection<Guid>> EscoposNaJanelaAsync(Guid tenantId, ReminderType tipo,
        TimeSpan janela, DateTime agoraUtc, CancellationToken ct)
    {
        var desde = agoraUtc - janela;

        var doTipo = _db.Reminders.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && r.Type == tipo && r.CreatedAt >= desde);

        // O escopo depende do tipo: preventiva e odômetro são por VEÍCULO, pós-entrega por OS,
        // garantia e agendamento pela própria entidade, aniversário pelo cliente.
        var ids = tipo switch
        {
            ReminderType.MaintenanceDue or ReminderType.MileageUpdate =>
                await doTipo.Where(r => r.VehicleId != null).Select(r => r.VehicleId!.Value).ToListAsync(ct),
            ReminderType.PostDeliveryFollowUp =>
                await doTipo.Where(r => r.ServiceOrderId != null).Select(r => r.ServiceOrderId!.Value).ToListAsync(ct),
            ReminderType.WarrantyExpiring =>
                await doTipo.Where(r => r.ServiceWarrantyId != null).Select(r => r.ServiceWarrantyId!.Value).ToListAsync(ct),
            ReminderType.AppointmentReminder =>
                await doTipo.Where(r => r.AppointmentId != null).Select(r => r.AppointmentId!.Value).ToListAsync(ct),
            _ =>
                await doTipo.Select(r => r.CustomerId).ToListAsync(ct),
        };

        return ids.ToHashSet();
    }

    public Task<bool> LoteDoDiaJaRodouAsync(Guid tenantId, ReminderType tipo, DateTime inicioDoDiaUtc, CancellationToken ct) =>
        _db.Reminders.IgnoreQueryFilters()
            .AnyAsync(r => r.TenantId == tenantId && r.Type == tipo && r.CreatedAt >= inicioDoDiaUtc, ct);

    // ───────────────────────── Vínculo com a mensagem ─────────────────────────

    public async Task<IReadOnlyList<EnvioDeLembrete>> VincularMensagensAsync(Guid tenantId,
        IReadOnlyCollection<Guid> lembreteIds, CancellationToken ct)
    {
        if (lembreteIds.Count == 0) return [];

        var ids = lembreteIds.Distinct().ToList();
        var lembretes = await _db.Reminders.IgnoreQueryFilters()
            .Where(r => r.TenantId == tenantId && ids.Contains(r.Id))
            .ToListAsync(ct);

        if (lembretes.Count == 0) return [];

        // Uma consulta para o lote inteiro: as mensagens recém-criadas das entidades destes lembretes.
        var entidades = lembretes.Select(EntidadeDoEvento).Where(e => e != Guid.Empty).Distinct().ToList();

        // O corte de tempo sai do CreatedAt dos PRÓPRIOS lembretes, não do relógio injetado: lembrete
        // e mensagem nascem na mesma transação e carimbam o mesmo instante, então a comparação é
        // consistente mesmo quando o job roda com relógio controlado. É o que impede um lembrete
        // recorrente (preventiva, 30 dias) de se ligar à mensagem do ciclo anterior.
        var desde = lembretes.Min(r => r.CreatedAt) - FolgaDoVinculo;

        var mensagens = await _db.OutboxMessages.IgnoreQueryFilters()
            .Where(m => m.TenantId == tenantId
                        && m.EntityId != null && entidades.Contains(m.EntityId.Value)
                        && m.CreatedAt >= desde)
            .OrderByDescending(m => m.CreatedAt)
            .Select(m => new { m.Id, m.EventKey, m.EntityId, m.ScheduledFor, m.Status, m.SuppressedReason, m.Body })
            .ToListAsync(ct);

        var saida = new List<EnvioDeLembrete>(lembretes.Count);

        foreach (var lembrete in lembretes)
        {
            var chaveDoEvento = EventoDe(lembrete.Type);
            var entidade = EntidadeDoEvento(lembrete);
            var mensagem = chaveDoEvento is null
                ? null
                : mensagens.FirstOrDefault(m => m.EntityId == entidade && m.EventKey == chaveDoEvento);

            if (mensagem is null)
            {
                // Nada saiu: tarefa interna (km), evento sem regra no catálogo, ou canal só in-app.
                saida.Add(new EnvioDeLembrete(lembrete.Id, lembrete.Status));
                continue;
            }

            lembrete.OutboxMessageId ??= mensagem.Id;
            if (string.IsNullOrWhiteSpace(lembrete.Message)) lembrete.Message = Corta(mensagem.Body);

            if (mensagem.Status == OutboxStatus.Suppressed)
            {
                // SUPRIMIDA CONTINUA PENDENTE DE PROPÓSITO (sem consentimento, opt-out, teto semanal):
                // o cliente não recebeu nada, e quem resolve isso é um telefonema da recepção. Marcar
                // como "enviado" esconderia o problema justamente de quem pode consertá-lo.
                saida.Add(new EnvioDeLembrete(lembrete.Id, lembrete.Status, null, mensagem.SuppressedReason));
                continue;
            }

            if (lembrete.Status is ReminderStatus.Pending or ReminderStatus.Snoozed)
            {
                lembrete.Status = ReminderStatus.Sent;
                lembrete.SentAt = AgoraUtc;
            }

            saida.Add(new EnvioDeLembrete(lembrete.Id, lembrete.Status, mensagem.ScheduledFor));
        }

        return saida;
    }

    // ───────────────────────── Envio pedido por uma pessoa ─────────────────────────

    public async Task<IReadOnlyList<EnvioDeLembrete>> DespacharAsync(Guid tenantId,
        IReadOnlyCollection<Guid> lembreteIds, Guid? atorId, string? atorNome, CancellationToken ct)
    {
        if (lembreteIds.Count == 0) return [];

        var ids = lembreteIds.Distinct().Take(MaximoPorLote).ToList();
        var lembretes = await _db.Reminders
            .Where(r => r.TenantId == tenantId && ids.Contains(r.Id))
            .ToListAsync(ct);

        var falhas = new List<EnvioDeLembrete>();
        var despachados = new List<Guid>();

        foreach (var id in ids)
        {
            ct.ThrowIfCancellationRequested();

            var lembrete = lembretes.FirstOrDefault(r => r.Id == id);
            if (lembrete is null)
            {
                falhas.Add(new EnvioDeLembrete(id, ReminderStatus.Cancelled,
                    Erro: "Lembrete não encontrado.", Code: CodigosDeLembrete.NaoEncontrado));
                continue;
            }

            if (lembrete.Status is ReminderStatus.Done or ReminderStatus.Cancelled)
            {
                falhas.Add(new EnvioDeLembrete(id, lembrete.Status,
                    Erro: "Este lembrete já foi encerrado.", Code: CodigosDeLembrete.OperacaoInvalida));
                continue;
            }

            var (evento, erro) = await _eventos.ParaAsync(lembrete, atorId, ct);
            if (erro is not null || evento is null)
            {
                falhas.Add(new EnvioDeLembrete(id, lembrete.Status,
                    Erro: erro?.Mensagem ?? "Este lembrete não gera mensagem.",
                    Code: erro?.Code ?? CodigosDeLembrete.OperacaoInvalida));
                continue;
            }

            // Pedido HUMANO ignora dedupe e coalescência (NOTIFICACOES §5 item 6). Nunca ignora
            // opt-out nem consentimento — isso continua sendo decisão do despachante.
            var vars = new Dictionary<string, object?>(evento.Variables)
            {
                [DomainEventKeys.IgnorarDedupe] = true,
            };
            _db.AddEvent(ComVariaveis(evento, vars, atorId));

            _log.Log(tenantId, atorId, atorNome ?? ActivityLogger.AtorSistema,
                LembretesEventKeys.EntidadeLembrete, lembrete.Id, "lembrete.enviado",
                new { tipo = lembrete.Type.ToString(), evento = evento.EventKey });

            despachados.Add(lembrete.Id);
        }

        if (despachados.Count == 0)
        {
            _logger.LogDebug("Lembretes: nenhum dos {Pedidos} itens pedidos pôde ser enviado no tenant {TenantId}.",
                ids.Count, tenantId);
            return falhas;
        }

        // ÚNICO COMMIT DO MÓDULO FORA DO ENDPOINT, e está documentado na interface: o despachante
        // roda DENTRO do CommitAsync, então a OutboxMessage só existe depois dele — e é dela que saem
        // o "agendada para" e o motivo da supressão que API §13 manda devolver por item.
        await _uow.CommitAsync(ct);

        var resultados = await VincularMensagensAsync(tenantId, despachados, ct);
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation("Lembretes: {Enviados} enviado(s) e {Falhas} recusado(s) no tenant {TenantId}.",
            despachados.Count, falhas.Count, tenantId);

        return [.. resultados, .. falhas];
    }

    // ───────────────────────── Fila: criar, adiar, concluir, cancelar ─────────────────────────

    public async Task<(Reminder? Lembrete, LembreteErro? Erro)> CriarManualAsync(PedidoDeLembreteManual pedido, CancellationToken ct)
    {
        var cliente = await _db.Customers.AsNoTracking()
            .Where(c => c.TenantId == pedido.TenantId && c.Id == pedido.CustomerId)
            .Select(c => new { c.Id, c.Name, c.Phone, c.PhoneIsWhatsApp })
            .FirstOrDefaultAsync(ct);

        if (cliente is null)
            return (null, new LembreteErro(CodigosDeLembrete.NaoEncontrado, "Cliente não encontrado."));

        var mensagem = pedido.Mensagem?.Trim();
        var falaComOCliente = pedido.Canal is ReminderChannel.WhatsApp or ReminderChannel.Both;

        if (falaComOCliente && string.IsNullOrWhiteSpace(mensagem))
            return (null, new LembreteErro(CodigosDeLembrete.Validacao,
                "Escreva a mensagem que o cliente vai receber."));

        if (falaComOCliente && (!cliente.PhoneIsWhatsApp || Telefone.Normalizar(cliente.Phone) is null))
            return (null, new LembreteErro(CodigosDeLembrete.TelefoneInvalido,
                "O cliente não tem um telefone de WhatsApp válido. Escolha o canal \"Só tarefa interna\" ou atualize o cadastro."));

        if (pedido.VehicleId is { } veiculoId)
        {
            var doCliente = await _db.Vehicles.AsNoTracking()
                .AnyAsync(v => v.TenantId == pedido.TenantId && v.Id == veiculoId, ct);
            if (!doCliente)
                return (null, new LembreteErro(CodigosDeLembrete.NaoEncontrado, "Veículo não encontrado."));
        }

        var lembrete = new Reminder
        {
            TenantId = pedido.TenantId,
            CustomerId = pedido.CustomerId,
            VehicleId = pedido.VehicleId,
            Type = ReminderType.Custom,
            DueAt = DateTime.SpecifyKind(pedido.VencimentoUtc, DateTimeKind.Utc),
            Channel = pedido.Canal,
            Status = ReminderStatus.Pending,
            Message = Corta(mensagem),
            AssignedUserId = pedido.ResponsavelId,
        };
        // A chave é o id do próprio lembrete: dois lembretes diferentes para o mesmo cliente no mesmo
        // dia são legítimos quando foi uma PESSOA que pediu.
        lembrete.DedupeKey = ChavesDeLembrete.Manual(lembrete.Id);

        _db.Reminders.Add(lembrete);

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? ActivityLogger.AtorSistema,
            LembretesEventKeys.EntidadeLembrete, lembrete.Id, "lembrete.criado",
            new { clienteId = pedido.CustomerId, canal = pedido.Canal.ToString(), vencimento = lembrete.DueAt });

        return (lembrete, null);
    }

    public async Task<(Reminder? Lembrete, LembreteErro? Erro)> AdiarAsync(Guid tenantId, Guid id, int dias,
        Guid? atorId, string? atorNome, CancellationToken ct)
    {
        if (dias is < 1 or > 365)
            return (null, new LembreteErro(CodigosDeLembrete.Validacao, "Informe de 1 a 365 dias para adiar."));

        var (lembrete, erro) = await ParaMutarAsync(tenantId, id, ct);
        if (erro is not null) return (null, erro);

        var antes = lembrete!.DueAt;
        lembrete.DueAt = lembrete.DueAt.AddDays(dias);
        lembrete.Status = ReminderStatus.Snoozed;

        _log.Log(tenantId, atorId, atorNome ?? ActivityLogger.AtorSistema,
            LembretesEventKeys.EntidadeLembrete, lembrete.Id, "lembrete.adiado",
            new { dias, de = antes, para = lembrete.DueAt });

        return (lembrete, null);
    }

    public async Task<(Reminder? Lembrete, LembreteErro? Erro)> ConcluirAsync(Guid tenantId, Guid id,
        Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var (lembrete, erro) = await ParaMutarAsync(tenantId, id, ct, aceitarEnviado: true);
        if (erro is not null) return (null, erro);

        lembrete!.Status = ReminderStatus.Done;

        _log.Log(tenantId, atorId, atorNome ?? ActivityLogger.AtorSistema,
            LembretesEventKeys.EntidadeLembrete, lembrete.Id, "lembrete.concluido",
            new { tipo = lembrete.Type.ToString() });

        return (lembrete, null);
    }

    public async Task<(Reminder? Lembrete, LembreteErro? Erro)> CancelarAsync(Guid tenantId, Guid id, string? motivo,
        Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var (lembrete, erro) = await ParaMutarAsync(tenantId, id, ct, aceitarEnviado: true);
        if (erro is not null) return (null, erro);

        lembrete!.Status = ReminderStatus.Cancelled;

        _log.Log(tenantId, atorId, atorNome ?? ActivityLogger.AtorSistema,
            LembretesEventKeys.EntidadeLembrete, lembrete.Id, "lembrete.cancelado",
            new { tipo = lembrete.Type.ToString(), motivo });

        return (lembrete, null);
    }

    // ───────────────────────── Apoio ─────────────────────────

    private async Task<(Reminder? Lembrete, LembreteErro? Erro)> ParaMutarAsync(Guid tenantId, Guid id,
        CancellationToken ct, bool aceitarEnviado = false)
    {
        var lembrete = await _db.Reminders.FirstOrDefaultAsync(r => r.TenantId == tenantId && r.Id == id, ct);
        if (lembrete is null)
            return (null, new LembreteErro(CodigosDeLembrete.NaoEncontrado, "Lembrete não encontrado."));

        if (lembrete.Status is ReminderStatus.Done or ReminderStatus.Cancelled)
            return (null, new LembreteErro(CodigosDeLembrete.OperacaoInvalida, "Este lembrete já foi encerrado."));

        if (!aceitarEnviado && lembrete.Status == ReminderStatus.Sent)
            return (null, new LembreteErro(CodigosDeLembrete.OperacaoInvalida,
                "A mensagem deste lembrete já foi gerada. Conclua ou cancele o lembrete."));

        return (lembrete, null);
    }

    /// <summary>Entidade do evento de cada tipo — é por ela que a <c>OutboxMessage</c> é encontrada.</summary>
    private static Guid EntidadeDoEvento(Reminder r) => r.Type switch
    {
        ReminderType.MaintenanceDue => r.MaintenancePlanId ?? Guid.Empty,
        ReminderType.PostDeliveryFollowUp => r.ServiceOrderId ?? Guid.Empty,
        ReminderType.WarrantyExpiring => r.ServiceWarrantyId ?? Guid.Empty,
        ReminderType.AppointmentReminder => r.AppointmentId ?? Guid.Empty,
        ReminderType.Birthday => r.CustomerId,
        // Mensagem avulsa: a entidade é a OS quando há uma, senão o cliente (ver
        // ServiceOrderManualMessageEvent).
        ReminderType.Custom => r.ServiceOrderId ?? r.CustomerId,
        _ => Guid.Empty,
    };

    /// <summary>Chave do evento de cada tipo; <c>null</c> para quem não gera mensagem.</summary>
    private static string? EventoDe(ReminderType tipo) => tipo switch
    {
        ReminderType.MaintenanceDue => LembretesEventKeys.MaintenanceDue,
        ReminderType.PostDeliveryFollowUp => LembretesEventKeys.PostDeliveryFollowUp,
        ReminderType.WarrantyExpiring => LembretesEventKeys.WarrantyExpiring,
        ReminderType.AppointmentReminder => LembretesEventKeys.AppointmentReminder24h,
        ReminderType.Birthday => LembretesEventKeys.CustomerBirthday,
        ReminderType.Custom => ServiceOrderManualMessageEvent.Key,
        _ => null,
    };

    /// <summary>
    /// Mesmo evento com outras variáveis e com o ator preenchido. <c>Variables</c> e <c>ActorId</c>
    /// são <c>init</c> na base <c>DomainEvent</c>, então o <c>with</c> funciona em qualquer record de
    /// qualquer módulo sem este módulo conhecer o tipo concreto.
    /// </summary>
    private static IDomainEvent ComVariaveis(IDomainEvent evento, IReadOnlyDictionary<string, object?> vars, Guid? atorId) =>
        evento is DomainEvent concreto
            ? concreto with { Variables = vars, ActorId = atorId ?? concreto.ActorId }
            : evento;

    private static string? Corta(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return null;
        var limpo = texto.Trim();
        return limpo.Length <= Reminder.TamanhoMaximoDaMensagem
            ? limpo
            : limpo[..(Reminder.TamanhoMaximoDaMensagem - 1)].TrimEnd() + "…";
    }
}
