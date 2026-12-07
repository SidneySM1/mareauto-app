using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Execution;

/// <summary>
/// "Marcar pronto" (EXE-06; T23). As pré-condições são as de DOMINIO §3 e quem as julga é a
/// <c>ServiceOrderStateMachine</c> — este serviço REÚNE os fatos (itens, checklist, foto depois,
/// pedidos de peça), aplica os efeitos que são do pátio (concluir itens, parar cronômetros) e pede a
/// transição. Não duplica regra de transição.
/// </summary>
public interface IReadyService
{
    /// <summary>
    /// Pré-conferência: o que falta para marcar pronto, em português. A tela mostra ANTES de o
    /// mecânico tentar — "Marcar pronto" que falha é o pior momento para descobrir pendência.
    ///
    /// <para>
    /// <paramref name="usuarioId"/> é quem está olhando, e serve para UMA coisa: ler a autonomia do
    /// nível (NIVEIS §3.3) e devolvê-la em <see cref="PreConferenciaDePronto.AutonomiaDoNivel"/>.
    /// Nulo = sem autonomia de nível, que é o comportamento de sempre.
    /// </para>
    /// </summary>
    Task<PreConferenciaDePronto> ConferirAsync(Guid tenantId, Guid osId, UserRole? papel, CancellationToken ct,
        Guid? usuarioId = null);

    /// <summary>
    /// O nível desta pessoa concede "marcar Pronto sem conferência de outra pessoa" (NIVEIS §3.3)?
    ///
    /// <para>
    /// É o que o endpoint consulta ANTES de exigir que quem marca seja o mecânico RESPONSÁVEL pela
    /// OS. Sempre <c>false</c> com o módulo desligado — e aí nada muda.
    /// </para>
    /// </summary>
    Task<AutonomiaDePronto> AutonomiaAsync(Guid tenantId, Guid? usuarioId, CancellationToken ct);

    /// <summary>
    /// Aplica T23: conclui os itens aprovados em aberto quando
    /// <c>PedidoDePronto.MarcarTodosComoExecutados</c>, fecha os cronômetros abertos e publica
    /// <c>service_order.ready</c> pela transição. Falha devolve 409 com os motivos.
    /// </summary>
    Task<ResultadoDePronto> MarcarProntoAsync(PedidoDePronto pedido, CancellationToken ct);
}

/// <summary>Autonomia que o nível concede no "Pronto" (NIVEIS §3.3).</summary>
/// <param name="SemConferencia">Pode fechar a OS sem a conferência de outra pessoa.</param>
/// <param name="NivelNome">Nível que concedeu; nulo quando não há nível.</param>
public sealed record AutonomiaDePronto(bool SemConferencia, string? NivelNome)
{
    public static readonly AutonomiaDePronto Nenhuma = new(false, null);
}

/// <summary>Pré-conferência de "marcar pronto".</summary>
/// <param name="Encontrada">A OS existe.</param>
/// <param name="Status">Status atual.</param>
/// <param name="PodeMarcar">Nenhuma pendência: o botão pode ficar habilitado.</param>
/// <param name="Motivos">Pendências em português (mesmo texto do 409).</param>
/// <param name="ItensAprovados">Itens aprovados do orçamento vigente.</param>
/// <param name="ItensEmAberto">Descrição dos itens aprovados que não estão <c>Done</c>/<c>Skipped</c>.</param>
/// <param name="PedidosDePecaAbertos">Pedidos de peça ainda em aberto.</param>
/// <param name="ChecklistPendente">Itens de checklist obrigatório sem resposta.</param>
/// <param name="CronometrosAbertos">Cronômetros que serão fechados ao marcar pronto.</param>
/// <param name="ExigeFotoDepois">A oficina exige foto do serviço concluído.</param>
/// <param name="TemFotoDepois">Já existe foto da etapa de execução.</param>
/// <param name="AutonomiaDoNivel">
/// O NÍVEL da pessoa concede "marcar Pronto sem conferência de outra pessoa" (NIVEIS §3.3). Com o
/// módulo desligado é sempre <c>false</c> e nada muda. Vai na resposta para a tela poder EXPLICAR por
/// que o botão está habilitado numa OS que não é dela.
/// </param>
/// <param name="NivelNome">Nome do nível que concedeu a autonomia; nulo quando não há.</param>
public sealed record PreConferenciaDePronto(
    bool Encontrada,
    ServiceOrderStatus? Status,
    bool PodeMarcar,
    IReadOnlyList<string> Motivos,
    int ItensAprovados,
    IReadOnlyList<string> ItensEmAberto,
    int PedidosDePecaAbertos,
    IReadOnlyList<string> ChecklistPendente,
    int CronometrosAbertos,
    bool ExigeFotoDepois,
    bool TemFotoDepois,
    bool AutonomiaDoNivel = false,
    string? NivelNome = null)
{
    public static readonly PreConferenciaDePronto NaoEncontrada =
        new(false, null, false, ["OS não encontrada."], 0, [], 0, [], 0, false, false);
}

/// <summary>Pedido de "marcar pronto" (API §9: <c>{marcarTodosComoExecutados?}</c>).</summary>
public sealed record PedidoDePronto(
    Guid TenantId,
    Guid OsId,
    Guid? AtorId,
    UserRole? Papel,
    string? AtorNome = null,
    bool MarcarTodosComoExecutados = false,
    uint? RowVersion = null);

/// <summary>Resultado de "marcar pronto".</summary>
/// <param name="Ok">Deu certo.</param>
/// <param name="Os">OS depois da transição.</param>
/// <param name="ItensConcluidos">Quantos itens foram marcados como executados nesta ação.</param>
/// <param name="CronometrosFechados">Quantos apontamentos foram encerrados.</param>
/// <param name="Erro">Erro de negócio com os motivos.</param>
public sealed record ResultadoDePronto(
    bool Ok,
    ServiceOrder? Os,
    int ItensConcluidos = 0,
    int CronometrosFechados = 0,
    ExecucaoErro? Erro = null)
{
    public static ResultadoDePronto Falha(ExecucaoErro erro) => new(false, null, Erro: erro);
}
