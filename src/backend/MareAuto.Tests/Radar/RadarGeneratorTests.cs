using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Radar;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Radar;

/// <summary>
/// O lote de ponta a ponta (IA.md §9) e as SETE EXCLUSÕES de DOMINIO §5.1 — TST-02.
///
/// Cada exclusão aqui evita uma mensagem que a oficina se arrependeria de mandar: para quem já está
/// com o carro no pátio, para quem acabou de receber oferta, para quem já tem horário marcado. Elas
/// são a diferença entre um Radar que a equipe usa e um que viram "aquele spam que o sistema manda".
/// </summary>
public class RadarGeneratorTests
{
    [Fact]
    public async Task Lote_gera_sugestao_com_sinal_evidencia_e_evento_de_fila_pronta()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        banco.OsEntregue(db, 1180, 300);
        banco.OsEntregue(db, 1150, 500);
        await db.SaveChangesAsync();

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);

        Assert.True(lote.Rodou);
        Assert.Equal(1, lote.Geradas);

        var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();
        Assert.Equal(RadarSuggestionStatus.Queued, sugestao.Status);
        Assert.Equal(RadarPriority.High, sugestao.Priority);
        Assert.True(sugestao.Score > 0);
        Assert.True(sugestao.AiFallback);
        Assert.Contains("Civic 2008", sugestao.Headline);
        Assert.Equal(lote.BatchId, sugestao.BatchId);
        Assert.Equal(RadarBanco.AgoraUtc.AddDays(7), sugestao.ExpiresAt);

        var sinal = Assert.Single(sugestao.Sinais());
        Assert.Equal(RadarSignalCodes.OilOverdue, sinal.Code);
        Assert.Equal(nameof(MaintenancePlan), sinal.SourceEntityType);

        Assert.Equal(1, s.Despachante.Quantos(RadarEventKeys.QueueReady));
        Assert.Equal(lote.BatchId, s.Despachante.Primeiro(RadarEventKeys.QueueReady)!.EntityId);
    }

    [Fact]
    public async Task Sugestao_nasce_com_servico_do_catalogo_ligado_ao_tipo_do_sinal()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);

        var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();
        Assert.Contains(banco.ServicosDoCatalogo[MaintenanceTypeCodes.OilChange], sugestao.SuggestedServiceIds);
    }

    // ───────────────────────── Exclusões de §5.1 ─────────────────────────

    [Fact]
    public async Task Exclusao_1_os_aberta_tira_o_veiculo_do_lote()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        banco.OsAberta(db, 1240);
        await db.SaveChangesAsync();

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);
        Assert.Equal(0, lote.Geradas);
    }

    [Fact]
    public async Task Exclusao_1_agendamento_futuro_tira_o_veiculo_do_lote()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        db.Appointments.Add(new Appointment
        {
            TenantId = banco.TenantId,
            CustomerId = banco.ClienteId,
            VehicleId = banco.VeiculoId,
            Date = RadarBanco.Hoje.AddDays(2),
            StartTime = new TimeOnly(8, 0),
            EndTime = new TimeOnly(9, 0),
            Status = AppointmentStatus.Confirmed,
            Reason = "Revisão",
        });
        await db.SaveChangesAsync();

        Assert.Equal(0, (await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default)).Geradas);
    }

    [Fact]
    public async Task Exclusao_2_match_recente_respeita_o_cooldown_do_veiculo()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        var anterior = banco.Sugestao(db, status: RadarSuggestionStatus.Matched);
        anterior.DecidedAt = RadarBanco.AgoraUtc.AddDays(-10);   // cooldown padrão: 30 dias
        await db.SaveChangesAsync();

        Assert.Equal(0, (await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default)).Geradas);
    }

    [Fact]
    public async Task Exclusao_3_cooldown_do_cliente_bloqueia_apos_mensagem_de_marketing()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        banco.MensagemDeMarketing(db, diasAtras: 3);   // cooldown padrão: 15 dias
        await db.SaveChangesAsync();

        Assert.Equal(0, (await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default)).Geradas);
    }

    [Fact]
    public async Task Exclusao_3_teto_semanal_de_marketing_bloqueia_o_cliente()
    {
        using var banco = new RadarBanco(ajustarSettings: s =>
        {
            s.MarketingMaxPerCustomerPerWeek = 2;
            s.RadarCustomerCooldownDays = 0;   // isola o teto semanal do cooldown
        });
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        banco.MensagemDeMarketing(db, diasAtras: 1);
        banco.MensagemDeMarketing(db, diasAtras: 2);
        await db.SaveChangesAsync();

        Assert.Equal(0, (await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default)).Geradas);
    }

    [Fact]
    public async Task Exclusao_4_sugestao_ativa_impede_a_segunda_para_o_mesmo_veiculo()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        banco.Sugestao(db);
        await db.SaveChangesAsync();

        Assert.Equal(0, (await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default)).Geradas);
    }

    [Fact]
    public async Task Exclusao_5_reentrada_depois_de_expirar_espera_a_carencia()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        var expirada = banco.Sugestao(db, status: RadarSuggestionStatus.Expired,
            expiraEm: RadarBanco.AgoraUtc.AddDays(-5));   // reentrada padrão: 14 dias
        await db.SaveChangesAsync();

        Assert.Equal(0, (await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default)).Geradas);

        // Passada a carência, o veículo volta a concorrer.
        var velha = await db.RadarSuggestions.FirstAsync(x => x.Id == expirada.Id);
        velha.ExpiresAt = RadarBanco.AgoraUtc.AddDays(-20);
        await db.SaveChangesAsync();

        Assert.Equal(1, (await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default)).Geradas);
    }

    [Fact]
    public async Task Exclusao_6_sinal_com_nao_se_aplica_recente_e_descartado_mas_outro_sinal_vale()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo(banco.RecepcaoId);
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        banco.Plano(db, MaintenanceTypeCodes.Coolant, PlanStatus.Overdue);

        // "Não se aplica" no sinal do óleo, há 10 dias (a janela é de 180).
        var marcada = banco.Sugestao(db, status: RadarSuggestionStatus.NotApplicable);
        marcada.DecidedAt = RadarBanco.AgoraUtc.AddDays(-10);
        marcada.NotApplicableReason = NotApplicableReason.WrongData;
        await db.SaveChangesAsync();

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);

        Assert.Equal(1, lote.Geradas);
        var nova = await db.RadarSuggestions.AsNoTracking()
            .Where(x => x.Status == RadarSuggestionStatus.Queued)
            .SingleAsync();

        var codigos = nova.CodigosDeSinal();
        Assert.DoesNotContain(RadarSignalCodes.OilOverdue, codigos);
        Assert.Contains(RadarSignalCodes.CoolantOverdue, codigos);
    }

    [Fact]
    public async Task Exclusao_7_um_veiculo_por_cliente_no_mesmo_lote()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var segundo = banco.OutroVeiculo(db, "MMM1M11");
        await db.SaveChangesAsync();

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue, veiculoId: segundo.Id);
        await db.SaveChangesAsync();

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);

        Assert.Equal(1, lote.Geradas);
    }

    [Fact]
    public async Task Veiculo_marcado_como_excluido_do_radar_nao_entra()
    {
        using var banco = new RadarBanco(ajustarVeiculo: v => v.RadarExcluded = true);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        Assert.Equal(0, (await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default)).Geradas);
    }

    [Fact]
    public async Task Cliente_sem_whatsapp_entra_com_enviavel_falso_e_sem_chamar_a_ia()
    {
        using var banco = new RadarBanco(ajustarCliente: c => c.WhatsAppMarketingAllowed = false);
        await using var db = banco.Novo();
        var ia = new RadarBanco.KyLlmFake { Configurado = true, Resposta = """{"headline":"x","body":"y","messagePreview":"Oi Sidney, tudo bem?","suggestedServiceIds":[]}""" };
        var s = banco.Montar(db, ia: ia);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: true, ct: default);

        Assert.Equal(1, lote.Geradas);
        var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();
        Assert.False(sugestao.Sendable);
        Assert.True(sugestao.AiFallback);
        // LGPD e custo: não se manda dado de quem não vai receber mensagem.
        Assert.Equal(0, ia.Chamadas);
    }

    [Fact]
    public async Task Modulo_desligado_nao_gera_nada()
    {
        using var banco = new RadarBanco(ajustarSettings: s => s.RadarEnabled = false);
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);

        Assert.False(lote.Rodou);
        Assert.Equal(0, lote.Geradas);
        Assert.Empty(await db.RadarSuggestions.AsNoTracking().ToListAsync());
    }

    [Fact]
    public async Task Limite_diario_corta_o_lote()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        for (var i = 0; i < 5; i++)
        {
            var cliente = banco.OutroCliente(db, $"Cliente {i}", $"55859888877{i:00}");
            await db.SaveChangesAsync();
            var veiculo = banco.OutroVeiculo(db, $"N{i:00}1A11", cliente.Id);
            await db.SaveChangesAsync();
            banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue, veiculoId: veiculo.Id);
        }
        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 3, usarIa: false, ct: default);

        Assert.Equal(3, lote.Geradas);
    }

    [Fact]
    public async Task Com_ia_configurada_o_texto_vem_do_modelo()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var ia = new RadarBanco.KyLlmFake
        {
            Configurado = true,
            Resposta = """
                {
                  "headline": "Civic 2008 de Sidney: hora do óleo",
                  "body": "Última troca há 13 meses. Conferir nível e vazamento.",
                  "messagePreview": "Oi Sidney, aqui é da Maré Auto. A troca de óleo do Civic está no prazo. Quer agendar?",
                  "suggestedServiceIds": []
                }
                """,
        };
        var s = banco.Montar(db, ia: ia);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: true, ct: default);

        Assert.Equal(1, lote.Geradas);
        var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();
        Assert.False(sugestao.AiFallback);
        Assert.Equal("Civic 2008 de Sidney: hora do óleo", sugestao.Headline);
        Assert.Equal(1, ia.Chamadas);
        Assert.Equal(AiUseCase.Radar, ia.Usos[0]);
        Assert.NotNull(sugestao.AiModel);
    }

    [Fact]
    public async Task Ia_fora_do_ar_nao_esvazia_a_fila()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var ia = new RadarBanco.KyLlmFake { Configurado = true, ErroCodigo = "creditos_esgotados" };
        var s = banco.Montar(db, ia: ia);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: true, ct: default);

        Assert.Equal(1, lote.Geradas);
        var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();
        Assert.True(sugestao.AiFallback);
        Assert.False(string.IsNullOrWhiteSpace(sugestao.MessagePreview));
    }

    [Fact]
    public async Task Refil_nao_usa_ia_e_depois_o_worker_melhora_o_texto()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var ia = new RadarBanco.KyLlmFake
        {
            Configurado = true,
            Resposta = """
                {
                  "headline": "Civic 2008 de Sidney: óleo vencido",
                  "body": "Troca vencida há 13 meses.",
                  "messagePreview": "Oi Sidney, o óleo do seu Civic venceu. Quer que a gente agende?",
                  "suggestedServiceIds": []
                }
                """,
        };
        var s = banco.Montar(db, ia: ia);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        var refil = await s.Gerador.RefilarAsync(banco.TenantId, default);
        Assert.Equal(1, refil.Geradas);
        Assert.Equal(0, ia.Chamadas);

        var antes = await db.RadarSuggestions.AsNoTracking().SingleAsync();
        Assert.True(antes.AiFallback);

        var trocados = await s.Gerador.MelhorarTextosAsync(banco.TenantId, 5, default);

        Assert.Equal(1, trocados);
        var depois = await db.RadarSuggestions.AsNoTracking().SingleAsync();
        Assert.False(depois.AiFallback);
        Assert.Equal("Civic 2008 de Sidney: óleo vencido", depois.Headline);
    }

    [Fact]
    public async Task Lote_nao_cria_sugestao_para_veiculo_sem_sinal()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        // Plano em dia e km atualizado: nada a dizer.
        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Ok);
        await db.SaveChangesAsync();

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);

        Assert.Equal(0, lote.Geradas);
        Assert.Equal(0, s.Despachante.Quantos(RadarEventKeys.QueueReady));
    }

    [Fact]
    public async Task Lote_grava_activity_log_do_lote()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, banco.RecepcaoId, "Ana", ct: default);

        var log = await db.ActivityLogs.AsNoTracking().FirstOrDefaultAsync(a => a.Action == "radar.lote_gerado");
        Assert.NotNull(log);
        Assert.Equal(RadarEventKeys.EntidadeLote, log!.EntityType);
    }

    [Fact]
    public async Task Geracoes_manuais_de_hoje_contam_so_as_com_ator()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        var outro = banco.OutroVeiculo(db, "OOO1O11");
        await db.SaveChangesAsync();
        banco.Plano(db, MaintenanceTypeCodes.Coolant, PlanStatus.Overdue, veiculoId: outro.Id);
        await db.SaveChangesAsync();

        await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);                 // worker
        await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, banco.RecepcaoId, "Ana", ct: default);

        var manuais = await s.Gerador.GeracoesManuaisDeHojeAsync(banco.TenantId, RadarBanco.AgoraUtc.Date, default);
        Assert.Equal(1, manuais);
    }

    [Fact]
    public async Task Lote_de_um_tenant_nao_enxerga_veiculo_do_outro()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);

        var sugestoes = await db.RadarSuggestions.IgnoreQueryFilters().AsNoTracking().ToListAsync();
        Assert.All(sugestoes, x => Assert.Equal(banco.TenantId, x.TenantId));
    }
}
