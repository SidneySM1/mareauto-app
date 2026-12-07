namespace MareAuto.Infrastructure.Services.Niveis;

/// <summary>
/// Implementação NEUTRA de <see cref="ITierReader"/> (NIVEIS §4: "com implementação padrão neutra,
/// para que tudo continue funcionando com o módulo desligado").
///
/// Registrada com <c>TryAddScoped</c> na fundação, para o <see cref="TierReader"/> real vencer
/// quando o módulo <c>niveis</c> estiver no ar sem ninguém precisar remover nada. É o mesmo padrão de
/// <c>AgendaServiceOrderPortIndisponivel</c>.
///
/// <b>Por que neutra e não lançando exceção</b>: aqui não existe mutação nenhuma — nível é leitura.
/// Quem consome (orçamento, agenda, radar, garantia, busca) pergunta "este cliente tem selo?" e
/// "quanto de desconto o nível sugere?", e a resposta honesta com o módulo desligado é "nenhum". Uma
/// exceção faria a lista de OS do pátio quebrar numa oficina que nunca ligou o módulo — e o módulo
/// nasce desligado, então esse é o caso COMUM.
///
/// Sem estado e sem <c>AppDbContext</c>: dá para registrar como singleton se alguém preferir.
/// </summary>
public sealed class TierReaderNeutro : ITierReader
{
    public Task<bool> LigadoAsync(Guid tenantId, CancellationToken ct) => Task.FromResult(false);

    public Task<SeloDoCliente?> SeloAsync(Guid tenantId, Guid clienteId, CancellationToken ct) =>
        Task.FromResult<SeloDoCliente?>(null);

    public Task<IReadOnlyDictionary<Guid, SeloDoCliente>> SelosAsync(
        Guid tenantId, IReadOnlyCollection<Guid> clienteIds, CancellationToken ct) =>
        Task.FromResult<IReadOnlyDictionary<Guid, SeloDoCliente>>(new Dictionary<Guid, SeloDoCliente>());

    public Task<BeneficiosEfetivos> BeneficiosAsync(Guid tenantId, Guid clienteId, CancellationToken ct) =>
        Task.FromResult(BeneficiosEfetivos.Nenhum);
}
