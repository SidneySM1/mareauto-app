using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.Quotes;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// O MATCH (IA.md §9 passo 11; RAD-04): a única ação do Radar que fala com o cliente. Tudo numa
/// transação — OS em <c>Contact</c>, rascunho de orçamento com os itens marcados, mensagem na fila
/// de envio, notificação para a fila de atendimento, sugestão marcada e <c>ActivityLog</c> com o
/// texto final.
///
/// <b>Revalida no servidor, sempre.</b> O cartão pode estar aberto no celular há dez minutos: nesse
/// tempo o cliente pode ter ligado, o carro pode ter entrado no pátio e outro atendente pode ter
/// dado match. Confiar no que a tela mandou criaria OS duplicada e mensagem repetida — então as
/// pré-condições de DOMINIO §5.5 são conferidas aqui, e a falha volta como
/// <c>409 sugestao_invalida</c> com o motivo, que a tela traduz em ação ("Abrir OS #1240").
///
/// <b>A mensagem vai por EVENTO, não por INSERT direto no outbox.</b> O despachante anexa o rodapé
/// de opt-out com o token do cliente, confere consentimento e janela de envio e aplica o teto
/// semanal de marketing. Escrever a linha do outbox na mão aqui pularia as quatro coisas.
/// </summary>
public sealed class RadarMatchService
{
    /// <summary>Filas de atendimento possíveis (API §7.0 decisão 8).</summary>
    public static readonly UserRole[] FilasPermitidas = [UserRole.Receptionist, UserRole.Sales];

    private readonly AppDbContext _db;
    private readonly IServiceOrderService _os;
    private readonly RadarQueueService _fila;
    private readonly RadarDataLoader _dados;
    private readonly RadarTextService _textos;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IPublicLinkTokens _tokens;
    private readonly IConfiguration _cfg;
    private readonly IServiceProvider _sp;
    private readonly ILogger<RadarMatchService> _logger;
    private readonly TimeProvider _relogio;

    /// <summary>
    /// Link público da OS para a mensagem do Match. Vem do <c>IServiceProvider</c> e não do
    /// construtor porque <c>OsLinks</c> é registrado pelo módulo <c>os</c>, e este serviço já
    /// resolve outras dependências assim. <c>null</c> sem o módulo ou sem chave de assinatura — e
    /// aí a mensagem sai como saía antes, sem o endereço.
    /// </summary>
    private string? LinkDaOs(ServiceOrder os)
    {
        try { return _sp.GetService<OsLinks>()?.Acompanhamento(os); }
        catch { return null; }
    }

    public RadarMatchService(AppDbContext db, IServiceOrderService os, RadarQueueService fila,
        RadarDataLoader dados, RadarTextService textos, IUnitOfWork uow, IActivityLogger log,
        IPublicLinkTokens tokens, IConfiguration cfg, IServiceProvider sp,
        ILogger<RadarMatchService> logger, TimeProvider? relogio = null)
    {
        _db = db;
        _os = os;
        _fila = fila;
        _dados = dados;
        _textos = textos;
        _uow = uow;
        _log = log;
        _tokens = tokens;
        _cfg = cfg;
        _sp = sp;
        _logger = logger;
        _relogio = relogio ?? TimeProvider.System;
    }

    // ───────────────────────── Prévia ─────────────────────────

    /// <summary>
    /// O que o <c>MatchSheet</c> mostra antes de enviar (API §14 <c>GET /previa</c>): a mensagem com
    /// as variáveis resolvidas e o rodapé de opt-out, o destinatário, os itens sugeridos com preço,
    /// as filas, os responsáveis, os modelos de mensagem e os bloqueios.
    /// </summary>
    public async Task<RadarPrevia?> PreviaAsync(Guid tenantId, Guid sugestaoId, CancellationToken ct)
    {
        var sugestao = await _db.RadarSuggestions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sugestaoId, ct);
        if (sugestao is null) return null;

        var cliente = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == sugestao.CustomerId, ct);
        var settings = await SettingsAsync(tenantId, ct);
        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);

        var servicos = await ServicosAsync(sugestao.SuggestedServiceIds, ct);

        var responsaveis = await _db.AppUsers.AsNoTracking()
            .Where(u => u.IsActive && FilasPermitidas.Contains(u.Role))
            .OrderBy(u => u.Name)
            .Select(u => new RadarResponsavel(u.Id, u.Name, u.Role))
            .ToListAsync(ct);

        var rodape = RodapeDeOptOut(cliente, tenant);
        var modelos = await ModelosAsync(tenantId, sugestao, cliente, tenant, ct);

        var bloqueios = new List<string>();
        var osAberta = await OsAbertaAsync(sugestao.VehicleId, ct);
        if (osAberta is not null) bloqueios.Add("os_aberta");
        if (!sugestao.PodeVirarMatch) bloqueios.Add("ja_decidida");

        // Consentimento DE AGORA, não o `Sendable` gravado na geração (que é histórico — ver a
        // propriedade). Com o `&& sugestao.Sendable` que havia aqui, cliente que AUTORIZOU depois do
        // lote da madrugada continuava aparecendo como não-enviável, e a prévia discordava do
        // despachante na outra direção. Uma verdade só, pela mesma regra do envio.
        var enviavel = cliente is { IsActive: true } && cliente.PodeReceberWhatsApp(marketing: true);

        return new RadarPrevia(
            sugestao,
            sugestao.MessagePreview,
            rodape,
            cliente,
            servicos,
            responsaveis,
            modelos,
            bloqueios,
            enviavel,
            await ProximaJanelaAsync(tenantId, settings, tenant?.Timezone, ct),
            settings.RadarDefaultQueueRole,
            osAberta?.Id,
            osAberta?.Number);
    }

    /// <summary>
    /// Regenera a mensagem com outro tom (IA-R2). Não grava nada: a tela decide se usa o texto novo,
    /// e o que vale é o que a pessoa aprovar no <c>POST /match</c>.
    /// </summary>
    public async Task<RadarRegeneracao> RegenerarAsync(Guid tenantId, Guid sugestaoId, string tom,
        string? mensagemAtual, CancellationToken ct)
    {
        var sugestao = await _db.RadarSuggestions.AsNoTracking().FirstOrDefaultAsync(s => s.Id == sugestaoId, ct);
        if (sugestao is null) return new RadarRegeneracao(false, mensagemAtual ?? string.Empty, "nao_encontrado");

        var settings = await SettingsAsync(tenantId, ct);
        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        var hoje = DateOnly.FromDateTime(FusoHorario.ParaLocal(_relogio.GetUtcNow().UtcDateTime, tenant?.Timezone));

        var ctx = await _dados.CarregarUmAsync(tenantId, sugestao.VehicleId, hoje, settings, ct);
        if (ctx is null) return new RadarRegeneracao(false, mensagemAtual ?? sugestao.MessagePreview, "nao_encontrado");

        var sinais = sugestao.Sinais();
        var servicos = (await ServicosAsync(sugestao.SuggestedServiceIds, ct))
            .Select(s => new RadarServicoSugerido(s.Id, s.Nome, s.Preco, null))
            .ToList();

        var candidato = new RadarCandidato(ctx, sinais,
            new RadarPontuacao(sugestao.Score, sugestao.Priority, 0, 0, 0, 0, 0, 0, 0, null, []), servicos);

        return await _textos.RegenerarAsync(candidato, tenantId, tenant?.NomeExibicao ?? "a oficina", tom,
            mensagemAtual ?? sugestao.MessagePreview, sugestao.Id, ct);
    }

    // ───────────────────────── Match ─────────────────────────

    /// <summary>
    /// Fecha o Match. Devolve <see cref="RadarMatchResultado.Erro"/> preenchido (sem exceção) quando
    /// a revalidação reprova — a tela precisa do motivo para oferecer a saída certa.
    /// </summary>
    public async Task<RadarMatchResultado> MatchAsync(RadarPedidoDeMatch pedido, CancellationToken ct)
    {
        var sugestao = await _db.RadarSuggestions.FirstOrDefaultAsync(s => s.Id == pedido.SugestaoId, ct);
        if (sugestao is null) return RadarMatchResultado.Falha("nao_encontrado", "Sugestão não encontrada.");

        if (!sugestao.PodeVirarMatch)
            return RadarMatchResultado.Invalida("ja_decidida",
                "Esta sugestão já foi decidida. Atualize o Radar para ver a fila de agora.");

        var mensagem = (pedido.Mensagem ?? sugestao.MessagePreview).Trim();
        if (mensagem.Length > RadarSuggestion.TamanhoMensagemFinal)
            return RadarMatchResultado.Falha("mensagem_longa",
                $"Mensagem com mais de {RadarSuggestion.TamanhoMensagemFinal} caracteres.");

        var agora = _relogio.GetUtcNow().UtcDateTime;
        if (!await _fila.AindaElegivelAsync(sugestao, agora, ct))
        {
            var aberta = await OsAbertaAsync(sugestao.VehicleId, ct);
            return aberta is not null
                ? RadarMatchResultado.Invalida("os_aberta",
                    $"Este veículo já tem a OS #{aberta.Number} aberta. Abra a OS existente.", aberta.Id, aberta.Number)
                : RadarMatchResultado.Invalida("nao_elegivel",
                    "Esta sugestão não vale mais: o veículo ou o cliente mudou de situação.");
        }

        var cliente = await _db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == sugestao.CustomerId, ct);
        if (cliente is null) return RadarMatchResultado.Invalida("cliente_invalido", "Cliente não encontrado.");

        var settings = await SettingsAsync(sugestao.TenantId, ct);
        var fila = pedido.FilaPapel is { } papel && FilasPermitidas.Contains(papel)
            ? papel
            : settings.RadarDefaultQueueRole;

        var avisos = new List<string>();

        // Consentimento conferido AQUI e não só na geração: o cliente pode ter respondido SAIR entre
        // o lote da madrugada e o Match. Sem consentimento o atendimento continua (é um telefonema),
        // mas nenhuma mensagem é enfileirada.
        var podeEnviar = pedido.EnviarMensagem && cliente.PodeReceberWhatsApp(marketing: true);
        if (pedido.EnviarMensagem && !podeEnviar) avisos.Add("sem_consentimento");

        var propria = _db.Database.CurrentTransaction is null && _db.Database.IsRelational();
        var tx = propria ? await _db.Database.BeginTransactionAsync(ct) : null;

        try
        {
            // 1) OS em Contact (T01) pela porta do módulo `os`: histórico, ActivityLog e
            //    service_order.contact_opened saem de lá, não daqui.
            var criacao = await _os.CriarEmContatoAsync(new NovaOsEmContato(
                sugestao.TenantId,
                sugestao.CustomerId,
                sugestao.VehicleId,
                Queixa(sugestao),
                ServiceOrderOrigin.Radar,
                fila,
                pedido.ResponsavelId,
                sugestao.Id,
                BranchId: null,
                AtorId: pedido.AtorId,
                AtorNome: pedido.AtorNome,
                AtorPapel: pedido.AtorPapel), ct);

            if (!criacao.Ok || criacao.Os is null)
            {
                if (tx is not null) await tx.RollbackAsync(CancellationToken.None);
                var erro = criacao.Erro;
                return erro?.Code == Erros.OsAbertaParaVeiculo
                    ? RadarMatchResultado.Invalida("os_aberta", erro.Mensagem, erro.OsId, erro.OsNumero)
                    : RadarMatchResultado.Falha(erro?.Code ?? "os_nao_disponivel",
                        erro?.Mensagem ?? "Não foi possível abrir o atendimento agora.");
            }

            var os = criacao.Os;

            // 2) Rascunho de orçamento com os itens marcados (Source=Radar). O módulo `orcamento` é
            //    quem sabe montar linha e somar total; sem ele registrado, a aba cria o rascunho na
            //    primeira visita e nada se perde.
            var itens = await RascunhoDeOrcamentoAsync(sugestao, os, pedido, ct);

            // 3) "Agendar já": cria o Appointment e promove a OS a Scheduled (T01 → T04) na MESMA
            //    transação — a mesma regra do `osId` de POST /api/agenda.
            Guid? agendamentoId = null;
            if (pedido.Agendamento is { } agenda)
                agendamentoId = await AgendarAsync(sugestao, os, agenda, pedido, ct);

            // 4) A mensagem ao cliente (o despachante anexa o opt-out e respeita janela/consentimento).
            if (podeEnviar)
            {
                _db.AddEvent(new RadarMatchedEvent(
                    sugestao.TenantId, sugestao.Id, sugestao.CustomerId, mensagem,
                    RadarFallbackTexts.Veiculo(await VeiculoAsync(sugestao.VehicleId, ct)),
                    os.Id, os.Number, pedido.AtorId, LinkDaOs(os)));
            }

            // 5) A sugestão sai da fila de todo mundo.
            sugestao.Status = RadarSuggestionStatus.Matched;
            sugestao.DecidedById = pedido.AtorId;
            sugestao.DecidedAt = agora;
            sugestao.ServiceOrderId = os.Id;
            sugestao.FinalMessage = podeEnviar ? mensagem : null;

            _log.Log(sugestao.TenantId, pedido.AtorId, pedido.AtorNome ?? ActivityLogger.AtorSistema,
                nameof(RadarSuggestion), sugestao.Id, "radar.match",
                new
                {
                    osId = os.Id,
                    osNumero = os.Number,
                    fila = fila.ToString(),
                    responsavelId = pedido.ResponsavelId,
                    enviou = podeEnviar,
                    // O TEXTO FINAL fica no log: é o que o cliente recebeu, e é o que se consulta
                    // quando ele responde "vocês me mandaram outra coisa".
                    mensagem = podeEnviar ? mensagem : null,
                    itens,
                    agendamentoId,
                    avisos,
                },
                highlight: true);

            await _uow.CommitAsync(ct);

            // 6) O id da mensagem só existe depois do despacho (o despachante grava o outbox dentro
            //    do CommitAsync). Guardar aqui liga a sugestão à linha da fila de envio, que é o que
            //    a tela usa para dizer "sai às 08:00" e o funil usa para medir resposta.
            var outbox = podeEnviar ? await MensagemDoMatchAsync(sugestao.Id, ct) : null;
            if (outbox is not null)
            {
                sugestao.OutboxMessageId = outbox.Id;
                await _db.SaveChangesAsync(ct);
            }

            if (tx is not null) await tx.CommitAsync(ct);

            _logger.LogInformation("Radar: match da sugestão {Sugestao} → OS #{Numero} (fila {Fila}, envio {Envio}).",
                sugestao.Id, os.Number, fila, podeEnviar);

            return new RadarMatchResultado(true, sugestao, os, outbox, agendamentoId, avisos, null);
        }
        catch
        {
            if (tx is not null) await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            if (tx is not null) await tx.DisposeAsync();
        }
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>
    /// Queixa da OS: a headline da sugestão, que é o resumo do motivo do contato nas palavras do
    /// sistema. A recepção vê "Civic 2008 de Sidney: hora do óleo…" ao abrir a OS, em vez de vazio.
    /// </summary>
    private static string Queixa(RadarSuggestion sugestao) =>
        string.IsNullOrWhiteSpace(sugestao.Headline) ? "Contato do Radar" : sugestao.Headline;

    private async Task<Vehicle> VeiculoAsync(Guid vehicleId, CancellationToken ct) =>
        await _db.Vehicles.AsNoTracking().FirstOrDefaultAsync(v => v.Id == vehicleId, ct) ?? new Vehicle();

    private async Task<ServiceOrder?> OsAbertaAsync(Guid vehicleId, CancellationToken ct) =>
        await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.VehicleId == vehicleId
                        && o.Status != ServiceOrderStatus.Delivered
                        && o.Status != ServiceOrderStatus.Cancelled)
            .OrderByDescending(o => o.CreatedAt)
            .FirstOrDefaultAsync(ct);

    private async Task<TenantSettings> SettingsAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new TenantSettings { TenantId = tenantId };

    private async Task<List<RadarServicoDaPrevia>> ServicosAsync(Guid[] ids, CancellationToken ct)
    {
        if (ids.Length == 0) return [];

        return await _db.ServiceCatalogItems.AsNoTracking()
            .Where(s => ids.Contains(s.Id))
            .Select(s => new RadarServicoDaPrevia(s.Id, s.Name, s.Price))
            .ToListAsync(ct);
    }

    /// <summary>
    /// Itens do rascunho. Em <c>Contact</c> o orçamento é uma ESTIMATIVA (RN-19): ainda não há carro
    /// na rampa, e é esse o campo que o módulo `orcamento` usa para não prometer preço fechado.
    /// </summary>
    private async Task<int> RascunhoDeOrcamentoAsync(RadarSuggestion sugestao, ServiceOrder os,
        RadarPedidoDeMatch pedido, CancellationToken ct)
    {
        var escolhidos = (pedido.ServicoIds is { Count: > 0 } ? pedido.ServicoIds : sugestao.SuggestedServiceIds)
            .Distinct()
            .ToList();
        if (escolhidos.Count == 0) return 0;

        var orcamento = _sp.GetService<QuoteService>();
        if (orcamento is null)
        {
            _logger.LogInformation("Radar: módulo de orçamento não registrado; a OS #{Numero} nasce sem rascunho.", os.Number);
            return 0;
        }

        var criacao = await orcamento.CriarAsync(
            new QuoteService.CriarOrcamento(sugestao.TenantId, os.Id, Estimativa: true, pedido.AtorId, pedido.AtorNome), ct);
        if (criacao.Quote is null) return 0;

        var criados = 0;
        foreach (var servicoId in escolhidos)
        {
            var resultado = await orcamento.AdicionarItensAsync(sugestao.TenantId, os.Id,
                new QuoteService.NovoItem(
                    Tipo: QuoteItemType.Labor,
                    ServicoId: servicoId,
                    Urgencia: UrgenciaDoServico(sugestao, servicoId),
                    Origem: QuoteItemSource.Radar),
                pedido.AtorId, pedido.AtorNome, rowVersion: null, ct);

            if (resultado.Ok) criados += resultado.Itens.Count;
            else _logger.LogInformation("Radar: item {Servico} não entrou no rascunho ({Code}).", servicoId, resultado.Erro?.Code);
        }

        return criados;
    }

    /// <summary>
    /// A urgência do item vem da FAIXA do sinal que o trouxe: pastilha de freio entra como
    /// <c>Safety</c>, troca de óleo como <c>Recommended</c>. É o que faz a recusa virar sinal
    /// crítico depois (DOMINIO §5.2 <c>safety_item_rejected</c>).
    /// </summary>
    private static Urgency UrgenciaDoServico(RadarSuggestion sugestao, Guid servicoId) =>
        sugestao.Priority == RadarPriority.Critical ? Urgency.Safety : Urgency.Recommended;

    /// <summary>
    /// "Agendar já": cria o <c>Appointment</c> e aplica T04 na OS que acabou de nascer. O
    /// agendamento é entidade do módulo <c>agenda</c>; a transição é do módulo <c>os</c>. O Radar só
    /// costura os dois na mesma transação.
    /// </summary>
    private async Task<Guid?> AgendarAsync(RadarSuggestion sugestao, ServiceOrder os,
        RadarAgendamentoDoMatch agenda, RadarPedidoDeMatch pedido, CancellationToken ct)
    {
        var duracao = agenda.Minutos is > 0 ? agenda.Minutos!.Value : 60;

        var agendamento = new Appointment
        {
            TenantId = sugestao.TenantId,
            CustomerId = sugestao.CustomerId,
            VehicleId = sugestao.VehicleId,
            ServiceOrderId = os.Id,
            Date = agenda.Data,
            StartTime = agenda.Hora,
            EndTime = agenda.Hora.AddMinutes(duracao),
            Status = AppointmentStatus.Scheduled,
            Reason = Queixa(sugestao),
            ServiceCatalogItemIds = sugestao.SuggestedServiceIds,
            EstimatedMinutes = duracao,
            Source = AppointmentSource.Radar,
            BayId = agenda.BaiaId,
            MechanicId = agenda.MecanicoId,
        };

        _db.Appointments.Add(agendamento);

        var promocao = await _os.GarantirOsAgendadaAsync(new OsDeAgendamento(
            sugestao.TenantId,
            agendamento.Id,
            sugestao.CustomerId,
            sugestao.VehicleId,
            OsId: os.Id,
            Queixa: Queixa(sugestao),
            PrazoPrometido: null,
            MecanicoId: agenda.MecanicoId,
            BaiaId: agenda.BaiaId,
            Origem: ServiceOrderOrigin.Radar,
            BranchId: null,
            AtorId: pedido.AtorId,
            AtorNome: pedido.AtorNome,
            AtorPapel: pedido.AtorPapel), ct);

        if (promocao.Ok) return agendamento.Id;

        _logger.LogWarning("Radar: agendamento do match recusado ({Code}); a OS #{Numero} fica em Contato.",
            promocao.Erro?.Code, os.Number);
        _db.Appointments.Remove(agendamento);
        return null;
    }

    /// <summary>A linha do outbox que o despachante acabou de criar para esta sugestão.</summary>
    private async Task<OutboxMessage?> MensagemDoMatchAsync(Guid sugestaoId, CancellationToken ct) =>
        await _db.OutboxMessages.AsNoTracking()
            .Where(m => m.EventKey == RadarEventKeys.Matched
                        && m.EntityType == RadarEventKeys.EntidadeSugestao
                        && m.EntityId == sugestaoId)
            .OrderByDescending(m => m.CreatedAt)
            .FirstOrDefaultAsync(ct);

    /// <summary>
    /// Rodapé de opt-out exatamente como vai sair, montado com o token do cliente. A tela mostra
    /// este texto FIXO abaixo do campo editável — a pessoa precisa saber o que o cliente vai ler,
    /// mas não pode apagar a saída (marketing sem opt-out derruba o número da oficina).
    /// </summary>
    public string RodapeDeOptOut(Customer? cliente, Tenant? tenant)
    {
        if (cliente is null) return string.Empty;
        var baseUrl = (_cfg["App:BaseUrl"] ?? string.Empty).TrimEnd('/');
        var token = _tokens.Create(PublicLinkScopes.OptOut, cliente.Id, cliente.PublicTokenVersion);
        return $"Para não receber sugestões: {baseUrl}/p/optout/{token}";
    }

    /// <summary>
    /// Modelos de mensagem do evento <c>radar.matched</c> já resolvidos (o "Usar modelo" do sheet).
    /// Vem daqui, e não da tela de Mensagens, porque o atendente não tem
    /// <c>mensagens.templates</c> — e não deveria precisar para escolher um texto pronto.
    /// </summary>
    private async Task<List<RadarModeloDeMensagem>> ModelosAsync(Guid tenantId, RadarSuggestion sugestao,
        Customer? cliente, Tenant? tenant, CancellationToken ct)
    {
        // NIVEIS §1.4 — "pode usar modelo de mensagem próprio". A chave vem do nível (ou do Cliente+)
        // já resolvida pelo melhor-dos-dois, e o modelo dela entra PRIMEIRO na lista, com o nome da
        // marca: "Modelo do nível Ouro" é a única forma de o atendente saber por que aquele texto
        // está ali — e é por isso que o nome carrega a marca, e não um "Modelo especial" genérico.
        var (chaveDoNivel, nomeDoNivel) = await ModeloDoNivelAsync(tenantId, cliente, ct);

        var chaves = chaveDoNivel is null
            ? new[] { RadarEventKeys.Matched }
            : [chaveDoNivel, RadarEventKeys.Matched];

        var templates = await _db.MessageTemplates.AsNoTracking()
            .Where(t => chaves.Contains(t.EventKey)
                        && t.Channel == TemplateChannel.WhatsApp
                        && t.Audience == Audience.Customer)
            .ToListAsync(ct);

        if (templates.Count == 0) return [];

        // Modelo do nível na frente; dentro de cada grupo, o da oficina antes do padrão do sistema.
        templates = templates
            .OrderByDescending(t => chaveDoNivel is not null && t.EventKey == chaveDoNivel)
            .ThenBy(t => t.IsSystemDefault)
            .ToList();

        var renderizador = _sp.GetService<ITemplateRenderer>();
        var veiculo = await VeiculoAsync(sugestao.VehicleId, ct);

        var vars = new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["radar.sugestao"] = sugestao.MessagePreview,
            ["cliente.nome"] = cliente?.Name,
            ["cliente.primeiroNome"] = RadarFormato.PrimeiroNome(cliente?.Name),
            ["veiculo.modelo"] = RadarFallbackTexts.Veiculo(veiculo),
            ["veiculo.placa"] = veiculo.PlacaFormatada,
            ["oficina.nome"] = tenant?.NomeExibicao,
            // O link real é anexado no envio; na prévia o rodapé aparece como texto fixo.
            ["link.optout"] = "(link de saída)",
        };

        var fuso = FusoHorario.Obter(tenant?.Timezone);

        return templates
            .Select(t => new RadarModeloDeMensagem(
                t.Id,
                chaveDoNivel is not null && t.EventKey == chaveDoNivel
                    ? $"Modelo do {nomeDoNivel}"
                    : t.IsSystemDefault ? "Modelo padrão" : "Modelo da oficina",
                renderizador is null ? t.Body : renderizador.Render(t.Body, vars, fuso).Text))
            .ToList();
    }

    /// <summary>
    /// A chave do <c>MessageTemplate</c> que o nível do cliente manda usar no Radar, e o nome da
    /// marca de onde ela veio (o degrau ou a marca Cliente+, conforme a linha que VENCEU o
    /// melhor-dos-dois em NIVEIS §2.4). <c>(null, null)</c> com o módulo desligado, sem cliente ou
    /// quando o nível não configura modelo — e aí a lista de modelos é a de hoje.
    /// </summary>
    private async Task<(string? Chave, string? Nome)> ModeloDoNivelAsync(Guid tenantId, Customer? cliente,
        CancellationToken ct)
    {
        if (cliente is null) return (null, null);

        // Opcional pelo IServiceProvider, como o renderizador e a calculadora de janela desta classe:
        // sem o módulo `niveis` na árvore, o Radar segue inteiro.
        var niveis = _sp.GetService<ITierReader>();
        if (niveis is null) return (null, null);

        var beneficios = await niveis.BeneficiosAsync(tenantId, cliente.Id, ct);
        if (beneficios.ModeloDeMensagemRadar is not { } chave) return (null, null);

        var doVip = beneficios.Linhas
            .FirstOrDefault(l => l.Chave == "modeloDeMensagemRadar")?.Fonte == FonteDeBeneficio.Vip;

        var selo = await niveis.SeloAsync(tenantId, cliente.Id, ct);
        var nome = doVip
            ? selo?.VipNome ?? "Cliente+"
            : selo?.Degrau is { } degrau ? $"nível {degrau.Nome}" : "nível do cliente";

        return (chave, nome);
    }

    /// <summary>
    /// Quando a mensagem sai, se a hora atual estiver fora da janela de envio ao cliente
    /// (NOTIFICACOES §1). <c>null</c> = sai agora.
    /// </summary>
    private async Task<DateTime?> ProximaJanelaAsync(Guid tenantId, TenantSettings settings, string? fuso,
        CancellationToken ct)
    {
        await Task.CompletedTask;

        var calculadora = _sp.GetService<ISendWindowCalculator>();
        if (calculadora is null) return null;

        var agora = _relogio.GetUtcNow().UtcDateTime;
        var quando = calculadora.NextAllowed(agora, WindowKind.Customer, reactive: false, settings, fuso);
        return quando > agora.AddMinutes(1) ? quando : null;
    }

    /// <summary>Códigos de erro que o módulo `os` devolve e que o Radar precisa reconhecer (API §24).</summary>
    private static class Erros
    {
        public const string OsAbertaParaVeiculo = "os_aberta_para_veiculo";
    }
}

/// <summary>Pedido de Match (corpo de <c>POST /api/radar/sugestoes/{id}/match</c>).</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="SugestaoId">Sugestão.</param>
/// <param name="Mensagem">Texto aprovado na prévia (sem o rodapé de opt-out).</param>
/// <param name="ServicoIds">Itens marcados; vazio usa os sugeridos.</param>
/// <param name="FilaPapel">Recepção ou Comercial; nulo usa <c>RadarDefaultQueueRole</c>.</param>
/// <param name="ResponsavelId">Responsável nomeado.</param>
/// <param name="EnviarMensagem">Falso = "Registrar contato" (abre a OS sem mandar WhatsApp).</param>
/// <param name="Agendamento">"Agendar já".</param>
/// <param name="AtorId">Quem deu o Match.</param>
/// <param name="AtorNome">Nome de quem deu o Match.</param>
/// <param name="AtorPapel">Papel de quem deu o Match.</param>
public sealed record RadarPedidoDeMatch(
    Guid TenantId,
    Guid SugestaoId,
    string? Mensagem,
    IReadOnlyList<Guid>? ServicoIds,
    UserRole? FilaPapel,
    Guid? ResponsavelId,
    bool EnviarMensagem,
    RadarAgendamentoDoMatch? Agendamento,
    Guid? AtorId,
    string? AtorNome,
    UserRole? AtorPapel);

/// <summary>"Agendar já" dentro do Match.</summary>
public sealed record RadarAgendamentoDoMatch(DateOnly Data, TimeOnly Hora, int? Minutos, Guid? BaiaId, Guid? MecanicoId);

/// <summary>Resultado do Match.</summary>
/// <param name="Ok">Deu certo.</param>
/// <param name="Sugestao">Sugestão marcada.</param>
/// <param name="Os">OS criada.</param>
/// <param name="Mensagem">Linha do outbox (nulo quando não houve envio).</param>
/// <param name="AgendamentoId">Agendamento criado no "Agendar já".</param>
/// <param name="Avisos">Avisos não bloqueantes (<c>sem_consentimento</c>…).</param>
/// <param name="Erro">Erro de negócio, no formato da API.</param>
public sealed record RadarMatchResultado(
    bool Ok,
    RadarSuggestion? Sugestao,
    ServiceOrder? Os,
    OutboxMessage? Mensagem,
    Guid? AgendamentoId,
    IReadOnlyList<string> Avisos,
    RadarMatchErro? Erro)
{
    public static RadarMatchResultado Falha(string code, string mensagem) =>
        new(false, null, null, null, null, [], new RadarMatchErro(code, mensagem, null, null, null));

    /// <summary>409 <c>sugestao_invalida</c> com o motivo que a tela traduz em ação.</summary>
    public static RadarMatchResultado Invalida(string motivo, string mensagem, Guid? osId = null, int? osNumero = null) =>
        new(false, null, null, null, null, [], new RadarMatchErro("sugestao_invalida", mensagem, motivo, osId, osNumero));
}

/// <summary>Erro de Match no formato de API §14.</summary>
public sealed record RadarMatchErro(string Code, string Mensagem, string? Motivo, Guid? OsId, int? OsNumero);

/// <summary>Dados do <c>MatchSheet</c> (API §14 <c>GET /previa</c>).</summary>
public sealed record RadarPrevia(
    RadarSuggestion Sugestao,
    string Mensagem,
    string RodapeDeOptOut,
    Customer? Cliente,
    IReadOnlyList<RadarServicoDaPrevia> Servicos,
    IReadOnlyList<RadarResponsavel> Responsaveis,
    IReadOnlyList<RadarModeloDeMensagem> Modelos,
    IReadOnlyList<string> Bloqueios,
    bool Enviavel,
    DateTime? AgendadaPara,
    UserRole FilaPadrao,
    Guid? OsAbertaId,
    int? OsAbertaNumero);

public sealed record RadarServicoDaPrevia(Guid Id, string Nome, decimal Preco);

public sealed record RadarResponsavel(Guid Id, string Nome, UserRole Papel);

public sealed record RadarModeloDeMensagem(Guid Id, string Nome, string Corpo);
