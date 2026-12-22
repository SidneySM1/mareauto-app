using MareAuto.Infrastructure.Services.Meta;

namespace MareAuto.Tests.Meta;

/// <summary>
/// O catálogo dos 28 templates (<c>docs/meta-templates.md</c> §4). O que se mede aqui é o que a
/// Meta cobra na aprovação e não dá para corrigir depois sem outro ciclo de aprovação: nome,
/// idioma, cabeçalho de mídia, botão e <c>payload</c>.
/// </summary>
public class TemplatesDaMetaTests
{
    [Fact]
    public void Sao_28_templates_com_nome_unico() =>
        Assert.Equal(28, TemplatesDaMeta.Todos.Select(t => t.Nome).Distinct(StringComparer.Ordinal).Count());

    [Fact]
    public void Cada_evento_aparece_uma_vez_so() =>
        Assert.Equal(28, TemplatesDaMeta.Todos.Select(t => t.EventKey).Distinct(StringComparer.Ordinal).Count());

    [Fact]
    public void Todo_nome_segue_a_regra_que_a_meta_aceita()
    {
        foreach (var t in TemplatesDaMeta.Todos)
        {
            Assert.StartsWith(TemplatesDaMeta.Prefixo, t.Nome, StringComparison.Ordinal);
            Assert.All(t.Nome, c => Assert.True(char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '_',
                $"{t.Nome} tem caractere que a Meta não aceita em nome de template."));
            // Fonte única do nome: a chave do evento com "." virando "_".
            Assert.Equal(TemplatesDaMeta.NomeDoEvento(t.EventKey), t.Nome);
        }
    }

    [Theory]
    [InlineData("quote.sent", "koryumm_quote_sent")]
    [InlineData("service_order.ready", "koryumm_service_order_ready")]
    [InlineData("appointment.reminder_24h", "koryumm_appointment_reminder_24h")]
    public void Evento_vira_nome_de_template(string evento, string nome) =>
        Assert.Equal(nome, TemplatesDaMeta.Nome(evento));

    [Fact]
    public void Evento_sem_template_devolve_nulo_em_vez_de_lancar()
    {
        Assert.Null(TemplatesDaMeta.Nome("inbound.customer_replied"));
        Assert.Null(TemplatesDaMeta.PorEventKey(null));
        Assert.Null(TemplatesDaMeta.PorNomeDoTemplate("koryumm_nao_existe"));
    }

    [Fact]
    public void Tres_templates_tem_cabecalho_de_midia_e_sao_exatamente_estes()
    {
        var comMidia = TemplatesDaMeta.Todos.Where(t => t.CabecalhoDeMidia is not null).ToList();

        Assert.Equal(3, comMidia.Count);
        Assert.Equal(
            ["koryumm_quote_additional_authorization", "koryumm_quote_sent", "koryumm_service_order_checkin_photos"],
            comMidia.Select(t => t.Nome).Order(StringComparer.Ordinal));

        // 2 DOCUMENT (os dois PDFs de orçamento) e 1 IMAGE (a foto da entrada).
        Assert.Equal(2, comMidia.Count(t => t.CabecalhoDeMidia == TemplatesDaMeta.MidiaDocumento));
        Assert.Equal(1, comMidia.Count(t => t.CabecalhoDeMidia == TemplatesDaMeta.MidiaImagem));
    }

    [Fact]
    public void Vinte_e_cinco_templates_tem_botao_contados_como_no_catalogo()
    {
        // Era 17 até 14/12/2026. Primeiro `service_order.ready_not_collected` ganhou o botão de URL:
        // o dono recebeu aquele aviso e relatou "não tem ação, link, nem nada". O
        // `service_order.ready` levava o botão e a cobrança de retirada não — justamente a que vai
        // para quem ainda não foi buscar o carro. Depois vieram `quote.approved`,
        // `service_order.waiting_parts` e `service_order.eta_changed`, as três que chegam enquanto
        // o cliente está esperando e eram as únicas do meio do serviço sem link. Por fim os cinco
        // que fecham a regra — todo aviso ao cliente cujo evento tem OS leva o link, porque a
        // mensagem sai do número da plataforma e o link é o caminho de volta até a oficina.
        //
        // Os 3 que seguem sem botão nenhum: 2 de AGENDA (não existe OS para apontar) e
        // `service_order.manual_message`, que PERDEU o botão em 15/12/2026 — o evento dele existe
        // sem OS, e um template com botão exige o sufixo em todo envio. O porquê, com a prova,
        // está em `EventoProduzOTokenDoBotaoTests`.
        var comBotao = TemplatesDaMeta.Todos.Where(t => t.TemBotaoUrl || t.RespostasRapidas.Count > 0).ToList();

        Assert.Equal(25, comBotao.Count);
        Assert.Equal(15, TemplatesDaMeta.Todos.Count(t => t.TemBotaoUrl && t.RespostasRapidas.Count == 0));
        Assert.Equal(7, TemplatesDaMeta.Todos.Count(t => !t.TemBotaoUrl && t.RespostasRapidas.Count > 0));
        Assert.Equal(3, TemplatesDaMeta.Todos.Count(t => t.TemBotaoUrl && t.RespostasRapidas.Count > 0));
    }

    [Fact]
    public void Seis_templates_sao_marketing_e_todos_tem_o_opt_out()
    {
        var marketing = TemplatesDaMeta.Todos.Where(t => t.Marketing).ToList();

        Assert.Equal(6, marketing.Count);
        Assert.Equal(
            ["customer.birthday", "customer.tier_up", "customer.vip_granted", "maintenance.due", "radar.matched", "warranty.expiring"],
            marketing.Select(t => t.EventKey).Order(StringComparer.Ordinal));

        // Marketing sem saída é o caminho rápido para o número ser bloqueado: todo template de
        // marketing tem a resposta rápida PARAR, que o InboundWebhookService já reconhece.
        Assert.All(marketing, t => Assert.Contains("PARAR", t.RespostasRapidas));
    }

    [Fact]
    public void Nenhum_template_de_utilidade_oferece_parar_promocoes() =>
        Assert.All(TemplatesDaMeta.Todos.Where(t => !t.Marketing),
            t => Assert.DoesNotContain("PARAR", t.RespostasRapidas));

    [Fact]
    public void Todo_payload_e_um_dos_seis_que_o_webhook_vai_receber()
    {
        string[] conhecidos = ["APROVO", "AUTORIZO", "CONFIRMAR", "PARAR", "AGENDAR", "REMARCAR"];

        foreach (var payload in TemplatesDaMeta.Todos.SelectMany(t => t.RespostasRapidas))
            Assert.Contains(payload, conhecidos);
    }

    [Fact]
    public void Indice_da_resposta_rapida_pula_o_botao_de_url()
    {
        // A Meta exige resposta rápida AGRUPADA; nos 3 templates mistos o URL é o primeiro, então
        // a primeira resposta rápida é o índice 1 — mandar 0 colaria o payload no botão de link.
        var misto = TemplatesDaMeta.PorEventKey("quote.sent")!;
        Assert.True(misto.TemBotaoUrl);
        Assert.Equal(1, misto.PrimeiraRespostaRapida);

        var soRapida = TemplatesDaMeta.PorEventKey("warranty.expiring")!;
        Assert.False(soRapida.TemBotaoUrl);
        Assert.Equal(0, soRapida.PrimeiraRespostaRapida);
    }

    [Fact]
    public void Os_eventos_de_aprovacao_carregam_a_palavra_que_o_backend_ja_reconhece()
    {
        Assert.Contains("APROVO", TemplatesDaMeta.PorEventKey("quote.sent")!.RespostasRapidas);
        Assert.Contains("APROVO", TemplatesDaMeta.PorEventKey("quote.reminder")!.RespostasRapidas);
        Assert.Contains("AUTORIZO", TemplatesDaMeta.PorEventKey("quote.additional_authorization")!.RespostasRapidas);
        Assert.Contains("CONFIRMAR", TemplatesDaMeta.PorEventKey("appointment.reminder_24h")!.RespostasRapidas);
    }

    [Fact]
    public void Idioma_do_catalogo_e_pt_BR() => Assert.Equal("pt_BR", TemplatesDaMeta.Idioma);

    [Theory]
    [InlineData(null, "v21.0")]
    [InlineData("", "v21.0")]
    [InlineData("   ", "v21.0")]
    [InlineData("v21.0", "v21.0")]
    [InlineData("v23.0", "v23.0")]
    [InlineData("v18.0/me", "v21.0")]
    [InlineData("../v21.0", "v21.0")]
    [InlineData("21.0", "v21.0")]
    [InlineData("vabc.0", "v21.0")]
    public void Versao_da_graph_api_nunca_deixa_texto_livre_entrar_na_url(string? versao, string esperado) =>
        Assert.Equal(esperado, MetaCloudClient.VersaoValida(versao));

    [Theory]
    [InlineData("linha um\nlinha dois", "linha um linha dois")]
    [InlineData("com\r\nwindows", "com windows")]
    [InlineData("muitos      espacos", "muitos espacos")]
    [InlineData("  nas pontas  ", "nas pontas")]
    [InlineData(null, "")]
    public void Parametro_sai_sem_o_que_a_meta_recusa(string? entrada, string esperado) =>
        Assert.Equal(esperado, MetaCloudClient.NormalizarParametro(entrada));
}
