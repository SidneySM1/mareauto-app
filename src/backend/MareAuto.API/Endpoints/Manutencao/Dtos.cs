namespace MareAuto.API.Endpoints.Manutencao;

/// <summary>Tipo de manutenção na lista de Configurações › Manutenção (API §11).</summary>
public sealed record TipoResponse(
    Guid Id,
    string Codigo,
    string Nome,
    int? IntervaloKm,
    int? IntervaloMeses,
    string Criticidade,
    string CriticidadeRotulo,
    string[]? Combustiveis,
    bool ExigeCorreiaDentada,
    bool Padrao,
    bool Ativo,
    int Ordem);

/// <summary><c>PUT /api/manutencao/tipos/{id}</c>: a oficina ajusta intervalo, nome e ativo.</summary>
public sealed record AtualizarTipoRequest(
    string? Nome,
    int? IntervaloKm,
    int? IntervaloMeses,
    bool? Ativo);

/// <summary>Resposta de <c>POST /api/manutencao/tipos/restaurar-padrao</c>.</summary>
public sealed record RestaurarPadraoResponse(int Criados, int Total);

/// <summary>Um item do plano do veículo (API §11) — a linha da tabela "Plano preventivo".</summary>
public sealed record ItemDoPlanoResponse(
    Guid Id,
    Guid TipoId,
    string Tipo,
    string Nome,
    string Criticidade,
    string CriticidadeRotulo,
    int? IntervaloKm,
    int? IntervaloMeses,
    bool IntervaloSobrescrito,
    DateOnly? UltimaEm,
    int? UltimaKm,
    string UltimaOrigem,
    string UltimaOrigemRotulo,
    int? ProximoKm,
    DateOnly? ProximoEm,
    string Status,
    string StatusRotulo,
    int? FaltamKm,
    int? FaltamDias,
    DateOnly? AdiadoAte,
    string? Observacao);

/// <summary><c>GET /api/manutencao/veiculos/{id}/plano</c>: itens + a projeção de km que decidiu o status.</summary>
public sealed record PlanoResponse(
    Guid VeiculoId,
    int KmProjetado,
    decimal MediaDiariaKm,
    bool MediaEstimada,
    int KmBase,
    DateOnly? KmBaseEm,
    DateOnly CalculadoEm,
    IReadOnlyList<ItemDoPlanoResponse> Itens);

/// <summary>
/// <c>PUT /api/manutencao/veiculos/{id}/plano/{tipoId}</c>: override de intervalo, adiamento e observação.
/// <c>HerdarDoTipo=true</c> limpa o override e volta a herdar os intervalos do <c>MaintenanceType</c>.
/// </summary>
public sealed record AjustarPlanoRequest(
    int? IntervaloKm,
    int? IntervaloMeses,
    DateOnly? AdiarAte,
    string? Observacao,
    bool? HerdarDoTipo);

/// <summary>Registro do histórico (<c>GET /api/manutencao/veiculos/{id}/historico</c>).</summary>
public sealed record RegistroResponse(
    Guid Id,
    Guid TipoId,
    string Tipo,
    string Nome,
    DateOnly RealizadoEm,
    int? Km,
    string Origem,
    string OrigemRotulo,
    Guid? OsId,
    string? Descricao,
    string? RealizadoPor,
    string? Observacao);

/// <summary><c>POST /api/manutencao/veiculos/{id}/registros</c>: "fiz em outra oficina" (<c>Source=Declared</c>).</summary>
public sealed record NovoRegistroRequest(
    Guid? TipoId,
    IReadOnlyList<Guid>? TipoIds,
    DateOnly? Data,
    int? Km,
    string? RealizadoPor,
    string? Observacao);

/// <summary>Resposta de <c>POST .../registros</c> e <c>POST .../recalcular</c>.</summary>
public sealed record RecalculoResponse(
    int RegistrosCriados,
    int ItensRecalculados,
    int KmProjetado,
    IReadOnlyList<ItemDoPlanoResponse> Itens);

/// <summary>Linha de <c>GET /api/manutencao/vencendo</c>: o que alimenta o Radar e a tela de lembretes.</summary>
public sealed record VencendoResponse(
    Guid PlanoId,
    Guid VeiculoId,
    string? Placa,
    string? Marca,
    string? Familia,
    int? AnoModelo,
    int KmAtual,
    Guid TipoId,
    string Tipo,
    string Nome,
    string Criticidade,
    string CriticidadeRotulo,
    int? ProximoKm,
    DateOnly? ProximoEm,
    string Status,
    string StatusRotulo,
    DateOnly? UltimaEm,
    int? UltimaKm);
