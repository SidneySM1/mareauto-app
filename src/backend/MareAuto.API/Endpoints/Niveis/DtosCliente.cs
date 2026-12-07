using MareAuto.Infrastructure.Services.Niveis;

namespace MareAuto.API.Endpoints.Niveis;

// ───────────────────────── Régua (API §25.1) ─────────────────────────

/// <summary>Um campo do editor de regra. A tela monta o editor a partir desta lista (API §25.1).</summary>
public sealed record MetricaDoEditor(string Campo, string Rotulo, string Tipo, string? Unidade);

/// <summary>
/// Um degrau na resposta de <c>GET /api/niveis/cliente/config</c>.
/// </summary>
/// <param name="Id">Degrau.</param>
/// <param name="Nome">"Cliente Prata".</param>
/// <param name="Ordem">1 é a base.</param>
/// <param name="Cor">Hexadecimal do selo.</param>
/// <param name="Regras">A regra como o editor a consome (<c>{modo, condicoes:[{campo, op, valor}]}</c>); nula no degrau base, que é "todo mundo".</param>
/// <param name="Beneficios">Benefícios do degrau (NIVEIS §1.4).</param>
/// <param name="Ativo">Degrau desativado sai do cálculo e continua legível no histórico.</param>
/// <param name="Clientes">Quantos clientes estão NESTE degrau agora (contados pelo degrau efetivo, o mesmo que o selo mostra).</param>
/// <param name="CarenciaDias">Dias fora da regra antes de cair deste degrau (NIVEIS §1.3).</param>
/// <param name="Base">É o degrau de ordem 1: não tem regra e não pode sair da escada.</param>
public sealed record DegrauDaConfig(
    Guid Id,
    string Nome,
    int Ordem,
    string Cor,
    RegrasDeNivel.No? Regras,
    BeneficiosDeNivel Beneficios,
    bool Ativo,
    int Clientes,
    int CarenciaDias,
    bool Base);

/// <summary>
/// A marca Cliente+ na configuração. <b>Não é um degrau</b> (NIVEIS §2): vem num objeto à parte de
/// propósito, para a tela ter um lugar óbvio onde responder "qual é a condição para ser Cliente+".
/// </summary>
/// <param name="Ligado">Marca ligada na oficina.</param>
/// <param name="Nome">"Cliente+" por padrão, editável.</param>
/// <param name="Cor">Hexadecimal — visualmente distinto do degrau (NIVEIS §2.5).</param>
/// <param name="AutomaticoLigado">Nasce <c>false</c>: por padrão VIP é só na mão (NIVEIS decisão 9).</param>
/// <param name="Regras">A condição automática, quando ligada. Vazia = ninguém é marcado.</param>
/// <param name="Beneficios">Benefícios próprios, independentes do degrau.</param>
/// <param name="CarenciaDias">Carência para perder a marca AUTOMÁTICA (a manual nenhum worker tira).</param>
/// <param name="AvisarCliente">Avisar quando o cliente ganha a marca; ainda passa pelo consentimento de marketing.</param>
/// <param name="Clientes">Quantos clientes estão marcados agora.</param>
public sealed record VipDaConfig(
    bool Ligado,
    string Nome,
    string Cor,
    bool AutomaticoLigado,
    RegrasDeNivel.No? Regras,
    BeneficiosDeNivel Beneficios,
    int CarenciaDias,
    bool AvisarCliente,
    int Clientes);

/// <summary>Resposta de <c>GET /api/niveis/cliente/config</c> (API §25.1).</summary>
/// <param name="Ligado">O lado cliente está no ar (<c>TiersEnabled</c> e <c>CustomerTiersEnabled</c>).</param>
/// <param name="Degraus">A escada, em ordem.</param>
/// <param name="Vip">A marca Cliente+.</param>
/// <param name="Metricas">O catálogo de campos do editor, já sem o que depende de módulo desligado.</param>
/// <param name="CalculadoEm">Quando o último recálculo rodou; nulo antes do primeiro.</param>
public sealed record ConfigDoClienteResponse(
    bool Ligado,
    IReadOnlyList<DegrauDaConfig> Degraus,
    VipDaConfig Vip,
    IReadOnlyList<MetricaDoEditor> Metricas,
    DateTime? CalculadoEm);

/// <summary>Um degrau no corpo do <c>PUT /api/niveis/cliente/degraus</c>. <c>Id</c> nulo = degrau novo.</summary>
public sealed record DegrauRequest(
    Guid? Id,
    string Nome,
    int Ordem,
    string? Cor = null,
    RegrasDeNivel.No? Regras = null,
    BeneficiosDeNivel? Beneficios = null,
    bool? Ativo = null,
    int? CarenciaDias = null);

/// <summary>
/// <c>PUT /api/niveis/cliente/degraus</c> — a escada INTEIRA de uma vez (API §25.1). Vem como bloco
/// porque renomear, reordenar e mexer no número é uma edição só: mandar degrau por degrau deixaria a
/// escada com duas ordens iguais no meio do caminho.
/// </summary>
public sealed record EscadaRequest(IReadOnlyList<DegrauRequest>? Degraus);

/// <summary><c>PUT /api/niveis/cliente/vip</c>. Campo ausente não muda.</summary>
public sealed record VipRequest(
    bool? Ligado = null,
    string? Nome = null,
    string? Cor = null,
    bool? AutomaticoLigado = null,
    RegrasDeNivel.No? Regras = null,
    BeneficiosDeNivel? Beneficios = null,
    int? CarenciaDias = null,
    bool? AvisarCliente = null);

/// <summary>
/// <c>POST /api/niveis/cliente/simular</c> — o mesmo corpo do PUT (escada e/ou VIP), sem salvar.
/// Campo ausente significa "use o que já está salvo", e não "apague".
/// </summary>
public sealed record SimulacaoRequest(IReadOnlyList<DegrauRequest>? Degraus, VipRequest? Vip);

/// <summary>De onde vêm os clientes que caem num degrau na simulação.</summary>
public sealed record OrigemDaSimulacao(string Degrau, int Quantos);

/// <summary>Um degrau na simulação (API §25.1).</summary>
public sealed record DegrauDaSimulacao(string Nome, int Ordem, int Clientes, IReadOnlyList<OrigemDaSimulacao> De);

/// <summary>A marca na simulação: quantos ficariam marcados, quantos ganham e quantos perdem.</summary>
public sealed record VipDaSimulacao(int Quantos, int Ganham, int Perdem);

/// <summary>Resposta de <c>POST /api/niveis/cliente/simular</c> (NIVEIS decisão 7: a oficina vê o
/// efeito antes de aplicar).</summary>
public sealed record SimulacaoResponse(IReadOnlyList<DegrauDaSimulacao> Degraus, VipDaSimulacao Vip);

/// <summary>Resposta de <c>POST /api/niveis/cliente/recalcular</c>.</summary>
/// <param name="Clientes">Quantas marcas mudaram (degrau ou Cliente+).</param>
/// <param name="CalculadoEm">Quando este recálculo rodou.</param>
public sealed record RecalculoResponse(int Clientes, DateTime CalculadoEm);

// ───────────────────────── Cliente (API §25.2) ─────────────────────────

/// <summary>O degrau no selo (API §25: <c>{degrau:{nome,cor,ordem}, vip:bool}</c>).</summary>
public sealed record DegrauDoCliente(Guid Id, string Nome, string Cor, int Ordem);

/// <summary>O override manual do degrau, quando existe e ainda vale (NIVEIS §1.3).</summary>
public sealed record ManualDoCliente(Guid DegrauId, DateTime? Ate, string? Motivo);

/// <summary>
/// A marca Cliente+ do cliente.
/// </summary>
/// <param name="Marcado">A marca está valendo.</param>
/// <param name="Desde">Quando passou a valer.</param>
/// <param name="Manual">
/// Existe DECISÃO HUMANA valendo sobre a marca (NIVEIS §2.3). Combinado com
/// <paramref name="Marcado"/>, dá os três estados: <c>marcado:true, manual:true</c> = uma pessoa
/// marcou e nenhum worker tira; <c>marcado:false, manual:true</c> = uma pessoa DESMARCOU e fica
/// desmarcado mesmo que a regra bata; <c>manual:false</c> = quem manda é o automático.
/// </param>
/// <param name="Ate">Validade da decisão manual.</param>
/// <param name="Motivo">Motivo da decisão manual (obrigatório na rota).</param>
/// <param name="Nome">Como a oficina chamou a marca — acrescentado ao contrato para o selo não exigir uma segunda chamada.</param>
/// <param name="Cor">Cor da marca, pelo mesmo motivo.</param>
public sealed record VipDoCliente(
    bool Marcado,
    DateTime? Desde,
    bool Manual,
    DateTime? Ate,
    string? Motivo,
    string Nome,
    string Cor);

/// <summary>
/// Um benefício EFETIVO. <c>fonte</c> é "degrau" ou "vip" e é o que a ficha mostra: com duas marcas
/// concedendo ao mesmo tempo, vale o melhor dos dois, benefício por benefício, nunca a soma
/// (NIVEIS §2.4).
/// </summary>
public sealed record BeneficioDoCliente(string Chave, string Rotulo, object? Valor, string Fonte);

/// <summary>As métricas congeladas do último cálculo (NIVEIS §1.2), para a ficha mostrar a conta aberta.</summary>
public sealed record MetricasDoClienteResponse(
    decimal ValorGasto12m,
    int Servicos12m,
    int TempoDeCasaMeses,
    int VeiculosAtivos,
    int? AderenciaPreventiva,
    decimal? NpsMedio,
    int IndicacoesConvertidas,
    bool Inadimplente);

/// <summary>Uma linha do histórico. <c>tipo</c> ("Degrau" ou "Vip") é acréscimo ao contrato: sem ele
/// a tela não sabe se a linha fala do degrau ou da marca.</summary>
public sealed record HistoricoDoCliente(
    string Tipo,
    string? De,
    string? Para,
    string Motivo,
    bool Automatico,
    string? Por,
    DateTime Em);

/// <summary>Resposta de <c>GET /api/niveis/clientes/{clienteId}</c> (API §25.2).</summary>
public sealed record NivelDoClienteResponse(
    DegrauDoCliente? Degrau,
    ManualDoCliente? Manual,
    VipDoCliente Vip,
    IReadOnlyList<BeneficioDoCliente> Beneficios,
    MetricasDoClienteResponse Metricas,
    int Score,
    DateTime? CalculadoEm,
    IReadOnlyList<HistoricoDoCliente> Historico);

/// <summary><c>POST /api/niveis/clientes/{clienteId}/degrau</c>. Motivo obrigatório (fica no histórico).</summary>
public sealed record FixarDegrauRequest(Guid DegrauId, string? Motivo, DateTime? Ate);

/// <summary>
/// <c>POST /api/niveis/clientes/{clienteId}/vip</c>. <c>marcar: false</c> <b>desmarca e mantém
/// desmarcado</b> mesmo que a regra automática bata: a decisão humana fica gravada, não só a marca
/// (NIVEIS §2.3).
/// </summary>
public sealed record MarcarVipRequest(bool Marcar, string? Motivo, DateTime? Ate);
