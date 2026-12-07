using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo relatorios, espelhados em <c>src/lib/labels/relatorios.ts</c>.
/// Partial de <c>Rotulos</c> — o arquivo base é da fundação.
///
/// Os nomes levam o sufixo <c>DeRelatorio</c>/<c>DoInicio</c> de propósito: <c>Rotulos</c> é UM tipo
/// partial entre 18 módulos, e nomes genéricos (<c>Tipo</c>, <c>Status</c>, <c>Severidade</c>) já
/// estão tomados. Conferido antes de nomear, como manda a armadilha nº 9 deste repositório.
/// </summary>
public static partial class Rotulos
{
    /// <summary>
    /// Tipo de item de "Precisa de atenção" (TELAS §3.2). O texto é o que a recepção diria, não a
    /// tradução da chave: a chave em inglês é contrato com o front, o rótulo é para gente.
    /// </summary>
    public static string TipoDeAtencao(string tipo) => tipo switch
    {
        "overdue" => "Prazo vencido",
        "due_today" => "Entrega prometida para hoje",
        "quotes_waiting" => "Orçamento sem resposta",
        "part_requests_open" => "Pedido de peça aberto",
        "ready_not_collected" => "Pronto e não retirado",
        "stale_os" => "OS sem movimento",
        "messages_failed" => "Mensagem não enviada",
        "low_scores" => "Avaliação baixa sem retorno",
        "receivables_overdue" => "Parcela vencida",
        "below_minimum" => "Peça abaixo do mínimo",
        _ => tipo,
    };

    // Severidade do item de atenção usa `Rotulos.Severidade` (módulo mensagens): é o MESMO enum
    // `NotificationSeverity` e um segundo rótulo para ele seria duas verdades no mesmo sistema.

    /// <summary>Item do checklist de boas-vindas (first-run).</summary>
    public static string ItemDeBoasVindas(string chave) => chave switch
    {
        "oficina" => "Dados da oficina",
        "logo" => "Logo da oficina",
        "modulos" => "Módulos em uso",
        "catalogo" => "Preços do catálogo",
        "whatsapp" => "WhatsApp conectado",
        "equipe" => "Equipe convidada",
        "primeira_entrada" => "Primeira entrada",
        _ => chave,
    };

    /// <summary>Agrupamento do eixo do tempo nos relatórios (API §20 <c>agrupar=</c>).</summary>
    public static string AgrupamentoDeRelatorio(string agrupar) => agrupar switch
    {
        "semana" => "Por semana",
        "mes" => "Por mês",
        _ => "Por dia",
    };

    /// <summary>Nome do relatório, para título de cartão, CSV e histórico de resumo.</summary>
    public static string NomeDoRelatorio(string chave) => chave switch
    {
        "faturamento" => "Faturamento",
        "os" => "Ordens de serviço",
        "mecanicos" => "Produtividade por mecânico",
        "clientes" => "Clientes",
        "catalogo" => "Catálogo",
        "radar" => "Funil do Radar",
        "financeiro" => "Financeiro",
        "estoque" => "Estoque",
        "resumos" => "Resumos enviados",
        _ => chave,
    };

    /// <summary>Etapa do funil do Radar (TELAS §3.24).</summary>
    public static string EtapaDoFunil(string etapa) => etapa switch
    {
        "geradas" => "Geradas",
        "exibidas" => "Exibidas",
        "matches" => "Match",
        "respondidas" => "Respondidas",
        "agendadas" => "Agendadas",
        "entregues" => "Entregues",
        _ => etapa,
    };
}
