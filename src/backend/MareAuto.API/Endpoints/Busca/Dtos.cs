using MareAuto.API.Endpoints.Os;

namespace MareAuto.API.Endpoints.Busca;

// Os três objetos resumidos de API §0 (ClienteResumo, VeiculoResumo, OsResumo) são REAPROVEITADOS do
// módulo `os` (`Endpoints/Os/Dtos.cs` + `OsMapas`), não recriados aqui. O motivo é o front: a paleta
// mostra resultado de OS, veículo e cliente lado a lado, e `src/lib/api/types.ts` já tipa esses três
// objetos uma única vez. Uma cópia local com um campo de diferença viraria dois contratos para a
// mesma coisa — e `busca` depende de `os` por PLANO §3.22, então não há import indevido.

/// <summary>
/// Ação oferecida no topo da paleta (API §22). Hoje só <c>nova_entrada</c>: placa válida que a oficina
/// ainda não conhece. É o atalho que mais poupa tempo na recepção — digitar a placa do carro que
/// acabou de chegar e já abrir o wizard com ela preenchida.
/// </summary>
/// <param name="Tipo">Chave estável da ação (<c>nova_entrada</c>).</param>
/// <param name="Placa">Placa normalizada, como vai no link (<c>ABC1D23</c>).</param>
/// <param name="PlacaFormatada">Placa para ler (<c>ABC-1D23</c>).</param>
/// <param name="Rotulo">Texto pronto em pt-BR ("Nova entrada com a placa ABC-1D23").</param>
public sealed record AcaoDaBusca(string Tipo, string? Placa, string? PlacaFormatada, string Rotulo);

/// <summary>Veículo achado: resumo de API §0 + dono e última visita (mesma forma de <c>VeiculoDaLista</c>).</summary>
public sealed record VeiculoDaBusca(VeiculoResumo Veiculo, ClienteResumo? Cliente, DateTime? UltimaVisita);

/// <summary>Cliente achado: resumo de API §0 + quantos veículos ativos tem.</summary>
public sealed record ClienteDaBusca(ClienteResumo Cliente, int Veiculos);

/// <summary>
/// Resposta de <c>GET /api/busca?q=</c> (API §22). <c>TipoDetectado</c> é o que o texto parece ser
/// (<c>placa|telefone|numero|texto</c>) e serve para a tela decidir qual grupo mostra primeiro; os
/// três grupos vêm sempre, no máximo 5 cada.
/// </summary>
/// <param name="Q">Termo normalizado que foi efetivamente buscado (ecoado para a tela conferir).</param>
/// <param name="TipoDetectado">Chave de API §22: <c>placa</c>, <c>telefone</c>, <c>numero</c> ou <c>texto</c>.</param>
/// <param name="Acoes">Atalhos sugeridos (hoje, "Nova entrada com a placa X").</param>
/// <param name="Os">Ordens de serviço achadas (≤ 5).</param>
/// <param name="Veiculos">Veículos achados (≤ 5).</param>
/// <param name="Clientes">Clientes achados (≤ 5).</param>
public sealed record BuscaResposta(
    string Q,
    string TipoDetectado,
    IReadOnlyList<AcaoDaBusca> Acoes,
    IReadOnlyList<OsResumo> Os,
    IReadOnlyList<VeiculoDaBusca> Veiculos,
    IReadOnlyList<ClienteDaBusca> Clientes);
