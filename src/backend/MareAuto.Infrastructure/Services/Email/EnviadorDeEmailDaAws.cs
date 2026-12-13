using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Aws;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Email;

/// <summary>
/// <see cref="IEnviadorDeEmail"/> pelo Amazon SES (API v2, <c>POST /v2/email/outbound-emails</c>),
/// assinado com SigV4 à mão — ver <see cref="AssinaturaSigV4"/> para o motivo de não entrar o SDK.
///
/// <para>
/// <b>Uma operação só.</b> O SES tem dezenas de chamadas (identidades, templates, configuration
/// sets, estatísticas) e este serviço usa UMA. Nada aqui lista nem verifica domínio: verificação de
/// identidade é tarefa de quem hospeda, feita uma vez no console, e um erro de verificação volta
/// como falha de envio — ver <see cref="Erro"/>, que traduz justamente esse caso.
/// </para>
///
/// <para>
/// <b>Por que é plataforma e não oficina.</b> O remetente é o domínio de quem hospeda o sistema
/// (<c>Aws:SesFrom</c>, verificado no SES daquela região). Pedir SMTP por oficina — o que a tela de
/// Integrações chegou a prometer — significaria pedir a uma oficina mecânica senha de servidor de
/// e-mail, e enquanto ela não preenchesse, convite e recuperação de senha não sairiam.
/// </para>
/// </summary>
public sealed class EnviadorDeEmailDaAws : IEnviadorDeEmail
{
    public const string HttpClientName = "ses";

    /// <summary>
    /// 15 s. O SES responde em menos de 1 s quando está bem; o resto da folga é para a rede. Baixo
    /// de propósito: este envio acontece DENTRO da requisição de quem pediu a recuperação de senha,
    /// e esperar meio minuto por um e-mail é pior do que cair no log.
    /// </summary>
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(15);

    /// <summary>Nome do serviço no escopo do SigV4. É <c>ses</c> também na API v2.</summary>
    public const string Servico = "ses";

    private const string Rota = "/v2/email/outbound-emails";

    private static readonly JsonSerializerOptions Json = new()
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    private readonly IHttpClientFactory _http;
    private readonly ConfiguracaoDaAws _config;
    private readonly ILogger<EnviadorDeEmailDaAws> _log;

    public EnviadorDeEmailDaAws(IHttpClientFactory http, ConfiguracaoDaAws config, ILogger<EnviadorDeEmailDaAws> log)
    {
        _http = http;
        _config = config;
        _log = log;
    }

    public string Provedor => "aws-ses";

    public bool Configurado => _config.SesConfigurado;

    public string? MotivoDeNaoConfigurado => _config.SesConfigurado
        ? null
        : !_config.TemCredencial
            ? $"SES não configurado neste servidor: falta {ConfiguracaoDaAws.ChaveAccessKey} e {ConfiguracaoDaAws.ChaveSecretKey} no ambiente"
            : $"SES não configurado neste servidor: falta {ConfiguracaoDaAws.ChaveSesFrom} (o remetente, num domínio verificado no SES da região {_config.Region})";

    /// <summary>
    /// Endpoint do SES da região. Derivado e não configurável: ao contrário do S3, não existe SES
    /// compatível de terceiro para apontar numa máquina local — sem credencial, quem chama cai no
    /// log, e é esse o "modo local".
    /// </summary>
    public string Endpoint => $"https://email.{_config.Region}.amazonaws.com";

    public async Task<ResultadoDoEnvioDeEmail> EnviarAsync(string destinatario, string assunto, string corpoHtml,
        string corpoTexto, CancellationToken ct)
    {
        if (!Configurado) return ResultadoDoEnvioDeEmail.Falha(MotivoDeNaoConfigurado!);

        var para = destinatario?.Trim();
        if (string.IsNullOrEmpty(para) || !para.Contains('@'))
            return ResultadoDoEnvioDeEmail.Falha($"Destinatário inválido: \"{destinatario}\".");

        var corpo = new PedidoDeEnvio(
            Remetente(_config.SesFrom!),
            new Destino([para]),
            new Conteudo(new Simples(
                new Texto(assunto),
                new CorpoDaMensagem(
                    string.IsNullOrWhiteSpace(corpoHtml) ? null : new Texto(corpoHtml),
                    string.IsNullOrWhiteSpace(corpoTexto) ? null : new Texto(corpoTexto)))));

        var bytes = JsonSerializer.SerializeToUtf8Bytes(corpo, Json);

        try
        {
            using var req = new HttpRequestMessage(HttpMethod.Post, Endpoint + Rota)
            {
                Content = new ByteArrayContent(bytes),
            };
            req.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            AssinaturaSigV4.AssinarComCabecalho(req, AssinaturaSigV4.Sha256Hex(bytes), Servico,
                _config.Region, _config.AccessKey!, _config.SecretKey!);

            using var resp = await _http.CreateClient(HttpClientName).SendAsync(req, ct);
            var texto = await resp.Content.ReadAsStringAsync(ct);
            var status = (int)resp.StatusCode;

            if (!resp.IsSuccessStatusCode)
            {
                var erro = Erro(status, texto);
                _log.LogWarning("O SES recusou o e-mail para {Email} ({Status}): {Erro}", para, status, erro);
                return ResultadoDoEnvioDeEmail.Falha(erro, status);
            }

            return ResultadoDoEnvioDeEmail.Sucesso(MessageId(texto), status);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            // Quem desistiu foi o chamador (requisição abortada), não o SES: não é erro de e-mail.
            throw;
        }
        catch (Exception ex)
        {
            // Rede, DNS, TLS, timeout. Virar exceção aqui derrubaria a recuperação de senha de
            // quem está na tela — e a tela não pode depender do humor do SES.
            _log.LogWarning(ex, "Falha de rede ao falar com o SES para enviar e-mail a {Email}.", para);
            return ResultadoDoEnvioDeEmail.Falha($"Não foi possível falar com o SES: {ex.Message}");
        }
    }

    // ───────────────────────── Remetente ─────────────────────────

    /// <summary>
    /// Prepara o remetente para o cabeçalho <c>From</c>. Quando o nome de exibição tem acento
    /// — e tem: o sistema se chama "Maré Auto" — ele vai em palavra codificada RFC 2047, porque o
    /// cabeçalho de e-mail é ASCII e um "é" cru chega como <c>MarÃ©</c> na caixa de quem recebe.
    /// O endereço em si não é tocado (domínio internacionalizado não é caso nosso).
    /// </summary>
    public static string Remetente(string sesFrom)
    {
        var valor = sesFrom.Trim();
        var abre = valor.LastIndexOf('<');
        if (abre <= 0 || !valor.EndsWith('>')) return valor;

        var nome = valor[..abre].Trim().Trim('"');
        var endereco = valor[abre..];
        if (nome.Length == 0 || nome.All(char.IsAscii)) return valor;

        return $"=?UTF-8?B?{Convert.ToBase64String(Encoding.UTF8.GetBytes(nome))}?= {endereco}";
    }

    // ───────────────────────── Leitura da resposta ─────────────────────────

    /// <summary>
    /// Traduz o erro do SES para quem vai ler o log. Os dois casos que realmente acontecem em
    /// produção ganham frase própria porque a mensagem crua da AWS não diz o que fazer: ela fala de
    /// "identidade", e o que falta é um domínio verificado ou a saída do modo sandbox.
    /// </summary>
    public static string Erro(int status, string? corpo)
    {
        var mensagem = Mensagem(corpo);

        if (mensagem is not null && mensagem.Contains("not verified", StringComparison.OrdinalIgnoreCase))
            return $"{mensagem} — verifique o domínio do remetente no SES desta região.";

        if (status == 403 && mensagem is not null)
            return $"{mensagem} — confira a política do usuário IAM (precisa de ses:SendEmail).";

        return mensagem ?? $"O SES respondeu {status} sem mensagem.";
    }

    private static string? Mensagem(string? corpo)
    {
        if (string.IsNullOrWhiteSpace(corpo)) return null;
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            // A AWS alterna entre "message" e "Message" na mesma API; procurar os dois é mais
            // barato que descobrir pelo log de produção qual veio.
            foreach (var nome in new[] { "message", "Message" })
                if (doc.RootElement.TryGetProperty(nome, out var m) && m.ValueKind == JsonValueKind.String)
                    return m.GetString();
        }
        catch (JsonException) { /* o SES devolve XML em alguns 4xx de borda; cai no texto cru */ }

        return corpo.Length > 300 ? corpo[..300] : corpo;
    }

    private static string? MessageId(string? corpo)
    {
        if (string.IsNullOrWhiteSpace(corpo)) return null;
        try
        {
            using var doc = JsonDocument.Parse(corpo);
            return doc.RootElement.TryGetProperty("MessageId", out var id) ? id.GetString() : null;
        }
        catch (JsonException) { return null; }
    }

    // ───────────────────────── Corpo do pedido ─────────────────────────
    //
    // Records com os nomes EM MAIÚSCULA do SES. É a única parte deste arquivo com identificador em
    // inglês, e é por contrato: a API v2 só aceita estas chaves, e renomear com atributo em cada
    // propriedade esconderia o formato real atrás de doze anotações.

    private sealed record PedidoDeEnvio(string FromEmailAddress, Destino Destination, Conteudo Content);
    private sealed record Destino(string[] ToAddresses);
    private sealed record Conteudo(Simples Simple);
    private sealed record Simples(Texto Subject, CorpoDaMensagem Body);
    private sealed record CorpoDaMensagem(Texto? Html, Texto? Text);
    private sealed record Texto(string Data)
    {
        /// <summary>Sem isto o SES manda em ASCII e todo acento vira "?" na caixa de quem recebe.</summary>
        public string Charset => "UTF-8";
    }
}
