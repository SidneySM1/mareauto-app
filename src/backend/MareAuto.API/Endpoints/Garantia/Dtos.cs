using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Garantia;

/// <summary>Cliente na lista de garantias (telefone completo só com <c>clientes.telefone_completo</c>).</summary>
public sealed record ClienteDaGarantia(Guid Id, string Nome, string? Telefone, string TelefoneMascarado);

/// <summary>Veículo na lista de garantias — o que a recepção procura primeiro é a placa.</summary>
public sealed record VeiculoDaGarantia(
    Guid Id,
    string? Placa,
    string PlacaFormatada,
    PlateFormat FormatoPlaca,
    string Marca,
    string Modelo,
    string Familia,
    int? AnoModelo,
    int KmAtual);

/// <summary>Mecânico responsável pela OS que deu a garantia (é dele o retrabalho — API §22).</summary>
public sealed record MecanicoDaGarantia(Guid Id, string Nome);

/// <summary>
/// Uma garantia como as telas leem (TELAS §3.21 e a aba Garantias de §3.6). Os rótulos vêm prontos
/// de <c>Rotulos.Garantia</c> para o front não reimplementar a mesma frase.
/// </summary>
/// <param name="Id">Garantia.</param>
/// <param name="OsId">OS que executou o serviço.</param>
/// <param name="OsNumero">Número dela (<c>#1234</c>).</param>
/// <param name="Descricao">Item garantido.</param>
/// <param name="Status">`Active`, `Expired`, `Claimed`, `Void`.</param>
/// <param name="StatusRotulo">"Vigente", "Vencida", "Acionada", "Anulada".</param>
/// <param name="Inicio">Data da entrega.</param>
/// <param name="Ate">Fim do prazo; nulo em garantia só por km.</param>
/// <param name="InicioKm">Km na entrega.</param>
/// <param name="AteKm">Km limite; nulo em garantia só por prazo.</param>
/// <param name="ValidadeRotulo">"até 06/03/2027 ou 152.010 km".</param>
/// <param name="DiasParaVencer">Dias restantes (negativo quando passou); nulo sem prazo.</param>
/// <param name="VencimentoRotulo">"vence em 9 dias".</param>
/// <param name="Expirando">Vigente e vencendo dentro da janela de aviso (15 dias).</param>
/// <param name="Termos">Condições específicas do item.</param>
/// <param name="MotivoAnulacao">`VoidReason` (obrigatório ao anular).</param>
/// <param name="AcionadaEmOsId">OS de retorno em garantia, quando existe.</param>
/// <param name="AcionadaEmOsNumero">Número dela.</param>
/// <param name="RetornoEmAberto">Retorno aberto e ainda não entregue: o conserto está em andamento.</param>
/// <param name="PodeAcionar">Vigente e sem retorno em aberto — a tela só mostra o botão então.</param>
/// <param name="Cliente">Cliente.</param>
/// <param name="Veiculo">Veículo.</param>
/// <param name="Mecanico">Mecânico da OS original.</param>
/// <param name="RowVersion">`xmin` para o PUT (API §0); nulo fora do PostgreSQL.</param>
public sealed record GarantiaItem(
    Guid Id,
    Guid OsId,
    int OsNumero,
    string Descricao,
    WarrantyStatus Status,
    string StatusRotulo,
    DateOnly Inicio,
    DateOnly? Ate,
    int InicioKm,
    int? AteKm,
    string ValidadeRotulo,
    int? DiasParaVencer,
    string VencimentoRotulo,
    bool Expirando,
    string? Termos,
    string? MotivoAnulacao,
    Guid? AcionadaEmOsId,
    int? AcionadaEmOsNumero,
    bool RetornoEmAberto,
    bool PodeAcionar,
    ClienteDaGarantia? Cliente,
    VeiculoDaGarantia? Veiculo,
    MecanicoDaGarantia? Mecanico,
    uint? RowVersion);

/// <summary>Contadores das abas de TELAS §3.21 — do recorte INTEIRO, não da página.</summary>
public sealed record ContadoresDeGarantia(int Vigentes, int Expirando, int Acionadas, int Expiradas, int Anuladas);

/// <summary>Resposta de <c>GET /api/garantias</c>: página + contadores das abas.</summary>
public sealed record GarantiasResposta(
    IReadOnlyList<GarantiaItem> Items,
    int Total,
    int Page,
    int PageSize,
    ContadoresDeGarantia Contadores);

/// <summary>Resposta de <c>GET /api/garantias/veiculo/{veiculoId}</c> (API §12).</summary>
public sealed record GarantiasDoVeiculo(
    IReadOnlyList<GarantiaItem> Vigentes,
    IReadOnlyList<GarantiaItem> Expiradas,
    IReadOnlyList<GarantiaItem> Acionadas,
    IReadOnlyList<GarantiaItem> Anuladas);

/// <summary>
/// Resposta de <c>GET /api/garantias/os/{osId}</c> — a aba Garantias do detalhe da OS precisa das
/// duas listas: o que ESTA OS garantiu e o que o veículo tem de outras OS (é o que se aciona).
/// </summary>
/// <param name="DaOs">Garantias geradas por esta OS.</param>
/// <param name="DoVeiculo">Outras garantias vigentes do mesmo veículo.</param>
/// <param name="GarantiaDeOsId">OS original, quando esta OS é um retorno em garantia.</param>
/// <param name="GarantiaDeOsNumero">Número dela.</param>
/// <param name="Entregue">OS já entregue: antes disso a lista "DaOs" é previsão, não garantia.</param>
public sealed record GarantiasDaOs(
    IReadOnlyList<GarantiaItem> DaOs,
    IReadOnlyList<GarantiaItem> DoVeiculo,
    Guid? GarantiaDeOsId,
    int? GarantiaDeOsNumero,
    bool Entregue);

/// <summary>
/// <c>PUT /api/garantias/{id}</c> (API §12): <c>{ateData?, ateKm?, termos?}</c> ou
/// <c>{status:"Void", motivo}</c>.
/// </summary>
/// <param name="AteData">Novo fim do prazo (<c>2027-03-06</c>).</param>
/// <param name="AteKm">Novo km limite.</param>
/// <param name="Termos">Condições específicas.</param>
/// <param name="Status">Só <c>"Void"</c>.</param>
/// <param name="Motivo">Obrigatório com <c>status:"Void"</c>.</param>
/// <param name="LimparAteData">Remove o limite de prazo (garantia só por km).</param>
/// <param name="LimparAteKm">Remove o limite de km (garantia só por prazo).</param>
/// <param name="RowVersion">O que a tela leu (API §0).</param>
public sealed record EditarGarantiaRequest(
    DateOnly? AteData = null,
    int? AteKm = null,
    string? Termos = null,
    string? Status = null,
    string? Motivo = null,
    bool LimparAteData = false,
    bool LimparAteKm = false,
    uint? RowVersion = null);

/// <summary>
/// <c>POST /api/garantias/acionar</c>: registra que a OS de retorno (criada pelo wizard de Nova
/// entrada com <c>garantiaOsId</c>) está acionando estas garantias, e publica <c>warranty.claimed</c>.
/// </summary>
/// <param name="OsDeRetornoId">OS <c>Origin=Warranty</c> recém-criada.</param>
/// <param name="GarantiaIds">Garantias acionadas; vazio aciona todas as vigentes da OS original.</param>
public sealed record AcionarGarantiaRequest(Guid OsDeRetornoId, IReadOnlyList<Guid>? GarantiaIds = null);

/// <summary>Resposta do acionamento.</summary>
public sealed record AcionamentoRegistrado(IReadOnlyList<GarantiaItem> Garantias, Guid OsDeRetornoId, int OsDeRetornoNumero);
