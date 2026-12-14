using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Push;
using MareAuto.Infrastructure.Services.Security;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Configuração VAPID, cabeçalho <c>Authorization</c> e a carga que o <c>sw.js</c> recebe.
/// </summary>
public sealed class WebPushConfiguracaoTests
{
    private static (string Publica, string Privada, ECParameters Par) ParNovo()
    {
        using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var par = ecdsa.ExportParameters(true);
        var publica = new byte[65];
        publica[0] = 0x04;
        par.Q.X!.CopyTo(publica, 1);
        par.Q.Y!.CopyTo(publica, 33);
        return (Base64Url.Encode(publica), Base64Url.Encode(par.D!), par);
    }

    // ───────────────────────── configuração ─────────────────────────

    [Fact]
    public void Ambiente_vazio_nao_e_erro_push_fica_so_desligado()
    {
        // É o estado da máquina do desenvolvedor e do primeiro arranque: o sino tem de continuar
        // funcionando sem ninguém configurar nada.
        Assert.Null(ConfiguracaoDoWebPush.Conferir(null, null, "mailto:a@b.c"));
    }

    [Fact]
    public void Meia_configuracao_e_erro_com_o_nome_da_chave_que_falta()
    {
        var (publica, privada, _) = ParNovo();

        Assert.Contains(ConfiguracaoDoWebPush.ChavePrivadaCfg, ConfiguracaoDoWebPush.Conferir(publica, null, "mailto:a@b.c"));
        Assert.Contains(ConfiguracaoDoWebPush.ChavePublicaCfg, ConfiguracaoDoWebPush.Conferir(null, privada, "mailto:a@b.c"));
    }

    [Fact]
    public void Par_valido_passa()
    {
        var (publica, privada, _) = ParNovo();

        Assert.Null(ConfiguracaoDoWebPush.Conferir(publica, privada, "mailto:suporte@mareauto.site"));
        Assert.Null(ConfiguracaoDoWebPush.Conferir(publica, privada, "https://mareauto.site"));
    }

    [Theory]
    // Chave pública com 32 bytes: é o erro de quem copiou a privada nos dois campos.
    [InlineData(32, 32)]
    // Privada com 65: os dois campos trocados.
    [InlineData(65, 65)]
    public void Chave_com_tamanho_errado_e_recusada_com_o_tamanho_que_veio(int bytesPublica, int bytesPrivada)
    {
        var publica = new byte[bytesPublica];
        publica[0] = 0x04;

        var problema = ConfiguracaoDoWebPush.Conferir(
            Base64Url.Encode(publica), Base64Url.Encode(new byte[bytesPrivada]), "mailto:a@b.c");

        Assert.NotNull(problema);
    }

    [Fact]
    public void Chave_publica_sem_o_prefixo_0x04_e_recusada()
    {
        var publica = new byte[65]; // começa em 0x00: ponto comprimido ou lixo
        var (_, privada, _) = ParNovo();

        Assert.Contains("0x04", ConfiguracaoDoWebPush.Conferir(Base64Url.Encode(publica), privada, "mailto:a@b.c"));
    }

    [Fact]
    public void Subject_que_nao_e_mailto_nem_https_e_recusado()
    {
        var (publica, privada, _) = ParNovo();

        Assert.Contains(ConfiguracaoDoWebPush.ChaveSubjectCfg,
            ConfiguracaoDoWebPush.Conferir(publica, privada, "suporte@mareauto.site"));
    }

    // ───────────────────────── cabeçalho VAPID ─────────────────────────

    [Theory]
    [InlineData("https://fcm.googleapis.com/fcm/send/abc:123", "https://fcm.googleapis.com")]
    [InlineData("https://updates.push.services.mozilla.com/wpush/v2/gAAA", "https://updates.push.services.mozilla.com")]
    [InlineData("https://wns2-par02p.notify.windows.com/w/?token=Ab%2b", "https://wns2-par02p.notify.windows.com")]
    public void A_audiencia_e_so_a_origem_do_endpoint(string endpoint, string esperada)
    {
        // Mandar a URL inteira (com o caminho) é o erro clássico aqui, e o FCM responde 401 sem dizer
        // o porquê.
        Assert.Equal(esperada, CabecalhoVapid.Audiencia(endpoint));
    }

    [Fact]
    public void O_jwt_e_assinado_em_es256_e_confere_com_a_chave_publica()
    {
        var (publica, _, par) = ParNovo();
        var agora = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

        var jwt = CabecalhoVapid.Jwt("https://fcm.googleapis.com", "mailto:suporte@mareauto.site", par, agora);
        var partes = jwt.Split('.');

        Assert.Equal(3, partes.Length);

        var assinatura = Base64Url.Decode(partes[2]);
        // 64 bytes = r‖s cru (P1363). DER teria tamanho variável com 0x30 na frente, e é esse o
        // formato que o serviço de push recusa.
        Assert.Equal(64, assinatura.Length);

        var publicaBytes = Base64Url.Decode(publica);
        using var verificador = ECDsa.Create(new ECParameters
        {
            Curve = ECCurve.NamedCurves.nistP256,
            Q = new ECPoint { X = publicaBytes[1..33], Y = publicaBytes[33..65] },
        });
        Assert.True(verificador.VerifyData(
            Encoding.ASCII.GetBytes($"{partes[0]}.{partes[1]}"), assinatura,
            HashAlgorithmName.SHA256, DSASignatureFormat.IeeeP1363FixedFieldConcatenation));
    }

    [Fact]
    public void O_payload_do_jwt_traz_aud_exp_e_sub()
    {
        var (_, _, par) = ParNovo();
        var agora = DateTimeOffset.FromUnixTimeSeconds(1_800_000_000);

        var payload = CabecalhoVapid.Jwt("https://fcm.googleapis.com", "mailto:suporte@mareauto.site", par, agora).Split('.')[1];
        using var doc = JsonDocument.Parse(Base64Url.Decode(payload));

        Assert.Equal("https://fcm.googleapis.com", doc.RootElement.GetProperty("aud").GetString());
        Assert.Equal("mailto:suporte@mareauto.site", doc.RootElement.GetProperty("sub").GetString());
        // A RFC 8292 permite até 24 h; passar disso faz o serviço recusar o token.
        var exp = doc.RootElement.GetProperty("exp").GetInt64();
        Assert.Equal(agora.Add(CabecalhoVapid.Validade).ToUnixTimeSeconds(), exp);
        Assert.True(exp - agora.ToUnixTimeSeconds() <= 24 * 60 * 60);
    }

    // ───────────────────────── carga ─────────────────────────

    private static Notification Aviso(string titulo = "Veículo pronto", string corpo = "Fiesta ABC-1D23",
        string link = "/os/123", string dedupe = "chave") => new()
    {
        TenantId = Guid.CreateVersion7(),
        UserId = Guid.CreateVersion7(),
        EventKey = "service_order.ready",
        Title = titulo,
        Body = corpo,
        Link = link,
        DedupeKey = dedupe,
        Severity = NotificationSeverity.Warning,
    };

    [Fact]
    public void A_carga_leva_titulo_corpo_link_e_severidade_do_sino()
    {
        var carga = CargaDePush.De(Aviso());

        Assert.Equal("Veículo pronto", carga.Titulo);
        Assert.Equal("Fiesta ABC-1D23", carga.Corpo);
        Assert.Equal("/os/123", carga.Link);
        Assert.Equal("Warning", carga.Severidade);
    }

    [Fact]
    public void A_tag_e_a_dedupe_key_para_o_aviso_novo_substituir_o_anterior_da_mesma_coisa()
    {
        Assert.Equal("chave", CargaDePush.De(Aviso(dedupe: "chave")).Tag);
    }

    [Fact]
    public void Notificacao_sem_dedupe_key_cai_no_proprio_id()
    {
        var aviso = Aviso(dedupe: "");

        // Sem tag o Android EMPILHA: tag vazia agruparia avisos de coisas diferentes num só.
        Assert.Equal(aviso.Id.ToString(), CargaDePush.De(aviso).Tag);
    }

    [Fact]
    public void Texto_comprido_e_cortado_com_reticencias()
    {
        var carga = CargaDePush.De(Aviso(corpo: new string('a', 500)));

        Assert.Equal(CargaDePush.MaxDoCorpo, carga.Corpo.Length);
        Assert.EndsWith("…", carga.Corpo);
    }

    [Fact]
    public void Link_vazio_vira_a_tela_de_notificacoes()
    {
        // `Notification.Link` é obrigatório no domínio, mas linha antiga ou semeada pode vir sem — e
        // um clique que não leva a lugar nenhum é pior que levar à lista.
        Assert.Equal(CargaDePush.LinkPadrao, CargaDePush.De(Aviso(link: "  ")).Link);
    }

    [Fact]
    public void O_json_sai_com_acento_de_verdade_e_cabe_num_registro()
    {
        var json = CargaDePush.De(Aviso(titulo: "Orçamento aprovado")).ParaJson();

        Assert.Contains("Orçamento", json);
        Assert.True(Encoding.UTF8.GetByteCount(json) <= CriptografiaDeWebPush.MaximoDeConteudo);
    }
}
