using System.Globalization;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Reminders;

/// <summary>
/// Textos pt-BR que o módulo precisa DENTRO da Infrastructure: o <c>{{manutencao.previsao}}</c> dos
/// templates (NOTIFICACOES §2 e §4) e o MOTIVO que a fila da recepção lê (TELAS §3.22).
///
/// Não é duplicata de <c>Rotulos.Lembretes</c>: lá ficam os rótulos de enum que a API devolve ao
/// front; aqui ficam frases que entram em MENSAGEM ao cliente, montadas onde o evento nasce — e a
/// Infrastructure não referencia <c>MareAuto.API.Common</c>.
/// </summary>
public static class TextosDeLembrete
{
    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    /// <summary>
    /// <c>{{manutencao.previsao}}</c> — "em 800 km", "em 12 dias", "vencida desde 150.000 km",
    /// "vence hoje". Prefere KM quando o plano tem próximo km e o veículo tem odômetro: é o número
    /// que o dono do carro reconhece. Usa o km ATUAL gravado, nunca projeção (quem projeta é o
    /// módulo <c>manutencao</c>).
    /// </summary>
    public static string PrevisaoDaPreventiva(MaintenancePlan plano, int kmAtual, DateOnly hoje)
    {
        var porKm = plano.NextDueKm;
        var porData = plano.NextDueAt;

        if (plano.Status == PlanStatus.Overdue)
        {
            if (porKm is { } km && kmAtual > 0 && kmAtual >= km) return $"vencida desde {Km(km)}";
            if (porData is { } data && hoje > data) return $"vencida desde {Data(data)}";
            return "vencida";
        }

        if (porKm is { } proximoKm && kmAtual > 0 && proximoKm > kmAtual)
            return $"em {Km(proximoKm - kmAtual)}";

        if (porData is { } proximaData)
        {
            var dias = proximaData.DayNumber - hoje.DayNumber;
            return dias switch
            {
                <= 0 => "vence hoje",
                1 => "amanhã",
                _ => $"em {dias} dias",
            };
        }

        return porKm is { } soKm ? $"ao chegar em {Km(soKm)}" : "por vencer";
    }

    /// <summary>
    /// <c>{{manutencao.status}}</c> em português. Não usa <c>Rotulos.StatusDoPlano</c> porque a
    /// Infrastructure não referencia a API; a redação é a da frase ao cliente, em minúscula.
    /// </summary>
    public static string StatusDoPlano(PlanStatus status) => status switch
    {
        PlanStatus.Overdue => "vencida",
        PlanStatus.DueSoon => "vence em breve",
        PlanStatus.Ok => "em dia",
        _ => "sem registro",
    };

    /// <summary>Motivo da preventiva na fila: "Troca de óleo — vencida desde 150.000 km".</summary>
    public static string MotivoDaPreventiva(string tipoNome, string previsao) =>
        $"{tipoNome} — {previsao}";

    /// <summary>Motivo do pós-entrega: "Retorno pós-entrega da OS #1234 (Civic)".</summary>
    public static string MotivoDoPosEntrega(int osNumero, string veiculo) =>
        $"Retorno pós-entrega da OS #{osNumero} ({veiculo})";

    /// <summary>Motivo da garantia: "Garantia de Troca de pastilhas vence em 9 dias".</summary>
    public static string MotivoDaGarantia(string descricao, int diasParaVencer) =>
        diasParaVencer switch
        {
            <= 0 => $"Garantia de {descricao} vence hoje",
            1 => $"Garantia de {descricao} vence amanhã",
            _ => $"Garantia de {descricao} vence em {diasParaVencer} dias",
        };

    /// <summary>Motivo do aniversário: "Aniversário de Sidney Mota".</summary>
    public static string MotivoDoAniversario(string nome) => $"Aniversário de {nome}";

    /// <summary>Motivo do lembrete de 24 h: "Agendamento amanhã às 08:00 (Civic)".</summary>
    public static string MotivoDoAgendamento(TimeOnly hora, string? veiculo) =>
        veiculo is { Length: > 0 }
            ? $"Agendamento amanhã às {hora:HH\\:mm} ({veiculo})"
            : $"Agendamento amanhã às {hora:HH\\:mm}";

    /// <summary>Motivo do odômetro: "Km do Civic sem atualização há 8 meses (146.900 km)".</summary>
    public static string MotivoDoOdometro(string veiculo, int meses, int kmAtual)
    {
        var tempo = meses <= 1 ? "há mais de um mês" : $"há {meses} meses";
        return kmAtual > 0
            ? $"Km do {veiculo} sem atualização {tempo} ({Km(kmAtual)})"
            : $"Km do {veiculo} nunca foi informado";
    }

    /// <summary>Descrição curta do veículo nos templates — a mesma da agenda ("Civic 2008").</summary>
    public static string Veiculo(Vehicle? v)
    {
        if (v is null) return "veículo";
        var nome = string.IsNullOrWhiteSpace(v.ModelFamily) ? v.Model : v.ModelFamily;
        if (string.IsNullOrWhiteSpace(nome)) nome = v.Brand;
        return v.ModelYear is { } ano ? $"{nome} {ano}".Trim() : nome.Trim();
    }

    /// <summary>"150.000 km".</summary>
    public static string Km(int km) => $"{km.ToString("N0", PtBr)} km";

    /// <summary>"06/12/2026".</summary>
    public static string Data(DateOnly data) => data.ToString("dd/MM/yyyy", PtBr);
}
