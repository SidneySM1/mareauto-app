using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo <c>execucao</c> (DOMINIO §7) — partial de <see cref="Rotulos"/>,
/// espelhando <c>src/lib/labels/execucao.ts</c>. Vocabulário de oficina, não de software: o mecânico
/// lê "Trocar", não "Replace"; "Pedida", não "Requested".
/// </summary>
public static partial class Rotulos
{
    public static string TipoDeApontamento(WorkLogType tipo) => tipo switch
    {
        WorkLogType.Diagnosis => "Diagnóstico",
        WorkLogType.Work => "Serviço",
        WorkLogType.Rework => "Retrabalho",
        _ => tipo.ToString(),
    };

    public static string OrigemDoApontamento(WorkLogSource origem) => origem switch
    {
        WorkLogSource.Timer => "Cronômetro",
        WorkLogSource.Manual => "Lançado à mão",
        _ => origem.ToString(),
    };

    public static string MotivoDePausa(PauseReason motivo) => motivo switch
    {
        PauseReason.WaitingPart => "Esperando peça",
        PauseReason.WaitingApproval => "Esperando aprovação",
        PauseReason.Break => "Pausa",
        PauseReason.OtherJob => "Outro serviço",
        PauseReason.Other => "Outro motivo",
        _ => motivo.ToString(),
    };

    public static string UrgenciaDePedido(PartRequestUrgency urgencia) => urgencia switch
    {
        PartRequestUrgency.Normal => "Normal",
        PartRequestUrgency.Blocking => "Para o serviço",
        _ => urgencia.ToString(),
    };

    public static string StatusDePedido(PartRequestStatus status) => status switch
    {
        PartRequestStatus.Requested => "Pedida",
        PartRequestStatus.Picked => "Separada",
        PartRequestStatus.Delivered => "Entregue",
        PartRequestStatus.Cancelled => "Cancelada",
        _ => status.ToString(),
    };

    public static string TipoDeChecklist(ChecklistKind tipo) => tipo switch
    {
        ChecklistKind.CheckIn => "Entrada",
        ChecklistKind.Inspection => "Inspeção",
        _ => tipo.ToString(),
    };

    public static string EstadoDeChecklist(ChecklistState estado) => estado switch
    {
        ChecklistState.Ok => "OK",
        ChecklistState.Attention => "Atenção",
        ChecklistState.Replace => "Trocar",
        ChecklistState.Missing => "Ausente",
        ChecklistState.NotChecked => "Não verificado",
        _ => estado.ToString(),
    };

    /// <summary>Posição do pneu (<c>FL</c>, <c>FR</c>, <c>RL</c>, <c>RR</c>, <c>SPARE</c>).</summary>
    public static string PosicaoDePneu(string? posicao) => (posicao ?? string.Empty).ToUpperInvariant() switch
    {
        "FL" => "Dianteiro esquerdo",
        "FR" => "Dianteiro direito",
        "RL" => "Traseiro esquerdo",
        "RR" => "Traseiro direito",
        "SPARE" => "Estepe",
        _ => posicao ?? string.Empty,
    };

    /// <summary>
    /// Status de execução do item do orçamento. Fica aqui (e não em <c>Rotulos.Orcamento.cs</c>)
    /// porque quem move o item entre estes estados é o pátio; o enum é do módulo <c>orcamento</c>,
    /// então a assinatura recebe <c>string</c> e não falha quando o valor é desconhecido.
    /// </summary>
    public static string StatusDeExecucao(string? status) => status switch
    {
        "NotStarted" => "A fazer",
        "InProgress" => "Fazendo",
        "Blocked" => "Travado",
        "Done" => "Feito",
        "Skipped" => "Não feito",
        _ => status ?? string.Empty,
    };

    /// <summary>Motivo de bloqueio do item (<c>BlockReason</c> do módulo <c>orcamento</c>).</summary>
    public static string MotivoDeBloqueio(string? motivo) => motivo switch
    {
        "Part" => "Esperando peça",
        "ThirdParty" => "Com terceiro",
        "Approval" => "Esperando aprovação",
        _ => motivo ?? string.Empty,
    };

    /// <summary>Ação primária do card do pátio (API §9: <c>acaoPrimaria</c>).</summary>
    public static string AcaoDoPatio(string acao) => acao switch
    {
        "iniciar" => "Iniciar",
        "pausar" => "Pausar",
        "retomar" => "Retomar",
        "marcar_pronto" => "Marcar pronto",
        "ver" => "Ver OS",
        _ => acao,
    };
}
