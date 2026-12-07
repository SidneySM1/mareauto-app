using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Customers;
using MareAuto.Infrastructure.Services.Maintenance;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// A FILA do deck e as três decisões que não são Match: pular, adiar e "não se aplica"
/// (DOMINIO §5.4 item 3 e §5.5; RAD-03/RAD-05).
///
/// Duas ideias sustentam este serviço:
/// <list type="number">
///   <item><b>Pular é por usuário.</b> A recepção pular não tira a sugestão do comercial — por isso
///   <c>SkippedByUserIds</c> e não um status. Adiar e "não se aplica" valem para a oficina.</item>
///   <item><b>"Não se aplica" CORRIGE o dado.</b> Cada motivo tem consequência: registro declarado
///   com recálculo do plano, veículo vendido, ficha errada, opt-out de marketing. Sem isso o Radar
///   sugeriria a mesma coisa no mês seguinte e a equipe aprenderia a ignorar o deck — que é a única
///   forma real de matar esta funcionalidade.</item>
/// </list>
/// </summary>
public sealed class RadarQueueService
{
    /// <summary>Quantas Críticas o deck garante nas primeiras posições (DOMINIO §5.4 item 3).</summary>
    public const int CriticasNoTopo = 3;

    /// <summary>Opções de adiamento (RAD-05); 30 é o padrão da tela.</summary>
    public static readonly int[] DiasParaAdiar = [7, 30, 90];
    public const int DiasPadraoParaAdiar = 30;

    /// <summary>Janela do "Desfazer" do toast (TELAS §5.5), com folga para a rede.</summary>
    public static readonly TimeSpan JanelaDeDesfazer = TimeSpan.FromSeconds(15);

    /// <summary>Marcações seguidas no mesmo sinal que disparam <c>radar.rule_review</c>.</summary>
    public const int MarcacoesParaRevisarRegra = 3;

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceProvider _sp;
    private readonly ILogger<RadarQueueService> _logger;
    private readonly TimeProvider _relogio;

    public RadarQueueService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceProvider sp,
        ILogger<RadarQueueService> logger, TimeProvider? relogio = null)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _sp = sp;
        _logger = logger;
        _relogio = relogio ?? TimeProvider.System;
    }

    // ───────────────────────── Fila ─────────────────────────

    /// <summary>
    /// A fila na ordem deste usuário. As Críticas vêm na frente (por score), o resto embaralhado
    /// com semente <c>userId + dia</c> — então a ordem é estável durante o dia (rolar para cima e
    /// voltar mostra o mesmo cartão) e diferente entre pessoas (duas não trabalham a mesma ponta da
    /// lista ao mesmo tempo).
    /// </summary>
    public async Task<IReadOnlyList<RadarSuggestion>> FilaAsync(Guid tenantId, Guid? usuarioId,
        RadarFiltroDaFila filtro, DateOnly hoje, CancellationToken ct)
    {
        var agora = _relogio.GetUtcNow().UtcDateTime;

        var consulta = _db.RadarSuggestions.AsNoTracking()
            .Where(s => s.Status == RadarSuggestionStatus.Queued && s.ExpiresAt > agora);

        if (filtro.Prioridade is { } prioridade)
            consulta = consulta.Where(s => s.Priority == prioridade);

        var todas = await consulta.ToListAsync(ct);

        // "Pular é por usuário" é recortado em memória: o Guid[] é JSON/array no banco e filtrar por
        // ele em SQL amarraria a consulta a um provedor. A fila do dia tem dezenas de linhas.
        var minhas = todas.Where(s => s.PuladaPor(usuarioId) == filtro.IncluirPuladas).ToList();

        if (!string.IsNullOrWhiteSpace(filtro.Sinal))
            minhas = minhas.Where(s => s.CodigosDeSinal().Contains(filtro.Sinal, StringComparer.Ordinal)).ToList();

        return Ordenar(minhas, usuarioId, hoje);
    }

    /// <summary>Críticas por score na frente; o resto embaralhado de forma estável por usuário e dia.</summary>
    public static IReadOnlyList<RadarSuggestion> Ordenar(IReadOnlyList<RadarSuggestion> sugestoes,
        Guid? usuarioId, DateOnly hoje)
    {
        var semente = SementeDoDia(usuarioId, hoje);

        var criticas = sugestoes
            .Where(s => s.Priority == RadarPriority.Critical)
            .OrderByDescending(s => s.Score)
            .ThenBy(s => s.Id)
            .ToList();

        // Todas as Críticas vêm antes do resto, e não só três: com quatro freios vencidos na fila,
        // enterrar o quarto atrás de uma troca de óleo seria pior que repetir a regra ao pé da letra.
        var resto = sugestoes
            .Where(s => s.Priority != RadarPriority.Critical)
            .OrderBy(s => RadarScorer.Semente(semente, s.Id))
            .ToList();

        return [.. criticas, .. resto];
    }

    /// <summary>Guid determinístico de (usuário, dia) — a semente do embaralhamento do deck.</summary>
    public static Guid SementeDoDia(Guid? usuarioId, DateOnly dia)
    {
        Span<byte> bytes = stackalloc byte[16];
        (usuarioId ?? Guid.Empty).TryWriteBytes(bytes);
        var numero = dia.DayNumber;
        bytes[0] ^= (byte)(numero & 0xFF);
        bytes[1] ^= (byte)((numero >> 8) & 0xFF);
        bytes[2] ^= (byte)((numero >> 16) & 0xFF);
        return new Guid(bytes);
    }

    /// <summary>Contadores do cabeçalho do deck ("3 de 24 · 2 matches hoje").</summary>
    public async Task<RadarContadores> ContadoresAsync(Guid tenantId, Guid? usuarioId, DateTime inicioDoDiaUtc,
        CancellationToken ct)
    {
        var agora = _relogio.GetUtcNow().UtcDateTime;

        var ativas = await _db.RadarSuggestions.AsNoTracking()
            .Where(s => s.Status == RadarSuggestionStatus.Queued && s.ExpiresAt > agora)
            .Select(s => new { s.SkippedByUserIds, s.LastShownAt })
            .ToListAsync(ct);

        var matches = await _db.RadarSuggestions.AsNoTracking()
            .CountAsync(s => s.Status == RadarSuggestionStatus.Matched && s.DecidedAt >= inicioDoDiaUtc, ct);

        var puladas = usuarioId is { } id ? ativas.Count(s => s.SkippedByUserIds.Contains(id)) : 0;

        return new RadarContadores(
            ativas.Count - puladas,
            ativas.Count(s => s.LastShownAt >= inicioDoDiaUtc),
            matches,
            puladas);
    }

    /// <summary>
    /// Exibições em lote (API §14 <c>/exibida</c>). O front junta os eventos e manda de vez em
    /// quando: um POST por cartão rolado no celular do pátio gastaria dados do mecânico por nada.
    /// </summary>
    public async Task<bool> RegistrarExibicaoAsync(Guid tenantId, Guid sugestaoId, int vezes, CancellationToken ct)
    {
        var sugestao = await _db.RadarSuggestions.FirstOrDefaultAsync(s => s.Id == sugestaoId, ct);
        if (sugestao is null) return false;

        sugestao.RegistrarExibicao(_relogio.GetUtcNow().UtcDateTime, vezes);
        await _db.SaveChangesAsync(ct);
        return true;
    }

    // ───────────────────────── Pular ─────────────────────────

    /// <summary>Pular: só para este usuário, sem mexer no estado da sugestão.</summary>
    public async Task<RadarDecisao> PularAsync(Guid tenantId, Guid sugestaoId, Guid usuarioId, CancellationToken ct)
    {
        var sugestao = await _db.RadarSuggestions.FirstOrDefaultAsync(s => s.Id == sugestaoId, ct);
        if (sugestao is null) return RadarDecisao.NaoEncontrada;

        if (!sugestao.Pular(usuarioId)) return RadarDecisao.Sucesso(sugestao, _relogio.GetUtcNow().UtcDateTime, JanelaDeDesfazer);

        _log.Log(nameof(RadarSuggestion), sugestao.Id, "radar.pulada", new { porMim = true });
        await _db.SaveChangesAsync(ct);

        return RadarDecisao.Sucesso(sugestao, _relogio.GetUtcNow().UtcDateTime, JanelaDeDesfazer);
    }

    // ───────────────────────── Adiar ─────────────────────────

    /// <summary>Adiar 7/30/90 dias: vale para a oficina inteira (a sugestão sai do deck de todos).</summary>
    public async Task<RadarDecisao> AdiarAsync(Guid tenantId, Guid sugestaoId, int dias, Guid? usuarioId,
        CancellationToken ct)
    {
        var sugestao = await _db.RadarSuggestions.FirstOrDefaultAsync(s => s.Id == sugestaoId, ct);
        if (sugestao is null) return RadarDecisao.NaoEncontrada;
        if (!sugestao.PodeVirarMatch) return RadarDecisao.Invalida("sugestao_invalida", "ja_decidida");

        var escolhido = DiasParaAdiar.Contains(dias) ? dias : DiasPadraoParaAdiar;
        var agora = _relogio.GetUtcNow().UtcDateTime;

        sugestao.Status = RadarSuggestionStatus.Snoozed;
        sugestao.SnoozedUntil = agora.AddDays(escolhido);
        sugestao.DecidedById = usuarioId;
        sugestao.DecidedAt = agora;

        // A validade acompanha o adiamento: sem isto a sugestão voltaria a Queued já expirada e
        // desapareceria em silêncio, dando a impressão de que "adiar" apaga.
        if (sugestao.ExpiresAt <= sugestao.SnoozedUntil.Value)
            sugestao.ExpiresAt = sugestao.SnoozedUntil.Value.AddDays(Math.Max(sugestao.ExpiresAt.Subtract(sugestao.GeneratedAt).Days, 1));

        _log.Log(nameof(RadarSuggestion), sugestao.Id, "radar.adiada", new { dias = escolhido, volta = sugestao.SnoozedUntil });
        await _db.SaveChangesAsync(ct);

        return RadarDecisao.Sucesso(sugestao, agora, JanelaDeDesfazer);
    }

    // ───────────────────────── Não se aplica ─────────────────────────

    /// <summary>
    /// "Não se aplica" com motivo obrigatório (DOMINIO §5.5). O efeito de cada motivo é o que faz o
    /// Radar aprender; a sugestão mudar de estado é o menos importante aqui.
    /// </summary>
    public async Task<RadarDecisao> NaoSeAplicaAsync(Guid tenantId, Guid sugestaoId, NotApplicableReason motivo,
        string? detalhe, IReadOnlyList<RadarRegistroDeclarado>? registros, Guid? usuarioId, string? usuarioNome,
        CancellationToken ct)
    {
        var sugestao = await _db.RadarSuggestions.FirstOrDefaultAsync(s => s.Id == sugestaoId, ct);
        if (sugestao is null) return RadarDecisao.NaoEncontrada;
        if (!sugestao.PodeVirarMatch) return RadarDecisao.Invalida("sugestao_invalida", "ja_decidida");

        if (motivo == NotApplicableReason.Other && string.IsNullOrWhiteSpace(detalhe))
            return RadarDecisao.Invalida("validacao", "detalhe_obrigatorio");

        var agora = _relogio.GetUtcNow().UtcDateTime;

        sugestao.Status = RadarSuggestionStatus.NotApplicable;
        sugestao.NotApplicableReason = motivo;
        sugestao.NotApplicableNote = Cortar(detalhe, 500);
        sugestao.DecidedById = usuarioId;
        sugestao.DecidedAt = agora;

        var efeitos = await AplicarEfeitoAsync(sugestao, motivo, registros, usuarioId, ct);

        _log.Log(nameof(RadarSuggestion), sugestao.Id, "radar.nao_se_aplica",
            new { motivo = motivo.ToString(), detalhe = sugestao.NotApplicableNote, efeitos }, highlight: true);

        // O aprendizado (passo 13 do pipeline): três marcações seguidas no mesmo sinal viram pedido
        // de revisão do intervalo, porque o problema está na REGRA, não no cliente.
        var revisoes = await PublicarRevisaoDeRegraAsync(tenantId, sugestao, agora, ct);

        await _uow.CommitAsync(ct);

        return RadarDecisao.Sucesso(sugestao, agora, JanelaDeDesfazer) with { SinaisParaRevisar = revisoes };
    }

    /// <summary>Consequência de cada motivo — é aqui que o dado de origem é corrigido.</summary>
    private async Task<List<string>> AplicarEfeitoAsync(RadarSuggestion sugestao, NotApplicableReason motivo,
        IReadOnlyList<RadarRegistroDeclarado>? registros, Guid? usuarioId, CancellationToken ct)
    {
        var efeitos = new List<string>();

        switch (motivo)
        {
            case NotApplicableReason.DoneElsewhere:
            {
                // Serviço feito fora vira registro DECLARADO e o plano é recalculado: o item deixa de
                // estar vencido e o Radar não volta a oferecê-lo no mês que vem.
                var servico = _sp.GetService<IMaintenanceRecordService>();
                if (servico is null)
                {
                    efeitos.Add("manutencao_indisponivel");
                    break;
                }

                var pedidos = (registros is { Count: > 0 }
                        ? registros
                        : sugestao.Sinais()
                            .Where(s => s.MaintenanceTypeId is not null)
                            .Select(s => new RadarRegistroDeclarado(s.MaintenanceTypeId!.Value, null, null))
                            .ToList())
                    .ToList();

                foreach (var pedido in pedidos)
                {
                    await servico.RegistrarAsync(
                        sugestao.TenantId, sugestao.VehicleId, pedido.TipoId,
                        pedido.Data ?? DateOnly.FromDateTime(_relogio.GetUtcNow().UtcDateTime),
                        pedido.Km ?? sugestao.EstimatedKm,
                        RecordSource.Radar,
                        realizadoPor: "outra oficina",
                        observacao: "Informado no Radar: o cliente fez em outro lugar.",
                        descricao: null,
                        registradoPorId: usuarioId,
                        // Recalcula uma vez, no fim, em vez de uma por registro.
                        recalcular: false,
                        ct: ct);
                }

                if (pedidos.Count > 0)
                {
                    var calculadora = _sp.GetService<IMaintenancePlanCalculator>();
                    if (calculadora is not null)
                        await calculadora.RecalcularVeiculoAsync(sugestao.TenantId, sugestao.VehicleId, salvar: false, ct);
                }

                efeitos.Add($"registros_declarados:{pedidos.Count}");
                break;
            }

            case NotApplicableReason.VehicleSold:
            {
                var veiculo = await _db.Vehicles.FirstOrDefaultAsync(v => v.Id == sugestao.VehicleId, ct);
                if (veiculo is not null)
                {
                    veiculo.Status = VehicleStatus.Sold;
                    efeitos.Add("veiculo_vendido");
                }
                break;
            }

            case NotApplicableReason.WrongData:
                // Nada automático: a tela abre a ficha do veículo para a pessoa corrigir. O que o
                // sistema faz é parar de usar ESTES sinais por 180 dias (exclusão 6 de §5.1), e isso
                // já vem do próprio estado NotApplicable.
                efeitos.Add("sinais_descartados");
                break;

            case NotApplicableReason.CustomerDeclined:
            {
                var cliente = await _db.Customers.Include(c => c.Consents)
                    .FirstOrDefaultAsync(c => c.Id == sugestao.CustomerId, ct);
                if (cliente is not null)
                {
                    var consentimento = _sp.GetService<IConsentService>();
                    if (consentimento is not null)
                    {
                        consentimento.Revogar(cliente, marketing: true, transacional: false,
                            ConsentSource.Reception, "Cliente pediu para não receber sugestões (Radar).", usuarioId);
                    }
                    else
                    {
                        // Sem o módulo clientes registrado, ainda assim não se manda marketing.
                        cliente.WhatsAppMarketingAllowed = false;
                    }
                    efeitos.Add("marketing_revogado");
                }
                break;
            }

            case NotApplicableReason.Other:
            default:
                break;
        }

        return efeitos;
    }

    /// <summary>
    /// Conta "não se aplica" SEGUIDOS por código de sinal no tenant e publica
    /// <c>radar.rule_review</c> na terceira vez. "Seguidos" é literal: um Match depois da marcação
    /// zera a contagem daquele sinal, porque a regra voltou a acertar.
    /// </summary>
    private async Task<List<string>> PublicarRevisaoDeRegraAsync(Guid tenantId, RadarSuggestion sugestao,
        DateTime agora, CancellationToken ct)
    {
        var revisar = new List<string>();
        var codigos = sugestao.CodigosDeSinal();
        if (codigos.Count == 0) return revisar;

        // Só as decisões recentes interessam; 180 dias é a mesma janela do descarte por sinal.
        var limite = agora.AddDays(-RadarDataLoader.DiasDeSinalDescartado);

        var decididas = await _db.RadarSuggestions.AsNoTracking()
            .Where(s => s.DecidedAt != null && s.DecidedAt > limite
                        && (s.Status == RadarSuggestionStatus.NotApplicable || s.Status == RadarSuggestionStatus.Matched))
            .OrderByDescending(s => s.DecidedAt)
            .Select(s => new { s.Status, s.SignalsJson, s.Id })
            .ToListAsync(ct);

        foreach (var codigo in codigos)
        {
            // Começa em 1: a marcação de AGORA ainda não está no banco (o CommitAsync vem depois
            // desta contagem, de propósito — o evento precisa sair na mesma transação). Contar só o
            // que já está gravado deixaria a terceira marcação sem aviso, e o alerta só apareceria
            // na quarta. Foi assim que este teste nasceu vermelho.
            var seguidas = 1;

            foreach (var d in decididas)
            {
                if (d.Id == sugestao.Id) continue;   // a própria, caso já tenha sido gravada antes

                var codigosDaOutra = new RadarSuggestion { SignalsJson = d.SignalsJson }.CodigosDeSinal();
                if (!codigosDaOutra.Contains(codigo, StringComparer.Ordinal)) continue;

                if (d.Status == RadarSuggestionStatus.NotApplicable) seguidas++;
                else break;   // um Match no meio quebra a sequência
            }

            if (seguidas < MarcacoesParaRevisarRegra) continue;

            var sinal = sugestao.Sinais().First(s => s.Code == codigo);
            _db.AddEvent(new RadarRuleReviewEvent(tenantId, codigo, sinal.SourceLabel ?? sinal.Label,
                seguidas, sinal.MaintenanceTypeId));
            revisar.Add(codigo);

            _logger.LogInformation("Radar: sinal {Sinal} com {Vezes} \"não se aplica\" seguidos no tenant {TenantId}.",
                codigo, seguidas, tenantId);
        }

        return revisar;
    }

    // ───────────────────────── Desfazer ─────────────────────────

    /// <summary>
    /// "Desfazer" do toast (TELAS §5.5). Match NÃO se desfaz por aqui: já existe OS e, possivelmente,
    /// mensagem na fila — desfazer de verdade é cancelar a OS, que é outra ação, com rastro.
    /// </summary>
    public async Task<RadarDecisao> DesfazerAsync(Guid tenantId, Guid sugestaoId, Guid? usuarioId, CancellationToken ct)
    {
        var sugestao = await _db.RadarSuggestions.FirstOrDefaultAsync(s => s.Id == sugestaoId, ct);
        if (sugestao is null) return RadarDecisao.NaoEncontrada;

        var agora = _relogio.GetUtcNow().UtcDateTime;

        if (sugestao.Status == RadarSuggestionStatus.Matched)
            return RadarDecisao.Invalida("sugestao_invalida", "match_nao_desfaz");

        // Pular não tem hora gravada (é por usuário, não uma decisão da oficina) e desfazer é
        // sempre inofensivo: devolve o cartão a quem o pulou.
        if (sugestao.Status == RadarSuggestionStatus.Queued)
        {
            if (usuarioId is not { } id || !sugestao.DesfazerPular(id))
                return RadarDecisao.Invalida("sugestao_invalida", "nada_para_desfazer");

            _log.Log(nameof(RadarSuggestion), sugestao.Id, "radar.pular_desfeito");
            await _db.SaveChangesAsync(ct);
            return RadarDecisao.Sucesso(sugestao, agora, TimeSpan.Zero);
        }

        if (sugestao.DecidedAt is not { } decidida || agora - decidida > JanelaDeDesfazer)
            return RadarDecisao.Invalida("sugestao_invalida", "janela_encerrada");

        var motivoAnterior = sugestao.NotApplicableReason;
        await ReverterEfeitoAsync(sugestao, motivoAnterior, ct);

        sugestao.Status = RadarSuggestionStatus.Queued;
        sugestao.NotApplicableReason = null;
        sugestao.NotApplicableNote = null;
        sugestao.SnoozedUntil = null;
        sugestao.DecidedById = null;
        sugestao.DecidedAt = null;

        _log.Log(nameof(RadarSuggestion), sugestao.Id, "radar.decisao_desfeita",
            new { motivo = motivoAnterior?.ToString() });

        await _db.SaveChangesAsync(ct);
        return RadarDecisao.Sucesso(sugestao, agora, TimeSpan.Zero);
    }

    /// <summary>
    /// Desfaz o que o "não se aplica" mudou no mundo. É o par honesto de
    /// <see cref="AplicarEfeitoAsync"/>: sem isto, "Desfazer" devolveria o cartão ao deck mas
    /// deixaria o veículo marcado como vendido e o cliente sem marketing — pior que não ter o botão.
    /// </summary>
    private async Task ReverterEfeitoAsync(RadarSuggestion sugestao, NotApplicableReason? motivo, CancellationToken ct)
    {
        switch (motivo)
        {
            case NotApplicableReason.DoneElsewhere:
            {
                // Os registros criados por aqui são os únicos com Source=Radar deste veículo dentro
                // da janela de desfazer, então dá para removê-los sem ambiguidade.
                var limite = (sugestao.DecidedAt ?? _relogio.GetUtcNow().UtcDateTime) - JanelaDeDesfazer;
                var criados = await _db.MaintenanceRecords
                    .Where(r => r.VehicleId == sugestao.VehicleId && r.Source == RecordSource.Radar && r.CreatedAt >= limite)
                    .ToListAsync(ct);

                if (criados.Count > 0)
                {
                    _db.MaintenanceRecords.RemoveRange(criados);
                    var calculadora = _sp.GetService<IMaintenancePlanCalculator>();
                    if (calculadora is not null)
                    {
                        await _db.SaveChangesAsync(ct);
                        await calculadora.RecalcularVeiculoAsync(sugestao.TenantId, sugestao.VehicleId, salvar: false, ct);
                    }
                }
                break;
            }

            case NotApplicableReason.VehicleSold:
            {
                var veiculo = await _db.Vehicles.FirstOrDefaultAsync(v => v.Id == sugestao.VehicleId, ct);
                if (veiculo is { Status: VehicleStatus.Sold }) veiculo.Status = VehicleStatus.Active;
                break;
            }

            case NotApplicableReason.CustomerDeclined:
            {
                var cliente = await _db.Customers.Include(c => c.Consents)
                    .FirstOrDefaultAsync(c => c.Id == sugestao.CustomerId, ct);
                if (cliente is null) break;

                var consentimento = _sp.GetService<IConsentService>();
                if (consentimento is not null)
                {
                    consentimento.Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Marketing, concedido: true,
                        ConsentSource.Reception, "Desfeito no Radar em até 15 s.", sugestao.DecidedById);
                }
                else
                {
                    cliente.WhatsAppMarketingAllowed = true;
                }
                break;
            }

            default:
                break;
        }
    }

    // ───────────────────────── Validades (jobs) ─────────────────────────

    /// <summary>
    /// Passo 2 do pipeline: expira as <c>Queued</c> vencidas e devolve as <c>Snoozed</c> que
    /// venceram — estas voltam a <c>Queued</c> só se ainda forem elegíveis; senão viram
    /// <c>Expired</c>, para não ressuscitar sugestão de carro que já está na oficina.
    /// </summary>
    public async Task<RadarValidades> AplicarValidadesAsync(Guid tenantId, CancellationToken ct)
    {
        var agora = _relogio.GetUtcNow().UtcDateTime;

        var expiradas = await _db.RadarSuggestions
            .Where(s => s.Status == RadarSuggestionStatus.Queued && s.ExpiresAt <= agora)
            .ToListAsync(ct);

        foreach (var sugestao in expiradas)
            sugestao.Status = RadarSuggestionStatus.Expired;

        var vencidasDeAdiamento = await _db.RadarSuggestions
            .Where(s => s.Status == RadarSuggestionStatus.Snoozed && s.SnoozedUntil != null && s.SnoozedUntil <= agora)
            .ToListAsync(ct);

        var voltaram = 0;
        foreach (var sugestao in vencidasDeAdiamento)
        {
            var elegivel = await AindaElegivelAsync(sugestao, agora, ct);
            if (elegivel && sugestao.ExpiresAt > agora)
            {
                sugestao.Status = RadarSuggestionStatus.Queued;
                sugestao.SnoozedUntil = null;
                sugestao.DecidedAt = null;
                sugestao.DecidedById = null;
                voltaram++;
            }
            else
            {
                sugestao.Status = RadarSuggestionStatus.Expired;
            }
        }

        if (expiradas.Count > 0 || vencidasDeAdiamento.Count > 0)
            await _db.SaveChangesAsync(ct);

        return new RadarValidades(expiradas.Count, voltaram, vencidasDeAdiamento.Count - voltaram);
    }

    /// <summary>
    /// Revalidação de DOMINIO §5.5, usada no retorno de adiamento e no Match: veículo ativo, não
    /// excluído, cliente ativo e sem OS aberta nem agendamento futuro.
    /// </summary>
    public async Task<bool> AindaElegivelAsync(RadarSuggestion sugestao, DateTime agora, CancellationToken ct)
    {
        var veiculo = await _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == sugestao.VehicleId, ct);
        if (veiculo is null || veiculo.Status != VehicleStatus.Active || veiculo.RadarExcluded) return false;

        var cliente = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == sugestao.CustomerId, ct);
        if (cliente is null || !cliente.IsActive) return false;

        var hoje = DateOnly.FromDateTime(agora);

        var osAberta = await _db.ServiceOrders.AsNoTracking().AnyAsync(
            o => o.VehicleId == sugestao.VehicleId
                 && o.Status != ServiceOrderStatus.Delivered
                 && o.Status != ServiceOrderStatus.Cancelled, ct);
        if (osAberta) return false;

        var agendado = await _db.Appointments.AsNoTracking().AnyAsync(
            a => a.VehicleId == sugestao.VehicleId && a.Date >= hoje
                 && (a.Status == AppointmentStatus.Scheduled || a.Status == AppointmentStatus.Confirmed), ct);

        return !agendado;
    }

    /// <summary>
    /// Sinais com 3+ "não se aplica" seguidos (<c>GET /api/radar/regras/alertas</c>). É a mesma
    /// contagem que dispara o evento, só que agregada para a tela de Manutenção.
    /// </summary>
    public async Task<IReadOnlyList<RadarAlertaDeRegra>> AlertasDeRegraAsync(Guid tenantId, CancellationToken ct)
    {
        var agora = _relogio.GetUtcNow().UtcDateTime;
        var limite = agora.AddDays(-RadarDataLoader.DiasDeSinalDescartado);

        var decididas = await _db.RadarSuggestions.AsNoTracking()
            .Where(s => s.DecidedAt != null && s.DecidedAt > limite
                        && (s.Status == RadarSuggestionStatus.NotApplicable || s.Status == RadarSuggestionStatus.Matched))
            .OrderByDescending(s => s.DecidedAt)
            .Select(s => new { s.Status, s.SignalsJson, s.NotApplicableReason, s.DecidedAt })
            .ToListAsync(ct);

        var alertas = new List<RadarAlertaDeRegra>();

        foreach (var codigo in RadarSignalCodes.Todos)
        {
            var seguidas = 0;
            DateTime? ultima = null;
            var motivos = new List<string>();
            Guid? tipoId = null;

            foreach (var d in decididas)
            {
                var sugestao = new RadarSuggestion { SignalsJson = d.SignalsJson };
                if (!sugestao.CodigosDeSinal().Contains(codigo, StringComparer.Ordinal)) continue;

                if (d.Status != RadarSuggestionStatus.NotApplicable) break;

                seguidas++;
                ultima ??= d.DecidedAt;
                if (d.NotApplicableReason is { } motivo && !motivos.Contains(motivo.ToString()))
                    motivos.Add(motivo.ToString());
                tipoId ??= sugestao.Sinais().FirstOrDefault(s => s.Code == codigo)?.MaintenanceTypeId;
            }

            if (seguidas >= MarcacoesParaRevisarRegra)
                alertas.Add(new RadarAlertaDeRegra(codigo, seguidas, ultima, motivos, tipoId));
        }

        return alertas.OrderByDescending(a => a.Vezes).ToList();
    }

    private static string? Cortar(string? texto, int limite) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Length <= limite ? texto.Trim() : texto[..limite].Trim();
}

/// <summary>Filtros do painel esquerdo do desktop (API §14 <c>GET /fila</c>).</summary>
/// <param name="Prioridade">Faixa (<c>Critical|High|Medium|Low</c>).</param>
/// <param name="Sinal">Código de sinal de DOMINIO §5.2.</param>
/// <param name="IncluirPuladas">true devolve SÓ as que o usuário pulou ("Ver as que pulei").</param>
public sealed record RadarFiltroDaFila(RadarPriority? Prioridade = null, string? Sinal = null, bool IncluirPuladas = false);

/// <summary>Contadores do cabeçalho do deck.</summary>
/// <param name="TotalHoje">Sugestões na fila visíveis para este usuário.</param>
/// <param name="VistosHoje">Quantas ele já viu hoje.</param>
/// <param name="MatchesHoje">Matches da oficina hoje.</param>
/// <param name="PuladasHoje">Quantas ele pulou e estão na fila ("Ver as que pulei").</param>
public sealed record RadarContadores(int TotalHoje, int VistosHoje, int MatchesHoje, int PuladasHoje);

/// <summary>Registro declarado pedido no "já fiz em outro lugar" (mini-form por sinal).</summary>
public sealed record RadarRegistroDeclarado(Guid TipoId, DateOnly? Data, int? Km);

/// <summary>Resultado de pular/adiar/não se aplica/desfazer.</summary>
/// <param name="Ok">Deu certo.</param>
/// <param name="Sugestao">Sugestão depois da decisão.</param>
/// <param name="DesfazerAte">Até quando o botão "Desfazer" vale.</param>
/// <param name="Code">Código de erro de API §24 quando não deu.</param>
/// <param name="Motivo">Motivo técnico do erro (corpo do 409).</param>
/// <param name="SinaisParaRevisar">Sinais que acabaram de atingir 3 marcações seguidas.</param>
public sealed record RadarDecisao(
    bool Ok,
    RadarSuggestion? Sugestao,
    DateTime? DesfazerAte,
    string? Code = null,
    string? Motivo = null,
    IReadOnlyList<string>? SinaisParaRevisar = null)
{
    public static readonly RadarDecisao NaoEncontrada = new(false, null, null, "nao_encontrado");

    public static RadarDecisao Sucesso(RadarSuggestion sugestao, DateTime agora, TimeSpan janela) =>
        new(true, sugestao, janela > TimeSpan.Zero ? agora.Add(janela) : null);

    public static RadarDecisao Invalida(string code, string motivo) => new(false, null, null, code, motivo);
}

/// <summary>O que a passada de validades fez.</summary>
public sealed record RadarValidades(int Expiradas, int Voltaram, int ExpiradasDoAdiamento);

/// <summary>Sinal com 3+ "não se aplica" seguidos (API §14 <c>/regras/alertas</c>).</summary>
public sealed record RadarAlertaDeRegra(string Sinal, int Vezes, DateTime? UltimaEm, IReadOnlyList<string> Motivos,
    Guid? TipoManutencaoId);
