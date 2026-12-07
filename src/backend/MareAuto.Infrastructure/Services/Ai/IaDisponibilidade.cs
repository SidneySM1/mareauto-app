using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Integrations;

namespace MareAuto.Infrastructure.Services.Ai;

/// <summary>
/// Estado da IA para este tenant, do ponto de vista da tela.
/// </summary>
/// <param name="Configurada">Chave gravada, card ligado e fora de <c>UnavailableUntil</c>.</param>
/// <param name="Diagnostico">Toggle do uso IA-01 (<c>KyLlmUsos.Diagnostico</c>).</param>
/// <param name="Orcamento">Toggle do uso IA-02 (<c>KyLlmUsos.Orcamento</c>).</param>
/// <param name="Mensagens">Toggle do uso IA-03 (<c>KyLlmUsos.Mensagens</c>).</param>
/// <param name="Modelo">Modelo configurado, só para a tela dizer quem escreveu.</param>
/// <param name="Motivo">Por que não está disponível, em português, quando não está.</param>
public sealed record IaEstado(
    bool Configurada,
    bool Diagnostico,
    bool Orcamento,
    bool Mensagens,
    string? Modelo,
    string? Motivo)
{
    /// <summary>Estado de quem não configurou nada: tudo desligado, com o motivo pronto para a tela.</summary>
    public static readonly IaEstado Desligada = new(false, false, false, false, null,
        "A IA não está configurada. O sistema segue funcionando por regras.");

    /// <summary>O uso pedido está ligado E a integração está disponível.</summary>
    public bool Ligado(AiUseCase uso) => Configurada && uso switch
    {
        AiUseCase.Diagnosis => Diagnostico,
        AiUseCase.QuoteSuggest => Orcamento,
        AiUseCase.MessageDraft => Mensagens,
        _ => true,
    };
}

/// <summary>
/// Lê a configuração do KyLLM (cacheada 60 s pelo <see cref="IIntegrationSettingsReader"/>) e
/// responde duas perguntas: "a tela deve oferecer o botão?" e "este uso pode chamar a API?".
///
/// Existe por causa de IA.md §0: <b>toggle por uso — desligado = fallback direto, sem chamada</b>. O
/// <c>KyLlmClient</c> também respeita o toggle (é a rede de segurança) e registra a tentativa em
/// <c>AiCallLog</c>; checar aqui ANTES evita montar o prompt e evita encher a estatística de uso com
/// chamadas que ninguém pediu. O que a tela ganha é o terceiro uso de <c>GET /api/ia/estado</c>:
/// saber se vale oferecer o botão.
/// </summary>
public sealed class IaDisponibilidade
{
    private readonly IIntegrationSettingsReader _config;
    private readonly IKyLlmClient _ia;

    public IaDisponibilidade(IIntegrationSettingsReader config, IKyLlmClient ia)
    {
        _config = config;
        _ia = ia;
    }

    public async Task<IaEstado> ObterAsync(Guid tenantId, CancellationToken ct)
    {
        var configurada = _ia.IsConfigured(tenantId);
        var snap = await _config.GetAsync<KyLlmConfig, KyLlmSecrets>(tenantId, IntegrationProviders.KyLlm, ct);

        if (snap is null) return IaEstado.Desligada;

        var usos = snap.Config.Usos;
        var motivo = configurada
            ? null
            : snap.UnavailableUntil is not null
                ? "A IA está indisponível por agora (sem crédito ou teto diário). O sistema segue funcionando por regras."
                : IaEstado.Desligada.Motivo;

        return new IaEstado(
            configurada,
            usos.Diagnostico,
            usos.Orcamento,
            usos.Mensagens,
            KyLlmClient.Modelo(snap.Config, new KyLlmOptions()),
            motivo);
    }

    /// <summary>
    /// Pode chamar a IA para este uso? Devolve o motivo em português quando não pode — é o texto que
    /// a tela mostra junto da sugestão de fallback.
    /// </summary>
    public async Task<(bool Pode, string? Motivo)> PodeUsarAsync(Guid tenantId, AiUseCase uso, CancellationToken ct)
    {
        var estado = await ObterAsync(tenantId, ct);
        if (estado.Ligado(uso)) return (true, null);

        if (!estado.Configurada) return (false, estado.Motivo ?? IaEstado.Desligada.Motivo);
        return (false, IntegrationTester.MensagemDeErroDeIa("uso_desligado"));
    }
}
