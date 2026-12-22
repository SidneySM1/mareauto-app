using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Niveis;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.NiveisEquipe;

/// <summary>
/// Erro de negócio do lado equipe no formato que a API publica (<c>{error, code}</c>, API §0). O
/// serviço DEVOLVE isto em vez de lançar: a Infrastructure não conhece <c>IResult</c>.
/// </summary>
public sealed record NiveisEquipeErro(string Code, string Mensagem, bool NaoEncontrado = false, bool Conflito = false)
{
    /// <summary>
    /// Códigos de API §24 do módulo <c>niveis</c>. Espelham <c>Erros.Codigos</c>, que a
    /// Infrastructure não referencia — e os cinco de níveis ainda não existem lá (ver o relatório).
    /// </summary>
    public static class Codigos
    {
        public const string Validacao = "validacao";
        public const string NaoEncontrado = "nao_encontrado";
        public const string MotivoObrigatorio = "motivo_obrigatorio";
        public const string RegraInvalida = "regra_invalida";
        public const string DegrauBaseObrigatorio = "degrau_base_obrigatorio";
        public const string DegrauEmUso = "degrau_em_uso";
        public const string NiveisDesligado = "niveis_desligado";
    }

    public static NiveisEquipeErro Invalido(string mensagem) => new(Codigos.Validacao, mensagem);

    public static NiveisEquipeErro NaoAchou(string mensagem) => new(Codigos.NaoEncontrado, mensagem, NaoEncontrado: true);

    public static NiveisEquipeErro SemMotivo(string mensagem) => new(Codigos.MotivoObrigatorio, mensagem);

    public static NiveisEquipeErro Regra(string mensagem) => new(Codigos.RegraInvalida, mensagem);

    public static NiveisEquipeErro SemBase() => new(Codigos.DegrauBaseObrigatorio,
        "A escada precisa de exatamente um degrau de ordem 1 — é o degrau de todo mundo, e ele não pode sair.");

    public static NiveisEquipeErro EmUso(string mensagem) => new(Codigos.DegrauEmUso, mensagem, Conflito: true);

    public static NiveisEquipeErro Desligado() => new(Codigos.NiveisDesligado,
        "Os níveis da equipe estão desligados. Ligue em Configurações › Níveis.", Conflito: true);
}

// ───────────────────────── Contratos de leitura/escrita do serviço ─────────────────────────

/// <summary>Um degrau como a tela de régua manda (<c>PUT /api/niveis/equipe/niveis</c>). <c>Id</c> nulo = degrau novo.</summary>
public sealed record NivelParaSalvar(
    Guid? Id, string Nome, int Ordem, string? Cor, string? RequisitosJson, string? EfeitosJson, bool Ativo);

/// <summary>Um degrau na resposta da régua, com quantas pessoas estão nele hoje.</summary>
public sealed record NivelDaConfig(
    Guid Id, string Nome, int Ordem, string? Cor, string? RequisitosJson, string? EfeitosJson, bool Ativo, int Pessoas);

/// <summary>Resposta de <c>GET /api/niveis/equipe/config</c>.</summary>
public sealed record ConfigDaEquipe(
    bool Ligado, bool RankingPublico, IReadOnlyList<NivelDaConfig> Niveis, DateTime? CalculadoEm);

/// <summary>Uma linha da lista da equipe.</summary>
public sealed record LinhaDaEquipe(
    Guid UserId, string Nome, UserRole Papel, string? AvatarUrl,
    NivelDaEquipe? Nivel, int Pontos, DateTime? NivelDesde, DateTime? CalculadoEm, bool TemQuedaPendente);

/// <summary>Uma mudança de nível no histórico (API §25: <c>{de, para, motivo, automatico, por, em}</c>).</summary>
public sealed record ItemDoHistorico(
    string? De, string? Para, string Motivo, bool Automatico, string Por, DateTime Em);

/// <summary>Queda que o cálculo sugeriu e espera confirmação (NIVEIS §3.4).</summary>
public sealed record QuedaSugerida(Guid NivelId, string Nome, string? Cor, int Ordem, string Motivo, DateTime SugeridoEm);

/// <summary>Uma linha de <c>GET /api/niveis/equipe/pendentes</c>.</summary>
public sealed record QuedaPendente(
    Guid UserId, string Nome, UserRole Papel, NivelDaEquipe? De, QuedaSugerida Para, int Pontos);

/// <summary>O degrau seguinte e o que falta para alcançá-lo.</summary>
public sealed record ProximoNivel(
    Guid Id, string Nome, string? Cor, int Ordem, string Requisito, IReadOnlyList<string> Faltam);

/// <summary>Resposta de <c>GET /api/niveis/equipe/{userId}</c>.</summary>
public sealed record DetalheDaPessoa(
    Guid UserId,
    string Nome,
    UserRole Papel,
    string? AvatarUrl,
    NivelDaEquipe? Nivel,
    int Pontos,
    DateTime? NivelDesde,
    DateTime? CalculadoEm,
    int JanelaDias,
    ProximoNivel? Proximo,
    QuedaSugerida? Pendente,
    IReadOnlyList<MetricasDaEquipe.LinhaDeMetrica> Metricas,
    IReadOnlyList<ItemDoHistorico> Historico,
    string? Observacao);

/// <summary>O que o cálculo fez — o job registra no log e o recálculo manual devolve.</summary>
public sealed record ResultadoDoCalculo(
    bool Ligado, int Pessoas, int Classificados, int Subiram, int QuedasSugeridas, DateTime CalculadoEm)
{
    public static ResultadoDoCalculo Desligado(DateTime agora) => new(false, 0, 0, 0, 0, agora);
}

/// <summary>Serviço do lado EQUIPE do módulo <c>niveis</c> (NIVEIS §3; API §25.1 e §25.3).</summary>
public interface INiveisEquipeService
{
    Task<ConfigDaEquipe> ConfigAsync(Guid tenantId, CancellationToken ct);

    /// <summary>Salva a escada inteira. NÃO comita: o endpoint fecha com <c>IUnitOfWork.CommitAsync</c> e relê.</summary>
    Task<NiveisEquipeErro?> SalvarNiveisAsync(
        Guid tenantId, IReadOnlyList<NivelParaSalvar> niveis, CancellationToken ct);

    /// <summary>Liga/desliga o mural (<c>TeamRankingPublic</c>). NÃO comita.</summary>
    Task<NiveisEquipeErro?> SalvarRankingAsync(Guid tenantId, bool publico, CancellationToken ct);

    /// <summary><paramref name="soEsteUsuario"/> preenchido recorta na própria pessoa (NIVEIS §3.4).</summary>
    Task<IReadOnlyList<LinhaDaEquipe>> ListarAsync(Guid tenantId, Guid? soEsteUsuario, CancellationToken ct);

    Task<(DetalheDaPessoa? Detalhe, NiveisEquipeErro? Erro)> VerAsync(
        Guid tenantId, Guid userId, bool comHistorico, CancellationToken ct);

    Task<IReadOnlyList<QuedaPendente>> PendentesAsync(Guid tenantId, CancellationToken ct);

    /// <summary>Aplica subida ou confirma queda, sempre com motivo. NÃO comita.</summary>
    Task<NiveisEquipeErro?> AplicarNivelAsync(
        Guid tenantId, Guid userId, Guid nivelId, string motivo, Guid? actorId, string? actorName, CancellationToken ct);

    /// <summary>Recalcula a equipe inteira. <b>Comita</b> (ver o resumo da implementação).</summary>
    Task<ResultadoDoCalculo> RecalcularAsync(Guid tenantId, CancellationToken ct);
}

/// <summary>
/// O lado EQUIPE do módulo <c>niveis</c> (NIVEIS §3).
///
/// <para>
/// <b>Subida é automática; queda pede uma pessoa.</b> É a regra que molda este arquivo inteiro
/// (NIVEIS §3.4). <see cref="RecalcularAsync"/> promove sozinho, mas quando a conta dá queda ele NÃO
/// mexe no nível: grava a sugestão no perfil, que é o que <c>GET /api/niveis/equipe/pendentes</c>
/// mostra, e espera o gerente em <see cref="AplicarNivelAsync"/>. Rebaixar alguém de madrugada por
/// causa de um trimestre fraco é o tipo de automação que destrói a confiança no número — e um número
/// em que a equipe não confia não muda comportamento nenhum.
/// </para>
///
/// <para>
/// <b>Quem comita.</b> As mutações de endpoint (<see cref="SalvarNiveisAsync"/>,
/// <see cref="SalvarRankingAsync"/>, <see cref="AplicarNivelAsync"/>) só enfileiram e devolvem o
/// erro (ou <c>null</c>); o endpoint fecha com <c>IUnitOfWork.CommitAsync</c> e SÓ DEPOIS relê para
/// responder — se relesse antes, a resposta mostraria o estado anterior, porque consulta ao banco
/// não vê o que o <c>ChangeTracker</c> ainda não gravou. <see cref="RecalcularAsync"/> é a exceção e
/// comita por dentro: quem o chama é o <c>SchedulerWorker</c>, que não tem como saber se o job
/// escreveu algo.
/// </para>
/// </summary>
public sealed class NiveisEquipeService : INiveisEquipeService
{
    /// <summary>
    /// Papéis que entram na conta: quem põe a mão no carro. As métricas de NIVEIS §3.2 são todas de
    /// execução (apontamento, checklist, garantia, prazo da ordem), então classificar Recepção ou
    /// Financeiro por elas daria um número sem significado — e número sem significado é pior que
    /// nenhum. Quem não está aqui ainda abre a própria página e lê a explicação.
    /// </summary>
    public static readonly IReadOnlyList<UserRole> PapeisComNivel = [UserRole.Mechanic, UserRole.MechanicAssistant];

    /// <summary>Mínimo de caracteres do motivo. Três porque "ok" não é motivo e o histórico é para sempre.</summary>
    public const int MinimoDoMotivo = 3;

    public const int MaximoDoMotivo = 400;

    /// <summary>Quantas linhas de histórico a tela da pessoa recebe.</summary>
    public const int LimiteDoHistorico = 50;

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly AppDbContext _db;
    private readonly MetricasDaEquipe _metricas;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _auditoria;
    private readonly TimeProvider _relogio;

    public NiveisEquipeService(
        AppDbContext db,
        MetricasDaEquipe metricas,
        IUnitOfWork uow,
        IActivityLogger auditoria,
        TimeProvider? relogio = null)
    {
        _db = db;
        _metricas = metricas;
        _uow = uow;
        _auditoria = auditoria;
        _relogio = relogio ?? TimeProvider.System;
    }

    private DateTime Agora => _relogio.GetUtcNow().UtcDateTime;

    // ───────────────────────── Régua (API §25.1) ─────────────────────────

    public async Task<ConfigDaEquipe> ConfigAsync(Guid tenantId, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => new { s.TiersEnabled, s.TeamLevelsEnabled, s.TeamRankingPublic })
            .FirstOrDefaultAsync(ct);

        var niveis = await _db.TeamLevels.AsNoTracking()
            .Where(n => n.TenantId == tenantId)
            .OrderBy(n => n.Order).ThenBy(n => n.Name)
            .ToListAsync(ct);

        var pessoasPorNivel = await _db.TeamMemberProfiles.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.TeamLevelId != null)
            .GroupBy(p => p.TeamLevelId!.Value)
            .Select(g => new { NivelId = g.Key, Qtd = g.Count() })
            .ToDictionaryAsync(x => x.NivelId, x => x.Qtd, ct);

        var calculados = await _db.TeamMemberProfiles.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.CalculatedAt != null)
            .OrderByDescending(p => p.CalculatedAt)
            .Select(p => p.CalculatedAt)
            .FirstOrDefaultAsync(ct);

        return new ConfigDaEquipe(
            Ligado: settings is { TiersEnabled: true, TeamLevelsEnabled: true },
            RankingPublico: settings?.TeamRankingPublic ?? false,
            Niveis: niveis.Select(n => new NivelDaConfig(
                n.Id, n.Name, n.Order, n.Color, n.RequirementsJson, n.EffectsJson, n.IsActive,
                pessoasPorNivel.TryGetValue(n.Id, out var q) ? q : 0)).ToList(),
            CalculadoEm: calculados);
    }

    public async Task<NiveisEquipeErro?> SalvarNiveisAsync(
        Guid tenantId, IReadOnlyList<NivelParaSalvar> niveis, CancellationToken ct)
    {
        if (niveis.Count == 0)
            return NiveisEquipeErro.Invalido("A escada precisa de pelo menos um degrau.");

        if (niveis.Count(n => n.Ordem == TeamLevel.OrdemDaBase) != 1)
            return NiveisEquipeErro.SemBase();

        // Nome e ordem repetidos são conferidos AQUI e não por índice único: a escada é salva
        // inteira, e trocar dois degraus de posição faria o índice quebrar no meio do swap (ver a
        // Configuration). A mensagem diz qual repetiu, que é o que a tela precisa mostrar.
        var nomeRepetido = niveis.GroupBy(n => (n.Nome ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(g => g.Count() > 1);
        if (nomeRepetido is not null)
            return NiveisEquipeErro.Invalido(
                $"Há mais de um degrau chamado \"{nomeRepetido.Key}\". Cada degrau precisa de um nome próprio.");

        var ordemRepetida = niveis.GroupBy(n => n.Ordem).FirstOrDefault(g => g.Count() > 1);
        if (ordemRepetida is not null)
            return NiveisEquipeErro.Invalido(
                $"Há mais de um degrau na posição {ordemRepetida.Key}. Cada degrau ocupa uma posição.");

        var existentes = await _db.TeamLevels
            .Where(n => n.TenantId == tenantId)
            .ToListAsync(ct);

        var porId = existentes.ToDictionary(n => n.Id);

        // Validação COMPLETA antes de tocar em qualquer linha: meia escada salva é pior que escada
        // recusada, e o PUT é um bloco só (API §25.1).
        var preparados = new List<(NivelParaSalvar Pedido, string? Requisitos, string Efeitos)>();
        foreach (var pedido in niveis)
        {
            var nome = (pedido.Nome ?? string.Empty).Trim();
            if (nome.Length == 0)
                return NiveisEquipeErro.Invalido("Todo degrau precisa de um nome.");
            if (nome.Length > 60)
                return NiveisEquipeErro.Invalido($"O nome do degrau \"{nome[..20]}…\" passou de 60 caracteres.");
            if (pedido.Ordem < TeamLevel.OrdemDaBase)
                return NiveisEquipeErro.Invalido($"A posição do degrau \"{nome}\" precisa ser 1 ou mais.");
            if (pedido.Id is { } id && !porId.ContainsKey(id))
                return NiveisEquipeErro.NaoAchou($"O degrau \"{nome}\" não existe mais. Recarregue a tela.");

            // O degrau base é o "todo mundo" e NÃO passa pelo avaliador (NIVEIS §1.3): requisito
            // escrito nele seria ignorado no cálculo, então é apagado aqui — melhor a tela mostrar o
            // degrau sem regra do que o gerente acreditar numa condição que não vale.
            string? requisitos = null;
            if (pedido.Ordem > TeamLevel.OrdemDaBase && !string.IsNullOrWhiteSpace(pedido.RequisitosJson))
            {
                var conferencia = RegrasDeNivel.ConferirJson(pedido.RequisitosJson, MetricasDaEquipe.CamposValidos);
                if (!conferencia.Ok)
                    return NiveisEquipeErro.Regra($"Requisito do degrau \"{nome}\": {conferencia.Erro}");
                requisitos = RegrasDeNivel.Gravar(RegrasDeNivel.Ler(pedido.RequisitosJson));
            }

            var efeitos = EfeitosDoNivel.Ler(pedido.EfeitosJson);
            if (ConferirEfeitos(nome, efeitos) is { } erroDeEfeito) return erroDeEfeito;

            preparados.Add((pedido with { Nome = nome }, requisitos, EfeitosDoNivel.Gravar(efeitos)));
        }

        // Degrau que SAI da escada e tem gente nele: recusa com `degrau_em_uso` em vez de rebaixar as
        // pessoas em silêncio. Quem quer esvaziar um degrau DESATIVA (`ativo: false`) — aí o cálculo
        // para de usá-lo como alvo e a queda de cada um passa pela confirmação humana, que é o
        // caminho de NIVEIS §3.4. Apagar não pode ser um atalho para rebaixar sem auditoria.
        var mantidos = preparados.Where(p => p.Pedido.Id is not null).Select(p => p.Pedido.Id!.Value).ToHashSet();
        var removidos = existentes.Where(n => !mantidos.Contains(n.Id)).ToList();
        if (removidos.Count > 0)
        {
            var removidosIds = removidos.Select(r => r.Id).ToArray();
            var emUso = await _db.TeamMemberProfiles.AsNoTracking()
                .Where(p => p.TenantId == tenantId && p.TeamLevelId != null && removidosIds.Contains(p.TeamLevelId.Value))
                .Select(p => p.TeamLevelId!.Value)
                .Distinct()
                .ToListAsync(ct);

            if (emUso.Count > 0)
            {
                var nomes = removidos.Where(r => emUso.Contains(r.Id)).Select(r => $"\"{r.Name}\"");
                return NiveisEquipeErro.EmUso(
                    $"Ainda há gente no degrau {string.Join(", ", nomes)}. Desative o degrau em vez de apagá-lo: " +
                    "assim o cálculo para de usá-lo e cada queda passa pela sua confirmação.");
            }
        }

        var antes = existentes
            .OrderBy(n => n.Order)
            .Select(n => new { nome = n.Name, ordem = n.Order, ativo = n.IsActive })
            .ToList();

        foreach (var (pedido, requisitos, efeitos) in preparados)
        {
            if (pedido.Id is { } id && porId.TryGetValue(id, out var atual))
            {
                atual.Name = pedido.Nome;
                atual.Order = pedido.Ordem;
                atual.Color = pedido.Cor;
                atual.RequirementsJson = requisitos;
                atual.EffectsJson = efeitos;
                atual.IsActive = pedido.Ativo;
                continue;
            }

            _db.TeamLevels.Add(new TeamLevel
            {
                TenantId = tenantId,
                Name = pedido.Nome,
                Order = pedido.Ordem,
                Color = pedido.Cor,
                RequirementsJson = requisitos,
                EffectsJson = efeitos,
                IsActive = pedido.Ativo,
            });
        }

        if (removidos.Count > 0) _db.TeamLevels.RemoveRange(removidos);

        _auditoria.Log(tenantId, null, "Sistema", nameof(TeamLevel), tenantId, "niveis_equipe_salvos", new
        {
            antes,
            depois = preparados
                .OrderBy(p => p.Pedido.Ordem)
                .Select(p => new { nome = p.Pedido.Nome, ordem = p.Pedido.Ordem, ativo = p.Pedido.Ativo })
                .ToList(),
            removidos = removidos.Select(r => r.Name).ToList(),
        }, highlight: true);

        return null;
    }

    public async Task<NiveisEquipeErro?> SalvarRankingAsync(Guid tenantId, bool publico, CancellationToken ct)
    {
        var settings = await _db.TenantSettings.FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        if (settings is null)
            return NiveisEquipeErro.NaoAchou("Esta oficina não tem configuração. Recarregue a tela.");

        if (settings.TeamRankingPublic == publico) return null;

        var de = settings.TeamRankingPublic;
        settings.TeamRankingPublic = publico;

        // `highlight` porque muda QUEM VÊ o número de quem — é decisão de privacidade (NIVEIS §3.4),
        // não ajuste de tela, e tem de saltar na auditoria.
        _auditoria.Log(nameof(TenantSettings), settings.Id, "ranking_equipe", new { de, para = publico }, highlight: true);

        return null;
    }

    // ───────────────────────── Leitura (API §25.3) ─────────────────────────

    public async Task<IReadOnlyList<LinhaDaEquipe>> ListarAsync(Guid tenantId, Guid? soEsteUsuario, CancellationToken ct)
    {
        var pessoas = await PessoasAsync(tenantId, soEsteUsuario, ct);
        if (pessoas.Count == 0) return [];

        var ids = pessoas.Select(p => p.Id).ToArray();

        var perfis = await _db.TeamMemberProfiles.AsNoTracking()
            .Where(p => p.TenantId == tenantId && ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, ct);

        var niveis = await NiveisPorIdAsync(tenantId, ct);

        var linhas = pessoas.Select(pessoa =>
        {
            perfis.TryGetValue(pessoa.Id, out var perfil);
            return new LinhaDaEquipe(
                pessoa.Id, pessoa.Name, pessoa.Role, pessoa.AvatarUrl,
                Selo(perfil, niveis),
                perfil?.Points ?? 0,
                perfil?.LevelSince,
                perfil?.CalculatedAt,
                perfil?.TemQuedaPendente ?? false);
        });

        // Mais pontos no topo; empate pelo nome, para a ordem não dançar entre duas aberturas.
        return linhas.OrderByDescending(l => l.Pontos).ThenBy(l => l.Nome, StringComparer.CurrentCulture).ToList();
    }

    public async Task<(DetalheDaPessoa? Detalhe, NiveisEquipeErro? Erro)> VerAsync(
        Guid tenantId, Guid userId, bool comHistorico, CancellationToken ct)
    {
        var pessoa = await _db.AppUsers.AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.Id == userId)
            .Select(u => new PessoaDaEquipe(u.Id, u.Name, u.Role, u.AvatarUrl))
            .FirstOrDefaultAsync(ct);

        if (pessoa is null) return (null, NiveisEquipeErro.NaoAchou("Esta pessoa não está na equipe desta oficina."));

        var perfil = await _db.TeamMemberProfiles.AsNoTracking()
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.UserId == userId, ct);

        var niveis = await NiveisPorIdAsync(tenantId, ct);

        // Só degraus ATIVOS entram em "próximo nível": sugerir um degrau desativado como meta seria
        // mandar a pessoa correr atrás de algo que o cálculo nem olha.
        var escada = niveis.Values.Where(n => n.IsActive).OrderBy(n => n.Order).ToList();

        var snapshot = LerSnapshot(perfil, userId);
        var linhas = MetricasDaEquipe.Linhas(snapshot);

        IReadOnlyList<ItemDoHistorico> historico = comHistorico
            ? await HistoricoAsync(tenantId, userId, niveis, ct)
            : [];

        // O degrau ATUAL sai do mapa completo (inclusive desativado): a pessoa pode estar num degrau
        // que a oficina desativou ontem, e o selo dela não pode desaparecer por isso.
        var atual = perfil?.TeamLevelId is { } nivelId && niveis.TryGetValue(nivelId, out var n) ? n : null;
        var proximo = Proximo(escada, atual, snapshot);

        QuedaSugerida? pendente = null;
        if (perfil is { SuggestedLevelId: { } sugeridoId } && niveis.TryGetValue(sugeridoId, out var sugerido))
            pendente = new QuedaSugerida(sugerido.Id, sugerido.Name, sugerido.Color, sugerido.Order,
                perfil.SuggestedReason ?? MotivoGenericoDeQueda,
                perfil.SuggestedAt ?? perfil.CalculatedAt ?? Agora);

        var observacao = PapeisComNivel.Contains(pessoa.Role)
            ? null
            : "O nível da equipe acompanha quem executa serviço (Mecânico e Auxiliar), porque as métricas saem do " +
              "apontamento, do checklist, da garantia e do prazo das ordens. Por isso esta página não tem número para este papel.";

        return (new DetalheDaPessoa(
            pessoa.Id, pessoa.Name, pessoa.Role, pessoa.AvatarUrl,
            atual is null
                ? null
                : new NivelDaEquipe(atual.Id, atual.Name, atual.Color, atual.Order, perfil?.Points ?? 0, perfil?.LevelSince),
            perfil?.Points ?? 0,
            perfil?.LevelSince,
            perfil?.CalculatedAt,
            MetricasDaEquipe.JanelaEmDias,
            proximo,
            pendente,
            linhas,
            historico,
            observacao), null);
    }

    public async Task<IReadOnlyList<QuedaPendente>> PendentesAsync(Guid tenantId, CancellationToken ct)
    {
        var perfis = await _db.TeamMemberProfiles.AsNoTracking()
            .Where(p => p.TenantId == tenantId && p.SuggestedLevelId != null)
            .ToListAsync(ct);

        if (perfis.Count == 0) return [];

        var ids = perfis.Select(p => p.UserId).ToArray();
        var pessoas = await _db.AppUsers.AsNoTracking()
            .Where(u => u.TenantId == tenantId && ids.Contains(u.Id))
            .Select(u => new PessoaDaEquipe(u.Id, u.Name, u.Role, u.AvatarUrl))
            .ToDictionaryAsync(u => u.Id, ct);

        var niveis = await NiveisPorIdAsync(tenantId, ct);

        var saida = new List<QuedaPendente>();
        foreach (var perfil in perfis)
        {
            if (!pessoas.TryGetValue(perfil.UserId, out var pessoa)) continue;
            if (!niveis.TryGetValue(perfil.SuggestedLevelId!.Value, out var para)) continue;

            var de = perfil.TeamLevelId is { } atualId && niveis.TryGetValue(atualId, out var atual)
                ? new NivelDaEquipe(atual.Id, atual.Name, atual.Color, atual.Order, perfil.Points, perfil.LevelSince)
                : null;

            saida.Add(new QuedaPendente(
                pessoa.Id, pessoa.Name, pessoa.Role, de,
                new QuedaSugerida(para.Id, para.Name, para.Color, para.Order,
                    perfil.SuggestedReason ?? MotivoGenericoDeQueda,
                    perfil.SuggestedAt ?? Agora),
                perfil.Points));
        }

        // A sugestão mais antiga primeiro: é a que está esperando decisão há mais tempo.
        return saida.OrderBy(q => q.Para.SugeridoEm).ThenBy(q => q.Nome, StringComparer.CurrentCulture).ToList();
    }

    // ───────────────────────── Mudança na mão (API §25.3) ─────────────────────────

    public async Task<NiveisEquipeErro?> AplicarNivelAsync(
        Guid tenantId, Guid userId, Guid nivelId, string motivo, Guid? actorId, string? actorName, CancellationToken ct)
    {
        var limpo = (motivo ?? string.Empty).Trim();
        if (limpo.Length < MinimoDoMotivo)
            return NiveisEquipeErro.SemMotivo(
                "Diga por que o nível está mudando. O motivo fica no histórico da pessoa, e é o que explica a decisão seis meses depois.");
        if (limpo.Length > MaximoDoMotivo) limpo = limpo[..MaximoDoMotivo];

        var pessoa = await _db.AppUsers.AsNoTracking()
            .Where(u => u.TenantId == tenantId && u.Id == userId)
            .Select(u => new { u.Id, u.Name })
            .FirstOrDefaultAsync(ct);
        if (pessoa is null) return NiveisEquipeErro.NaoAchou("Esta pessoa não está na equipe desta oficina.");

        var nivel = await _db.TeamLevels.AsNoTracking()
            .FirstOrDefaultAsync(n => n.TenantId == tenantId && n.Id == nivelId, ct);
        if (nivel is null) return NiveisEquipeErro.NaoAchou("Este degrau não existe mais. Recarregue a tela.");

        var perfil = await _db.TeamMemberProfiles
            .FirstOrDefaultAsync(p => p.TenantId == tenantId && p.UserId == userId, ct);

        if (perfil is null)
        {
            perfil = new TeamMemberProfile { TenantId = tenantId, UserId = userId };
            _db.TeamMemberProfiles.Add(perfil);
        }

        var ator = string.IsNullOrWhiteSpace(actorName) ? "Usuário" : actorName!;
        var anterior = perfil.TeamLevelId;

        if (anterior == nivelId)
        {
            // Mesmo degrau: é o gerente RECUSANDO a queda sugerida ("olhei, e ela fica"). Não há
            // mudança de nível para historiar, mas a recusa tem de ficar auditada — senão a
            // pendência sai da tela sem rastro de quem a tirou.
            if (!perfil.TemQuedaPendente)
                return NiveisEquipeErro.Invalido($"{pessoa.Name} já está no degrau \"{nivel.Name}\".");

            var sugeridoAntes = perfil.SuggestedLevelId;
            perfil.LimparSugestao();
            _auditoria.Log(nameof(TeamMemberProfile), perfil.Id, "queda_recusada",
                new { userId, nivelMantido = nivel.Name, sugeridoAntes, motivo = limpo, por = ator }, highlight: true);

            return null;
        }

        var nivelAnterior = anterior is null
            ? null
            : await _db.TeamLevels.AsNoTracking()
                .FirstOrDefaultAsync(n => n.TenantId == tenantId && n.Id == anterior.Value, ct);

        var subiu = nivelAnterior is null || nivel.Order > nivelAnterior.Order;

        _db.TeamLevelHistory.Add(new TeamLevelHistory
        {
            TenantId = tenantId,
            UserId = userId,
            FromLevelId = anterior,
            ToLevelId = nivelId,
            Reason = limpo,
            Automatic = false,
            ActorId = actorId,
            ActorName = ator,
            ChangedAt = Agora,
            IsPromotion = subiu,
        });

        perfil.TeamLevelId = nivelId;
        perfil.LevelSince = Agora;
        perfil.LimparSugestao();

        _auditoria.Log(nameof(TeamMemberProfile), perfil.Id, subiu ? "nivel_subiu" : "nivel_caiu", new
        {
            userId,
            de = nivelAnterior?.Name,
            para = nivel.Name,
            motivo = limpo,
            por = ator,
            automatico = false,
        }, highlight: true);

        return null;
    }

    // ───────────────────────── Recálculo (NIVEIS §3.4, §4) ─────────────────────────

    /// <summary>
    /// Recalcula métricas, pontos e nível de toda a equipe. <b>Idempotente</b>: rodar duas vezes no
    /// mesmo dia reescreve os mesmos números, não duplica histórico (só grava linha quando o nível
    /// MUDA) e não empilha pendência (a sugestão é um campo do perfil, não uma fila).
    /// </summary>
    public async Task<ResultadoDoCalculo> RecalcularAsync(Guid tenantId, CancellationToken ct)
    {
        var agora = Agora;

        var ligado = await _db.TenantSettings.AsNoTracking()
            .Where(s => s.TenantId == tenantId)
            .Select(s => s.TiersEnabled && s.TeamLevelsEnabled)
            .FirstOrDefaultAsync(ct);

        if (!ligado) return ResultadoDoCalculo.Desligado(agora);

        var pessoas = await PessoasAsync(tenantId, soEsteUsuario: null, ct);
        if (pessoas.Count == 0) return new ResultadoDoCalculo(true, 0, 0, 0, 0, agora);

        // Só degraus ATIVOS são alvo: desativar é o jeito de esvaziar um degrau sem apagá-lo (ver
        // SalvarNiveisAsync).
        var escada = await _db.TeamLevels.AsNoTracking()
            .Where(n => n.TenantId == tenantId && n.IsActive)
            .OrderBy(n => n.Order)
            .ToListAsync(ct);

        if (escada.Count == 0) return new ResultadoDoCalculo(true, pessoas.Count, 0, 0, 0, agora);

        var basico = escada[0];
        var ids = pessoas.Select(p => p.Id).ToArray();

        var metricas = await _metricas.CalcularAsync(tenantId, ids, agora, ct);

        var perfis = await _db.TeamMemberProfiles
            .Where(p => p.TenantId == tenantId && ids.Contains(p.UserId))
            .ToDictionaryAsync(p => p.UserId, ct);

        var subiram = 0;
        var quedas = 0;
        var classificados = 0;

        foreach (var pessoa in pessoas)
        {
            var m = metricas.TryGetValue(pessoa.Id, out var calc)
                ? calc
                : MetricasDaEquipe.MetricasDePessoa.Vazia(pessoa.Id);

            if (!perfis.TryGetValue(pessoa.Id, out var perfil))
            {
                perfil = new TeamMemberProfile { TenantId = tenantId, UserId = pessoa.Id };
                _db.TeamMemberProfiles.Add(perfil);
                perfis[pessoa.Id] = perfil;
            }

            Congelar(perfil, m, agora);

            var alvo = Alvo(escada, m) ?? basico;
            var atual = perfil.TeamLevelId is { } atualId ? escada.FirstOrDefault(n => n.Id == atualId) : null;

            if (atual is null)
            {
                // Primeira classificação (ou o degrau de antes foi desativado): aplica direto. Não é
                // "promoção", é a pessoa ganhar um lugar na escada — e deixar o perfil sem nível
                // significaria tela vazia para sempre em oficina sem movimento.
                Aplicar(tenantId, perfil, alvo, MotivoAutomatico(alvo, m, subindo: true), agora, subiu: true);
                classificados++;
                continue;
            }

            if (alvo.Order > atual.Order)
            {
                Aplicar(tenantId, perfil, alvo, MotivoAutomatico(alvo, m, subindo: true), agora, subiu: true);
                subiram++;
                continue;
            }

            if (alvo.Order < atual.Order)
            {
                // QUEDA: sugere e espera. A data só é estampada na PRIMEIRA vez que a sugestão
                // aparece — "esperando desde quando" é o que ordena a fila de pendentes, e reescrever
                // a data a cada noite esconderia a pendência velha no fim da lista.
                var motivo = MotivoAutomatico(atual, m, subindo: false);
                if (perfil.SuggestedLevelId != alvo.Id)
                {
                    perfil.SuggestedLevelId = alvo.Id;
                    perfil.SuggestedAt = agora;
                    _auditoria.Log(tenantId, null, "Sistema", nameof(TeamMemberProfile), perfil.Id, "queda_sugerida",
                        new { userId = pessoa.Id, de = atual.Name, para = alvo.Name, motivo });
                }
                perfil.SuggestedReason = motivo;
                quedas++;
                continue;
            }

            // Continua no mesmo degrau: se havia queda pendente, a pessoa voltou a cumprir e a
            // pendência sai sozinha — o gerente não precisa recusar uma sugestão que já não existe.
            if (perfil.TemQuedaPendente)
            {
                _auditoria.Log(tenantId, null, "Sistema", nameof(TeamMemberProfile), perfil.Id, "queda_sugerida_cancelada",
                    new { userId = pessoa.Id, nivel = atual.Name });
                perfil.LimparSugestao();
            }
        }

        await _uow.CommitAsync(ct);

        return new ResultadoDoCalculo(true, pessoas.Count, classificados, subiram, quedas, agora);
    }

    // ───────────────────────── Apoio ─────────────────────────

    private const string MotivoGenericoDeQueda =
        "A conta dos últimos 90 dias deixou de bater com o degrau atual.";

    /// <summary>O degrau MAIS ALTO cujo requisito bate; <c>null</c> quando nenhum bate (cai na base).</summary>
    private static TeamLevel? Alvo(IReadOnlyList<TeamLevel> escada, MetricasDaEquipe.MetricasDePessoa m)
    {
        var valores = m.ParaRegra();
        // Do topo para baixo: o primeiro que bater é o mais alto possível.
        foreach (var nivel in escada.OrderByDescending(n => n.Order))
        {
            if (nivel.EhBase) return nivel;
            if (RegrasDeNivel.Bate(nivel.RequirementsJson, valores)) return nivel;
        }
        return null;
    }

    private void Aplicar(Guid tenantId, TeamMemberProfile perfil, TeamLevel alvo, string motivo, DateTime agora, bool subiu)
    {
        var de = perfil.TeamLevelId;

        _db.TeamLevelHistory.Add(new TeamLevelHistory
        {
            TenantId = tenantId,
            UserId = perfil.UserId,
            FromLevelId = de,
            ToLevelId = alvo.Id,
            Reason = motivo,
            Automatic = true,
            ActorId = null,
            ActorName = "Sistema",
            ChangedAt = agora,
            IsPromotion = subiu,
        });

        perfil.TeamLevelId = alvo.Id;
        perfil.LevelSince = agora;
        perfil.LimparSugestao();

        _auditoria.Log(tenantId, null, "Sistema", nameof(TeamMemberProfile), perfil.Id, "nivel_subiu", new
        {
            userId = perfil.UserId,
            de,
            para = alvo.Name,
            motivo,
            automatico = true,
        }, highlight: true);
    }

    private static void Congelar(TeamMemberProfile perfil, MetricasDaEquipe.MetricasDePessoa m, DateTime agora)
    {
        perfil.CompletedOrders = m.OrdensConcluidas;
        perfil.TimeAdherencePercent = m.AderenciaTempoPadrao;
        perfil.WarrantyReturnPercent = m.RetornoGarantia;
        perfil.ChecklistCompletePercent = m.ChecklistsCompletos;
        perfil.NpsAverage = m.NpsMedio;
        perfil.NpsAnswers = m.RespostasDeNps;
        perfil.OnTimePercent = m.PrazoCumprido;
        perfil.Points = m.Pontos;
        perfil.MetricsJson = JsonSerializer.Serialize(m, Json);
        perfil.CalculatedAt = agora;
    }

    /// <summary>
    /// O motivo que vai para o histórico, gerado pelo <c>RegrasDeNivel.Descrever</c>. É TEXTO e não
    /// referência ao requisito porque a régua muda: ver o resumo de <see cref="TeamLevelHistory"/>.
    /// </summary>
    private static string MotivoAutomatico(TeamLevel nivel, MetricasDaEquipe.MetricasDePessoa m, bool subindo)
    {
        if (nivel.EhBase && subindo)
            return $"Primeira classificação: {nivel.Name} é o degrau de entrada da escada " +
                   $"({m.OrdensConcluidas} ordens nos últimos {MetricasDaEquipe.JanelaEmDias} dias).";

        var regra = RegrasDeNivel.Descrever(RegrasDeNivel.Ler(nivel.RequirementsJson), MetricasDaEquipe.Rotulos);

        return subindo
            ? $"Passou a cumprir o requisito de {nivel.Name}: {regra} (nos últimos {MetricasDaEquipe.JanelaEmDias} dias)."
            : $"Deixou de cumprir o requisito de {nivel.Name}: {regra} (nos últimos {MetricasDaEquipe.JanelaEmDias} dias).";
    }

    /// <summary>
    /// O degrau imediatamente acima e, dentro dele, QUAIS condições ainda não batem. Cada condição é
    /// avaliada sozinha para a tela poder dizer "falta ordens concluídas ≥ 30" em vez de só "não
    /// bate" — a mesma ideia da conta aberta de NIVEIS §3.4, aplicada ao próximo passo.
    /// </summary>
    private static ProximoNivel? Proximo(
        IReadOnlyList<TeamLevel> escada, TeamLevel? atual, MetricasDaEquipe.MetricasDePessoa m)
    {
        var acima = escada
            .Where(n => atual is null ? !n.EhBase : n.Order > atual.Order)
            .OrderBy(n => n.Order)
            .FirstOrDefault();
        if (acima is null) return null;

        var regra = RegrasDeNivel.Ler(acima.RequirementsJson);
        var valores = m.ParaRegra();
        var faltam = new List<string>();

        if (regra?.Condicoes is { } filhos)
        {
            foreach (var filho in filhos)
            {
                if (RegrasDeNivel.Bate(filho, valores)) continue;
                faltam.Add(RegrasDeNivel.Descrever(filho, MetricasDaEquipe.Rotulos));
            }
        }
        else if (regra is not null && !RegrasDeNivel.Bate(regra, valores))
        {
            faltam.Add(RegrasDeNivel.Descrever(regra, MetricasDaEquipe.Rotulos));
        }

        return new ProximoNivel(acima.Id, acima.Name, acima.Color, acima.Order,
            RegrasDeNivel.Descrever(regra, MetricasDaEquipe.Rotulos), faltam);
    }

    /// <summary>
    /// A equipe que entra na lista e no cálculo.
    ///
    /// <para>
    /// O recorte "só o próprio" vem ANTES do filtro de papel de propósito: a recepcionista que abre a
    /// própria página tem de encontrar a si mesma (com a explicação de <see cref="VerAsync"/>), e não
    /// uma lista vazia que parece defeito.
    /// </para>
    ///
    /// <para>
    /// O papel é comparado por igualdade explícita, e não com <c>Contains</c> sobre
    /// <see cref="PapeisComNivel"/>: <c>UserRole</c> tem conversor de valor (gravado como texto) e
    /// <c>Contains</c> sobre coluna convertida é o tipo de consulta que traduz num provedor e falha
    /// no outro.
    /// </para>
    /// </summary>
    private async Task<List<PessoaDaEquipe>> PessoasAsync(Guid tenantId, Guid? soEsteUsuario, CancellationToken ct)
    {
        var consulta = _db.AppUsers.AsNoTracking().Where(u => u.TenantId == tenantId && u.IsActive);

        consulta = soEsteUsuario is { } eu
            ? consulta.Where(u => u.Id == eu)
            : consulta.Where(u => u.Role == UserRole.Mechanic || u.Role == UserRole.MechanicAssistant
                               || (u.AtendeNoPatio && (u.Role == UserRole.Owner || u.Role == UserRole.Manager)));

        return await consulta
            .Select(u => new PessoaDaEquipe(u.Id, u.Name, u.Role, u.AvatarUrl))
            .ToListAsync(ct);
    }

    private sealed record PessoaDaEquipe(Guid Id, string Name, UserRole Role, string? AvatarUrl);

    private async Task<Dictionary<Guid, TeamLevel>> NiveisPorIdAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TeamLevels.AsNoTracking()
            .Where(n => n.TenantId == tenantId)
            .ToDictionaryAsync(n => n.Id, ct);

    private static NivelDaEquipe? Selo(TeamMemberProfile? perfil, IReadOnlyDictionary<Guid, TeamLevel> niveis)
    {
        if (perfil?.TeamLevelId is not { } id || !niveis.TryGetValue(id, out var nivel)) return null;
        return new NivelDaEquipe(nivel.Id, nivel.Name, nivel.Color, nivel.Order, perfil.Points, perfil.LevelSince);
    }

    private async Task<List<ItemDoHistorico>> HistoricoAsync(
        Guid tenantId, Guid userId, IReadOnlyDictionary<Guid, TeamLevel> niveis, CancellationToken ct)
    {
        var linhas = await _db.TeamLevelHistory.AsNoTracking()
            .Where(h => h.TenantId == tenantId && h.UserId == userId)
            .OrderByDescending(h => h.ChangedAt)
            .Take(LimiteDoHistorico)
            .ToListAsync(ct);

        return linhas.Select(h => new ItemDoHistorico(
            h.FromLevelId is { } de && niveis.TryGetValue(de, out var nd) ? nd.Name : null,
            niveis.TryGetValue(h.ToLevelId, out var np) ? np.Name : null,
            h.Reason,
            h.Automatic,
            h.ActorName,
            h.ChangedAt)).ToList();
    }

    /// <summary>
    /// O snapshot congelado do último cálculo. Com o JSON ausente ou ilegível, remonta o que der a
    /// partir das COLUNAS do perfil: a tela mostra os percentuais que existem, com a conta
    /// incompleta, em vez de uma página vazia — é melhor dizer menos do que não dizer nada.
    /// </summary>
    private static MetricasDaEquipe.MetricasDePessoa LerSnapshot(TeamMemberProfile? perfil, Guid userId)
    {
        if (perfil is null) return MetricasDaEquipe.MetricasDePessoa.Vazia(userId);

        if (!string.IsNullOrWhiteSpace(perfil.MetricsJson))
        {
            try
            {
                var lido = JsonSerializer.Deserialize<MetricasDaEquipe.MetricasDePessoa>(perfil.MetricsJson, Json);
                if (lido is not null) return lido;
            }
            catch (JsonException)
            {
                // Cai para as colunas, abaixo.
            }
        }

        return MetricasDaEquipe.MetricasDePessoa.Vazia(userId) with
        {
            OrdensConcluidas = perfil.CompletedOrders,
            AderenciaTempoPadrao = perfil.TimeAdherencePercent,
            RetornoGarantia = perfil.WarrantyReturnPercent,
            ChecklistsCompletos = perfil.ChecklistCompletePercent,
            NpsMedio = perfil.NpsAverage,
            RespostasDeNps = perfil.NpsAnswers,
            PrazoCumprido = perfil.OnTimePercent,
            Pontos = perfil.Points,
        };
    }

    private static NiveisEquipeErro? ConferirEfeitos(string nome, EfeitosDoNivel efeitos)
    {
        if (efeitos.ComissaoPercentual is { } comissao && (comissao < 0m || comissao > 100m))
            return NiveisEquipeErro.Invalido($"A comissão do degrau \"{nome}\" precisa ficar entre 0% e 100%.");
        if (efeitos.LimiteDeDesconto is { } desconto && (desconto < 0m || desconto > 100m))
            return NiveisEquipeErro.Invalido($"O limite de desconto do degrau \"{nome}\" precisa ficar entre 0% e 100%.");
        if (efeitos.PesoNaAtribuicao is < 0 or > 100)
            return NiveisEquipeErro.Invalido($"O peso na atribuição do degrau \"{nome}\" precisa ficar entre 0 e 100.");
        return null;
    }
}
