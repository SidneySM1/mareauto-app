using System.Globalization;
using System.Text;

namespace MareAuto.Infrastructure.Services.Portfolio;

/// <summary>
/// O endereço da vitrine (<c>/port/{slug}</c>) — normalizar, validar e desempatar.
///
/// Fica num arquivo só porque a mesma regra é usada em três momentos que NÃO podem divergir: o
/// slug que o sistema inventa ao criar a vitrine, o que a oficina digita na tela e o que a rota
/// pública recebe na URL. Se o gerador aceitasse algo que o validador recusa, a vitrine nasceria
/// impossível de salvar; se o validador aceitasse acento, o link que o cliente cola no navegador
/// chegaria percent-encoded e não bateria com a coluna.
/// </summary>
public static class SlugDoPortfolio
{
    /// <summary>Mínimo de caracteres — abaixo disso o endereço não diz de quem é.</summary>
    public const int MinimoDeCaracteres = 3;

    /// <summary>Máximo aceito, igual ao tamanho da coluna (<c>HasMaxLength(60)</c>).</summary>
    public const int MaximoDeCaracteres = 60;

    /// <summary>
    /// Transforma texto livre em slug: sem acento, minúsculo, hífen entre palavras. É o que o
    /// sistema usa para INVENTAR o primeiro slug (nome da oficina, nome da filial) e o que a tela
    /// mostra como sugestão quando a pessoa digita algo inválido.
    /// </summary>
    public static string Normalizar(string? texto)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;

        var semAcento = texto.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);

        var sb = new StringBuilder(texto.Length);
        var hifen = false;
        foreach (var c in semAcento)
        {
            if (char.IsAsciiLetterOrDigit(c))
            {
                sb.Append(char.ToLowerInvariant(c));
                hifen = false;
            }
            else if (!hifen && sb.Length > 0)
            {
                sb.Append('-');
                hifen = true;
            }
        }

        var s = sb.ToString().TrimEnd('-');
        return s.Length <= MaximoDeCaracteres ? s : s[..MaximoDeCaracteres].TrimEnd('-');
    }

    /// <summary>
    /// Verdadeiro para o que pode ir na URL: <c>[a-z0-9]</c> separado por hífen simples, de 3 a 60
    /// caracteres, sem hífen na ponta. Note que é mais estrito que <see cref="Normalizar"/> aceita
    /// de entrada: aqui a resposta é sim ou não, para a tela poder dizer o que está errado em vez
    /// de silenciosamente trocar o endereço que a pessoa escolheu.
    /// </summary>
    public static bool Valido(string? slug)
    {
        if (string.IsNullOrEmpty(slug)) return false;
        if (slug.Length is < MinimoDeCaracteres or > MaximoDeCaracteres) return false;
        if (slug[0] == '-' || slug[^1] == '-') return false;

        var hifenAnterior = false;
        foreach (var c in slug)
        {
            if (c == '-')
            {
                if (hifenAnterior) return false;
                hifenAnterior = true;
                continue;
            }
            if (!char.IsAsciiLetterOrDigit(c) || char.IsAsciiLetterUpper(c)) return false;
            hifenAnterior = false;
        }
        return true;
    }

    /// <summary>
    /// O primeiro slug livre a partir de <paramref name="baseDoSlug"/>, com sufixo numérico quando
    /// já existe (<c>mare</c> → <c>mare-2</c>). <paramref name="usados"/> são os slugs do MESMO
    /// tenant: o índice único é <c>(tenant_id, slug)</c>, e duas oficinas diferentes podem escolher
    /// o mesmo endereço sem conflito nenhum.
    /// </summary>
    public static string Livre(IEnumerable<string> usados, string? baseDoSlug, string reserva = "oficina")
    {
        var tomados = new HashSet<string>(usados, StringComparer.OrdinalIgnoreCase);

        var raiz = Normalizar(baseDoSlug);
        if (raiz.Length < MinimoDeCaracteres) raiz = Normalizar(reserva);
        if (raiz.Length < MinimoDeCaracteres) raiz = "oficina";

        if (!tomados.Contains(raiz)) return raiz;

        for (var n = 2; n < 1000; n++)
        {
            var sufixo = "-" + n;
            var corte = Math.Min(raiz.Length, MaximoDeCaracteres - sufixo.Length);
            var candidato = raiz[..corte].TrimEnd('-') + sufixo;
            if (!tomados.Contains(candidato)) return candidato;
        }

        // Mil colisões no mesmo tenant não acontece sem alguém estar tentando; o id resolve e não
        // deixa a criação da vitrine falhar.
        return Guid.CreateVersion7().ToString("N")[..12];
    }
}
