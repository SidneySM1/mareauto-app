using System.Diagnostics;
using System.Net.Http.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Payments;
using MareAuto.Infrastructure.Services.Storage;
using MareAuto.Infrastructure.Services.Uazapi;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Integrations;

/// <summary>
/// Um teste por provedor (INTEGRACOES §0): o <c>PUT</c> chama **sem bloquear** a resposta e o botão
/// "Testar" chama direto. Nunca lança — devolve <see cref="Resultado"/> com mensagem em pt-BR
/// dizendo o que fazer, porque o destino é um card na tela, não um log.
/// </summary>
public sealed class IntegrationTester
{
    public sealed record Resultado(bool Ok, string Detalhe, string? Codigo = null, string? NumeroPareado = null)
    {
        public IntegrationStatus Status => Ok ? IntegrationStatus.Ok : IntegrationStatus.Error;
    }

    private readonly IWhatsAppSender _whats;
    private readonly IKyLlmClient _ia;
    private readonly IIntegrationSettingsReader _config;
    private readonly IPixPayloadBuilder _pix;
    private readonly IFileStorage _storage;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<IntegrationTester> _log;

    public IntegrationTester(IWhatsAppSender whats, IKyLlmClient ia, IIntegrationSettingsReader config,
        IPixPayloadBuilder pix, IFileStorage storage, IHttpClientFactory http, ILogger<IntegrationTester> log)
    {
        // `_whats` é o provedor de SESSÃO (a uazapi é a última registrada de propósito — ver o
        // comentário da ordem em `IntegracoesModule`), e é dele que este testador precisa: o único
        // card de WhatsApp na tela é o da uazapi. CONCLUSÃO: certo como está — o que se testa aqui é
        // o pareamento da sessão daquela oficina, não "se dá para falar com o cliente". Essa outra
        // pergunta (Meta configurada OU sessão conectada) é do `RoteadorDeWhatsApp`, e responder a
        // ela com um `IWhatsAppSender` injetado sozinho é o defeito que o banner do Radar tinha.
        _whats = whats;
        _ia = ia;
        _config = config;
        _pix = pix;
        _storage = storage;
        _http = http;
        _log = log;
    }

    public async Task<Resultado> TestarAsync(Guid tenantId, string provider, CancellationToken ct)
    {
        try
        {
            return provider.ToLowerInvariant() switch
            {
                IntegrationProviders.Uazapi => await TestarUazapiAsync(tenantId, ct),
                // Não há caso para a Meta: a WhatsApp Cloud API é configuração de PLATAFORMA
                // (`ConfiguracaoDaMeta`, lida do ambiente), saiu do catálogo de provedores e
                // portanto não tem card, não tem PUT e não tem botão "Testar" — um caso aqui seria
                // código inalcançável se fingindo de funcionalidade. Para saber se o número oficial
                // responde, o caminho é o log do envio ou o `GetStatusAsync` do `MetaWhatsAppSender`.
                IntegrationProviders.KyLlm => await TestarKyLlmAsync(tenantId, ct),
                IntegrationProviders.Plate => await TestarPlacaAsync(tenantId, ct),
                IntegrationProviders.Fipe => await TestarFipeAsync(ct),
                IntegrationProviders.Images => await TestarImagensAsync(tenantId, ct),
                IntegrationProviders.Pix => await TestarPixAsync(tenantId, ct),
                IntegrationProviders.Storage => await TestarArmazenamentoAsync(ct),
                IntegrationProviders.Email => await TestarEmailAsync(tenantId, ct),
                IntegrationProviders.Webhooks => await TestarWebhooksAsync(tenantId, ct),
                _ => new Resultado(false, "Esta integração ainda não pode ser testada.", "em_breve"),
            };
        }
        catch (OperationCanceledException) { throw; }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Teste da integração {Provider} falhou.", provider);
            return new Resultado(false, "Não foi possível testar agora. Tente de novo em instantes.", "erro_inesperado");
        }
    }

    // ───────────────────────── uazapi ─────────────────────────

    private async Task<Resultado> TestarUazapiAsync(Guid tenantId, CancellationToken ct)
    {
        var snap = await _config.GetAsync<UazapiConfig, UazapiSecrets>(tenantId, IntegrationProviders.Uazapi, ct);
        if (snap is null || string.IsNullOrWhiteSpace(snap.Config.BaseUrl))
            return new Resultado(false, "Informe a URL do servidor da sua instância uazapi.", "url_invalida");
        if (string.IsNullOrWhiteSpace(snap.Secrets.Token))
            return new Resultado(false, "Informe o token da instância (não o token de servidor/admintoken).", "token_ausente");

        if (_whats is UazapiWhatsAppSender sender) sender.InvalidarStatus(tenantId);

        var status = await _whats.GetStatusAsync(tenantId, ct);
        if (!status.Configured)
            return new Resultado(false, "Ligue a integração e salve antes de testar.", "nao_configurada");

        if (status.State == "unknown")
            return new Resultado(false, status.Detail ?? "Não foi possível ler o estado da sessão.",
                status.Detail?.Contains("Token inválido", StringComparison.OrdinalIgnoreCase) == true ? "token_invalido" : "provedor_indisponivel");

        var detalhe = UazapiWhatsAppSender.Detalhe(status.State, status.PairedNumber);
        return new Resultado(status.Connected, detalhe, status.Connected ? null : "sessao_" + status.State, status.PairedNumber);
    }

    // ───────────────────────── KyLLM ─────────────────────────

    public sealed record ResultadoDeIa(bool Ok, string Detalhe, string? Codigo, string Modelo, int LatenciaMs,
        int Tokens, string? Resposta, bool ChaveDeTeste);

    /// <summary>Teste completo da IA, com o que o card mostra (latência, tokens, selo de chave de teste).</summary>
    public async Task<ResultadoDeIa> TestarIaAsync(Guid tenantId, string? prompt, CancellationToken ct)
    {
        var snap = await _config.GetAsync<KyLlmConfig, KyLlmSecrets>(tenantId, IntegrationProviders.KyLlm, ct);
        if (snap is null || string.IsNullOrWhiteSpace(snap.Secrets.ApiKey))
            return new ResultadoDeIa(false, "Informe a chave da IA para testar.", "chave_ausente",
                snap?.Config.ModeloPadrao ?? "kyllm-rapido", 0, 0, null, false);

        var pedido = string.IsNullOrWhiteSpace(prompt) ? "Responda ok" : prompt.Trim();
        if (pedido.Length > 200) pedido = pedido[..200];

        var relogio = Stopwatch.StartNew();
        var r = await _ia.CompleteJsonAsync(tenantId, AiUseCase.Test,
            "Você é um teste de conectividade. Responda SOMENTE um JSON {\"ok\":true,\"mensagem\":\"...\"} curto, em português.",
            pedido,
            new KyLlmOptions(Temperature: 0, Timeout: TimeSpan.FromSeconds(15)), ct);
        relogio.Stop();

        var modelo = KyLlmClient.Modelo(snap.Config, new KyLlmOptions());
        var tokens = r.PromptTokens + r.CompletionTokens;
        var resposta = r.Json?.RootElement.ToString();
        if (resposta is { Length: > 400 }) resposta = resposta[..400];

        if (!r.Ok)
            return new ResultadoDeIa(false, MensagemDeErroDeIa(r.ErrorCode), r.ErrorCode, modelo,
                (int)relogio.ElapsedMilliseconds, tokens, null, snap.Secrets.EhChaveDeTeste);

        var detalhe = snap.Secrets.EhChaveDeTeste
            ? $"Chave de teste · resposta fixa em {r.DurationMs} ms (nenhum crédito consumido)."
            : $"Respondeu em {r.DurationMs} ms · {tokens} tokens · modelo {modelo}.";

        return new ResultadoDeIa(true, detalhe, null, modelo, r.DurationMs, tokens, resposta, snap.Secrets.EhChaveDeTeste);
    }

    private async Task<Resultado> TestarKyLlmAsync(Guid tenantId, CancellationToken ct)
    {
        var r = await TestarIaAsync(tenantId, null, ct);
        return new Resultado(r.Ok, r.Detalhe, r.Codigo);
    }

    public static string MensagemDeErroDeIa(string? codigo) => codigo switch
    {
        "creditos_esgotados" => "Sem créditos de IA. O sistema segue funcionando por regras; recarregue a conta para voltar a usar.",
        "chave_invalida" or "chave_ausente" => "Chave de IA inválida. Gere outra no painel do KyLLM e salve de novo.",
        "rota_inexistente" => "A URL base da IA está errada: o provedor respondeu que a rota não existe.",
        "teto_diario" => "Teto diário de uso de IA atingido. Volta a funcionar depois da meia-noite.",
        "limite_gateway" => "O provedor de IA está com muitas requisições. Tente de novo em instantes.",
        "timeout" => "A IA não respondeu no tempo esperado.",
        "rede" => "Não foi possível falar com o provedor de IA.",
        "uso_desligado" => "Este uso de IA está desligado no card.",
        "indisponivel" => "A IA está marcada como indisponível por agora.",
        "json_invalido" => "A IA respondeu fora do formato esperado. O sistema usou o caminho sem IA.",
        _ => "Não foi possível usar a IA agora. O sistema segue funcionando por regras.",
    };

    // ───────────────────────── Demais provedores ─────────────────────────

    /// <summary>
    /// Confere só a configuração: a consulta de placa é paga e o teste com placa de verdade é do
    /// módulo <c>veiculos</c> (<c>POST /api/integracoes/placa/testar</c>).
    /// </summary>
    private async Task<Resultado> TestarPlacaAsync(Guid tenantId, CancellationToken ct)
    {
        var snap = await _config.GetAsync<PlateConfig, PlateSecrets>(tenantId, IntegrationProviders.Plate, ct);
        var provedor = snap?.Config.Provedor ?? "none";

        if (provedor.Equals("none", StringComparison.OrdinalIgnoreCase))
            return new Resultado(true, "Sem consulta de placa: o cadastro segue pelo fluxo FIPE (marca › modelo › ano).");

        var temChave = provedor.Equals("apiplacas", StringComparison.OrdinalIgnoreCase)
            ? !string.IsNullOrWhiteSpace(snap?.Secrets.Token)
            : !string.IsNullOrWhiteSpace(snap?.Secrets.BearerToken) && !string.IsNullOrWhiteSpace(snap?.Secrets.DeviceToken);

        return temChave
            ? new Resultado(true, $"Provedor {provedor} com credenciais salvas. Use \"Testar com placa\" para uma consulta real.")
            : new Resultado(false, $"Faltam credenciais do provedor {provedor}.", "credenciais_ausentes");
    }

    /// <summary>FIPE não tem chave: o teste é um GET de marcas no Parallelum (APIS-VERIFICADAS §1).</summary>
    private async Task<Resultado> TestarFipeAsync(CancellationToken ct)
    {
        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(10));
            var cliente = _http.CreateClient("fipe-teste");
            var marcas = await cliente.GetFromJsonAsync<List<MarcaFipe>>(
                "https://parallelum.com.br/fipe/api/v2/cars/brands", cts.Token);

            return marcas is { Count: > 0 }
                ? new Resultado(true, $"Tabela FIPE respondendo ({marcas.Count} marcas de carro).")
                : new Resultado(false, "A tabela FIPE respondeu vazia. Tente de novo mais tarde.", "provedor_indisponivel");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new Resultado(false, "A tabela FIPE não respondeu em 10 segundos.", "provedor_indisponivel");
        }
        catch (Exception)
        {
            return new Resultado(false, "A tabela FIPE não respondeu. O cadastro continua por digitação manual.", "provedor_indisponivel");
        }
    }

    private sealed record MarcaFipe(string Code, string Name);

    private async Task<Resultado> TestarImagensAsync(Guid tenantId, CancellationToken ct)
    {
        var snap = await _config.GetAsync<ImagesConfig, SegredosVazios>(tenantId, IntegrationProviders.Images, ct);
        if (snap is not null && !snap.Config.Enabled)
            return new Resultado(true, "Prévia de modelo desligada: os cards mostram a silhueta por categoria e a bandeira da marca.");

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(ct);
            cts.CancelAfter(TimeSpan.FromSeconds(8));
            var cliente = _http.CreateClient("wikipedia-teste");
            using var req = new HttpRequestMessage(HttpMethod.Get,
                "https://pt.wikipedia.org/w/api.php?action=query&prop=pageimages&piprop=thumbnail&pithumbsize=200&titles=Honda%20Civic&format=json&redirects=1");
            // A Wikimedia exige User-Agent identificável (APIS-VERIFICADAS §3).
            req.Headers.TryAddWithoutValidation("User-Agent", snap?.Config.UserAgent ?? "MareAuto/1.0 (contato@mareauto.local)");
            using var resp = await cliente.SendAsync(req, cts.Token);

            return resp.IsSuccessStatusCode
                ? new Resultado(true, "Wikipedia respondendo: a prévia dos modelos vai aparecer nos cards.")
                : new Resultado(false, $"A Wikipedia respondeu {(int)resp.StatusCode}.", "provedor_indisponivel");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            return new Resultado(false, "A Wikipedia não respondeu em 8 segundos.", "provedor_indisponivel");
        }
        catch (Exception)
        {
            return new Resultado(false, "Não foi possível falar com a Wikipedia agora.", "provedor_indisponivel");
        }
    }

    private async Task<Resultado> TestarPixAsync(Guid tenantId, CancellationToken ct)
    {
        var snap = await _config.GetAsync<PixConfig, SegredosVazios>(tenantId, IntegrationProviders.Pix, ct);
        var dados = new PixDados(snap?.Config.Chave, snap?.Config.NomeRecebedor, snap?.Config.Cidade,
            snap?.Config.GerarComValor ?? true);

        var payload = _pix.Montar(dados, 1.00m, "TESTE");
        return payload is null
            ? new Resultado(false, "Preencha chave PIX, nome do recebedor e cidade.", "pix_incompleto")
            : new Resultado(true, "BR Code gerado e com CRC válido. A forma PIX já aparece no pagamento.");
    }

    private async Task<Resultado> TestarArmazenamentoAsync(CancellationToken ct)
    {
        var chave = $"diagnostico/teste-{Guid.CreateVersion7():N}.txt";
        try
        {
            using var conteudo = new MemoryStream("mare-auto"u8.ToArray());
            await _storage.SaveAsync(chave, "text/plain", conteudo, ct);
            var existe = await _storage.ExistsAsync(chave, ct);
            await _storage.DeleteAsync(chave, ct);

            return existe
                ? new Resultado(true, $"Gravação e leitura funcionando no provedor {_storage.Provider}.")
                : new Resultado(false, $"O arquivo de teste não foi encontrado após gravar ({_storage.Provider}).", "armazenamento_falhou");
        }
        catch (Exception ex)
        {
            return new Resultado(false, $"Falha ao gravar no armazenamento ({_storage.Provider}): {ex.Message}", "armazenamento_falhou");
        }
    }

    private async Task<Resultado> TestarEmailAsync(Guid tenantId, CancellationToken ct)
    {
        var snap = await _config.GetAsync<EmailConfig, EmailSecrets>(tenantId, IntegrationProviders.Email, ct);
        if (snap is null || string.IsNullOrWhiteSpace(snap.Config.Host) || string.IsNullOrWhiteSpace(snap.Config.Remetente))
            return new Resultado(false, "Preencha servidor SMTP e remetente.", "smtp_incompleto");

        // O envio de verdade é P2 (INTEGRACOES §10): aqui só confirmamos a configuração.
        return new Resultado(true, $"Configuração salva ({snap.Config.Host}:{snap.Config.Porta}). O envio por e-mail entra na próxima entrega.");
    }

    private async Task<Resultado> TestarWebhooksAsync(Guid tenantId, CancellationToken ct)
    {
        var snap = await _config.GetAsync<WebhooksConfig, WebhooksSecrets>(tenantId, IntegrationProviders.Webhooks, ct);
        if (snap is null || string.IsNullOrWhiteSpace(snap.Config.Url))
            return new Resultado(false, "Informe a URL https que vai receber os eventos.", "url_invalida");

        var guarda = await GuardaDeUrl.ValidarComDnsAsync(snap.Config.Url, ct);
        if (!guarda.Ok) return new Resultado(false, guarda.Mensagem!, guarda.Codigo);

        return new Resultado(true, "URL aceita. O envio dos eventos entra na próxima entrega.");
    }
}
