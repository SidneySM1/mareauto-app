namespace MareAuto.Domain.Common;

/// <summary>
/// Validação de documentos brasileiros com dígito verificador: CPF, CNPJ (numérico e o
/// alfanumérico vigente desde julho/2026), RENAVAM e VIN/chassi. Entrada pode vir com
/// máscara; a saída normalizada é só o conteúdo (dígitos, ou letras+dígitos para CNPJ/VIN).
/// </summary>
public static class Documentos
{
    public enum Tipo { Nenhum, Cpf, Cnpj }

    // ───────────────────────── CPF ─────────────────────────

    /// <summary>Só dígitos, ou <c>null</c> se não tiver 11.</summary>
    public static string? NormalizarCpf(string? valor)
    {
        if (valor is null) return null;
        var d = Telefone.SoDigitos(valor);
        return d.Length == 11 ? d : null;
    }

    public static bool CpfValido(string? valor)
    {
        var d = NormalizarCpf(valor);
        if (d is null || TodosIguais(d)) return false;

        var dv1 = DigitoMod11(d, 9, 10);
        var dv2 = DigitoMod11(d, 10, 11);
        return d[9] - '0' == dv1 && d[10] - '0' == dv2;
    }

    private static int DigitoMod11(string d, int tamanho, int pesoInicial)
    {
        var soma = 0;
        for (var i = 0; i < tamanho; i++) soma += (d[i] - '0') * (pesoInicial - i);
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    public static string FormatarCpf(string? valor)
    {
        var d = NormalizarCpf(valor);
        return d is null ? valor ?? string.Empty : $"{d[..3]}.{d[3..6]}.{d[6..9]}-{d[9..]}";
    }

    // ───────────────────────── CNPJ ─────────────────────────

    /// <summary>
    /// Letras e dígitos (maiúsculas), ou <c>null</c> se não tiver 14 posições. Os dois
    /// últimos caracteres (DV) precisam ser dígitos.
    /// </summary>
    public static string? NormalizarCnpj(string? valor)
    {
        if (valor is null) return null;
        var s = new string(valor.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        if (s.Length != 14) return null;
        if (!char.IsAsciiDigit(s[12]) || !char.IsAsciiDigit(s[13])) return null;
        return s;
    }

    private static readonly int[] PesosCnpj1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
    private static readonly int[] PesosCnpj2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];

    public static bool CnpjValido(string? valor)
    {
        var s = NormalizarCnpj(valor);
        if (s is null) return false;
        if (s.All(char.IsAsciiDigit) && TodosIguais(s)) return false;

        // Regra da Receita para o CNPJ alfanumérico: valor = código ASCII − 48 (dígitos mantêm 0–9).
        var dv1 = DigitoCnpj(s, PesosCnpj1);
        var dv2 = DigitoCnpj(s, PesosCnpj2);
        return s[12] - '0' == dv1 && s[13] - '0' == dv2;
    }

    private static int DigitoCnpj(string s, int[] pesos)
    {
        var soma = 0;
        for (var i = 0; i < pesos.Length; i++) soma += (s[i] - 48) * pesos[i];
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    public static string FormatarCnpj(string? valor)
    {
        var s = NormalizarCnpj(valor);
        return s is null ? valor ?? string.Empty : $"{s[..2]}.{s[2..5]}.{s[5..8]}/{s[8..12]}-{s[12..]}";
    }

    /// <summary>Identifica CPF (11 dígitos) ou CNPJ (14 posições) só pelo tamanho; não valida.</summary>
    public static Tipo TipoDe(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return Tipo.Nenhum;
        if (NormalizarCpf(valor) is not null) return Tipo.Cpf;
        if (NormalizarCnpj(valor) is not null) return Tipo.Cnpj;
        return Tipo.Nenhum;
    }

    /// <summary>
    /// Formata o que for: CPF com pontos, CNPJ com barra, e <c>null</c> quando não é nem um nem
    /// outro. Existe porque todo chamador que só tem "um documento" na mão estava decidindo
    /// sozinho entre <see cref="FormatarCpf"/> e <see cref="FormatarCnpj"/> — e quem erra a
    /// escolha imprime 14 dígitos no formato de CPF.
    ///
    /// <para>
    /// Devolve <c>null</c>, e não o valor cru, porque quem chama quer saber se há documento: um
    /// campo em branco é melhor que uma sequência de dígitos sem forma num documento.
    /// </para>
    /// </summary>
    public static string? Formatar(string? valor) => TipoDe(valor) switch
    {
        Tipo.Cpf => FormatarCpf(valor),
        Tipo.Cnpj => FormatarCnpj(valor),
        _ => null,
    };

    /// <summary>CPF ou CNPJ válido.</summary>
    public static bool DocumentoValido(string? valor) => TipoDe(valor) switch
    {
        Tipo.Cpf => CpfValido(valor),
        Tipo.Cnpj => CnpjValido(valor),
        _ => false,
    };

    // ───────────────────────── RENAVAM ─────────────────────────

    /// <summary>11 dígitos; o formato antigo de 9 dígitos é completado com zeros à esquerda.</summary>
    public static string? NormalizarRenavam(string? valor)
    {
        if (valor is null) return null;
        var d = Telefone.SoDigitos(valor);
        if (d.Length is < 9 or > 11) return null;
        return d.PadLeft(11, '0');
    }

    private static readonly int[] PesosRenavam = [3, 2, 9, 8, 7, 6, 5, 4, 3, 2];

    public static bool RenavamValido(string? valor)
    {
        var d = NormalizarRenavam(valor);
        if (d is null || TodosIguais(d)) return false;

        var soma = 0;
        for (var i = 0; i < 10; i++) soma += (d[i] - '0') * PesosRenavam[i];
        var dv = soma * 10 % 11;
        if (dv == 10) dv = 0;
        return d[10] - '0' == dv;
    }

    // ───────────────────────── VIN / chassi ─────────────────────────

    private static readonly int[] PesosVin = [8, 7, 6, 5, 4, 3, 2, 10, 0, 9, 8, 7, 6, 5, 4, 3, 2];

    /// <summary>17 posições maiúsculas sem I, O e Q; ou <c>null</c>.</summary>
    public static string? NormalizarVin(string? valor)
    {
        if (valor is null) return null;
        var s = new string(valor.Where(char.IsAsciiLetterOrDigit).Select(char.ToUpperInvariant).ToArray());
        if (s.Length != 17) return null;
        if (s.Any(c => c is 'I' or 'O' or 'Q')) return null;
        return s;
    }

    /// <summary>
    /// Valida o formato ISO 3779 (17 posições, sem I/O/Q). Com <paramref name="verificarDigito"/>
    /// aplica também o dígito verificador da 9ª posição — obrigatório só nos veículos norte-americanos;
    /// montadoras brasileiras nem sempre o calculam, por isso o padrão é <c>false</c>.
    /// </summary>
    public static bool VinValido(string? valor, bool verificarDigito = false)
    {
        var s = NormalizarVin(valor);
        if (s is null) return false;
        return !verificarDigito || VinDigitoVerificadorValido(s);
    }

    /// <summary>Confere o dígito verificador da 9ª posição (regra norte-americana).</summary>
    public static bool VinDigitoVerificadorValido(string? valor)
    {
        var s = NormalizarVin(valor);
        if (s is null) return false;

        var soma = 0;
        for (var i = 0; i < 17; i++)
        {
            var v = ValorVin(s[i]);
            if (v < 0) return false;
            soma += v * PesosVin[i];
        }
        var resto = soma % 11;
        var esperado = resto == 10 ? 'X' : (char)('0' + resto);
        return s[8] == esperado;
    }

    private static int ValorVin(char c) => c switch
    {
        >= '0' and <= '9' => c - '0',
        'A' or 'J' => 1,
        'B' or 'K' or 'S' => 2,
        'C' or 'L' or 'T' => 3,
        'D' or 'M' or 'U' => 4,
        'E' or 'N' or 'V' => 5,
        'F' or 'W' => 6,
        'G' or 'P' or 'X' => 7,
        'H' or 'Y' => 8,
        'R' or 'Z' => 9,
        _ => -1,
    };

    private static bool TodosIguais(string s)
    {
        for (var i = 1; i < s.Length; i++) if (s[i] != s[0]) return false;
        return true;
    }
}
