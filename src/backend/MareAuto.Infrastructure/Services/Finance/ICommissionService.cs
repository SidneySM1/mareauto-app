using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>Comissão por item de mão de obra executado (FIN-04).</summary>
public interface ICommissionService
{
    /// <summary>
    /// Calcula as comissões de uma OS ENTREGUE (FIN-04). Idempotente por item: rodar de novo não
    /// duplica nem recalcula o que já existe. NÃO commita — o job e o endpoint compõem a transação.
    /// Devolve vazio quando o módulo de comissão está desligado, quando a OS não foi entregue ou
    /// quando não há mão de obra a comissionar.
    /// </summary>
    Task<IReadOnlyList<Commission>> GerarDaEntregaAsync(Guid tenantId, Guid osId, Guid? atorId, string? atorNome,
        CancellationToken ct);

    /// <summary>Comissões de um período (<c>AAAA-MM</c>), agrupadas por mecânico.</summary>
    Task<ComissoesDoPeriodo> ConsultarAsync(Guid tenantId, string periodo, Guid? usuarioId, CancellationToken ct);

    /// <summary>
    /// Fecha o período: <c>Pending</c> → <c>Approved</c> → <c>Paid</c>. Só avança (nunca volta) e só
    /// mexe nas linhas que estão no estado anterior ao pedido. Commita.
    /// </summary>
    Task<(int Afetadas, FinanceErro? Erro)> FecharAsync(Guid tenantId, string periodo, Guid? usuarioId,
        CommissionStatus status, Guid? atorId, string? atorNome, CancellationToken ct);
}

/// <summary>Totais de um mecânico no período.</summary>
/// <param name="UsuarioId">Mecânico.</param>
/// <param name="Nome">Nome para a tela (resolvido aqui para a tela não depender do módulo equipe).</param>
/// <param name="Itens">Quantas linhas.</param>
/// <param name="Base">Soma das bases (mão de obra executada).</param>
/// <param name="Total">Soma das comissões.</param>
/// <param name="Pendente">Parte ainda <c>Pending</c>.</param>
/// <param name="Aprovado">Parte <c>Approved</c>.</param>
/// <param name="Pago">Parte <c>Paid</c>.</param>
/// <param name="NivelNome">Nível ATUAL da pessoa (NIVEIS §3.1); <c>null</c> sem módulo ou sem nível.</param>
/// <param name="AcrescimoDoNivelPercentual">
/// Pontos percentuais que o nível ATUAL soma à comissão (NIVEIS §3.3); <c>null</c> quando o nível não
/// concede nada. É informativo: cada linha já guarda o percentual do dia da entrega, que é o que
/// vale para pagar — este número existe para a tela conseguir EXPLICAR o percentual da linha.
/// </param>
public sealed record ComissaoPorMecanico(
    Guid UsuarioId,
    string Nome,
    /// <summary>Para a tela pôr a tarja do papel ao lado do nome (o demo usa nomes de gente).</summary>
    UserRole Papel,
    int Itens,
    decimal Base,
    decimal Total,
    decimal Pendente,
    decimal Aprovado,
    decimal Pago,
    string? NivelNome = null,
    decimal? AcrescimoDoNivelPercentual = null);

/// <summary>Resposta de <c>GET /api/financeiro/comissoes?periodo=&amp;usuarioId=</c>.</summary>
/// <param name="Periodo"><c>AAAA-MM</c>.</param>
/// <param name="PeriodoRotulo">"dezembro de 2026".</param>
/// <param name="Linhas">Detalhe item a item, da mais nova para a mais antiga.</param>
/// <param name="PorMecanico">Agrupado, para o fechamento.</param>
/// <param name="Total">Soma geral do período no recorte.</param>
/// <param name="Pendente">Quanto ainda está <c>Pending</c> (o que o botão Fechar vai mexer).</param>
/// <param name="Aprovado">Quanto está <c>Approved</c>.</param>
/// <param name="Pago">Quanto já foi pago.</param>
/// <param name="ComissaoLigada">Flag <c>CommissionEnabled</c> do tenant (exige Financeiro).</param>
public sealed record ComissoesDoPeriodo(
    string Periodo,
    string PeriodoRotulo,
    IReadOnlyList<LinhaDeComissao> Linhas,
    IReadOnlyList<ComissaoPorMecanico> PorMecanico,
    decimal Total,
    decimal Pendente,
    decimal Aprovado,
    decimal Pago,
    bool ComissaoLigada);

/// <summary>Uma linha de comissão com o que a tela mostra.</summary>
public sealed record LinhaDeComissao(Commission Comissao, string MecanicoNome, int OsNumero);
