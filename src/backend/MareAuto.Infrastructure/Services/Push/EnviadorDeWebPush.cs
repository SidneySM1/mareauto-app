using System.Net;
using System.Net.Http.Headers;
using MareAuto.Domain.Entities;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Push;

/// <summary>Resultado de um POST ao serviço de push.</summary>
/// <param name="Ok">O serviço aceitou a mensagem (201/202).</param>
/// <param name="Status">Código HTTP, quando houve resposta.</param>
/// <param name="Erro">Motivo legível, para gravar em <c>PushSubscription.UltimoErro</c>.</param>
/// <param name="InscricaoMorta">
/// <c>404</c>/<c>410</c>: o navegador descartou a inscrição (usuário desinstalou o PWA, limpou os
/// dados, revogou a permissão). É o ÚNICO caso em que a linha deve ser desativada — ver
/// <see cref="PushSubscription.DesativadaEm"/>.
/// </param>
public sealed record ResultadoDePush(bool Ok, int? Status, string? Erro, bool InscricaoMorta)
{
    public static ResultadoDePush Aceito(int status) => new(true, status, null, false);
    public static ResultadoDePush Morta(int status) => new(false, status, "O navegador descartou esta inscrição.", true);
    public static ResultadoDePush Falha(int? status, string erro) => new(false, status, erro, false);
}

public interface IEnviadorDeWebPush
{
    /// <summary>Tem par VAPID no ambiente; <c>false</c> = push desligado e nada é tentado.</summary>
    bool Configurado { get; }

    Task<ResultadoDePush> EnviarAsync(PushSubscription inscricao, CargaDePush carga, CancellationToken ct);
}

/// <summary>
/// O ÚNICO lugar que fala com o serviço de push do navegador (RFC 8030): assina o VAPID, cifra o
/// corpo e faz o <c>POST</c> no endpoint da inscrição.
///
/// <para>
/// Note que não existe retry aqui. O <c>PushWorker</c> também não repete: um aviso de oficina vale
/// enquanto é notícia, e um push entregue dez minutos depois ("peça chegou") confunde mais do que
/// ajuda — quem perdeu o apito vê a mesma coisa no sino, que é a fonte de verdade. Quem precisa de
/// garantia de entrega é o WhatsApp do cliente, e esse tem o <c>OutboxWorker</c>.
/// </para>
/// </summary>
public sealed class EnviadorDeWebPush : IEnviadorDeWebPush
{
    public const string HttpClientName = "web-push";
    public static readonly TimeSpan Timeout = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Quanto tempo o serviço de push guarda a mensagem se o aparelho estiver desligado. 4 h: o
    /// celular do mecânico sai da área, volta e ainda recebe; passado o turno, não interessa mais.
    /// </summary>
    public const int TtlEmSegundos = 4 * 60 * 60;

    private readonly IHttpClientFactory _fabrica;
    private readonly ConfiguracaoDoWebPush _cfg;
    private readonly ILogger<EnviadorDeWebPush> _log;

    public EnviadorDeWebPush(IHttpClientFactory fabrica, ConfiguracaoDoWebPush cfg, ILogger<EnviadorDeWebPush> log)
    {
        _fabrica = fabrica;
        _cfg = cfg;
        _log = log;
    }

    public bool Configurado => _cfg.Configurado;

    public async Task<ResultadoDePush> EnviarAsync(PushSubscription inscricao, CargaDePush carga, CancellationToken ct)
    {
        if (!_cfg.Configurado)
            return ResultadoDePush.Falha(null, _cfg.Problema ?? "WebPush sem chaves VAPID no ambiente.");

        byte[] corpo;
        string autorizacao;
        try
        {
            corpo = CriptografiaDeWebPush.Cifrar(System.Text.Encoding.UTF8.GetBytes(carga.ParaJson()), inscricao.P256dh, inscricao.Auth);
            autorizacao = CabecalhoVapid.Montar(inscricao.Endpoint, _cfg, DateTimeOffset.UtcNow);
        }
        catch (Exception ex)
        {
            // Chave do navegador corrompida no banco, ou endpoint que não é URL: é defeito DESTA
            // inscrição e não melhora tentando de novo. Morta, para parar de ser repescada.
            _log.LogWarning(ex, "Inscrição de push {Id} não dá para cifrar: {Erro}", inscricao.Id, ex.Message);
            return new ResultadoDePush(false, null, $"Inscrição inválida: {ex.Message}", InscricaoMorta: true);
        }

        var pedido = new HttpRequestMessage(HttpMethod.Post, inscricao.Endpoint)
        {
            Content = new ByteArrayContent(corpo),
        };
        pedido.Content.Headers.ContentType = new MediaTypeHeaderValue("application/octet-stream");
        pedido.Content.Headers.ContentEncoding.Add("aes128gcm");
        pedido.Headers.TryAddWithoutValidation("Authorization", autorizacao);
        pedido.Headers.TryAddWithoutValidation("TTL", TtlEmSegundos.ToString());
        // "high" faz o Android acordar o aparelho em vez de segurar o aviso para a próxima janela de
        // economia de bateria. É o ponto todo do recurso: a oficina precisa saber AGORA.
        pedido.Headers.TryAddWithoutValidation("Urgency", "high");

        try
        {
            var http = _fabrica.CreateClient(HttpClientName);
            using var resposta = await http.SendAsync(pedido, ct);
            var status = (int)resposta.StatusCode;

            if (resposta.IsSuccessStatusCode) return ResultadoDePush.Aceito(status);

            if (resposta.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
                return ResultadoDePush.Morta(status);

            var detalhe = await Detalhe(resposta, ct);
            return ResultadoDePush.Falha(status, detalhe);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            return ResultadoDePush.Falha(null, ex.Message);
        }
        finally
        {
            pedido.Dispose();
        }
    }

    private static async Task<string> Detalhe(HttpResponseMessage resposta, CancellationToken ct)
    {
        try
        {
            var texto = (await resposta.Content.ReadAsStringAsync(ct)).Trim();
            return texto.Length == 0 ? $"HTTP {(int)resposta.StatusCode}" : $"HTTP {(int)resposta.StatusCode}: {Corta(texto, 300)}";
        }
        catch
        {
            return $"HTTP {(int)resposta.StatusCode}";
        }
    }

    private static string Corta(string v, int max) => v.Length <= max ? v : v[..max];
}
