using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>Um ponto do gráfico de faturamento (um dia, uma semana ou um mês).</summary>
public sealed record PontoDeFaturamento(
    string Chave,
    string Rotulo,
    decimal MaoDeObra,
    decimal Pecas,
    decimal Terceiros,
    decimal Taxas,
    decimal Descontos,
    decimal Total,
    int OsEntregues);

/// <summary>
/// Faturamento do período (API §20): mão de obra × peças × terceiros × taxas − descontos.
/// </summary>
/// <param name="Baldes">Inclui os períodos VAZIOS — gráfico que pula o dia sem venda mente sobre a tendência.</param>
/// <param name="TicketMedio">Total ÷ OS entregues; zero quando não houve entrega.</param>
public sealed record RelatorioDeFaturamento(
    string Periodo,
    IReadOnlyList<PontoDeFaturamento> Baldes,
    PontoDeFaturamento Totais,
    decimal TicketMedio);

/// <summary>Tempo médio que a OS passa num status, de <c>ServiceOrderStatusHistory</c> (REL-02).</summary>
/// <param name="Amostras">Quantas passagens entraram na média — média de 1 OS não é média.</param>
public sealed record TempoPorEtapa(ServiceOrderStatus Status, double HorasMedias, int Amostras);

/// <summary>Taxa de aprovação de orçamento, por documento e por item (REL-02).</summary>
public sealed record AprovacaoDeOrcamento(
    int Enviados,
    int Aprovados,
    int ParcialmenteAprovados,
    int Recusados,
    int Expirados,
    decimal TaxaPorOrcamento,
    int ItensEnviados,
    int ItensAprovados,
    int ItensRecusados,
    decimal TaxaPorItem);

/// <summary>OS por status e origem, tempo por etapa e aprovação (API §20 <c>/api/relatorios/os</c>).</summary>
public sealed record RelatorioDeOs(
    string Periodo,
    IReadOnlyDictionary<ServiceOrderStatus, int> PorStatus,
    IReadOnlyDictionary<ServiceOrderOrigin, int> PorOrigem,
    int Criadas,
    int Entregues,
    int Canceladas,
    IReadOnlyList<TempoPorEtapa> TempoPorEtapa,
    double? HorasDePortaAPorta,
    AprovacaoDeOrcamento Aprovacao);

/// <summary>Produtividade de um mecânico no período (REL-02).</summary>
/// <param name="HorasApontadas">Soma de <c>WorkLog.Minutes</c> — o que ele registrou.</param>
/// <param name="HorasVendidas">Soma de <c>QuoteItem.EstimatedMinutes</c> dos itens concluídos por ele.</param>
/// <param name="HorasDeRetrabalho">Apontamentos <c>Rework</c>: o que foi refeito.</param>
/// <param name="Nps">
/// NPS das avaliações em que ele é o mecânico; <c>null</c> sem resposta nenhuma (a tela mostra "—",
/// nunca 0 — NPS 0 é um resultado ruim de verdade e não pode ser confundido com falta de dado).
/// </param>
public sealed record ProdutividadeDeMecanico(
    Guid UsuarioId,
    string Nome,
    double HorasApontadas,
    double HorasVendidas,
    int OsConcluidas,
    double HorasDeRetrabalho,
    int RetornosEmGarantia,
    decimal TicketMedio,
    decimal Faturamento,
    int? Nps,
    int Avaliacoes)
{
    /// <summary>Vendidas ÷ apontadas: acima de 100% o mecânico entrega mais rápido que o estimado.</summary>
    public decimal Eficiencia => HorasApontadas <= 0 ? 0m : Math.Round((decimal)(HorasVendidas / HorasApontadas) * 100m, 1);
}

/// <summary>Clientes no período (REL-02): ticket, recorrência, novos × recorrentes, sem retorno.</summary>
public sealed record RelatorioDeClientes(
    string Periodo,
    decimal TicketMedio,
    int ClientesAtendidos,
    int Novos,
    int Recorrentes,
    decimal RecorrenciaMedia12m,
    int SemRetorno6Meses,
    int Ativos);

/// <summary>Uma linha dos "top" do catálogo.</summary>
public sealed record ItemDeCatalogo(Guid? Id, string Descricao, int Vezes, decimal Total);

/// <summary>Top serviços, peças e itens mais recusados (API §20 <c>/api/relatorios/catalogo</c>).</summary>
public sealed record RelatorioDeCatalogo(
    string Periodo,
    IReadOnlyList<ItemDeCatalogo> TopServicos,
    IReadOnlyList<ItemDeCatalogo> TopPecas,
    IReadOnlyList<ItemDeCatalogo> MaisRecusados);

/// <summary>Recebimentos por forma de pagamento.</summary>
public sealed record RecebimentoPorForma(PaymentMethod Forma, int Quantidade, decimal Total, decimal Liquido);

/// <summary>Financeiro do período (API §20). Só com <c>FinanceEnabled</c>.</summary>
public sealed record RelatorioFinanceiro(
    string Periodo,
    IReadOnlyList<RecebimentoPorForma> PorForma,
    decimal Recebido,
    decimal Estornado,
    decimal AReceber,
    decimal Vencido,
    int ParcelasVencidas,
    decimal ComissoesPendentes,
    decimal ComissoesPagas,

    // ── A saída (FIN-05) ────────────────────────────────────────────────────────────────────
    // Até aqui o relatório só tinha ENTRADA, e por isso "faturei 40 mil" nunca respondia "sobrou
    // quanto". `ResultadoDeCaixa` é o número que o dono realmente quer.
    decimal Pago,
    decimal APagar,
    decimal VencidoAPagar,
    int ContasVencidas,
    IReadOnlyList<DespesaPorCategoria> PorCategoria,
    decimal ResultadoDeCaixa);

/// <summary>Despesa do período agrupada por categoria, como a oficina a chama hoje.</summary>
public sealed record DespesaPorCategoria(Guid CategoriaId, string Categoria,
    ExpenseCategoryKind Natureza, int Quantidade, decimal Total);

/// <summary>Uma peça no relatório de estoque.</summary>
public sealed record PecaNoEstoque(
    Guid Id,
    string Sku,
    string Nome,
    decimal Saldo,
    decimal Reservado,
    decimal? Minimo,
    decimal? CustoMedio,
    decimal ValorEmEstoque,
    DateTime? UltimaSaida,
    int? DiasParado,
    decimal GiroNoPeriodo);

/// <summary>Estoque (API §20). <paramref name="MovimentosDisponiveis"/> falso = sem o módulo, sem giro.</summary>
public sealed record RelatorioDeEstoque(
    string Periodo,
    bool MovimentosDisponiveis,
    IReadOnlyList<PecaNoEstoque> AbaixoDoMinimo,
    IReadOnlyList<PecaNoEstoque> Parados,
    decimal ValorTotalEmEstoque,
    int TotalDePecas);

/// <summary>
/// Relatórios gerenciais (REL-02; API §20). Um método por cartão de TELAS §3.24, todos recebendo o
/// mesmo <see cref="PeriodoDeRelatorio"/> para que dois cartões da mesma tela nunca discordem sobre
/// o que é "este mês".
/// </summary>
public interface IReportsService
{
    Task<RelatorioDeFaturamento> FaturamentoAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct);

    Task<RelatorioDeOs> OsAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct);

    Task<IReadOnlyList<ProdutividadeDeMecanico>> MecanicosAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct);

    Task<RelatorioDeClientes> ClientesAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct);

    Task<RelatorioDeCatalogo> CatalogoAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct);

    /// <summary>Funil do Radar. Degrada para <see cref="FunilDoRadar.Indisponivel"/> sem o módulo.</summary>
    Task<FunilDoRadar> FunilDoRadarAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct);

    Task<RelatorioFinanceiro> FinanceiroAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct);

    Task<RelatorioDeEstoque> EstoqueAsync(Guid tenantId, PeriodoDeRelatorio periodo, CancellationToken ct);
}
