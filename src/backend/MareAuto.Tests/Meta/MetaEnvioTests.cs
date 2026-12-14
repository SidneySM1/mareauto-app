using System.Net;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Meta;

namespace MareAuto.Tests.Meta;

/// <summary>
/// O CORPO que sai para a Graph API. É o teste que mais importa deste módulo: na Meta o corpo
/// errado não vira exceção, vira mensagem recusada (<c>132000</c>) ou — pior — mensagem entregue
/// com os valores trocados, porque parâmetro de template é POSICIONAL e não tem nome.
///
/// <para><b>Nada aqui chama a Meta de verdade</b> — a rede é o <c>HandlerFalso</c>.</para>
/// </summary>
public class MetaEnvioTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    // ───────────────────────── Template simples ─────────────────────────

    [Fact]
    public async Task Template_simples_monta_o_corpo_que_a_meta_espera()
    {
        var (sender, rede) = MetaBanco.Montar();

        var r = await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_service_order_ready",
            ["Sidney", "Civic", "ABC-1D23", "R$ 389,90", "8h às 18h"],
            botao: "tok-os-123"), default);

        Assert.True(r.Ok);
        Assert.Equal(MetaBanco.Wamid, r.ProviderMessageId);

        var corpo = MetaBanco.CorpoEnviado(rede);
        Assert.Equal("whatsapp", corpo.GetProperty("messaging_product").GetString());
        Assert.Equal("individual", corpo.GetProperty("recipient_type").GetString());
        Assert.Equal(MetaBanco.Destino, corpo.GetProperty("to").GetString());
        Assert.Equal("template", corpo.GetProperty("type").GetString());
        Assert.Equal("koryumm_service_order_ready", corpo.GetProperty("template").GetProperty("name").GetString());
        Assert.Equal("pt_BR", corpo.GetProperty("template").GetProperty("language").GetProperty("code").GetString());
    }

    [Fact]
    public async Task Parametros_do_corpo_saem_na_ordem_de_1_a_n()
    {
        var (sender, rede) = MetaBanco.Montar();

        await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_appointment_created",
            ["Sidney", "12/12", "14h", "revisão", "Civic", "Maré Auto", "Av. Beira Mar, 100"]), default);

        var corpoBody = MetaBanco.Componente(MetaBanco.CorpoEnviado(rede), "body");
        Assert.Equal(
            ["Sidney", "12/12", "14h", "revisão", "Civic", "Maré Auto", "Av. Beira Mar, 100"],
            MetaBanco.Textos(corpoBody));

        // Todo parâmetro é {"type":"text","text":"…"} — a Cloud API não tem parâmetro nomeado no corpo.
        Assert.All(corpoBody.GetProperty("parameters").EnumerateArray(),
            p => Assert.Equal("text", p.GetProperty("type").GetString()));
    }

    [Fact]
    public async Task Rota_e_autenticacao_seguem_o_contrato_da_graph_api()
    {
        var (sender, rede) = MetaBanco.Montar();

        await sender.SendTemplateAsync(Tenant, MetaBanco.Destino,
            MetaBanco.Pedido("koryumm_appointment_rescheduled_or_cancelled", ["Sidney", "remarcado", "19/12", "14:00"]), default);

        Assert.Equal(
            $"https://graph.facebook.com/{ConfiguracaoDaMeta.ApiVersionPadrao}/{MetaBanco.PhoneNumberId}/messages",
            rede.Chamadas[0]);

        var pedido = rede.Pedidos[0];
        Assert.Equal(HttpMethod.Post, pedido.Method);
        // Bearer, e não o header "token" da uazapi.
        Assert.Equal($"Bearer {MetaBanco.Token}", pedido.Headers.GetValues("Authorization").Single());
    }

    [Fact]
    public async Task Versao_da_api_vem_da_configuracao_e_valor_estranho_cai_no_padrao()
    {
        var (comVersao, rede1) = MetaBanco.Montar(config: MetaBanco.Config(apiVersion: "v23.0"));
        await comVersao.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido("koryumm_appointment_rescheduled_or_cancelled", ["a", "b", "c", "d"]), default);
        Assert.Contains("/v23.0/", rede1.Chamadas[0]);

        var (torto, rede2) = MetaBanco.Montar(config: MetaBanco.Config(apiVersion: "../../me"));
        await torto.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido("koryumm_appointment_rescheduled_or_cancelled", ["a", "b", "c", "d"]), default);
        Assert.Contains($"/{ConfiguracaoDaMeta.ApiVersionPadrao}/", rede2.Chamadas[0]);
    }

    // ───────────────────────── Com mídia no cabeçalho ─────────────────────────

    [Fact]
    public async Task Template_com_pdf_monta_cabecalho_de_documento_com_filename()
    {
        var (sender, rede) = MetaBanco.Montar();

        var r = await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_quote_sent",
            ["Sidney", "Civic", "93", "4", "R$ 1.280,00", "19/12"],
            midia: new MediaMessage("https://arquivos.mareauto.site/orcamento-93.pdf", "document", FileName: "orcamento-93.pdf"),
            botao: "tok-orc-93"), default);

        Assert.True(r.Ok);

        var corpo = MetaBanco.CorpoEnviado(rede);
        var header = MetaBanco.Componente(corpo, "header");
        var parametro = header.GetProperty("parameters").EnumerateArray().Single();

        Assert.Equal("document", parametro.GetProperty("type").GetString());
        Assert.Equal("https://arquivos.mareauto.site/orcamento-93.pdf", parametro.GetProperty("document").GetProperty("link").GetString());
        Assert.Equal("orcamento-93.pdf", parametro.GetProperty("document").GetProperty("filename").GetString());

        // Cabeçalho ANTES do corpo: a Meta lê os componentes como declarados no template.
        Assert.Equal("header", MetaBanco.Componentes(corpo)[0].GetProperty("type").GetString());
        Assert.Equal("body", MetaBanco.Componentes(corpo)[1].GetProperty("type").GetString());
    }

    [Fact]
    public async Task Template_de_foto_monta_cabecalho_de_imagem_sem_filename()
    {
        var (sender, rede) = MetaBanco.Montar();

        await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_service_order_checkin_photos",
            ["Sidney", "Civic", "93"],
            midia: new MediaMessage("https://arquivos.mareauto.site/frente.jpg", "image"),
            botao: "tok-os-93"), default);

        var parametro = MetaBanco.Componente(MetaBanco.CorpoEnviado(rede), "header")
            .GetProperty("parameters").EnumerateArray().Single();

        Assert.Equal("image", parametro.GetProperty("type").GetString());
        Assert.Equal("https://arquivos.mareauto.site/frente.jpg", parametro.GetProperty("image").GetProperty("link").GetString());
        Assert.False(parametro.GetProperty("image").TryGetProperty("filename", out _));
    }

    [Fact]
    public async Task O_tipo_do_cabecalho_e_o_aprovado_na_meta_nao_o_que_o_chamador_mandou()
    {
        var (sender, rede) = MetaBanco.Montar();

        // O chamador diz "image"; o template koryumm_quote_sent foi aprovado com cabeçalho DOCUMENT.
        // Mandar parâmetro de imagem num cabeçalho de documento é recusa garantida (132000).
        await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_quote_sent",
            ["a", "b", "c", "d", "e", "f"],
            midia: new MediaMessage("https://arquivos.mareauto.site/orcamento.pdf", "image"),
            botao: "tok"), default);

        var parametro = MetaBanco.Componente(MetaBanco.CorpoEnviado(rede), "header")
            .GetProperty("parameters").EnumerateArray().Single();

        Assert.Equal("document", parametro.GetProperty("type").GetString());
    }

    // ───────────────────────── Botões ─────────────────────────

    [Fact]
    public async Task Botao_de_url_vai_como_sufixo_no_indice_0()
    {
        var (sender, rede) = MetaBanco.Montar();

        await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_survey_sent", ["Sidney", "Maré Auto"], botao: "tok-pesquisa-7"), default);

        var botao = MetaBanco.Componente(MetaBanco.CorpoEnviado(rede), "button", "url");
        Assert.Equal("0", botao.GetProperty("index").GetString());

        var parametro = botao.GetProperty("parameters").EnumerateArray().Single();
        Assert.Equal("text", parametro.GetProperty("type").GetString());
        // Só o TOKEN: na Meta a variável de botão de URL é sufixo do endereço fixo do template.
        Assert.Equal("tok-pesquisa-7", parametro.GetProperty("text").GetString());
    }

    [Fact]
    public async Task Resposta_rapida_leva_o_payload_do_catalogo_e_nao_o_rotulo()
    {
        var (sender, rede) = MetaBanco.Montar();

        await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_quote_sent",
            ["Sidney", "Civic", "93", "4", "R$ 1.280,00", "19/12"],
            midia: new MediaMessage("https://arquivos.mareauto.site/o.pdf", "document", FileName: "o.pdf"),
            botao: "tok-orc-93"), default);

        var rapida = MetaBanco.Componente(MetaBanco.CorpoEnviado(rede), "button", "quick_reply");

        // O botão diz "Aprovar tudo" para o cliente e entrega APROVO para o backend — é o que faz
        // PalavrasDeAprovacao continuar valendo sem relaxar nada (meta-templates.md §6.4).
        Assert.Equal("1", rapida.GetProperty("index").GetString());
        var parametro = rapida.GetProperty("parameters").EnumerateArray().Single();
        Assert.Equal("payload", parametro.GetProperty("type").GetString());
        Assert.Equal("APROVO", parametro.GetProperty("payload").GetString());
    }

    [Fact]
    public async Task Duas_respostas_rapidas_sem_botao_de_url_comecam_no_indice_0()
    {
        var (sender, rede) = MetaBanco.Montar();

        await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_warranty_expiring", ["Sidney", "motor", "Civic", "20/01"]), default);

        var rapidas = MetaBanco.Componentes(MetaBanco.CorpoEnviado(rede))
            .Where(c => c.TryGetProperty("sub_type", out var s) && s.GetString() == "quick_reply")
            .ToList();

        Assert.Equal(["0", "1"], rapidas.Select(b => b.GetProperty("index").GetString() ?? string.Empty));
        Assert.Equal(["AGENDAR", "PARAR"],
            rapidas.Select(b => b.GetProperty("parameters")[0].GetProperty("payload").GetString() ?? string.Empty));
    }

    [Fact]
    public async Task Template_sem_botao_nenhum_nao_manda_componente_de_botao()
    {
        var (sender, rede) = MetaBanco.Montar();

        // A FIXTURE DE "SEM BOTÃO" É DE AGENDA, de propósito.
        //
        // Ela já trocou duas vezes em 14/12/2026: `waiting_parts` e depois `cancelled` ganharam
        // botão de URL no mesmo dia, porque a regra virou "todo aviso ao cliente com OS leva o
        // link". `appointment.rescheduled_or_cancelled` é estável para este papel: o evento é de
        // AGENDA e não tem OS, então não há link para pôr nele.
        await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_appointment_rescheduled_or_cancelled", ["Sidney", "remarcado", "19/12", "14:00"]), default);

        var componentes = MetaBanco.Componentes(MetaBanco.CorpoEnviado(rede));
        Assert.Single(componentes);
        Assert.Equal("body", componentes[0].GetProperty("type").GetString());
    }

    // ───────────────────────── Parâmetros proibidos ─────────────────────────

    [Fact]
    public async Task Quebra_de_linha_no_parametro_e_achatada_porque_a_meta_recusa()
    {
        var (sender, rede) = MetaBanco.Montar();

        // `botao:` preenchido porque a mensagem avulsa ganhou botão de URL em 14/12/2026, e o
        // sender RECUSA mandar template com botão sem o token (`MetaWhatsAppSender`). O que se
        // mede aqui é outra coisa — o achatamento da quebra de linha —, e sem o token o envio
        // nem chegaria a acontecer.
        await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_service_order_manual_message",
            ["Sidney", "Maré Auto", "Civic", "93", "Chegou a peça.\nPode buscar    amanhã."],
            botao: "OXCiAYCT33Gfz"), default);

        var textos = MetaBanco.Textos(MetaBanco.Componente(MetaBanco.CorpoEnviado(rede), "body"));
        Assert.Equal("Chegou a peça. Pode buscar amanhã.", textos[4]);
        Assert.DoesNotContain("\n", textos[4]);
    }

    [Fact]
    public async Task Parametro_vazio_nao_sai_e_nao_se_repete()
    {
        var (sender, rede) = MetaBanco.Montar();

        var r = await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_appointment_rescheduled_or_cancelled", ["Sidney", "   ", "19/12", "14:00"]), default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Contains("{{2}}", r.Error);
        Assert.Empty(rede.Chamadas);
    }

    [Fact]
    public async Task Template_de_midia_sem_arquivo_falha_antes_da_rede()
    {
        var (sender, rede) = MetaBanco.Montar();

        var r = await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_quote_sent", ["a", "b", "c", "d", "e", "f"], botao: "tok"), default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Contains("PDF", r.Error);
        Assert.Empty(rede.Chamadas);
    }

    [Fact]
    public async Task Template_com_botao_de_link_sem_token_falha_antes_da_rede()
    {
        var (sender, rede) = MetaBanco.Montar();

        var r = await sender.SendTemplateAsync(Tenant, MetaBanco.Destino, MetaBanco.Pedido(
            "koryumm_service_order_checked_in", ["Sidney", "Civic", "ABC-1D23", "Maré Auto", "93"]), default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Contains("token do endereço", r.Error);
        Assert.Empty(rede.Chamadas);
    }

    [Fact]
    public async Task Template_fora_do_catalogo_ainda_e_enviado_so_com_o_que_o_pedido_trouxe()
    {
        var (sender, rede) = MetaBanco.Montar();

        // Catálogo local pode ficar atrás do que a Meta aprovou. Nesse caso quem manda é o pedido:
        // bloquear aqui impediria um template novo de funcionar até alguém editar o C#.
        var r = await sender.SendTemplateAsync(Tenant, MetaBanco.Destino,
            MetaBanco.Pedido("koryumm_template_que_ainda_nao_existe_aqui", ["Sidney"]), default);

        Assert.True(r.Ok);
        var componentes = MetaBanco.Componentes(MetaBanco.CorpoEnviado(rede));
        Assert.Single(componentes);
        Assert.Equal(["Sidney"], MetaBanco.Textos(componentes[0]));
    }

    // ───────────────────────── Texto livre e mídia solta ─────────────────────────

    [Fact]
    public async Task Texto_livre_sai_como_type_text_sem_previa_de_link()
    {
        var (sender, rede) = MetaBanco.Montar();

        var r = await sender.SendTextAsync(Tenant, MetaBanco.Destino, "Pode buscar o carro hoje!", default);

        Assert.True(r.Ok);
        var corpo = MetaBanco.CorpoEnviado(rede);
        Assert.Equal("text", corpo.GetProperty("type").GetString());
        Assert.Equal("Pode buscar o carro hoje!", corpo.GetProperty("text").GetProperty("body").GetString());
        Assert.False(corpo.GetProperty("text").GetProperty("preview_url").GetBoolean());
    }

    [Fact]
    public async Task Midia_solta_de_documento_leva_filename_e_legenda()
    {
        var (sender, rede) = MetaBanco.Montar();

        await sender.SendMediaAsync(Tenant, MetaBanco.Destino,
            new MediaMessage("https://arquivos.mareauto.site/o.pdf", "document", "Seu orçamento", "o.pdf"), default);

        var corpo = MetaBanco.CorpoEnviado(rede);
        Assert.Equal("document", corpo.GetProperty("type").GetString());
        var doc = corpo.GetProperty("document");
        Assert.Equal("o.pdf", doc.GetProperty("filename").GetString());
        Assert.Equal("Seu orçamento", doc.GetProperty("caption").GetString());
    }

    [Fact]
    public async Task Audio_nao_leva_legenda_porque_a_meta_recusa_o_campo()
    {
        var (sender, rede) = MetaBanco.Montar();

        await sender.SendMediaAsync(Tenant, MetaBanco.Destino,
            new MediaMessage("https://arquivos.mareauto.site/a.ogg", "audio", "não cabe aqui"), default);

        var corpo = MetaBanco.CorpoEnviado(rede);
        Assert.Equal("audio", corpo.GetProperty("type").GetString());
        Assert.False(corpo.GetProperty("audio").TryGetProperty("caption", out _));
    }

    // ───────────────────────── Destino ─────────────────────────

    [Theory]
    [InlineData("(85) 99430-8471", "5585994308471")]
    [InlineData("5585994308471", "5585994308471")]
    [InlineData("5585994308471:52@s.whatsapp.net", "5585994308471")]
    public async Task Destino_vira_e164_sem_mais(string entrada, string esperado)
    {
        var (sender, rede) = MetaBanco.Montar();

        await sender.SendTextAsync(Tenant, entrada, "oi", default);

        Assert.Equal(esperado, MetaBanco.CorpoEnviado(rede).GetProperty("to").GetString());
    }

    [Fact]
    public async Task Grupo_e_recusado_aqui_e_nao_na_rede()
    {
        var (sender, rede) = MetaBanco.Montar();

        var r = await sender.SendTextAsync(Tenant, "120363024512345678@g.us", "aviso da equipe", default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Contains("não envia para grupo", r.Error);
        Assert.Contains("uazapi", r.Error);
        Assert.Empty(rede.Chamadas);
    }

    [Fact]
    public async Task Telefone_impossivel_nao_vira_tentativa_de_envio()
    {
        var (sender, rede) = MetaBanco.Montar();

        var r = await sender.SendTextAsync(Tenant, "123", "oi", default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Empty(rede.Chamadas);
    }

    // ───────────────────────── Resposta de sucesso ─────────────────────────

    [Fact]
    public void Wamid_e_wa_id_sao_lidos_da_resposta()
    {
        using var doc = JsonDocument.Parse(MetaBanco.EnvelopeDeSucesso);
        var r = MetaCloudClient.LerEnvio(doc);

        Assert.Equal(MetaBanco.Wamid, r.MessageId);
        Assert.Equal(MetaBanco.Destino, r.WaId);
    }

    [Fact]
    public async Task Resposta_sem_messages_nao_quebra_o_envio()
    {
        var (sender, _) = MetaBanco.Montar(_ => MetaBanco.Resposta(HttpStatusCode.OK, """{"messaging_product":"whatsapp"}"""));

        var r = await sender.SendTextAsync(Tenant, MetaBanco.Destino, "oi", default);

        Assert.True(r.Ok);
        Assert.Null(r.ProviderMessageId);
    }
}
