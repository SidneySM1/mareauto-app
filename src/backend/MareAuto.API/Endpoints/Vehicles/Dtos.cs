using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Vehicles;

namespace MareAuto.API.Endpoints.Vehicles;

// DTOs do módulo `veiculos` (API §5). Request em camelCase e nomes em pt-BR, como o contrato.

/// <summary>Objeto resumido de API §0 — o mesmo que OS, Radar e Agenda embutem.</summary>
public sealed record VeiculoResumo(
    Guid Id,
    string? Placa,
    string? PlacaFormatada,
    PlateFormat FormatoPlaca,
    string Marca,
    string Modelo,
    string Familia,
    int? AnoModelo,
    string? Cor,
    int? KmAtual,
    string? ImagemUrl,
    string? LogoUrl,
    VehicleCategory Categoria)
{
    /// <summary>
    /// Monta o resumo com as URLs de imagem apontando SEMPRE para rotas do próprio backend
    /// (CONTEXTO §4.6): a prévia pela rota anônima que o <c>&lt;img src&gt;</c> consome e o logo pela
    /// rota da marca, que nunca devolve 404.
    /// </summary>
    public static VeiculoResumo De(Vehicle v, string? fotoDoCarro) => new(
        v.Id,
        v.Plate,
        v.Plate is null ? null : v.PlacaFormatada,
        v.PlateFormat,
        v.Brand,
        v.Model,
        v.ModelFamily,
        v.ModelYear,
        v.Color,
        v.CurrentMileage,
        // Precedência de VEI-09: a foto real (trocada à mão ou da última entrada, já
        // ASSINADA por quem chamou) > prévia do modelo.
        fotoDoCarro ?? Rotas.Previa(v.Brand, v.ModelFamily, v.ModelYear),
        Rotas.Logo(v.Brand),
        v.Category);
}

/// <summary>Cliente resumido (API §0). O módulo <c>clientes</c> é o dono do dado; aqui só o espelho.</summary>
public sealed record ClienteResumo(
    Guid Id,
    string Nome,
    string? Telefone,
    string? TelefoneMascarado,
    bool TemWhatsApp,
    string Tipo);

public sealed record OsAbertaResumo(Guid Id, int Numero, string Status, string StatusRotulo, DateTime? Prazo);

/// <summary>
/// Uma mídia DESTE carro (VEI-09): foto de entrada ou vídeo de qualquer etapa. A URL é do próprio
/// backend e vai sem token: quem lê a lista ou a ficha está logado, e o download autoriza pelo
/// tenant da chave.
///
/// <para>
/// O nome continua <c>FotoDoCarro</c> porque é o nome do contrato que a tela já consome, e
/// renomear um DTO público para ganhar uma palavra custaria mais do que vale. O que diz a natureza
/// é o <see cref="Tipo"/>.
/// </para>
/// </summary>
/// <param name="Tipo"><c>"Photo"</c> ou <c>"Video"</c>: é por aqui que a tela escolhe entre
/// <c>&lt;img&gt;</c> e <c>&lt;video&gt;</c>.</param>
/// <param name="Etapa">Etapa da OS em que a mídia nasceu, para a legenda ("da entrada", "do
/// serviço", "da entrega").</param>
public sealed record FotoDoCarro(
    Guid Id,
    string Url,
    string? Angulo,
    string? AnguloRotulo,
    int? OsNumero,
    DateTime TiradaEm,
    string Tipo = "Photo",
    string? Etapa = null);

/// <summary>Linha da lista de veículos (TELAS §3.15).</summary>
public sealed record VeiculoDaLista(
    VeiculoResumo Veiculo,
    ClienteResumo? Cliente,
    DateTime? UltimaVisita,
    VehicleStatus Status,
    bool RadarExcluido,
    DateTime? KmAtualizadoEm,
    /// <summary>
    /// A foto REAL deste carro, ou <c>null</c> quando só existe a do modelo. Separada de
    /// <c>Veiculo.ImagemUrl</c> (que já cai na prévia do modelo) porque a lista precisa saber a
    /// diferença: com foto mostra a foto, sem foto mostra a SILHUETA — e não um exemplar genérico
    /// da Wikipedia no lugar do carro do cliente.
    /// </summary>
    string? FotoUrl,
    /// <summary>
    /// As outras fotos da MESMA entrada que deu a foto do carro — é o que o popover da lista mostra.
    /// Vazia quando o carro nunca entrou com foto, ou quando a imagem foi trocada à mão (aí a
    /// oficina escolheu uma imagem só, e a galeria inteira continua na ficha).
    /// </summary>
    IReadOnlyList<FotoDoCarro> Fotos);

/// <summary>Ficha completa (TELAS §3.17). O plano preventivo é do módulo <c>manutencao</c>.</summary>
public sealed record VeiculoFicha(
    VeiculoResumo Veiculo,
    ClienteResumo? Cliente,
    DadosTecnicos Tecnicos,
    FipeNoVeiculo? Fipe,
    IReadOnlyList<KmDoHistorico> Km,
    decimal? MediaDiariaKm,
    OsAbertaResumo? OsAberta,
    DateTime? UltimaVisita,
    string? Observacoes,
    bool RadarExcluido,
    string? RadarExcluidoMotivo,
    VehicleStatus Status,
    bool ImagemPropria,
    string LogoUrl,
    PreviaDoModelo? Previa,
    /// <summary>A foto REAL deste carro, ou <c>null</c> quando só existe a do modelo (VEI-09).</summary>
    string? FotoUrl,
    /// <summary>Fotos de entrada do carro, da mais nova para a mais velha (VEI-09).</summary>
    IReadOnlyList<FotoDoCarro> Fotos);

public sealed record DadosTecnicos(
    string? Chassi,
    string? Renavam,
    VehicleCategory Categoria,
    string? Versao,
    int? AnoModelo,
    int? AnoFabricacao,
    FuelType Combustivel,
    Transmission? Cambio,
    string? Motor,
    bool? TemCorreiaDentada,
    int KmAtual);

public sealed record FipeNoVeiculo(string? Codigo, decimal? Valor, string? MesReferencia, string? MarcaCodigo, string? ModeloCodigo, string? AnoCodigo);

public sealed record KmDoHistorico(
    Guid Id,
    int Km,
    DateTime Em,
    MileageSource Origem,
    string OrigemRotulo,
    bool Correcao,
    string? MotivoCorrecao,
    Guid? OsId);

/// <summary>Resposta de <c>GET /api/vehicles/preview</c> (API §5): nunca traz URL da Wikimedia.</summary>
public sealed record PreviaDoModelo(string ImagemUrl, string Source, string? Title);

// ───────────────────────── Requests ─────────────────────────

public sealed record FipeNoRequest(string? Codigo, decimal? Valor, string? MesReferencia, string? MarcaCodigo, string? ModeloCodigo, string? AnoCodigo);

public sealed record CriarVeiculoRequest(
    Guid ClienteId,
    VehicleCategory Categoria,
    string Marca,
    string Modelo,
    string? Placa = null,
    string? Familia = null,
    int? AnoModelo = null,
    int? AnoFabricacao = null,
    string? Cor = null,
    FuelType? Combustivel = null,
    Transmission? Cambio = null,
    string? Motor = null,
    int? KmAtual = null,
    bool? TemCorreiaDentada = null,
    string? Chassi = null,
    string? Renavam = null,
    string? Versao = null,
    string? Observacoes = null,
    FipeNoRequest? Fipe = null);

public sealed record AtualizarVeiculoRequest(
    Guid? ClienteId,
    VehicleCategory? Categoria,
    string? Marca,
    string? Modelo,
    string? Placa,
    string? Familia,
    int? AnoModelo,
    int? AnoFabricacao,
    string? Cor,
    FuelType? Combustivel,
    Transmission? Cambio,
    string? Motor,
    bool? TemCorreiaDentada,
    string? Chassi,
    string? Renavam,
    string? Versao,
    string? Observacoes,
    FipeNoRequest? Fipe);

public sealed record StatusVeiculoRequest(VehicleStatus Status, string? Motivo);

public sealed record RadarVeiculoRequest(bool Excluido, string? Motivo);

public sealed record RegistrarKmRequest(int Km, MileageSource? Origem, bool? Correcao, string? MotivoCorrecao, Guid? OsId);

public sealed record RegistrarKmResponse(int KmAtual, decimal? MediaDiaria, string? Aviso, KmDoHistorico? Registro);

public sealed record AtualizarFipeResponse(decimal? Valor, string? MesReferencia, decimal? Anterior);

/// <summary>Resposta de <c>GET /api/vehicles/lookup/{placa}</c> (API §5).</summary>
public sealed record LookupResponse(
    string Plate,
    string? Brand,
    string? Model,
    string? ModelFamily,
    string? Version,
    int? ModelYear,
    int? ManufactureYear,
    string? Color,
    FuelType? Fuel,
    string? Chassis,
    string? Renavam,
    string? City,
    string? State,
    string? FipeCode,
    string? FipeModelName,
    decimal? FipePrice,
    string? FipeReferenceMonth,
    string Source,
    LookupConfidence Confidence,
    DateTime FetchedAt,
    bool FromCache)
{
    public static LookupResponse De(VehicleLookupResult r, bool doCache) => new(
        r.Plate, r.Brand, r.Model, r.ModelFamily, r.Version, r.ModelYear, r.ManufactureYear, r.Color, r.Fuel,
        r.Chassis, r.Renavam, r.City, r.State, r.FipeCode, r.FipeModelName, r.FipePrice, r.FipeReferenceMonth,
        r.Source, r.Confidence, r.FetchedAt, doCache);
}

/// <summary>Item de Select da cascata FIPE (front espera <c>{id, label}</c> — CONTEXTO §5.2).</summary>
public sealed record ItemFipe(string Id, string Label, string? Familia = null, string? LogoUrl = null);

/// <summary>Veículo FIPE normalizado (API §5).</summary>
public sealed record FipeVeiculoResponse(
    string BrandCode,
    string BrandName,
    string ModelCode,
    string ModelName,
    string ModelFamily,
    string YearCode,
    int? ModelYear,
    FuelType? Fuel,
    string? FuelAcronym,
    decimal? Price,
    string? CodeFipe,
    string? ReferenceMonth,
    string? ImagemUrl,
    string? LogoUrl)
{
    public static FipeVeiculoResponse De(FipeVehicle v) => new(
        v.BrandCode, v.BrandName, v.ModelCode, v.ModelName, v.ModelFamily, v.YearCode, v.ModelYear, v.Fuel,
        v.FuelAcronym, v.Price, v.CodeFipe, v.ReferenceMonth,
        Rotas.Previa(v.BrandName, v.ModelFamily, v.ModelYear), Rotas.Logo(v.BrandName));
}

// ───────────────────────── Integrações (API §16, dono: veiculos) ─────────────────────────

public sealed record TestarPlacaRequest(string Placa);

public sealed record TestarPlacaResponse(LookupResponse? Resultado, string Provedor, string? Erro, string Raw);

public sealed record FipeStatusResponse(string Fonte, string? MesReferencia, CacheFipe Cache, string Reserva);

public sealed record CacheFipe(int Itens, int IdadeMin);

public sealed record TestarImagensRequest(string Marca, string Modelo, int? Ano);

public sealed record TestarImagensResponse(string? ImagemUrl, string LogoUrl, IReadOnlyList<string> Fontes);

public sealed record LimparCacheResponse(int Removidos);

/// <summary>
/// Montagem das URLs que o front usa em <c>&lt;img src&gt;</c>. Fica aqui (e não no front) para a regra
/// "só rota do próprio backend" ter um lugar só.
/// </summary>
public static class Rotas
{
    public const string Base = "/api/vehicles";

    /// <summary>
    /// <c>/api/vehicles/preview/imagem?brand=&amp;model=&amp;year=</c> — anônima e cacheada 30 dias;
    /// <c>model</c> é a FAMÍLIA, nunca o nome FIPE completo.
    /// </summary>
    public static string? Previa(string? marca, string? familia, int? ano)
    {
        if (string.IsNullOrWhiteSpace(marca) || string.IsNullOrWhiteSpace(familia)) return null;
        var q = $"?brand={Uri.EscapeDataString(marca)}&model={Uri.EscapeDataString(familia)}";
        if (ano is not null) q += $"&year={ano}";
        return $"{Base}/preview/imagem{q}";
    }

    /// <summary><c>/api/vehicles/brands/{brand}/logo</c> — anônima, nunca 404.</summary>
    public static string Logo(string? marca) =>
        $"{Base}/brands/{Uri.EscapeDataString(string.IsNullOrWhiteSpace(marca) ? "Marca" : marca)}/logo";
}

/// <summary>Conversões entidade → DTO usadas por mais de um endpoint.</summary>
public static class Mapeamentos
{
    public static ClienteResumo? Cliente(LeitoresDeOutrosModulos.ClienteBasico? c, bool telefoneCompleto) =>
        c is null ? null : new ClienteResumo(
            c.Id,
            c.Nome,
            telefoneCompleto ? c.Telefone : null,
            Mascarar(c.Telefone),
            c.TemWhatsApp,
            c.Tipo);

    /// <summary>"5585999990000" → "(85) 9****-0000" (API §0).</summary>
    public static string? Mascarar(string? telefone)
    {
        if (string.IsNullOrWhiteSpace(telefone)) return null;
        var d = new string(telefone.Where(char.IsAsciiDigit).ToArray());
        if (d.Length < 10) return telefone;
        var nacional = d.StartsWith("55", StringComparison.Ordinal) && d.Length > 10 ? d[2..] : d;
        if (nacional.Length < 10) return telefone;
        var ddd = nacional[..2];
        var corpo = nacional[2..];
        var primeiro = corpo[0];
        var ultimos = corpo[^4..];
        return $"({ddd}) {primeiro}****-{ultimos}";
    }

    public static KmDoHistorico Km(VehicleMileageLog l) => new(
        l.Id, l.Mileage, l.RecordedAt, l.Source, Common.Rotulos.OrigemDoKm(l.Source), l.IsCorrection, l.CorrectionReason, l.ServiceOrderId);

    /// <summary>Normaliza a placa aceitando os dois formatos, estrangeira (texto livre) e ausência.</summary>
    public static (string? Placa, PlateFormat Formato, string? Erro) LerPlaca(string? entrada)
    {
        if (string.IsNullOrWhiteSpace(entrada)) return (null, PlateFormat.None, null);

        var normalizada = Placa.Normalizar(entrada);
        if (normalizada is not null) return (normalizada, Placa.Formato(normalizada), null);

        // Não casou com AAA9999 nem AAA9A99: aceita como estrangeira se couber em 10 posições (RN-03).
        var livre = new string(entrada.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        if (livre.Length is > 0 and <= 10) return (livre, PlateFormat.Foreign, null);

        return (null, PlateFormat.None, "Placa inválida. Use AAA-9999 ou AAA9A99.");
    }
}
