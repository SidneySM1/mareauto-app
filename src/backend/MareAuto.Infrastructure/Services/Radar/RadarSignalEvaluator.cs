using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// As 23 regras do Radar (DOMINIO §5.2). Função PURA sobre <see cref="RadarVeiculoContexto"/>:
/// nenhuma consulta, nenhum relógio escondido, nenhuma IA. É de propósito — a prioridade, a
/// elegibilidade e a evidência do Radar precisam ser explicáveis ao dono da oficina quando ele
/// perguntar "por que isso apareceu?", e precisam ser testáveis sinal por sinal.
///
/// Cada sinal devolve <see cref="RadarSignal"/> com ORIGEM (<c>sourceEntityType</c>,
/// <c>sourceEntityId</c>, <c>sourceDate</c>) — é o que o chip de evidência abre no cartão. Sinal
/// sem origem é palpite, e palpite com cara de sistema é como se perde a confiança da equipe.
///
/// Ordem de saída: faixa (Crítica primeiro) e, dentro da faixa, a ordem dos códigos em
/// <see cref="RadarSignalCodes.Todos"/> — estável, para o texto e os testes não dependerem de sorte.
/// </summary>
public sealed class RadarSignalEvaluator
{
    /// <summary>Teto de sinais por sugestão: o cartão mostra 4 chips e a IA recebe os fatos que couberem.</summary>
    public const int MaximoDeSinais = 6;

    /// <summary>Teto do <c>no_record_high_km</c> na mesma sugestão (DOMINIO §5.2).</summary>
    public const int MaximoSemRegistroAltoKm = 2;

    /// <summary>Dias mínimos desde a recusa para ela virar sinal (DOMINIO §5.2).</summary>
    public const int DiasParaRecusaVirarSinal = 30;

    /// <summary>Idade da bateria que acende o sinal.</summary>
    public const int MesesDeBateria = 36;

    /// <summary>Correia dentada sem registro: km ou idade que já justificam inspeção.</summary>
    public const int KmDaCorreiaSemRegistro = 60_000;
    public const int AnosDaCorreiaSemRegistro = 5;

    /// <summary>Janela do aviso de garantia vencendo (igual à do módulo garantia).</summary>
    public const int DiasDeGarantiaVencendo = 15;

    /// <summary>Sem visita há mais de 12 meses = cliente para reativar.</summary>
    public const int MesesParaReativacao = 12;

    /// <summary>Sem nenhum contato há mais de 6 meses = toque de relacionamento.</summary>
    public const int MesesSemContato = 6;

    /// <summary>Odômetro sem atualização há mais de 6 meses.</summary>
    public const int MesesDeKmParado = 6;

    /// <summary>Data de contato anterior a isto é dado inválido, não histórico antigo.</summary>
    public const int AnoMinimoDeContato = 1990;

    /// <summary>Período padrão de chuva (dez–mar) para palhetas e pneus — DOMINIO §5.2 "configurável".</summary>
    public static readonly int[] MesesDeChuva = [12, 1, 2, 3];

    /// <summary>Ar-condicionado antes do calor: setembro a novembro.</summary>
    public static readonly int[] MesesDeArCondicionado = [9, 10, 11];

    /// <summary>Inspeção do cilindro de GNV: a cada 12 meses.</summary>
    public const int MesesDeInspecaoGnv = 12;

    /// <summary>
    /// Avalia o veículo e devolve os sinais, já ordenados e com os descartados por "não se aplica"
    /// (exclusão 6 de DOMINIO §5.1) removidos. Lista vazia = o veículo não entra no lote.
    /// </summary>
    public IReadOnlyList<RadarSignal> Avaliar(RadarVeiculoContexto ctx)
    {
        var sinais = new List<RadarSignal>(12);

        // ── Crítica ──────────────────────────────────────────────────────────
        Adicionar(sinais, PastilhasVencidas(ctx));
        Adicionar(sinais, CorreiaDentada(ctx));
        Adicionar(sinais, FluidoDeFreio(ctx));
        Adicionar(sinais, PneuGasto(ctx));
        Adicionar(sinais, ItemDeSegurancaRecusado(ctx));
        Adicionar(sinais, ChecklistDeSegurancaParaTrocar(ctx));

        // ── Alta ─────────────────────────────────────────────────────────────
        Adicionar(sinais, OleoVencido(ctx));
        Adicionar(sinais, FiltrosVencidos(ctx));
        Adicionar(sinais, VelasVencidas(ctx));
        Adicionar(sinais, BateriaVelha(ctx));
        Adicionar(sinais, RevisaoGeralVencida(ctx));
        Adicionar(sinais, ItemRecomendadoRecusado(ctx));
        Adicionar(sinais, ClienteParaReativar(ctx));

        // ── Média ────────────────────────────────────────────────────────────
        Adicionar(sinais, PlanoPertoDeVencer(ctx));
        Adicionar(sinais, AlinhamentoVencido(ctx));
        Adicionar(sinais, ArrefecimentoVencido(ctx));
        Adicionar(sinais, CambioVencido(ctx));
        foreach (var sinal in SemRegistroComKmAlto(ctx)) Adicionar(sinais, sinal);
        Adicionar(sinais, GarantiaVencendo(ctx));
        Adicionar(sinais, Sazonal(ctx));

        // ── Baixa ────────────────────────────────────────────────────────────
        // `relationship_touch` só existe quando NÃO há nada acima (DOMINIO §5.2).
        if (sinais.Count == 0) Adicionar(sinais, ToqueDeRelacionamento(ctx));
        Adicionar(sinais, KmParado(ctx));
        Adicionar(sinais, PedidoDeAvaliacao(ctx));

        return sinais
            .Where(s => !ctx.SinaisDescartados.Contains(s.Code))
            .OrderBy(s => s.Priority)
            .ThenBy(s => OrdemDoCodigo(s.Code))
            .Take(MaximoDeSinais)
            .Select(s => s.Normalizado())
            .ToList();
    }

    private static void Adicionar(List<RadarSignal> sinais, RadarSignal? sinal)
    {
        if (sinal is not null) sinais.Add(sinal);
    }

    private static int OrdemDoCodigo(string codigo)
    {
        var i = RadarSignalCodes.Todos.ToList().IndexOf(codigo);
        return i < 0 ? int.MaxValue : i;
    }

    // ───────────────────────── Crítica ─────────────────────────

    /// <summary>
    /// <c>brake_pads_overdue</c>: plano de pastilhas vencido, OU checklist de um item de pastilha
    /// pedindo atenção/troca sem registro posterior. Freio é o sinal mais importante do Radar.
    /// </summary>
    private static RadarSignal? PastilhasVencidas(RadarVeiculoContexto ctx)
    {
        var plano = ctx.Plano(MaintenanceTypeCodes.BrakePads);
        if (plano is { Vencido: true })
            return DoPlano(RadarSignalCodes.BrakePadsOverdue, plano, ctx, "Pastilhas de freio vencidas");

        var item = ctx.Checklists
            .Where(c => c.PedeAtencao && c.CodigoDoTipo == MaintenanceTypeCodes.BrakePads)
            .FirstOrDefault(c => !ctx.CobertoDepois(c.TipoId, c.Data));

        return item is null
            ? null
            : new RadarSignal(
                RadarSignalCodes.BrakePadsOverdue,
                RadarPriority.Critical,
                item.PedeTroca ? "Pastilhas para trocar" : "Pastilhas com atenção",
                item.Evidencia(),
                nameof(ChecklistResult), item.ResultadoId, item.Data, item.TipoId, $"OS #{item.OsNumero}");
    }

    /// <summary>
    /// <c>timing_belt_overdue</c>: só para veículo que PODE ter correia dentada
    /// (<c>HasTimingBelt != false</c>); vencida, ou sem registro com km ≥ 60.000 / idade ≥ 5 anos.
    /// Correia estourada é motor aberto — é por isso que "sem registro" já basta aqui.
    /// </summary>
    private static RadarSignal? CorreiaDentada(RadarVeiculoContexto ctx)
    {
        if (ctx.Veiculo.HasTimingBelt == false) return null;

        var plano = ctx.Plano(MaintenanceTypeCodes.TimingBelt);
        if (plano is null) return null;

        if (plano.Vencido)
            return DoPlano(RadarSignalCodes.TimingBeltOverdue, plano, ctx, "Correia dentada vencida");

        if (!plano.SemRegistro) return null;

        var idade = ctx.Veiculo.ModelYear is { } ano ? ctx.Hoje.Year - ano : (int?)null;
        var kmAlto = ctx.KmParaTexto >= KmDaCorreiaSemRegistro;
        var velho = idade >= AnosDaCorreiaSemRegistro;
        if (!kmAlto && !velho) return null;

        var detalhe = kmAlto
            ? $"sem registro com {RadarFormato.KmAproximado(ctx.KmParaTexto)}"
            : $"sem registro em veículo de {idade} anos";

        return new RadarSignal(
            RadarSignalCodes.TimingBeltOverdue, RadarPriority.Critical,
            "Sem registro da correia dentada", detalhe,
            nameof(MaintenancePlan), plano.PlanoId, plano.UltimaEm, plano.TipoId, plano.Nome);
    }

    /// <summary><c>brake_fluid_overdue</c>: vencido, ou sem registro em veículo com ≥ 2 OS entregues.</summary>
    private static RadarSignal? FluidoDeFreio(RadarVeiculoContexto ctx)
    {
        var plano = ctx.Plano(MaintenanceTypeCodes.BrakeFluid);
        if (plano is null) return null;

        if (plano.Vencido)
            return DoPlano(RadarSignalCodes.BrakeFluidOverdue, plano, ctx, "Fluido de freio vencido");

        if (plano.SemRegistro && ctx.OsEntregues.Count >= 2)
            return new RadarSignal(
                RadarSignalCodes.BrakeFluidOverdue, RadarPriority.Critical,
                "Sem registro do fluido de freio", "nenhuma troca registrada na oficina",
                nameof(MaintenancePlan), plano.PlanoId, null, plano.TipoId, plano.Nome);

        return null;
    }

    /// <summary><c>tires_worn</c>: checklist de pneu <c>Replace</c> (ou TWI no limite) sem troca posterior.</summary>
    private static RadarSignal? PneuGasto(RadarVeiculoContexto ctx)
    {
        var item = ctx.Checklists
            .Where(c => c.PedeTroca && (c.CodigoDoTipo == MaintenanceTypeCodes.Tires || c.TwiOk == false))
            .FirstOrDefault(c => !ctx.CobertoDepois(c.TipoId, c.Data));

        return item is null
            ? null
            : new RadarSignal(
                RadarSignalCodes.TiresWorn, RadarPriority.Critical,
                item.TwiOk == false ? "Pneu no limite do TWI" : "Pneu para trocar",
                item.Evidencia(),
                nameof(ChecklistResult), item.ResultadoId, item.Data, item.TipoId, $"OS #{item.OsNumero}");
    }

    /// <summary>
    /// <c>safety_item_rejected</c>: item de SEGURANÇA recusado/adiado/pulado há ≥ 30 dias e não
    /// coberto depois. É a sugestão de maior valor do Radar: o cliente já ouviu o diagnóstico, já
    /// sabe o preço, e disse "depois".
    /// </summary>
    private static RadarSignal? ItemDeSegurancaRecusado(RadarVeiculoContexto ctx) =>
        Recusado(ctx, Urgency.Safety, RadarSignalCodes.SafetyItemRejected, RadarPriority.Critical,
            "Item de segurança recusado");

    /// <summary><c>safety_checklist_replace</c>: qualquer <c>Replace</c> em item de criticidade Segurança.</summary>
    private static RadarSignal? ChecklistDeSegurancaParaTrocar(RadarVeiculoContexto ctx)
    {
        var item = ctx.Checklists
            .Where(c => c.Estado == ChecklistState.Replace && c.Criticidade == MaintenanceCriticality.Safety)
            .Where(c => c.CodigoDoTipo != MaintenanceTypeCodes.BrakePads && c.CodigoDoTipo != MaintenanceTypeCodes.Tires)
            .FirstOrDefault(c => !ctx.CobertoDepois(c.TipoId, c.Data));

        return item is null
            ? null
            : new RadarSignal(
                RadarSignalCodes.SafetyChecklistReplace, RadarPriority.Critical,
                $"{item.Rotulo}: trocar", item.Evidencia(),
                nameof(ChecklistResult), item.ResultadoId, item.Data, item.TipoId, $"OS #{item.OsNumero}");
    }

    // ───────────────────────── Alta ─────────────────────────

    /// <summary><c>oil_overdue</c>: óleo ou filtro de óleo vencido — o pão com manteiga da oficina.</summary>
    private static RadarSignal? OleoVencido(RadarVeiculoContexto ctx)
    {
        var plano = ctx.PlanosDe(MaintenanceTypeCodes.OilChange, MaintenanceTypeCodes.OilFilter)
            .FirstOrDefault(p => p.Vencido);
        if (plano is null) return null;

        var rotulo = plano.UltimaEm is { } data
            ? $"Último óleo {RadarFormato.TempoDesde(data, ctx.Hoje)}"
            : "Troca de óleo vencida";

        return DoPlano(RadarSignalCodes.OilOverdue, plano, ctx, rotulo);
    }

    /// <summary><c>filters_overdue</c>: ar, combustível ou ar-condicionado (cabine) vencidos.</summary>
    private static RadarSignal? FiltrosVencidos(RadarVeiculoContexto ctx)
    {
        var vencidos = ctx
            .PlanosDe(MaintenanceTypeCodes.AirFilter, MaintenanceTypeCodes.FuelFilter, MaintenanceTypeCodes.CabinFilter)
            .Where(p => p.Vencido)
            .ToList();
        if (vencidos.Count == 0) return null;

        var plano = vencidos[0];
        var rotulo = vencidos.Count == 1 ? $"{plano.Nome} vencido" : $"{vencidos.Count} filtros vencidos";
        return DoPlano(RadarSignalCodes.FiltersOverdue, plano, ctx, rotulo);
    }

    /// <summary><c>spark_plugs_overdue</c>: velas vencidas (não faz sentido em Diesel nem Elétrico).</summary>
    private static RadarSignal? VelasVencidas(RadarVeiculoContexto ctx)
    {
        if (ctx.Veiculo.FuelType is FuelType.Diesel or FuelType.Electric) return null;

        var plano = ctx.Plano(MaintenanceTypeCodes.SparkPlugs);
        return plano is { Vencido: true }
            ? DoPlano(RadarSignalCodes.SparkPlugsOverdue, plano, ctx, "Velas de ignição vencidas")
            : null;
    }

    /// <summary><c>battery_aging</c>: ≥ 36 meses da última troca, ou checklist de bateria pedindo atenção.</summary>
    private static RadarSignal? BateriaVelha(RadarVeiculoContexto ctx)
    {
        var plano = ctx.Plano(MaintenanceTypeCodes.Battery);
        if (plano?.UltimaEm is { } troca)
        {
            var meses = RadarFormato.MesesEntre(troca, ctx.Hoje);
            if (meses >= MesesDeBateria)
                return new RadarSignal(
                    RadarSignalCodes.BatteryAging, RadarPriority.High,
                    $"Bateria com {meses} meses", $"última troca em {RadarFormato.Data(troca)}",
                    nameof(MaintenancePlan), plano.PlanoId, troca, plano.TipoId, plano.Nome);
        }

        var item = ctx.Checklists
            .Where(c => c.PedeAtencao && c.CodigoDoTipo == MaintenanceTypeCodes.Battery)
            .FirstOrDefault(c => !ctx.CobertoDepois(c.TipoId, c.Data));

        return item is null
            ? null
            : new RadarSignal(
                RadarSignalCodes.BatteryAging, RadarPriority.High,
                "Bateria com atenção no checklist", item.Evidencia(),
                nameof(ChecklistResult), item.ResultadoId, item.Data, item.TipoId, $"OS #{item.OsNumero}");
    }

    /// <summary>
    /// <c>general_inspection_overdue</c>: revisão geral vencida E nenhuma OS entregue dentro do
    /// intervalo. A segunda metade importa: quem passou por aqui no mês passado não precisa ouvir
    /// "está na hora da revisão".
    /// </summary>
    private static RadarSignal? RevisaoGeralVencida(RadarVeiculoContexto ctx)
    {
        var plano = ctx.Plano(MaintenanceTypeCodes.GeneralInspection);
        if (plano is not { Vencido: true }) return null;

        var meses = plano.IntervaloMeses ?? 12;
        if (ctx.OsEntregueDesde(ctx.Hoje.AddMonths(-meses))) return null;

        return DoPlano(RadarSignalCodes.GeneralInspectionOverdue, plano, ctx, "Revisão geral vencida");
    }

    /// <summary><c>recommended_item_rejected</c>: item recomendado recusado há ≥ 30 dias, não coberto.</summary>
    private static RadarSignal? ItemRecomendadoRecusado(RadarVeiculoContexto ctx) =>
        Recusado(ctx, Urgency.Recommended, RadarSignalCodes.RecommendedItemRejected, RadarPriority.High,
            "Serviço recomendado recusado");

    /// <summary><c>customer_reactivation</c>: ≥ 2 OS entregues e nenhuma visita há mais de 12 meses.</summary>
    private static RadarSignal? ClienteParaReativar(RadarVeiculoContexto ctx)
    {
        if (ctx.OsEntregues.Count < 2) return null;

        var ultima = ctx.Cliente.LastVisitAt is { } visita
            ? DateOnly.FromDateTime(visita)
            : ctx.OsEntregues.Max(o => o.EntregueEm);

        var meses = RadarFormato.MesesEntre(ultima, ctx.Hoje);
        if (meses <= MesesParaReativacao) return null;

        var os = ctx.OsEntregues.OrderByDescending(o => o.EntregueEm).First();
        return new RadarSignal(
            RadarSignalCodes.CustomerReactivation, RadarPriority.High,
            $"Sem visita {RadarFormato.TempoDesde(ultima, ctx.Hoje)}",
            $"{ctx.OsEntregues.Count} serviços na oficina; último em {RadarFormato.Data(ultima)}",
            nameof(ServiceOrder), os.Id, ultima, null, $"OS #{os.Numero}");
    }

    // ───────────────────────── Média ─────────────────────────

    /// <summary><c>plan_due_soon</c>: qualquer item do plano perto do vencimento.</summary>
    private static RadarSignal? PlanoPertoDeVencer(RadarVeiculoContexto ctx)
    {
        var plano = ctx.Planos
            .Where(p => p.PertoDeVencer)
            .OrderBy(p => p.Criticidade)
            .ThenBy(p => p.ProximoEm ?? DateOnly.MaxValue)
            .FirstOrDefault();

        return plano is null
            ? null
            : DoPlano(RadarSignalCodes.PlanDueSoon, plano, ctx, $"{plano.Nome} perto do prazo", RadarPriority.Medium);
    }

    /// <summary><c>alignment_overdue</c>: alinhamento, balanceamento ou rodízio vencidos.</summary>
    private static RadarSignal? AlinhamentoVencido(RadarVeiculoContexto ctx)
    {
        var plano = ctx
            .PlanosDe(MaintenanceTypeCodes.Alignment, MaintenanceTypeCodes.Balancing, MaintenanceTypeCodes.TireRotation)
            .FirstOrDefault(p => p.Vencido);

        return plano is null
            ? null
            : DoPlano(RadarSignalCodes.AlignmentOverdue, plano, ctx, $"{plano.Nome} vencido", RadarPriority.Medium);
    }

    /// <summary><c>coolant_overdue</c>: fluido de arrefecimento vencido.</summary>
    private static RadarSignal? ArrefecimentoVencido(RadarVeiculoContexto ctx)
    {
        var plano = ctx.Plano(MaintenanceTypeCodes.Coolant);
        return plano is { Vencido: true }
            ? DoPlano(RadarSignalCodes.CoolantOverdue, plano, ctx, "Água do radiador vencida", RadarPriority.Medium)
            : null;
    }

    /// <summary><c>transmission_fluid_overdue</c>: óleo de câmbio vencido (só automático/CVT).</summary>
    private static RadarSignal? CambioVencido(RadarVeiculoContexto ctx)
    {
        if (ctx.Veiculo.Transmission is not (Transmission.Automatic or Transmission.Cvt)) return null;

        var plano = ctx.Plano(MaintenanceTypeCodes.TransmissionFluid);
        return plano is { Vencido: true }
            ? DoPlano(RadarSignalCodes.TransmissionFluidOverdue, plano, ctx, "Óleo do câmbio vencido", RadarPriority.Medium)
            : null;
    }

    /// <summary>
    /// <c>no_record_high_km</c>: tipo com intervalo em km, sem registro nenhum, e km projetado ≥ 2×
    /// o intervalo. Máximo 2 por sugestão — a lista inteira de "sem registro" de um carro de 15 anos
    /// afogaria o cartão e não ajudaria ninguém a vender nada.
    /// </summary>
    private static IEnumerable<RadarSignal> SemRegistroComKmAlto(RadarVeiculoContexto ctx)
    {
        var km = ctx.KmParaTexto;
        if (km <= 0) yield break;

        var candidatos = ctx.Planos
            .Where(p => p.SemRegistro && p.IntervaloKm is > 0 && km >= p.IntervaloKm * 2)
            // A correia dentada tem sinal próprio (crítico): não repetir aqui.
            .Where(p => p.Codigo != MaintenanceTypeCodes.TimingBelt)
            .OrderBy(p => p.Criticidade)
            .ThenByDescending(p => km / (double)(p.IntervaloKm ?? 1))
            .Take(MaximoSemRegistroAltoKm);

        foreach (var plano in candidatos)
        {
            yield return new RadarSignal(
                RadarSignalCodes.NoRecordHighKm, RadarPriority.Medium,
                $"Sem registro de {RadarFormato.ComecaMinusculo(plano.Nome)}",
                $"{RadarFormato.KmAproximado(km)} e nenhuma execução registrada",
                nameof(MaintenancePlan), plano.PlanoId, null, plano.TipoId, plano.Nome);
        }
    }

    /// <summary><c>warranty_expiring</c>: garantia vigente vencendo em ≤ 15 dias.</summary>
    private static RadarSignal? GarantiaVencendo(RadarVeiculoContexto ctx)
    {
        var garantia = ctx.Garantias
            .Where(g => g.DiasParaVencer >= 0 && g.DiasParaVencer <= DiasDeGarantiaVencendo)
            .OrderBy(g => g.DiasParaVencer)
            .FirstOrDefault();

        return garantia is null
            ? null
            : new RadarSignal(
                RadarSignalCodes.WarrantyExpiring, RadarPriority.Medium,
                $"Garantia vence em {garantia.DiasParaVencer} dias", garantia.Descricao,
                nameof(ServiceWarranty), garantia.Id, garantia.Fim, null, "Garantia");
    }

    /// <summary>
    /// <c>seasonal</c>: ar-condicionado antes do calor (set–nov), palhetas/pneus no período de chuva
    /// (dez–mar) e inspeção do cilindro de GNV a cada 12 meses. Sazonal só entra quando o item
    /// NÃO foi feito dentro da própria temporada — senão o carro que fez revisão do ar em outubro
    /// ouviria a mesma oferta em novembro.
    /// </summary>
    private static RadarSignal? Sazonal(RadarVeiculoContexto ctx)
    {
        var mes = ctx.Hoje.Month;

        if (ctx.Veiculo.FuelType == FuelType.Cng)
        {
            var gnv = ctx.Plano(MaintenanceTypeCodes.CngInspection);
            if (gnv is not null)
            {
                var meses = gnv.UltimaEm is { } data ? RadarFormato.MesesEntre(data, ctx.Hoje) : int.MaxValue;
                if (meses >= MesesDeInspecaoGnv)
                    return new RadarSignal(
                        RadarSignalCodes.Seasonal, RadarPriority.Medium,
                        "Inspeção do cilindro de GNV",
                        gnv.UltimaEm is { } d ? $"última em {RadarFormato.Data(d)}" : "sem registro",
                        nameof(MaintenancePlan), gnv.PlanoId, gnv.UltimaEm, gnv.TipoId, gnv.Nome);
            }
        }

        if (MesesDeArCondicionado.Contains(mes))
        {
            var ar = ctx.Plano(MaintenanceTypeCodes.AcService);
            if (ar is not null && !FeitoNaTemporada(ctx, ar, MesesDeArCondicionado))
                return new RadarSignal(
                    RadarSignalCodes.Seasonal, RadarPriority.Medium,
                    "Ar-condicionado antes do calor",
                    ar.UltimaEm is { } d ? $"última revisão em {RadarFormato.Data(d)}" : "sem registro de revisão",
                    nameof(MaintenancePlan), ar.PlanoId, ar.UltimaEm, ar.TipoId, ar.Nome);
        }

        if (MesesDeChuva.Contains(mes))
        {
            var palhetas = ctx.Plano(MaintenanceTypeCodes.Wipers);
            if (palhetas is not null && !FeitoNaTemporada(ctx, palhetas, MesesDeChuva))
                return new RadarSignal(
                    RadarSignalCodes.Seasonal, RadarPriority.Medium,
                    "Palhetas antes das chuvas",
                    palhetas.UltimaEm is { } d ? $"última troca em {RadarFormato.Data(d)}" : "sem registro de troca",
                    nameof(MaintenancePlan), palhetas.PlanoId, palhetas.UltimaEm, palhetas.TipoId, palhetas.Nome);
        }

        return null;
    }

    /// <summary>O item foi executado dentro desta temporada (nos últimos meses da janela)?</summary>
    private static bool FeitoNaTemporada(RadarVeiculoContexto ctx, RadarPlanoDoVeiculo plano, int[] mesesDaTemporada)
    {
        if (plano.UltimaEm is not { } ultima) return false;
        var meses = RadarFormato.MesesEntre(ultima, ctx.Hoje);
        return meses < mesesDaTemporada.Length;
    }

    // ───────────────────────── Baixa ─────────────────────────

    /// <summary><c>relationship_touch</c>: nenhum contato há mais de 6 meses e nenhum sinal acima.</summary>
    private static RadarSignal? ToqueDeRelacionamento(RadarVeiculoContexto ctx)
    {
        var ultimo = ctx.UltimoContatoEm
                     ?? (ctx.OsEntregues.Count > 0 ? ctx.OsEntregues.Max(o => o.EntregueEm) : null);

        // Sem data NENHUMA de contato o sinal não existe: "nunca falamos com este cliente" não é a
        // mesma coisa que "faz 7 meses". E a trava do ano protege contra data de valor padrão
        // (01/01/0001) vinda de um dicionário de tipo de valor — defeito que já aconteceu aqui.
        if (ultimo is not { } data || data.Year < AnoMinimoDeContato) return null;

        var meses = RadarFormato.MesesEntre(data, ctx.Hoje);
        if (meses <= MesesSemContato) return null;

        return new RadarSignal(
            RadarSignalCodes.RelationshipTouch, RadarPriority.Low,
            $"Sem contato {RadarFormato.TempoDesde(data, ctx.Hoje)}",
            $"último contato em {RadarFormato.Data(data)}",
            nameof(Customer), ctx.Cliente.Id, data, null, "Cliente");
    }

    /// <summary><c>mileage_stale</c>: odômetro sem atualização há mais de 6 meses (pede o km atual).</summary>
    private static RadarSignal? KmParado(RadarVeiculoContexto ctx)
    {
        if (ctx.Veiculo.MileageUpdatedAt is not { } atualizado) return null;

        var data = DateOnly.FromDateTime(atualizado);
        var meses = RadarFormato.MesesEntre(data, ctx.Hoje);
        if (meses <= MesesDeKmParado) return null;

        return new RadarSignal(
            RadarSignalCodes.MileageStale, RadarPriority.Low,
            $"Km sem atualizar {RadarFormato.TempoDesde(data, ctx.Hoje)}",
            $"{RadarFormato.Km(ctx.Veiculo.CurrentMileage)} em {RadarFormato.Data(data)}",
            nameof(Vehicle), ctx.Veiculo.Id, data, null, "Veículo");
    }

    /// <summary><c>review_request</c>: NPS ≥ 9 nos últimos 60 dias, sem link mostrado e com Google configurado.</summary>
    private static RadarSignal? PedidoDeAvaliacao(RadarVeiculoContexto ctx)
    {
        if (!ctx.PedidoDeAvaliacaoPendente || !ctx.GoogleReviewConfigurado) return null;
        if (ctx.NotaRecente is not { } nota || nota < 9) return null;

        return new RadarSignal(
            RadarSignalCodes.ReviewRequest, RadarPriority.Low,
            $"Deu nota {nota} e não avaliou", "pedir avaliação no Google",
            nameof(SatisfactionSurvey), ctx.Cliente.Id, null, null, "Pesquisa");
    }

    // ───────────────────────── Auxiliares ─────────────────────────

    /// <summary>Sinal a partir de um item do plano preventivo, com a evidência do plano.</summary>
    private static RadarSignal DoPlano(string codigo, RadarPlanoDoVeiculo plano, RadarVeiculoContexto ctx,
        string rotulo, RadarPriority? faixa = null)
    {
        var detalhe = plano.UltimaEm is { } data || plano.UltimoKm is not null
            ? $"{(plano.UltimoKm is { } km ? RadarFormato.Km(km) : "sem km")}" +
              $"{(plano.UltimaEm is { } d ? $" em {RadarFormato.Data(d)}" : string.Empty)}" +
              $" · {plano.Situacao(ctx.Hoje, ctx.KmProjetado)}"
            : plano.Situacao(ctx.Hoje, ctx.KmProjetado);

        return new RadarSignal(
            codigo,
            faixa ?? RadarSignalCodes.Faixa(codigo),
            rotulo,
            detalhe,
            nameof(MaintenancePlan),
            plano.PlanoId,
            plano.UltimaEm,
            plano.TipoId,
            plano.Nome);
    }

    /// <summary>
    /// Recusa que virou sinal: urgência pedida, ≥ 30 dias, e sem registro do mesmo tipo depois da
    /// decisão. Sem o "coberto depois" o Radar insistiria num serviço que o cliente já fez.
    /// </summary>
    private static RadarSignal? Recusado(RadarVeiculoContexto ctx, Urgency urgencia, string codigo,
        RadarPriority faixa, string rotuloPadrao)
    {
        var limite = ctx.Hoje.AddDays(-DiasParaRecusaVirarSinal);

        var item = ctx.ItensRecusados
            .Where(i => i.Urgencia == urgencia && i.Data <= limite)
            .Where(i => !ctx.CobertoDepois(i.TipoId, i.Data))
            .Where(i => i.TipoId is null || !ctx.OsEntregueDesdeCobrindo(i))
            .OrderByDescending(i => i.Data)
            .FirstOrDefault();

        if (item is null) return null;

        var rotulo = item.Descricao.Length is > 0 and <= RadarSignal.TamanhoDoRotulo
            ? item.Descricao
            : rotuloPadrao;

        return new RadarSignal(
            codigo, faixa, rotulo,
            $"OS #{item.OsNumero}, {RadarFormato.Data(item.Data)} · {(item.Situacao == ApprovalStatus.Rejected ? "recusado" : "adiado")}",
            nameof(QuoteItem), item.ItemId, item.Data, item.TipoId, $"OS #{item.OsNumero}");
    }
}

/// <summary>
/// Extensão de leitura usada só pela regra de recusa: "houve OS entregue depois da decisão que
/// cobriu este tipo?". Fica fora do contexto porque é a única regra que combina as duas listas.
/// </summary>
internal static class RadarContextoExtensions
{
    public static bool OsEntregueDesdeCobrindo(this RadarVeiculoContexto ctx, RadarItemRecusado item) =>
        item.TipoId is { } tipoId
        && ctx.Registros.Any(r => r.TipoId == tipoId && r.RealizadoEm > item.Data);
}
