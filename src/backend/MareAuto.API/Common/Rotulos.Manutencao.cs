using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo manutenção (DOMINIO §7), espelhados em
/// <c>src/lib/labels/manutencao.ts</c>. Partial de <c>Rotulos</c> — o arquivo base é da fundação.
/// </summary>
public static partial class Rotulos
{
    public static string Criticidade(MaintenanceCriticality criticidade) => criticidade switch
    {
        MaintenanceCriticality.Safety => "Segurança",
        MaintenanceCriticality.Engine => "Mecânica",
        MaintenanceCriticality.Comfort => "Conforto",
        _ => criticidade.ToString(),
    };

    public static string StatusDoPlano(PlanStatus status) => status switch
    {
        PlanStatus.Ok => "Em dia",
        PlanStatus.DueSoon => "Vence em breve",
        PlanStatus.Overdue => "Vencida",
        PlanStatus.NoRecord => "Sem registro",
        _ => status.ToString(),
    };

    public static string OrigemDaUltima(LastSource origem) => origem switch
    {
        LastSource.ServiceOrder => "Feito aqui (OS)",
        LastSource.Declared => "Declarado pelo cliente",
        LastSource.Unknown => "Desconhecida",
        _ => origem.ToString(),
    };

    public static string OrigemDoRegistro(RecordSource origem) => origem switch
    {
        RecordSource.ServiceOrder => "Ordem de serviço",
        RecordSource.Declared => "Declarado",
        RecordSource.Imported => "Importado",
        RecordSource.Radar => "Radar",
        _ => origem.ToString(),
    };

    public static string OrigemDaTabela(ScheduleSource origem) => origem switch
    {
        ScheduleSource.Table => "Tabela do fabricante",
        ScheduleSource.Ai => "Estimado por IA",
        _ => origem.ToString(),
    };
}
