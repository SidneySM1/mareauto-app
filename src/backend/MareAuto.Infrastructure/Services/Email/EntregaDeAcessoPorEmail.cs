using MareAuto.Domain.Abstractions;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Email;

/// <summary>
/// Entrega os dois links de acesso (recuperação de senha e convite de equipe) por e-mail, com o log
/// como rede de segurança.
///
/// <para>
/// <b>Por que existe uma classe só para isso.</b> Os dois endpoints que chamam (<c>/api/auth</c> e
/// <c>/api/equipe</c>) precisam da MESMA regra: tenta enviar, nunca derruba o fluxo, e se não enviou
/// registra o link dizendo por quê. Deixar essa regra dentro de cada endpoint daria duas cópias —
/// e uma delas acabaria sem o fallback, que é justamente o pedaço que ninguém testa à mão.
/// </para>
///
/// <para>
/// <b>Por que o fallback registra o link e não só o erro.</b> Sem SES configurado (máquina de
/// desenvolvimento, primeiro arranque, credencial que expirou), o link é a ÚNICA forma de a pessoa
/// entrar. Engolir isso transformaria "esqueci minha senha" num botão que não faz nada. O log diz o
/// motivo junto porque "link no log" sem explicação faz quem lê concluir que o sistema está em modo
/// de desenvolvimento permanente — e aí ninguém vai conferir a variável de ambiente que falta.
/// </para>
///
/// <para>
/// <b>Isto fica no log do servidor, não é segredo guardado.</b> Quem tem acesso ao log de um
/// servidor sem SES configurado consegue entrar em qualquer conta daquele servidor. É o preço
/// consciente de não perder o pedido do usuário; o jeito de não pagar é configurar o SES, e é o que
/// a mensagem do log pede.
/// </para>
///
/// <para>
/// O envio acontece DENTRO da requisição (sem fila): são 15 s de teto, só em dois fluxos raros, e
/// uma fila para dois e-mails custaria mais do que resolve. Se um dia virar volume, o lugar é a
/// <c>OutboxMessage</c> com <c>OutboxChannel.Email</c>, que já existe e hoje ninguém envia.
/// </para>
/// </summary>
public sealed class EntregaDeAcessoPorEmail
{
    private readonly IEnviadorDeEmail _email;
    private readonly ILogger<EntregaDeAcessoPorEmail> _log;

    public EntregaDeAcessoPorEmail(IEnviadorDeEmail email, ILogger<EntregaDeAcessoPorEmail> log)
    {
        _email = email;
        _log = log;
    }

    /// <summary>
    /// Link de redefinição de senha. Chamar SÓ DEPOIS do commit: antes dele o hash do token ainda
    /// não está no banco, e um e-mail que chega primeiro leva a pessoa a um link que não vale.
    /// </summary>
    public Task<bool> RecuperacaoDeSenhaAsync(string destinatario, string nome, string oficina, string link,
        DateTime expiraEm, CancellationToken ct) =>
        EntregarAsync(destinatario, EmailsDeAcesso.RecuperacaoDeSenha(nome, oficina, link, expiraEm - DateTime.UtcNow),
            "recuperação de senha", link, ct);

    /// <summary>Convite de equipe. Mesma regra de ordem: depois do commit.</summary>
    public Task<bool> ConviteDeEquipeAsync(string destinatario, string nome, string oficina, string papel, string link,
        DateTime expiraEm, CancellationToken ct) =>
        EntregarAsync(destinatario, EmailsDeAcesso.ConviteDeEquipe(nome, oficina, papel, link, expiraEm - DateTime.UtcNow),
            "convite de equipe", link, ct);

    /// <summary>
    /// Devolve se o e-mail saiu. Ninguém é obrigado a olhar o retorno — a resposta ao usuário é a
    /// mesma nos dois casos, de propósito: na recuperação de senha, dizer "não conseguimos enviar"
    /// já contaria que aquele e-mail existe no sistema.
    /// </summary>
    private async Task<bool> EntregarAsync(string destinatario, MensagemDeAcesso mensagem, string oQueE,
        string link, CancellationToken ct)
    {
        if (!_email.Configurado)
        {
            _log.LogWarning(
                "E-mail de {Fluxo} para {Email} NÃO foi enviado — {Motivo}. Entregue este link à pessoa: {Link}",
                oQueE, destinatario, _email.MotivoDeNaoConfigurado, link);
            return false;
        }

        ResultadoDoEnvioDeEmail resultado;
        try
        {
            resultado = await _email.EnviarAsync(destinatario, mensagem.Assunto, mensagem.Html, mensagem.Texto, ct);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // O contrato da interface diz que não lança; este catch é o cinto de segurança para uma
            // implementação futura que esqueça disso. Recuperação de senha não pode virar erro 500.
            _log.LogError(ex, "Erro inesperado ao enviar e-mail de {Fluxo} para {Email}. Link: {Link}",
                oQueE, destinatario, link);
            return false;
        }

        if (!resultado.Enviado)
        {
            _log.LogWarning(
                "E-mail de {Fluxo} para {Email} NÃO foi enviado por {Provedor}: {Erro}. Entregue este link à pessoa: {Link}",
                oQueE, destinatario, _email.Provedor, resultado.Erro, link);
            return false;
        }

        _log.LogInformation("E-mail de {Fluxo} enviado para {Email} por {Provedor} ({Id}).",
            oQueE, destinatario, _email.Provedor, resultado.IdNoProvedor ?? "sem id");
        return true;
    }
}
