using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Niveis;

/// <summary>Códigos de erro do módulo <c>niveis</c> (API §24). Não estão em <c>Erros.Codigos</c>,
/// que é arquivo da fundação e nenhum módulo edita — o integrador os leva para lá.</summary>
public static class CodigosDeNiveis
{
    /// <summary><c>409</c> — <c>TiersEnabled</c> (ou o lado do cliente) desligado.</summary>
    public const string NiveisDesligado = "niveis_desligado";

    /// <summary><c>400</c> — mexer na mão sem motivo.</summary>
    public const string MotivoObrigatorio = "motivo_obrigatorio";

    /// <summary><c>400</c> — regra que o avaliador não entende.</summary>
    public const string RegraInvalida = "regra_invalida";

    /// <summary><c>400</c> — tentativa de apagar o degrau de ordem 1.</summary>
    public const string DegrauBaseObrigatorio = "degrau_base_obrigatorio";

    /// <summary><c>409</c> — degrau com cliente fixado na mão.</summary>
    public const string DegrauEmUso = "degrau_em_uso";

    public const string NaoEncontrado = "nao_encontrado";
    public const string Validacao = "validacao";

    /// <summary>Nome do módulo como a mensagem de erro e o menu mostram.</summary>
    public const string NomeDoModulo = "Níveis";
}

/// <summary>Chaves dos eventos do lado cliente (NIVEIS §1.6 e §2.6). A seed de <c>mensagens</c>
/// precisa de uma <c>NotificationRule</c> com exatamente estes nomes.</summary>
public static class NiveisClienteEventKeys
{
    /// <summary>Subiu de degrau. Interno; ao cliente só com o benefício "avisar subida" ligado.</summary>
    public const string TierUp = "customer.tier_up";

    /// <summary>Caiu de degrau. <b>Só interno</b> — nunca ao cliente.</summary>
    public const string TierDown = "customer.tier_down";

    /// <summary>Ganhou a marca Cliente+. Ao cliente só com <c>AnnounceToCustomer</c>.</summary>
    public const string VipGranted = "customer.vip_granted";

    /// <summary>Perdeu a marca. <b>Só interno</b> — perder a marca não é notícia que se dá.</summary>
    public const string VipRemoved = "customer.vip_removed";
}

/// <summary>As flags que governam o lado cliente, lidas de uma vez.</summary>
/// <param name="Modulo"><c>TiersEnabled</c>: a chave geral do módulo.</param>
/// <param name="Cliente"><c>CustomerTiersEnabled</c>: a escada + a marca Cliente+.</param>
/// <param name="Financeiro">Decide se <c>inadimplente</c> e o gasto recebido entram na conta.</param>
/// <param name="Pesquisa">Decide se <c>npsMedio</c> entra na conta.</param>
public sealed record FlagsDeNiveis(bool Modulo, bool Cliente, bool Financeiro, bool Pesquisa)
{
    /// <summary>O lado cliente está no ar: a chave geral E a do lado.</summary>
    public bool Ligado => Modulo && Cliente;
}

/// <summary>Um degrau como a tela manda no <c>PUT /api/niveis/cliente/degraus</c>. <c>Id</c> nulo = degrau novo.</summary>
public sealed record DegrauEditado(
    Guid? Id,
    string Nome,
    int Ordem,
    string? Cor = null,
    RegrasDeNivel.No? Regras = null,
    BeneficiosDeNivel? Beneficios = null,
    bool? Ativo = null,
    int? CarenciaDias = null);

/// <summary>A escada INTEIRA de uma vez (API §25.1): renomear, reordenar e mexer no número é uma edição só.</summary>
public sealed record EdicaoDaEscada(IReadOnlyList<DegrauEditado> Degraus);

/// <summary>Corpo do <c>PUT /api/niveis/cliente/vip</c>. Campo nulo não muda.</summary>
public sealed record EdicaoDoVip(
    bool? Ligado = null,
    string? Nome = null,
    string? Cor = null,
    bool? AutomaticoLigado = null,
    RegrasDeNivel.No? Regras = null,
    BeneficiosDeNivel? Beneficios = null,
    int? CarenciaDias = null,
    bool? AvisarCliente = null);

/// <summary>Resultado de uma escrita: o erro já no formato de API §0, ou <see cref="Ok"/>.</summary>
public sealed class ResultadoDeNiveis
{
    public string? Erro { get; init; }
    public string? Codigo { get; init; }
    public int Status { get; init; } = 200;
    public Dictionary<string, string> Campos { get; init; } = [];

    public bool Ok => Erro is null;

    public static readonly ResultadoDeNiveis Sucesso = new();

    public static ResultadoDeNiveis Falha(string erro, string codigo, int status = 400) =>
        new() { Erro = erro, Codigo = codigo, Status = status };

    /// <summary>
    /// Validação por campo. O <c>code</c> vira <c>regra_invalida</c> quando algum campo com
    /// problema é uma REGRA: API §24 reserva esse código para "regra que o avaliador não entende", e
    /// devolver <c>validacao</c> genérico faria o front tratar o editor de regra como um input
    /// qualquer. O mapa <c>fields</c> continua indo junto (API §0), que é o que destaca a condição
    /// errada na tela.
    /// </summary>
    public static ResultadoDeNiveis Validacao(Dictionary<string, string> campos)
    {
        var deRegra = campos.Keys.Any(k => k == "regras" || k.EndsWith(".regras", StringComparison.Ordinal));
        return new ResultadoDeNiveis
        {
            Erro = deRegra ? "Confira a regra do nível." : "Confira os campos destacados.",
            Codigo = deRegra ? CodigosDeNiveis.RegraInvalida : CodigosDeNiveis.Validacao,
            Status = 400,
            Campos = campos,
        };
    }

    public static ResultadoDeNiveis Desligado() => Falha(
        $"O módulo {CodigosDeNiveis.NomeDoModulo} está desligado. Peça ao dono para ativar em Configurações › Módulos.",
        CodigosDeNiveis.NiveisDesligado, 409);
}

/// <summary>Uma linha "de onde vieram" na simulação (API §25.1: <c>de:[{degrau, quantos}]</c>).</summary>
public sealed record OrigemSimulada(string Degrau, int Quantos);

/// <summary>Um degrau na simulação.</summary>
public sealed record DegrauSimulado(string Nome, int Ordem, int Clientes, IReadOnlyList<OrigemSimulada> De);

/// <summary>A marca Cliente+ na simulação.</summary>
public sealed record VipSimulado(int Quantos, int Ganham, int Perdem);

/// <summary>Resposta de <c>POST /api/niveis/cliente/simular</c> (NIVEIS decisão 7).</summary>
public sealed record SimulacaoDeNiveis(IReadOnlyList<DegrauSimulado> Degraus, VipSimulado Vip);

/// <summary>Uma linha do histórico, já com os nomes resolvidos para a tela não buscar degrau por id.</summary>
public sealed record LinhaDoHistorico(
    string Tipo,
    string? De,
    string? Para,
    string Motivo,
    bool Automatico,
    string? Por,
    DateTime Em);

/// <summary>A ficha de nível de um cliente (API §25.2).</summary>
public sealed record FichaDeNivel(
    CustomerTier? Degrau,
    bool DegrauManual,
    Guid? DegrauManualId,
    DateTime? ManualAte,
    string? ManualMotivo,
    CustomerVipSettings Vip,
    bool VipMarcado,
    DateTime? VipDesde,
    bool? VipDecisaoHumana,
    DateTime? VipAte,
    string? VipMotivo,
    BeneficiosEfetivos Beneficios,
    MetricasDeCliente Metricas,
    int Score,
    DateTime? CalculadoEm,
    IReadOnlyList<LinhaDoHistorico> Historico);

/// <summary>
/// O lado CLIENTE do módulo <c>niveis</c> (NIVEIS §1 e §2): a régua, o cálculo diário, o override
/// manual do degrau e a marca Cliente+.
///
/// Três decisões do documento que moram aqui e não podem ser reescritas por quem consome:
/// <list type="number">
///   <item><b>Queda com carência</b> (NIVEIS §1.3): subir é imediato, cair espera
///     <c>CustomerTier.GraceDays</c> dias fora da regra. Quem passou um mês sem vir não perde o selo
///     no dia seguinte.</item>
///   <item><b>Manual ganha do automático, sempre</b> (NIVEIS §2.3): marca de Cliente+ posta na mão
///     nenhum worker tira, e DESMARCAR na mão também fica gravado — senão o recálculo da madrugada
///     remarcaria quem o dono acabou de tirar.</item>
///   <item><b>O melhor dos dois, nunca a soma</b> (NIVEIS §2.4): resolvido em
///     <c>BeneficiosDeNivel.Resolver</c>, e quem consome lê pela porta <see cref="ITierReader"/>.</item>
/// </list>
///
/// Tudo com <c>IgnoreQueryFilters()</c> + <c>TenantId</c> na mão: o mesmo serviço atende a rota
/// autenticada e o job (onde o filtro global está desligado).
///
/// <b>Nenhum método de escrita grava.</b> Quem chama confirma com <c>IUnitOfWork.CommitAsync</c>,
/// que é o único lugar onde os eventos de <c>AppDbContext.PendingEvents</c> são despachados, na
/// mesma transação (NOTIFICACOES §7). Um <c>SaveChanges</c> aqui dentro gravaria a mudança de nível e
/// deixaria o aviso para trás. As únicas exceções são <see cref="EscadaAsync"/> e
/// <see cref="VipAsync"/>, que precisam que a linha exista para poder devolvê-la (pega-ou-cria, o
/// mesmo que <c>PublicBookingSettingsService</c> faz).
/// </summary>
public interface INiveisClienteService
{
    Task<FlagsDeNiveis> FlagsAsync(Guid tenantId, CancellationToken ct);

    /// <summary>A escada, em ordem. Semeia a padrão na primeira vez (pega-ou-cria).</summary>
    Task<IReadOnlyList<CustomerTier>> EscadaAsync(Guid tenantId, bool rastrear, CancellationToken ct);

    /// <summary>A configuração da marca Cliente+. Cria a linha (desligada, manual) na primeira vez.</summary>
    Task<CustomerVipSettings> VipAsync(Guid tenantId, bool rastrear, CancellationToken ct);

    /// <summary>Quantos clientes em cada degrau (o número ao lado de cada linha da régua).</summary>
    Task<IReadOnlyDictionary<Guid, int>> ClientesPorDegrauAsync(Guid tenantId, CancellationToken ct);

    Task<int> ClientesVipAsync(Guid tenantId, CancellationToken ct);

    /// <summary>Quando o último cálculo rodou nesta oficina; <c>null</c> antes do primeiro.</summary>
    Task<DateTime?> CalculadoEmAsync(Guid tenantId, CancellationToken ct);

    Task<ResultadoDeNiveis> SalvarEscadaAsync(Guid tenantId, EdicaoDaEscada pedido, CancellationToken ct);

    Task<ResultadoDeNiveis> SalvarVipAsync(Guid tenantId, EdicaoDoVip pedido, CancellationToken ct);

    /// <summary>Simula a régua pedida SEM salvar (NIVEIS decisão 7).</summary>
    Task<SimulacaoDeNiveis> SimularAsync(Guid tenantId, EdicaoDaEscada? escada, EdicaoDoVip? vip, CancellationToken ct);

    /// <summary>
    /// Recalcula a oficina inteira. Idempotente: rodar duas vezes no mesmo dia não gera segunda
    /// linha de histórico nem segundo evento. Devolve quantos clientes mudaram de marca.
    /// </summary>
    Task<int> RecalcularAsync(Guid tenantId, DateTime agoraUtc, CancellationToken ct);

    Task<FichaDeNivel?> FichaAsync(Guid tenantId, Guid clienteId, CancellationToken ct);

    Task<ResultadoDeNiveis> FixarDegrauAsync(
        Guid tenantId, Guid clienteId, Guid degrauId, string? motivo, DateTime? ate,
        Guid? actorId, string? actorNome, CancellationToken ct);

    Task<ResultadoDeNiveis> SoltarDegrauAsync(
        Guid tenantId, Guid clienteId, Guid? actorId, string? actorNome, CancellationToken ct);

    Task<ResultadoDeNiveis> MarcarVipAsync(
        Guid tenantId, Guid clienteId, bool marcar, string? motivo, DateTime? ate,
        Guid? actorId, string? actorNome, CancellationToken ct);
}

public sealed class NiveisClienteService : INiveisClienteService
{
    /// <summary>Quantas linhas de histórico a ficha do cliente devolve.</summary>
    public const int HistoricoNaFicha = 30;

    private readonly AppDbContext _db;
    private readonly CalculadoraDeMetricas _metricas;
    private readonly IActivityLogger _log;

    public NiveisClienteService(AppDbContext db, CalculadoraDeMetricas metricas, IActivityLogger log)
    {
        _db = db;
        _metricas = metricas;
        _log = log;
    }

    // ───────────────────────── Leitura ─────────────────────────

    public async Task<FlagsDeNiveis> FlagsAsync(Guid tenantId, CancellationToken ct)
    {
        var s = await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking()
            .Where(x => x.TenantId == tenantId)
            .Select(x => new { x.TiersEnabled, x.CustomerTiersEnabled, x.FinanceEnabled, x.SurveyEnabled })
            .FirstOrDefaultAsync(ct);

        return s is null
            ? new FlagsDeNiveis(false, false, false, false)
            : new FlagsDeNiveis(s.TiersEnabled, s.CustomerTiersEnabled, s.FinanceEnabled, s.SurveyEnabled);
    }

    public async Task<IReadOnlyList<CustomerTier>> EscadaAsync(Guid tenantId, bool rastrear, CancellationToken ct)
    {
        var consulta = _db.CustomerTiers.IgnoreQueryFilters().Where(t => t.TenantId == tenantId).OrderBy(t => t.Order);
        var degraus = rastrear ? await consulta.ToListAsync(ct) : await consulta.AsNoTracking().ToListAsync(ct);
        if (degraus.Count > 0) return degraus;

        // Pega-ou-cria, igual ao link público de agendamento: a régua tem de existir na primeira vez
        // que alguém abre a tela, mesmo que o seed do integrador ainda não a tenha semeado.
        var flags = await FlagsAsync(tenantId, ct);
        var novos = NiveisClienteSeedDefaults.Escada(tenantId, flags.Financeiro, flags.Pesquisa);
        _db.CustomerTiers.AddRange(novos);
        await _db.SaveChangesAsync(ct);
        return novos;
    }

    public async Task<CustomerVipSettings> VipAsync(Guid tenantId, bool rastrear, CancellationToken ct)
    {
        var consulta = _db.CustomerVipSettings.IgnoreQueryFilters().Where(v => v.TenantId == tenantId);
        var vip = rastrear ? await consulta.FirstOrDefaultAsync(ct) : await consulta.AsNoTracking().FirstOrDefaultAsync(ct);
        if (vip is not null) return vip;

        vip = NiveisClienteSeedDefaults.Vip(tenantId);
        _db.CustomerVipSettings.Add(vip);
        await _db.SaveChangesAsync(ct);
        return vip;
    }

    public async Task<IReadOnlyDictionary<Guid, int>> ClientesPorDegrauAsync(Guid tenantId, CancellationToken ct)
    {
        var agora = DateTime.UtcNow;

        // O degrau EFETIVO é o fixado na mão enquanto vale; o contador da tela precisa bater com o
        // selo que a recepção vê, então a conta é sobre o efetivo e não sobre o calculado.
        var estados = await _db.CustomerTierStates.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.TenantId == tenantId)
            .Select(e => new { e.TierId, e.ManualTierId, e.ManualUntil })
            .ToListAsync(ct);

        var contagem = new Dictionary<Guid, int>();
        foreach (var e in estados)
        {
            var efetivo = e.ManualTierId is not null && (e.ManualUntil is null || e.ManualUntil > agora)
                ? e.ManualTierId
                : e.TierId;
            if (efetivo is { } id) contagem[id] = contagem.GetValueOrDefault(id) + 1;
        }
        return contagem;
    }

    public Task<int> ClientesVipAsync(Guid tenantId, CancellationToken ct) =>
        _db.CustomerTierStates.IgnoreQueryFilters().AsNoTracking()
            .CountAsync(e => e.TenantId == tenantId && e.IsVip, ct);

    public async Task<DateTime?> CalculadoEmAsync(Guid tenantId, CancellationToken ct) =>
        await _db.CustomerTierStates.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.TenantId == tenantId)
            .MaxAsync(e => (DateTime?)e.CalculatedAt, ct);

    // ───────────────────────── Régua ─────────────────────────

    public async Task<ResultadoDeNiveis> SalvarEscadaAsync(Guid tenantId, EdicaoDaEscada pedido, CancellationToken ct)
    {
        var flags = await FlagsAsync(tenantId, ct);
        if (!flags.Ligado) return ResultadoDeNiveis.Desligado();

        var pedidos = pedido.Degraus ?? [];
        if (pedidos.Count == 0)
            return ResultadoDeNiveis.Falha(
                "A escada precisa de pelo menos o degrau base, onde todo mundo entra.",
                CodigosDeNiveis.DegrauBaseObrigatorio);

        if (pedidos.Count > CustomerTier.MaximoDeDegraus)
            return ResultadoDeNiveis.Falha(
                $"A escada aceita no máximo {CustomerTier.MaximoDeDegraus} degraus. Escada longa ninguém explica ao cliente.",
                CodigosDeNiveis.Validacao);

        if (pedidos.All(d => d.Ordem != CustomerTier.OrdemBase))
            return ResultadoDeNiveis.Falha(
                "O degrau de ordem 1 é a base, onde todo mundo entra, e não pode sair da escada.",
                CodigosDeNiveis.DegrauBaseObrigatorio);

        var campos = new Dictionary<string, string>();
        var camposValidos = CalculadoraDeMetricas.CamposValidos(flags.Financeiro, flags.Pesquisa);

        if (pedidos.Select(d => d.Ordem).Distinct().Count() != pedidos.Count)
            campos["degraus"] = "Dois degraus não podem ter a mesma ordem.";

        for (var i = 0; i < pedidos.Count; i++)
        {
            var d = pedidos[i];
            var nome = (d.Nome ?? string.Empty).Trim();

            if (nome.Length == 0) campos[$"degraus[{i}].nome"] = "Dê um nome ao degrau.";
            else if (nome.Length > CustomerTier.TamanhoNome)
                campos[$"degraus[{i}].nome"] = $"O nome vai até {CustomerTier.TamanhoNome} caracteres.";

            if (d.Ordem is < CustomerTier.OrdemBase or > CustomerTier.MaximoDeDegraus)
                campos[$"degraus[{i}].ordem"] = $"A ordem vai de {CustomerTier.OrdemBase} a {CustomerTier.MaximoDeDegraus}.";

            if (d.Cor is not null && !CorValida(d.Cor))
                campos[$"degraus[{i}].cor"] = "Use uma cor em hexadecimal, como #f59e0b.";

            if (d.CarenciaDias is { } carencia && (carencia < 0 || carencia > CustomerTier.MaximoDeCarenciaEmDias))
                campos[$"degraus[{i}].carenciaDias"] =
                    $"A carência vai de 0 a {CustomerTier.MaximoDeCarenciaEmDias} dias.";

            // O degrau base é "todo mundo" por definição: a regra dele nem é conferida, é apagada.
            if (d.Ordem == CustomerTier.OrdemBase) continue;

            var conferencia = RegrasDeNivel.Conferir(d.Regras, camposValidos);
            if (!conferencia.Ok) campos[$"degraus[{i}].regras"] = conferencia.Erro!;
        }

        if (campos.Count > 0) return ResultadoDeNiveis.Validacao(campos);

        var atuais = await _db.CustomerTiers.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId)
            .ToListAsync(ct);

        var mantidos = pedidos.Where(d => d.Id is not null).Select(d => d.Id!.Value).ToHashSet();
        var removidos = atuais.Where(t => !mantidos.Contains(t.Id)).ToList();

        // Degrau com cliente FIXADO NA MÃO não pode ser apagado (API §24, `degrau_em_uso`): apagar
        // deixaria o override apontando para o nada, e o cliente perderia o selo que uma pessoa
        // decidiu dar. Desativar (`ativo: false`) continua valendo e preserva o histórico.
        if (removidos.Count > 0)
        {
            var idsRemovidos = removidos.Select(t => t.Id).ToArray();
            var emUso = await _db.CustomerTierStates.IgnoreQueryFilters().AsNoTracking()
                .Where(e => e.TenantId == tenantId && e.ManualTierId != null && idsRemovidos.Contains(e.ManualTierId!.Value))
                .Select(e => e.ManualTierId!.Value)
                .Distinct()
                .ToListAsync(ct);

            if (emUso.Count > 0)
            {
                var nomes = removidos.Where(t => emUso.Contains(t.Id)).Select(t => t.Name);
                return ResultadoDeNiveis.Falha(
                    $"Tem cliente com o degrau {string.Join(", ", nomes)} fixado na mão. Solte esses clientes ou desative o degrau em vez de apagar.",
                    CodigosDeNiveis.DegrauEmUso, 409);
            }
        }

        var porId = atuais.ToDictionary(t => t.Id);
        var antes = atuais.Select(t => new { t.Id, t.Name, t.Order, t.IsActive }).ToList();

        foreach (var d in pedidos)
        {
            var ehBase = d.Ordem == CustomerTier.OrdemBase;
            var degrau = d.Id is { } id && porId.TryGetValue(id, out var existente) ? existente : null;

            if (degrau is null)
            {
                degrau = new CustomerTier { TenantId = tenantId };
                _db.CustomerTiers.Add(degrau);
            }

            degrau.Name = d.Nome.Trim();
            degrau.Order = d.Ordem;
            degrau.IsDefault = ehBase;
            if (d.Cor is not null) degrau.Color = d.Cor.Trim();
            if (d.CarenciaDias is { } carencia) degrau.GraceDays = carencia;

            // O base nunca passa pelo avaliador, e fica ATIVO à força: desativar o piso da escada
            // deixaria clientes sem nenhum degrau para cair.
            degrau.RulesJson = ehBase ? "{}" : RegrasDeNivel.Gravar(d.Regras);
            degrau.IsActive = ehBase || (d.Ativo ?? true);

            if (d.Beneficios is not null)
                degrau.BenefitsJson = BeneficiosDeNivel.Gravar(d.Beneficios.Normalizar());
        }

        if (removidos.Count > 0)
        {
            // Quem estava CALCULADO num degrau apagado volta para o cálculo: o próximo recálculo o
            // classifica. O histórico continua citando o id apagado, e continua legível porque o
            // motivo é texto (é por isso que ele é texto).
            var idsRemovidos = removidos.Select(t => t.Id).ToArray();
            var orfaos = await _db.CustomerTierStates.IgnoreQueryFilters()
                .Where(e => e.TenantId == tenantId && e.TierId != null && idsRemovidos.Contains(e.TierId!.Value))
                .ToListAsync(ct);
            foreach (var e in orfaos)
            {
                e.TierId = null;
                e.OutOfRuleSince = null;
            }

            _db.CustomerTiers.RemoveRange(removidos);
        }

        _log.Log(nameof(CustomerTier), tenantId, "niveis.cliente.escada_salva", new
        {
            antes,
            depois = pedidos.Select(d => new { d.Id, d.Nome, d.Ordem, ativo = d.Ativo ?? true }),
            removidos = removidos.Select(t => t.Name),
        }, highlight: true);

        return ResultadoDeNiveis.Sucesso;
    }

    public async Task<ResultadoDeNiveis> SalvarVipAsync(Guid tenantId, EdicaoDoVip p, CancellationToken ct)
    {
        var flags = await FlagsAsync(tenantId, ct);
        if (!flags.Ligado) return ResultadoDeNiveis.Desligado();

        var vip = await VipAsync(tenantId, rastrear: true, ct);
        var campos = new Dictionary<string, string>();

        if (p.Nome is not null)
        {
            var nome = p.Nome.Trim();
            if (nome.Length == 0) campos["nome"] = "Dê um nome à marca (o padrão é Cliente+).";
            else if (nome.Length > CustomerVipSettings.TamanhoNome)
                campos["nome"] = $"O nome vai até {CustomerVipSettings.TamanhoNome} caracteres.";
        }

        if (p.Cor is not null && !CorValida(p.Cor))
            campos["cor"] = "Use uma cor em hexadecimal, como #7c3aed.";

        if (p.CarenciaDias is { } carencia && (carencia < 0 || carencia > CustomerVipSettings.MaximoDeCarenciaEmDias))
            campos["carenciaDias"] = $"A carência vai de 0 a {CustomerVipSettings.MaximoDeCarenciaEmDias} dias.";

        if (p.Regras is not null)
        {
            var conferencia = RegrasDeNivel.Conferir(
                p.Regras, CalculadoraDeMetricas.CamposValidos(flags.Financeiro, flags.Pesquisa));
            if (!conferencia.Ok) campos["regras"] = conferencia.Erro!;
        }

        if (campos.Count > 0) return ResultadoDeNiveis.Validacao(campos);

        var antes = new
        {
            vip.Enabled,
            vip.Name,
            vip.AutomaticEnabled,
            vip.GraceDays,
            vip.AnnounceToCustomer,
        };

        if (p.Nome is not null) vip.Name = p.Nome.Trim();
        if (p.Cor is not null) vip.Color = p.Cor.Trim();
        if (p.CarenciaDias is { } dias) vip.GraceDays = dias;
        if (p.AvisarCliente is { } avisar) vip.AnnounceToCustomer = avisar;
        if (p.Regras is not null) vip.RulesJson = RegrasDeNivel.Gravar(p.Regras);
        if (p.Beneficios is not null) vip.BenefitsJson = BeneficiosDeNivel.Gravar(p.Beneficios.Normalizar());
        if (p.Ligado is { } ligado) vip.Enabled = ligado;
        if (p.AutomaticoLigado is { } automatico) vip.AutomaticEnabled = automatico;

        // Automático ligado com regra vazia é interruptor morto: regra vazia não bate (de propósito),
        // então ninguém seria marcado e o dono acharia que o sistema está quebrado. A ordem importa —
        // esta conferência é sobre o estado FINAL, depois de aplicar o que veio no corpo.
        if (vip.AutomaticEnabled && RegraVazia(vip.RulesJson))
        {
            _db.Entry(vip).State = EntityState.Unchanged;
            await _db.Entry(vip).ReloadAsync(ct);
            return ResultadoDeNiveis.Validacao(new Dictionary<string, string>
            {
                ["regras"] = "Escreva a condição antes de ligar o automático: sem condição, ninguém é marcado.",
            });
        }

        vip.UpdatedAt = DateTime.UtcNow;

        _log.Log(nameof(CustomerVipSettings), vip.Id, "niveis.cliente.vip_salvo", new
        {
            antes,
            depois = new { vip.Enabled, vip.Name, vip.AutomaticEnabled, vip.GraceDays, vip.AnnounceToCustomer },
        }, highlight: true);

        return ResultadoDeNiveis.Sucesso;
    }

    // ───────────────────────── Simulação (NIVEIS decisão 7) ─────────────────────────

    public async Task<SimulacaoDeNiveis> SimularAsync(
        Guid tenantId, EdicaoDaEscada? escada, EdicaoDoVip? vip, CancellationToken ct)
    {
        var flags = await FlagsAsync(tenantId, ct);
        var salvos = await EscadaAsync(tenantId, rastrear: false, ct);
        var vipSalvo = await VipAsync(tenantId, rastrear: false, ct);
        var agora = DateTime.UtcNow;

        // Degraus PROPOSTOS em memória: a simulação não grava nada (é o ponto dela).
        var propostos = escada is null
            ? salvos.Where(t => t.IsActive).OrderBy(t => t.Order).ToList()
            : escada.Degraus
                .Select(d => new CustomerTier
                {
                    Id = d.Id ?? Guid.Empty,
                    TenantId = tenantId,
                    Name = (d.Nome ?? string.Empty).Trim(),
                    Order = d.Ordem,
                    IsDefault = d.Ordem == CustomerTier.OrdemBase,
                    IsActive = d.Ordem == CustomerTier.OrdemBase || (d.Ativo ?? true),
                    RulesJson = d.Ordem == CustomerTier.OrdemBase ? "{}" : RegrasDeNivel.Gravar(d.Regras),
                })
                .Where(t => t.IsActive)
                .OrderBy(t => t.Order)
                .ToList();

        var regraVip = vip?.Regras is not null ? RegrasDeNivel.Gravar(vip.Regras) : vipSalvo.RulesJson;
        var vipLigado = vip?.Ligado ?? vipSalvo.Enabled;
        var vipAutomatico = vip?.AutomaticoLigado ?? vipSalvo.AutomaticEnabled;

        var metricas = await _metricas.CalcularAsync(tenantId, flags.Financeiro, agora, null, ct);
        var estados = await _db.CustomerTierStates.IgnoreQueryFilters().AsNoTracking()
            .Where(e => e.TenantId == tenantId)
            .Select(e => new { e.CustomerId, e.TierId, e.ManualTierId, e.ManualUntil, e.IsVip, e.VipManual, e.VipUntil })
            .ToListAsync(ct);

        var porCliente = estados.ToDictionary(e => e.CustomerId);
        var nomePorId = salvos.ToDictionary(t => t.Id, t => t.Name);

        var caemEm = propostos.ToDictionary(t => t.Order, _ => new Dictionary<string, int>(StringComparer.Ordinal));
        var vipQuantos = 0;
        var vipGanham = 0;
        var vipPerdem = 0;

        foreach (var (clienteId, m) in metricas)
        {
            var dicionario = m.ParaRegra(flags.Financeiro, flags.Pesquisa);
            var alvo = Classificar(propostos, dicionario);
            if (alvo is null) continue;

            var estado = porCliente.GetValueOrDefault(clienteId);
            var atualId = estado is null
                ? null
                : estado.ManualTierId is not null && (estado.ManualUntil is null || estado.ManualUntil > agora)
                    ? estado.ManualTierId
                    : estado.TierId;

            var de = atualId is { } id && nomePorId.TryGetValue(id, out var nome) ? nome : "sem degrau";
            var mapa = caemEm[alvo.Order];
            mapa[de] = mapa.GetValueOrDefault(de) + 1;

            // VIP: a decisão humana vale, e a simulação respeita isso — mostrar "perde a marca" para
            // quem o dono marcou na mão seria mentira (NIVEIS §2.3).
            var manualValido = estado?.VipManual is not null && (estado.VipUntil is null || estado.VipUntil > agora);
            var eraVip = estado?.IsVip ?? false;
            var seria = manualValido
                ? estado!.VipManual!.Value
                : vipLigado && vipAutomatico && RegrasDeNivel.Bate(regraVip, dicionario);

            if (seria) vipQuantos++;
            if (seria && !eraVip) vipGanham++;
            if (!seria && eraVip) vipPerdem++;
        }

        var degraus = propostos
            .Select(t => new DegrauSimulado(
                t.Name,
                t.Order,
                caemEm[t.Order].Values.Sum(),
                caemEm[t.Order]
                    .OrderByDescending(x => x.Value)
                    .Select(x => new OrigemSimulada(x.Key, x.Value))
                    .ToList()))
            .ToList();

        return new SimulacaoDeNiveis(degraus, new VipSimulado(vipQuantos, vipGanham, vipPerdem));
    }

    // ───────────────────────── Recálculo (o job das 02:00) ─────────────────────────

    public async Task<int> RecalcularAsync(Guid tenantId, DateTime agoraUtc, CancellationToken ct)
    {
        var flags = await FlagsAsync(tenantId, ct);
        if (!flags.Ligado) return 0;

        var escada = (await EscadaAsync(tenantId, rastrear: false, ct)).Where(t => t.IsActive).OrderBy(t => t.Order).ToList();
        if (escada.Count == 0) return 0;

        var vip = await VipAsync(tenantId, rastrear: false, ct);
        var metricas = await _metricas.CalcularAsync(tenantId, flags.Financeiro, agoraUtc, null, ct);
        if (metricas.Count == 0) return 0;

        var estados = await _db.CustomerTierStates.IgnoreQueryFilters()
            .Where(e => e.TenantId == tenantId)
            .ToListAsync(ct);
        var porCliente = estados.ToDictionary(e => e.CustomerId);

        var porId = escada.ToDictionary(t => t.Id);
        var mudancas = 0;

        foreach (var (clienteId, m) in metricas)
        {
            ct.ThrowIfCancellationRequested();

            if (!porCliente.TryGetValue(clienteId, out var estado))
            {
                estado = new CustomerTierState { TenantId = tenantId, CustomerId = clienteId };
                _db.CustomerTierStates.Add(estado);
                porCliente[clienteId] = estado;
            }

            CongelarMetricas(estado, m, agoraUtc);

            var dicionario = m.ParaRegra(flags.Financeiro, flags.Pesquisa);
            if (AplicarDegrau(estado, escada, porId, dicionario, agoraUtc)) mudancas++;
            if (AplicarVip(estado, vip, dicionario, agoraUtc)) mudancas++;
        }

        // Quem grava é o chamador, pelo IUnitOfWork: é ele que despacha os eventos de
        // `AppDbContext.PendingEvents` na mesma transação (NOTIFICACOES §7). Um SaveChanges aqui
        // gravaria a mudança e deixaria o aviso de subida de nível para trás.
        return mudancas;
    }

    private static void CongelarMetricas(CustomerTierState estado, MetricasDeCliente m, DateTime agoraUtc)
    {
        estado.SpentLast12m = m.ValorGasto12m;
        estado.ServicesLast12m = m.Servicos12m;
        estado.MonthsAsCustomer = m.TempoDeCasaMeses;
        estado.ActiveVehicles = m.VeiculosAtivos;
        estado.PreventiveAdherence = m.AderenciaPreventiva;
        estado.NpsAverage = m.NpsMedio;
        estado.ConvertedReferrals = m.IndicacoesConvertidas;
        estado.Overdue = m.Inadimplente;
        estado.Score = m.Score;
        estado.CalculatedAt = agoraUtc;
    }

    /// <summary>
    /// Subir é imediato; cair espera a carência (NIVEIS §1.3). Devolve <c>true</c> quando o degrau
    /// mudou de fato — é o que conta como "mudança" e o que gera histórico e evento.
    ///
    /// <b>Primeira classificação não publica evento</b>, só histórico: ligar o módulo numa oficina com
    /// 500 clientes mandaria 500 avisos de "subiu de nível" no mesmo minuto, e ninguém subiu — o
    /// sistema só passou a medir.
    /// </summary>
    private bool AplicarDegrau(
        CustomerTierState estado, List<CustomerTier> escada, Dictionary<Guid, CustomerTier> porId,
        IReadOnlyDictionary<string, object?> dicionario, DateTime agoraUtc)
    {
        var alvo = Classificar(escada, dicionario);
        if (alvo is null) return false;

        var atual = estado.TierId is { } id ? porId.GetValueOrDefault(id) : null;

        if (atual is null)
        {
            estado.TierId = alvo.Id;
            estado.TierSince = agoraUtc;
            estado.OutOfRuleSince = null;
            Historiar(estado, CustomerTierHistory.TipoDegrau, null, alvo.Id, null,
                $"Primeira classificação: {alvo.Name}", automatico: true, null, null, agoraUtc);
            return true;
        }

        if (alvo.Order == atual.Order)
        {
            estado.OutOfRuleSince = null;
            return false;
        }

        if (alvo.Order > atual.Order)
        {
            estado.TierId = alvo.Id;
            estado.TierSince = agoraUtc;
            estado.OutOfRuleSince = null;

            var motivo = Motivo(alvo, $"Bateu a regra de {alvo.Name}");
            Historiar(estado, CustomerTierHistory.TipoDegrau, atual.Id, alvo.Id, null, motivo,
                automatico: true, null, null, agoraUtc);
            PublicarDegrau(estado, NiveisClienteEventKeys.TierUp, atual, alvo, motivo);
            return true;
        }

        // Queda: a carência é do degrau que a pessoa está DEIXANDO.
        var carencia = Math.Max(0, atual.GraceDays);
        if (estado.OutOfRuleSince is null)
        {
            estado.OutOfRuleSince = agoraUtc;
            return false;
        }

        if (agoraUtc < estado.OutOfRuleSince.Value.AddDays(carencia)) return false;

        var dias = (int)Math.Floor((agoraUtc - estado.OutOfRuleSince.Value).TotalDays);
        estado.TierId = alvo.Id;
        estado.TierSince = agoraUtc;
        estado.OutOfRuleSince = null;

        var motivoQueda = $"Ficou {dias} dias fora da regra de {atual.Name}";
        Historiar(estado, CustomerTierHistory.TipoDegrau, atual.Id, alvo.Id, null, motivoQueda,
            automatico: true, null, null, agoraUtc);
        PublicarDegrau(estado, NiveisClienteEventKeys.TierDown, atual, alvo, motivoQueda);
        return true;
    }

    /// <summary>
    /// A marca Cliente+ no recálculo. A ordem das três guardas é a decisão de NIVEIS §2.3:
    /// <list type="number">
    ///   <item>marca DESLIGADA na oficina → o worker não toca em nada (quem decide é a tela);</item>
    ///   <item>decisão humana VÁLIDA → ela manda, nos dois sentidos: marcado na mão não sai, e
    ///     desmarcado na mão não volta nem quando a condição bate;</item>
    ///   <item>decisão humana VENCIDA → cai, e a partir daí vale o automático.</item>
    /// </list>
    /// </summary>
    private bool AplicarVip(
        CustomerTierState estado, CustomerVipSettings vip,
        IReadOnlyDictionary<string, object?> dicionario, DateTime agoraUtc)
    {
        if (!vip.Enabled) return false;

        if (estado.VipManualValido(agoraUtc))
        {
            var decidido = estado.VipManual!.Value;
            estado.VipOutOfRuleSince = null;
            if (estado.IsVip == decidido) return false;

            // Estado inconsistente (marca e decisão discordando) só acontece com escrita concorrente;
            // a decisão humana é a verdade.
            estado.IsVip = decidido;
            if (decidido) estado.VipSince ??= agoraUtc;
            return true;
        }

        var mudou = false;

        // Decisão humana que venceu: a validade acabou, então ela deixa de proteger a marca.
        if (estado.VipManual is not null)
        {
            estado.VipManual = null;
            estado.VipUntil = null;
            estado.VipReason = null;
            estado.VipById = null;
            mudou = true;
        }

        var bate = vip.AutomaticEnabled && RegrasDeNivel.Bate(vip.RulesJson, dicionario);

        if (bate)
        {
            estado.VipOutOfRuleSince = null;
            if (estado.IsVip) return mudou;

            estado.IsVip = true;
            estado.VipSince = agoraUtc;
            var motivo = Motivo(vip.RulesJson, $"Bateu a condição de {vip.Name}");
            Historiar(estado, CustomerTierHistory.TipoVip, null, null, true, motivo,
                automatico: true, null, null, agoraUtc);
            PublicarVip(estado, NiveisClienteEventKeys.VipGranted, vip, motivo);
            return true;
        }

        if (!estado.IsVip)
        {
            estado.VipOutOfRuleSince = null;
            return mudou;
        }

        var carencia = Math.Max(0, vip.GraceDays);
        if (estado.VipOutOfRuleSince is null)
        {
            estado.VipOutOfRuleSince = agoraUtc;
            return mudou;
        }

        if (agoraUtc < estado.VipOutOfRuleSince.Value.AddDays(carencia)) return mudou;

        var dias = (int)Math.Floor((agoraUtc - estado.VipOutOfRuleSince.Value).TotalDays);
        estado.IsVip = false;
        estado.VipSince = null;
        estado.VipOutOfRuleSince = null;

        var motivoSaida = vip.AutomaticEnabled
            ? $"Ficou {dias} dias fora da condição de {vip.Name}"
            : $"A condição automática de {vip.Name} foi desligada";
        Historiar(estado, CustomerTierHistory.TipoVip, null, null, false, motivoSaida,
            automatico: true, null, null, agoraUtc);
        PublicarVip(estado, NiveisClienteEventKeys.VipRemoved, vip, motivoSaida);
        return true;
    }

    /// <summary>
    /// O degrau mais alto cuja regra bate; o base quando nenhuma bate. O base NÃO passa pelo
    /// avaliador — ele é o "todo mundo" por definição (e é o que faz regra vazia poder significar
    /// "nunca bate" sem deixar ninguém sem degrau).
    /// </summary>
    private static CustomerTier? Classificar(
        List<CustomerTier> escada, IReadOnlyDictionary<string, object?> metricas)
    {
        CustomerTier? alvo = null;
        foreach (var degrau in escada)
        {
            if (degrau.EhBase)
            {
                alvo ??= degrau;
                continue;
            }
            if (RegrasDeNivel.Bate(degrau.RulesJson, metricas) && (alvo is null || degrau.Order > alvo.Order))
                alvo = degrau;
        }
        // Sem degrau base (oficina que apagou a ordem 1 por fora): o mais baixo serve de piso.
        return alvo ?? escada.FirstOrDefault();
    }

    // ───────────────────────── Ficha do cliente ─────────────────────────

    public async Task<FichaDeNivel?> FichaAsync(Guid tenantId, Guid clienteId, CancellationToken ct)
    {
        var existe = await _db.Customers.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(c => c.TenantId == tenantId && c.Id == clienteId, ct);
        if (!existe) return null;

        var flags = await FlagsAsync(tenantId, ct);
        var escada = await EscadaAsync(tenantId, rastrear: false, ct);
        var vip = await VipAsync(tenantId, rastrear: false, ct);
        var agora = DateTime.UtcNow;

        var estado = await _db.CustomerTierStates.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.CustomerId == clienteId, ct);

        // Antes do primeiro cálculo a ficha não fica vazia: calcula na hora, SEM gravar (é um GET).
        // O selo mostrado é o mesmo que o job das 02:00 daria.
        MetricasDeCliente metricas;
        CustomerTier? degrau;
        if (estado is null)
        {
            metricas = await _metricas.CalcularUmAsync(tenantId, clienteId, flags.Financeiro, agora, ct);
            degrau = Classificar(escada.Where(t => t.IsActive).OrderBy(t => t.Order).ToList(),
                metricas.ParaRegra(flags.Financeiro, flags.Pesquisa));
        }
        else
        {
            metricas = new MetricasDeCliente(
                estado.SpentLast12m, estado.ServicesLast12m, estado.MonthsAsCustomer, estado.ActiveVehicles,
                estado.PreventiveAdherence, estado.NpsAverage, estado.ConvertedReferrals, estado.Overdue);
            var efetivo = estado.DegrauEfetivo(agora);
            degrau = efetivo is { } id ? escada.FirstOrDefault(t => t.Id == id) : null;
        }

        var marcado = vip.Enabled && (estado?.IsVip ?? false);
        var beneficios = BeneficiosDeNivel.Resolver(
            degrau is null ? null : BeneficiosDeNivel.Ler(degrau.BenefitsJson),
            marcado ? BeneficiosDeNivel.Ler(vip.BenefitsJson) : null);

        var historico = await HistoricoAsync(tenantId, clienteId, escada, ct);

        return new FichaDeNivel(
            Degrau: degrau,
            DegrauManual: estado?.ManualValido(agora) ?? false,
            DegrauManualId: estado?.ManualTierId,
            ManualAte: estado?.ManualUntil,
            ManualMotivo: estado?.ManualReason,
            Vip: vip,
            VipMarcado: marcado,
            VipDesde: estado?.VipSince,
            VipDecisaoHumana: estado is not null && estado.VipManualValido(agora) ? estado.VipManual : null,
            VipAte: estado?.VipUntil,
            VipMotivo: estado?.VipReason,
            Beneficios: beneficios,
            Metricas: metricas,
            Score: estado?.Score ?? metricas.Score,
            CalculadoEm: estado?.CalculatedAt,
            Historico: historico);
    }

    private async Task<IReadOnlyList<LinhaDoHistorico>> HistoricoAsync(
        Guid tenantId, Guid clienteId, IReadOnlyList<CustomerTier> escada, CancellationToken ct)
    {
        var linhas = await _db.CustomerTierHistory.IgnoreQueryFilters().AsNoTracking()
            .Where(h => h.TenantId == tenantId && h.CustomerId == clienteId)
            .OrderByDescending(h => h.ChangedAt)
            .Take(HistoricoNaFicha)
            .ToListAsync(ct);

        var nomes = escada.ToDictionary(t => t.Id, t => t.Name);

        return linhas.Select(h => new LinhaDoHistorico(
            Tipo: h.Kind,
            // Degrau apagado desde então: o nome não existe mais, e o motivo em texto é o que salva a
            // leitura. "—" é melhor que um Guid na tela.
            De: h.FromTierId is { } de ? nomes.GetValueOrDefault(de, "—") : null,
            Para: h.ToTierId is { } para
                ? nomes.GetValueOrDefault(para, "—")
                : h.VipAfter is { } marcado ? (marcado ? "marcado" : "desmarcado") : null,
            Motivo: h.Reason,
            Automatico: h.Automatic,
            Por: h.ActorName,
            Em: h.ChangedAt)).ToList();
    }

    // ───────────────────────── Override manual ─────────────────────────

    public async Task<ResultadoDeNiveis> FixarDegrauAsync(
        Guid tenantId, Guid clienteId, Guid degrauId, string? motivo, DateTime? ate,
        Guid? actorId, string? actorNome, CancellationToken ct)
    {
        var flags = await FlagsAsync(tenantId, ct);
        if (!flags.Ligado) return ResultadoDeNiveis.Desligado();

        var razao = (motivo ?? string.Empty).Trim();
        if (razao.Length == 0)
            return ResultadoDeNiveis.Falha(
                "Diga por que está fixando o degrau na mão. O motivo fica no histórico.",
                CodigosDeNiveis.MotivoObrigatorio);

        if (razao.Length > CustomerTierState.TamanhoMotivo) razao = razao[..CustomerTierState.TamanhoMotivo];

        var agora = DateTime.UtcNow;
        if (ate is { } validade && validade <= agora)
            return ResultadoDeNiveis.Validacao(new Dictionary<string, string>
            {
                ["ate"] = "A validade tem de ser no futuro. Deixe em branco para não ter prazo.",
            });

        var degrau = await _db.CustomerTiers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.TenantId == tenantId && t.Id == degrauId, ct);
        if (degrau is null)
            return ResultadoDeNiveis.Falha("Esse degrau não existe mais. Recarregue a página.", CodigosDeNiveis.NaoEncontrado, 404);

        var estado = await EstadoAsync(tenantId, clienteId, ct);
        if (estado is null)
            return ResultadoDeNiveis.Falha("Cliente não encontrado.", CodigosDeNiveis.NaoEncontrado, 404);

        var anterior = estado.DegrauEfetivo(agora);

        estado.ManualTierId = degrauId;
        estado.ManualUntil = ate;
        estado.ManualReason = razao;
        estado.ManualById = actorId;
        estado.UpdatedAt = agora;

        Historiar(estado, CustomerTierHistory.TipoDegrau, anterior, degrauId, null, razao,
            automatico: false, actorId, actorNome, agora);

        _log.Log(nameof(CustomerTierState), estado.Id, "niveis.cliente.degrau_fixado", new
        {
            clienteId,
            degrau = degrau.Name,
            ate,
            motivo = razao,
        }, highlight: true);

        return ResultadoDeNiveis.Sucesso;
    }

    public async Task<ResultadoDeNiveis> SoltarDegrauAsync(
        Guid tenantId, Guid clienteId, Guid? actorId, string? actorNome, CancellationToken ct)
    {
        var flags = await FlagsAsync(tenantId, ct);
        if (!flags.Ligado) return ResultadoDeNiveis.Desligado();

        var estado = await EstadoAsync(tenantId, clienteId, ct);
        if (estado is null)
            return ResultadoDeNiveis.Falha("Cliente não encontrado.", CodigosDeNiveis.NaoEncontrado, 404);

        if (estado.ManualTierId is null) return ResultadoDeNiveis.Sucesso;

        var agora = DateTime.UtcNow;
        var anterior = estado.ManualTierId;

        estado.ManualTierId = null;
        estado.ManualUntil = null;
        estado.ManualReason = null;
        estado.ManualById = null;
        // Volta ao cálculo com a carência zerada: o override fez o cliente "bater a regra" durante
        // todo o período, então começar a contar queda de hoje é o que a carência quer dizer.
        estado.OutOfRuleSince = null;
        estado.UpdatedAt = agora;

        Historiar(estado, CustomerTierHistory.TipoDegrau, anterior, estado.TierId, null,
            "Voltou ao cálculo automático", automatico: false, actorId, actorNome, agora);

        _log.Log(nameof(CustomerTierState), estado.Id, "niveis.cliente.degrau_soltado",
            new { clienteId }, highlight: true);

        return ResultadoDeNiveis.Sucesso;
    }

    /// <summary>
    /// Marca ou desmarca Cliente+ na mão (NIVEIS §2.3). <paramref name="marcar"/> <c>false</c>
    /// <b>desmarca e mantém desmarcado</b> mesmo que a regra automática bata: é
    /// <c>VipManual = false</c>, a decisão humana gravada — e não só a marca apagada, que o recálculo
    /// da madrugada desfaria.
    /// </summary>
    public async Task<ResultadoDeNiveis> MarcarVipAsync(
        Guid tenantId, Guid clienteId, bool marcar, string? motivo, DateTime? ate,
        Guid? actorId, string? actorNome, CancellationToken ct)
    {
        var flags = await FlagsAsync(tenantId, ct);
        if (!flags.Ligado) return ResultadoDeNiveis.Desligado();

        var vip = await VipAsync(tenantId, rastrear: false, ct);
        if (!vip.Enabled)
            return ResultadoDeNiveis.Falha(
                $"A marca {vip.Name} está desligada. Ligue em Configurações › Níveis antes de marcar alguém.",
                CodigosDeNiveis.NiveisDesligado, 409);

        var razao = (motivo ?? string.Empty).Trim();
        if (razao.Length == 0)
            return ResultadoDeNiveis.Falha(
                $"Diga por que está {(marcar ? "marcando" : "desmarcando")} {vip.Name}. O motivo fica no histórico.",
                CodigosDeNiveis.MotivoObrigatorio);

        if (razao.Length > CustomerTierState.TamanhoMotivo) razao = razao[..CustomerTierState.TamanhoMotivo];

        var agora = DateTime.UtcNow;
        if (ate is { } validade && validade <= agora)
            return ResultadoDeNiveis.Validacao(new Dictionary<string, string>
            {
                ["ate"] = "A validade tem de ser no futuro. Deixe em branco para não ter prazo.",
            });

        var estado = await EstadoAsync(tenantId, clienteId, ct);
        if (estado is null)
            return ResultadoDeNiveis.Falha("Cliente não encontrado.", CodigosDeNiveis.NaoEncontrado, 404);

        var era = estado.IsVip;

        estado.IsVip = marcar;
        estado.VipManual = marcar;
        estado.VipUntil = ate;
        estado.VipReason = razao;
        estado.VipById = actorId;
        estado.VipOutOfRuleSince = null;
        estado.VipSince = marcar ? estado.VipSince ?? agora : null;
        estado.UpdatedAt = agora;

        Historiar(estado, CustomerTierHistory.TipoVip, null, null, marcar, razao,
            automatico: false, actorId, actorNome, agora);

        _log.Log(nameof(CustomerTierState), estado.Id,
            marcar ? "niveis.cliente.vip_marcado" : "niveis.cliente.vip_desmarcado",
            new { clienteId, marca = vip.Name, ate, motivo = razao }, highlight: true);

        // Evento só quando a marca realmente virou: remarcar quem já era VIP (só para trocar o
        // motivo) não é notícia e não pode disparar mensagem ao cliente de novo.
        if (era != marcar)
            PublicarVip(estado, marcar ? NiveisClienteEventKeys.VipGranted : NiveisClienteEventKeys.VipRemoved,
                vip, razao, actorId);

        return ResultadoDeNiveis.Sucesso;
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>Estado do cliente, criando a linha na primeira vez; <c>null</c> se o cliente não existe.</summary>
    private async Task<CustomerTierState?> EstadoAsync(Guid tenantId, Guid clienteId, CancellationToken ct)
    {
        var estado = await _db.CustomerTierStates.IgnoreQueryFilters()
            .FirstOrDefaultAsync(e => e.TenantId == tenantId && e.CustomerId == clienteId, ct);
        if (estado is not null) return estado;

        var existe = await _db.Customers.IgnoreQueryFilters().AsNoTracking()
            .AnyAsync(c => c.TenantId == tenantId && c.Id == clienteId, ct);
        if (!existe) return null;

        estado = new CustomerTierState { TenantId = tenantId, CustomerId = clienteId };
        _db.CustomerTierStates.Add(estado);
        return estado;
    }

    private void Historiar(
        CustomerTierState estado, string tipo, Guid? de, Guid? para, bool? vipDepois, string motivo,
        bool automatico, Guid? actorId, string? actorNome, DateTime quando)
    {
        _db.CustomerTierHistory.Add(new CustomerTierHistory
        {
            TenantId = estado.TenantId,
            CustomerId = estado.CustomerId,
            Kind = tipo,
            FromTierId = de,
            ToTierId = para,
            VipAfter = vipDepois,
            Reason = motivo.Length > CustomerTierHistory.TamanhoMotivo
                ? motivo[..CustomerTierHistory.TamanhoMotivo]
                : motivo,
            Automatic = automatico,
            ActorId = actorId,
            ActorName = automatico ? ActivityLogger.AtorSistema : actorNome,
            ChangedAt = quando,
        });
    }

    /// <summary>
    /// Publica <c>customer.tier_up</c> / <c>customer.tier_down</c>. <b>Só a subida pode chegar ao
    /// cliente</b> (NIVEIS §1.6), e só quando o benefício "avisar subida" do degrau estiver ligado:
    /// é por isso que <c>CustomerId</c> fica NULO nos outros casos — sem cliente no evento, o
    /// despachante não tem a quem mandar WhatsApp, e o sino da equipe continua funcionando.
    /// O consentimento de marketing é conferido depois, pelo despachante, pela regra do evento.
    /// </summary>
    private void PublicarDegrau(
        CustomerTierState estado, string chave, CustomerTier? de, CustomerTier para, string motivo)
    {
        var subida = chave == NiveisClienteEventKeys.TierUp;
        var avisar = subida && (BeneficiosDeNivel.Ler(para.BenefitsJson).AvisarSubida ?? false);

        _db.AddEvent(new GenericDomainEvent(chave, estado.TenantId, nameof(Customer), estado.CustomerId,
            new Dictionary<string, object?>
            {
                ["nivel.de"] = de?.Name,
                ["nivel.para"] = para.Name,
                ["nivel.cor"] = para.Color,
                ["nivel.motivo"] = motivo,
                [DomainEventKeys.Link] = $"/clientes/{estado.CustomerId}",
            })
        {
            CustomerId = avisar ? estado.CustomerId : null,
        });
    }

    /// <summary>
    /// Publica <c>customer.vip_granted</c> / <c>customer.vip_removed</c>. Perder a marca é
    /// <b>só interno</b> (NIVEIS §2.6): perder não é notícia que se dá.
    /// </summary>
    private void PublicarVip(
        CustomerTierState estado, string chave, CustomerVipSettings vip, string motivo, Guid? actorId = null)
    {
        var ganhou = chave == NiveisClienteEventKeys.VipGranted;

        _db.AddEvent(new GenericDomainEvent(chave, estado.TenantId, nameof(Customer), estado.CustomerId,
            new Dictionary<string, object?>
            {
                ["vip.nome"] = vip.Name,
                ["vip.cor"] = vip.Color,
                ["vip.motivo"] = motivo,
                [DomainEventKeys.Link] = $"/clientes/{estado.CustomerId}",
            })
        {
            ActorId = actorId,
            CustomerId = ganhou && vip.AnnounceToCustomer ? estado.CustomerId : null,
        });
    }

    /// <summary>
    /// Regra sem nenhuma condição — "nunca bate". Não dá para perguntar isso ao
    /// <c>RegrasDeNivel.Conferir</c>: ele conta a condição ANTES de reprovar, então
    /// <c>{}</c> (que o avaliador lê como um nó sem campo) voltaria com uma condição.
    /// </summary>
    private static bool RegraVazia(string? json) => ContarCondicoes(RegrasDeNivel.Ler(json)) == 0;

    private static int ContarCondicoes(RegrasDeNivel.No? no)
    {
        if (no is null) return 0;
        if (!no.EhGrupo) return string.IsNullOrWhiteSpace(no.Campo) ? 0 : 1;
        return (no.Condicoes ?? []).Sum(ContarCondicoes);
    }

    private static string Motivo(CustomerTier degrau, string prefixo) => Motivo(degrau.RulesJson, prefixo);

    private static string Motivo(string? regraJson, string prefixo)
    {
        var descricao = RegrasDeNivel.Descrever(RegrasDeNivel.Ler(regraJson), CalculadoraDeMetricas.Rotulos);
        return descricao is "sem regra" ? prefixo : $"{prefixo}: {descricao}";
    }

    /// <summary><c>#rgb</c>, <c>#rrggbb</c> ou <c>#rrggbbaa</c>. A tela manda hexadecimal; nome de cor não.</summary>
    private static bool CorValida(string cor)
    {
        var v = cor.Trim();
        if (v.Length is not (4 or 7 or 9) || v[0] != '#') return false;
        for (var i = 1; i < v.Length; i++)
            if (!Uri.IsHexDigit(v[i])) return false;
        return true;
    }
}
