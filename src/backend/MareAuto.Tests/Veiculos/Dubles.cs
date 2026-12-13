using System.Net;
using System.Text;
using MareAuto.Domain.Abstractions;

namespace MareAuto.Tests.Veiculos;

/// <summary>
/// Dublês dos testes do módulo <c>veiculos</c>: rede e disco em memória, para medir a CADEIA de
/// provedores e o cache sem depender de internet nem de arquivo de verdade.
/// </summary>
internal sealed class HandlerFalso : HttpMessageHandler
{
    private readonly Func<HttpRequestMessage, HttpResponseMessage> _responder;

    public List<string> Chamadas { get; } = [];

    /// <summary>Os pedidos como saíram, para o teste conferir headers (ex.: assinatura da FIPE).</summary>
    public List<HttpRequestMessage> Pedidos { get; } = [];

    /// <summary>
    /// O CORPO de cada pedido, lido na hora do envio. Guardar o texto e não só a mensagem é
    /// necessário porque <c>FormUrlEncodedContent</c> (a API do Stripe é de formulário) fecha o
    /// stream quando a requisição é descartada — o teste leria um objeto já liberado.
    /// </summary>
    public List<string> Corpos { get; } = [];

    public HandlerFalso(Func<HttpRequestMessage, HttpResponseMessage> responder) => _responder = responder;

    /// <summary>Responde JSON em 200 para as URLs do mapa e 404 para o resto.</summary>
    public static HandlerFalso Mapa(Dictionary<string, (HttpStatusCode Status, string ContentType, byte[] Corpo)> mapa) =>
        new(req =>
        {
            var url = req.RequestUri!.ToString();
            var chave = mapa.Keys.FirstOrDefault(k => url.Contains(k, StringComparison.OrdinalIgnoreCase));
            if (chave is null) return new HttpResponseMessage(HttpStatusCode.NotFound);

            var (status, tipo, corpo) = mapa[chave];
            var resposta = new HttpResponseMessage(status) { Content = new ByteArrayContent(corpo) };
            resposta.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue(tipo);
            return resposta;
        });

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        Chamadas.Add(request.RequestUri!.ToString());
        Pedidos.Add(request);
        Corpos.Add(request.Content is null ? string.Empty : request.Content.ReadAsStringAsync(cancellationToken).GetAwaiter().GetResult());
        return Task.FromResult(_responder(request));
    }

    public static byte[] Texto(string valor) => Encoding.UTF8.GetBytes(valor);
}

/// <summary>Fábrica que devolve sempre o mesmo <see cref="HandlerFalso"/>, para qualquer nome de cliente.</summary>
internal sealed class FabricaFalsa : IHttpClientFactory
{
    private readonly HandlerFalso _handler;

    public FabricaFalsa(HandlerFalso handler) => _handler = handler;

    public HandlerFalso Handler => _handler;

    public HttpClient CreateClient(string name) => new(_handler, disposeHandler: false)
    {
        BaseAddress = null,
        Timeout = TimeSpan.FromSeconds(5),
    };
}

/// <summary>
/// <see cref="IFileStorage"/> em memória. Guarda chave → (bytes, contentType) para o teste conferir
/// que o cache em disco foi de fato gravado (exigência de INTEGRACOES §5: sem hotlink de CDN).
/// </summary>
internal sealed class ArmazenamentoFalso : IFileStorage
{
    public Dictionary<string, (byte[] Bytes, string ContentType)> Arquivos { get; } = new(StringComparer.Ordinal);

    public string Provider => "Memoria";

    public async Task<StoredFile> SaveAsync(string key, string contentType, Stream content, CancellationToken ct)
    {
        using var memoria = new MemoryStream();
        await content.CopyToAsync(memoria, ct);
        Arquivos[key] = (memoria.ToArray(), contentType);
        return new StoredFile(key, GetUrl(key), contentType, memoria.Length);
    }

    public Task<FileContent?> OpenAsync(string key, CancellationToken ct) =>
        Task.FromResult(Arquivos.TryGetValue(key, out var a)
            ? new FileContent(new MemoryStream(a.Bytes), a.ContentType, a.Bytes.Length, Path.GetFileName(key))
            : (FileContent?)null);

    public Task<bool> ExistsAsync(string key, CancellationToken ct) => Task.FromResult(Arquivos.ContainsKey(key));

    public Task DeleteAsync(string key, CancellationToken ct)
    {
        Arquivos.Remove(key);
        return Task.CompletedTask;
    }

    public string GetUrl(string key, TimeSpan? ttl = null) => $"/api/arquivos/{key}";

    public bool ValidateAccessToken(string key, string? token) => true;
}

/// <summary>
/// Armazenamento que RECUSA a leitura, como o S3 faz quando a política não tem `s3:ListBucket`:
/// ele responde 403 — e não 404 — para objeto que não existe, e o <c>S3FileStorage</c> lança.
///
/// Existe para travar o incidente de 13/12/2026: esse lançamento virava 500 numa rota que serve
/// FOTO, e a tela inteira de veículos ficava sem imagem nenhuma.
/// </summary>
internal sealed class ArmazenamentoQueRecusaLeitura : IFileStorage
{
    public string Provider => "Recusa";

    public Task<StoredFile> SaveAsync(string key, string contentType, Stream content, CancellationToken ct) =>
        Task.FromResult(new StoredFile(key, GetUrl(key), contentType, 0));

    public Task<FileContent?> OpenAsync(string key, CancellationToken ct) =>
        throw new InvalidOperationException($"O armazenamento S3 recusou a leitura de '{key}' (403).");

    public Task<bool> ExistsAsync(string key, CancellationToken ct) => Task.FromResult(false);

    public Task DeleteAsync(string key, CancellationToken ct) => Task.CompletedTask;

    public string GetUrl(string key, TimeSpan? ttl = null) => $"/api/arquivos/{key}";

    public bool ValidateAccessToken(string key, string? token) => true;
}
