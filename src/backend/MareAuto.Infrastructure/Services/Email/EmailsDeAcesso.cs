using System.Globalization;

namespace MareAuto.Infrastructure.Services.Email;

/// <summary>Um e-mail pronto: assunto, corpo em HTML e o mesmo corpo em texto.</summary>
public sealed record MensagemDeAcesso(string Assunto, string Html, string Texto);

/// <summary>
/// Os dois e-mails de ACESSO do sistema: link de recuperação de senha e convite de equipe.
///
/// <para>
/// <b>Por que não usa <c>MessageTemplate</c>.</b> Os templates por oficina (tela de Mensagens)
/// existem para o que a oficina fala com o CLIENTE, e são editáveis justamente por isso. Estes dois
/// e-mails são do sistema falando com quem vai ENTRAR no sistema: se a oficina pudesse editar o
/// corpo e apagasse a variável do link, o convite viraria um e-mail sem link — e ninguém
/// descobriria antes de alguém não conseguir entrar.
/// </para>
///
/// <para>
/// <b>Por que o HTML é pobre de propósito.</b> Nada de imagem externa, CSS em folha, fonte
/// remota ou tabela de layout: cliente de e-mail corta o que quer. O que precisa chegar é um botão
/// e um endereço clicável; e o endereço aparece também como TEXTO porque cliente corporativo
/// reescreve <c>href</c> e o usuário às vezes só pode copiar e colar.
/// </para>
///
/// <para>
/// Funções puras: recebem os dados, devolvem o texto. Quem envia é
/// <see cref="EntregaDeAcessoPorEmail"/>.
/// </para>
/// </summary>
public static class EmailsDeAcesso
{
    private const string CorDaMarca = "#0e7490";

    public static MensagemDeAcesso RecuperacaoDeSenha(string nome, string oficina, string link, TimeSpan validade)
    {
        var quanto = Validade(validade);
        var corpo = $"""
            <p>Olá, {E(PrimeiroNome(nome))}.</p>
            <p>Alguém pediu para redefinir a senha de acesso ao <strong>{E(oficina)}</strong> no Maré Auto.
            Se foi você, use o botão abaixo. O link vale por {quanto}.</p>
            """;

        var texto = $"""
            Olá, {PrimeiroNome(nome)}.

            Alguém pediu para redefinir a senha de acesso ao {oficina} no Maré Auto.
            Se foi você, abra o endereço abaixo (vale por {quanto}):

            {link}

            Se não foi você, ignore este e-mail: sua senha continua a mesma.
            """;

        return new MensagemDeAcesso(
            "Redefinir sua senha · Maré Auto",
            Pagina("Redefinir senha", corpo, "Redefinir minha senha", link,
                "Se não foi você, ignore este e-mail: sua senha continua a mesma."),
            Rodape(texto));
    }

    public static MensagemDeAcesso ConviteDeEquipe(string nome, string oficina, string papel, string link, TimeSpan validade)
    {
        var quanto = Validade(validade);
        var comoPapel = string.IsNullOrWhiteSpace(papel) ? string.Empty : $" como <strong>{E(papel)}</strong>";
        var corpo = $"""
            <p>Olá, {E(PrimeiroNome(nome))}.</p>
            <p>Você foi convidado para a equipe do <strong>{E(oficina)}</strong>{comoPapel} no Maré Auto,
            o sistema que a oficina usa para ordens de serviço, agenda e orçamentos.</p>
            <p>Para entrar, escolha sua senha no botão abaixo. O convite vale por {quanto}.</p>
            """;

        var texto = $"""
            Olá, {PrimeiroNome(nome)}.

            Você foi convidado para a equipe do {oficina}{(string.IsNullOrWhiteSpace(papel) ? "" : $" como {papel}")} no Maré Auto.
            Para entrar, escolha sua senha no endereço abaixo (o convite vale por {quanto}):

            {link}

            Se você não esperava este convite, fale com o gerente da oficina antes de abrir o link.
            """;

        return new MensagemDeAcesso(
            $"Seu convite para a equipe do {oficina} · Maré Auto",
            Pagina("Convite para a equipe", corpo, "Aceitar convite e criar senha", link,
                "Se você não esperava este convite, fale com o gerente da oficina antes de abrir o link."),
            Rodape(texto));
    }

    // ───────────────────────── Montagem ─────────────────────────

    /// <summary>
    /// Mesmo invólucro para os dois e-mails. O endereço completo aparece abaixo do botão porque é a
    /// única parte da mensagem que o destinatário precisa de verdade — e é o que sobra quando o
    /// cliente de e-mail decide não desenhar o botão.
    /// </summary>
    private static string Pagina(string titulo, string corpo, string rotuloDoBotao, string link, string aviso) => $"""
        <div style="margin:0;padding:24px 16px;background:#f5f5f4;font-family:Arial,Helvetica,sans-serif;color:#1f2937;">
          <div style="max-width:560px;margin:0 auto;background:#ffffff;border-radius:12px;padding:28px 24px;">
            <p style="margin:0 0 20px;font-size:14px;letter-spacing:.08em;text-transform:uppercase;color:{CorDaMarca};font-weight:bold;">Maré Auto</p>
            <h1 style="margin:0 0 16px;font-size:20px;line-height:1.3;color:#111827;">{E(titulo)}</h1>
            <div style="font-size:15px;line-height:1.6;">{corpo}</div>
            <p style="margin:24px 0;">
              <a href="{E(link)}" style="display:inline-block;background:{CorDaMarca};color:#ffffff;text-decoration:none;padding:14px 22px;border-radius:8px;font-size:15px;font-weight:bold;">{E(rotuloDoBotao)}</a>
            </p>
            <p style="margin:0 0 8px;font-size:13px;color:#6b7280;">Se o botão não funcionar, copie este endereço no navegador:</p>
            <p style="margin:0 0 24px;font-size:13px;word-break:break-all;"><a href="{E(link)}" style="color:{CorDaMarca};">{E(link)}</a></p>
            <p style="margin:0;font-size:13px;color:#6b7280;border-top:1px solid #e5e7eb;padding-top:16px;">{E(aviso)}</p>
          </div>
        </div>
        """;

    private static string Rodape(string texto) => texto.TrimEnd() + "\n\n—\nMaré Auto";

    /// <summary>
    /// "1 hora", "7 dias", "30 minutos". Duração em vez de data e hora de propósito: a data teria de
    /// ser convertida para o fuso da oficina, e um e-mail que diz "vale até 14:00" no fuso errado é
    /// pior do que um que diz "vale por 1 hora".
    /// </summary>
    public static string Validade(TimeSpan validade)
    {
        if (validade <= TimeSpan.Zero) return "pouco tempo";

        // Arredonda ANTES de escolher a unidade. Uma validade de uma hora chega aqui como 59 min e
        // 59 s (o relógio andou entre gravar o token e montar o e-mail), e escolher a unidade pelo
        // valor cru escreveria "60 minutos" num link que o resto do sistema chama de "1 hora".
        var minutos = Math.Max(1, (int)Math.Round(validade.TotalMinutes));
        if (minutos < 60) return $"{minutos} {(minutos == 1 ? "minuto" : "minutos")}";

        var horas = (int)Math.Round(validade.TotalHours);
        if (horas < 48) return $"{horas} {(horas == 1 ? "hora" : "horas")}";

        var dias = (int)Math.Round(validade.TotalDays);
        return $"{dias} {(dias == 1 ? "dia" : "dias")}";
    }

    /// <summary>
    /// Só o primeiro nome na saudação. Nome de cadastro vem com sobrenome e às vezes em CAIXA ALTA;
    /// "Olá, SIDNEY GOMES DE SOUZA" não parece uma pessoa falando com outra.
    /// </summary>
    private static string PrimeiroNome(string nome)
    {
        var limpo = (nome ?? string.Empty).Trim();
        if (limpo.Length == 0) return "tudo bem";

        var primeiro = limpo.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];
        return primeiro.Length <= 2 || primeiro.Any(char.IsLower)
            ? primeiro
            : CultureInfo.GetCultureInfo("pt-BR").TextInfo.ToTitleCase(primeiro.ToLowerInvariant());
    }

    /// <summary>
    /// Escapa o que vem do banco. O nome da oficina e o nome da pessoa são texto digitado por
    /// usuário: sem isto, um nome com <c>&lt;</c> quebra o HTML do e-mail — e um nome escolhido de
    /// propósito injetaria marcação na caixa de quem recebe.
    /// </summary>
    /// <remarks>
    /// Escapa os CINCO caracteres perigosos à mão, em vez de <c>WebUtility.HtmlEncode</c>, que
    /// também converte todo caractere acima de ASCII em entidade numérica. Numa base em português
    /// isso vira "Mec&amp;#226;nico" e "Mar&amp;#233; Auto" no corpo inteiro: renderiza certo na
    /// caixa de quem recebe, mas deixa o fonte do e-mail ilegível para quem for depurar e torna
    /// todo teste uma comparação com entidade. E é desnecessário — o envio declara
    /// <c>Charset = "UTF-8"</c> (ver <c>EnviadorDeEmailDaAws</c>), então o acento vai literal.
    ///
    /// A ordem importa: <c>&amp;</c> PRIMEIRO, senão as entidades geradas pelos outros seriam
    /// escapadas de novo e o leitor veria "&amp;amp;lt;".
    /// </remarks>
    private static string E(string? valor) =>
        (valor ?? string.Empty)
            .Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace("\"", "&quot;")
            .Replace("'", "&#39;");
}
