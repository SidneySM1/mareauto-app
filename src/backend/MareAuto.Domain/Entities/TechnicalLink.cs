using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Um link do acervo técnico da oficina (API §26; APIS-EXTERNAS-VERIFICADAS §8): o diagrama, o
/// manual, a vista explodida, a tabela de torque que ela ACHOU e quer achar de novo.
///
/// <b>Só o endereço.</b> Não há coluna de arquivo, de conteúdo nem de miniatura, e isto não é
/// economia de esforço: manual de serviço, diagrama elétrico e vista explodida são conteúdo
/// licenciado (Autodata, Alldata, Mitchell1, HaynesPro, TecDoc, catálogo da montadora). Guardar
/// cópia é violação de direito autoral, e o risco cai na oficina — não em nós. O que falta ao
/// mecânico não é a fonte: é um lugar achável no celular, dentro da OS, em vez de "pergunta pro Zé
/// que ele tem no pen drive".
///
/// <b>Campo nulo quer dizer "serve para qualquer veículo".</b> É a regra que faz o acervo valer a
/// pena com dez linhas em vez de mil: a tabela de torque de roda serve para todo carro
/// (<see cref="Brand"/> nulo); o diagrama da injeção da Honda serve para toda Honda
/// (<see cref="ModelFamily"/> nulo); <see cref="YearFrom"/>/<see cref="YearTo"/> nulos são intervalo
/// aberto nos dois lados. Quem consulta diz o que tem do veículo e recebe tudo que serve.
///
/// <b>A ordem é pelo uso</b> (<see cref="UsageCount"/>, alimentado por
/// <c>POST /api/tecnico/links/{id}/usei</c>). O link bom sobe sem ninguém curar nada, e é por isso
/// que a contagem existe como coluna em vez de ser derivada do <c>ActivityLog</c>: ela entra no
/// <c>ORDER BY</c> de toda consulta da gaveta, que roda na baia, no 3G.
///
/// <b>Apagar inativa</b> (<see cref="IsActive"/>): um link pode estar citado numa OS antiga, e um
/// histórico que perde a referência do que foi consultado vale menos que um link morto.
/// </summary>
public class TechnicalLink : TenantEntity
{
    public const int TamanhoMaximoDoTitulo = 160;
    public const int TamanhoMaximoDaUrl = 2048;
    public const int TamanhoMaximoDaObservacao = 500;
    public const int TamanhoMaximoDaMarca = 60;
    public const int TamanhoMaximoDaFamilia = 80;
    public const int TamanhoMaximoDoSistema = 40;

    /// <summary>Ano mínimo aceito num intervalo — abaixo disso é erro de digitação, não veículo.</summary>
    public const int AnoMinimo = 1900;

    /// <summary>Ano máximo aceito. Folga para o modelo do ano que vem, nada além.</summary>
    public const int AnoMaximo = 2200;

    /// <summary>Como a pessoa vai reconhecer o link na lista ("Diagrama elétrico CG 160 Fan").</summary>
    public string Title { get; set; } = string.Empty;

    /// <summary>
    /// O endereço, <c>http</c> ou <c>https</c>. Conferido NO SERVIDOR
    /// (<c>TechnicalLinkService.NormalizarUrl</c>): URL colada de um aplicativo chega com esquema
    /// estranho mais vezes do que parece, e um <c>javascript:</c> gravado aqui sairia como link
    /// clicável na tela de outra pessoa.
    /// </summary>
    public string Url { get; set; } = string.Empty;

    public TechnicalLinkKind Kind { get; set; } = TechnicalLinkKind.Outro;

    // ── Para qual veículo serve. TODOS nulos = serve para qualquer um. ──

    /// <summary>Marca ("Honda"). Nulo: serve para qualquer marca.</summary>
    public string? Brand { get; set; }

    /// <summary>
    /// Família ("CG 160", "Gol") — e não a versão completa da FIPE, pelo mesmo motivo de
    /// <c>BuscasProntas.Alvo</c>: "GOL 1.6 MI TOTAL FLEX 8V 4P" é sufixo de tabela de preço e não
    /// casa com nada que o mecânico digite. Nulo com <see cref="Brand"/> preenchido: serve para toda
    /// a marca.
    /// </summary>
    public string? ModelFamily { get; set; }

    /// <summary>Primeiro ano coberto; nulo = sem limite inferior.</summary>
    public int? YearFrom { get; set; }

    /// <summary>Último ano coberto; nulo = sem limite superior.</summary>
    public int? YearTo { get; set; }

    /// <summary>Categoria (pega moto, que é metade do problema numa oficina de bairro). Nulo = qualquer.</summary>
    public VehicleCategory? Category { get; set; }

    /// <summary>
    /// Sistema do veículo ("elétrica", "freios"…), um de <c>BuscasProntas.Sistemas</c> ou texto
    /// livre. Nulo = serve para qualquer sistema. Guardado em minúsculas para a comparação não
    /// depender de quem digitou.
    /// </summary>
    public string? System { get; set; }

    /// <summary>O que a pessoa precisa saber antes de abrir ("página 143", "só o 1.0 8v").</summary>
    public string? Notes { get; set; }

    // ── Uso: é o que ordena o acervo ──

    public int UsageCount { get; set; }

    public DateTime? LastUsedAt { get; set; }

    /// <summary>Quem salvou. Guid solto: <c>app_users.id</c> é de outro módulo (PLANO §3).</summary>
    public Guid? CreatedByUserId { get; set; }

    /// <summary>Falso depois do <c>DELETE</c>: sai das listas, continua existindo para o histórico.</summary>
    public bool IsActive { get; set; } = true;

    /// <summary>
    /// "Serve para" em palavras, do mais específico ao mais geral — o texto que a tela mostra embaixo
    /// do título. Mora aqui, e não na tela, porque a gaveta e a tela de gestão precisam dizer a MESMA
    /// coisa; duas cópias divergem na primeira correção.
    /// </summary>
    public string Alcance()
    {
        var partes = new List<string>(4);

        if (!string.IsNullOrWhiteSpace(Brand)) partes.Add(Brand);
        if (!string.IsNullOrWhiteSpace(ModelFamily)) partes.Add(ModelFamily);

        var anos = (YearFrom, YearTo) switch
        {
            (null, null) => null,
            ({ } de, null) => $"{de} em diante",
            (null, { } ate) => $"até {ate}",
            ({ } de, { } ate) when de == ate => de.ToString(),
            ({ } de, { } ate) => $"{de}–{ate}",
        };
        if (anos is not null) partes.Add(anos);

        if (!string.IsNullOrWhiteSpace(System)) partes.Add(System);

        // Sem nenhum recorte o link serve para a oficina inteira, e dizer isso é mais útil que
        // deixar a linha vazia — é a diferença entre "funciona em tudo" e "alguém esqueceu de
        // preencher".
        return partes.Count == 0 ? "Qualquer veículo" : string.Join(" · ", partes);
    }
}
