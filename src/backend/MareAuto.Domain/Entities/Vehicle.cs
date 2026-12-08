using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Veículo do cliente (DOMINIO §2.4; VEI-01 a VEI-08). O cliente é de outro módulo: aqui só o
/// <see cref="CustomerId"/> (Guid solto, sem navegação, para os módulos compilarem isolados).
///
/// Aceita veículo SEM placa (zero km, <see cref="PlateFormat.None"/>) e placa estrangeira
/// (<see cref="PlateFormat.Foreign"/>, texto livre ≤ 10): o índice único de placa é PARCIAL
/// (só quando <see cref="Plate"/> não é nula e <see cref="Status"/> é <c>Active</c>), por isso
/// o cadastro nunca trava por falta de placa.
/// </summary>
public class Vehicle : TenantEntity
{
    /// <summary>Dono do veículo (<c>customers.id</c>, módulo <c>clientes</c>).</summary>
    public Guid CustomerId { get; set; }

    /// <summary>Normalizada (maiúscula, sem hífen) por <see cref="Placa"/>; nula quando não há placa.</summary>
    public string? Plate { get; set; }

    public PlateFormat PlateFormat { get; set; } = PlateFormat.None;

    /// <summary>Chassi completo, 17 posições sem I/O/Q (RN-04; decisão PLANO §6.27: guarda-se inteiro).</summary>
    public string? Vin { get; set; }

    /// <summary>11 dígitos com DV validado (RN-04).</summary>
    public string? Renavam { get; set; }

    public VehicleCategory Category { get; set; } = VehicleCategory.Car;

    /// <summary>Marca como vem da FIPE ou digitada ("Honda", "VW - VolksWagen" normalizado).</summary>
    public string Brand { get; set; } = string.Empty;

    /// <summary>Nome completo do modelo FIPE ("Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.") ou livre.</summary>
    public string Model { get; set; } = string.Empty;

    /// <summary>Nome curto derivado do modelo por RN-05 ("Civic"); editável pelo usuário (VEI-03).</summary>
    public string ModelFamily { get; set; } = string.Empty;

    /// <summary>Versão/acabamento quando separado do modelo.</summary>
    public string? Version { get; set; }

    public int? ModelYear { get; set; }
    public int? ManufactureYear { get; set; }
    public string? Color { get; set; }

    public FuelType FuelType { get; set; } = FuelType.Flex;
    public Transmission? Transmission { get; set; }
    public string? EngineInfo { get; set; }

    /// <summary>Nulo = desconhecido. Filtra os tipos de manutenção com <c>RequiresTimingBelt</c> (RN-30).</summary>
    public bool? HasTimingBelt { get; set; }

    public int CurrentMileage { get; set; }
    public DateTime? MileageUpdatedAt { get; set; }

    /// <summary>Média de km/dia recalculada por RN-06; nula enquanto não há dois registros válidos.</summary>
    public decimal? AverageDailyKm { get; set; }

    // Códigos da FIPE guardados para o botão "Atualizar FIPE" refazer a consulta (API §5).
    public string? FipeBrandCode { get; set; }
    public string? FipeModelCode { get; set; }
    public string? FipeYearCode { get; set; }
    public string? FipeCode { get; set; }
    public decimal? FipeValue { get; set; }
    public string? FipeReferenceMonth { get; set; }

    /// <summary>
    /// Rota do PRÓPRIO backend para a prévia (<c>/api/vehicles/preview/imagem?…</c>) ou a chave de um
    /// arquivo enviado pelo usuário. Nunca uma URL de CDN de terceiro (CONTEXTO §4.6).
    /// </summary>
    public string? PreviewImageUrl { get; set; }

    /// <summary>Usuário trocou a imagem: não sobrescrever com a da Wikipedia (VEI-08).</summary>
    public bool PreviewImageOverridden { get; set; }

    /// <summary>
    /// Foto do CARRO, não do modelo (VEI-09): a CHAVE no storage da melhor foto da entrada mais
    /// recente, escolhida por <c>FotoDoVeiculo</c> e recalculada a cada foto de check-in que entra
    /// ou sai. A troca manual de imagem também grava aqui.
    ///
    /// Existe separada de <see cref="PreviewImageUrl"/> porque as duas respondem perguntas
    /// diferentes. A prévia é "como é um Civic 2008" — serve para o carro que ainda não entrou
    /// nenhuma vez. Esta é "como está o Civic DESTE cliente", com a cor certa, a roda certa e o
    /// amassado que já estava lá. Quando as duas existem, esta ganha.
    ///
    /// É a CHAVE e não a URL de propósito: a URL que o storage devolve vem com <c>?t=</c> assinado
    /// de 1 hora. Guardada, ela envelhece — e para a equipe isso passa despercebido (o download
    /// autoriza por tenant quando o token não cola), mas na página pública do orçamento, onde não
    /// há sessão, viraria imagem quebrada. Com a chave, quem serve assina na hora.
    /// </summary>
    public string? PhotoStorageKey { get; set; }

    /// <summary>Qual anexo virou a foto. Guardado para saber, ao remover uma foto, se é ESTA.</summary>
    public Guid? PhotoAttachmentId { get; set; }

    /// <summary>Quando a foto foi tirada — é o "foto da entrada de 12/11" na legenda.</summary>
    public DateTime? PhotoTakenAt { get; set; }


    /// <summary><c>/api/vehicles/brands/{brand}/logo</c>.</summary>
    public string? BrandLogoUrl { get; set; }

    public VehicleStatus Status { get; set; } = VehicleStatus.Active;

    /// <summary>Veículo marcado para não gerar sugestões do Radar (VEI-07).</summary>
    public bool RadarExcluded { get; set; }
    public string? RadarExcludedReason { get; set; }

    public string? Notes { get; set; }

    /// <summary>
    /// Texto de busca sem acento (placa nos dois formatos, modelo, família, final do chassi, cor).
    /// Mantido por <see cref="AtualizarSearchText"/> a cada gravação — a coluna gerada + índice GIN
    /// trigram de DOMINIO §1 entram na migration do integrador.
    /// </summary>
    public string? SearchText { get; set; }

    /// <summary>Placa para exibição (<c>ABC-1D23</c>); vazio quando não há placa.</summary>
    public string PlacaFormatada => Plate is null
        ? string.Empty
        : PlateFormat is PlateFormat.Mercosul or PlateFormat.Old ? Placa.Formatar(Plate) : Plate;

    /// <summary>Rótulo curto do veículo: "Civic 2008 · ABC-1D23".</summary>
    public string Descricao
    {
        get
        {
            var nome = string.IsNullOrWhiteSpace(ModelFamily) ? Model : ModelFamily;
            var ano = ModelYear is null ? string.Empty : $" {ModelYear}";
            var placa = Plate is null ? string.Empty : $" · {PlacaFormatada}";
            return $"{Brand} {nome}{ano}{placa}".Trim();
        }
    }

    /// <summary>
    /// Recalcula <see cref="SearchText"/>. Inclui a placa nos dois padrões para achar o mesmo carro
    /// digitado em qualquer grafia (<c>Placa.ParaMercosul</c>/<c>ParaAntiga</c>).
    /// </summary>
    public void AtualizarSearchText()
    {
        var partes = new List<string?>
        {
            Plate,
            Plate is null ? null : Placa.ParaMercosul(Plate),
            Plate is null ? null : Placa.ParaAntiga(Plate),
            Brand,
            Model,
            ModelFamily,
            Version,
            Color,
            Vin,
            Vin is { Length: 17 } ? Vin[^6..] : null,
            ModelYear?.ToString(),
        };
        SearchText = NormalizarBusca(string.Join(' ', partes.Where(p => !string.IsNullOrWhiteSpace(p))));
    }

    /// <summary>Minúsculas sem acento e sem pontuação — mesma normalização usada nas consultas.</summary>
    public static string NormalizarBusca(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        var decomposto = texto.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(decomposto.Length);
        var espaco = false;
        foreach (var c in decomposto)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark) continue;
            if (char.IsAsciiLetterOrDigit(c)) { sb.Append(char.ToLowerInvariant(c)); espaco = false; }
            else if (!espaco && sb.Length > 0) { sb.Append(' '); espaco = true; }
        }
        return sb.ToString().TrimEnd();
    }
}
