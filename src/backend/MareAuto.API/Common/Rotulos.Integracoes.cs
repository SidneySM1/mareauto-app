using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>Rótulos pt-BR do módulo <c>integracoes</c> (DOMINIO §7). Partial de <see cref="Rotulos"/>.</summary>
public static partial class Rotulos
{
    public static string StatusDeIntegracao(IntegrationStatus status) => status switch
    {
        IntegrationStatus.Unknown => "Não configurada",
        IntegrationStatus.Ok => "Funcionando",
        IntegrationStatus.Error => "Com erro",
        _ => status.ToString(),
    };

    /// <summary>Estado da sessão da uazapi traduzido (INTEGRACOES §1).</summary>
    public static string SessaoWhatsApp(string? estado) => (estado ?? "unknown").ToLowerInvariant() switch
    {
        "connected" => "Conectado",
        "connecting" => "Conectando",
        "disconnected" => "Desconectado",
        "hibernated" => "Hibernado",
        _ => "Desconhecido",
    };

    public static string CasoDeIa(AiUseCase uso) => uso switch
    {
        AiUseCase.Radar => "Texto do Radar",
        AiUseCase.RadarRegenerate => "Regerar mensagem do Radar",
        AiUseCase.Diagnosis => "Queixa → diagnóstico",
        AiUseCase.QuoteSuggest => "Sugestão de itens",
        AiUseCase.MessageDraft => "Redigir mensagem",
        AiUseCase.SurveyClassify => "Classificar pesquisa",
        AiUseCase.MaintenanceSchedule => "Plano de manutenção",
        AiUseCase.Test => "Teste da integração",
        _ => uso.ToString(),
    };

    public static string StatusDeChamadaDeIa(AiCallStatus status) => status switch
    {
        AiCallStatus.Ok => "Respondeu",
        AiCallStatus.Error => "Erro",
        AiCallStatus.Fallback => "Sem IA (regras)",
        _ => status.ToString(),
    };

    /// <summary>Nome do provedor para mensagens e ActivityLog.</summary>
    public static string Provedor(string provider) => provider switch
    {
        "uazapi" => "WhatsApp (uazapi)",
        "kyllm" => "IA (KyLLM)",
        "plate" => "Consulta de placa",
        "fipe" => "Tabela FIPE",
        "images" => "Imagens e logos de veículo",
        "pix" => "PIX",
        "storage" => "Armazenamento de arquivos",
        "email" => "E-mail (SMTP)",
        "webhooks" => "Webhooks de saída",
        "webpush" => "Notificações no navegador",
        "fiscal" => "Nota fiscal",
        _ => provider,
    };
}
