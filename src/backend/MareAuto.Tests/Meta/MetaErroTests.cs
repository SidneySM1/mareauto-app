using System.Net;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Meta;

namespace MareAuto.Tests.Meta;

/// <summary>
/// Classificação de erro — o que decide se o <c>OutboxWorker</c> tenta de novo (1 min, 5 min,
/// 30 min) ou marca <c>Failed</c> na hora.
///
/// <para>
/// O ponto que justifica estes testes: na Graph API o <b>status HTTP não basta</b>. A Meta devolve
/// 400 para "fora da janela de 24 h" (definitivo: só template resolve) e também para "limite de
/// taxa" (transitório). Quem olha só o 400 erra um dos dois — e errar para o lado de repetir faz a
/// fila insistir por 36 minutos num token vencido.
/// </para>
/// </summary>
public class MetaErroTests
{
    private static readonly Guid Tenant = Guid.CreateVersion7();

    // ───────────────────────── A tabela ─────────────────────────

    [Theory]
    // Token e permissão: é configuração, não acontece de melhorar sozinho.
    [InlineData(401, null, false)]
    [InlineData(403, null, false)]
    [InlineData(400, 190, false)]
    [InlineData(400, 0, false)]
    [InlineData(403, 200, false)]
    // Template: inexistente, não aprovado, pausado, parâmetro fora do aprovado.
    [InlineData(400, 132000, false)]
    [InlineData(404, 132001, false)]
    [InlineData(400, 132005, false)]
    [InlineData(400, 132012, false)]
    [InlineData(400, 132015, false)]
    [InlineData(400, 132016, false)]
    // Janela de 24 h fechada: repetir não abre janela; precisa de template.
    [InlineData(400, 131047, false)]
    // Destino e conta.
    [InlineData(400, 131026, false)]
    [InlineData(400, 131042, false)]
    [InlineData(400, 131053, false)]
    [InlineData(400, 133010, false)]
    [InlineData(400, 368, false)]
    // Limite de taxa: a Meta está dizendo "mais devagar", não "nunca".
    [InlineData(429, null, true)]
    [InlineData(400, 130429, true)]
    [InlineData(400, 131048, true)]
    [InlineData(400, 80007, true)]
    // Lado da Meta.
    [InlineData(500, null, true)]
    [InlineData(502, null, true)]
    [InlineData(503, null, true)]
    [InlineData(500, 131000, true)]
    [InlineData(503, 131016, true)]
    // Rede: sem status HTTP nenhum (timeout, DNS, conexão recusada).
    [InlineData(null, null, true)]
    // 4xx genérico sem código: não se repete.
    [InlineData(404, null, false)]
    [InlineData(422, null, false)]
    public void Codigo_da_meta_manda_mais_que_o_status_http(int? status, int? codigo, bool repetivel) =>
        Assert.Equal(repetivel, MetaCloudClient.EhRepetivel(status, codigo));

    [Fact]
    public async Task Token_vencido_nao_se_repete_e_o_erro_diz_o_que_fazer()
    {
        var (sender, _) = MetaBanco.Montar(_ => MetaBanco.Resposta(
            HttpStatusCode.Unauthorized,
            MetaBanco.EnvelopeDeErro(190, 463, "Error validating access token: Session has expired")));

        var r = await sender.SendTextAsync(Tenant, MetaBanco.Destino, "oi", default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Equal(401, r.StatusCode);
        Assert.Contains("usuário de sistema", r.Error);
        // O código da Meta fica GRAVADO no erro: "falhou ao enviar" sem ele é indepurável.
        Assert.Contains("Meta 190/463", r.Error);
        Assert.Contains("HTTP 401", r.Error);
    }

    [Fact]
    public async Task Fora_da_janela_de_24h_explica_que_precisa_de_template()
    {
        var (sender, _) = MetaBanco.Montar(_ => MetaBanco.Resposta(
            HttpStatusCode.BadRequest, MetaBanco.EnvelopeDeErro(131047, 2494055, "Re-engagement message")));

        var r = await sender.SendTextAsync(Tenant, MetaBanco.Destino, "oi", default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Contains("24 h", r.Error);
        Assert.Contains("template", r.Error);
        Assert.Contains("Meta 131047", r.Error);
    }

    [Fact]
    public async Task Template_nao_aprovado_nao_se_repete_e_aponta_o_catalogo()
    {
        var (sender, _) = MetaBanco.Montar(_ => MetaBanco.Resposta(
            HttpStatusCode.NotFound, MetaBanco.EnvelopeDeErro(132001, 2494010, "Template name does not exist")));

        var r = await sender.SendTemplateAsync(Tenant, MetaBanco.Destino,
            MetaBanco.Pedido("koryumm_appointment_rescheduled_or_cancelled", ["Sidney", "remarcado", "19/12", "14:00"]), default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Contains("docs/meta-templates.md", r.Error);
        Assert.Contains("Meta 132001", r.Error);
    }

    [Fact]
    public async Task Limite_de_taxa_se_repete()
    {
        var (sender, _) = MetaBanco.Montar(_ => MetaBanco.Resposta(
            HttpStatusCode.BadRequest, MetaBanco.EnvelopeDeErro(130429, null, "Rate limit hit")));

        var r = await sender.SendTextAsync(Tenant, MetaBanco.Destino, "oi", default);

        Assert.False(r.Ok);
        Assert.True(r.Retryable);
        Assert.Equal(400, r.StatusCode);
    }

    [Fact]
    public async Task Meta_fora_do_ar_se_repete()
    {
        var (sender, _) = MetaBanco.Montar(_ => MetaBanco.Resposta(
            HttpStatusCode.ServiceUnavailable, MetaBanco.EnvelopeDeErro(131016, null, "Service unavailable")));

        var r = await sender.SendTextAsync(Tenant, MetaBanco.Destino, "oi", default);

        Assert.True(r.Retryable);
        Assert.Equal(503, r.StatusCode);
    }

    [Fact]
    public async Task Falha_de_rede_se_repete_e_nao_tem_status()
    {
        var (sender, _) = MetaBanco.Montar(_ => throw new HttpRequestException("Connection refused"));

        var r = await sender.SendTextAsync(Tenant, MetaBanco.Destino, "oi", default);

        Assert.False(r.Ok);
        Assert.True(r.Retryable);
        Assert.Null(r.StatusCode);
        Assert.Contains("falar com a Meta", r.Error);
    }

    [Fact]
    public async Task Erro_sem_corpo_json_ainda_classifica_pelo_status()
    {
        var (sender, _) = MetaBanco.Montar(_ => new HttpResponseMessage(HttpStatusCode.BadGateway)
        {
            Content = new StringContent("<html>502 Bad Gateway</html>"),
        });

        var r = await sender.SendTextAsync(Tenant, MetaBanco.Destino, "oi", default);

        Assert.True(r.Retryable);
        Assert.Contains("HTTP 502", r.Error);
    }

    [Fact]
    public void Erro_da_graph_api_e_lido_com_code_subcode_e_mensagem()
    {
        var erro = MetaCloudClient.LerErro(MetaBanco.EnvelopeDeErro(132000, 2494049, "number of localizable_params"));

        Assert.Equal(132000, erro.Codigo);
        Assert.Equal(2494049, erro.Subcodigo);
        Assert.Contains("localizable_params", erro.Mensagem);
    }

    [Fact]
    public void Corpo_que_nao_e_json_nao_derruba_a_leitura_do_erro() =>
        Assert.Equal(MetaErro.Vazio, MetaCloudClient.LerErro("<html>502</html>"));

    // ───────────────────────── Sem configuração (de AMBIENTE) ─────────────────────────
    //
    // A configuração da Meta é da PLATAFORMA e vem do ambiente (`Meta__PhoneNumberId`,
    // `Meta__Token`), não de uma linha por oficina. "Não configurado", aqui, é um servidor sem
    // essas variáveis — e o efeito é o mesmo de antes: não se chama a Meta e não se repete.

    [Fact]
    public void Configurado_exige_id_do_numero_E_token()
    {
        Assert.True(MetaBanco.Config().Configurado);
        Assert.False(MetaBanco.SemConfiguracao().Configurado);
        Assert.False(MetaBanco.Config(token: null).Configurado);
        Assert.False(MetaBanco.Config(phoneNumberId: null).Configurado);

        // `wabaId` só serve para administrar template: faltar não deixa o WhatsApp mudo.
        Assert.True(MetaBanco.Config(wabaId: null).Configurado);
    }

    [Fact]
    public async Task Sem_as_variaveis_de_ambiente_nao_chama_a_meta_e_nao_repete()
    {
        var (sender, rede) = MetaBanco.Montar(config: MetaBanco.SemConfiguracao());

        var r = await sender.SendTextAsync(Tenant, MetaBanco.Destino, "oi", default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Empty(rede.Chamadas);
        Assert.Contains("não configurado", r.Error);
        // "neste servidor", não "nesta oficina": não há nada que a oficina possa fazer na tela.
        Assert.Contains("servidor", r.Error);
    }

    [Fact]
    public async Task Com_id_do_numero_e_sem_token_a_falha_e_definitiva_e_diz_a_chave_que_falta()
    {
        // Metade configurada é o engano real de quem escreve o compose. A mensagem cita o nome da
        // chave porque quem resolve isso é quem mexe no ambiente, não quem usa a oficina.
        var (cliente, rede) = MetaBanco.MontarCliente(config: MetaBanco.Config(token: null));

        var erro = await Assert.ThrowsAsync<MetaException>(() =>
            cliente.SendAsync(Tenant, MetaCloudClient.CorpoDeTexto(MetaBanco.Destino, "oi"), default));

        Assert.False(erro.Retryable);
        Assert.Contains(ConfiguracaoDaMeta.ChaveToken, erro.Message);
        Assert.Empty(rede.Chamadas);
    }

    [Fact]
    public async Task Telefone_no_lugar_do_phone_number_id_e_erro_de_configuracao_com_nome()
    {
        // Erro que quem configura comete: colar o NÚMERO em vez do phone_number_id.
        var (sender, rede) = MetaBanco.Montar(config: MetaBanco.Config(phoneNumberId: "+55 85 99430-8471"));

        var r = await sender.SendTextAsync(Tenant, MetaBanco.Destino, "oi", default);

        Assert.False(r.Ok);
        Assert.False(r.Retryable);
        Assert.Contains("phone_number_id", r.Error);
        Assert.Empty(rede.Chamadas);
    }

    // ───────────────────────── Identidade do provedor ─────────────────────────

    [Fact]
    public void Provedor_e_meta_e_ele_nao_atende_grupo()
    {
        var (sender, _) = MetaBanco.Montar();

        Assert.Equal(IntegrationProviders.Meta, sender.Provedor);
        Assert.False(sender.AtendeGrupo);
    }

    [Fact]
    public async Task Listar_grupos_devolve_vazio_sem_lancar_e_sem_tocar_na_rede()
    {
        var (sender, rede) = MetaBanco.Montar();

        // A Cloud API não tem grupo. Isso é fato do provedor, não falha: lançar aqui faria a tela
        // de Integrações e o IntegrationHealthWorker mostrarem erro onde não há erro.
        var grupos = await sender.ListGroupsAsync(Tenant, default);

        Assert.Empty(grupos);
        Assert.Empty(rede.Chamadas);
    }

    [Fact]
    public async Task Listar_grupos_nao_lanca_nem_sem_configuracao()
    {
        var (sender, _) = MetaBanco.Montar(config: MetaBanco.SemConfiguracao());

        Assert.Empty(await sender.ListGroupsAsync(Tenant, default));
    }

    // ───────────────────────── Status do número ─────────────────────────

    [Fact]
    public async Task Status_le_o_numero_e_a_qualidade_e_fica_em_cache()
    {
        var (sender, rede) = MetaBanco.Montar(_ => MetaBanco.Resposta(HttpStatusCode.OK, MetaBanco.EnvelopeDoNumero()));

        var a = await sender.GetStatusAsync(Tenant, default);
        var b = await sender.GetStatusAsync(Tenant, default);

        Assert.True(a.Connected);
        Assert.Equal("+55 85 99430-8471", a.PairedNumber);
        Assert.Contains("qualidade alta", a.Detail);
        Assert.True(b.Connected);

        Assert.Single(rede.Chamadas);
        Assert.Contains("fields=display_phone_number,verified_name,quality_rating", rede.Chamadas[0]);
    }

    [Fact]
    public async Task Invalidar_status_forca_nova_leitura()
    {
        var (sender, rede) = MetaBanco.Montar(_ => MetaBanco.Resposta(HttpStatusCode.OK, MetaBanco.EnvelopeDoNumero()));

        await sender.GetStatusAsync(Tenant, default);
        sender.InvalidarStatus(Tenant);
        await sender.GetStatusAsync(Tenant, default);

        Assert.Equal(2, rede.Chamadas.Count);
    }

    [Fact]
    public async Task Qualidade_vermelha_avisa_que_o_numero_pode_ser_limitado()
    {
        var (sender, _) = MetaBanco.Montar(_ => MetaBanco.Resposta(HttpStatusCode.OK, MetaBanco.EnvelopeDoNumero("RED")));

        var status = await sender.GetStatusAsync(Tenant, default);

        Assert.Contains("BAIXA", status.Detail);
        Assert.Contains("limitar", status.Detail);
    }

    [Fact]
    public async Task Sem_configuracao_o_status_e_nao_configurado()
    {
        var (sender, rede) = MetaBanco.Montar(config: MetaBanco.SemConfiguracao());

        var status = await sender.GetStatusAsync(Tenant, default);

        Assert.False(status.Configured);
        Assert.False(status.Connected);
        Assert.Equal("unknown", status.State);
        Assert.Empty(rede.Chamadas);
    }

    [Fact]
    public async Task Token_ruim_deixa_o_status_desconectado_e_nao_lanca()
    {
        var (sender, _) = MetaBanco.Montar(_ => MetaBanco.Resposta(
            HttpStatusCode.Unauthorized, MetaBanco.EnvelopeDeErro(190, null, "expired")));

        var status = await sender.GetStatusAsync(Tenant, default);

        Assert.True(status.Configured);
        Assert.False(status.Connected);
        Assert.Equal("disconnected", status.State);
    }

    [Fact]
    public async Task Meta_instavel_deixa_o_status_desconhecido_e_nao_lanca()
    {
        var (sender, _) = MetaBanco.Montar(_ => MetaBanco.Resposta(
            HttpStatusCode.InternalServerError, MetaBanco.EnvelopeDeErro(131000)));

        var status = await sender.GetStatusAsync(Tenant, default);

        Assert.True(status.Configured);
        Assert.Equal("unknown", status.State);
    }

    [Theory]
    [InlineData("GREEN", "qualidade alta")]
    [InlineData("YELLOW", "qualidade média")]
    [InlineData("RED", "qualidade BAIXA")]
    [InlineData("UNKNOWN", "sem medição")]
    [InlineData(null, "sem medição")]
    public void Detalhe_traduz_a_nota_de_qualidade_para_portugues(string? nota, string trecho) =>
        Assert.Contains(trecho, MetaWhatsAppSender.Detalhe(new MetaNumberInfo("+55 85 99430-8471", "Maré Auto", nota)));
}
