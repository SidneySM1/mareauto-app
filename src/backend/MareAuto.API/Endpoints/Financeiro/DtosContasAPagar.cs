using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Financeiro;

// ═══════════════════════════════════════════════════════════════════════════════════════════
//  CONTAS A PAGAR (FIN-05) — API §18.1
// ═══════════════════════════════════════════════════════════════════════════════════════════

/// <summary>
/// Uma conta na lista. Os campos "Rotulo" vêm resolvidos do servidor porque a tela não deve
/// traduzir enum nem montar rota de outro módulo: <see cref="OrigemLink"/> já chega pronto.
/// </summary>
public sealed record ContaDto(
    Guid Id,
    int Numero,
    string Descricao,
    string? Favorecido,
    Guid? FornecedorId,
    Guid CategoriaId,
    string CategoriaRotulo,
    DateOnly Vencimento,
    string VencimentoRotulo,
    int DiasDeAtraso,
    decimal Valor,
    decimal Pago,
    decimal Saldo,
    PayableStatus Status,
    string StatusRotulo,
    PayableOrigin Origem,
    string OrigemRotulo,
    string? OrigemDescricao,
    string? OrigemLink,
    Guid? ContaFixaId,
    string? RecorrenciaRotulo,
    string Rotulo,
    DateOnly? Emissao,
    string? Competencia,
    string? LinhaDigitavel,
    string? DocumentoUrl,
    string? Observacao,
    DateTime? PagaEm,
    bool PodeEditar,
    bool PodeCancelar,
    uint? RowVersion);

/// <summary>Uma baixa da conta (o detalhe).</summary>
public sealed record BaixaDto(
    Guid Id,
    decimal Valor,
    decimal? Juros,
    decimal? Desconto,
    decimal Desembolso,
    PaymentMethod Metodo,
    string MetodoRotulo,
    DateOnly PagoEm,
    string? Referencia,
    string? ComprovanteUrl,
    string? Autor,
    PaymentRecordStatus Status,
    bool EhEstorno);

/// <summary>
/// Painel paginado. Os totais são do RECORTE inteiro e não da página — quem paga conta soma antes
/// de decidir, e um total que muda ao virar a página não serve para nada.
/// </summary>
public sealed record APagarResposta(
    IReadOnlyList<ContaDto> Items,
    int Total,
    int Page,
    int PageSize,
    decimal TotalEmAberto,
    decimal TotalVencido,
    int Vencidas,
    decimal TotalVenceHoje,
    int VenceHoje,
    decimal TotalProximos7);

public sealed record ContaDetalheResposta(ContaDto Conta, IReadOnlyList<BaixaDto> Baixas);

/// <summary>Os números dos cartões do topo.</summary>
public sealed record ResumoAPagarResposta(
    decimal VenceHoje,
    int QtdVenceHoje,
    decimal Vencido,
    int QtdVencidas,
    decimal Proximos7,
    decimal PagoNoMes);

public sealed record CategoriaDeDespesaDto(
    Guid Id,
    string Codigo,
    string Nome,
    ExpenseCategoryKind Natureza,
    string NaturezaRotulo,
    bool Ativa,
    bool DoSistema,
    int Ordem);

/// <summary>Uma conta fixa na lista das regras.</summary>
public sealed record ContaFixaDto(
    Guid Id,
    string Descricao,
    string? Favorecido,
    Guid? FornecedorId,
    Guid CategoriaId,
    string CategoriaRotulo,
    decimal Valor,
    RecurrenceFrequency Periodicidade,
    string PeriodicidadeRotulo,
    int Intervalo,
    int DiaDoVencimento,
    bool UltimoDiaDoMes,
    DueDateAdjustment RegraFimDeSemana,
    string RegraFimDeSemanaRotulo,
    DateOnly Inicio,
    DateOnly? Fim,
    int? Ocorrencias,
    int Geradas,
    DateOnly? ProximoVencimento,
    PayableScheduleStatus Status,
    string StatusRotulo,
    string Resumo,
    uint? RowVersion);

/// <summary>A regra criada, com as contas que já nasceram dela — a tela mostra na hora.</summary>
public sealed record ContaFixaCriadaResposta(ContaFixaDto Regra, IReadOnlyList<ContaDto> Geradas);

/// <summary>
/// O resultado de editar a regra, em números: a tela diz "3 contas futuras atualizadas" em vez de
/// deixar a pessoa adivinhar o que aconteceu com o que já estava lançado.
/// </summary>
public sealed record ContaFixaEditadaResposta(ContaFixaDto Regra, int Atualizadas, int Regeradas);

// ─────────────────────────────── Escrita ───────────────────────────────

public sealed record ContaRequest(
    Guid CategoriaId,
    string Descricao,
    DateOnly Vencimento,
    decimal Valor,
    Guid? FornecedorId = null,
    string? Favorecido = null,
    DateOnly? Emissao = null,
    string? Competencia = null,
    string? LinhaDigitavel = null,
    string? DocumentoChave = null,
    string? Observacao = null,
    uint? RowVersion = null);

public sealed record PagarContaRequest(
    PaymentMethod Metodo,
    decimal? Valor = null,
    DateOnly? PagoEm = null,
    decimal? Juros = null,
    decimal? Desconto = null,
    string? Referencia = null,
    string? ComprovanteChave = null,
    string? Observacao = null,
    uint? RowVersion = null);

public sealed record MotivoRequest(string Motivo, uint? RowVersion = null);

public sealed record AdiarContaRequest(DateOnly Vencimento, uint? RowVersion = null);

public sealed record ContaFixaRequest(
    Guid CategoriaId,
    string Descricao,
    decimal Valor,
    RecurrenceFrequency Periodicidade,
    DateOnly Inicio,
    int Intervalo = 1,
    int? DiaDoMes = null,
    bool UltimoDiaDoMes = false,
    DueDateAdjustment RegraFimDeSemana = DueDateAdjustment.KeepDay,
    DateOnly? Fim = null,
    int? Ocorrencias = null,
    Guid? FornecedorId = null,
    string? Favorecido = null,
    string? Observacao = null,
    uint? RowVersion = null);

public sealed record CategoriaRequest(string Nome, ExpenseCategoryKind Natureza, bool Ativa = true, int Ordem = 0);
