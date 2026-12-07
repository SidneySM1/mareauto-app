using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// Apontamento de tempo do pátio (EXE-02; RN-21/RN-22). <b>O relógio é o do servidor</b>: nenhum
/// método aceita "início" do cliente, exceto o lançamento manual, que é declaração auditada.
///
/// Quem aplica transição é sempre o <c>IServiceOrderService</c>: iniciar o primeiro
/// <c>Diagnosis</c> em <c>CheckedIn</c> pede T10, e o primeiro <c>Work</c> em <c>Approved</c> pede
/// T19 (RN-22) — este serviço não escreve <c>ServiceOrder.Status</c>.
/// </summary>
public interface IWorkLogService
{
    /// <summary>
    /// O apontamento aberto do usuário (há no máximo um — RN-21), em qualquer OS. É o que o
    /// <c>Stopwatch</c> do pátio mostra e o que fecha quando o mecânico começa outro serviço.
    /// </summary>
    Task<WorkLog?> AbertoDoUsuarioAsync(Guid tenantId, Guid usuarioId, CancellationToken ct);

    /// <summary>
    /// Inicia um apontamento (cronômetro). Fecha o aberto anterior do MESMO usuário com
    /// <see cref="PauseReason.OtherJob"/> — inclusive quando é de outra OS, e é isso que o
    /// <c>fechouAnterior</c> da resposta conta à tela (API §9).
    /// </summary>
    Task<ResultadoDeApontamento> IniciarAsync(IniciarApontamento pedido, CancellationToken ct);

    /// <summary>
    /// Pausa o apontamento aberto do usuário nesta OS, com motivo em chip.
    /// <see cref="PauseReason.WaitingPart"/> devolve <see cref="ResultadoDeApontamento.Sugestao"/> =
    /// <c>aguardando_pecas</c>: a tela oferece parar a OS, mas a transição só sai com pedido de peça
    /// registrado (pré-condição de T20/T22).
    /// </summary>
    Task<ResultadoDeApontamento> PausarAsync(PausarApontamento pedido, CancellationToken ct);

    /// <summary>Retoma: novo <c>WorkLog</c> no mesmo item (ou na OS) — o tempo anterior já está gravado.</summary>
    Task<ResultadoDeApontamento> RetomarAsync(IniciarApontamento pedido, CancellationToken ct);

    /// <summary>
    /// Lançamento manual (<c>execucao.apontar_manual</c>): início e fim informados, <c>Notes</c>
    /// obrigatório (RN-21). Não dispara transição — é registro de tempo passado, não começo de serviço.
    /// </summary>
    Task<ResultadoDeApontamento> LancarManualAsync(ApontamentoManual pedido, CancellationToken ct);

    /// <summary>Apontamentos da OS com os totais por item e por usuário (<c>GET …/apontamentos</c>).</summary>
    Task<ApontamentosDaOs> DaOsAsync(Guid tenantId, Guid osId, CancellationToken ct);

    /// <summary>
    /// Fecha todos os apontamentos abertos da OS (efeito de T23 e T26). Não commita: entra na
    /// transação de quem chamou.
    /// </summary>
    Task<int> FecharAbertosDaOsAsync(Guid tenantId, Guid osId, PauseReason? motivo, DateTime agora, CancellationToken ct);

    /// <summary>
    /// Pausa o apontamento aberto do usuário nesta OS com <see cref="PauseReason.WaitingPart"/> —
    /// efeito do pedido de peça bloqueante (RN-23). Não commita.
    /// </summary>
    Task<WorkLog?> PausarPorPecaAsync(Guid tenantId, Guid osId, Guid usuarioId, DateTime agora, CancellationToken ct);
}

/// <summary>Pedido de início/retomada do cronômetro (API §9: <c>{tipo, quoteItemId?}</c>).</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="OsId">OS.</param>
/// <param name="UsuarioId">Quem aponta.</param>
/// <param name="Papel">Papel de quem aponta (a transição T10/T19 é validada com ele).</param>
/// <param name="UsuarioNome">Nome para o histórico.</param>
/// <param name="Tipo">`Diagnosis`, `Work` ou `Rework`.</param>
/// <param name="QuoteItemId">Item do orçamento; nulo = apontamento da OS inteira.</param>
public sealed record IniciarApontamento(
    Guid TenantId,
    Guid OsId,
    Guid UsuarioId,
    UserRole? Papel,
    string? UsuarioNome,
    WorkLogType Tipo = WorkLogType.Work,
    Guid? QuoteItemId = null);

/// <summary>Pausa com motivo em chip (API §9: <c>{motivo, nota?}</c>).</summary>
public sealed record PausarApontamento(
    Guid TenantId,
    Guid OsId,
    Guid UsuarioId,
    PauseReason Motivo,
    string? Nota = null,
    string? UsuarioNome = null);

/// <summary>Lançamento manual (API §9: <c>{tipo, quoteItemId?, inicio, fim, nota}</c>).</summary>
public sealed record ApontamentoManual(
    Guid TenantId,
    Guid OsId,
    Guid UsuarioId,
    Guid AtorId,
    string? AtorNome,
    WorkLogType Tipo,
    DateTime Inicio,
    DateTime Fim,
    string Nota,
    Guid? QuoteItemId = null);

/// <summary>
/// Resultado de uma ação de cronômetro.
/// </summary>
/// <param name="Ok">Deu certo.</param>
/// <param name="WorkLog">Apontamento criado ou fechado.</param>
/// <param name="FechadoAntes">Apontamento que foi encerrado para este começar (RN-21).</param>
/// <param name="FechadoAntesOsNumero">Número da OS do apontamento encerrado — a tela avisa qual serviço parou.</param>
/// <param name="Transicao">Código da transição aplicada (T10/T19), quando houve.</param>
/// <param name="StatusDaOs">Status da OS depois da ação.</param>
/// <param name="Sugestao">Ação que a tela pode oferecer (<c>aguardando_pecas</c>).</param>
/// <param name="Erro">Erro de negócio; <c>null</c> quando <paramref name="Ok"/>.</param>
public sealed record ResultadoDeApontamento(
    bool Ok,
    WorkLog? WorkLog,
    WorkLog? FechadoAntes = null,
    int? FechadoAntesOsNumero = null,
    string? Transicao = null,
    ServiceOrderStatus? StatusDaOs = null,
    string? Sugestao = null,
    ExecucaoErro? Erro = null)
{
    public static ResultadoDeApontamento Falha(ExecucaoErro erro) => new(false, null, Erro: erro);
}

/// <summary>Totais de tempo da OS (<c>GET /api/execucao/os/{osId}/apontamentos</c>).</summary>
/// <param name="Apontamentos">Linha a linha, do mais recente para o mais antigo.</param>
/// <param name="MinutosTotais">Soma de tudo (apontamento aberto conta o decorrido até agora).</param>
/// <param name="PorItem">Minutos por <c>QuoteItemId</c> (<see cref="Guid.Empty"/> = sem item).</param>
/// <param name="PorUsuario">Minutos por usuário.</param>
public sealed record ApontamentosDaOs(
    IReadOnlyList<WorkLog> Apontamentos,
    int MinutosTotais,
    IReadOnlyDictionary<Guid, int> PorItem,
    IReadOnlyDictionary<Guid, int> PorUsuario);
