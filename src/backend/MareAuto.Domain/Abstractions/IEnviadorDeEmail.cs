namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Envio de e-mail transacional, independente de provedor. v1: única implementação
/// <c>EnviadorDeEmailDaAws</c> (SES), configuração de PLATAFORMA — não da oficina.
///
/// <para>
/// <b>Por que é um método só.</b> O sistema manda exatamente dois e-mails: link de recuperação de
/// senha e convite de equipe. Os dois são "um destinatário, um assunto, um corpo". Anexo, cópia,
/// lista de destinatários e template do provedor não entram enquanto não houver um terceiro e-mail
/// que peça — cada um deles é uma chamada diferente do SES e um caminho novo para falhar.
/// </para>
///
/// <para>
/// <b>Por que HTML e texto juntos, e não só HTML.</b> O corpo alternativo em texto é o que faz o
/// e-mail não cair como spam e o que aparece na pré-visualização do aplicativo de e-mail. Como o
/// destinatário precisa do LINK e nada mais, mandar os dois é barato e evita a mensagem chegar
/// vazia em quem bloqueia HTML.
/// </para>
/// </summary>
public interface IEnviadorDeEmail
{
    /// <summary>Qual provedor é este. O log diz por onde (ou se) a mensagem saiu.</summary>
    string Provedor { get; }

    /// <summary>
    /// Se dá para enviar de verdade. Falso é estado legítimo (máquina de desenvolvimento, primeiro
    /// arranque): quem chama cai no link no log em vez de perder o pedido.
    /// </summary>
    bool Configurado { get; }

    /// <summary>
    /// POR QUE não está configurado, pronto para o log — <c>null</c> quando está. Existe para o
    /// fallback dizer o motivo: "não enviei" sem motivo faz quem lê o log concluir que o sistema
    /// está em modo de desenvolvimento permanente, e ninguém vai conferir variável de ambiente.
    /// </summary>
    string? MotivoDeNaoConfigurado { get; }

    /// <summary>
    /// Envia e devolve o resultado. <b>Não lança</b>: falha de rede, credencial recusada ou
    /// domínio não verificado voltam em <see cref="ResultadoDoEnvioDeEmail.Erro"/>, porque nenhum
    /// dos dois fluxos que chamam isto pode derrubar a resposta ao usuário por causa do e-mail.
    /// </summary>
    Task<ResultadoDoEnvioDeEmail> EnviarAsync(string destinatario, string assunto, string corpoHtml,
        string corpoTexto, CancellationToken ct);
}

/// <summary>
/// Resultado de um envio. <see cref="IdNoProvedor"/> é o <c>MessageId</c> do provedor, que é o que
/// permite procurar a mensagem no painel dele quando alguém diz que não recebeu.
/// </summary>
public sealed record ResultadoDoEnvioDeEmail(bool Enviado, string? IdNoProvedor, int? StatusCode, string? Erro)
{
    public static ResultadoDoEnvioDeEmail Sucesso(string? idNoProvedor, int statusCode = 200) =>
        new(true, idNoProvedor, statusCode, null);

    public static ResultadoDoEnvioDeEmail Falha(string erro, int? statusCode = null) =>
        new(false, null, statusCode, erro);
}
