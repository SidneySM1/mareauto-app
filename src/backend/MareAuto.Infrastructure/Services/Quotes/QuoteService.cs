using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Catalog;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Infrastructure.Services.ServiceOrders;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// O EDITOR do orçamento (ORC-01, ORC-02, ORC-06): versões, rounds, itens, desconto, envio e
/// validade. A decisão do cliente é do <see cref="QuoteApprovalService"/> e a estimativa
/// pré-aprovada é do <see cref="EstimateService"/> — aqui nada muda <c>ApprovalStatus</c> por conta
/// própria.
///
/// Três regras valem em todo método:
/// <list type="number">
///   <item><b>Status da OS só muda pela máquina de estados</b>: T11/T13/T16 saem do
///   <see cref="IServiceOrderService.AplicarEmAsync"/>, nunca de um <c>os.Status = …</c> aqui
///   (DOMINIO §3, regra 1);</item>
///   <item><b>Totais são recalculados em um lugar só</b> (<see cref="QuoteTotals"/>) e espelhados na
///   OS a cada mudança, porque a lista, o Kanban e os relatórios leem <c>ServiceOrder.Total</c>;</item>
///   <item><b>ActivityLog em toda mutação</b> e confirmação por <see cref="IUnitOfWork.CommitAsync"/>,
///   que despacha os eventos <c>quote.*</c> na MESMA transação (NOTIFICACOES §7).</item>
/// </list>
///
/// O catálogo é dependência OPCIONAL: sem <see cref="ICatalogSearchService"/> registrado, item de
/// catálogo e kit respondem <c>nao_encontrado</c> e o item avulso continua funcionando — é o que
/// permite o módulo rodar antes de o catálogo existir.
/// </summary>
public sealed class QuoteService
{
    /// <summary>Validades oferecidas na tela (TELAS §3.7); outros valores são aceitos entre 1 e 60.</summary>
    public static readonly int[] ValidadesSugeridas = [3, 7, 15];

    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly IServiceOrderService _os;
    private readonly OsLinks _links;
    private readonly ICatalogSearchService? _catalogo;
    private readonly ILogger<QuoteService> _logger;
    private readonly ITierReader _niveisDoCliente;
    private readonly ITeamLevelReader _niveisDaEquipe;

    /// <summary>
    /// ORC-13. Opcional: sem ele a mensagem sai como texto com o link, que é o que ela era antes.
    /// </summary>
    private readonly OrcamentoPdfService? _pdf;

    public QuoteService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, IServiceOrderService os,
        OsLinks links, ILogger<QuoteService> logger, ICatalogSearchService? catalogo = null,
        ITierReader? niveisDoCliente = null, ITeamLevelReader? niveisDaEquipe = null,
        OrcamentoPdfService? pdf = null)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _os = os;
        _links = links;
        _logger = logger;
        _catalogo = catalogo;
        // As duas portas são de leitura e NUNCA lançam: módulo desligado, flag por oficina desligada
        // ou pessoa sem nível devolvem "nada concedido". Por isso o padrão é a implementação NEUTRA e
        // não um `if (_niveis is null)` espalhado pelos métodos — e por isso o `AddOrcamento()` passa
        // `sp.GetService<...>()` em vez de chamar `AddNiveisClienteNeutro()`: aquele `TryAdd` entraria
        // antes do `TryAdd` da porta REAL (que roda depois, no Program.cs) e venceria, desligando o
        // módulo de níveis inteiro sem erro nenhum.
        _niveisDoCliente = niveisDoCliente ?? new TierReaderNeutro();
        _niveisDaEquipe = niveisDaEquipe ?? new TeamLevelReaderNeutro();
        _pdf = pdf;
    }

    // ═════════════════════════════ leitura ═════════════════════════════

    /// <summary>
    /// A Quote VIGENTE da OS: maior <c>Version</c> que não está <c>Superseded</c>. É o mesmo critério
    /// do <c>OsBridge</c> do módulo <c>os</c> — mudar um dos dois faria a OS e o orçamento
    /// discordarem sobre qual versão vale.
    /// </summary>
    public Task<Quote?> VigenteAsync(Guid tenantId, Guid osId, CancellationToken ct, bool rastrear = true)
    {
        var consulta = _db.Quotes
            .Where(q => q.TenantId == tenantId && q.ServiceOrderId == osId && q.Status != QuoteStatus.Superseded)
            .OrderByDescending(q => q.Version);
        return rastrear ? consulta.FirstOrDefaultAsync(ct) : consulta.AsNoTracking().FirstOrDefaultAsync(ct);
    }

    /// <summary>Todas as versões da OS, da mais nova para a mais antiga (o <c>Select</c> de versões da tela).</summary>
    public Task<List<Quote>> VersoesAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
        _db.Quotes.AsNoTracking()
            .Where(q => q.TenantId == tenantId && q.ServiceOrderId == osId)
            .OrderByDescending(q => q.Version)
            .ToListAsync(ct);

    public Task<Quote?> VersaoAsync(Guid tenantId, Guid osId, int versao, CancellationToken ct) =>
        _db.Quotes.AsNoTracking()
            .Where(q => q.TenantId == tenantId && q.ServiceOrderId == osId && q.Version == versao)
            .FirstOrDefaultAsync(ct);

    /// <summary>Itens de uma versão, na ordem de exibição (round, depois <c>SortOrder</c>).</summary>
    public Task<List<QuoteItem>> ItensAsync(Guid tenantId, Guid quoteId, CancellationToken ct, bool rastrear = true)
    {
        var consulta = _db.QuoteItems
            .Where(i => i.TenantId == tenantId && i.QuoteId == quoteId)
            .OrderBy(i => i.Round).ThenBy(i => i.SortOrder).ThenBy(i => i.CreatedAt);
        return rastrear ? consulta.ToListAsync(ct) : consulta.AsNoTracking().ToListAsync(ct);
    }

    /// <summary>
    /// <c>rowVersion</c> da entidade (API §0). Nulo fora do PostgreSQL — o SQLite dos testes não tem
    /// a coluna de sistema <c>xmin</c>, e aí a conferência passa (mesma decisão do módulo <c>os</c>).
    /// </summary>
    public uint? RowVersion(object entidade)
    {
        if (!_db.Database.IsNpgsql()) return null;
        try
        {
            // Entry(object) devolve a entrada NÃO genérica: a coluna de sistema sai como object.
            return _db.Entry(entidade).Property("xmin").CurrentValue is uint atual ? atual : null;
        }
        catch (InvalidOperationException) { return null; }
    }

    private bool RowVersionConfere(object entidade, uint? esperada)
    {
        if (esperada is null) return true;
        var atual = RowVersion(entidade);
        return atual is null || atual == esperada;
    }

    private static OsErro Conflito() => new(CodigosDeOrcamento.ConflitoEdicao,
        "Este orçamento foi alterado por outra pessoa. Recarregue a página e tente de novo.");

    // ═════════════════════════════ criar ═════════════════════════════

    /// <summary>Pedido de criação de orçamento.</summary>
    /// <param name="TenantId">Oficina.</param>
    /// <param name="OsId">OS.</param>
    /// <param name="Estimativa">Estimativa sem o carro (RN-19); só em <c>Contact</c>/<c>Scheduled</c>.</param>
    /// <param name="AtorId">Quem está montando.</param>
    /// <param name="AtorNome">Nome de quem está montando.</param>
    public sealed record CriarOrcamento(Guid TenantId, Guid OsId, bool Estimativa = false,
        Guid? AtorId = null, string? AtorNome = null);

    /// <summary>
    /// Cria a Quote <c>Draft</c> v1 (ou devolve o rascunho que já existe — a tela chama isto ao abrir
    /// a aba e não deve criar uma versão por visita). Com <c>Estimativa</c>, exige OS em
    /// <c>Contact</c>/<c>Scheduled</c> (RN-19).
    /// </summary>
    public async Task<(Quote? Quote, bool Criada, OsErro? Erro)> CriarAsync(CriarOrcamento pedido, CancellationToken ct)
    {
        var os = await OsAsync(pedido.TenantId, pedido.OsId, ct);
        if (os is null) return (null, false, new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        if (pedido.Estimativa && os.Status is not (ServiceOrderStatus.Contact or ServiceOrderStatus.Scheduled))
            return (null, false, new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                "A estimativa só existe antes de o carro chegar (atendimento ou agendamento). Monte um orçamento normal."));

        var vigente = await VigenteAsync(pedido.TenantId, pedido.OsId, ct);
        if (vigente is not null)
        {
            if (vigente.Status == QuoteStatus.Draft) return (vigente, false, null);
            return (vigente, false, new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                "Esta OS já tem orçamento. Use 'Nova versão' para recomeçar."));
        }

        var quote = NovaQuote(os, versao: 1, pedido.Estimativa);
        _db.Quotes.Add(quote);

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário", QuoteEventKeys.EntidadeQuote, quote.Id,
            "orcamento.criado", new { osId = os.Id, versao = quote.Version, estimativa = quote.IsEstimate });

        await _uow.CommitAsync(ct);
        return (quote, true, null);
    }

    /// <summary>
    /// Guarda o CPF/CNPJ que a recepção digitou na gaveta de envio. Devolve o erro quando o número
    /// é inválido, e <c>null</c> quando deu certo — ou quando não havia o que fazer.
    ///
    /// <para>
    /// Em branco é o caminho normal e silencioso: "opcional, se não tiver, segue sem". O que NÃO é
    /// silencioso é um documento digitado errado — aí a recepção precisa saber, senão o número
    /// entra torto no cadastro e aparece no PDF de um cliente que nunca o conferiu.
    /// </para>
    /// </summary>
    private async Task<OsErro?> GravarDocumentoAsync(Guid tenantId, Guid? clienteId, string? documento, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(documento) || clienteId is not { } id) return null;

        if (!Documentos.DocumentoValido(documento))
            return new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                "O CPF ou CNPJ digitado não confere. Confira os números, ou deixe em branco para enviar sem.");

        var cliente = await _db.Customers.FirstOrDefaultAsync(c => c.Id == id && c.TenantId == tenantId, ct);
        if (cliente is null || !string.IsNullOrWhiteSpace(cliente.Document)) return null;

        cliente.Document = Documentos.TipoDe(documento) == Documentos.Tipo.Cnpj
            ? Documentos.NormalizarCnpj(documento)
            : Documentos.NormalizarCpf(documento);
        return null;
    }

    /// <summary>
    /// A OS já andou além do orçamento — logo, REENVIAR não deve mexer no status dela.
    ///
    /// <para>
    /// Sem isto, reenviar era impossível depois que o cliente aprovava: <c>EnviarAsync</c> forçava a
    /// OS para <c>QuoteSent</c>, e de <c>Pronto</c> (ou de <c>Em execução</c>) essa transição não
    /// existe no fluxo. A tela recusava com "Esta mudança de status não existe no fluxo da OS" —
    /// uma frase sobre STATUS para quem só queria mandar o orçamento de novo pelo WhatsApp.
    /// </para>
    ///
    /// <para>
    /// Medido em 13/12/2026 na OS #96, com o carro já pronto: o botão "Enviar para aprovação"
    /// continuava na tela, abria a gaveta, e devolvia 409 sem reenviar nada. Oferecer uma ação e
    /// recusá-la por um motivo que não é da ação é pior que não oferecer.
    /// </para>
    ///
    /// <para>
    /// Mandar o orçamento de novo é conversa com o cliente, não mudança de etapa da oficina: o
    /// carro continua pronto. Para TRÁS o fluxo não anda, e não é isto que se quer — quer-se o
    /// link na mão do cliente outra vez. <c>Cancelled</c> fica de fora: OS cancelada não reenvia.
    /// </para>
    /// </summary>
    private static bool JaPassouDoOrcamento(ServiceOrderStatus status) =>
        status is ServiceOrderStatus.Approved or ServiceOrderStatus.InProgress
            or ServiceOrderStatus.WaitingParts or ServiceOrderStatus.Ready or ServiceOrderStatus.Delivered;

    private Quote NovaQuote(ServiceOrder os, int versao, bool estimativa) => new()
    {
        TenantId = os.TenantId,
        ServiceOrderId = os.Id,
        Version = versao,
        Status = QuoteStatus.Draft,
        IsEstimate = estimativa,
        CurrentRound = 1,
    };

    /// <summary>
    /// Garante um orçamento editável para a OS (o editor cria ao inserir o primeiro item). Devolve
    /// <c>Criada</c> para quem chama poder DESFAZER a criação se a linha não entrar — ver
    /// <see cref="AdicionarItensAsync"/>.
    ///
    /// A busca olha primeiro o que já está pendente no <c>ChangeTracker</c>: uma consulta LINQ vai ao
    /// banco e NÃO vê um orçamento adicionado e ainda não salvo nesta mesma unidade de trabalho —
    /// sem esta checagem, duas inserções no mesmo contexto criariam duas versões 1 e o commit
    /// morreria no índice único <c>ux_quotes_tenant_os_version</c>.
    /// </summary>
    private async Task<(Quote? Quote, bool Criada, OsErro? Erro)> GarantirAsync(ServiceOrder os, CancellationToken ct)
    {
        var quote = PendenteNoContexto(os.TenantId, os.Id) ?? await VigenteAsync(os.TenantId, os.Id, ct);
        if (quote is not null)
        {
            if (!quote.Editavel)
                return (null, false, new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                    "Este orçamento foi recusado. Crie uma nova versão para mexer nos itens."));
            return (quote, false, null);
        }

        var estimativa = os.Status is ServiceOrderStatus.Contact or ServiceOrderStatus.Scheduled;
        quote = NovaQuote(os, versao: 1, estimativa);
        _db.Quotes.Add(quote);
        return (quote, true, null);
    }

    /// <summary>
    /// Solta do contexto o orçamento que ESTA chamada abriu, quando a linha não entrou. Um método que
    /// falha não pode deixar metade do agregado pendurada no <c>ChangeTracker</c>: a próxima
    /// inserção acharia o banco vazio, criaria outra versão 1 e o commit morreria no índice único.
    /// </summary>
    private OsErro Desfazer(Quote quote, bool criada, OsErro erro)
    {
        if (criada) _db.Entry(quote).State = EntityState.Detached;
        return erro;
    }

    /// <summary>Itens da versão: os do banco mais os que ainda estão pendentes neste contexto.</summary>
    private async Task<List<QuoteItem>> ItensDaQuoteAsync(Guid tenantId, Guid quoteId, CancellationToken ct)
    {
        var itens = await ItensAsync(tenantId, quoteId, ct);
        var jaNaLista = itens.Select(i => i.Id).ToHashSet();
        // Materializa ANTES do AddRange: a lista é lida dentro do filtro e crescer durante a
        // enumeração é mutação em cima do que está sendo percorrido.
        var pendentes = _db.ChangeTracker.Entries<QuoteItem>()
            .Where(e => e.State == EntityState.Added)
            .Select(e => e.Entity)
            .Where(i => i.QuoteId == quoteId && !jaNaLista.Contains(i.Id))
            .ToList();
        itens.AddRange(pendentes);
        return itens;
    }

    /// <summary>Orçamento desta OS já adicionado ao contexto e ainda não persistido.</summary>
    private Quote? PendenteNoContexto(Guid tenantId, Guid osId) =>
        _db.ChangeTracker.Entries<Quote>()
            .Where(e => e.State is EntityState.Added or EntityState.Modified or EntityState.Unchanged)
            .Select(e => e.Entity)
            .Where(q => q.TenantId == tenantId && q.ServiceOrderId == osId && q.Status != QuoteStatus.Superseded)
            .OrderByDescending(q => q.Version)
            .FirstOrDefault();

    // ═════════════════════════════ itens ═════════════════════════════

    /// <summary>Uma linha a inserir (API §8: catálogo, peça, kit, avulso ou terceiro).</summary>
    /// <param name="Tipo">Natureza da linha; ignorado quando vem <paramref name="KitId"/>.</param>
    /// <param name="ServicoId">Serviço do catálogo.</param>
    /// <param name="PecaId">Peça do catálogo.</param>
    /// <param name="KitId">Kit a explodir em várias linhas (RN-11).</param>
    /// <param name="Descricao">Descrição do item avulso.</param>
    /// <param name="Quantidade">Quantidade (padrão 1).</param>
    /// <param name="PrecoUnitario">Preço; nulo usa o do catálogo (RN-09/RN-10).</param>
    /// <param name="Minutos">Tempo estimado do serviço avulso.</param>
    /// <param name="Urgencia">Urgência (padrão <c>Recommended</c>).</param>
    /// <param name="Explicacao">Por que é necessário — visível ao cliente.</param>
    /// <param name="OrigemPeca">Estoque, compra ou peça do cliente.</param>
    /// <param name="FornecedorId">Fornecedor do terceiro/compra (CAT-06).</param>
    /// <param name="Custo">Custo da oficina (obrigatório em <c>ThirdParty</c>, RN-20).</param>
    /// <param name="PrevisaoRetorno">Quando o terceiro devolve.</param>
    /// <param name="SalvarNoCatalogo">Cadastra o item avulso no catálogo para a próxima vez.</param>
    /// <param name="Origem">Quem originou a linha (<c>Manual</c>, <c>Ai</c>, <c>Radar</c>, <c>Checklist</c>…).</param>
    /// <param name="CobertoPorGarantia">Retorno em garantia: preço 0 por padrão (RN-28).</param>
    public sealed record NovoItem(
        QuoteItemType Tipo = QuoteItemType.Labor,
        Guid? ServicoId = null,
        Guid? PecaId = null,
        Guid? KitId = null,
        string? Descricao = null,
        decimal Quantidade = 1m,
        decimal? PrecoUnitario = null,
        int? Minutos = null,
        Urgency Urgencia = Urgency.Recommended,
        string? Explicacao = null,
        PartSourcing? OrigemPeca = null,
        Guid? FornecedorId = null,
        decimal? Custo = null,
        DateTime? PrevisaoRetorno = null,
        bool SalvarNoCatalogo = false,
        QuoteItemSource Origem = QuoteItemSource.Manual,
        bool CobertoPorGarantia = false);

    /// <summary>Resultado de uma inserção: as linhas criadas e o orçamento já com os totais novos.</summary>
    public sealed record ResultadoDeItens(Quote? Quote, IReadOnlyList<QuoteItem> Itens, IReadOnlyList<QuoteItem> Todos,
        QuoteTotals.Resultado Totais, OsErro? Erro = null)
    {
        public bool Ok => Erro is null && Quote is not null;
        public static ResultadoDeItens Falha(OsErro erro) => new(null, [], [], QuoteTotals.Resultado.Vazio, erro);
    }

    /// <summary>
    /// Insere uma ou mais linhas (o kit vira várias). Em <c>InProgress</c>/<c>WaitingParts</c> a
    /// linha entra no <c>Round+1</c> com <c>HasPendingQuote=true</c> e publica
    /// <c>quote.additional_pending</c> (RN-14) — o status da OS NÃO regride.
    /// </summary>
    public async Task<ResultadoDeItens> AdicionarItensAsync(Guid tenantId, Guid osId, NovoItem pedido,
        Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct)
    {
        var os = await OsAsync(tenantId, osId, ct);
        if (os is null) return ResultadoDeItens.Falha(new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        var (quote, criada, erro) = await GarantirAsync(os, ct);
        if (erro is not null || quote is null) return ResultadoDeItens.Falha(erro!);
        if (!RowVersionConfere(quote, rowVersion)) return ResultadoDeItens.Falha(Desfazer(quote, criada, Conflito()));

        // Orçamento recém-criado não tem item em lugar nenhum; nos outros casos a lista soma o que
        // está no banco com o que ainda está pendente no contexto (uma consulta LINQ não vê entidade
        // adicionada e não salva, e totais calculados sobre meia lista sairiam errados).
        var existentes = criada ? [] : await ItensDaQuoteAsync(tenantId, quote.Id, ct);
        var round = RoundParaNovoItem(os, quote, existentes);
        var ordem = existentes.Count == 0 ? 0 : existentes.Max(i => i.SortOrder);

        var (novas, erroItens) = await MontarLinhasAsync(os, quote, pedido, round, ordem, atorId, atorNome, ct);
        if (erroItens is not null) return ResultadoDeItens.Falha(Desfazer(quote, criada, erroItens));

        if (criada)
            _log.Log(tenantId, atorId, atorNome ?? "Usuário", QuoteEventKeys.EntidadeQuote, quote.Id,
                "orcamento.criado",
                new { osId = os.Id, versao = quote.Version, estimativa = quote.IsEstimate, automatico = true });

        foreach (var linha in novas)
        {
            _db.QuoteItems.Add(linha);
            existentes.Add(linha);
        }

        var totais = QuoteTotals.Recalcular(quote, existentes);
        QuoteTotals.AplicarNaOs(os, existentes);

        var adicional = round > quote.CurrentRound;
        if (adicional) os.HasPendingQuote = true;

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", QuoteEventKeys.EntidadeQuote, quote.Id,
            "orcamento.itens_adicionados",
            new
            {
                osId = os.Id,
                round,
                itens = novas.Select(i => new { i.Id, i.Description, i.Quantity, i.UnitPrice, tipo = i.Type.ToString() }),
                total = totais.Total,
            });

        // RN-14: a equipe precisa revisar o item extra antes de pedir autorização ao cliente.
        if (adicional)
        {
            var contexto = await _os.ContextoAsync(tenantId, osId, ct);
            if (contexto is not null)
            {
                var extra = novas[0];
                _db.AddEvent(new QuoteAdditionalPendingEvent(
                    contexto with { UsuarioNome = atorNome },
                    Contexto(os, quote, existentes, itemExtra: extra.Description, itemExtraValor: extra.Total),
                    atorId));
            }
        }

        await ContarUsoAsync(novas, ct);
        await _uow.CommitAsync(ct);
        return new ResultadoDeItens(quote, novas, existentes, totais);
    }

    /// <summary>
    /// RN-14 — qual round recebe a linha nova. Fora da execução é sempre o round corrente; em
    /// <c>InProgress</c>/<c>WaitingParts</c> é o próximo, reaproveitando o round extra já aberto
    /// (duas descobertas seguidas do mecânico não criam dois rounds).
    /// </summary>
    private static int RoundParaNovoItem(ServiceOrder os, Quote quote, IReadOnlyCollection<QuoteItem> itens)
    {
        if (os.Status is not (ServiceOrderStatus.InProgress or ServiceOrderStatus.WaitingParts))
            return quote.CurrentRound;

        var maior = itens.Count == 0 ? quote.CurrentRound : Math.Max(quote.CurrentRound, itens.Max(i => i.Round));
        return maior > quote.CurrentRound ? maior : quote.CurrentRound + 1;
    }

    private async Task<(List<QuoteItem> Linhas, OsErro? Erro)> MontarLinhasAsync(ServiceOrder os, Quote quote,
        NovoItem pedido, int round, int ordemInicial, Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var linhas = new List<QuoteItem>();
        var settings = await SettingsAsync(os.TenantId, ct);

        // ── kit: explode em linhas independentes (RN-11) ──
        if (pedido.KitId is { } kitId)
        {
            if (_catalogo is null)
                return ([], new OsErro(CodigosDeOrcamento.NaoEncontrado, "O catálogo não está disponível nesta instalação."));

            var kit = await _catalogo.ExpandirKitAsync(kitId, ct);
            if (kit is null)
                return ([], new OsErro(CodigosDeOrcamento.NaoEncontrado, "Kit não encontrado."));

            var ordem = ordemInicial;
            foreach (var linha in kit.Itens)
            {
                var item = Base(os, quote, round, ++ordem, pedido, QuoteItemSource.Kit);
                item.Type = linha.Tipo == CatalogKinds.Peca ? QuoteItemType.Part : QuoteItemType.Labor;
                item.ServiceCatalogItemId = linha.ServicoId;
                item.PartId = linha.PecaId;
                item.KitId = kit.Id;
                item.Description = Corta(linha.Nome, 200) ?? kit.Nome;
                item.Quantity = linha.Quantidade <= 0m ? 1m : linha.Quantidade;
                item.UnitPrice = item.IsCoveredByWarranty ? 0m : linha.PrecoUnitario;
                item.EstimatedMinutes = linha.Minutos;
                item.WarrantyDays = linha.GarantiaDias;
                item.WarrantyKm = linha.GarantiaKm;
                item.MaintenanceTypeId = linha.MaintenanceTypeId;
                item.RecalcularTotal();
                linhas.Add(item);
            }

            return linhas.Count == 0
                ? ([], new OsErro(CodigosDeOrcamento.OperacaoInvalida, "Este kit não tem itens ativos."))
                : (linhas, null);
        }

        var unico = Base(os, quote, round, ordemInicial + 1, pedido, pedido.Origem);
        unico.Type = pedido.Tipo;

        // ── serviço do catálogo (RN-09) ──
        if (pedido.ServicoId is { } servicoId)
        {
            var servico = await _db.ServiceCatalogItems.AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == servicoId && s.TenantId == os.TenantId, ct);
            if (servico is null) return ([], new OsErro(CodigosDeOrcamento.NaoEncontrado, "Serviço não encontrado no catálogo."));

            unico.Type = QuoteItemType.Labor;
            unico.ServiceCatalogItemId = servico.Id;
            unico.Description = Corta(pedido.Descricao, 200) ?? Corta(servico.Name, 200)!;
            unico.EstimatedMinutes = pedido.Minutos ?? servico.StandardMinutes;
            unico.WarrantyDays = servico.WarrantyDays;
            unico.WarrantyKm = servico.WarrantyKm;
            unico.MaintenanceTypeId = servico.MaintenanceTypeId;
            unico.UnitPrice = pedido.PrecoUnitario
                ?? (servico.PriceType == PriceType.Hourly
                    ? QuoteTotals.PrecoPorHora(servico.HourlyRate ?? settings.DefaultHourlyRate, unico.EstimatedMinutes ?? 0)
                    : servico.Price);
        }
        // ── peça do catálogo (RN-10) ──
        else if (pedido.PecaId is { } pecaId)
        {
            var peca = await _db.Parts.AsNoTracking()
                .FirstOrDefaultAsync(p => p.Id == pecaId && p.TenantId == os.TenantId, ct);
            if (peca is null) return ([], new OsErro(CodigosDeOrcamento.NaoEncontrado, "Peça não encontrada no catálogo."));

            unico.Type = QuoteItemType.Part;
            unico.PartId = peca.Id;
            unico.Description = Corta(pedido.Descricao, 200) ?? Corta(peca.Name, 200)!;
            unico.UnitPrice = pedido.PrecoUnitario ?? peca.SalePrice;
            unico.CostPrice = pedido.Custo ?? peca.CostPrice;
            unico.WarrantyDays = peca.WarrantyDays;
            unico.PartSourcing = pedido.OrigemPeca ?? PartSourcing.Stock;
            unico.SupplierId = pedido.FornecedorId ?? peca.PreferredSupplierId;
        }
        // ── avulso / taxa / desconto / terceiro ──
        else
        {
            if (string.IsNullOrWhiteSpace(pedido.Descricao))
                return ([], new OsErro(CodigosDeOrcamento.Validacao, "Descreva o item (ou escolha um do catálogo)."));

            unico.Description = Corta(pedido.Descricao, 200)!;
            unico.UnitPrice = pedido.PrecoUnitario ?? 0m;
            unico.EstimatedMinutes = pedido.Minutos;
            unico.PartSourcing = pedido.OrigemPeca;
            unico.SupplierId = pedido.FornecedorId;
            unico.CostPrice = pedido.Custo;
            unico.ExpectedReturnAt = pedido.PrevisaoRetorno;

            if (pedido.Tipo == QuoteItemType.ThirdParty && pedido.Custo is null or <= 0m)
                return ([], new OsErro(CodigosDeOrcamento.Validacao,
                    "Informe o custo do serviço de terceiro — é o que permite medir a margem."));

            if (pedido.SalvarNoCatalogo && pedido.Tipo is QuoteItemType.Labor)
                await SalvarServicoNoCatalogoAsync(os.TenantId, unico, atorId, atorNome, ct);
        }

        if (unico.IsCoveredByWarranty) unico.UnitPrice = 0m;
        if (unico.Type == QuoteItemType.ThirdParty) unico.BlockReason = Domain.Enums.BlockReason.ThirdParty;
        unico.RecalcularTotal();
        linhas.Add(unico);
        return (linhas, null);
    }

    private QuoteItem Base(ServiceOrder os, Quote quote, int round, int ordem, NovoItem pedido, QuoteItemSource origem) => new()
    {
        TenantId = os.TenantId,
        QuoteId = quote.Id,
        Round = round,
        Source = origem,
        Urgency = pedido.Urgencia,
        Explanation = Corta(pedido.Explicacao, 300),
        Quantity = pedido.Quantidade <= 0m ? 1m : pedido.Quantidade,
        ApprovalStatus = ApprovalStatus.Pending,
        ExecutionStatus = ExecutionStatus.NotStarted,
        IsCoveredByWarranty = pedido.CobertoPorGarantia || os.Origin == ServiceOrderOrigin.Warranty,
        SortOrder = ordem,
    };

    /// <summary>
    /// "Salvar no catálogo" do item avulso (ORC-02). Grava uma linha de <c>ServiceCatalogItem</c> —
    /// entidade do módulo <c>catalogo</c>, escrita aqui porque é o único caminho da tela; o código
    /// nasce de <c>AVULSO-<n></c> e a categoria é "Avulsos", para a oficina organizar depois.
    /// </summary>
    private async Task SalvarServicoNoCatalogoAsync(Guid tenantId, QuoteItem item, Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var nomeNormalizado = CatalogText.Normalizar(item.Description);
        var jaExiste = await _db.ServiceCatalogItems.AsNoTracking()
            .AnyAsync(s => s.TenantId == tenantId && s.SearchText.Contains(nomeNormalizado), ct);
        if (jaExiste || nomeNormalizado.Length == 0) return;

        var quantos = await _db.ServiceCatalogItems.CountAsync(s => s.TenantId == tenantId, ct);
        var servico = new ServiceCatalogItem
        {
            TenantId = tenantId,
            Code = $"AVULSO-{quantos + 1:000}",
            Name = item.Description,
            Category = "Avulsos",
            StandardMinutes = item.EstimatedMinutes ?? 0,
            PriceType = PriceType.Fixed,
            Price = item.UnitPrice,
            IsActive = true,
            SortOrder = quantos + 1,
        };
        CatalogText.Atualizar(servico);
        _db.ServiceCatalogItems.Add(servico);
        item.ServiceCatalogItemId = servico.Id;

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", nameof(ServiceCatalogItem), servico.Id,
            "catalogo.servico_criado", new { origem = "orcamento", codigo = servico.Code, nome = servico.Name });
    }

    /// <summary>CAT-04 — soma 1 ao <c>UsageCount</c> dos itens de catálogo escolhidos.</summary>
    private async Task ContarUsoAsync(IReadOnlyCollection<QuoteItem> linhas, CancellationToken ct)
    {
        if (_catalogo is null || linhas.Count == 0) return;
        var servicos = linhas.Where(l => l.ServiceCatalogItemId is not null).Select(l => l.ServiceCatalogItemId!.Value);
        var pecas = linhas.Where(l => l.PartId is not null).Select(l => l.PartId!.Value);
        try { await _catalogo.ContarUsoAsync(servicos, pecas, ct); }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Contador de uso é conveniência de ordenação: nunca derruba a inserção do item.
            _logger.LogDebug(ex, "Não deu para contar o uso dos itens de catálogo.");
        }
    }

    /// <summary>Campos editáveis de uma linha (API §8 PUT).</summary>
    /// <param name="Quantidade">Nova quantidade.</param>
    /// <param name="PrecoUnitario">Novo preço unitário.</param>
    /// <param name="Desconto">Desconto em reais nesta linha.</param>
    /// <param name="Urgencia">Nova urgência.</param>
    /// <param name="Explicacao">Explicação visível ao cliente.</param>
    /// <param name="Descricao">Descrição.</param>
    /// <param name="Minutos">Tempo estimado.</param>
    /// <param name="OrigemPeca">Estoque/compra/peça do cliente.</param>
    /// <param name="FornecedorId">Fornecedor.</param>
    /// <param name="Custo">Custo da oficina.</param>
    /// <param name="PrevisaoRetorno">Previsão de retorno do terceiro.</param>
    /// <param name="ExecutorId">Executor do item.</param>
    /// <param name="GarantiaDias">Garantia em dias.</param>
    /// <param name="GarantiaKm">Garantia em km.</param>
    public sealed record EdicaoDeItem(
        decimal? Quantidade = null,
        decimal? PrecoUnitario = null,
        decimal? Desconto = null,
        Urgency? Urgencia = null,
        string? Explicacao = null,
        string? Descricao = null,
        int? Minutos = null,
        PartSourcing? OrigemPeca = null,
        Guid? FornecedorId = null,
        decimal? Custo = null,
        DateTime? PrevisaoRetorno = null,
        Guid? ExecutorId = null,
        int? GarantiaDias = null,
        int? GarantiaKm = null);

    /// <summary>
    /// Edita uma linha. Item JÁ APROVADO só é alterado por quem tem a permissão de gerência
    /// (<paramref name="podeEditarAprovado"/>) e a mudança sai destacada no ActivityLog (API §8) —
    /// mexer no preço depois do "sim" do cliente é o tipo de coisa que precisa deixar rastro.
    /// </summary>
    public async Task<(QuoteItem? Item, Quote? Quote, QuoteTotals.Resultado Totais, OsErro? Erro)> AtualizarItemAsync(
        Guid tenantId, Guid osId, Guid itemId, EdicaoDeItem edicao, bool podeEditarAprovado,
        bool podeDescontoAcimaDoLimite, Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct)
    {
        var os = await OsAsync(tenantId, osId, ct);
        if (os is null) return (null, null, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        var quote = await VigenteAsync(tenantId, osId, ct);
        if (quote is null) return (null, null, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));

        var itens = await ItensAsync(tenantId, quote.Id, ct);
        var item = itens.FirstOrDefault(i => i.Id == itemId);
        if (item is null) return (null, quote, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.NaoEncontrado, "Item não encontrado neste orçamento."));
        if (!RowVersionConfere(item, rowVersion)) return (null, quote, QuoteTotals.Resultado.Vazio, Conflito());

        if (item.ApprovalStatus == ApprovalStatus.Approved && !podeEditarAprovado)
            return (null, quote, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.SemPermissao,
                "Este item já foi aprovado pelo cliente: só a gerência pode alterá-lo."));

        var antes = new { item.Quantity, item.UnitPrice, item.Discount, urgencia = item.Urgency.ToString(), item.Description };

        if (edicao.Quantidade is { } q && q > 0m) item.Quantity = q;
        if (edicao.PrecoUnitario is { } preco && preco >= 0m) item.UnitPrice = item.IsCoveredByWarranty ? 0m : preco;
        if (edicao.Desconto is { } desconto) item.Discount = Math.Max(0m, desconto);
        if (edicao.Urgencia is { } urgencia) item.Urgency = urgencia;
        if (edicao.Explicacao is not null) item.Explanation = Corta(edicao.Explicacao, 300);
        if (!string.IsNullOrWhiteSpace(edicao.Descricao)) item.Description = Corta(edicao.Descricao, 200)!;
        if (edicao.Minutos is { } minutos) item.EstimatedMinutes = minutos;
        if (edicao.OrigemPeca is { } origem) item.PartSourcing = origem;
        if (edicao.FornecedorId is not null) item.SupplierId = edicao.FornecedorId;
        if (edicao.Custo is { } custo) item.CostPrice = custo;
        if (edicao.PrevisaoRetorno is not null) item.ExpectedReturnAt = edicao.PrevisaoRetorno;
        if (edicao.ExecutorId is not null) item.AssignedUserId = edicao.ExecutorId;
        if (edicao.GarantiaDias is { } dias) item.WarrantyDays = dias;
        if (edicao.GarantiaKm is { } km) item.WarrantyKm = km;

        if (item.Type == QuoteItemType.ThirdParty && item.CostPrice is null or <= 0m)
            return (null, quote, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.Validacao,
                "Informe o custo do serviço de terceiro."));

        var totais = QuoteTotals.Recalcular(quote, itens);

        var limite = await LimiteDeDescontoAsync(tenantId, atorId, ct);
        if (QuoteTotals.DescontoAcimaDoLimite(totais, limite.Efetivo) && !podeDescontoAcimaDoLimite)
            return (null, quote, totais, DescontoAcimaDoLimite(totais, limite));

        QuoteTotals.AplicarNaOs(os, itens);

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", QuoteEventKeys.EntidadeQuoteItem, item.Id,
            "orcamento.item_alterado",
            new { osId = os.Id, antes, depois = new { item.Quantity, item.UnitPrice, item.Discount, urgencia = item.Urgency.ToString(), item.Description } },
            highlight: item.ApprovalStatus == ApprovalStatus.Approved);

        await _uow.CommitAsync(ct);
        return (item, quote, totais, null);
    }

    /// <summary>
    /// Remove uma linha. Item já decidido pelo cliente NÃO é apagado (a prova do aceite aponta para
    /// ele): nesse caso o caminho é recusar/pular, não excluir (API §8 DELETE).
    /// </summary>
    public async Task<(Quote? Quote, QuoteTotals.Resultado Totais, OsErro? Erro)> RemoverItemAsync(
        Guid tenantId, Guid osId, Guid itemId, Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct)
    {
        var os = await OsAsync(tenantId, osId, ct);
        if (os is null) return (null, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        var quote = await VigenteAsync(tenantId, osId, ct);
        if (quote is null) return (null, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));

        var itens = await ItensAsync(tenantId, quote.Id, ct);
        var item = itens.FirstOrDefault(i => i.Id == itemId);
        if (item is null) return (quote, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.NaoEncontrado, "Item não encontrado neste orçamento."));
        if (!RowVersionConfere(item, rowVersion)) return (quote, QuoteTotals.Resultado.Vazio, Conflito());

        if (item.ApprovalStatus != ApprovalStatus.Pending)
            return (quote, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                "Este item já foi decidido pelo cliente. Em vez de excluir, recuse-o ou marque como não executado."));

        _db.QuoteItems.Remove(item);
        itens.Remove(item);

        var totais = QuoteTotals.Recalcular(quote, itens);
        QuoteTotals.AplicarNaOs(os, itens);
        AtualizarPendencia(os, itens);

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", QuoteEventKeys.EntidadeQuoteItem, item.Id,
            "orcamento.item_removido", new { osId = os.Id, item.Description, item.Total });

        await _uow.CommitAsync(ct);
        return (quote, totais, null);
    }

    // ═════════════════════════════ desconto ═════════════════════════════

    /// <summary>
    /// RN-13 — desconto do orçamento como linha própria ("Desconto"). Percentual é calculado sobre o
    /// bruto; valor entra direto. Acima do limite efetivo (o maior entre
    /// <c>MaxDiscountPercentWithoutApproval</c> e o limite do nível de quem aplica, NIVEIS §3.3) sem a
    /// permissão <c>orcamento.desconto_acima_limite</c> (G/O) → 400 <c>desconto_requer_aprovacao</c>.
    ///
    /// <para>
    /// <paramref name="origemDoNivel"/> ("degrau" ou "vip") só é informado quando a aplicação vem do
    /// nível do cliente: a linha de desconto passa a DIZER de onde o percentual saiu, e o
    /// <c>ActivityLog</c> guarda a fonte. Nulo = desconto na mão, o comportamento de sempre.
    /// </para>
    /// </summary>
    public async Task<(Quote? Quote, QuoteItem? Item, QuoteTotals.Resultado Totais, OsErro? Erro)> AplicarDescontoAsync(
        Guid tenantId, Guid osId, bool percentual, decimal valor, bool podeDescontoAcimaDoLimite,
        Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct, string? origemDoNivel = null)
    {
        var os = await OsAsync(tenantId, osId, ct);
        if (os is null) return (null, null, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        var quote = await VigenteAsync(tenantId, osId, ct);
        if (quote is null) return (null, null, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));
        if (!RowVersionConfere(quote, rowVersion)) return (null, null, QuoteTotals.Resultado.Vazio, Conflito());
        if (!quote.Editavel)
            return (null, null, QuoteTotals.Resultado.Vazio, new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                "Este orçamento não pode mais ser editado."));

        var itens = await ItensAsync(tenantId, quote.Id, ct);
        var bruto = QuoteTotals.Somar(itens.Where(i => i.Type != QuoteItemType.Discount)).Bruto;
        var emReais = percentual
            ? QuoteTotals.Centavos(bruto * Math.Clamp(valor, 0m, 100m) / 100m)
            : QuoteTotals.Centavos(Math.Max(0m, valor));

        var linha = itens.FirstOrDefault(i => i.Type == QuoteItemType.Discount);

        if (emReais <= 0m)
        {
            if (linha is not null)
            {
                _db.QuoteItems.Remove(linha);
                itens.Remove(linha);
            }
        }
        else
        {
            linha ??= NovaLinhaDeDesconto(quote, itens);
            linha.Description = (percentual, origemDoNivel) switch
            {
                // O nome da linha é o que a aba Orçamento, o link do cliente e o PDF mostram: sem a
                // origem, o cliente de nível Ouro veria "Desconto de 8 %" e ninguém no balcão saberia
                // explicar o número.
                (true, not null) => $"Desconto de {Math.Clamp(valor, 0m, 100m):0.##} % ({RotuloDaFonte(origemDoNivel)})",
                (true, null) => $"Desconto de {Math.Clamp(valor, 0m, 100m):0.##} %",
                (false, not null) => $"Desconto ({RotuloDaFonte(origemDoNivel)})",
                _ => "Desconto",
            };
            linha.Quantity = 1m;
            linha.UnitPrice = emReais;
            linha.Discount = 0m;
            linha.ApprovalStatus = ApprovalStatus.Approved;
            linha.ApprovalAt = DateTime.UtcNow;
            if (!itens.Contains(linha))
            {
                _db.QuoteItems.Add(linha);
                itens.Add(linha);
            }
        }

        var totais = QuoteTotals.Recalcular(quote, itens);
        var limite = await LimiteDeDescontoAsync(tenantId, atorId, ct);
        if (QuoteTotals.DescontoAcimaDoLimite(totais, limite.Efetivo) && !podeDescontoAcimaDoLimite)
            return (quote, linha, totais, DescontoAcimaDoLimite(totais, limite));

        QuoteTotals.AplicarNaOs(os, itens);

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", QuoteEventKeys.EntidadeQuote, quote.Id,
            "orcamento.desconto_aplicado",
            new
            {
                osId = os.Id,
                tipo = percentual ? "percentual" : "valor",
                valor,
                emReais,
                percentualEfetivo = totais.PercentualDeDesconto,
                origem = origemDoNivel ?? "manual",
                limiteEfetivo = limite.Efetivo,
                limiteFonte = limite.Fonte,
            },
            highlight: QuoteTotals.DescontoAcimaDoLimite(totais, limite.Efetivo));

        await _uow.CommitAsync(ct);
        return (quote, linha, totais, null);
    }

    private QuoteItem NovaLinhaDeDesconto(Quote quote, IReadOnlyCollection<QuoteItem> itens) => new()
    {
        TenantId = quote.TenantId,
        QuoteId = quote.Id,
        Round = quote.CurrentRound,
        Type = QuoteItemType.Discount,
        Source = QuoteItemSource.Manual,
        Description = "Desconto",
        Quantity = 1m,
        Urgency = Urgency.Optional,
        // A linha de desconto não é decidida pelo cliente: ela acompanha o que ele aprovar.
        ApprovalStatus = ApprovalStatus.Approved,
        ApprovalAt = DateTime.UtcNow,
        SortOrder = (itens.Count == 0 ? 0 : itens.Max(i => i.SortOrder)) + 100,
    };

    /// <summary>Como a tela chama a marca de onde o benefício veio (NIVEIS §2.4).</summary>
    private static string RotuloDaFonte(string fonte) =>
        fonte == FonteDeBeneficio.Vip ? "Cliente+" : "nível do cliente";

    private static OsErro DescontoAcimaDoLimite(QuoteTotals.Resultado totais, LimiteDeDesconto limite) =>
        new(CodigosDeOrcamento.DescontoRequerAprovacao,
            $"O desconto chegou a {totais.PercentualDeDesconto:0.##} % e o limite sem aprovação é {limite.Efetivo:0.##} %" +
            (limite.Fonte == "nivel" ? " (do seu nível). " : ". ") +
            "Peça ao gerente ou ao dono para aplicar.");

    // ═════════════════════════════ enviar ═════════════════════════════

    /// <summary>Pedido de envio ao cliente (API §8 <c>POST …/enviar</c>).</summary>
    /// <param name="ValidadeDias">Dias de validade; nulo usa <c>QuoteValidityDays</c> (RN-18).</param>
    /// <param name="Telefone">Telefone de destino (sobrepõe o do cadastro).</param>
    /// <param name="ContatoId">Contato de PJ que recebe.</param>
    /// <param name="Mensagem">Texto editado na prévia; nulo usa o template semeado.</param>
    /// <param name="Papel">Papel de quem envia (a máquina de estados julga T11/T13/T16).</param>
    /// <param name="AtorId">Quem envia.</param>
    /// <param name="AtorNome">Nome de quem envia.</param>
    /// <param name="RowVersion">Concorrência do orçamento.</param>
    /// <param name="IdempotencyKey">Header <c>Idempotency-Key</c> repassado ao despachante.</param>
    public sealed record PedidoDeEnvio(
        int? ValidadeDias = null,
        string? Telefone = null,
        Guid? ContatoId = null,
        string? Mensagem = null,
        UserRole? Papel = null,
        Guid? AtorId = null,
        string? AtorNome = null,
        uint? RowVersion = null,
        string? IdempotencyKey = null,
        string? DocumentoDoCliente = null);

    /// <summary>Resultado do envio: orçamento, OS e a mensagem que entrou na fila.</summary>
    public sealed record ResultadoDeEnvio(Quote? Quote, ServiceOrder? Os, string Link, Guid? OutboxId,
        string? TransicaoAplicada, OsErro? Erro = null)
    {
        public bool Ok => Erro is null && Quote is not null;
        public static ResultadoDeEnvio Falha(OsErro erro) => new(null, null, string.Empty, null, null, erro);
    }

    /// <summary>
    /// T11/T13/T16 — envia o orçamento ao cliente. A ORDEM aqui importa: a transição é julgada ANTES
    /// de a Quote mudar de status, porque a máquina de estados lê os fatos do banco (via a ponte do
    /// módulo <c>os</c>) e um orçamento já marcado como <c>Sent</c> faria o veredicto mudar de
    /// sentido. Se o veredicto barrar, nada foi tocado.
    ///
    /// Estimativa em <c>Contact</c>/<c>Scheduled</c> NÃO é transição (RN-19): o link sai, o status da
    /// OS fica como está.
    ///
    /// <para>
    /// <b>Reenviar é livre</b> (pedido do dono, 13/12/2026): depois que a OS passou do orçamento
    /// — aprovado, em execução, aguardando peça, pronto, entregue — este método manda o link de
    /// novo e NÃO mexe no status da OS nem rebaixa a decisão já tomada. Ver
    /// <see cref="JaPassouDoOrcamento"/>. Antes disso, reenviar era impossível a partir do momento
    /// em que o cliente aprovava, que é justamente quando mais se reenvia ("manda de novo que eu
    /// perdi o link").
    /// </para>
    /// </summary>
    public async Task<ResultadoDeEnvio> EnviarAsync(Guid tenantId, Guid osId, PedidoDeEnvio pedido, CancellationToken ct)
    {
        var os = await OsAsync(tenantId, osId, ct);
        if (os is null) return ResultadoDeEnvio.Falha(new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        var quote = await VigenteAsync(tenantId, osId, ct);
        if (quote is null) return ResultadoDeEnvio.Falha(new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));
        if (!RowVersionConfere(quote, pedido.RowVersion)) return ResultadoDeEnvio.Falha(Conflito());

        var itens = await ItensAsync(tenantId, quote.Id, ct);
        var decidiveis = itens.Count(i => i.Type != QuoteItemType.Discount);
        if (decidiveis == 0)
            return ResultadoDeEnvio.Falha(new OsErro(CodigosDeOrcamento.OrcamentoVazio,
                "O orçamento está vazio: adicione pelo menos um item antes de enviar."));

        // CPF/CNPJ pedido na hora do envio (pedido do dono, 13/12/2026). OPCIONAL: sem ele o
        // orçamento sai do mesmo jeito. Mas quando vem, é aqui que entra no cadastro, porque é
        // aqui que o documento passa a valer para alguma coisa — o PDF o imprime, e é ele que
        // transforma o papel em peça que o cliente leva ao seguro ou à frota.
        //
        // NÃO SOBRESCREVE o que já existe: a gaveta só pergunta a quem não tem (`TemDocumento`),
        // e se dois envios correrem juntos o primeiro vale. Documento trocado por digitação às
        // pressas num envio é o tipo de alteração que ninguém procura depois.
        if (await GravarDocumentoAsync(tenantId, os.CustomerId, pedido.DocumentoDoCliente, ct) is { } erroDoDocumento)
            return ResultadoDeEnvio.Falha(erroDoDocumento);

        var settings = await SettingsAsync(tenantId, ct);
        var dias = Math.Clamp(pedido.ValidadeDias ?? settings.QuoteValidityDays, 1, 60);
        var agora = DateTime.UtcNow;

        var estimativaSemCarro = quote.IsEstimate
            && os.Status is ServiceOrderStatus.Contact or ServiceOrderStatus.Scheduled;

        string? transicao = null;
        if (!estimativaSemCarro && !JaPassouDoOrcamento(os.Status))
        {
            var dados = new DadosDaTransicao(
                Papel: pedido.Papel,
                AtorId: pedido.AtorId,
                AtorNome: pedido.AtorNome,
                FatosExtra: f => f with { ItensNoOrcamento = decidiveis, TemOrcamentoAberto = true });

            var r = await _os.AplicarEmAsync(os, ServiceOrderStatus.QuoteSent, dados, ct);
            if (!r.Ok) return ResultadoDeEnvio.Falha(r.Erro!);
            transicao = r.Transicao?.Codigo;
        }

        // REENVIO NÃO REBAIXA DECISÃO JÁ TOMADA. Um orçamento aprovado, com itens já executados,
        // voltando para `Sent` diria "aguardando cliente" no cabeçalho enquanto a execução mostra
        // "Feito" — e o aprovado já registrado viraria pendente de novo. Quem decidiu, decidiu; o
        // reenvio é só o link na mão do cliente outra vez.
        if (quote.Status is QuoteStatus.Draft or QuoteStatus.Expired) quote.Status = QuoteStatus.Sent;

        quote.SentAt = agora;
        quote.SentById = pedido.AtorId;
        quote.ValidUntil = agora.AddDays(dias);
        quote.ReminderSentAt = null;
        QuoteTotals.Recalcular(quote, itens);
        // ORC-12: carimba O QUE foi enviado. É o que deixa o "responda APROVO" defensável — a
        // palavra só aprova enquanto o conteúdo for o mesmo que o cliente leu. Depois do
        // `Recalcular`, para o hash pegar os totais já fechados.
        quote.SentContentHash = ConteudoDoOrcamento.Hash(quote, itens);

        var link = _links.AprovacaoDeOrcamento(os);

        _log.Log(tenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário", QuoteEventKeys.EntidadeQuote, quote.Id,
            "orcamento.enviado",
            new { osId = os.Id, versao = quote.Version, validadeDias = dias, total = quote.Total, transicao });

        var contexto = await _os.ContextoAsync(tenantId, osId, ct);
        if (contexto is not null)
        {
            var evento = new QuoteSentEvent(
                contexto with { UsuarioNome = pedido.AtorNome },
                Contexto(os, quote, itens, link),
                pedido.AtorId);
            AjustarDestino(evento, pedido.Telefone, pedido.Mensagem, pedido.IdempotencyKey);
            AnexarPdf(evento, await PdfDoEnvioAsync(os, quote, itens, link, ct));
            _db.AddEvent(evento);
        }

        await _uow.CommitAsync(ct);

        var outboxId = await UltimaMensagemAsync(tenantId, QuoteEventKeys.Sent, quote.Id, ct);
        return new ResultadoDeEnvio(quote, os, link, outboxId, transicao);
    }

    /// <summary>
    /// RN-14 — envia ao cliente os itens <c>Pending</c> do round atual, pelo MESMO link
    /// (<c>quote.additional_authorization</c>). Não é transição: a OS segue em execução.
    /// </summary>
    public async Task<ResultadoDeEnvio> EnviarRoundAsync(Guid tenantId, Guid osId, PedidoDeEnvio pedido, CancellationToken ct)
    {
        var os = await OsAsync(tenantId, osId, ct);
        if (os is null) return ResultadoDeEnvio.Falha(new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        var quote = await VigenteAsync(tenantId, osId, ct);
        if (quote is null) return ResultadoDeEnvio.Falha(new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));
        if (!RowVersionConfere(quote, pedido.RowVersion)) return ResultadoDeEnvio.Falha(Conflito());

        var itens = await ItensAsync(tenantId, quote.Id, ct);
        var pendentes = itens
            .Where(i => i.ApprovalStatus == ApprovalStatus.Pending && i.Type != QuoteItemType.Discount)
            .ToList();
        if (pendentes.Count == 0)
            return ResultadoDeEnvio.Falha(new OsErro(CodigosDeOrcamento.OrcamentoVazio,
                "Não há item novo aguardando autorização do cliente."));

        var round = pendentes.Max(i => i.Round);
        quote.CurrentRound = round;
        os.HasPendingQuote = true;
        QuoteTotals.Recalcular(quote, itens);
        quote.SentContentHash = ConteudoDoOrcamento.Hash(quote, itens);

        var link = _links.AprovacaoDeOrcamento(os);
        var extra = pendentes[0];
        var valorDoRound = QuoteTotals.Somar(pendentes).Total;

        _log.Log(tenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário", QuoteEventKeys.EntidadeQuote, quote.Id,
            "orcamento.round_enviado", new { osId = os.Id, round, itens = pendentes.Count, valor = valorDoRound });

        var contexto = await _os.ContextoAsync(tenantId, osId, ct);
        if (contexto is not null)
        {
            var descricao = pendentes.Count == 1
                ? extra.Description
                : $"{extra.Description} e mais {pendentes.Count - 1} item(ns)";
            var evento = new QuoteAdditionalAuthorizationEvent(
                contexto with { UsuarioNome = pedido.AtorNome },
                Contexto(os, quote, itens, link, itemExtra: descricao, itemExtraValor: valorDoRound),
                pedido.AtorId);
            AjustarDestino(evento, pedido.Telefone, pedido.Mensagem, pedido.IdempotencyKey);
            _db.AddEvent(evento);
        }

        await _uow.CommitAsync(ct);

        var outboxId = await UltimaMensagemAsync(tenantId, QuoteEventKeys.AdditionalAuthorization, quote.Id, ct);
        return new ResultadoDeEnvio(quote, os, link, outboxId, null);
    }

    /// <summary>
    /// RN-18 — renova a validade de um orçamento vencido: volta a <c>Sent</c> com prazo novo e libera
    /// o lembrete. Não dispara mensagem (quem quer avisar o cliente usa "Reenviar", que é T16) —
    /// API §8 não lista evento para esta ação.
    /// </summary>
    public async Task<(Quote? Quote, OsErro? Erro)> RenovarValidadeAsync(Guid tenantId, Guid osId, int dias,
        Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct)
    {
        var quote = await VigenteAsync(tenantId, osId, ct);
        if (quote is null) return (null, new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));
        if (!RowVersionConfere(quote, rowVersion)) return (null, Conflito());

        if (quote.Status is not (QuoteStatus.Expired or QuoteStatus.Sent))
            return (quote, new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                "Só dá para renovar a validade de um orçamento enviado ou vencido."));

        var janela = Math.Clamp(dias <= 0 ? (await SettingsAsync(tenantId, ct)).QuoteValidityDays : dias, 1, 60);
        var antes = quote.ValidUntil;
        quote.Status = QuoteStatus.Sent;
        quote.ValidUntil = DateTime.UtcNow.AddDays(janela);
        quote.ReminderSentAt = null;

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", QuoteEventKeys.EntidadeQuote, quote.Id,
            "orcamento.validade_renovada", new { osId, dias = janela, de = antes, para = quote.ValidUntil });

        await _uow.CommitAsync(ct);
        return (quote, null);
    }

    // ═════════════════════════════ nova versão ═════════════════════════════

    /// <summary>
    /// RN-15 — nova versão. A anterior vira <c>Superseded</c> e os itens APROVADOS são copiados com o
    /// mesmo <c>ApprovalStatus</c> (o cliente não precisa aprovar de novo o que já aprovou); os
    /// demais voltam a <c>Pending</c>. Só é permitido quando a vigente está <c>Rejected</c>/
    /// <c>Expired</c> ou quando nada foi aprovado ainda.
    /// </summary>
    public async Task<(Quote? Quote, OsErro? Erro)> NovaVersaoAsync(Guid tenantId, Guid osId,
        Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct)
    {
        var os = await OsAsync(tenantId, osId, ct);
        if (os is null) return (null, new OsErro(CodigosDeOrcamento.NaoEncontrado, "OS não encontrada."));

        var anterior = await VigenteAsync(tenantId, osId, ct);
        if (anterior is null) return (null, new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));
        if (!RowVersionConfere(anterior, rowVersion)) return (null, Conflito());

        var itensAnteriores = await ItensAsync(tenantId, anterior.Id, ct, rastrear: false);
        var temAprovado = itensAnteriores.Any(i => i.ApprovalStatus == ApprovalStatus.Approved && i.Type != QuoteItemType.Discount);

        if (temAprovado && anterior.Status is not (QuoteStatus.Rejected or QuoteStatus.Expired))
            return (anterior, new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                "Já há itens aprovados nesta versão. Para mudar o combinado, adicione itens ao round atual " +
                "ou espere o orçamento ser recusado/vencer."));

        var maiorVersao = await _db.Quotes.AsNoTracking()
            .Where(q => q.TenantId == tenantId && q.ServiceOrderId == osId)
            .MaxAsync(q => (int?)q.Version, ct) ?? anterior.Version;

        anterior.Status = QuoteStatus.Superseded;

        var nova = NovaQuote(os, maiorVersao + 1, anterior.IsEstimate);
        nova.Notes = anterior.Notes;
        _db.Quotes.Add(nova);

        var ordem = 0;
        var copiados = new List<QuoteItem>();
        foreach (var antigo in itensAnteriores.OrderBy(i => i.Round).ThenBy(i => i.SortOrder))
        {
            var aprovado = antigo.ApprovalStatus == ApprovalStatus.Approved;
            var copia = new QuoteItem
            {
                TenantId = tenantId,
                QuoteId = nova.Id,
                Round = 1,
                Type = antigo.Type,
                Source = antigo.Source,
                ServiceCatalogItemId = antigo.ServiceCatalogItemId,
                PartId = antigo.PartId,
                KitId = antigo.KitId,
                MaintenanceTypeId = antigo.MaintenanceTypeId,
                Description = antigo.Description,
                Explanation = antigo.Explanation,
                Quantity = antigo.Quantity,
                UnitPrice = antigo.UnitPrice,
                Discount = antigo.Discount,
                EstimatedMinutes = antigo.EstimatedMinutes,
                Urgency = antigo.Urgency,
                ApprovalStatus = aprovado ? ApprovalStatus.Approved : ApprovalStatus.Pending,
                ApprovalAt = aprovado ? antigo.ApprovalAt : null,
                PartSourcing = antigo.PartSourcing,
                SupplierId = antigo.SupplierId,
                CostPrice = antigo.CostPrice,
                ExpectedReturnAt = antigo.ExpectedReturnAt,
                AssignedUserId = antigo.AssignedUserId,
                ExecutionStatus = antigo.ExecutionStatus == ExecutionStatus.Skipped ? ExecutionStatus.NotStarted : antigo.ExecutionStatus,
                BlockReason = antigo.BlockReason,
                WarrantyDays = antigo.WarrantyDays,
                WarrantyKm = antigo.WarrantyKm,
                IsCoveredByWarranty = antigo.IsCoveredByWarranty,
                SortOrder = ++ordem,
            };
            copia.RecalcularTotal();
            _db.QuoteItems.Add(copia);
            copiados.Add(copia);
        }

        QuoteTotals.Recalcular(nova, copiados);
        QuoteTotals.AplicarNaOs(os, copiados);
        AtualizarPendencia(os, copiados);

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", QuoteEventKeys.EntidadeQuote, nova.Id,
            "orcamento.nova_versao",
            new { osId = os.Id, de = anterior.Version, para = nova.Version, itens = copiados.Count, aprovadosMantidos = copiados.Count(i => i.ApprovalStatus == ApprovalStatus.Approved) },
            highlight: true);

        await _uow.CommitAsync(ct);
        return (nova, null);
    }

    // ═════════════════════════════ terceiro ═════════════════════════════

    /// <summary>
    /// ORC-06 / RN-20 — "Retornou do terceiro": o item vai a <c>Done</c> e desbloqueia. Não mexe no
    /// status da OS: quem retoma a execução é o módulo <c>execucao</c> (T25).
    /// </summary>
    public async Task<(QuoteItem? Item, OsErro? Erro)> TerceiroRetornouAsync(Guid tenantId, Guid osId, Guid itemId,
        Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var quote = await VigenteAsync(tenantId, osId, ct);
        if (quote is null) return (null, new OsErro(CodigosDeOrcamento.NaoEncontrado, "Esta OS não tem orçamento."));

        var item = await _db.QuoteItems
            .FirstOrDefaultAsync(i => i.Id == itemId && i.QuoteId == quote.Id && i.TenantId == tenantId, ct);
        if (item is null) return (null, new OsErro(CodigosDeOrcamento.NaoEncontrado, "Item não encontrado neste orçamento."));

        if (item.Type != QuoteItemType.ThirdParty)
            return (item, new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                "Esta ação é só para item de serviço de terceiro."));

        item.ExecutionStatus = ExecutionStatus.Done;
        item.CompletedAt = DateTime.UtcNow;
        item.BlockReason = null;

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", QuoteEventKeys.EntidadeQuoteItem, item.Id,
            "orcamento.terceiro_retornou", new { osId, item.Description, item.SupplierId });

        await _uow.CommitAsync(ct);
        return (item, null);
    }

    // ═════════════════════════════ apoio ═════════════════════════════

    internal Task<ServiceOrder?> OsAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
        _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);

    public async Task<TenantSettings> SettingsAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId, ct) ?? new TenantSettings { TenantId = tenantId };

    /// <summary>
    /// RN-13 + NIVEIS §3.3 — o limite de desconto sem aprovação que vale para ESTA pessoa.
    ///
    /// <para>
    /// Duas fontes e a regra é o MAIOR: o limite geral da oficina
    /// (<c>TenantSettings.MaxDiscountPercentWithoutApproval</c>) e o limite do nível da pessoa
    /// (<c>EfeitosDoNivel.LimiteDeDesconto</c>). O nível é AUTONOMIA: ele amplia o que a pessoa pode
    /// fazer sozinha e nunca reduz — o degrau base padrão concede <c>0</c>, e com o maior-vence isso
    /// deixa o limite da oficina exatamente como está hoje.
    /// </para>
    ///
    /// <para>
    /// Nenhuma flag é conferida aqui: a porta já devolve <see cref="EfeitosDoNivel.Neutro"/> com o
    /// módulo (ou a flag da oficina) desligado.
    /// </para>
    /// </summary>
    /// <param name="Efetivo">O limite que vale: o maior dos dois.</param>
    /// <param name="DaOficina">O limite geral configurado em Configurações.</param>
    /// <param name="DoNivel">O limite do nível da pessoa; <c>null</c> = o nível não concede nada.</param>
    public sealed record LimiteDeDesconto(decimal Efetivo, decimal DaOficina, decimal? DoNivel)
    {
        /// <summary>"nivel" quando o do nível venceu; "oficina" no resto (inclusive no empate).</summary>
        public string Fonte => DoNivel is { } n && n > DaOficina ? "nivel" : "oficina";
    }

    /// <summary>
    /// Limite efetivo de desconto para <paramref name="usuarioId"/>. Sem usuário (job, worker, link
    /// público) vale só o da oficina — nível é de pessoa, e um job não tem nível.
    ///
    /// <para>
    /// <paramref name="settings"/> é para quem JÁ leu as configurações na mesma requisição (a aba
    /// Orçamento lê, por causa da validade e do sinal): sem isso a mesma linha de
    /// <c>tenant_settings</c> seria lida duas vezes por resposta.
    /// </para>
    /// </summary>
    public async Task<LimiteDeDesconto> LimiteDeDescontoAsync(Guid tenantId, Guid? usuarioId, CancellationToken ct,
        TenantSettings? settings = null)
    {
        var daOficina = (settings ?? await SettingsAsync(tenantId, ct)).MaxDiscountPercentWithoutApproval;
        if (usuarioId is not { } id) return new LimiteDeDesconto(daOficina, daOficina, null);

        var efeitos = await _niveisDaEquipe.EfeitosAsync(tenantId, id, ct);
        var doNivel = efeitos.LimiteDeDesconto;
        var efetivo = doNivel is { } n && n > daOficina ? n : daOficina;
        return new LimiteDeDesconto(efetivo, daOficina, doNivel);
    }

    // ───────────────────────── desconto do nível do cliente (NIVEIS §1.4) ─────────────────────────

    /// <summary>
    /// O desconto que o NÍVEL DO CLIENTE sugere nesta OS, e o que está aplicado hoje.
    ///
    /// <para>
    /// É SUGESTÃO, nunca aplicação automática (NIVEIS §1.4: "o orçamento sugere o percentual do
    /// nível"). A tela mostra o número, de qual marca ele veio e o que acontece ao aplicar —
    /// percentual que aparece sozinho na conta, sem dizer de onde saiu, é lido como erro de conta.
    /// </para>
    /// </summary>
    /// <param name="Percentual">O percentual do nível (0 = o nível não concede desconto).</param>
    /// <param name="Fonte">"degrau" ou "vip" (NIVEIS §2.4: a linha que VENCEU o melhor-dos-dois).</param>
    /// <param name="PercentualAtual">Desconto efetivo já aplicado no orçamento (RN-13).</param>
    /// <param name="PercentualEfetivo">O que valeria depois de aplicar: o MAIOR dos dois.</param>
    /// <param name="JaAtendido">O desconto manual já é maior ou igual: aplicar não mudaria nada.</param>
    public sealed record DescontoDoNivel(
        decimal Percentual,
        string? Fonte,
        decimal PercentualAtual,
        decimal PercentualEfetivo,
        bool JaAtendido)
    {
        public static readonly DescontoDoNivel Nenhum = new(0m, null, 0m, 0m, true);

        /// <summary>Há percentual de nível para a tela oferecer.</summary>
        public bool Existe => Percentual > 0m;
    }

    /// <summary>
    /// Lê o desconto sugerido pelo nível do cliente da OS. Nunca lança e nunca é nulo: sem módulo,
    /// sem nível ou sem cliente, devolve <see cref="DescontoDoNivel.Nenhum"/>.
    ///
    /// <para>
    /// <paramref name="percentualAtual"/> é para quem já somou os totais na mesma requisição (a aba
    /// Orçamento soma): sem isso, a quote e os itens seriam relidos só para recalcular um percentual
    /// que a resposta já tem em mão.
    /// </para>
    /// </summary>
    public async Task<DescontoDoNivel> DescontoDoNivelAsync(Guid tenantId, Guid osId, CancellationToken ct,
        decimal? percentualAtual = null)
    {
        var os = await _db.ServiceOrders.AsNoTracking()
            .Where(o => o.Id == osId && o.TenantId == tenantId)
            .Select(o => new { o.CustomerId })
            .FirstOrDefaultAsync(ct);
        if (os is null) return DescontoDoNivel.Nenhum;

        var beneficios = await _niveisDoCliente.BeneficiosAsync(tenantId, os.CustomerId, ct);
        var atual = percentualAtual ?? await PercentualDeDescontoAtualAsync(tenantId, osId, ct);

        if (beneficios.DescontoPercentual <= 0m)
            return new DescontoDoNivel(0m, null, atual, atual, true);

        var fonte = beneficios.Linhas
            .FirstOrDefault(l => l.Chave == "descontoPercentual")?.Fonte ?? FonteDeBeneficio.Degrau;

        var efetivo = Math.Max(beneficios.DescontoPercentual, atual);
        return new DescontoDoNivel(beneficios.DescontoPercentual, fonte, atual, efetivo, atual >= beneficios.DescontoPercentual);
    }

    /// <summary>
    /// Aplica o desconto do nível do cliente — e o MAIOR VENCE (NIVEIS §1.4, que é contrato): se o
    /// desconto manual da OS já é maior, nada é alterado e a resposta diz isso. O do nível nunca
    /// reduz um desconto que alguém deu na mão.
    /// </summary>
    public async Task<(Quote? Quote, QuoteItem? Item, QuoteTotals.Resultado Totais, DescontoDoNivel Nivel, OsErro? Erro)>
        AplicarDescontoDoNivelAsync(Guid tenantId, Guid osId, bool podeDescontoAcimaDoLimite,
            Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct)
    {
        var nivel = await DescontoDoNivelAsync(tenantId, osId, ct);

        if (!nivel.Existe)
            return (null, null, QuoteTotals.Resultado.Vazio, nivel, new OsErro(CodigosDeOrcamento.OperacaoInvalida,
                "O nível deste cliente não concede desconto automático."));

        // Maior vence: o manual já cobre o do nível, então aplicar seria REDUZIR. Não é erro — é a
        // regra — e a tela precisa poder dizer "já está melhor que o do nível".
        if (nivel.JaAtendido)
        {
            var quoteAtual = await VigenteAsync(tenantId, osId, ct, rastrear: false);
            var itensAtuais = quoteAtual is null ? [] : await ItensAsync(tenantId, quoteAtual.Id, ct, rastrear: false);
            return (quoteAtual, null, QuoteTotals.Somar(itensAtuais), nivel, null);
        }

        var (quote, linha, totais, erro) = await AplicarDescontoAsync(tenantId, osId, percentual: true,
            nivel.Percentual, podeDescontoAcimaDoLimite, atorId, atorNome, rowVersion, ct, nivel.Fonte);

        return (quote, linha, totais, nivel, erro);
    }

    /// <summary>Percentual de desconto efetivo do orçamento vigente (0 sem orçamento).</summary>
    private async Task<decimal> PercentualDeDescontoAtualAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var quote = await VigenteAsync(tenantId, osId, ct, rastrear: false);
        if (quote is null) return 0m;
        var itens = await ItensAsync(tenantId, quote.Id, ct, rastrear: false);
        return QuoteTotals.Somar(itens).PercentualDeDesconto;
    }

    /// <summary>RN-14 — <c>HasPendingQuote</c> só fica ligado enquanto houver item esperando o cliente.</summary>
    internal static void AtualizarPendencia(ServiceOrder os, IReadOnlyCollection<QuoteItem> itens) =>
        os.HasPendingQuote = itens.Any(i => i.ApprovalStatus == ApprovalStatus.Pending && i.Type != QuoteItemType.Discount);

    /// <summary>Monta o <see cref="QuoteContexto"/> dos eventos a partir dos itens já carregados.</summary>
    internal QuoteContexto Contexto(ServiceOrder os, Quote quote, IReadOnlyCollection<QuoteItem> itens,
        string? link = null, string? motivoRecusa = null, string? itemExtra = null, decimal? itemExtraValor = null)
    {
        var decidiveis = itens.Where(i => i.Type != QuoteItemType.Discount).ToList();
        return new QuoteContexto(
            quote.Id,
            quote.Version,
            quote.CurrentRound,
            quote.Total,
            quote.ApprovedTotal,
            decidiveis.Count,
            decidiveis.Count(i => i.ApprovalStatus == ApprovalStatus.Approved),
            quote.ValidUntil,
            link ?? _links.AprovacaoDeOrcamento(os),
            quote.IsEstimate,
            motivoRecusa,
            itemExtra,
            itemExtraValor,
            ItensParaMensagem.Montar(itens));
    }

    /// <summary>
    /// Telefone de destino e texto já pronto, quando a tela os informou (API §8: destinatário +
    /// prévia editável). As chaves reservadas são as de <c>DomainEventKeys</c> — é como o
    /// despachante aceita sobrepor template e destinatário sem rota nova.
    /// </summary>
    /// <summary>
    /// O PDF do orçamento para anexar à mensagem (ORC-13), ou <c>null</c>.
    ///
    /// Engole a falha de propósito: gerar documento é a parte que mais pode dar errado (fonte,
    /// disco, storage remoto fora do ar) e a mensagem com o link funciona sem ele. Orçamento
    /// parado porque o anexo não saiu seria um preço alto demais — o erro vai para o log e a vida
    /// segue em texto.
    /// </summary>
    private async Task<OrcamentoPdfService.Arquivo?> PdfDoEnvioAsync(ServiceOrder os, Quote quote,
        IReadOnlyCollection<QuoteItem> itens, string? link, CancellationToken ct)
    {
        if (_pdf is null) return null;
        try
        {
            var comoAprovar = link is null
                ? "Para aprovar, responda APROVO no WhatsApp."
                : $"Para aprovar tudo, responda APROVO no WhatsApp. Para escolher item por item: {link}";
            return await _pdf.GerarAsync(os.TenantId, os, quote, itens, comoAprovar, ct);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Falha ao gerar o PDF do orçamento da OS {Os}; a mensagem sai em texto.", os.Id);
            return null;
        }
    }

    /// <summary>
    /// Pendura o PDF do orçamento (ORC-13) na mensagem que vai ao cliente. O despachante vê as
    /// chaves de mídia e troca o canal para <c>WhatsAppMedia</c>; a uazapi busca o arquivo pela URL
    /// na hora de enviar, por isso ela sai com validade de sete dias.
    ///
    /// Melhor esforço de propósito: se a geração falhar, a mensagem sai como TEXTO com o link, que
    /// é exatamente o que ela era antes. Orçamento parado porque o PDF não gerou seria um preço
    /// alto demais por um anexo.
    /// </summary>
    private static void AnexarPdf(QuoteEvent evento, OrcamentoPdfService.Arquivo? pdf)
    {
        if (pdf is null || evento.Variables is not Dictionary<string, object?> v) return;
        v[DomainEventKeys.MidiaUrl] = pdf.Url;
        v[DomainEventKeys.MidiaTipo] = "document";
        v[DomainEventKeys.MidiaNome] = pdf.Nome;
    }

    private static void AjustarDestino(QuoteEvent evento, string? telefone, string? mensagem, string? idempotencyKey)
    {
        if (evento.Variables is not Dictionary<string, object?> v) return;
        if (!string.IsNullOrWhiteSpace(telefone)) v[DomainEventKeys.TelefoneCliente] = telefone.Trim();
        if (!string.IsNullOrWhiteSpace(mensagem)) v[DomainEventKeys.TextoPronto] = mensagem.Trim();
        if (!string.IsNullOrWhiteSpace(idempotencyKey)) v[DomainEventKeys.IdempotencyKey] = idempotencyKey.Trim();
    }

    /// <summary>
    /// Id da <c>OutboxMessage</c> que o despachante acabou de criar para este evento (API §8 devolve
    /// <c>mensagem: {outboxId, status}</c>). Melhor esforço: sem o módulo <c>mensagens</c>, nulo.
    /// </summary>
    private async Task<Guid?> UltimaMensagemAsync(Guid tenantId, string eventKey, Guid entityId, CancellationToken ct)
    {
        try
        {
            return await _db.OutboxMessages.AsNoTracking()
                .Where(m => m.TenantId == tenantId && m.EventKey == eventKey && m.EntityId == entityId)
                .OrderByDescending(m => m.CreatedAt)
                .Select(m => (Guid?)m.Id)
                .FirstOrDefaultAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogDebug(ex, "Sem fila de mensagens para ler o outboxId.");
            return null;
        }
    }

    internal static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
