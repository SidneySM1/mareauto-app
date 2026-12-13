namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Uma pasta do armazenamento: o segmento que vem DEPOIS do tenant na chave
/// (<c>tenants/{tenantId}/{escopo}/…</c>).
/// </summary>
/// <param name="Nome">Segmento da chave. pt-BR, como o resto do repositório e como as chaves já gravadas.</param>
/// <param name="Publico">
/// <c>true</c> = <c>GET /api/arquivos/{key}</c> serve SEM autenticação e SEM token assinado, para
/// sempre. É um limite de segurança: só entra aqui o que já é público por definição (a marca e a
/// vitrine da oficina), nunca nada que mostre cliente, veículo ou documento.
/// </param>
/// <param name="PorMes">
/// <c>true</c> = a chave leva <c>{yyyy}/{MM}/</c> antes do arquivo. Vale para o que ACUMULA (anexo,
/// PDF, comprovante): a pasta cresce para sempre e sem partição um dia ninguém consegue listar nem
/// limpar por período. Não vale para o que é SUBSTITUÍVEL e único — "o logo atual", "a foto do
/// usuário": ali o mês só esconde qual é o arquivo corrente, numa pasta que tem meia dúzia deles.
/// </param>
/// <param name="Conteudo">O que a pasta guarda, em uma linha. Aparece no relatório de arquitetura.</param>
public sealed record EscopoDeArquivo(string Nome, bool Publico, bool PorMes, string Conteudo);

/// <summary>
/// <b>Catálogo FECHADO de pastas do armazenamento.</b> Fonte única: quem grava arquivo escolhe um
/// destes nomes e nada mais.
///
/// <para>
/// <b>Por que fechado.</b> O escopo chegava como TEXTO LIVRE no corpo de <c>POST /api/arquivos</c> e
/// seguia direto para <see cref="IFileStorage.NovaChave"/>, que só filtrava caracteres. Qualquer
/// pessoa autenticada criava pasta nova no bucket e nada quebrava — então ninguém descobria. Com um
/// bucket por plataforma (e não por oficina) isso vira terra de ninguém compartilhada: pasta que
/// ninguém sabe de onde veio, sem como saber se pode apagar.
/// </para>
///
/// <para>
/// <b>Por que pt-BR.</b> As chaves JÁ GRAVADAS dizem <c>veiculos</c>, <c>orcamentos</c>,
/// <c>os-assinaturas</c>. Renomear para inglês não renomeia objeto no S3 nem no disco: orfanaria
/// todo arquivo existente e exigiria migração de objetos só para trocar a grafia de uma pasta.
/// </para>
///
/// <para>
/// <b>Compatibilidade.</b> Isto governa a chave NOVA. Chave antiga continua a ser LIDA: ninguém
/// consulta o catálogo para ABRIR arquivo — quem decide isso é o formato
/// (<c>LocalFileStorage.ChaveValida</c>), que aceita o que já está gravado, com ou sem
/// <c>{yyyy}/{MM}</c>. O catálogo só é consultado para GRAVAR e para dizer se a chave é pública.
/// </para>
/// </summary>
public static class EscoposDeArquivo
{
    // ── Pastas por oficina (tenants/{tenantId}/{escopo}/…) ───────────────────

    /// <summary>Anexos e fotos da OS (check-in, execução, entrega).</summary>
    public const string Os = "os";

    /// <summary>Assinatura do cliente em termo de entrada e de entrega.</summary>
    public const string OsAssinaturas = "os-assinaturas";

    /// <summary>PDF do orçamento que vai para o WhatsApp do cliente.</summary>
    public const string Orcamentos = "orcamentos";

    /// <summary>Foto do carro do cliente (a do veículo, não a prévia do modelo).</summary>
    public const string Veiculos = "veiculos";

    /// <summary>Comprovante de pagamento externo anexado pela recepção.</summary>
    public const string Financeiro = "financeiro";

    /// <summary>Logo da oficina. ÚNICO escopo de tenant público desde sempre.</summary>
    public const string Logo = "logo";

    /// <summary>Capa da vitrine pública (<c>/port/{slug}</c>).</summary>
    public const string Portfolio = "portfolio";

    /// <summary>Foto de perfil de quem trabalha na oficina.</summary>
    public const string Usuarios = "usuarios";

    /// <summary>
    /// Upload sem escopo declarado. Continua no catálogo porque é o que o upload genérico usa hoje
    /// quando o chamador não diz nada — tirar daqui quebraria avatar, comprovante e as fotos do
    /// wizard de entrada, que sobem por ele. Pasta de passagem, não de destino.
    /// </summary>
    public const string Uploads = "uploads";

    // ── Prefixos GLOBAIS (sem tenant): cache da plataforma, sem dado de cliente ──

    /// <summary>Prévia do MODELO baixada da Wikipédia; igual para toda oficina.</summary>
    public const string CacheDeImagensDeModelo = "vehicle-images";

    /// <summary>Logo da MARCA (Honda, Fiat…); igual para toda oficina.</summary>
    public const string CacheDeLogosDeMarca = "brand-logos";

    /// <summary>Arquivo que o teste de integração grava e apaga na hora. Nunca servido.</summary>
    public const string Diagnostico = "diagnostico";

    /// <summary>
    /// O escopo usado quando o chamador não declara nenhum. Não é "qualquer coisa serve": é uma
    /// pasta privada e particionada por mês, como as outras que acumulam.
    /// </summary>
    public static readonly EscopoDeArquivo Padrao =
        new(Uploads, Publico: false, PorMes: true, "Upload genérico sem escopo declarado");

    /// <summary>
    /// O catálogo. A ordem é a do relatório de arquitetura: primeiro o que acumula, depois o que é
    /// substituível, por último a pasta de passagem.
    /// </summary>
    public static readonly IReadOnlyList<EscopoDeArquivo> Todos =
    [
        new(Os, Publico: false, PorMes: true, "Anexos e fotos da OS"),
        new(OsAssinaturas, Publico: false, PorMes: true, "Assinatura do cliente nos termos"),
        new(Orcamentos, Publico: false, PorMes: true, "PDF do orçamento"),
        new(Veiculos, Publico: false, PorMes: true, "Foto do veículo do cliente"),
        new(Financeiro, Publico: false, PorMes: true, "Comprovante de pagamento"),

        // Substituíveis: um arquivo por troca, pasta pequena, sem {yyyy}/{MM}.
        // O logo e a capa são públicos porque vivem em <img src> de página pública (aprovação de
        // orçamento, acompanhamento, vitrine), e <img> não manda Authorization nem sobrevive a uma
        // URL assinada de uma hora enquanto o link do cliente vale por dias.
        new(Logo, Publico: true, PorMes: false, "Logo da oficina"),
        new(Portfolio, Publico: true, PorMes: false, "Capa da vitrine pública"),
        new(Usuarios, Publico: false, PorMes: false, "Foto de perfil da equipe"),

        Padrao,
    ];

    /// <summary>Prefixos globais servidos sem autenticação: cache de imagem, sem dado de cliente.</summary>
    public static readonly IReadOnlyList<string> PrefixosGlobaisPublicos =
        [CacheDeImagensDeModelo, CacheDeLogosDeMarca];

    private static readonly Dictionary<string, EscopoDeArquivo> PorNome =
        Todos.ToDictionary(e => e.Nome, StringComparer.Ordinal);

    /// <summary>A definição do escopo, ou <c>null</c> quando o nome não está no catálogo.</summary>
    public static EscopoDeArquivo? Obter(string? nome) =>
        nome is not null && PorNome.TryGetValue(nome, out var escopo) ? escopo : null;

    /// <summary>Está no catálogo. É o que o upload confere antes de aceitar o arquivo.</summary>
    public static bool Existe(string? nome) => Obter(nome) is not null;

    /// <summary>Os nomes aceitos, para a mensagem de erro dizer o que fazer.</summary>
    public static string NomesAceitos => string.Join(", ", Todos.Select(e => e.Nome));

    /// <summary>Chave de cache global servível sem autenticação (<c>vehicle-images/…</c>).</summary>
    public static bool EhPrefixoGlobalPublico(string chave) =>
        PrefixosGlobaisPublicos.Any(p => chave.StartsWith(p + "/", StringComparison.Ordinal));
}
