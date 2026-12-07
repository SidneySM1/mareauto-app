using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Reminders;
using MareAuto.Infrastructure.Services.Reminders.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Lembretes;

/// <summary>
/// Os seis <c>IScheduledJob</c> do módulo. TODO job é testado rodando TRÊS VEZES: o
/// <c>SchedulerWorker</c> guarda a última execução em memória e esquece tudo ao reiniciar o
/// processo, então um job que não é idempotente manda a mesma mensagem ao cliente a cada deploy —
/// o pior defeito possível aqui. Três execuções, um lembrete, um evento.
/// </summary>
public sealed class LembretesJobsTests
{
    // ───────────────────────── maintenance.due ─────────────────────────

    private static MaintenanceDueJob Preventiva(LembretesBanco.Servicos s) =>
        new(s.Db, s.Lembretes, s.Uow, NullLogger<MaintenanceDueJob>.Instance, s.Relogio);

    [Fact]
    public async Task MaintenanceDueJob_TresExecucoes_GeramUmLembreteEUmEvento()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Plano(db);
        await db.SaveChangesAsync();

        var job = Preventiva(s);
        for (var i = 0; i < 3; i++) await job.RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Equal(1, await db.Reminders.CountAsync(r => r.Type == ReminderType.MaintenanceDue));
        Assert.Equal(1, s.Despachante.Quantos(MaintenanceDueEvent.Key));
    }

    [Fact]
    public async Task MaintenanceDueJob_TresItensVencidosDoMesmoVeiculo_GeramUmAvisoSo()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        // Três tipos vencidos no MESMO carro: o cliente não pode receber três mensagens iguais.
        banco.Plano(db);
        var freio = new MaintenanceType
        {
            TenantId = banco.TenantId, Code = MaintenanceTypeCodes.BrakePads, Name = "Pastilhas de freio",
            DefaultIntervalKm = 30_000, IsActive = true,
        };
        var correia = new MaintenanceType
        {
            TenantId = banco.TenantId, Code = MaintenanceTypeCodes.TimingBelt, Name = "Correia dentada",
            DefaultIntervalKm = 50_000, IsActive = true,
        };
        db.MaintenanceTypes.AddRange(freio, correia);
        await db.SaveChangesAsync();
        banco.Plano(db, tipoId: freio.Id);
        banco.Plano(db, tipoId: correia.Id);
        await db.SaveChangesAsync();

        await Preventiva(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Equal(1, await db.Reminders.CountAsync(r => r.Type == ReminderType.MaintenanceDue));
        Assert.Equal(1, s.Despachante.Quantos(MaintenanceDueEvent.Key));
    }

    [Fact]
    public async Task MaintenanceDueJob_ForaDaJanelaDoLote_NaoFazNada()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var fora = new DateTime(2026, 12, 6, 15, 0, 0, DateTimeKind.Utc);
        var s = banco.Montar(db, agora: fora);
        banco.Plano(db);
        await db.SaveChangesAsync();

        await Preventiva(s).RunAsync(banco.TenantId, fora, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task MaintenanceDueJob_SemOptInDeMarketing_NaoGera()
    {
        // RN-33 / NOTIFICACOES §0 item 2: preventiva é marketing e exige opt-in registrado.
        using var banco = new LembretesBanco(ajustarCliente: c => c.WhatsAppMarketingAllowed = false);
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Plano(db);
        await db.SaveChangesAsync();

        await Preventiva(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
        Assert.Empty(s.Despachante.Eventos);
    }

    [Fact]
    public async Task MaintenanceDueJob_VeiculoVendido_NaoGera()
    {
        // VEI-07: só veículo Active entra em lembretes.
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Plano(db);
        var veiculo = await db.Vehicles.FirstAsync(v => v.Id == banco.VeiculoId);
        veiculo.Status = VehicleStatus.Sold;
        await db.SaveChangesAsync();

        await Preventiva(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task MaintenanceDueJob_PlanoAdiado_NaoGera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var plano = banco.Plano(db);
        plano.SnoozedUntil = DateOnly.FromDateTime(LembretesBanco.AgoraUtc).AddDays(20);
        await db.SaveChangesAsync();

        await Preventiva(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task MaintenanceDueJob_DueSoonLongeDaJanela_NaoGera()
    {
        // DueSoon usa 30 dias (tela); a MENSAGEM só sai dentro de MaintenanceReminderDaysBefore (15).
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Plano(db, PlanStatus.DueSoon,
            proximoKm: 160_000,
            proximoEm: DateOnly.FromDateTime(LembretesBanco.AgoraUtc).AddDays(28));
        await db.SaveChangesAsync();

        await Preventiva(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task MaintenanceDueJob_DueSoonDentroDaJanela_Gera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Plano(db, PlanStatus.DueSoon,
            proximoKm: 160_000,
            proximoEm: DateOnly.FromDateTime(LembretesBanco.AgoraUtc).AddDays(10));
        await db.SaveChangesAsync();

        await Preventiva(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Equal(1, await db.Reminders.CountAsync());
    }

    [Fact]
    public async Task MaintenanceDueJob_EventoLevaAPrevisaoDoTemplate()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Plano(db);
        await db.SaveChangesAsync();

        await Preventiva(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        var evento = s.Despachante.Primeiro(MaintenanceDueEvent.Key);
        Assert.NotNull(evento);
        // O template de NOTIFICACOES §4 cita {{manutencao.previsao}} e {{manutencao.item}}.
        Assert.True(evento.Variables.TryGetValue("manutencao.previsao", out var previsao));
        Assert.False(string.IsNullOrWhiteSpace(previsao as string));
        Assert.Equal("Troca de óleo e filtro", evento.Variables["manutencao.item"]);
    }

    // ───────────────────────── post_delivery.follow_up ─────────────────────────

    private static PostDeliveryFollowUpJob PosEntrega(LembretesBanco.Servicos s) =>
        new(s.Db, s.Lembretes, s.Uow, NullLogger<PostDeliveryFollowUpJob>.Instance, s.Relogio);

    [Fact]
    public async Task PostDeliveryFollowUpJob_TresExecucoes_GeramUmLembreteEUmEvento()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.OsEntregue(db, 1001, diasAtras: 4);
        await db.SaveChangesAsync();

        var job = PosEntrega(s);
        for (var i = 0; i < 3; i++) await job.RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Equal(1, await db.Reminders.CountAsync(r => r.Type == ReminderType.PostDeliveryFollowUp));
        Assert.Equal(1, s.Despachante.Quantos(PostDeliveryFollowUpEvent.Key));
    }

    [Fact]
    public async Task PostDeliveryFollowUpJob_AntesDoAtrasoConfigurado_NaoGera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.OsEntregue(db, 1002, diasAtras: 1); // FollowUpDelayDays padrão é 3
        await db.SaveChangesAsync();

        await PosEntrega(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task PostDeliveryFollowUpJob_AtrasoZerado_DesligaOAcompanhamento()
    {
        using var banco = new LembretesBanco(s => s.FollowUpDelayDays = 0);
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.OsEntregue(db, 1003, diasAtras: 10);
        await db.SaveChangesAsync();

        await PosEntrega(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task PostDeliveryFollowUpJob_SemConsentimentoTransacional_NaoGera()
    {
        using var banco = new LembretesBanco(ajustarCliente: c => c.WhatsAppTransactionalAllowed = false);
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.OsEntregue(db, 1004, diasAtras: 4);
        await db.SaveChangesAsync();

        await PosEntrega(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task PostDeliveryFollowUpJob_EntregaMuitoAntiga_FicaForaDaJanelaDeRecuperacao()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.OsEntregue(db, 1005, diasAtras: 60);
        await db.SaveChangesAsync();

        await PosEntrega(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    // ───────────────────────── warranty.expiring ─────────────────────────

    private static WarrantyExpiringJob GarantiaVencendo(LembretesBanco.Servicos s, IServiceProvider provedor) =>
        new(s.Db, s.Lembretes, s.Uow, provedor, NullLogger<WarrantyExpiringJob>.Instance, s.Relogio);

    [Fact]
    public async Task WarrantyExpiringJob_TresExecucoes_GeramUmAvisoEMarcamAGarantia()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var garantia = banco.Garantia(db, diasParaVencer: 9);
        await db.SaveChangesAsync();

        var job = GarantiaVencendo(s, new LembretesBanco.ProvedorFake(s.Garantias));
        for (var i = 0; i < 3; i++) await job.RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Equal(1, await db.Reminders.CountAsync(r => r.Type == ReminderType.WarrantyExpiring));
        Assert.Equal(1, s.Despachante.Quantos(WarrantyExpiringEvent.Key));

        // A marca do módulo garantia é a segunda guarda (e o que faz AVencerAsync parar de devolvê-la).
        var gravada = await db.ServiceWarranties.AsNoTracking().FirstAsync(g => g.Id == garantia.Id);
        Assert.NotNull(gravada.ExpiringNotifiedAt);
    }

    [Fact]
    public async Task WarrantyExpiringJob_SemModuloDeGarantia_NaoFazNada()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Garantia(db, diasParaVencer: 5);
        await db.SaveChangesAsync();

        // Provedor sem IWarrantyService = instalação sem o módulo garantia.
        await GarantiaVencendo(s, new LembretesBanco.ProvedorFake(null))
            .RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task WarrantyExpiringJob_GarantiaLongeDeVencer_NaoGera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Garantia(db, diasParaVencer: 60);
        await db.SaveChangesAsync();

        await GarantiaVencendo(s, new LembretesBanco.ProvedorFake(s.Garantias))
            .RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task WarrantyExpiringJob_SemOptInDeMarketing_NaoGera()
    {
        using var banco = new LembretesBanco(ajustarCliente: c => c.WhatsAppMarketingAllowed = false);
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Garantia(db, diasParaVencer: 7);
        await db.SaveChangesAsync();

        await GarantiaVencendo(s, new LembretesBanco.ProvedorFake(s.Garantias))
            .RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    // ───────────────────────── customer.birthday ─────────────────────────

    private static BirthdayJob Aniversario(LembretesBanco.Servicos s) =>
        new(s.Db, s.Lembretes, s.Eventos, s.Uow, NullLogger<BirthdayJob>.Instance, s.Relogio);

    [Fact]
    public async Task BirthdayJob_TresExecucoes_GeramUmaFelicitacaoSo()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db, agora: LembretesBanco.HoraDoAniversario);
        banco.Regra(db, LembretesEventKeys.CustomerBirthday, ligada: true);
        await db.SaveChangesAsync();

        var job = Aniversario(s);
        for (var i = 0; i < 3; i++) await job.RunAsync(banco.TenantId, LembretesBanco.HoraDoAniversario, default);

        Assert.Equal(1, await db.Reminders.CountAsync(r => r.Type == ReminderType.Birthday));
        Assert.Equal(1, s.Despachante.Quantos(CustomerBirthdayEvent.Key));
    }

    [Fact]
    public async Task BirthdayJob_RegraDesligada_NaoGera()
    {
        // NOTIFICACOES §3: customer.birthday nasce DESLIGADO no catálogo.
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db, agora: LembretesBanco.HoraDoAniversario);
        banco.Regra(db, LembretesEventKeys.CustomerBirthday, ligada: false);
        await db.SaveChangesAsync();

        await Aniversario(s).RunAsync(banco.TenantId, LembretesBanco.HoraDoAniversario, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task BirthdayJob_SemRegraNoCatalogo_NaoGera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db, agora: LembretesBanco.HoraDoAniversario);

        await Aniversario(s).RunAsync(banco.TenantId, LembretesBanco.HoraDoAniversario, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task BirthdayJob_ForaDaJanelaDasDez_NaoGera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Regra(db, LembretesEventKeys.CustomerBirthday, ligada: true);
        await db.SaveChangesAsync();

        // 09:30 é a janela do lote, não a do aniversário.
        await Aniversario(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task BirthdayJob_OutraData_NaoGera()
    {
        using var banco = new LembretesBanco(ajustarCliente: c => c.BirthDate = new DateOnly(1985, 3, 14));
        using var db = banco.Novo();
        var s = banco.Montar(db, agora: LembretesBanco.HoraDoAniversario);
        banco.Regra(db, LembretesEventKeys.CustomerBirthday, ligada: true);
        await db.SaveChangesAsync();

        await Aniversario(s).RunAsync(banco.TenantId, LembretesBanco.HoraDoAniversario, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task BirthdayJob_EventoLevaOLinkDeOptOutDeVerdade()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db, agora: LembretesBanco.HoraDoAniversario);
        banco.Regra(db, LembretesEventKeys.CustomerBirthday, ligada: true);
        await db.SaveChangesAsync();

        await Aniversario(s).RunAsync(banco.TenantId, LembretesBanco.HoraDoAniversario, default);

        var evento = s.Despachante.Primeiro(CustomerBirthdayEvent.Key);
        Assert.NotNull(evento);
        // As variáveis do evento SOBRESCREVEM as do despachante: passar vazio apagaria o opt-out,
        // que é obrigatório em mensagem de marketing (NOTIFICACOES §0 item 2).
        var link = evento.Variables["link.optout"] as string;
        Assert.StartsWith("https://app.mareauto.local/p/optout/", link);
    }

    /// <summary>
    /// A regra de 29/02 (ver <see cref="BirthdayJob.EhHoje"/>): em ano comum a felicitação sai em
    /// 28/02, não em 01/03.
    ///
    /// O ANO DE NASCIMENTO é parâmetro de propósito. Antes era o literal <c>1985</c> para todos os
    /// casos — e 1985 não é bissexto, então <c>new DateOnly(1985, 2, 29)</c> estourava
    /// <c>ArgumentOutOfRangeException</c> no próprio teste, antes de <c>EhHoje</c> ser chamado.
    /// Quem nasceu em 29/02 nasceu num ano bissexto: essa é uma pré-condição do caso de teste, e
    /// esconder isso num literal foi o que criou a falha.
    /// </summary>
    [Theory]
    // Nascido em 29/02/1984 (bissexto, a data existe).
    [InlineData(1984, 2, 29, 2026, 2, 28, true)]   // ano comum: a felicitação cai em 28/02
    [InlineData(1984, 2, 29, 2026, 3, 1, false)]   // e NÃO em 01/03 — é a regra escolhida
    [InlineData(1984, 2, 29, 2026, 2, 27, false)]
    [InlineData(1984, 2, 29, 2028, 2, 28, false)]  // ano bissexto: espera o dia 29 de verdade
    [InlineData(1984, 2, 29, 2028, 2, 29, true)]
    // Nascido em 28/02: não é afetado pela regra em nenhum dos dois tipos de ano.
    [InlineData(1985, 2, 28, 2026, 2, 28, true)]
    [InlineData(1985, 2, 28, 2028, 2, 28, true)]
    [InlineData(1985, 2, 28, 2028, 2, 29, false)]
    // Aniversário comum, para a regra de fevereiro não vazar para o resto do ano.
    [InlineData(1985, 12, 6, 2026, 12, 6, true)]
    [InlineData(1985, 12, 6, 2026, 12, 7, false)]
    [InlineData(1985, 1, 31, 2026, 2, 28, false)]
    public void BirthdayJob_EhHoje_CobreOAnoBissexto(
        int anoNasc, int mesNasc, int diaNasc, int ano, int mes, int dia, bool esperado)
    {
        var nascimento = new DateOnly(anoNasc, mesNasc, diaNasc);
        var hoje = new DateOnly(ano, mes, dia);
        Assert.Equal(esperado, BirthdayJob.EhHoje(nascimento, hoje));
    }

    [Fact]
    public void BirthdayJob_EhHoje_NaoMontaDataComODiaDeNascimentoEOutroAno()
    {
        // A armadilha que derrubou este teste: juntar o dia do nascimento com o ano de hoje produz
        // 29/02 em ano comum, que não existe. `EhHoje` só COMPARA mês e dia (e pergunta se o ano é
        // bissexto por int), então nunca estoura — este caso tranca isso.
        var nascimento = new DateOnly(2000, 2, 29);

        for (var ano = 2024; ano <= 2031; ano++)
        {
            var fimDeFevereiro = new DateOnly(ano, 2, DateTime.IsLeapYear(ano) ? 29 : 28);
            Assert.True(BirthdayJob.EhHoje(nascimento, fimDeFevereiro), $"fim de fevereiro de {ano}");
        }
    }

    // ───────────────────────── appointment.reminder_24h ─────────────────────────

    private static AppointmentReminderJob Agendamento(LembretesBanco.Servicos s) =>
        new(s.Db, s.Lembretes, s.Uow, NullLogger<AppointmentReminderJob>.Instance, s.Relogio);

    [Fact]
    public async Task AppointmentReminderJob_TresExecucoes_GeramUmLembreteEMarcamOAgendamento()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var agendamento = banco.Agendamento(db, horas: 20);
        await db.SaveChangesAsync();

        var job = Agendamento(s);
        for (var i = 0; i < 3; i++) await job.RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Equal(1, await db.Reminders.CountAsync(r => r.Type == ReminderType.AppointmentReminder));
        Assert.Equal(1, s.Despachante.Quantos(AppointmentReminder24hEvent.Key));

        var gravado = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == agendamento.Id);
        Assert.NotNull(gravado.ReminderSentAt);
    }

    [Fact]
    public async Task AppointmentReminderJob_FaltandoMaisDe24h_NaoGera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Agendamento(db, horas: 40);
        await db.SaveChangesAsync();

        await Agendamento(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task AppointmentReminderJob_HorarioJaPassou_NaoGera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Agendamento(db, horas: -2);
        await db.SaveChangesAsync();

        await Agendamento(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task AppointmentReminderJob_Cancelado_NaoGera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Agendamento(db, horas: 20, status: AppointmentStatus.Cancelled);
        await db.SaveChangesAsync();

        await Agendamento(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task AppointmentReminderJob_SoComNomeETelefone_NaoGera()
    {
        // Sem cliente cadastrado não há consentimento registrado para checar (AGE-02).
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        banco.Agendamento(db, horas: 20, comCliente: false);
        await db.SaveChangesAsync();

        await Agendamento(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task AppointmentReminderJob_SemConsentimento_MarcaSemGerarLembrete()
    {
        using var banco = new LembretesBanco(ajustarCliente: c => c.WhatsAppTransactionalAllowed = false);
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var agendamento = banco.Agendamento(db, horas: 20);
        await db.SaveChangesAsync();

        await Agendamento(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
        // Marcado para o job não reavaliar o mesmo agendamento a cada 15 min até a hora chegar.
        var gravado = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == agendamento.Id);
        Assert.NotNull(gravado.ReminderSentAt);
    }

    // ───────────────────────── odômetro parado (tarefa interna) ─────────────────────────

    private static MileageStaleJob Odometro(LembretesBanco.Servicos s) =>
        new(s.Db, s.Lembretes, s.Uow, NullLogger<MileageStaleJob>.Instance, s.Relogio);

    [Fact]
    public async Task MileageStaleJob_TresExecucoes_GeramUmaTarefaSemNenhumEvento()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var veiculo = await db.Vehicles.FirstAsync(v => v.Id == banco.VeiculoId);
        veiculo.MileageUpdatedAt = LembretesBanco.AgoraUtc.AddDays(-200);
        await db.SaveChangesAsync();

        var job = Odometro(s);
        for (var i = 0; i < 3; i++) await job.RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        var tarefas = await db.Reminders.AsNoTracking().Where(r => r.Type == ReminderType.MileageUpdate).ToListAsync();
        var tarefa = Assert.Single(tarefas);
        Assert.Equal(ReminderChannel.InApp, tarefa.Channel);
        // Nenhuma mensagem ao cliente: perguntar km por WhatsApp sem motivo faz o cliente bloquear.
        Assert.Empty(s.Despachante.Eventos);
    }

    [Fact]
    public async Task MileageStaleJob_KmRecente_NaoGera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        // O veículo padrão teve km lido há 10 dias.
        await Odometro(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Empty(await db.Reminders.ToListAsync());
    }

    [Fact]
    public async Task MileageStaleJob_KmNuncaInformado_Gera()
    {
        using var banco = new LembretesBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);
        var veiculo = await db.Vehicles.FirstAsync(v => v.Id == banco.VeiculoId);
        veiculo.MileageUpdatedAt = null;
        await db.SaveChangesAsync();

        await Odometro(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        Assert.Equal(1, await db.Reminders.CountAsync());
    }

    // ───────────────────────── Isolamento entre oficinas ─────────────────────────

    [Fact]
    public async Task Jobs_NaoGeramLembreteParaDadoDeOutroTenant()
    {
        using var banco = new LembretesBanco();

        // Cliente, veículo e plano da OUTRA oficina, criados sem recorte.
        Guid outroVeiculoId;
        using (var semTenant = banco.NovoSemTenant())
        {
            var cliente = new Customer
            {
                TenantId = banco.OutroTenantId, Name = "Cliente Alheio", Phone = "5585911112222",
                PhoneIsWhatsApp = true, IsActive = true, WhatsAppMarketingAllowed = true,
            };
            semTenant.Customers.Add(cliente);
            var veiculo = new Vehicle
            {
                TenantId = banco.OutroTenantId, CustomerId = cliente.Id, Brand = "Fiat", Model = "Uno",
                ModelFamily = "Uno", CurrentMileage = 90_000, Status = VehicleStatus.Active,
            };
            semTenant.Vehicles.Add(veiculo);
            var tipo = new MaintenanceType
            {
                TenantId = banco.OutroTenantId, Code = MaintenanceTypeCodes.OilChange, Name = "Óleo",
                DefaultIntervalKm = 10_000, IsActive = true,
            };
            semTenant.MaintenanceTypes.Add(tipo);
            semTenant.MaintenancePlans.Add(new MaintenancePlan
            {
                TenantId = banco.OutroTenantId, VehicleId = veiculo.Id, MaintenanceTypeId = tipo.Id,
                NextDueKm = 89_000, Status = PlanStatus.Overdue,
            });
            await semTenant.SaveChangesAsync();
            outroVeiculoId = veiculo.Id;
        }

        using var db = banco.Novo();
        var s = banco.Montar(db);
        await Preventiva(s).RunAsync(banco.TenantId, LembretesBanco.AgoraUtc, default);

        var todos = await db.Reminders.IgnoreQueryFilters().ToListAsync();
        Assert.DoesNotContain(todos, r => r.VehicleId == outroVeiculoId);
        Assert.All(todos, r => Assert.Equal(banco.TenantId, r.TenantId));
    }
}
