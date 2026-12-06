using System.Text;

namespace MareAuto.Infrastructure.Services.Payments;

/// <summary>
/// Gerador de QR Code (ISO/IEC 18004) em SVG, feito aqui porque o PIX precisa do QR no backend
/// (INTEGRACOES §7) e o sistema não traz dependência nova para isso. Modo byte, nível de correção
/// M (sobra de leitura em tela de celular suja de graxa), versão escolhida pelo tamanho do payload,
/// máscara escolhida pela penalidade padrão da norma.
///
/// O SVG sai sem largura fixa (<c>viewBox</c> + <c>preserveAspectRatio</c>) e com
/// <c>shape-rendering="crispEdges"</c>: o front dimensiona por CSS e o print sai nítido.
/// </summary>
public static class QrCodeSvg
{
    public enum Correcao { L = 0, M = 1, Q = 2, H = 3 }

    /// <summary>Quiet zone de 4 módulos, exigida pela norma para o leitor achar o código.</summary>
    public const int ZonaSilenciosa = 4;

    /// <summary>Desenha o SVG do texto. Lança <see cref="ArgumentException"/> se não couber na versão 40.</summary>
    public static string Desenhar(string texto, Correcao correcao = Correcao.M, string corEscura = "#101828")
    {
        var qr = Gerar(texto, correcao);
        return ParaSvg(qr, corEscura);
    }

    // ───────────────────────── Matriz ─────────────────────────

    public sealed record Matriz(int Tamanho, bool[,] Modulos)
    {
        public bool Escuro(int x, int y) => Modulos[y, x];
    }

    public static Matriz Gerar(string texto, Correcao correcao = Correcao.M)
    {
        var dados = Encoding.UTF8.GetBytes(texto);
        var versao = EscolherVersao(dados.Length, correcao);
        var codewords = MontarCodewords(dados, versao, correcao);
        return Desenhar(versao, correcao, codewords);
    }

    private static int EscolherVersao(int bytes, Correcao ec)
    {
        for (var v = 1; v <= 40; v++)
        {
            var capacidadeBits = NumeroDeDataCodewords(v, ec) * 8;
            var necessario = 4 + (v <= 9 ? 8 : 16) + bytes * 8;
            if (necessario <= capacidadeBits) return v;
        }
        throw new ArgumentException("Texto grande demais para um QR Code (máximo da versão 40).", nameof(bytes));
    }

    // ───────────────────────── Bits e correção de erro ─────────────────────────

    private sealed class Bits
    {
        private readonly List<bool> _bits = new();
        public int Count => _bits.Count;
        public IReadOnlyList<bool> Lista => _bits;

        public void Add(int valor, int tamanho)
        {
            for (var i = tamanho - 1; i >= 0; i--) _bits.Add(((valor >> i) & 1) != 0);
        }

        public void Add(bool bit) => _bits.Add(bit);
    }

    private static byte[] MontarCodewords(byte[] dados, int versao, Correcao ec)
    {
        var total = NumeroDeDataCodewords(versao, ec);
        var bits = new Bits();
        bits.Add(0b0100, 4);                              // modo byte
        bits.Add(dados.Length, versao <= 9 ? 8 : 16);     // contador de caracteres
        foreach (var b in dados) bits.Add(b, 8);

        // Terminador (até 4 zeros) e preenchimento até fechar o byte.
        var capacidade = total * 8;
        for (var i = 0; i < 4 && bits.Count < capacidade; i++) bits.Add(false);
        while (bits.Count % 8 != 0) bits.Add(false);

        var dataCodewords = new byte[total];
        for (var i = 0; i < bits.Count; i++)
            if (bits.Lista[i]) dataCodewords[i / 8] |= (byte)(1 << (7 - i % 8));

        // Bytes de preenchimento alternados 0xEC/0x11, como manda a norma.
        for (int i = bits.Count / 8, alterna = 0; i < total; i++, alterna++)
            dataCodewords[i] = (byte)(alterna % 2 == 0 ? 0xEC : 0x11);

        return Intercalar(dataCodewords, versao, ec);
    }

    /// <summary>Divide em blocos, calcula o ECC Reed-Solomon de cada um e intercala (norma §8.6).</summary>
    private static byte[] Intercalar(byte[] dados, int versao, Correcao ec)
    {
        var blocos = BlocosDeCorrecao[(int)ec][versao];
        var eccPorBloco = EccPorBloco[(int)ec][versao];
        var totalCodewords = NumeroDeCodewordsCrus(versao) / 8;
        var blocosCurtos = blocos - totalCodewords % blocos;
        var tamanhoCurto = totalCodewords / blocos - eccPorBloco;

        var gerador = GerarPolinomio(eccPorBloco);
        var listaDados = new List<byte[]>();
        var listaEcc = new List<byte[]>();

        for (int i = 0, offset = 0; i < blocos; i++)
        {
            var tamanho = tamanhoCurto + (i < blocosCurtos ? 0 : 1);
            var bloco = dados[offset..(offset + tamanho)];
            offset += tamanho;
            listaDados.Add(bloco);
            listaEcc.Add(RestoReedSolomon(bloco, gerador));
        }

        var saida = new List<byte>(totalCodewords);
        var maiorDados = listaDados.Max(b => b.Length);
        for (var i = 0; i < maiorDados; i++)
            for (var b = 0; b < blocos; b++)
                if (i < listaDados[b].Length) saida.Add(listaDados[b][i]);

        for (var i = 0; i < eccPorBloco; i++)
            for (var b = 0; b < blocos; b++)
                saida.Add(listaEcc[b][i]);

        return saida.ToArray();
    }

    private static byte[] GerarPolinomio(int grau)
    {
        var resultado = new byte[grau];
        resultado[grau - 1] = 1;
        byte raiz = 1;
        for (var i = 0; i < grau; i++)
        {
            for (var j = 0; j < grau; j++)
            {
                resultado[j] = Multiplicar(resultado[j], raiz);
                if (j + 1 < grau) resultado[j] ^= resultado[j + 1];
            }
            raiz = Multiplicar(raiz, 2);
        }
        return resultado;
    }

    private static byte[] RestoReedSolomon(byte[] dados, byte[] gerador)
    {
        var resto = new byte[gerador.Length];
        foreach (var b in dados)
        {
            var fator = (byte)(b ^ resto[0]);
            Array.Copy(resto, 1, resto, 0, resto.Length - 1);
            resto[^1] = 0;
            for (var i = 0; i < resto.Length; i++) resto[i] ^= Multiplicar(gerador[i], fator);
        }
        return resto;
    }

    /// <summary>Multiplicação em GF(2^8) com polinômio primitivo 0x11D.</summary>
    private static byte Multiplicar(byte a, byte b)
    {
        var z = 0;
        for (var i = 7; i >= 0; i--)
        {
            z = (z << 1) ^ ((z >> 7) * 0x11D);
            z ^= ((b >> i) & 1) * a;
        }
        return (byte)z;
    }

    // ───────────────────────── Desenho ─────────────────────────

    private static Matriz Desenhar(int versao, Correcao ec, byte[] codewords)
    {
        var tamanho = versao * 4 + 17;
        var modulos = new bool[tamanho, tamanho];
        var funcao = new bool[tamanho, tamanho];

        DesenharPadroesDeFuncao(versao, ec, tamanho, modulos, funcao);
        DesenharCodewords(tamanho, codewords, modulos, funcao);

        // Escolhe a máscara de menor penalidade (norma §8.8.2).
        var melhor = 0;
        var menorPenalidade = int.MaxValue;
        for (var mascara = 0; mascara < 8; mascara++)
        {
            AplicarMascara(tamanho, mascara, modulos, funcao);
            DesenharFormato(versao, ec, mascara, tamanho, modulos, funcao);
            var p = Penalidade(tamanho, modulos);
            if (p < menorPenalidade) { menorPenalidade = p; melhor = mascara; }
            AplicarMascara(tamanho, mascara, modulos, funcao); // XOR de novo desfaz
        }
        AplicarMascara(tamanho, melhor, modulos, funcao);
        DesenharFormato(versao, ec, melhor, tamanho, modulos, funcao);

        return new Matriz(tamanho, modulos);
    }

    private static void DesenharPadroesDeFuncao(int versao, Correcao ec, int tamanho, bool[,] m, bool[,] f)
    {
        // Timing patterns.
        for (var i = 0; i < tamanho; i++)
        {
            Definir(m, f, 6, i, i % 2 == 0);
            Definir(m, f, i, 6, i % 2 == 0);
        }

        // Finder patterns + separadores.
        DesenharFinder(m, f, 3, 3, tamanho);
        DesenharFinder(m, f, tamanho - 4, 3, tamanho);
        DesenharFinder(m, f, 3, tamanho - 4, tamanho);

        // Alignment patterns.
        var pos = PosicoesDeAlinhamento(versao);
        for (var i = 0; i < pos.Count; i++)
            for (var j = 0; j < pos.Count; j++)
            {
                // Os três cantos são ocupados pelos finders.
                if ((i == 0 && j == 0) || (i == 0 && j == pos.Count - 1) || (i == pos.Count - 1 && j == 0)) continue;
                DesenharAlinhamento(m, f, pos[i], pos[j]);
            }

        DesenharFormato(versao, ec, 0, tamanho, m, f);   // marca as posições como função
        DesenharVersao(versao, tamanho, m, f);
    }

    private static void DesenharFinder(bool[,] m, bool[,] f, int cx, int cy, int tamanho)
    {
        for (var dy = -4; dy <= 4; dy++)
            for (var dx = -4; dx <= 4; dx++)
            {
                var dist = Math.Max(Math.Abs(dx), Math.Abs(dy));
                int x = cx + dx, y = cy + dy;
                if (x < 0 || x >= tamanho || y < 0 || y >= tamanho) continue;
                Definir(m, f, x, y, dist != 2 && dist != 4);
            }
    }

    private static void DesenharAlinhamento(bool[,] m, bool[,] f, int cx, int cy)
    {
        for (var dy = -2; dy <= 2; dy++)
            for (var dx = -2; dx <= 2; dx++)
                Definir(m, f, cx + dx, cy + dy, Math.Max(Math.Abs(dx), Math.Abs(dy)) != 1);
    }

    private static void DesenharFormato(int versao, Correcao ec, int mascara, int tamanho, bool[,] m, bool[,] f)
    {
        var dados = (BitsDeNivel((int)ec) << 3) | mascara;
        var resto = dados;
        for (var i = 0; i < 10; i++) resto = (resto << 1) ^ ((resto >> 9) * 0x537);
        var bits = ((dados << 10) | resto) ^ 0x5412;

        for (var i = 0; i <= 5; i++) Definir(m, f, 8, i, Bit(bits, i));
        Definir(m, f, 8, 7, Bit(bits, 6));
        Definir(m, f, 8, 8, Bit(bits, 7));
        Definir(m, f, 7, 8, Bit(bits, 8));
        for (var i = 9; i < 15; i++) Definir(m, f, 14 - i, 8, Bit(bits, i));

        for (var i = 0; i < 8; i++) Definir(m, f, tamanho - 1 - i, 8, Bit(bits, i));
        for (var i = 8; i < 15; i++) Definir(m, f, 8, tamanho - 15 + i, Bit(bits, i));
        Definir(m, f, 8, tamanho - 8, true);  // módulo escuro fixo
    }

    private static void DesenharVersao(int versao, int tamanho, bool[,] m, bool[,] f)
    {
        if (versao < 7) return;
        var resto = versao;
        for (var i = 0; i < 12; i++) resto = (resto << 1) ^ ((resto >> 11) * 0x1F25);
        var bits = (versao << 12) | resto;

        for (var i = 0; i < 18; i++)
        {
            var bit = Bit(bits, i);
            int a = tamanho - 11 + i % 3, b = i / 3;
            Definir(m, f, a, b, bit);
            Definir(m, f, b, a, bit);
        }
    }

    private static void DesenharCodewords(int tamanho, byte[] codewords, bool[,] m, bool[,] f)
    {
        var i = 0;
        for (var direita = tamanho - 1; direita >= 1; direita -= 2)
        {
            if (direita == 6) direita = 5;  // a coluna 6 é timing pattern
            for (var passo = 0; passo < tamanho; passo++)
                for (var j = 0; j < 2; j++)
                {
                    var x = direita - j;
                    var paraCima = ((direita + 1) & 2) == 0;
                    var y = paraCima ? tamanho - 1 - passo : passo;
                    if (f[y, x] || i >= codewords.Length * 8) continue;
                    m[y, x] = ((codewords[i >> 3] >> (7 - (i & 7))) & 1) != 0;
                    i++;
                }
        }
    }

    private static void AplicarMascara(int tamanho, int mascara, bool[,] m, bool[,] f)
    {
        for (var y = 0; y < tamanho; y++)
            for (var x = 0; x < tamanho; x++)
            {
                if (f[y, x]) continue;
                var inverte = mascara switch
                {
                    0 => (x + y) % 2 == 0,
                    1 => y % 2 == 0,
                    2 => x % 3 == 0,
                    3 => (x + y) % 3 == 0,
                    4 => (y / 2 + x / 3) % 2 == 0,
                    5 => x * y % 2 + x * y % 3 == 0,
                    6 => (x * y % 2 + x * y % 3) % 2 == 0,
                    _ => ((x + y) % 2 + x * y % 3) % 2 == 0,
                };
                if (inverte) m[y, x] = !m[y, x];
            }
    }

    /// <summary>Penalidades da norma §8.8.2 (sequências, blocos 2×2, padrões falsos, desequilíbrio).</summary>
    private static int Penalidade(int tamanho, bool[,] m)
    {
        var total = 0;

        for (var y = 0; y < tamanho; y++)
        {
            total += PenalidadeDeLinha(tamanho, i => m[y, i]);
            total += PenalidadeDeLinha(tamanho, i => m[i, y]);
        }

        for (var y = 0; y < tamanho - 1; y++)
            for (var x = 0; x < tamanho - 1; x++)
                if (m[y, x] == m[y, x + 1] && m[y, x] == m[y + 1, x] && m[y, x] == m[y + 1, x + 1])
                    total += 3;

        var escuros = 0;
        for (var y = 0; y < tamanho; y++)
            for (var x = 0; x < tamanho; x++)
                if (m[y, x]) escuros++;

        var proporcao = escuros * 100 / (tamanho * tamanho);
        total += Math.Abs(proporcao - 50) / 5 * 10;
        return total;
    }

    private static int PenalidadeDeLinha(int tamanho, Func<int, bool> ler)
    {
        var total = 0;
        var cor = ler(0);
        var sequencia = 1;
        var ultimos = new List<int>();

        for (var i = 1; i < tamanho; i++)
        {
            if (ler(i) == cor) { sequencia++; continue; }
            if (sequencia >= 5) total += 3 + (sequencia - 5);
            ultimos.Add(sequencia);
            cor = ler(i);
            sequencia = 1;
        }
        if (sequencia >= 5) total += 3 + (sequencia - 5);
        ultimos.Add(sequencia);

        // Padrão 1:1:3:1:1 (parece um finder) — 40 pontos cada.
        for (var i = 0; i + 4 < ultimos.Count; i++)
        {
            var (a, b, c, d, e) = (ultimos[i], ultimos[i + 1], ultimos[i + 2], ultimos[i + 3], ultimos[i + 4]);
            if (a == b && b == d && d == e && c == 3 * a) total += 40;
        }

        return total;
    }

    private static void Definir(bool[,] m, bool[,] f, int x, int y, bool escuro)
    {
        if (x < 0 || y < 0 || y >= m.GetLength(0) || x >= m.GetLength(1)) return;
        m[y, x] = escuro;
        f[y, x] = true;
    }

    private static bool Bit(int valor, int i) => ((valor >> i) & 1) != 0;

    private static int BitsDeNivel(int ec) => ec switch { 0 => 1, 1 => 0, 2 => 3, _ => 2 };

    private static List<int> PosicoesDeAlinhamento(int versao)
    {
        if (versao == 1) return [];
        var quantidade = versao / 7 + 2;
        var passo = versao == 32 ? 26 : (versao * 4 + quantidade * 2 + 1) / (quantidade * 2 - 2) * 2;
        var pos = new List<int> { 6 };
        for (var p = versao * 4 + 10; pos.Count < quantidade; p -= passo) pos.Insert(1, p);
        return pos;
    }

    // ───────────────────────── SVG ─────────────────────────

    private static string ParaSvg(Matriz qr, string corEscura)
    {
        var lado = qr.Tamanho + ZonaSilenciosa * 2;
        var sb = new StringBuilder(2048);
        sb.Append($"<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 {lado} {lado}\" ")
          .Append("shape-rendering=\"crispEdges\" preserveAspectRatio=\"xMidYMid meet\" role=\"img\" ")
          .Append("aria-label=\"QR Code do PIX\">")
          .Append($"<rect width=\"{lado}\" height=\"{lado}\" fill=\"#ffffff\"/>")
          .Append($"<path fill=\"{corEscura}\" d=\"");

        // Um único <path> com um "M x y h n v1 h-n z" por sequência horizontal: SVG pequeno e rápido.
        for (var y = 0; y < qr.Tamanho; y++)
        {
            var x = 0;
            while (x < qr.Tamanho)
            {
                if (!qr.Escuro(x, y)) { x++; continue; }
                var inicio = x;
                while (x < qr.Tamanho && qr.Escuro(x, y)) x++;
                var largura = x - inicio;
                sb.Append($"M{inicio + ZonaSilenciosa} {y + ZonaSilenciosa}h{largura}v1h-{largura}z");
            }
        }

        return sb.Append("\"/></svg>").ToString();
    }

    // ───────────────────────── Tabelas da norma ─────────────────────────

    private static int NumeroDeCodewordsCrus(int versao)
    {
        var resultado = (16 * versao + 128) * versao + 64;
        if (versao >= 2)
        {
            var alinhamentos = versao / 7 + 2;
            resultado -= (25 * alinhamentos - 10) * alinhamentos - 55;
            if (versao >= 7) resultado -= 36;
        }
        return resultado;
    }

    private static int NumeroDeDataCodewords(int versao, Correcao ec) =>
        NumeroDeCodewordsCrus(versao) / 8 - EccPorBloco[(int)ec][versao] * BlocosDeCorrecao[(int)ec][versao];

    /// <summary>Codewords de correção por bloco, por nível (L, M, Q, H) e versão 1–40.</summary>
    private static readonly int[][] EccPorBloco =
    [
        [-1, 7, 10, 15, 20, 26, 18, 20, 24, 30, 18, 20, 24, 26, 30, 22, 24, 28, 30, 28, 28, 28, 28, 30, 30, 26, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30],
        [-1, 10, 16, 26, 18, 24, 16, 18, 22, 22, 26, 30, 22, 22, 24, 24, 28, 28, 26, 26, 26, 26, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28, 28],
        [-1, 13, 22, 18, 26, 18, 24, 18, 22, 20, 24, 28, 26, 24, 20, 30, 24, 28, 28, 26, 30, 28, 30, 30, 30, 30, 28, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30],
        [-1, 17, 28, 22, 16, 22, 28, 26, 26, 24, 28, 24, 28, 22, 24, 24, 30, 28, 28, 26, 28, 30, 24, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30, 30],
    ];

    /// <summary>Quantidade de blocos de correção, por nível e versão 1–40.</summary>
    private static readonly int[][] BlocosDeCorrecao =
    [
        [-1, 1, 1, 1, 1, 1, 2, 2, 2, 2, 4, 4, 4, 4, 4, 6, 6, 6, 6, 7, 8, 8, 9, 9, 10, 12, 12, 12, 13, 14, 15, 16, 17, 18, 19, 19, 20, 21, 22, 24, 25],
        [-1, 1, 1, 1, 2, 2, 4, 4, 4, 5, 5, 5, 8, 9, 9, 10, 10, 11, 13, 14, 16, 17, 17, 18, 20, 21, 23, 25, 26, 28, 29, 31, 33, 35, 37, 38, 40, 43, 45, 47, 49],
        [-1, 1, 1, 2, 2, 4, 4, 6, 6, 8, 8, 8, 10, 12, 16, 12, 17, 16, 18, 21, 20, 23, 23, 25, 27, 29, 34, 34, 35, 38, 40, 43, 45, 48, 51, 53, 56, 59, 62, 65, 68],
        [-1, 1, 1, 2, 4, 4, 4, 5, 6, 8, 8, 11, 11, 16, 16, 18, 16, 19, 21, 25, 25, 25, 34, 30, 32, 35, 37, 40, 42, 45, 48, 51, 54, 57, 60, 63, 66, 70, 74, 77, 81],
    ];
}
