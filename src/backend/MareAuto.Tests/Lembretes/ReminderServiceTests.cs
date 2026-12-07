using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Reminders;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Lembretes;

/// <summary>
/// O coração do módulo: DEDUPE. Um lembrete duplicado é uma mensagem duplicada no WhatsApp do
/// cliente, e estes testes cobrem as três camadas separadamente (memória do escopo, consulta,
/// índice único) — porque cada uma pega um cenário que as outras não pegam.
/// </summary>
public sealed class ReminderServiceTests
{
    private static NovoLembrete Pedido(Guid tenantId, Guid clienteId, Guid veiculoId, string chave,
        IDomainEvent? evento = null) =>
        new(tenantId, ReminderType.MaintenanceDue, clienteId, LembretesBanco.AgoraUtc, chave,
            ReminderChannel.Both, "Troca de óleo — vencida", evento, VehicleId: veiculoId,
            MaintenancePlanId: Guid.CreateVersion7());

    // ───────────────────────── Camada 1: memória do escopo ─────────────────────────

    [Fact]
    public async Task GarantirAsync_MesmaChaveDuasVezesNoMesmoLote_CriaUmaLinhaSo()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var chave = ChavesDeLembrete.Preventiva(banco.VeiculoId, new DateOnly(2026, 12, 6));

        var primeiro = await s.Lembretes.GarantirAsync(Pedido(banco.TenantId, banco.ClienteId, banco.VeiculoId, chave), default);
        var segundo = await s.Lembretes.GarantirAsync(Pedido(banco.TenantId, banco.ClienteId, banco.VeiculoId, chave), default);

        Assert.NotNull(primeiro);
        Assert.Null(segundo);

        await s.Uow.CommitAsync(default);
        Assert.Equal(1, await db.Reminders.CountAsync());
    }

    [Fact]
    public async Task GarantirAsync_SegundoPedidoNaoPublicaEvento()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var chave = ChavesDeLembrete.PosEntrega(Guid.CreateVersion7());

        var evento = new PostDeliveryFollowUpEvent(banco.TenantId, Guid.CreateVersion7(), banco.ClienteId, 1, "Civic 2008", "ABC-1D23");
        await s.Lembretes.GarantirAsync(Pedido(banco.TenantId, banco.ClienteId, banco.VeiculoId, chave, evento), default);
        await s.Lembretes.GarantirAsync(Pedido(banco.TenantId, banco.ClienteId, banco.VeiculoId, chave, evento), default);
        await s.Uow.CommitAsync(default);

        Assert.Equal(1, s.Despachante.Quantos(PostDeliveryFollowUpEvent.Key));
    }

    // ───────────────────────── Camada 2: consulta ─────────────────────────

    [Fact]
    public async Task GarantirAsync_ChaveJaNoBanco_DeEscopoNovo_NaoDuplica()
    {
        using var banco = new LembretesBanco();
        var chave = ChavesDeLembrete.Preventiva(banco.VeiculoId, new DateOnly(2026, 12, 6));

        using (var db1 = banco.Novo())
        {
            var s1 = banco.Montar(db1);
            await s1.Lembretes.GarantirAsync(Pedido(banco.TenantId, banco.ClienteId, banco.VeiculoId, chave), default);
            await s1.Uow.CommitAsync(default);
        }

        // Escopo NOVO: a memória do primeiro não existe mais — quem barra agora é a consulta.
        using var db2 = banco.Novo();
        var s2 = banco.Montar(db2);
        var repetido = await s2.Lembretes.GarantirAsync(Pedido(banco.TenantId, banco.ClienteId, banco.VeiculoId, chave), default);

        Assert.Null(repetido);
        Assert.Equal(1, await db2.Reminders.CountAsync());
    }

    [Fact]
    public async Task EscoposNaJanelaAsync_TrazOVeiculoDentroENaoOForaDaJanela()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        await s.Lembretes.GarantirAsync(Pedido(banco.TenantId, banco.ClienteId, banco.VeiculoId,
            ChavesDeLembrete.Preventiva(banco.VeiculoId, new DateOnly(2026, 12, 6))), default);
        await s.Uow.CommitAsync(default);

        // `BaseEntity.CreatedAt` nasce do relógio REAL, e a janela abaixo é medida do relógio FIXO
        // do teste. Sem alinhar os dois, o teste passava enquanto a data real estivesse antes de
        // `AgoraUtc + 1 dia` e começava a falhar sozinho depois — foi o que aconteceu em 07/12/2026.
        // Alinhar aqui é o certo: o que se mede é a JANELA, não o relógio da máquina.
        foreach (var r in db.Reminders) r.CreatedAt = LembretesBanco.AgoraUtc;
        await db.SaveChangesAsync();

        var dentro = await s.Lembretes.EscoposNaJanelaAsync(banco.TenantId, ReminderType.MaintenanceDue,
            ReminderService.JanelaDaPreventiva, LembretesBanco.AgoraUtc.AddDays(29), default);
        var fora = await s.Lembretes.EscoposNaJanelaAsync(banco.TenantId, ReminderType.MaintenanceDue,
            ReminderService.JanelaDaPreventiva, LembretesBanco.AgoraUtc.AddDays(31), default);

        Assert.Contains(banco.VeiculoId, dentro);
        Assert.Empty(fora);
    }

    [Fact]
    public async Task EscoposNaJanelaAsync_OlhaOTipoEOEscopoCerto()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = Guid.CreateVersion7();

        await s.Lembretes.GarantirAsync(Pedido(banco.TenantId, banco.ClienteId, banco.VeiculoId,
            ChavesDeLembrete.Preventiva(banco.VeiculoId, new DateOnly(2026, 12, 6))), default);
        await s.Lembretes.GarantirAsync(new NovoLembrete(
            banco.TenantId, ReminderType.PostDeliveryFollowUp, banco.ClienteId, LembretesBanco.AgoraUtc,
            ChavesDeLembrete.PosEntrega(osId), ReminderChannel.WhatsApp, "Retorno", Evento: null,
            ServiceOrderId: osId), default);
        await s.Uow.CommitAsync(default);

        var preventiva = await s.Lembretes.EscoposNaJanelaAsync(banco.TenantId, ReminderType.MaintenanceDue,
            ReminderService.JanelaDaPreventiva, LembretesBanco.AgoraUtc, default);
        var posEntrega = await s.Lembretes.EscoposNaJanelaAsync(banco.TenantId, ReminderType.PostDeliveryFollowUp,
            ReminderService.JanelaDaPreventiva, LembretesBanco.AgoraUtc, default);

        // Preventiva é por VEÍCULO; pós-entrega é por OS. Trocar um pelo outro silenciaria o lembrete.
        Assert.Equal([banco.VeiculoId], preventiva);
        Assert.Equal([osId], posEntrega);
    }

    // ───────────────────────── Camada 3: índice único ─────────────────────────

    [Fact]
    public async Task IndiceUnico_BarraChaveRepetidaNoMesmoTenant()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var chave = ChavesDeLembrete.Garantia(Guid.CreateVersion7());

        // Insere passando POR CIMA do serviço: é o que uma corrida entre dois processos produz.
        db.Reminders.Add(Linha(banco.TenantId, banco.ClienteId, chave));
        await db.SaveChangesAsync();

        db.Reminders.Add(Linha(banco.TenantId, banco.ClienteId, chave));
        await Assert.ThrowsAsync<DbUpdateException>(() => db.SaveChangesAsync());
    }

    [Fact]
    public async Task IndiceUnico_MesmaChaveEmTenantsDiferentes_EhPermitida()
    {
        using var banco = new LembretesBanco();
        using var db = banco.NovoSemTenant();
        var chave = ChavesDeLembrete.Garantia(Guid.CreateVersion7());

        db.Reminders.Add(Linha(banco.TenantId, banco.ClienteId, chave));
        db.Reminders.Add(Linha(banco.OutroTenantId, Guid.CreateVersion7(), chave));
        await db.SaveChangesAsync();

        Assert.Equal(2, await db.Reminders.IgnoreQueryFilters().CountAsync());
    }

    private static Reminder Linha(Guid tenantId, Guid clienteId, string chave) => new()
    {
        TenantId = tenantId,
        CustomerId = clienteId,
        Type = ReminderType.WarrantyExpiring,
        DueAt = LembretesBanco.AgoraUtc,
        Channel = ReminderChannel.Both,
        Status = ReminderStatus.Pending,
        DedupeKey = chave,
    };

    // ───────────────────────── Vínculo com a mensagem ─────────────────────────

    [Fact]
    public async Task VincularMensagensAsync_MensagemNaFila_MarcaEnviadoEGuardaAgendamento()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = Guid.CreateVersion7();

        var lembrete = await s.Lembretes.GarantirAsync(new NovoLembrete(
            banco.TenantId, ReminderType.PostDeliveryFollowUp, banco.ClienteId, LembretesBanco.AgoraUtc,
            ChavesDeLembrete.PosEntrega(osId), ReminderChannel.WhatsApp, "Retorno pós-entrega",
            new PostDeliveryFollowUpEvent(banco.TenantId, osId, banco.ClienteId, 1234, "Civic 2008", "ABC-1D23"),
            ServiceOrderId: osId), default);

        await s.Uow.CommitAsync(default);
        var resultados = await s.Lembretes.VincularMensagensAsync(banco.TenantId, [lembrete!.Id], default);
        await db.SaveChangesAsync();

        var envio = Assert.Single(resultados);
        Assert.Equal(ReminderStatus.Sent, envio.Status);
        Assert.Equal(s.Despachante.AgendadaPara, envio.AgendadaPara);
        Assert.Null(envio.MotivoSupressao);

        var gravado = await db.Reminders.AsNoTracking().FirstAsync(r => r.Id == lembrete.Id);
        Assert.Equal(ReminderStatus.Sent, gravado.Status);
        Assert.NotNull(gravado.SentAt);
        Assert.NotNull(gravado.OutboxMessageId);
    }

    [Fact]
    public async Task VincularMensagensAsync_MensagemSuprimida_ContinuaNaFilaComMotivo()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        // Cliente sem opt-in: o despachante real suprime por NoConsent e o lembrete tem de SOBRAR
        // na fila, para a recepção resolver por telefone.
        var s = banco.Montar(db, suprimir: SuppressedReason.NoConsent);
        var osId = Guid.CreateVersion7();

        var lembrete = await s.Lembretes.GarantirAsync(new NovoLembrete(
            banco.TenantId, ReminderType.PostDeliveryFollowUp, banco.ClienteId, LembretesBanco.AgoraUtc,
            ChavesDeLembrete.PosEntrega(osId), ReminderChannel.WhatsApp, "Retorno pós-entrega",
            new PostDeliveryFollowUpEvent(banco.TenantId, osId, banco.ClienteId, 1234, "Civic 2008", "ABC-1D23"),
            ServiceOrderId: osId), default);

        await s.Uow.CommitAsync(default);
        var resultados = await s.Lembretes.VincularMensagensAsync(banco.TenantId, [lembrete!.Id], default);
        await db.SaveChangesAsync();

        var envio = Assert.Single(resultados);
        Assert.Equal(ReminderStatus.Pending, envio.Status);
        Assert.Equal(SuppressedReason.NoConsent, envio.MotivoSupressao);
        Assert.Null(envio.AgendadaPara);

        var gravado = await db.Reminders.AsNoTracking().FirstAsync(r => r.Id == lembrete.Id);
        Assert.Equal(ReminderStatus.Pending, gravado.Status);
        Assert.NotNull(gravado.OutboxMessageId);
        Assert.Null(gravado.SentAt);
    }

    // ───────────────────────── Envio pedido por uma pessoa ─────────────────────────

    [Fact]
    public async Task DespacharAsync_LembreteManual_PublicaMensagemAvulsaIgnorandoDedupe()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo(usuarioId: Guid.CreateVersion7());
        var s = banco.Montar(db);

        var (lembrete, erro) = await s.Lembretes.CriarManualAsync(new PedidoDeLembreteManual(
            banco.TenantId, banco.ClienteId, LembretesBanco.AgoraUtc.AddDays(1),
            ReminderChannel.WhatsApp, "A peça chegou, quer agendar?"), default);
        Assert.Null(erro);
        await s.Uow.CommitAsync(default);

        var resultados = await s.Lembretes.DespacharAsync(banco.TenantId, [lembrete!.Id], null, "Recepção", default);

        var envio = Assert.Single(resultados);
        Assert.Null(envio.Code);
        Assert.Equal(ReminderStatus.Sent, envio.Status);

        var evento = s.Despachante.Primeiro(ServiceOrderManualMessageEvent.Key);
        Assert.NotNull(evento);
        // NOTIFICACOES §5 item 6: pedido humano ignora dedupe e coalescência.
        Assert.True(evento.Variables.TryGetValue(DomainEventKeys.IgnorarDedupe, out var ignorar));
        Assert.Equal(true, ignorar);
    }

    [Fact]
    public async Task DespacharAsync_TarefaInterna_NaoEnviaEExplicaOMotivo()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var lembrete = await s.Lembretes.GarantirAsync(new NovoLembrete(
            banco.TenantId, ReminderType.MileageUpdate, banco.ClienteId, LembretesBanco.AgoraUtc,
            ChavesDeLembrete.Odometro(banco.VeiculoId, new DateOnly(2026, 12, 6)),
            ReminderChannel.InApp, "Km sem atualização", Evento: null, VehicleId: banco.VeiculoId), default);
        await s.Uow.CommitAsync(default);

        var resultados = await s.Lembretes.DespacharAsync(banco.TenantId, [lembrete!.Id], null, "Recepção", default);

        var envio = Assert.Single(resultados);
        Assert.Equal(CodigosDeLembrete.OperacaoInvalida, envio.Code);
        Assert.Empty(s.Despachante.Eventos);
    }

    [Fact]
    public async Task DespacharAsync_LembreteInexistente_DevolveNaoEncontradoSemDerrubarOLote()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var (manual, _) = await s.Lembretes.CriarManualAsync(new PedidoDeLembreteManual(
            banco.TenantId, banco.ClienteId, LembretesBanco.AgoraUtc.AddDays(1),
            ReminderChannel.WhatsApp, "Oi!"), default);
        await s.Uow.CommitAsync(default);

        var fantasma = Guid.CreateVersion7();
        var resultados = await s.Lembretes.DespacharAsync(banco.TenantId, [manual!.Id, fantasma], null, "Recepção", default);

        Assert.Equal(2, resultados.Count);
        Assert.Contains(resultados, r => r.Id == manual.Id && r.Code is null);
        Assert.Contains(resultados, r => r.Id == fantasma && r.Code == CodigosDeLembrete.NaoEncontrado);
    }

    // ───────────────────────── Fila: criar, adiar, concluir, cancelar ─────────────────────────

    [Fact]
    public async Task CriarManualAsync_CanalDeWhatsAppSemMensagem_Recusa()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var (lembrete, erro) = await s.Lembretes.CriarManualAsync(new PedidoDeLembreteManual(
            banco.TenantId, banco.ClienteId, LembretesBanco.AgoraUtc.AddDays(1),
            ReminderChannel.WhatsApp, Mensagem: "   "), default);

        Assert.Null(lembrete);
        Assert.Equal(CodigosDeLembrete.Validacao, erro!.Code);
    }

    [Fact]
    public async Task CriarManualAsync_TarefaInternaSemMensagem_EhAceita()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var (lembrete, erro) = await s.Lembretes.CriarManualAsync(new PedidoDeLembreteManual(
            banco.TenantId, banco.ClienteId, LembretesBanco.AgoraUtc.AddDays(1),
            ReminderChannel.InApp, Mensagem: null), default);

        Assert.Null(erro);
        Assert.NotNull(lembrete);
        Assert.Equal(ReminderType.Custom, lembrete.Type);
        // A chave do manual é o id do próprio lembrete: duas pessoas podem criar dois lembretes
        // para o mesmo cliente no mesmo dia.
        Assert.Equal(ChavesDeLembrete.Manual(lembrete.Id), lembrete.DedupeKey);
    }

    [Fact]
    public async Task CriarManualAsync_ClienteDeOutroTenant_NaoEncontrado()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var (lembrete, erro) = await s.Lembretes.CriarManualAsync(new PedidoDeLembreteManual(
            banco.TenantId, Guid.CreateVersion7(), LembretesBanco.AgoraUtc.AddDays(1),
            ReminderChannel.InApp, "Oi"), default);

        Assert.Null(lembrete);
        Assert.Equal(CodigosDeLembrete.NaoEncontrado, erro!.Code);
    }

    [Fact]
    public async Task AdiarAsync_EmpurraVencimentoEMarcaAdiado()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var (lembrete, _) = await s.Lembretes.CriarManualAsync(new PedidoDeLembreteManual(
            banco.TenantId, banco.ClienteId, LembretesBanco.AgoraUtc, ReminderChannel.InApp, "Oi"), default);
        await s.Uow.CommitAsync(default);

        var (adiado, erro) = await s.Lembretes.AdiarAsync(banco.TenantId, lembrete!.Id, 3, null, "Recepção", default);
        await s.Uow.CommitAsync(default);

        Assert.Null(erro);
        Assert.Equal(ReminderStatus.Snoozed, adiado!.Status);
        Assert.Equal(LembretesBanco.AgoraUtc.AddDays(3), adiado.DueAt);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(400)]
    public async Task AdiarAsync_DiasForaDaFaixa_Recusa(int dias)
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var (lembrete, _) = await s.Lembretes.CriarManualAsync(new PedidoDeLembreteManual(
            banco.TenantId, banco.ClienteId, LembretesBanco.AgoraUtc, ReminderChannel.InApp, "Oi"), default);
        await s.Uow.CommitAsync(default);

        var (_, erro) = await s.Lembretes.AdiarAsync(banco.TenantId, lembrete!.Id, dias, null, "Recepção", default);

        Assert.Equal(CodigosDeLembrete.Validacao, erro!.Code);
    }

    [Fact]
    public async Task ConcluirAsync_DepoisDeConcluido_Recusa()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var (lembrete, _) = await s.Lembretes.CriarManualAsync(new PedidoDeLembreteManual(
            banco.TenantId, banco.ClienteId, LembretesBanco.AgoraUtc, ReminderChannel.InApp, "Oi"), default);
        await s.Uow.CommitAsync(default);

        var (concluido, erro1) = await s.Lembretes.ConcluirAsync(banco.TenantId, lembrete!.Id, null, "Recepção", default);
        await s.Uow.CommitAsync(default);
        var (_, erro2) = await s.Lembretes.ConcluirAsync(banco.TenantId, lembrete.Id, null, "Recepção", default);

        Assert.Null(erro1);
        Assert.Equal(ReminderStatus.Done, concluido!.Status);
        Assert.Equal(CodigosDeLembrete.OperacaoInvalida, erro2!.Code);
    }

    [Fact]
    public async Task CancelarAsync_MarcaCanceladoEGravaAuditoria()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var (lembrete, _) = await s.Lembretes.CriarManualAsync(new PedidoDeLembreteManual(
            banco.TenantId, banco.ClienteId, LembretesBanco.AgoraUtc, ReminderChannel.InApp, "Oi"), default);
        await s.Uow.CommitAsync(default);

        var (cancelado, erro) = await s.Lembretes.CancelarAsync(banco.TenantId, lembrete!.Id,
            "Cliente já resolveu em outro lugar", null, "Recepção", default);
        await s.Uow.CommitAsync(default);

        Assert.Null(erro);
        Assert.Equal(ReminderStatus.Cancelled, cancelado!.Status);
        Assert.Contains(await db.ActivityLogs.AsNoTracking().ToListAsync(), l => l.Action == "lembrete.cancelado");
    }

    [Fact]
    public async Task LembreteDeOutroTenant_NaoEhVisivelNemMutavel()
    {
        using var banco = new LembretesBanco();
        var chave = ChavesDeLembrete.Garantia(Guid.CreateVersion7());

        using (var semTenant = banco.NovoSemTenant())
        {
            semTenant.Reminders.Add(new Reminder
            {
                TenantId = banco.OutroTenantId,
                CustomerId = Guid.CreateVersion7(),
                Type = ReminderType.WarrantyExpiring,
                DueAt = LembretesBanco.AgoraUtc,
                Channel = ReminderChannel.Both,
                Status = ReminderStatus.Pending,
                DedupeKey = chave,
            });
            await semTenant.SaveChangesAsync();
        }

        using var db = banco.Novo();
        var s = banco.Montar(db);

        Assert.Empty(await db.Reminders.ToListAsync());

        var alvo = await db.Reminders.IgnoreQueryFilters().FirstAsync(r => r.DedupeKey == chave);
        var (_, erro) = await s.Lembretes.ConcluirAsync(banco.TenantId, alvo.Id, null, "Recepção", default);
        Assert.Equal(CodigosDeLembrete.NaoEncontrado, erro!.Code);
    }

    // ───────────────────────── Guarda do lote diário ─────────────────────────

    [Fact]
    public async Task LoteDoDiaJaRodouAsync_OlhaOTipoEODia()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        var inicioDeHoje = new DateTime(2026, 12, 6, 0, 0, 0, DateTimeKind.Utc);

        Assert.False(await s.Lembretes.LoteDoDiaJaRodouAsync(banco.TenantId, ReminderType.MaintenanceDue, inicioDeHoje, default));

        await s.Lembretes.GarantirAsync(Pedido(banco.TenantId, banco.ClienteId, banco.VeiculoId,
            ChavesDeLembrete.Preventiva(banco.VeiculoId, new DateOnly(2026, 12, 6))), default);
        await s.Uow.CommitAsync(default);

        Assert.True(await s.Lembretes.LoteDoDiaJaRodouAsync(banco.TenantId, ReminderType.MaintenanceDue, inicioDeHoje, default));
        // Outro tipo no mesmo dia continua livre para rodar.
        Assert.False(await s.Lembretes.LoteDoDiaJaRodouAsync(banco.TenantId, ReminderType.Birthday, inicioDeHoje, default));
    }
}
