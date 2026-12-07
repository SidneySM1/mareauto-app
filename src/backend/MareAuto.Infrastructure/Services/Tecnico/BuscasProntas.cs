using System.Net;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Tecnico;

/// <summary>
/// As BUSCAS PRONTAS da biblioteca técnica: a partir do veículo que já está na tela, monta a URL de
/// uma busca que cai no lugar certo — manual, diagrama, vista explodida, vídeo do procedimento.
///
/// Por que isto existe em vez de um acervo de PDF (APIS-EXTERNAS-VERIFICADAS §8): manual de serviço,
/// diagrama elétrico e vista explodida são conteúdo licenciado (Autodata, Alldata, Mitchell1,
/// HaynesPro, TecDoc, catálogo da montadora). Hospedar é violação de direito autoral, e o risco cai
/// na oficina. **Link não hospeda nada**: a oficina vai ao lugar certo, que é exatamente o que o
/// mecânico já faz hoje — só que digitando a busca errada no celular, com a mão suja.
///
/// E é por isso que a busca de IMAGENS é a primeira da lista: diagrama é imagem. Procurar
/// "diagrama elétrico CG 160" na aba de imagens é como diagrama se acha na vida real; devolver uma
/// lista de páginas web seria piorar o que a pessoa já sabia fazer.
///
/// O termo é montado com o que o sistema JÁ SABE do veículo (marca, família, ano) mais o sistema do
/// carro que a pessoa escolheu na tela. É aí que esta feature ganha da busca à mão: ninguém digita
/// "Honda CG 160 Fan 2018" com a chave de roda na outra mão.
/// </summary>
public static class BuscasProntas
{
    /// <summary>
    /// Buscador. Os três foram conferidos em 07/12/2026 (APIS-EXTERNAS-VERIFICADAS §8): DuckDuckGo
    /// e Bing respondem 200 direto; o Google responde 302 para um `curl` sem navegador (redirect de
    /// consentimento/região) e abre normal no navegador de verdade. Padrão é DuckDuckGo por não
    /// exigir aceite de cookie no meio do caminho — num celular de oficina isso é um toque a menos.
    /// </summary>
    public enum Buscador
    {
        DuckDuckGo,
        Google,
        Bing,
    }

    /// <summary>O que a pessoa está procurando. A ordem é a ordem em que aparece na tela.</summary>
    public enum TipoDeBusca
    {
        /// <summary>Diagrama: vai para a aba de IMAGENS. Diagrama é imagem.</summary>
        Diagrama,

        /// <summary>Vista explodida de peça (catálogo), também em imagens.</summary>
        VistaExplodida,

        /// <summary>Manual de serviço / manual do proprietário: busca normal, na web.</summary>
        Manual,

        /// <summary>Tabela de torque: busca normal.</summary>
        Torque,

        /// <summary>Vídeo do procedimento. YouTube direto — é onde a oficina já procura.</summary>
        Video,
    }

    /// <summary>
    /// Sistema do veículo, para estreitar a busca. Lista curta de propósito: cobre o que aparece na
    /// oficina e caberia num celular. "Outro" deixa a pessoa digitar.
    /// </summary>
    public static readonly string[] Sistemas =
    [
        "elétrica",
        "injeção eletrônica",
        "motor",
        "freios",
        "suspensão",
        "direção",
        "transmissão",
        "embreagem",
        "arrefecimento",
        "ar-condicionado",
        "escapamento",
        "chassi",
    ];

    /// <summary>Dados do veículo que entram no termo. Tudo opcional: busca com menos termo é melhor que busca nenhuma.</summary>
    public readonly record struct Veiculo(string? Marca, string? Familia, string? Modelo, int? Ano, VehicleCategory? Categoria);

    /// <summary>Uma busca pronta para a tela: rótulo, o termo que vai ser procurado e a URL.</summary>
    public sealed record Busca(TipoDeBusca Tipo, string Rotulo, string Termo, string Url);

    /// <summary>
    /// Monta as buscas para um veículo. <paramref name="sistema"/> vem da escolha da pessoa
    /// (um de <see cref="Sistemas"/> ou texto livre) e pode ser nulo.
    /// </summary>
    public static IReadOnlyList<Busca> Para(Veiculo veiculo, string? sistema = null, Buscador buscador = Buscador.DuckDuckGo)
    {
        var alvo = Alvo(veiculo);

        // Sem NADA do veículo não há busca pronta: oferecer "diagrama elétrico" sem dizer de quê
        // mandaria a pessoa para uma página de lixo e queimaria a confiança na feature.
        if (alvo.Length == 0) return [];

        var comSistema = string.IsNullOrWhiteSpace(sistema) ? null : sistema.Trim();
        var moto = veiculo.Categoria == VehicleCategory.Motorcycle;

        // "esquema elétrico" junto de "diagrama" porque no Brasil as duas palavras são usadas, e
        // quem fez a apostila do diagrama pode ter escrito só uma delas.
        var diagrama = comSistema is null
            ? $"diagrama esquema elétrico {alvo}"
            : $"diagrama {comSistema} {alvo}";

        var manual = moto
            ? $"manual de serviço {alvo}"
            : $"manual de serviço reparo {alvo}";

        var explodida = $"catálogo de peças vista explodida {alvo}";

        var torque = comSistema is null
            ? $"tabela de torque {alvo}"
            : $"torque {comSistema} {alvo}";

        var video = comSistema is null
            ? $"como fazer manutenção {alvo}"
            : $"como trocar {comSistema} {alvo}";

        return
        [
            new Busca(TipoDeBusca.Diagrama, comSistema is null ? "Diagrama elétrico" : $"Diagrama de {comSistema}", diagrama, Imagens(diagrama, buscador)),
            new Busca(TipoDeBusca.VistaExplodida, "Vista explodida (peças)", explodida, Imagens(explodida, buscador)),
            new Busca(TipoDeBusca.Manual, "Manual de serviço", manual, Web(manual, buscador)),
            new Busca(TipoDeBusca.Torque, "Tabela de torque", torque, Web(torque, buscador)),
            new Busca(TipoDeBusca.Video, "Vídeo do procedimento", video, YouTube(video)),
        ];
    }

    /// <summary>
    /// O veículo em palavras, na ordem que a pessoa diria: "Honda CG 160 Fan 2018".
    /// <c>Familia</c> ("CG 160") vem antes de <c>Modelo</c> ("CG 160 FAN 160 ESDi") porque a versão
    /// completa da FIPE é cheia de sufixo que só atrapalha a busca; o modelo entra quando não há
    /// família.
    /// </summary>
    private static string Alvo(Veiculo v)
    {
        var partes = new List<string>(3);

        if (!string.IsNullOrWhiteSpace(v.Marca)) partes.Add(v.Marca.Trim());

        var corpo = !string.IsNullOrWhiteSpace(v.Familia) ? v.Familia : v.Modelo;
        if (!string.IsNullOrWhiteSpace(corpo)) partes.Add(corpo.Trim());

        if (v.Ano is > 1900 and < 2200) partes.Add(v.Ano.Value.ToString());

        return string.Join(" ", partes);
    }

    private static string Web(string termo, Buscador buscador) => buscador switch
    {
        Buscador.Google => $"https://www.google.com/search?q={Encode(termo)}",
        Buscador.Bing => $"https://www.bing.com/search?q={Encode(termo)}",
        _ => $"https://duckduckgo.com/?q={Encode(termo)}",
    };

    /// <summary>
    /// A aba de IMAGENS de cada buscador. Os parâmetros são diferentes em cada um e é isto que faz a
    /// busca de diagrama cair em imagem em vez de numa lista de links: Google usa `udm=2`,
    /// DuckDuckGo usa `iax/ia=images`, Bing tem caminho próprio (`/images/search`).
    /// </summary>
    private static string Imagens(string termo, Buscador buscador) => buscador switch
    {
        Buscador.Google => $"https://www.google.com/search?q={Encode(termo)}&udm=2",
        Buscador.Bing => $"https://www.bing.com/images/search?q={Encode(termo)}",
        _ => $"https://duckduckgo.com/?q={Encode(termo)}&iax=images&ia=images",
    };

    private static string YouTube(string termo) => $"https://www.youtube.com/results?search_query={Encode(termo)}";

    private static string Encode(string termo) => WebUtility.UrlEncode(termo.Trim());
}
