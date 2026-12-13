using MareAuto.Domain.Abstractions;

namespace MareAuto.Infrastructure.Services.Storage;

/// <summary>
/// A ponte entre o que o BANCO guarda e o que o DTO devolve, para a imagem que a oficina ENVIA e
/// depois mostra em tela (o logo e a foto de perfil).
///
/// <para>
/// <b>O defeito que isto conserta.</b> <c>Tenant.LogoUrl</c> e <c>AppUser.AvatarUrl</c> guardavam a
/// URL que o upload devolveu. No disco local isso sobrevive por acidente: a URL é
/// <c>/api/arquivos/{chave}?t=…</c>, o <c>?t=</c> envelhece em uma hora, mas <c>logo</c> é escopo
/// PÚBLICO no catálogo e <c>ArquivosEndpoints.Baixar</c> serve chave pública sem token nenhum — o
/// caminho continua valendo depois de o token vencer. No S3 a MESMA chamada devolve URL
/// pré-assinada (<see cref="S3FileStorage.TtlPadrao"/> = 1 h), que não tem caminho nenhum por
/// baixo: uma hora depois de alguém salvar o logo ele desaparece de toda página pública (aprovação
/// de orçamento, acompanhamento da OS, vitrine, opt-out, agendamento), do cabeçalho do app e da
/// lista da equipe. E falha em silêncio — a imagem só não aparece.
/// </para>
///
/// <para>
/// <b>A regra.</b> No banco vai a CHAVE: ela é a identidade do arquivo e não tem validade. A URL é
/// montada na LEITURA, e qual URL depende de quem precisa abrir o arquivo:
/// <list type="bullet">
///   <item><see cref="Estavel"/> — para o que o catálogo declara PÚBLICO (logo da oficina, capa da
///   vitrine): a rota do sistema <c>/api/arquivos/{chave}</c>, servida sem autenticação e sem token
///   nos DOIS provedores. Não vence, e o navegador pode cachear por 30 dias;</item>
///   <item><see cref="Assinada"/> — para o que é PRIVADO (foto de perfil): URL pedida ao provedor na
///   hora, porque um <c>&lt;img src&gt;</c> não manda <c>Authorization</c> e a chave crua volta 404.
///   Essa vence, sim — mas é emitida de novo a cada leitura, e é por isso que ela NÃO pode ser
///   gravada.</item>
/// </list>
/// </para>
///
/// <para>
/// <b>Tolerância com o que já está no banco.</b> <see cref="Chave"/> reconhece a chave escondida em
/// qualquer formato que já foi gravado — chave crua, URL da nossa rota (relativa ou absoluta, com ou
/// sem <c>?t=</c>) e URL pré-assinada de bucket — e a leitura reemite a URL a partir dela. A
/// migration <c>ChaveDeImagemNoBanco</c> normaliza as linhas antigas; esta tolerância é a rede de
/// segurança para banco que ainda não migrou, para cache do navegador e para front antigo, que
/// devolve ao servidor a URL que acabou de receber.
/// </para>
///
/// <para>
/// URL de FORA (a oficina que já hospeda o logo em outro lugar, ou um caminho do próprio front como
/// <c>/brand/mare.svg</c>) passa intacta nas duas pontas: não é nossa, não há chave, não há o que
/// assinar.
/// </para>
/// </summary>
public static class EnderecoDeArquivo
{
    /// <summary>A rota que serve arquivo por chave. Igual nos dois provedores — é o que a torna estável.</summary>
    public const string Rota = LocalFileStorage.RotaBase;

    /// <summary>
    /// O valor que vai para o BANCO: a chave, quando o que chegou é nosso; a URL intacta, quando é
    /// de fora. O <c>?t=</c> nunca entra — é credencial, não identidade, e gravado envelhece junto
    /// com a linha.
    /// </summary>
    public static string? ParaGravar(string? recebido)
    {
        if (string.IsNullOrWhiteSpace(recebido)) return recebido;

        var valor = recebido.Trim();
        if (Chave(valor) is { } chave) return chave;

        // URL da nossa rota que o catálogo não reconhece (chave de formato antigo, caminho inventado
        // à mão): fica como está, mas sem o token.
        return valor.Contains(Rota, StringComparison.OrdinalIgnoreCase) ? SemQuery(valor) : valor;
    }

    /// <summary>
    /// A URL de um arquivo de escopo PÚBLICO: a rota do sistema, sem token e sem validade. Para o
    /// logo e para a capa da vitrine, que vivem em <c>&lt;img src&gt;</c> de página anônima cujo link
    /// vale dias.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A rota sai RELATIVA de propósito: todo consumidor de logo e de capa é um <c>&lt;img src&gt;</c>
    /// de página servida pela mesma origem da API (o front chama <c>/api</c> relativo, e o nginx
    /// roteia <c>location /api/</c> para o contêiner da API). Quem precisa de URL ABSOLUTA é o
    /// provedor de WhatsApp, que busca o arquivo de fora — e aquilo passa por
    /// <see cref="IFileStorage.GetUrl"/> com validade longa, não por aqui.
    /// </para>
    /// <para>
    /// Chave de escopo privado também sai como a rota — e aí a rota exige sessão do mesmo tenant,
    /// que é exatamente o que a URL gravada já fazia. É de propósito: devolver <c>null</c> faria o
    /// logo de uma linha torta DESAPARECER sem aviso, e a rota pelo menos continua funcionando para
    /// quem está logado. Quem precisa de foto privada em página anônima usa <see cref="Assinada"/>.
    /// </para>
    /// </remarks>
    public static string? Estavel(string? gravado) =>
        Chave(gravado) is { } chave ? Rota + chave : Limpo(gravado);

    /// <summary>
    /// A URL de um arquivo PRIVADO, assinada agora pelo provedor. <paramref name="ttl"/> nulo = o
    /// padrão do provedor (1 h).
    /// </summary>
    public static string? Assinada(IFileStorage storage, string? gravado, TimeSpan? ttl = null) =>
        Chave(gravado) is { } chave ? storage.GetUrl(chave, ttl) : Limpo(gravado);

    /// <summary>
    /// A chave de storage escondida num valor gravado, ou <c>null</c> quando o valor não é nosso.
    /// </summary>
    /// <remarks>
    /// Três formatos, e cada um existe no banco por um motivo:
    /// <list type="number">
    ///   <item>a chave crua — o formato novo, o que este conserto passa a gravar;</item>
    ///   <item>URL da nossa rota, relativa ou absoluta, com ou sem <c>?t=</c> — o que está gravado
    ///   hoje, e o que o front devolve quando reenvia o valor que acabou de receber;</item>
    ///   <item>URL pré-assinada de bucket (<c>…/{bucket}/tenants/{id}/logo/x.png?X-Amz-…</c>) — o que
    ///   seria gravado no primeiro dia de S3 sem este conserto.</item>
    /// </list>
    /// Em todos, o que vale é o FORMATO da chave mais um escopo do catálogo. Sem exigir o escopo, um
    /// caminho qualquer de URL de fora poderia passar por chave; com ele, um falso positivo precisaria
    /// de <c>tenants/{guid de 32 hex}/{escopo do catálogo}/…</c> dentro da URL de terceiro.
    /// </remarks>
    public static string? Chave(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = SemQuery(valor.Trim());

        // 1. já é a chave.
        if (EhChaveNossa(limpo)) return limpo;

        // 2. URL da nossa rota: a chave é tudo o que vem depois dela.
        var rota = limpo.IndexOf(Rota, StringComparison.OrdinalIgnoreCase);
        if (rota >= 0)
        {
            var depois = limpo[(rota + Rota.Length)..];
            if (EhChaveNossa(depois)) return depois;
        }

        // 3. URL pré-assinada de bucket: a chave é o caminho a partir de `tenants/`.
        var tenants = limpo.IndexOf("tenants/", StringComparison.Ordinal);
        if (tenants > 0 && EhChaveNossa(limpo[tenants..])) return limpo[tenants..];

        return null;
    }

    /// <summary>Chave com formato válido E escopo do catálogo — ver o <c>remarks</c> de <see cref="Chave"/>.</summary>
    private static bool EhChaveNossa(string candidata) =>
        LocalFileStorage.ChaveValida(candidata)
        && (IFileStorage.EscopoDaChave(candidata) is not null
            || EscoposDeArquivo.EhPrefixoGlobalPublico(candidata));

    private static string SemQuery(string valor)
    {
        var corte = valor.IndexOfAny(['?', '#']);
        return corte < 0 ? valor : valor[..corte];
    }

    private static string? Limpo(string? valor) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();
}
