using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Domain.ServiceOrders;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// A PORTA DO MÓDULO <c>os</c> para os outros módulos (PLANO §3.6). Quem precisa criar OS ou mudar
/// status NÃO escreve em <c>ServiceOrder</c>: chama aqui, e a mudança passa pela
/// <see cref="ServiceOrderStateMachine"/> com histórico, <c>ActivityLog</c> e eventos na mesma
/// transação (DOMINIO §3, regra geral 2).
///
/// Quem consome:
/// <list type="bullet">
///   <item><c>radar</c> — <see cref="CriarEmContatoAsync"/> no Match (T01);</item>
///   <item><c>agenda</c> — <see cref="GarantirOsAgendadaAsync"/> (T02 quando não há OS;
///   T04 quando vem <c>OsId</c>, sem criar segunda OS para o veículo) e
///   <see cref="AplicarTransicaoAsync"/> com <c>Para=CheckedIn</c> no "Chegou" (T07);</item>
///   <item><c>orcamento</c> — <see cref="AplicarTransicaoAsync"/> em T09, T11, T13, T15, T16, T18;</item>
///   <item><c>execucao</c> — T19, T20, T22, T23, T25, T27 e <see cref="ContextoAsync"/> para publicar
///   <c>service_order.parts_requested</c>/<c>parts_received</c>;</item>
///   <item><c>garantia</c> — <see cref="ContextoAsync"/> e a OS de retorno pela Nova entrada;</item>
///   <item><c>financeiro</c> — <see cref="AtualizarPagamentoAsync"/> (mantém <c>PaidTotal</c>/
///   <c>PaymentStatus</c>, que a entrega consulta em RN-26);</item>
///   <item><c>pesquisa</c>/<c>lembretes</c>/<c>busca</c> — leitura por entidade (mesmo DbContext).</item>
/// </list>
///
/// TRANSAÇÃO: cada método persiste com <c>IUnitOfWork.CommitAsync</c>, que REAPROVEITA a transação já
/// aberta pelo chamador. Então a agenda pode abrir a sua, criar o <c>Appointment</c>, chamar aqui e
/// commitar tudo junto.
/// </summary>
public interface IServiceOrderService
{
    /// <summary>
    /// T01 — abre OS em <c>Contact</c> (Match do Radar ou contato manual da Recepção/Comercial).
    /// Numera pela <c>INumberSequence</c>, define a fila (<c>QueueRole</c>) e publica
    /// <c>service_order.contact_opened</c>. O <c>radar.matched</c> continua sendo do Radar.
    /// Conflito: <c>os_aberta_para_veiculo</c> (409) quando o veículo já tem OS aberta, salvo
    /// <c>CriarMesmoAssim</c>.
    /// </summary>
    Task<ResultadoDeOs> CriarEmContatoAsync(NovaOsEmContato pedido, CancellationToken ct);

    /// <summary>
    /// T02/T04 — garante UMA OS <c>Scheduled</c> para o agendamento. Com <c>OsId</c> preenchido
    /// (OS em <c>Contact</c> que virou horário marcado) aplica T04 na OS existente, SEM criar uma
    /// segunda OS para o veículo; sem <c>OsId</c>, cria a OS em <c>Scheduled</c> (T02).
    /// Os eventos <c>appointment.*</c> são da agenda: aqui não são publicados.
    /// </summary>
    Task<ResultadoDeOs> GarantirOsAgendadaAsync(OsDeAgendamento pedido, CancellationToken ct);

    /// <summary>
    /// T03/T05/T07 — Nova entrada em 5 passos (OS-03). Cria a OS já em <c>CheckedIn</c> com
    /// <c>CheckInInspection</c> parcial e <c>CheckInIncomplete=true</c>, grava
    /// <c>VehicleMileageLog(CheckIn)</c>, e publica <c>service_order.checked_in</c> (+
    /// <c>service_order.assigned</c> quando já há mecânico). Com <c>OsContatoId</c> aplica T05 e com
    /// <c>AgendamentoId</c>+<c>OsId</c> aplica T07, em vez de criar outra OS.
    /// </summary>
    Task<ResultadoDeEntrada> CriarPelaNovaEntradaAsync(NovaEntrada pedido, CancellationToken ct);

    /// <summary>
    /// Aplica uma transição em OS existente: valida <c>rowVersion</c> (409 <c>conflito_edicao</c>),
    /// consulta a máquina de estados (403 <c>sem_permissao</c> / 409 <c>transicao_invalida</c> com os
    /// motivos), grava histórico + <c>ActivityLog</c>, roda os efeitos colaterais e publica os
    /// eventos <c>service_order.*</c> da transição.
    /// </summary>
    Task<ResultadoDeTransicao> AplicarTransicaoAsync(PedidoDeTransicao pedido, CancellationToken ct);

    /// <summary>
    /// Como <see cref="AplicarTransicaoAsync"/>, mas numa OS JÁ CARREGADA e SEM commit: para quem
    /// precisa compor a mesma transação (entrega, check-in, apontamento). Quem chama commita.
    /// </summary>
    Task<ResultadoDeTransicao> AplicarEmAsync(ServiceOrder os, ServiceOrderStatus para, DadosDaTransicao dados, CancellationToken ct);

    /// <summary>Fatos da OS para a máquina de estados julgar pré-condições (lê orçamento/execução pela ponte).</summary>
    Task<ServiceOrderStateMachine.Fatos> FatosAsync(ServiceOrder os, CancellationToken ct);

    /// <summary>Status que este papel pode acionar agora — alimenta <c>transicoesPermitidas</c> da API §7.</summary>
    Task<IReadOnlyList<ServiceOrderStatus>> TransicoesPermitidasAsync(ServiceOrder os, UserRole? papel, CancellationToken ct);

    /// <summary>
    /// Contexto de template/evento da OS (cliente, veículo, totais, link público). Outros módulos usam
    /// para publicar eventos <c>service_order.*</c> sem remontar as variáveis na mão.
    /// </summary>
    Task<OsContexto?> ContextoAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>
    /// Atribui/troca mecânico (e baia) e publica <c>service_order.assigned</c>. Usado pelo detalhe da
    /// OS, pelo Pátio e pela reatribuição em lote da Equipe (EQP-04).
    /// </summary>
    Task<ResultadoDeTransicao> AtribuirAsync(Guid tenantId, Guid osId, Guid? mecanicoId, Guid? baiaId,
        Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct);

    /// <summary>Altera o prazo prometido (motivo obrigatório) e publica <c>service_order.eta_changed</c>.</summary>
    Task<ResultadoDeTransicao> AlterarPrazoAsync(Guid tenantId, Guid osId, DateTime prazo, string motivo,
        Guid? atorId, string? atorNome, uint? rowVersion, CancellationToken ct);

    /// <summary>
    /// Atualiza os totais pagos e a situação derivada (RN-26) — porta do módulo <c>financeiro</c>,
    /// para ele não escrever direto no agregado da OS. Não é transição e não publica evento de OS.
    /// </summary>
    Task<bool> AtualizarPagamentoAsync(Guid tenantId, Guid osId, decimal pagoTotal, PaymentStatus situacao, CancellationToken ct);
}

/// <summary>Erro de negócio no formato que a API publica (<c>{error, code}</c> de API §0).</summary>
/// <param name="Code">Código snake_case de API §24.</param>
/// <param name="Mensagem">Texto em português dizendo o que fazer.</param>
/// <param name="Motivos">Pré-condições abertas (corpo do 409 <c>transicao_invalida</c>).</param>
/// <param name="OsId">OS em conflito (<c>os_aberta_para_veiculo</c>).</param>
/// <param name="OsNumero">Número da OS em conflito.</param>
/// <param name="SemPermissao">Verdadeiro quando o certo é 403, não 409.</param>
/// <param name="Saldo">Saldo em aberto, que o 400 <c>pagamento_pendente</c> publica (API §7).</param>
public sealed record OsErro(
    string Code,
    string Mensagem,
    IReadOnlyList<string>? Motivos = null,
    Guid? OsId = null,
    int? OsNumero = null,
    bool SemPermissao = false,
    decimal? Saldo = null);

/// <summary>Resultado de criação: a OS, se ela nasceu agora e qual transição foi aplicada.</summary>
public sealed record ResultadoDeOs(ServiceOrder? Os, bool Criada, string? Transicao, OsErro? Erro = null)
{
    public bool Ok => Erro is null && Os is not null;
    public static ResultadoDeOs Falha(OsErro erro) => new(null, false, null, erro);
}

/// <summary>Resultado da Nova entrada, com os avisos não bloqueantes que a tela mostra.</summary>
public sealed record ResultadoDeEntrada(
    ServiceOrder? Os,
    bool CheckInIncompleto,
    IReadOnlyList<string> Avisos,
    OsErro? Erro = null)
{
    public bool Ok => Erro is null && Os is not null;
    public static ResultadoDeEntrada Falha(OsErro erro) => new(null, false, [], erro);
}

/// <summary>Resultado de uma transição (ou de uma mudança auditada como atribuir/prazo).</summary>
public sealed record ResultadoDeTransicao(
    bool Ok,
    ServiceOrder? Os,
    ServiceOrderStateMachine.Transicao? Transicao,
    Guid? HistoricoId,
    IReadOnlyList<string> Eventos,
    OsErro? Erro = null)
{
    public static ResultadoDeTransicao Falha(OsErro erro, ServiceOrder? os = null) => new(false, os, null, null, [], erro);
}

/// <summary>Dados de uma transição em OS já carregada.</summary>
/// <param name="Papel">Papel de quem age; <c>null</c> = sistema (job/worker/webhook).</param>
/// <param name="AtorId">Usuário que age (nulo no sistema).</param>
/// <param name="AtorNome">Nome para o histórico e a timeline.</param>
/// <param name="Motivo">Código do motivo (<c>sem_retorno</c>, <c>no_show</c>…).</param>
/// <param name="Justificativa">Texto livre; obrigatório em T28/T29.</param>
/// <param name="AppointmentId">Agendamento a vincular (T02/T04/T07).</param>
/// <param name="PecaNome">Nome da peça, para o template de <c>waiting_parts</c>/<c>parts_received</c>.</param>
/// <param name="KmSaida">Km de saída (T26, via <c>DeliveryService</c>).</param>
/// <param name="CorrigirKm">Autoriza km de saída menor que o de entrada (RN-26).</param>
/// <param name="AlvoDaReversao">Status a restaurar em T29; <c>null</c> = o último do histórico.</param>
/// <param name="FatosExtra">Ajuste final nos fatos (a entrega informa o aceite e o pagamento).</param>
public sealed record DadosDaTransicao(
    UserRole? Papel,
    Guid? AtorId = null,
    string? AtorNome = null,
    string? Motivo = null,
    string? Justificativa = null,
    Guid? AppointmentId = null,
    string? PecaNome = null,
    int? KmSaida = null,
    bool CorrigirKm = false,
    ServiceOrderStatus? AlvoDaReversao = null,
    Func<ServiceOrderStateMachine.Fatos, ServiceOrderStateMachine.Fatos>? FatosExtra = null,
    /// <summary>
    /// O ator é o CLIENTE por link público, e não o sistema. Com <c>Papel</c> nulo os dois são
    /// indistinguíveis, e eles têm colunas diferentes em DOMINIO §3 (<c>S</c> e <c>Pub</c>): T15,
    /// por exemplo, é pública e não de sistema. Quem aplica transição a partir de rota
    /// <c>AllowAnonymous</c> manda <c>true</c>; o histórico e o <c>ActivityLog</c> seguem gravando
    /// "Cliente" com <c>AtorId</c> nulo.
    /// </summary>
    bool AtorPublico = false);

/// <summary>Pedido de transição por id (a rota <c>POST /api/os/{id}/transicao</c>).</summary>
public sealed record PedidoDeTransicao(
    Guid TenantId,
    Guid OsId,
    ServiceOrderStatus Para,
    DadosDaTransicao Dados,
    uint? RowVersion = null);

/// <summary>Abertura de OS em <c>Contact</c> (T01).</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="CustomerId">Cliente (ativo, com telefone).</param>
/// <param name="VehicleId">Veículo (ativo).</param>
/// <param name="Queixa">Motivo do contato nas palavras do cliente ou o texto da sugestão do Radar.</param>
/// <param name="Origem">`Radar` no Match, `WalkIn` no contato manual.</param>
/// <param name="FilaPapel">Fila do atendimento; nulo usa <c>RadarDefaultQueueRole</c>.</param>
/// <param name="ResponsavelId">Pessoa da Recepção/Comercial responsável.</param>
/// <param name="RadarSuggestionId">Sugestão que gerou o atendimento.</param>
/// <param name="BranchId">Filial.</param>
/// <param name="AtorId">Quem agiu (no Radar, quem deu Match).</param>
/// <param name="AtorNome">Nome de quem agiu.</param>
/// <param name="AtorPapel">Papel de quem agiu; nulo = sistema.</param>
/// <param name="CriarMesmoAssim">Ignora o conflito de OS aberta para o veículo.</param>
/// <param name="Prioridade">Prioridade inicial.</param>
public sealed record NovaOsEmContato(
    Guid TenantId,
    Guid CustomerId,
    Guid VehicleId,
    string Queixa,
    ServiceOrderOrigin Origem = ServiceOrderOrigin.Radar,
    UserRole? FilaPapel = null,
    Guid? ResponsavelId = null,
    Guid? RadarSuggestionId = null,
    Guid? BranchId = null,
    Guid? AtorId = null,
    string? AtorNome = null,
    UserRole? AtorPapel = null,
    bool CriarMesmoAssim = false,
    ServiceOrderPriority Prioridade = ServiceOrderPriority.Normal);

/// <summary>OS de agendamento (T02 quando <paramref name="OsId"/> é nulo; T04 quando vem preenchido).</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="AppointmentId">Agendamento já criado pela agenda.</param>
/// <param name="CustomerId">Cliente.</param>
/// <param name="VehicleId">Veículo.</param>
/// <param name="OsId">OS existente (em <c>Contact</c>) a promover para <c>Scheduled</c> — evita a segunda OS.</param>
/// <param name="Queixa">Serviço/queixa combinada no telefone.</param>
/// <param name="PrazoPrometido">Previsão combinada.</param>
/// <param name="MecanicoId">Mecânico reservado.</param>
/// <param name="BaiaId">Baia reservada.</param>
/// <param name="Origem">`Appointment` no agendamento comum; `Radar` quando o horário veio de um match.</param>
/// <param name="BranchId">Filial.</param>
/// <param name="AtorId">Quem agendou.</param>
/// <param name="AtorNome">Nome de quem agendou.</param>
/// <param name="AtorPapel">Papel de quem agendou.</param>
/// <param name="CriarMesmoAssim">Ignora o conflito de OS aberta para o veículo.</param>
public sealed record OsDeAgendamento(
    Guid TenantId,
    Guid AppointmentId,
    Guid CustomerId,
    Guid VehicleId,
    Guid? OsId = null,
    string? Queixa = null,
    DateTime? PrazoPrometido = null,
    Guid? MecanicoId = null,
    Guid? BaiaId = null,
    ServiceOrderOrigin Origem = ServiceOrderOrigin.Appointment,
    Guid? BranchId = null,
    Guid? AtorId = null,
    string? AtorNome = null,
    UserRole? AtorPapel = null,
    bool CriarMesmoAssim = false);

/// <summary>Nova entrada (OS-03). O endpoint resolve cliente/veículo antes e passa os ids aqui.</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="CustomerId">Cliente (criado antes quando novo).</param>
/// <param name="VehicleId">Veículo (criado antes quando novo).</param>
/// <param name="Queixa">Queixa nas palavras do cliente (obrigatória).</param>
/// <param name="Km">Km de entrada.</param>
/// <param name="Combustivel">Nível do tanque 0–8.</param>
/// <param name="ClienteAguardando">Cliente espera no salão.</param>
/// <param name="Prazo">Prazo prometido.</param>
/// <param name="MecanicoId">Mecânico já atribuído.</param>
/// <param name="BaiaId">Baia.</param>
/// <param name="Prioridade">Prioridade.</param>
/// <param name="OsContatoId">OS em <c>Contact</c> que está sendo recebida (T05).</param>
/// <param name="AgendamentoId">Agendamento que trouxe o cliente (T07 quando há OS).</param>
/// <param name="OsAgendadaId">OS em <c>Scheduled</c> a receber (T07).</param>
/// <param name="GarantiaOsId">OS original, quando é retorno em garantia (RN-28).</param>
/// <param name="Origem">Origem a gravar quando a OS nasce aqui.</param>
/// <param name="BranchId">Filial.</param>
/// <param name="AtorId">Quem recebeu o veículo.</param>
/// <param name="AtorNome">Nome de quem recebeu.</param>
/// <param name="AtorPapel">Papel de quem recebeu.</param>
/// <param name="CriarMesmoAssim">Ignora o conflito de OS aberta para o veículo.</param>
/// <param name="CorrigirKm">Confirma km menor que o último registrado (RN-06).</param>
/// <param name="ItensDeixados">Objetos deixados no carro.</param>
/// <param name="ClientePresente">Cliente estava na recepção.</param>
public sealed record NovaEntrada(
    Guid TenantId,
    Guid CustomerId,
    Guid VehicleId,
    string Queixa,
    int? Km = null,
    short? Combustivel = null,
    bool ClienteAguardando = false,
    DateTime? Prazo = null,
    Guid? MecanicoId = null,
    Guid? BaiaId = null,
    ServiceOrderPriority Prioridade = ServiceOrderPriority.Normal,
    Guid? OsContatoId = null,
    Guid? AgendamentoId = null,
    Guid? OsAgendadaId = null,
    Guid? GarantiaOsId = null,
    ServiceOrderOrigin Origem = ServiceOrderOrigin.WalkIn,
    Guid? BranchId = null,
    Guid? AtorId = null,
    string? AtorNome = null,
    UserRole? AtorPapel = null,
    bool CriarMesmoAssim = false,
    bool CorrigirKm = false,
    string? ItensDeixados = null,
    bool ClientePresente = true);
