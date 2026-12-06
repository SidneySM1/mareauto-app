using System.Globalization;
using System.Text;

namespace MareAuto.Infrastructure.Services.Payments;

/// <summary>
/// Gera o BR Code (PIX estático) e o QR em SVG (INTEGRACOES §7). Sem PSP na v1: a conciliação é
/// manual, então não há nada a chamar — o payload é montado aqui e o QR é desenhado aqui.
/// Vive em <c>Services.Payments</c> (módulo <c>integracoes</c>); o módulo <c>financeiro</c>
/// consome a interface para devolver <c>pixCopiaECola</c>/<c>pixQrSvg</c> em <c>/api/financeiro/os/{id}</c>.
/// </summary>
public interface IPixPayloadBuilder
{
    /// <summary><c>null</c> quando a oficina não tem PIX configurado (a forma PIX simplesmente não aparece).</summary>
    PixPayload? Montar(PixDados dados, decimal? valor = null, string? txid = null);
}

/// <summary>Configuração do recebedor (vem de <c>IntegrationSetting(provider="pix")</c>).</summary>
public sealed record PixDados(string? Chave, string? NomeRecebedor, string? Cidade, bool GerarComValor = true)
{
    public bool Completo =>
        !string.IsNullOrWhiteSpace(Chave) &&
        !string.IsNullOrWhiteSpace(NomeRecebedor) &&
        !string.IsNullOrWhiteSpace(Cidade);
}

public sealed record PixPayload(string CopiaECola, string QrSvg);

public sealed class PixPayloadBuilder : IPixPayloadBuilder
{
    public const string Gui = "br.gov.bcb.pix";

    public PixPayload? Montar(PixDados dados, decimal? valor = null, string? txid = null)
    {
        if (!dados.Completo) return null;

        var copiaECola = MontarBrCode(dados, valor, txid);
        return new PixPayload(copiaECola, QrCodeSvg.Desenhar(copiaECola));
    }

    /// <summary>
    /// EMV BR Code estático: <c>000201</c> + 26 (GUI + chave) + 52040000 + 5303986 +
    /// 54 (valor, opcional) + 5802BR + 59 (nome) + 60 (cidade) + 62 (txid) + 6304 (CRC16-CCITT).
    /// Nome ≤ 25 e cidade ≤ 15 sem acento, como manda o manual do BCB.
    /// </summary>
    public static string MontarBrCode(PixDados dados, decimal? valor, string? txid)
    {
        var chave = dados.Chave!.Trim();
        var nome = Limitar(SemAcento(dados.NomeRecebedor!), 25);
        var cidade = Limitar(SemAcento(dados.Cidade!), 15);
        var identificador = string.IsNullOrWhiteSpace(txid) ? "***" : Limitar(SomenteAlfanumerico(txid), 25);

        var sb = new StringBuilder();
        sb.Append(Campo("00", "01"));                                   // payload format indicator
        sb.Append(Campo("26", Campo("00", Gui) + Campo("01", chave)));  // merchant account information
        sb.Append(Campo("52", "0000"));                                 // merchant category code
        sb.Append(Campo("53", "986"));                                  // moeda: BRL

        if (dados.GerarComValor && valor is > 0)
            sb.Append(Campo("54", valor.Value.ToString("0.00", CultureInfo.InvariantCulture)));

        sb.Append(Campo("58", "BR"));
        sb.Append(Campo("59", nome));
        sb.Append(Campo("60", cidade));
        sb.Append(Campo("62", Campo("05", identificador)));             // additional data: txid
        sb.Append("6304");                                              // CRC entra sobre o texto já com "6304"

        return sb.Append(Crc16(sb.ToString())).ToString();
    }

    /// <summary>TLV do EMV: id + comprimento em 2 dígitos + valor.</summary>
    public static string Campo(string id, string valor) => $"{id}{valor.Length:D2}{valor}";

    /// <summary>CRC16-CCITT (polinômio 0x1021, inicial 0xFFFF), 4 hexadecimais maiúsculos.</summary>
    public static string Crc16(string texto)
    {
        ushort crc = 0xFFFF;
        foreach (var b in Encoding.UTF8.GetBytes(texto))
        {
            crc ^= (ushort)(b << 8);
            for (var i = 0; i < 8; i++)
                crc = (crc & 0x8000) != 0 ? (ushort)((crc << 1) ^ 0x1021) : (ushort)(crc << 1);
        }
        return crc.ToString("X4", CultureInfo.InvariantCulture);
    }

    /// <summary>Confere o CRC de um BR Code recebido (usado nos testes).</summary>
    public static bool CrcValido(string brCode)
    {
        if (brCode.Length < 8) return false;
        var corpo = brCode[..^4];
        return string.Equals(Crc16(corpo), brCode[^4..], StringComparison.OrdinalIgnoreCase);
    }

    private static string SemAcento(string texto)
    {
        var decomposto = texto.Trim().Normalize(NormalizationForm.FormD);
        var sb = new StringBuilder(decomposto.Length);
        foreach (var c in decomposto)
        {
            if (CharUnicodeInfo.GetUnicodeCategory(c) == UnicodeCategory.NonSpacingMark) continue;
            sb.Append(char.IsAscii(c) ? char.ToUpperInvariant(c) : ' ');
        }
        return System.Text.RegularExpressions.Regex.Replace(sb.ToString(), @"\s+", " ").Trim();
    }

    private static string SomenteAlfanumerico(string texto) =>
        new(texto.Where(char.IsAsciiLetterOrDigit).ToArray());

    private static string Limitar(string texto, int max) => texto.Length <= max ? texto : texto[..max];
}
