using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Warranties;

/// <summary>Erro de negócio da garantia no formato que a API publica (<c>{error, code}</c> de API §0).</summary>
/// <param name="Code">Código snake_case de API §24.</param>
/// <param name="Mensagem">Texto em português dizendo o que fazer.</param>
public sealed record GarantiaErro(string Code, string Mensagem);

/// <summary>
/// Códigos de erro deste módulo. São os MESMOS de <c>MareAuto.API.Common.Erros.Codigos</c> (API §24);
/// existem aqui porque a Infrastructure não referencia a API.
/// </summary>
public static class CodigosDeGarantia
{
    public const string Validacao = "validacao";
    public const string NaoEncontrado = "nao_encontrado";
    public const string ConflitoEdicao = "conflito_edicao";
    public const string OperacaoInvalida = "operacao_invalida";
}

/// <summary>Garantia vencendo, com o que o template de <c>warranty.expiring</c> precisa (NOTIFICACOES §4).</summary>
/// <param name="Garantia">A garantia <c>Active</c>.</param>
/// <param name="Veiculo">Família do modelo ("Civic") — o que o cliente chama de "meu carro".</param>
/// <param name="Placa">Placa normalizada, para a tela.</param>
/// <param name="DiasParaVencer">Dias restantes (0 = vence hoje).</param>
public sealed record GarantiaAVencer(ServiceWarranty Garantia, string Veiculo, string? Placa, int DiasParaVencer);

/// <summary>Pedido de edição/anulação (<c>PUT /api/garantias/{id}</c> — API §12).</summary>
/// <param name="TenantId">Oficina.</param>
/// <param name="GarantiaId">Garantia.</param>
/// <param name="AteData">Novo fim do prazo; <c>null</c> mantém, <c>Limpar*</c> remove.</param>
/// <param name="AteKm">Novo km limite.</param>
/// <param name="Termos">Condições específicas do item.</param>
/// <param name="Status">Só <c>Void</c> é aceito aqui (anulação); os outros são do sistema.</param>
/// <param name="Motivo">Obrigatório quando <paramref name="Status"/> é <c>Void</c> (vira <c>VoidReason</c>).</param>
/// <param name="LimparAteData">Remove o limite de prazo (garantia só por km).</param>
/// <param name="LimparAteKm">Remove o limite de km (garantia só por prazo).</param>
/// <param name="RowVersion">O <c>xmin</c> que a tela leu (API §0); divergência → 409.</param>
/// <param name="AtorId">Usuário que edita.</param>
/// <param name="AtorNome">Nome para o ActivityLog.</param>
public sealed record PedidoDeEdicaoDeGarantia(
    Guid TenantId,
    Guid GarantiaId,
    DateOnly? AteData = null,
    int? AteKm = null,
    string? Termos = null,
    WarrantyStatus? Status = null,
    string? Motivo = null,
    bool LimparAteData = false,
    bool LimparAteKm = false,
    uint? RowVersion = null,
    Guid? AtorId = null,
    string? AtorNome = null);

/// <summary>
/// A PORTA DO MÓDULO <c>garantia</c> para os outros módulos (PLANO §3.11). Três consumidores:
/// <list type="bullet">
///   <item><c>os</c> — <see cref="GerarDaEntregaAsync"/> no fim de T26 (RN-27). O módulo <c>os</c> já
///   calcula a PREVISÃO das garantias (<c>DeliveryService.GarantiaPrevista</c>) para mostrar na
///   pré-conferência; quem GRAVA é este serviço;</item>
///   <item><c>lembretes</c> — <see cref="AVencerAsync"/> e <see cref="MarcarAvisoDeVencimentoAsync"/>
///   para o <c>WarrantyExpiringJob</c>, que é o dono do evento <c>warranty.expiring</c>
///   (NOTIFICACOES §7). Este módulo NÃO publica esse evento;</item>
///   <item><c>relatorios</c> — retrabalho por mecânico (garantias acionadas nas OS dele).</item>
/// </list>
///
/// TRANSAÇÃO: nenhum método aqui dá commit. Todos só mexem no <c>AppDbContext</c> e enfileiram
/// eventos com <c>AddEvent</c>; quem chama persiste com <c>IUnitOfWork.CommitAsync</c>, na MESMA
/// transação da mutação que os causou (NOTIFICACOES §7). É a mesma convenção de
/// <c>IServiceOrderService.AplicarEmAsync</c>, e é o que permite chamar
/// <see cref="GerarDaEntregaAsync"/> de dentro da entrega sem fechar a transação dela no meio.
/// </summary>
public interface IWarrantyService
{
    /// <summary>
    /// RN-27 / GAR-01 — gera (ou atualiza) a garantia de cada item APROVADO e <c>Done</c> de tipo
    /// <c>Labor</c>, <c>Part</c> ou <c>ThirdParty</c> da OS entregue:
    /// <c>EndsAt = DeliveredAt + (item → catálogo → DefaultWarrantyDays)</c> e
    /// <c>EndKm = MileageOut + (idem WarrantyKm)</c>.
    ///
    /// IDEMPOTENTE por <c>UX(TenantId, QuoteItemId)</c>: rodar duas vezes (reentrega de T28, retry do
    /// job, dois ticks juntos) atualiza em vez de duplicar, e NUNCA ressuscita uma garantia anulada
    /// (<c>Void</c>) nem desfaz uma acionada (<c>Claimed</c>).
    ///
    /// NÃO COMMITA. Chamador: <c>DeliveryService.ConcluirAsync</c> (quando o integrador ligar a
    /// chamada) e, como rede de segurança, o <c>WarrantyGenerationJob</c> deste módulo.
    /// </summary>
    Task<IReadOnlyList<ServiceWarranty>> GerarDaEntregaAsync(Guid tenantId, Guid osId,
        Guid? atorId, string? atorNome, CancellationToken ct);

    /// <summary>
    /// RN-28 / GAR-02 — liga as garantias da OS original à OS de RETORNO (<c>Origin=Warranty</c>,
    /// <c>WarrantyOfServiceOrderId</c>) e publica <c>warranty.claimed</c>. O <see cref="WarrantyStatus"/>
    /// só vai a <c>Claimed</c> quando esse retorno é ENTREGUE (efeito de T26): até lá a garantia
    /// continua vigente, porque o conserto ainda não aconteceu.
    ///
    /// Idempotente: garantia que já aponta para este retorno é ignorada (não republica o evento).
    /// <paramref name="garantiaIds"/> vazio aciona TODAS as garantias vigentes da OS original.
    /// NÃO COMMITA.
    /// </summary>
    Task<(IReadOnlyList<ServiceWarranty> Garantias, GarantiaErro? Erro)> RegistrarRetornoAsync(
        Guid tenantId, Guid osDeRetornoId, IReadOnlyCollection<Guid>? garantiaIds,
        Guid? atorId, string? atorNome, CancellationToken ct);

    /// <summary>
    /// Conclui o acionamento: garantias que apontam para uma OS de retorno JÁ ENTREGUE passam a
    /// <c>Claimed</c> (RN-28). O módulo <c>os</c> faz isso na própria T26 (<c>OsBridge</c>), mas por
    /// SQL que degrada em silêncio — este método é a rede de segurança e roda no job. NÃO COMMITA.
    /// </summary>
    Task<int> ConcluirAcionamentosAsync(Guid tenantId, CancellationToken ct);

    /// <summary>
    /// <c>PUT /api/garantias/{id}</c> (API §12): prazo, km, termos ou anulação com motivo obrigatório.
    /// Estender o prazo de uma garantia <c>Expired</c> a devolve para <c>Active</c> — é o sentido da
    /// edição. NÃO COMMITA.
    /// </summary>
    Task<(ServiceWarranty? Garantia, GarantiaErro? Erro)> AtualizarAsync(PedidoDeEdicaoDeGarantia pedido, CancellationToken ct);

    /// <summary>
    /// RN-27 — passa a <c>Expired</c> toda garantia <c>Active</c> que venceu por data ou por km
    /// (o que vier primeiro), usando o odômetro atual do veículo. Devolve quantas mudaram. NÃO COMMITA.
    /// </summary>
    Task<int> ExpirarVencidasAsync(Guid tenantId, DateOnly hoje, CancellationToken ct);

    /// <summary>
    /// Garantias vigentes que vencem em até <paramref name="dias"/> dias e ainda não foram avisadas
    /// (<c>ExpiringNotifiedAt</c> nulo), mais o veículo de cada uma. É o CÁLCULO do
    /// <c>warranty.expiring</c>; a publicação é do módulo <c>lembretes</c>.
    /// </summary>
    Task<IReadOnlyList<GarantiaAVencer>> AVencerAsync(Guid tenantId, int dias, CancellationToken ct);

    /// <summary>Marca <c>ExpiringNotifiedAt</c> (dedupe 1×/garantia de NOTIFICACOES §5). NÃO COMMITA.</summary>
    Task<int> MarcarAvisoDeVencimentoAsync(Guid tenantId, IReadOnlyCollection<Guid> garantiaIds, CancellationToken ct);

    /// <summary><c>rowVersion</c> da API §0; <c>null</c> fora do PostgreSQL (o token é a coluna <c>xmin</c>).</summary>
    uint? RowVersion(ServiceWarranty garantia);
}
