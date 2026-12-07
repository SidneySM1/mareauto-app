using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Reminders;

/// <summary>
/// As chaves de dedupe do módulo, num lugar só (DOMINIO §2.12; NOTIFICACOES §5).
///
/// Formato <c>{tipo}|{escopo}|{selo}</c>:
/// <list type="bullet">
///   <item><b>tipo</b> — o <see cref="ReminderType"/>, para dois motivos diferentes não colidirem;</item>
///   <item><b>escopo</b> — a entidade que o lembrete persegue. Note que NEM SEMPRE é a entidade de
///   origem: a preventiva é por VEÍCULO, não por item do plano, porque o cliente não quer cinco
///   mensagens sobre o mesmo carro no mesmo dia (NOTIFICACOES §3: "43200/veículo");</item>
///   <item><b>selo</b> — a ocorrência. <c>-</c> quando é 1× por entidade PARA SEMPRE (pós-entrega,
///   garantia, agendamento: dedupe <c>null</c> no catálogo), o ANO no aniversário (1×/ano) e o DIA
///   nos lotes recorrentes (preventiva, odômetro).</item>
/// </list>
///
/// Por que o selo de DIA nos recorrentes: a janela deles é rolante (30 dias, 6 meses) e não cabe numa
/// chave. A janela é conferida por consulta (<c>IReminderService.ExisteNaJanelaAsync</c>) e o selo do
/// dia é a trava DURA que sobra — dois ticks ou dois processos no mesmo dia batem na mesma chave e o
/// índice único derruba o segundo. Sem o selo, a chave nunca poderia repetir e a preventiva avisaria
/// uma única vez na vida do carro.
/// </summary>
public static class ChavesDeLembrete
{
    /// <summary>Selo de quem acontece 1× por entidade para sempre.</summary>
    public const string SemSelo = "-";

    private const char Separador = '|';

    /// <summary>Monta e corta no tamanho da coluna (200 — DOMINIO §2.12).</summary>
    public static string Montar(ReminderType tipo, Guid escopo, string? selo = null)
    {
        var chave = $"{tipo}{Separador}{escopo:N}{Separador}{selo ?? SemSelo}";
        return chave.Length <= Reminder.TamanhoDaChave ? chave : chave[..Reminder.TamanhoDaChave];
    }

    /// <summary>Preventiva: um aviso por VEÍCULO por dia (janela de recorrência de 30 dias).</summary>
    public static string Preventiva(Guid veiculoId, DateOnly diaLocal) =>
        Montar(ReminderType.MaintenanceDue, veiculoId, Dia(diaLocal));

    /// <summary>Pós-entrega: 1× por OS, para sempre.</summary>
    public static string PosEntrega(Guid osId) =>
        Montar(ReminderType.PostDeliveryFollowUp, osId);

    /// <summary>Garantia vencendo: 1× por garantia, para sempre.</summary>
    public static string Garantia(Guid garantiaId) =>
        Montar(ReminderType.WarrantyExpiring, garantiaId);

    /// <summary>Aniversário: 1× por cliente por ano.</summary>
    public static string Aniversario(Guid clienteId, int ano) =>
        Montar(ReminderType.Birthday, clienteId, ano.ToString("D4"));

    /// <summary>Lembrete de 24 h: 1× por agendamento, para sempre.</summary>
    public static string Agendamento(Guid agendamentoId) =>
        Montar(ReminderType.AppointmentReminder, agendamentoId);

    /// <summary>Odômetro parado: uma tarefa por VEÍCULO por dia (janela de recorrência de 6 meses).</summary>
    public static string Odometro(Guid veiculoId, DateOnly diaLocal) =>
        Montar(ReminderType.MileageUpdate, veiculoId, Dia(diaLocal));

    /// <summary>
    /// Manual: a chave é o próprio id do lembrete, porque duas pessoas podem (e devem poder) criar
    /// dois lembretes diferentes para o mesmo cliente no mesmo dia.
    /// </summary>
    public static string Manual(Guid lembreteId) =>
        Montar(ReminderType.Custom, lembreteId);

    private static string Dia(DateOnly dia) => dia.ToString("yyyyMMdd");
}
