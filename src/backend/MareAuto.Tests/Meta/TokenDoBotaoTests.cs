using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Meta;

namespace MareAuto.Tests.Meta;

/// <summary>
/// O SUFIXO DO BOTÃO DE URL — e a razão de 10 dos 28 templates nunca terem saído pela Meta.
///
/// <para>
/// O que acontecia, visto em 13/12/2026 na OS #01a27039: toda mensagem de um template com botão de
/// link morria em <c>Failed</c> com "O template koryumm_service_order_checked_in tem botão de link
/// e o token do endereço não veio". O <c>OutboxWorker</c> montava o <c>PedidoDeTemplate</c> com
/// <c>ParametroDoBotao</c> nulo — a linha da fila guardava destino, corpo, parâmetros e mídia, e
/// não o link do evento. <c>MetaWhatsAppSender.Impedimento</c> recusava antes de sair da máquina,
/// que é o comportamento certo: o template EXIGE o botão.
/// </para>
///
/// <para>
/// O token é o último pedaço do link público, porque na Meta a variável do botão é SUFIXO: o
/// template aprovado traz <c>https://…/p/os/{{1}}</c> e ela concatena. Mandar a URL inteira
/// produziria <c>…/p/os/https://…</c> — um link quebrado que o cliente clicaria.
/// </para>
/// </summary>
public sealed class TokenDoBotaoTests
{
    private const string Link = "https://app.mareauto.site/p/os/OXCiAYCT33Gfz-OgZ7uneoVX2xPi6oAFoRrd_wOpIPw";
    private const string Token = "OXCiAYCT33Gfz-OgZ7uneoVX2xPi6oAFoRrd_wOpIPw";

    private static Dictionary<string, object?> Vars(string nome, string? valor) =>
        new() { ["cliente.primeiroNome"] = "Sidney", [nome] = valor };

    [Fact]
    public void O_token_e_o_fim_do_link_e_nunca_a_URL_inteira()
    {
        var token = ParametrosDaMeta.TokenDoBotao("service_order.checked_in", Vars("os.link", Link));

        Assert.Equal(Token, token);
        Assert.DoesNotContain("://", token);
    }

    [Fact]
    public void Todo_template_com_botao_de_URL_consegue_um_token_do_evento_dele()
    {
        // O coração da trava: os 10 não podem ficar sem resposta. Cada um recebe a variável de link
        // que o evento dele publica — e se alguém marcar um décimo template com `botaoUrl: true`
        // sem dar link ao evento, este teste aponta qual.
        var linkPorEvento = new Dictionary<string, string>
        {
            ["payment.received"] = "os.link",
            // OS CINCO ÚLTIMOS (14/12/2026), e com eles a regra fica fechada: todo aviso ao
            // cliente cujo evento tem OS leva o link.
            //
            // O motivo é operacional, não estético. A mensagem sai do número da PLATAFORMA, e não
            // do da oficina: quem responde ali não está falando com a oficina, e a oficina não
            // fica sabendo. O link é o caminho de volta — a página pública tem "Falar com a
            // oficina", com o WhatsApp real dela.
            ["payment.pending"] = "os.link",
            ["post_delivery.follow_up"] = "os.link",
            ["receivable.overdue"] = "os.link",
            ["service_order.cancelled"] = "os.link",
            // `service_order.manual_message` SAIU daqui em 15/12/2026: o template perdeu o botão
            // porque o evento dele existe sem OS. O porquê está em
            // `EventoProduzOTokenDoBotaoTests.Mensagem_avulsa_nao_tem_botao_porque_pode_nao_ter_OS`.
            // OS TRÊS DO MEIO DO SERVIÇO, acrescentadas em 14/12/2026. Sete avisos ao cliente
            // levavam a página pública e estes não — justamente os que chegam enquanto o carro
            // ESTÁ na oficina: orçamento aprovado, esperando peça e previsão mudou. O cliente só
            // recebia link de novo quando ficava pronto.
            //
            // `quote.approved` pega `os.link` e não `orcamento.link`: o orçamento já foi aprovado;
            // o que ele quer ver agora é o SERVIÇO andando. A ordem em `VariaveisDeLink` já faz
            // isso sozinha, e este teste fixa a escolha.
            ["quote.approved"] = "os.link",
            ["service_order.eta_changed"] = "os.link",
            ["service_order.waiting_parts"] = "os.link",
            ["quote.additional_authorization"] = "orcamento.link",
            ["quote.reminder"] = "orcamento.link",
            ["quote.sent"] = "orcamento.link",
            ["service_order.checked_in"] = "os.link",
            ["service_order.checkin_photos"] = "os.link",
            ["service_order.delivered"] = "os.link",
            ["service_order.in_progress"] = "os.link",
            ["service_order.ready"] = "os.link",
            // A DÉCIMA PRIMEIRA, acrescentada em 14/12/2026 por relato do dono: ele recebeu o aviso
            // de "pronto e não retirado" e disse "não tem ação, link, nem nada". Era verdade — o
            // `service_order.ready` logo acima levava o botão e a COBRANÇA de retirada não levava,
            // justamente a que vai para quem ainda não foi buscar o carro. A mensagem pergunta
            // "quer combinar um horário?" e não oferecia como responder.
            ["service_order.ready_not_collected"] = "os.link",
            // A pesquisa de satisfação leva o PRÓPRIO link (`pesquisa.link`), e não o da OS. Os
            // comentários do código diziam "os 9 templates com botão de URL"; este teste mostrou
            // que eram 10, e hoje são 11.
            ["survey.sent"] = "pesquisa.link",
        };

        var comBotao = TemplatesDaMeta.Todos.Where(t => t.TemBotaoUrl).Select(t => t.EventKey).ToList();

        // Primeiro a lista: se o catálogo ganhar ou perder um, a tabela acima fica desatualizada e
        // é aqui que se descobre, não em produção.
        Assert.Equal(linkPorEvento.Keys.OrderBy(k => k, StringComparer.Ordinal),
                     comBotao.OrderBy(k => k, StringComparer.Ordinal));

        foreach (var (evento, variavel) in linkPorEvento)
        {
            var token = ParametrosDaMeta.TokenDoBotao(evento, Vars(variavel, Link));
            Assert.Equal(Token, token);
        }
    }

    [Fact]
    public void Template_sem_botao_de_URL_nao_manda_sufixo_nenhum()
    {
        // Mandar um componente de botão num template que não tem botão faz a Meta recusar a
        // mensagem inteira. O nulo aqui é a diferença entre enviar e não enviar.
        foreach (var template in TemplatesDaMeta.Todos.Where(t => !t.TemBotaoUrl))
        {
            Assert.Null(ParametrosDaMeta.TokenDoBotao(template.EventKey, Vars("os.link", Link)));
        }
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Sem_link_no_evento_o_token_e_nulo_e_a_Meta_recusa_de_proposito(string? valor)
    {
        // Não é defeito desta função: é o aviso honesto de que aquele evento não trouxe link. A
        // mensagem então sai pela uazapi, que manda o endereço no corpo e não precisa de botão.
        Assert.Null(ParametrosDaMeta.TokenDoBotao("service_order.ready", Vars("os.link", valor)));
    }

    [Fact]
    public void Evento_desconhecido_nao_inventa_token()
    {
        Assert.Null(ParametrosDaMeta.TokenDoBotao("evento.que.nao.existe", Vars("os.link", Link)));
    }

    [Fact]
    public void Barra_no_fim_e_query_string_nao_entram_no_token()
    {
        // Duas formas que um link montado à mão pode tomar. O token é o segmento, limpo.
        Assert.Equal(Token, ParametrosDaMeta.TokenDoBotao("service_order.ready", Vars("os.link", Link + "/")));
        Assert.Equal(Token, ParametrosDaMeta.TokenDoBotao("service_order.ready", Vars("os.link", Link + "?utm=wa")));
    }
}
