using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Finance;

/// <summary>
/// As CONTAS FIXAS (FIN-05): aluguel, contador, internet, salário.
///
/// <para>
/// Toda ocorrência nasce por <see cref="GerarOcorrenciasAsync"/> e por nenhum outro caminho. Isso
/// não é organização: o agendador guarda a última execução em MEMÓRIA, então reiniciar a API roda
/// o job na hora, e a única defesa real contra conta duplicada é o índice único
/// <c>ux_payables_tenant_schedule_occurrence</c>. Um segundo caminho de inserção fura a garantia.
/// </para>
/// </summary>
public interface IPayableScheduleService
{
    /// <summary>Cria a regra e já gera as ocorrências que cabem na janela — a tela mostra na hora.</summary>
    Task<(PayableSchedule? Regra, IReadOnlyList<Payable> Geradas, FinanceErro? Erro)> CriarAsync(
        PedidoDeContaFixa pedido, CancellationToken ct);

    /// <summary>
    /// Edita a regra. Vale PARA A FRENTE: o que já venceu ou já foi pago não é tocado.
    /// Mudar valor/categoria/favorecido atualiza as futuras em aberto; mudar dia, frequência ou
    /// intervalo cancela as futuras intocadas e regera com números novos.
    /// </summary>
    Task<(PayableSchedule? Regra, int Atualizadas, int Regeradas, FinanceErro? Erro)> AtualizarAsync(
        PedidoDeContaFixa pedido, CancellationToken ct);

    Task<(PayableSchedule? Regra, FinanceErro? Erro)> PausarAsync(Guid tenantId, Guid regraId, string? motivo,
        Guid? atorId, CancellationToken ct);

    Task<(PayableSchedule? Regra, FinanceErro? Erro)> RetomarAsync(Guid tenantId, Guid regraId, DateOnly hoje,
        Guid? atorId, CancellationToken ct);

    /// <param name="cancelarFuturas">
    /// Cancela as ocorrências futuras ainda intocadas. As vencidas e as já pagas FICAM: encerrar a
    /// regra não paga ninguém.
    /// </param>
    Task<(PayableSchedule? Regra, int Canceladas, FinanceErro? Erro)> EncerrarAsync(Guid tenantId, Guid regraId,
        bool cancelarFuturas, DateOnly hoje, Guid? atorId, CancellationToken ct);

    /// <summary>
    /// Gera o que vence até a janela de adiantamento de cada regra. NÃO commita: quem commita é o
    /// job, num commit só com tudo o que ele fez no tick.
    /// </summary>
    Task<IReadOnlyList<Payable>> GerarOcorrenciasAsync(Guid tenantId, DateOnly hoje, int teto, CancellationToken ct);

    /// <summary>Encerra regras que passaram da data final ou do número de ocorrências. NÃO commita.</summary>
    Task<int> EncerrarRegrasVencidasAsync(Guid tenantId, DateOnly hoje, CancellationToken ct);

    uint? RowVersionDe(PayableSchedule regra);
}

/// <summary>Criação ou edição de uma conta fixa. <c>Id</c> nulo = criação.</summary>
public sealed record PedidoDeContaFixa(
    Guid TenantId,
    Guid CategoriaId,
    string Descricao,
    decimal Valor,
    RecurrenceFrequency Frequencia,
    DateOnly Inicio,
    Guid? Id = null,
    int Intervalo = 1,
    int? DiaDoMes = null,
    bool UltimoDiaDoMes = false,
    DueDateAdjustment AjusteDeVencimento = DueDateAdjustment.KeepDay,
    DateOnly? Fim = null,
    int? Ocorrencias = null,
    Guid? FornecedorId = null,
    string? Favorecido = null,
    string? Observacao = null,
    PayableOrigin Origem = PayableOrigin.Recurrence,
    /// <summary>
    /// Idempotência quando a regra nasce de um fato do sistema (<c>payroll|{usuarioId}</c>).
    /// Com a chave já usada, <c>CriarAsync</c> devolve a regra existente em vez de criar outra.
    /// </summary>
    string? ChaveDeOrigem = null,
    Guid? AtorId = null,
    uint? RowVersion = null);
