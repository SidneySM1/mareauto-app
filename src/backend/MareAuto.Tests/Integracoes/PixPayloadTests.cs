using MareAuto.Infrastructure.Services.Payments;

namespace MareAuto.Tests.Integracoes;

/// <summary>BR Code estático com CRC16 válido (INTEGRACOES §7 e §12) e o QR em SVG.</summary>
public sealed class PixPayloadTests
{
    private static readonly PixDados Dados = new("rubens@mareauto.site", "MARE AUTO DEMO", "FORTALEZA");

    [Fact]
    public void Br_code_tem_crc_valido()
    {
        var brCode = PixPayloadBuilder.MontarBrCode(Dados, 189.90m, "OS1234");

        Assert.True(PixPayloadBuilder.CrcValido(brCode));
        Assert.StartsWith("000201", brCode);
        Assert.Contains("br.gov.bcb.pix", brCode);
        Assert.Contains("5303986", brCode);     // moeda BRL
        Assert.Contains("5802BR", brCode);
        Assert.Contains("5406189.90", brCode);   // campo 54, comprimento 06, "189.90"
    }

    [Fact]
    public void Crc_muda_quando_um_caractere_muda()
    {
        var brCode = PixPayloadBuilder.MontarBrCode(Dados, 10m, "A");
        var adulterado = brCode[..^5] + (brCode[^5] == '0' ? '1' : '0') + brCode[^4..];

        Assert.False(PixPayloadBuilder.CrcValido(adulterado));
    }

    [Fact]
    public void Sem_valor_o_campo_54_nao_entra_entre_a_moeda_e_o_pais()
    {
        var brCode = PixPayloadBuilder.MontarBrCode(Dados, null, null);

        // Entre "5303986" (moeda) e "5802BR" (país) não deve sobrar nada quando não há valor.
        var inicio = brCode.IndexOf("5303986", StringComparison.Ordinal) + "5303986".Length;
        var fim = brCode.IndexOf("5802BR", StringComparison.Ordinal);
        Assert.Equal(string.Empty, brCode[inicio..fim]);
        Assert.True(PixPayloadBuilder.CrcValido(brCode));
    }

    [Fact]
    public void Gerar_com_valor_desligado_ignora_o_valor()
    {
        var semValor = PixPayloadBuilder.MontarBrCode(Dados with { GerarComValor = false }, 55m, null);
        var comValor = PixPayloadBuilder.MontarBrCode(Dados, 55m, null);

        Assert.NotEqual(semValor, comValor);
        Assert.Contains("540555.00", comValor);
        Assert.DoesNotContain("540555.00", semValor);
        Assert.True(PixPayloadBuilder.CrcValido(semValor));
    }

    [Fact]
    public void Txid_ausente_vira_tres_asteriscos()
    {
        var brCode = PixPayloadBuilder.MontarBrCode(Dados, null, null);
        Assert.Contains("62070503***", brCode);
    }

    [Fact]
    public void Nome_sem_acento_em_caixa_alta_e_cortado_em_25()
    {
        var brCode = PixPayloadBuilder.MontarBrCode(
            new PixDados("x@y.com", "Oficina do Zé Açaí Automóveis Ltda", "São José dos Campos"), null, null);

        Assert.Contains("OFICINA DO ZE ACAI AUTOMO", brCode);     // 25 chars, sem acento
        Assert.Contains("SAO JOSE DOS CA", brCode);               // cidade cortada em 15
        Assert.True(PixPayloadBuilder.CrcValido(brCode));
    }

    [Fact]
    public void Configuracao_incompleta_nao_gera_payload()
    {
        var builder = new PixPayloadBuilder();

        Assert.Null(builder.Montar(new PixDados(null, "X", "Y")));
        Assert.Null(builder.Montar(new PixDados("k", null, "Y")));
        Assert.Null(builder.Montar(new PixDados("k", "X", null)));
        Assert.NotNull(builder.Montar(new PixDados("k", "X", "Y")));
    }

    [Fact]
    public void Montar_devolve_copia_e_cola_mais_qr_svg()
    {
        var payload = new PixPayloadBuilder().Montar(Dados, 42.50m, "OS99");

        Assert.NotNull(payload);
        Assert.True(PixPayloadBuilder.CrcValido(payload.CopiaECola));
        Assert.StartsWith("<svg", payload.QrSvg);
        Assert.Contains("viewBox", payload.QrSvg);
        Assert.Contains("</svg>", payload.QrSvg);
    }

    [Fact]
    public void Crc16_conhecido_do_manual_do_bcb()
    {
        // "123456789" com CRC16-CCITT (init 0xFFFF, poly 0x1021) = 29B1.
        Assert.Equal("29B1", PixPayloadBuilder.Crc16("123456789"));
    }

    [Fact]
    public void Campo_tlv_tem_comprimento_em_dois_digitos()
    {
        Assert.Equal("0002BR", PixPayloadBuilder.Campo("00", "BR"));
        Assert.Equal("5913MARE AUTO LTD", PixPayloadBuilder.Campo("59", "MARE AUTO LTD"));
    }

    // ── QR Code ─────────────────────────────────────────────────────────────

    [Fact]
    public void Qr_gera_matriz_quadrada_com_os_tres_finders()
    {
        var qr = QrCodeSvg.Gerar(PixPayloadBuilder.MontarBrCode(Dados, 100m, "OS1"));

        Assert.True(qr.Tamanho >= 21);
        Assert.Equal(0, (qr.Tamanho - 21) % 4);     // 21 + 4*(versão-1)

        // Centro de cada finder é escuro e o anel ao redor é claro.
        foreach (var (cx, cy) in new[] { (3, 3), (qr.Tamanho - 4, 3), (3, qr.Tamanho - 4) })
        {
            Assert.True(qr.Escuro(cx, cy));
            Assert.False(qr.Escuro(cx + 2, cy));
        }
    }

    [Fact]
    public void Qr_tem_quiet_zone_de_quatro_modulos_no_svg()
    {
        var qr = QrCodeSvg.Gerar("teste");
        var svg = QrCodeSvg.Desenhar("teste");

        Assert.Contains($"viewBox=\"0 0 {qr.Tamanho + 8} {qr.Tamanho + 8}\"", svg);
    }

    [Fact]
    public void Qr_cresce_de_versao_conforme_o_texto()
    {
        var curto = QrCodeSvg.Gerar("ok");
        var longo = QrCodeSvg.Gerar(new string('A', 300));

        Assert.True(longo.Tamanho > curto.Tamanho);
    }
}
