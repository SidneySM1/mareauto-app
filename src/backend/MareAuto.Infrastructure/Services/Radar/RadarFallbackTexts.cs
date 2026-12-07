using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// <c>RadarTexts.pt-BR</c> (IA.md §2, "fallback determinístico"): o texto do cartão e da mensagem
/// SEM IA, por código de sinal. Não é um plano B envergonhado — é o caminho padrão em três
/// situações frequentes:
/// <list type="bullet">
///   <item>cliente sem WhatsApp/consentimento (<c>Sendable=false</c>), em que nem se chama a IA (LGPD e custo);</item>
///   <item>refil da fila (o cartão nasce com este texto e a IA substitui depois, em segundo plano);</item>
///   <item>KyLLM sem crédito, fora do ar ou devolvendo texto inválido.</item>
/// </list>
///
/// A regra que isto garante é RAD-02: <b>a fila nunca fica vazia por falta de IA</b>. O cartão
/// mostra o chip "Sugestão automática" para a equipe saber a diferença.
///
/// Os 23 códigos TÊM de estar aqui (há teste para isso): um código sem frase deixaria o cartão com
/// o rótulo cru do sinal e a mensagem genérica — exatamente o texto que faz o cliente desconfiar.
/// </summary>
public static class RadarFallbackTexts
{
    /// <summary>Quantos sinais entram na headline (os 2 de maior faixa, como manda IA.md §2).</summary>
    public const int SinaisNaHeadline = 2;

    /// <summary>Quantos pontos a mensagem ao cliente cita (IA.md §2: no máximo 2).</summary>
    public const int PontosNaMensagem = 2;

    /// <summary>
    /// Frase para o CLIENTE, em linguagem de quem não é mecânico. Minúscula e sem ponto final: ela
    /// é encaixada no meio da mensagem ("Olhando o histórico do seu Civic 2008, <b>a última troca de
    /// óleo foi há 11 meses</b> e não temos registro da correia").
    /// </summary>
    public static string FraseDoCliente(RadarSignal sinal, DateOnly hoje) => sinal.Code switch
    {
        RadarSignalCodes.BrakePadsOverdue => "as pastilhas de freio já passaram do ponto de troca",
        RadarSignalCodes.TimingBeltOverdue => sinal.SourceDate is null
            ? "não temos registro da troca da correia dentada"
            : "a correia dentada já passou do prazo de troca",
        RadarSignalCodes.BrakeFluidOverdue => sinal.SourceDate is null
            ? "não temos registro da troca do fluido de freio"
            : "o fluido de freio está vencido",
        RadarSignalCodes.TiresWorn => "os pneus estão no limite de desgaste",
        RadarSignalCodes.SafetyItemRejected => $"ficou pendente um item de segurança do último orçamento ({Minusculo(sinal.Label)})",
        RadarSignalCodes.SafetyChecklistReplace => $"a última inspeção apontou um item de segurança para trocar ({Minusculo(sinal.Label)})",
        RadarSignalCodes.OilOverdue => sinal.SourceDate is { } oleo
            ? $"a última troca de óleo foi {RadarFormato.TempoDesde(oleo, hoje)}"
            : "a troca de óleo está vencida",
        RadarSignalCodes.FiltersOverdue => "os filtros estão no prazo de troca",
        RadarSignalCodes.SparkPlugsOverdue => "as velas de ignição estão no prazo de troca",
        RadarSignalCodes.BatteryAging => "a bateria já tem bastante tempo de uso",
        RadarSignalCodes.GeneralInspectionOverdue => "a revisão geral está vencida",
        RadarSignalCodes.RecommendedItemRejected => $"ficou pendente um serviço recomendado no último orçamento ({Minusculo(sinal.Label)})",
        RadarSignalCodes.CustomerReactivation => "faz um tempo que o carro não passa por aqui",
        RadarSignalCodes.PlanDueSoon => $"{Minusculo(sinal.Label)} está chegando",
        RadarSignalCodes.AlignmentOverdue => "o alinhamento e o balanceamento estão no prazo",
        RadarSignalCodes.CoolantOverdue => "a água do radiador está no prazo de troca",
        RadarSignalCodes.TransmissionFluidOverdue => "o óleo do câmbio automático está no prazo de troca",
        RadarSignalCodes.NoRecordHighKm => $"não temos registro de {Depois(sinal.Label, "Sem registro de ")}",
        RadarSignalCodes.WarrantyExpiring => "a garantia do último serviço está perto de vencer",
        RadarSignalCodes.Seasonal => Minusculo(sinal.Label),
        RadarSignalCodes.RelationshipTouch => "faz um tempo que não conversamos",
        RadarSignalCodes.MileageStale => "queríamos atualizar a quilometragem do carro",
        RadarSignalCodes.ReviewRequest => "queríamos saber como foi o último atendimento",
        _ => Minusculo(sinal.Label),
    };

    /// <summary>
    /// Frase para o MECÂNICO: técnica, com data e km, dizendo o que inspecionar. Começa com
    /// maiúscula e termina com ponto — são as 2–3 frases do corpo do cartão.
    /// </summary>
    public static string FraseDoMecanico(RadarSignal sinal, RadarVeiculoContexto ctx)
    {
        var quando = sinal.SourceDate is { } data ? $" ({RadarFormato.Data(data)})" : string.Empty;
        var detalhe = string.IsNullOrWhiteSpace(sinal.Detail) ? string.Empty : $" {sinal.Detail}.";

        return sinal.Code switch
        {
            RadarSignalCodes.BrakePadsOverdue =>
                $"Pastilhas de freio vencidas pelo plano preventivo{quando}.{detalhe} Medir espessura e conferir disco.",
            RadarSignalCodes.TimingBeltOverdue =>
                $"Correia dentada sem troca registrada ou vencida{quando}.{detalhe} Inspecionar correia, tensor e bomba d'água.",
            RadarSignalCodes.BrakeFluidOverdue =>
                $"Fluido de freio fora do prazo{quando}.{detalhe} Testar ponto de ebulição e verificar vazamento.",
            RadarSignalCodes.TiresWorn =>
                $"Pneu no limite de desgaste pelo checklist{quando}.{detalhe} Conferir TWI, pressão e alinhamento.",
            RadarSignalCodes.SafetyItemRejected =>
                $"Item de segurança não aprovado no orçamento anterior{quando}.{detalhe} Reapresentar com a inspeção atualizada.",
            RadarSignalCodes.SafetyChecklistReplace =>
                $"Checklist marcou item de segurança como \"trocar\"{quando}.{detalhe} Reavaliar antes de liberar o veículo.",
            RadarSignalCodes.OilOverdue =>
                $"Troca de óleo e filtro vencida{quando}.{detalhe} Conferir nível e vazamento no cárter.",
            RadarSignalCodes.FiltersOverdue =>
                $"Filtros vencidos pelo plano{quando}.{detalhe} Conferir ar, combustível e cabine.",
            RadarSignalCodes.SparkPlugsOverdue =>
                $"Velas de ignição vencidas{quando}.{detalhe} Avaliar bobinas e consumo.",
            RadarSignalCodes.BatteryAging =>
                $"Bateria com idade de troca{quando}.{detalhe} Testar carga, alternador e corrente de fuga.",
            RadarSignalCodes.GeneralInspectionOverdue =>
                $"Revisão geral vencida e sem OS no intervalo{quando}.{detalhe} Oferecer inspeção completa.",
            RadarSignalCodes.RecommendedItemRejected =>
                $"Serviço recomendado recusado no orçamento anterior{quando}.{detalhe} Retomar com o cliente.",
            RadarSignalCodes.CustomerReactivation =>
                $"Cliente com histórico e sem visita há mais de um ano{quando}.{detalhe} Oferecer revisão de retorno.",
            RadarSignalCodes.PlanDueSoon =>
                $"Item do plano preventivo perto do vencimento{quando}.{detalhe} Bom momento para agendar.",
            RadarSignalCodes.AlignmentOverdue =>
                $"Alinhamento/balanceamento vencidos{quando}.{detalhe} Conferir desgaste irregular nos pneus.",
            RadarSignalCodes.CoolantOverdue =>
                $"Fluido de arrefecimento vencido{quando}.{detalhe} Testar concentração e verificar mangueiras.",
            RadarSignalCodes.TransmissionFluidOverdue =>
                $"Óleo de câmbio automático/CVT vencido{quando}.{detalhe} Conferir nível e histórico de trancos.",
            RadarSignalCodes.NoRecordHighKm =>
                $"{sinal.Label} com {RadarFormato.KmAproximado(ctx.KmParaTexto)}.{detalhe} Vale inspecionar e registrar.",
            RadarSignalCodes.WarrantyExpiring =>
                $"Garantia vigente perto do fim{quando}.{detalhe} Oferecer checagem dentro da cobertura.",
            RadarSignalCodes.Seasonal =>
                $"{sinal.Label}.{detalhe} Item sazonal: a procura aumenta nas próximas semanas.",
            RadarSignalCodes.RelationshipTouch =>
                $"Sem contato nem OS há mais de 6 meses.{detalhe} Contato de relacionamento, sem oferta pesada.",
            RadarSignalCodes.MileageStale =>
                $"Odômetro sem atualização{quando}.{detalhe} Pedir o km atual para o plano voltar a valer.",
            RadarSignalCodes.ReviewRequest =>
                $"Cliente satisfeito e sem avaliação pública.{detalhe} Pedir avaliação no Google.",
            _ => $"{sinal.Label}.{detalhe}",
        };
    }

    /// <summary>
    /// Headline do fallback (IA.md §2): <c>"{familia} {ano} de {primeiroNome}: " + rótulos dos 2
    /// sinais de maior faixa em minúsculas</c>. Cortada no limite da coluna do banco.
    /// </summary>
    public static string Headline(RadarVeiculoContexto ctx, IReadOnlyList<RadarSignal> sinais)
    {
        var veiculo = Veiculo(ctx.Veiculo);
        var nome = RadarFormato.PrimeiroNome(ctx.Cliente.Name);

        var rotulos = sinais
            .Take(SinaisNaHeadline)
            .Select(s => Minusculo(s.Label))
            .ToList();

        var titulo = $"{veiculo} de {nome}: {RadarFormato.Juntar(rotulos)}";
        return titulo.Length <= RadarSuggestion.TamanhoHeadline
            ? titulo
            : titulo[..(RadarSuggestion.TamanhoHeadline - 1)].TrimEnd() + "…";
    }

    /// <summary>Corpo do fallback: uma frase por sinal (até 3), com data e km.</summary>
    public static string Body(RadarVeiculoContexto ctx, IReadOnlyList<RadarSignal> sinais)
    {
        var frases = sinais.Take(3).Select(s => FraseDoMecanico(s, ctx)).ToList();

        // "cerca de" é obrigatório quando o km é projeção (IA.md §2, pós-processamento).
        if (ctx.KmEstimado && ctx.KmProjetado is { } km)
            frases.Add($"Km projetado: cerca de {RadarFormato.KmAproximado(km)}.");

        return string.Join(" ", frases);
    }

    /// <summary>
    /// Mensagem ao cliente do fallback, SEM o rodapé de opt-out (o despachante anexa no envio, com
    /// o token do cliente). Mesma forma do prompt de IA.md §2: saudação, veículo, até 2 pontos em
    /// linguagem simples e uma pergunta curta para agendar.
    /// </summary>
    public static string MessagePreview(RadarVeiculoContexto ctx, IReadOnlyList<RadarSignal> sinais, string oficina)
    {
        var nome = RadarFormato.PrimeiroNome(ctx.Cliente.Name);
        var veiculo = Veiculo(ctx.Veiculo);
        var pontos = RadarFormato.Juntar(sinais.Take(PontosNaMensagem).Select(s => FraseDoCliente(s, ctx.Hoje)));

        // Dois emojis, o mesmo teto do texto de IA (RadarTextService.MaximoDeEmojis): a mensagem não
        // foi pedida pelo cliente, então tem de soar como um vizinho avisando, não como anúncio.
        var texto = $"Oi {nome}, aqui é da {oficina}! 🔧 Olhando o histórico do seu {veiculo}, {pontos}. " +
                    "Quer que a gente dê uma olhada? É só responder por aqui que a gente agenda. 🙂";

        return texto.Length <= RadarSuggestion.TamanhoMessagePreview
            ? texto
            : texto[..(RadarSuggestion.TamanhoMessagePreview - 1)].TrimEnd() + "…";
    }

    /// <summary>"Civic 2008" (família + ano do modelo), que é como o cliente chama o carro.</summary>
    public static string Veiculo(Vehicle veiculo)
    {
        var familia = string.IsNullOrWhiteSpace(veiculo.ModelFamily) ? veiculo.Model : veiculo.ModelFamily;
        if (string.IsNullOrWhiteSpace(familia)) familia = veiculo.Brand;
        return veiculo.ModelYear is { } ano ? $"{familia} {ano}" : familia;
    }

    /// <summary>Faixa em pt-BR para o prompt e para o chip ("Crítica", "Alta", "Média", "Baixa").</summary>
    public static string Faixa(RadarPriority faixa) => faixa switch
    {
        RadarPriority.Critical => "Crítica",
        RadarPriority.High => "Alta",
        RadarPriority.Medium => "Média",
        _ => "Baixa",
    };

    private static string Minusculo(string texto) => RadarFormato.ComecaMinusculo(texto);

    private static string Depois(string texto, string prefixo) =>
        texto.StartsWith(prefixo, StringComparison.OrdinalIgnoreCase) ? Minusculo(texto[prefixo.Length..]) : Minusculo(texto);
}
