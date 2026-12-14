using System.Security.Cryptography;
using System.Text;
using MareAuto.Infrastructure.Services.Push;
using MareAuto.Infrastructure.Services.Security;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// A criptografia do corpo do push (RFC 8188 + RFC 8291).
///
/// <para>
/// O teste que importa é o PRIMEIRO: o vetor de exemplo da própria RFC 8291 §5. Um teste de ida e
/// volta (cifrar e decifrar com este mesmo código) passaria com a ordem das chaves trocada no
/// <c>info</c> do HKDF ou com o <c>info</c> escrito errado — e o sintoma em produção seria o pior
/// possível: o serviço de push aceita a mensagem, responde 201, e o aparelho simplesmente não mostra
/// nada. Batendo byte a byte com a RFC, o que se prova é que um NAVEGADOR consegue abrir.
/// </para>
/// </summary>
public sealed class WebPushCriptografiaTests
{
    // Valores do vetor de exemplo da RFC 8291 §5.
    private const string TextoClaro = "When I grow up, I want to be a watermelon";
    private const string ChaveDoNavegador = "BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4";
    private const string SegredoDoNavegador = "BTBZMqHH6r4Tts7J_aSIgg";
    private const string PublicaDoRemetente = "BP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PBru3jl7A8";
    private const string PrivadaDoRemetente = "yfWPiYE-n46HLnH0KqZOF1fJJU3MYrct3AELtAQ-oRw";
    private const string Sal = "DGv6ra1nlYgDCS1FRnbzlw";
    private const string CorpoEsperado =
        "DGv6ra1nlYgDCS1FRnbzlwAAEABBBP4z9KsN6nGRTbVYI_c7VJSPQTBtkgcy27mlmlMoZIIgDll6e3vCYLocInmYWAmS6TlzAC8wEqKK6PB" +
        "ru3jl7A_yl95bQpu6cVPTpK4Mqgkf1CXztLVBSt2Ks3oZwbuwXPXLWyouBWLVWGNWQexSgSxsj_Qulcy4a-fN";

    [Fact]
    public void Reproduz_byte_a_byte_o_vetor_de_exemplo_da_rfc_8291()
    {
        using var remetente = CriptografiaDeWebPush.Efemero(
            Base64Url.Decode(PublicaDoRemetente), Base64Url.Decode(PrivadaDoRemetente));

        var corpo = CriptografiaDeWebPush.Cifrar(
            Encoding.UTF8.GetBytes(TextoClaro),
            Base64Url.Decode(ChaveDoNavegador),
            Base64Url.Decode(SegredoDoNavegador),
            Base64Url.Decode(Sal),
            remetente);

        Assert.Equal(CorpoEsperado, Base64Url.Encode(corpo));
    }

    [Fact]
    public void O_cabecalho_traz_sal_tamanho_de_registro_e_a_chave_efemera()
    {
        var corpo = CriptografiaDeWebPush.Cifrar("oi"u8, ChaveDoNavegador, SegredoDoNavegador);

        // sal(16) ‖ rs(4) ‖ idlen(1) ‖ chave(65) ‖ cifra. Sem este desenho o navegador não acha a
        // chave efêmera e nem tenta decifrar.
        Assert.Equal(new byte[] { 0, 0, 0x10, 0 }, corpo[16..20]);
        Assert.Equal(65, corpo[20]);
        Assert.Equal(0x04, corpo[21]);
        // 2 bytes de texto + delimitador + tag de 16.
        Assert.Equal(16 + 4 + 1 + 65 + 3 + 16, corpo.Length);
    }

    [Fact]
    public void Cada_envio_usa_sal_e_chave_efemera_novos()
    {
        var um = CriptografiaDeWebPush.Cifrar("oi"u8, ChaveDoNavegador, SegredoDoNavegador);
        var outro = CriptografiaDeWebPush.Cifrar("oi"u8, ChaveDoNavegador, SegredoDoNavegador);

        // Reusar sal + chave efêmera reusaria a chave E o nonce do AES-GCM, que é a falha que quebra
        // o GCM por inteiro. Dois corpos iguais para o mesmo texto seriam o sinal disso.
        Assert.NotEqual(Base64Url.Encode(um), Base64Url.Encode(outro));
    }

    [Fact]
    public void Chave_do_navegador_fora_do_formato_e_recusada_na_hora()
    {
        var torta = Base64Url.Encode(RandomNumberGenerator.GetBytes(32));

        Assert.Throws<ArgumentException>(() =>
            CriptografiaDeWebPush.Cifrar("oi"u8, torta, SegredoDoNavegador));
    }

    [Fact]
    public void Conteudo_maior_que_um_registro_e_recusado()
    {
        var grande = new byte[CriptografiaDeWebPush.MaximoDeConteudo + 1];

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            CriptografiaDeWebPush.Cifrar(grande, ChaveDoNavegador, SegredoDoNavegador));
    }
}
