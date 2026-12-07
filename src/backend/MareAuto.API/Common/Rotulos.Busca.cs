using MareAuto.Infrastructure.Services.Search;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR da busca global, espelhados em <c>src/lib/labels/busca.ts</c>. Partial de
/// <c>Rotulos</c> — o arquivo base é da fundação.
///
/// Os nomes têm sufixo <c>DeBusca</c>/<c>DaBusca</c> porque <c>Rotulos</c> é um tipo só, partial
/// entre todos os módulos: <c>Acao</c>, <c>Status</c> e <c>Categoria</c> já estão tomados.
/// </summary>
public static partial class Rotulos
{
    /// <summary>
    /// O que o texto digitado parece ser — aparece como legenda do grupo em destaque ("Parece uma
    /// placa"). O valor que vai no JSON é a chave minúscula de API §22, não este texto.
    /// </summary>
    public static string TipoDetectadoDeBusca(TipoDetectado tipo) => tipo switch
    {
        TipoDetectado.Placa => "Parece uma placa",
        TipoDetectado.Telefone => "Parece um telefone",
        TipoDetectado.Numero => "Parece um número de OS",
        _ => "Busca por texto",
    };

    /// <summary>Título do grupo de resultados (TELAS §2).</summary>
    public static string GrupoDeBusca(string grupo) => grupo switch
    {
        "os" => "Ordens de serviço",
        "veiculos" => "Veículos",
        "clientes" => "Clientes",
        "acoes" => "Ações",
        _ => grupo,
    };

    /// <summary>
    /// Texto da ação sugerida. Com a placa formatada porque é assim que ela está na chapa do carro —
    /// quem confere lê <c>ABC-1D23</c>, não <c>ABC1D23</c>.
    /// </summary>
    public static string AcaoDaBusca(string tipo, string? placaFormatada) => tipo switch
    {
        "nova_entrada" when !string.IsNullOrWhiteSpace(placaFormatada) => $"Nova entrada com a placa {placaFormatada}",
        "nova_entrada" => "Nova entrada",
        _ => tipo,
    };
}
