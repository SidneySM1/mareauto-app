using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Workers;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// O CANAL QUE NASCIA E NUNCA ERA ATENDIDO.
///
/// <para>
/// O despachante criava linhas com <see cref="OutboxChannel.Email"/> e as duas consultas do
/// <c>OutboxWorker</c> as excluíam com <c>m.Channel != OutboxChannel.Email</c>. Resultado: elas
/// ficavam <b>Pending para sempre</b>, aparecendo como "Aguardando" na tela da Fila — que é uma
/// mentira, porque ninguém nunca ia buscá-las.
/// </para>
///
/// <para>
/// O comentário do código dizia "sem SMTP", e isso envelheceu: o SES está no ar e já entrega
/// recuperação de senha e convite de equipe pelo mesmo <c>IEnviadorDeEmail</c>. O dono descobriu
/// quando eu repeti a nota velha e ele respondeu "canal de email?? eu tentei redefinir senha e já
/// está funcionando 100%".
/// </para>
///
/// <para>
/// E o motivo de o e-mail ser processado ANTES do WhatsApp no worker: os eventos que usam este
/// canal são <c>integration.session_down</c> e <c>integration.ai_unavailable</c> — avisos de que a
/// integração CAIU. Amarrá-los à existência de um <c>IWhatsAppSender</c> faria o aviso sumir
/// exatamente quando é necessário.
/// </para>
/// </summary>
public sealed class EmailDaFilaTests
{
    private static OutboxMessage Mensagem(string eventKey, string corpo) => new()
    {
        Id = Guid.NewGuid(),
        TenantId = Guid.NewGuid(),
        Channel = OutboxChannel.Email,
        Destination = "rubens@mareauto.site",
        EventKey = eventKey,
        Body = corpo,
    };

    [Fact]
    public void O_assunto_e_o_rotulo_do_evento_o_mesmo_texto_da_tela()
    {
        // A linha do outbox não tem campo de assunto, e não precisa ganhar um: o rótulo do catálogo
        // JÁ é a frase curta que descreve o aviso, e é a que a pessoa vê na tela de Mensagens.
        var assunto = OutboxWorker.AssuntoDe(Mensagem("integration.session_down", "A sessão caiu."));

        Assert.False(string.IsNullOrWhiteSpace(assunto));
        Assert.NotEqual("integration.session_down", assunto);
    }

    [Fact]
    public void Evento_fora_do_catalogo_ainda_tem_assunto()
    {
        // Assunto vazio faz o SES recusar a mensagem inteira: o fallback não é conforto.
        Assert.False(string.IsNullOrWhiteSpace(OutboxWorker.AssuntoDe(Mensagem("evento.que.nao.existe", "x"))));
    }

    [Fact]
    public void O_corpo_em_html_escapa_o_que_veio_de_fora()
    {
        // O corpo carrega nome de cliente e MENSAGEM DE ERRO DO PROVEDOR. Um "<" cru quebraria o
        // e-mail no cliente de quem lê — e o texto de erro é justamente onde sinal estranho aparece.
        var html = OutboxWorker.HtmlDe("Falhou em <config> & parou");

        Assert.Contains("&lt;config&gt;", html);
        Assert.Contains("&amp;", html);
        Assert.DoesNotContain("<config>", html);
    }

    [Fact]
    public void Quebra_de_linha_vira_br_para_o_aviso_nao_chegar_num_paragrafo_so()
    {
        var html = OutboxWorker.HtmlDe("Primeira linha\nSegunda linha");

        Assert.Contains("Primeira linha<br>Segunda linha", html);
    }

    [Fact]
    public void Quebra_do_Windows_nao_vira_dois_brs()
    {
        // `\r\n` tratado ingenuamente viraria `<br><br>` e dobraria o espaçamento de todo aviso
        // gerado em máquina Windows.
        var html = OutboxWorker.HtmlDe("Primeira\r\nSegunda");

        Assert.Contains("Primeira<br>Segunda", html);
        Assert.DoesNotContain("<br><br>", html);
    }

    [Fact]
    public void O_html_nao_sai_vazio_nem_com_corpo_vazio()
    {
        Assert.Contains("<p", OutboxWorker.HtmlDe(string.Empty));
    }
}
