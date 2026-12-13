using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Radar;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Radar;

/// <summary>
/// O Match (RAD-04; IA.md §9 passo 11). Dois grupos de teste:
/// <list type="number">
///   <item><b>o que ele CRIA</b> — OS em Contato com origem Radar, mensagem na fila com o rodapé de
///   opt-out, sugestão marcada e o id da mensagem de volta na sugestão;</item>
///   <item><b>o que ele RECUSA</b> — e aqui está o valor real: a revalidação no servidor. O cartão
///   fica aberto no celular; em dez minutos o carro pode ter entrado no pátio.</item>
/// </list>
/// </summary>
public class RadarMatchServiceTests
{
    [Fact]
    public async Task Match_cria_os_em_contato_com_origem_radar_e_marca_a_sugestao()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var resultado = await s.Match.MatchAsync(Pedido(banco, sugestao.Id), default);

        Assert.True(resultado.Ok);
        Assert.NotNull(resultado.Os);
        Assert.Equal(ServiceOrderStatus.Contact, resultado.Os!.Status);
        Assert.Equal(ServiceOrderOrigin.Radar, resultado.Os.Origin);
        Assert.Equal(UserRole.Receptionist, resultado.Os.QueueRole);
        Assert.Equal(sugestao.Id, resultado.Os.RadarSuggestionId);
        Assert.Equal(sugestao.Headline, resultado.Os.CustomerComplaint);

        var recarregada = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == sugestao.Id);
        Assert.Equal(RadarSuggestionStatus.Matched, recarregada.Status);
        Assert.Equal(resultado.Os.Id, recarregada.ServiceOrderId);
        Assert.Equal(banco.RecepcaoId, recarregada.DecidedById);
        Assert.NotNull(recarregada.DecidedAt);
    }

    [Fact]
    public async Task Match_publica_radar_matched_com_o_texto_aprovado_e_liga_a_mensagem_a_sugestao()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        const string texto = "Oi Sidney, aqui é da Maré Auto. O óleo do seu Civic 2008 está no prazo. Quer agendar?";
        var resultado = await s.Match.MatchAsync(Pedido(banco, sugestao.Id, mensagem: texto), default);

        Assert.True(resultado.Ok);

        var evento = s.Despachante.Primeiro(RadarEventKeys.Matched);
        Assert.NotNull(evento);
        Assert.Equal(sugestao.Id, evento!.EntityId);
        Assert.Equal(banco.ClienteId, evento.CustomerId);
        Assert.Equal(texto, evento.Variables["radar.sugestao"]);

        // A mensagem nasceu, levou o rodapé de opt-out e voltou para a sugestão.
        Assert.NotNull(resultado.Mensagem);
        Assert.Contains("optout", resultado.Mensagem!.Body);
        Assert.True(resultado.Mensagem.IsMarketing);

        var recarregada = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == sugestao.Id);
        Assert.Equal(resultado.Mensagem.Id, recarregada.OutboxMessageId);
        Assert.Equal(texto, recarregada.FinalMessage);
    }

    [Fact]
    public async Task Match_sem_enviar_mensagem_abre_a_os_e_nao_publica_nada_ao_cliente()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var resultado = await s.Match.MatchAsync(Pedido(banco, sugestao.Id, enviar: false), default);

        Assert.True(resultado.Ok);
        Assert.Null(resultado.Mensagem);
        Assert.Equal(0, s.Despachante.Quantos(RadarEventKeys.Matched));

        var recarregada = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == sugestao.Id);
        Assert.Equal(RadarSuggestionStatus.Matched, recarregada.Status);
        Assert.Null(recarregada.FinalMessage);
    }

    [Fact]
    public async Task Cliente_sem_consentimento_abre_a_os_mas_nao_manda_mensagem()
    {
        using var banco = new RadarBanco(ajustarCliente: c => c.WhatsAppMarketingAllowed = false);
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db, enviavel: false);
        await db.SaveChangesAsync();

        var resultado = await s.Match.MatchAsync(Pedido(banco, sugestao.Id), default);

        Assert.True(resultado.Ok);
        Assert.Null(resultado.Mensagem);
        Assert.Contains("sem_consentimento", resultado.Avisos);
        Assert.Equal(0, s.Despachante.Quantos(RadarEventKeys.Matched));
    }

    [Fact]
    public async Task Match_com_os_aberta_e_recusado_com_o_numero_da_os()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        var aberta = banco.OsAberta(db, 1240);
        await db.SaveChangesAsync();

        var resultado = await s.Match.MatchAsync(Pedido(banco, sugestao.Id), default);

        Assert.False(resultado.Ok);
        Assert.Equal("sugestao_invalida", resultado.Erro!.Code);
        Assert.Equal("os_aberta", resultado.Erro.Motivo);
        Assert.Equal(aberta.Id, resultado.Erro.OsId);
        Assert.Equal(1240, resultado.Erro.OsNumero);
        Assert.Contains("#1240", resultado.Erro.Mensagem);

        // Nada mudou: a sugestão segue na fila para quando a OS fechar.
        var recarregada = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == sugestao.Id);
        Assert.Equal(RadarSuggestionStatus.Queued, recarregada.Status);
    }

    [Fact]
    public async Task Match_de_sugestao_ja_decidida_e_recusado()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db, status: RadarSuggestionStatus.Matched);
        await db.SaveChangesAsync();

        var resultado = await s.Match.MatchAsync(Pedido(banco, sugestao.Id), default);

        Assert.False(resultado.Ok);
        Assert.Equal("ja_decidida", resultado.Erro!.Motivo);
    }

    [Fact]
    public async Task Match_de_sugestao_adiada_e_permitido()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db, status: RadarSuggestionStatus.Snoozed);
        sugestao.SnoozedUntil = RadarBanco.AgoraUtc.AddDays(20);
        await db.SaveChangesAsync();

        var resultado = await s.Match.MatchAsync(Pedido(banco, sugestao.Id), default);

        Assert.True(resultado.Ok);
    }

    [Fact]
    public async Task Mensagem_longa_e_recusada_com_mensagem_longa()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var longa = new string('a', 1001);
        var resultado = await s.Match.MatchAsync(Pedido(banco, sugestao.Id, mensagem: longa), default);

        Assert.False(resultado.Ok);
        Assert.Equal("mensagem_longa", resultado.Erro!.Code);
    }

    [Fact]
    public async Task Fila_do_pedido_vale_e_sem_fila_usa_o_padrao_do_tenant()
    {
        using var banco = new RadarBanco(ajustarSettings: s => s.RadarDefaultQueueRole = UserRole.Sales);
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var comFila = banco.Sugestao(db);
        var semFila = banco.Sugestao(db, veiculoId: banco.OutroVeiculo(db, "LLL1L11").Id);
        await db.SaveChangesAsync();

        var primeiro = await s.Match.MatchAsync(Pedido(banco, comFila.Id, fila: UserRole.Receptionist), default);
        var segundo = await s.Match.MatchAsync(Pedido(banco, semFila.Id, fila: null), default);

        Assert.Equal(UserRole.Receptionist, primeiro.Os!.QueueRole);
        Assert.Equal(UserRole.Sales, segundo.Os!.QueueRole);
    }

    [Fact]
    public async Task Agendar_ja_cria_o_agendamento_e_promove_a_os_para_agendado()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var agendamento = new RadarAgendamentoDoMatch(RadarBanco.Hoje.AddDays(2), new TimeOnly(9, 0), 60, null, null);
        var resultado = await s.Match.MatchAsync(Pedido(banco, sugestao.Id, agendamento: agendamento), default);

        Assert.True(resultado.Ok);
        Assert.NotNull(resultado.AgendamentoId);

        var criado = await db.Appointments.AsNoTracking().FirstAsync(a => a.Id == resultado.AgendamentoId);
        Assert.Equal(AppointmentSource.Radar, criado.Source);
        Assert.Equal(resultado.Os!.Id, criado.ServiceOrderId);
        Assert.Contains(ServiceOrderStatus.Scheduled, s.Os.UltimosDestinos);
    }

    [Fact]
    public async Task Falha_do_modulo_os_nao_marca_a_sugestao()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        s.Os.FalharCom = "os_nao_disponivel";
        var resultado = await s.Match.MatchAsync(Pedido(banco, sugestao.Id), default);

        Assert.False(resultado.Ok);
        var recarregada = await db.RadarSuggestions.AsNoTracking().FirstAsync(x => x.Id == sugestao.Id);
        Assert.Equal(RadarSuggestionStatus.Queued, recarregada.Status);
        Assert.Null(recarregada.ServiceOrderId);
    }

    [Fact]
    public async Task Previa_devolve_mensagem_rodape_destinatario_e_filas()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var previa = await s.Match.PreviaAsync(banco.TenantId, sugestao.Id, default);

        Assert.NotNull(previa);
        Assert.Equal(sugestao.MessagePreview, previa!.Mensagem);
        Assert.Contains("/p/optout/", previa.RodapeDeOptOut);
        Assert.NotNull(previa.Cliente);
        Assert.True(previa.Enviavel);
        Assert.Empty(previa.Bloqueios);
        Assert.Contains(previa.Responsaveis, r => r.Papel == UserRole.Receptionist);
        Assert.Single(previa.Servicos);
    }

    /// <summary>
    /// "Enviável" é do momento da leitura, igual ao cartão: o <c>Sendable</c> gravado na geração é
    /// histórico e não manda em nada. Antes a prévia fazia <c>sugestao.Sendable &amp;&amp; cliente…</c>
    /// e negava o envio a quem AUTORIZOU depois do lote da madrugada — a tela discordando do
    /// despachante, só na outra direção.
    /// </summary>
    [Fact]
    public async Task Previa_le_o_consentimento_de_agora_e_nao_o_gravado_na_geracao()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        // Nasceu NÃO enviável (o cliente ainda não tinha autorizado quando o lote rodou).
        var sugestao = banco.Sugestao(db, enviavel: false);
        await db.SaveChangesAsync();

        var previa = await s.Match.PreviaAsync(banco.TenantId, sugestao.Id, default);
        Assert.True(previa!.Enviavel);

        // E o inverso: revogado agora, com a sugestão gravada como enviável.
        var cliente = await db.Customers.FirstAsync(c => c.Id == banco.ClienteId);
        cliente.WhatsAppMarketingAllowed = false;
        await db.SaveChangesAsync();

        var depois = await s.Match.PreviaAsync(banco.TenantId, sugestao.Id, default);
        Assert.False(depois!.Enviavel);
    }

    [Fact]
    public async Task Previa_aponta_bloqueio_quando_ha_os_aberta()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        var aberta = banco.OsAberta(db, 1300);
        await db.SaveChangesAsync();

        var previa = await s.Match.PreviaAsync(banco.TenantId, sugestao.Id, default);

        Assert.Contains("os_aberta", previa!.Bloqueios);
        Assert.Equal(aberta.Id, previa.OsAbertaId);
        Assert.Equal(1300, previa.OsAbertaNumero);
    }

    [Fact]
    public async Task Regenerar_sem_ia_mantem_o_texto_atual()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var resultado = await s.Match.RegenerarAsync(banco.TenantId, sugestao.Id, "curto", "Oi Sidney, tudo bem?", default);

        Assert.False(resultado.Ok);
        Assert.Equal("Oi Sidney, tudo bem?", resultado.Mensagem);
        Assert.Equal("ia_indisponivel", resultado.ErrorCode);
    }

    [Fact]
    public async Task Regenerar_com_ia_valida_devolve_o_texto_novo()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var ia = new RadarBanco.KyLlmFake
        {
            Configurado = true,
            Resposta = """{"messagePreview":"Oi Sidney, o óleo do Civic está no prazo. Passa aqui esta semana?"}""",
        };
        var s = banco.Montar(db, ia: ia);

        var sugestao = banco.Sugestao(db);
        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        var resultado = await s.Match.RegenerarAsync(banco.TenantId, sugestao.Id, "curto", "Texto antigo com Sidney", default);

        Assert.True(resultado.Ok);
        Assert.Contains("Passa aqui", resultado.Mensagem);
        Assert.Equal(AiUseCase.RadarRegenerate, ia.Usos[0]);
    }

    [Fact]
    public async Task Regenerar_com_resposta_invalida_mantem_o_texto_e_avisa()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var ia = new RadarBanco.KyLlmFake
        {
            Configurado = true,
            Resposta = """{"messagePreview":"Oi Sidney, promoção em http://oferta.com"}""",
        };
        var s = banco.Montar(db, ia: ia);

        var sugestao = banco.Sugestao(db);
        await db.SaveChangesAsync();

        var resultado = await s.Match.RegenerarAsync(banco.TenantId, sugestao.Id, "curto", "Texto antigo com Sidney", default);

        Assert.False(resultado.Ok);
        Assert.Equal("Texto antigo com Sidney", resultado.Mensagem);
    }

    private static RadarPedidoDeMatch Pedido(RadarBanco banco, Guid sugestaoId, string? mensagem = null,
        bool enviar = true, UserRole? fila = UserRole.Receptionist, RadarAgendamentoDoMatch? agendamento = null) =>
        new(banco.TenantId, sugestaoId,
            mensagem ?? "Oi Sidney, aqui é da Maré Auto. Quer agendar a troca de óleo do Civic?",
            null, fila, null, enviar, agendamento, banco.RecepcaoId, "Ana Recepção", UserRole.Receptionist);
}
