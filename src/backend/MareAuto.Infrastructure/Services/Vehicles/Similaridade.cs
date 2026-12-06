namespace MareAuto.Infrastructure.Services.Vehicles;

/// <summary>
/// Jaro-Winkler para casar o nome do modelo que o provedor de placa devolve ("CIVIC LXL") com o nome
/// da FIPE ("Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.") — INTEGRACOES §4 pede ≥ 0,85 nos 2 primeiros
/// tokens. Escolhido por ser tolerante a abreviação e a prefixo igual, que é exatamente o caso aqui.
/// </summary>
public static class Similaridade
{
    public static double JaroWinkler(string? a, string? b, double peso = 0.1)
    {
        var jaro = Jaro(a, b);
        if (jaro <= 0.7) return jaro;

        var prefixo = 0;
        var limite = Math.Min(4, Math.Min(a!.Length, b!.Length));
        while (prefixo < limite && a[prefixo] == b[prefixo]) prefixo++;

        return jaro + prefixo * peso * (1 - jaro);
    }

    public static double Jaro(string? a, string? b)
    {
        if (string.IsNullOrEmpty(a) || string.IsNullOrEmpty(b)) return 0;
        if (a == b) return 1;

        var janela = Math.Max(0, Math.Max(a.Length, b.Length) / 2 - 1);
        var usadoA = new bool[a.Length];
        var usadoB = new bool[b.Length];

        var casados = 0;
        for (var i = 0; i < a.Length; i++)
        {
            var inicio = Math.Max(0, i - janela);
            var fim = Math.Min(b.Length - 1, i + janela);
            for (var j = inicio; j <= fim; j++)
            {
                if (usadoB[j] || a[i] != b[j]) continue;
                usadoA[i] = usadoB[j] = true;
                casados++;
                break;
            }
        }
        if (casados == 0) return 0;

        // Transposições: pares casados fora de ordem contam meio erro cada.
        var transposicoes = 0;
        var k = 0;
        for (var i = 0; i < a.Length; i++)
        {
            if (!usadoA[i]) continue;
            while (!usadoB[k]) k++;
            if (a[i] != b[k]) transposicoes++;
            k++;
        }

        var m = (double)casados;
        return (m / a.Length + m / b.Length + (m - transposicoes / 2.0) / m) / 3.0;
    }
}
