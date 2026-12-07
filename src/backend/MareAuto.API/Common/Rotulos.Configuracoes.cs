namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo configurações, espelhados em <c>src/lib/labels/configuracoes.ts</c>.
/// Partial de <c>Rotulos</c> — o arquivo base é da fundação.
///
/// O que NÃO está aqui, de propósito, porque já existe e repetir daria erro de compilação (partial
/// com o mesmo método duas vezes) ou, pior, duas verdades: <c>Rotulos.Modulo(chave)</c> (base),
/// <c>Rotulos.TipoDeBaia</c> e <c>Rotulos.DiaDaSemana</c> (módulo agenda), <c>TipoDeChecklist</c> e
/// <c>PosicaoDePneu</c> (módulo execução), <c>Criticidade</c> (manutenção).
/// </summary>
public static partial class Rotulos
{
    /// <summary>Nome da aba pela chave que vive na URL (<c>/configuracoes?aba=modulos</c>).</summary>
    public static string AbaDeConfiguracoes(string chave) => chave switch
    {
        "oficina" => "Oficina",
        "modulos" => "Módulos",
        "parametros" => "Atendimento",
        "termos" => "Termos",
        "chips" => "Chips de queixa",
        "agenda" => "Baias e horários",
        "checklists" => "Checklists",
        "manutencao" => "Manutenção",
        _ => Humanizar(chave, primeiraMaiuscula: true),
    };

    /// <summary>
    /// Uma linha dizendo O QUE PASSA A EXISTIR quando o módulo liga. É o texto que a aba Módulos
    /// mostra ao lado de cada chave: o dono da oficina não sabe o que é "StockEnabled".
    /// </summary>
    public static string DescricaoDoModulo(string chave) => chave switch
    {
        "estoque" => "Liga saldo, mínimo e compras das peças; o pedido de peça passa a reservar e baixar do estoque.",
        "financeiro" => "Liga recebimentos, contas a receber e PIX na entrega; o total da OS deixa de ser só informativo.",
        "comissao" => "Calcula a comissão de cada serviço executado e abre a tela de comissões (exige o Financeiro).",
        "pesquisa" => "Manda a pesquisa de satisfação depois da entrega e abre a tela com as notas.",
        "radar" => "Liga a fila de sugestões de contato (Radar) na barra inferior e no menu.",
        "filiais" => "Permite mais de uma filial, com baias, agenda e OS por filial (previsto para depois).",
        _ => Modulo(chave),
    };

    /// <summary>
    /// Nome em português de um parâmetro de <c>TenantSettings</c> (DOMINIO §2.2) pela chave camelCase.
    /// Serve ao diff da auditoria e às mensagens de validação — a chave crua não diz nada a quem lê.
    /// </summary>
    public static string ParametroDeConfiguracao(string chave) => chave switch
    {
        "quoteValidityDays" => "Validade do orçamento (dias)",
        "quoteReminderHours" => "Lembrete do orçamento (horas)",
        "defaultWarrantyDays" => "Garantia padrão (dias)",
        "defaultWarrantyKm" => "Garantia padrão (km)",
        "requireCheckInPhotos" => "Exigir fotos no check-in",
        "minCheckInPhotos" => "Mínimo de fotos no check-in",
        "requireFullCheckIn" => "Exigir check-in completo",
        "requireChecklistOnReady" => "Exigir checklist para marcar pronto",
        "requireAfterPhotoOnReady" => "Exigir foto do depois",
        "readyNotCollectedWhatsAppHours" => "Aviso de pronto não retirado (horas)",
        "defaultDailyKm" => "Km por dia estimado",
        "maintenanceDueSoonDays" => "Manutenção vence em breve (dias)",
        "maintenanceDueSoonKm" => "Manutenção vence em breve (km)",
        "maintenanceReminderDaysBefore" => "Antecedência do lembrete de manutenção (dias)",
        "sendWindowStart" => "Início da janela de envio ao cliente",
        "sendWindowEnd" => "Fim da janela de envio ao cliente",
        "reactiveWindowEnd" => "Fim da janela reativa",
        "teamWindowStart" => "Início da janela da equipe",
        "teamWindowEnd" => "Fim da janela da equipe",
        "marketingMaxPerCustomerPerWeek" => "Teto de mensagens por cliente na semana",
        "mechanicCanSendQuote" => "Mecânico pode enviar orçamento",
        "mechanicCanDeliver" => "Mecânico pode entregar",
        "mechanicSeesCustomerPhone" => "Mecânico vê o telefone do cliente",
        "radarDailyLimit" => "Sugestões do Radar por dia",
        "radarBatchHour" => "Hora do lote do Radar",
        "radarSuggestionTtlDays" => "Validade da sugestão (dias)",
        "radarVehicleCooldownDays" => "Carência do veículo (dias)",
        "radarCustomerCooldownDays" => "Carência do cliente (dias)",
        "radarReentryAfterExpireDays" => "Reentrada após expirar (dias)",
        "radarDefaultQueueRole" => "Fila do Radar vai para",
        "radarContactNoReplyHours" => "Alerta de contato sem retorno (horas)",
        "radarContactAutoCancelDays" => "Cancelar contato sem retorno (dias)",
        "googleReviewUrl" => "Link de avaliação no Google",
        "defaultHourlyRate" => "Valor da hora de mão de obra",
        "maxDiscountPercentWithoutApproval" => "Desconto máximo sem aprovação (%)",
        "depositPercentForParts" => "Sinal para peças (%)",
        "staleOsHours" => "OS parada (horas)",
        "dailySummaryEnabled" => "Resumo diário ao dono",
        "dailySummaryHour" => "Hora do resumo diário",
        "weeklySummaryEnabled" => "Resumo semanal",
        "promisedAtOverdueGraceMinutes" => "Tolerância do prazo (minutos)",
        "surveyDelayHours" => "Pesquisa após a entrega (horas)",
        "followUpDelayDays" => "\"Tudo certo?\" após a entrega (dias)",
        "termoCheckIn" => "Termo de check-in",
        "termoEntrega" => "Termo de entrega",
        "chipsQueixa" => "Chips de queixa",
        _ => Humanizar(chave, primeiraMaiuscula: true),
    };
}
