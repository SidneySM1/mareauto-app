using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Radar;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Catálogo semeado (PLANO §4.1; NOTIFICACOES §3–4): tem de ser exatamente 59 regras, sem chave
/// repetida, com template para todo canal que a regra usa e sem variável fora do catálogo de §2.
/// </summary>
public sealed class MessagingSeedDefaultsTests : MensagensTestBase
{
    [Fact]
    public void O_catalogo_tem_exatamente_59_eventos()
    {
        Assert.Equal(59, MessagingSeedDefaults.TotalDeEventos);
        Assert.Equal(MessagingSeedDefaults.TotalDeEventos, MessagingSeedDefaults.Eventos.Count);
    }

    [Fact]
    public void Nenhuma_chave_de_evento_repetida()
    {
        var chaves = MessagingSeedDefaults.Eventos.Select(e => e.Key).ToList();

        Assert.Equal(chaves.Count, chaves.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task O_seed_cria_59_regras_e_os_templates_no_tenant()
    {
        await using var db = NovoDb();

        await SeedData.SeedMensagensAsync(db, TenantId, default);

        Assert.Equal(59, await db.NotificationRules.IgnoreQueryFilters().CountAsync(r => r.TenantId == TenantId));
        Assert.Equal(MessagingSeedDefaults.TotalDeTemplates,
            await db.MessageTemplates.IgnoreQueryFilters().CountAsync(t => t.TenantId == TenantId));
    }

    [Fact]
    public async Task O_seed_e_idempotente_e_nao_pisa_em_edicao_da_oficina()
    {
        await using var db = NovoDb();
        await SeedData.SeedMensagensAsync(db, TenantId, default);

        // A oficina reescreveu o texto e desligou a regra.
        var template = await db.MessageTemplates.IgnoreQueryFilters()
            .FirstAsync(t => t.EventKey == "service_order.ready" && t.Audience == Audience.Customer);
        template.Body = "Texto da oficina";
        template.IsSystemDefault = false;

        var regra = await db.NotificationRules.IgnoreQueryFilters().FirstAsync(r => r.EventKey == "service_order.ready");
        regra.Enabled = false;
        regra.IsSystemDefault = false;
        await db.SaveChangesAsync();

        await SeedData.SeedMensagensAsync(db, TenantId, default);

        Assert.Equal(59, await db.NotificationRules.IgnoreQueryFilters().CountAsync(r => r.TenantId == TenantId));
        Assert.Equal("Texto da oficina", template.Body);
        Assert.False(regra.Enabled);
    }

    [Fact]
    public void Aniversario_nasce_desligado_e_e_marketing()
    {
        var evento = MessagingSeedDefaults.Buscar("customer.birthday");

        Assert.NotNull(evento);
        Assert.False(evento.LigadoPorPadrao);
        Assert.True(evento.Marketing);
    }

    [Fact]
    public void Eventos_de_marketing_sao_exatamente_os_quatro_do_documento()
    {
        var marketing = MessagingSeedDefaults.Eventos.Where(e => e.Marketing).Select(e => e.Key).OrderBy(k => k, StringComparer.Ordinal);

        Assert.Equal(DedupePolicy.EventosDeMarketing.OrderBy(k => k, StringComparer.Ordinal), marketing);
    }

    [Fact]
    public void Todo_evento_de_marketing_oferece_o_link_de_opt_out_ao_cliente()
    {
        foreach (var evento in MessagingSeedDefaults.Eventos.Where(e => e.Marketing))
        {
            var ao = evento.Templates.FirstOrDefault(t => t.Audiencia == Audience.Customer);
            Assert.NotNull(ao);
            Assert.Contains("{{link.optout}}", ao.Corpo);
        }
    }

    [Fact]
    public void Todo_canal_de_cliente_tem_modelo_de_cliente()
    {
        // Exceção: mensagem avulsa não tem modelo — o texto é escrito na hora por uma pessoa.
        foreach (var evento in MessagingSeedDefaults.Eventos)
        {
            if (evento.Key == "service_order.manual_message") continue;
            if (!evento.Canais.Contains(NotificationChannel.WhatsAppCustomer)) continue;

            Assert.Contains(evento.Templates, t => t.Canal == TemplateChannel.WhatsApp && t.Audiencia == Audience.Customer);
        }
    }

    [Fact]
    public void Todo_canal_de_equipe_tem_algum_texto_de_equipe()
    {
        foreach (var evento in MessagingSeedDefaults.Eventos)
        {
            var paraEquipe = evento.Canais.Any(c =>
                c is NotificationChannel.InApp or NotificationChannel.WhatsAppTeam
                  or NotificationChannel.WhatsAppGroup or NotificationChannel.Email);
            if (!paraEquipe) continue;

            Assert.Contains(evento.Templates, t => t.Audiencia == Audience.Team);
        }
    }

    [Fact]
    public void Nenhum_modelo_padrao_usa_variavel_fora_do_catalogo()
    {
        var problemas = new List<string>();
        foreach (var evento in MessagingSeedDefaults.Eventos)
        foreach (var t in evento.Templates)
        {
            var avisos = MessagingVariables.Avisos(t.Corpo).Concat(MessagingVariables.Avisos(t.Assunto)).ToList();
            if (avisos.Count > 0) problemas.Add($"{evento.Key} ({t.Canal}/{t.Audiencia}): {string.Join(", ", avisos)}");
        }

        Assert.Empty(problemas);
    }

    [Fact]
    public void Nenhum_modelo_padrao_passa_de_mil_caracteres()
    {
        foreach (var evento in MessagingSeedDefaults.Eventos)
        foreach (var t in evento.Templates)
            Assert.True(t.Corpo.Length <= 1000, $"{evento.Key} ({t.Canal}/{t.Audiencia}) tem {t.Corpo.Length} caracteres.");
    }

    [Fact]
    public void Pedido_de_peca_cai_na_recepcao_quando_nao_ha_estoquista()
    {
        var evento = MessagingSeedDefaults.Buscar("service_order.parts_requested");

        Assert.NotNull(evento);
        Assert.Equal([UserRole.Stock], evento.Papeis);
        Assert.Equal([UserRole.Receptionist], evento.PapeisFallback);
    }

    [Fact]
    public void Os_tres_eventos_que_sempre_saem_nao_coalescem()
    {
        foreach (var chave in DedupePolicy.SemCoalescencia)
        {
            var evento = MessagingSeedDefaults.Buscar(chave);
            Assert.NotNull(evento);
            Assert.Equal(0, evento.CoalesceMinutos);
        }
    }

    /// <summary>
    /// O tom dos textos ao CLIENTE (pedido do dono em 07/12/2026: "as mensagens podem ser mais
    /// frufru, com emojis"). Não é teste de gosto: trava o que quebraria se alguém reescrevesse os
    /// modelos sem perceber — mensagem de cliente sem nenhum emoji volta ao tom de banco, e três ou
    /// mais viram anúncio de refrigerante no WhatsApp de uma oficina.
    ///
    /// O aniversário é o único que pode exagerar, e o do Radar não entra: o corpo é
    /// <c>{{radar.sugestao}}</c>, escrito pela IA e validado em RadarTextService.
    /// </summary>
    [Fact]
    public void Todo_texto_ao_cliente_tem_um_ou_dois_emojis()
    {
        var problemas = new List<string>();

        foreach (var evento in MessagingSeedDefaults.Eventos)
        {
            var ao = evento.Templates.FirstOrDefault(t => t.Audiencia == Audience.Customer);
            if (ao is null) continue;
            if (ao.Corpo.Contains("{{radar.sugestao}}", StringComparison.Ordinal)) continue;

            var emojis = RadarTextService.ContarEmojis(ao.Corpo);
            var teto = evento.Key == "customer.birthday" ? 3 : 2;
            if (emojis is < 1) problemas.Add($"{evento.Key}: sem emoji");
            if (emojis > teto) problemas.Add($"{evento.Key}: {emojis} emojis (teto {teto})");
        }

        Assert.Empty(problemas);
    }
}
