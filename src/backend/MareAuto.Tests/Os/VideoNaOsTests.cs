using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Media;
using MareAuto.Infrastructure.Services.ServiceOrders;
using MareAuto.Infrastructure.Services.Vehicles;

namespace MareAuto.Tests.Os;

/// <summary>
/// VÍDEO NA OS — a aba "Fotos" virou "Mídia" em 13/12/2026, a pedido do dono.
///
/// <para>
/// O que estava quebrado antes: o servidor só aceitava <c>video/mp4</c> e o seletor da tela só
/// pedia <c>image/*</c>. Na prática não dava para pôr vídeo nenhum — e se o <c>accept</c> fosse
/// trocado sozinho, o iPhone seria recusado na cara do mecânico, porque no ajuste "Alta Eficiência"
/// (padrão da Apple há anos) ele grava <c>.mov</c> com HEVC.
/// </para>
///
/// <para>
/// Este arquivo tranca as decisões que doem se afrouxarem: o que o servidor aceita, o que o ffmpeg
/// recebe de argumento, quando vale trocar o arquivo, quando um vídeo sai da fila de conversão, e
/// a regra que impede um VÍDEO de virar o retrato do carro.
/// </para>
/// </summary>
public sealed class VideoNaOsTests
{
    // ── O que entra ────────────────────────────────────────────────────────

    [Theory]
    [InlineData("video/mp4")]
    [InlineData("video/quicktime")] // iPhone
    [InlineData("video/webm")] // gravação do próprio navegador
    [InlineData("video/3gpp")] // Android antigo
    public void O_servidor_aceita_o_que_o_celular_grava(string tipo)
    {
        // Só `video/mp4` recusava o iPhone na porta. Aceitar e normalizar no servidor é o oposto
        // de exigir que a oficina saiba de codec.
        Assert.Contains(tipo, AttachmentService.TiposAceitos);
    }

    [Fact]
    public void Executavel_continua_recusado()
    {
        // A lista é de permissão, não de bloqueio — mas vale afirmar que ela ainda é fechada.
        Assert.DoesNotContain("application/x-msdownload", AttachmentService.TiposAceitos);
        Assert.DoesNotContain("text/html", AttachmentService.TiposAceitos);
    }

    [Theory]
    [InlineData("video/mp4", true)]
    [InlineData("video/quicktime", true)]
    [InlineData("VIDEO/MP4", true)] // o cabeçalho vem como o navegador quis
    [InlineData("image/jpeg", false)]
    [InlineData("application/pdf", false)]
    [InlineData(null, false)]
    public void Saber_se_e_video_nao_depende_de_caixa_nem_de_nulo(string? tipo, bool esperado)
    {
        // É esta resposta que decide o TETO de tamanho. Errar aqui ou recusa todo vídeo (teto de
        // foto) ou deixa entrar foto de 150 MB.
        Assert.Equal(esperado, AttachmentService.EhVideo(tipo));
    }

    // ── O ffmpeg ───────────────────────────────────────────────────────────

    [Fact]
    public void A_conversao_joga_fora_o_metadado_do_arquivo_original()
    {
        // `-map_metadata -1` tira a GEOLOCALIZAÇÃO que o celular grava junto. O vídeo vai para a
        // página pública do cliente; mandar a coordenada de onde se filmou seria vazamento
        // silencioso — ninguém olharia um vídeo desconfiando disso.
        var args = ConversorDeVideo.Argumentos("/tmp/e.mov", "/tmp/s.mp4", 720);

        var i = Array.IndexOf(args, "-map_metadata");
        Assert.True(i >= 0, "o conversor precisa limpar o metadado do original");
        Assert.Equal("-1", args[i + 1]);
    }

    [Fact]
    public void A_escala_so_reduz_e_mantem_a_largura_par()
    {
        // `-2` deixa o ffmpeg escolher a largura mantendo a proporção E a paridade: o H.264 exige
        // dimensão par, e largura ímpar faz o ffmpeg abortar no meio.
        // `min(altura, ih)` nunca AMPLIA: vídeo de 480p gravado por aparelho velho sairia borrado
        // e maior se fosse esticado para 720.
        var args = ConversorDeVideo.Argumentos("/tmp/e.mov", "/tmp/s.mp4", 720);

        var filtro = args[Array.IndexOf(args, "-vf") + 1];
        Assert.Contains("scale=-2:", filtro);
        Assert.Contains("min(720,ih)", filtro);
    }

    [Fact]
    public void O_video_sai_tocavel_em_qualquer_aparelho_e_comeca_a_tocar_antes_de_baixar()
    {
        var args = ConversorDeVideo.Argumentos("/tmp/e.mov", "/tmp/s.mp4", 720);

        // H.264 + yuv420p é o par que toca em tudo que a oficina usa. HEVC é justamente o que
        // estamos saindo.
        Assert.Equal("libx264", args[Array.IndexOf(args, "-c:v") + 1]);
        Assert.Equal("yuv420p", args[Array.IndexOf(args, "-pix_fmt") + 1]);

        // Sem `+faststart` o índice fica no FIM do arquivo e o vídeo só começa depois de baixar
        // inteiro. No 4G do pátio isso parece travamento, não espera.
        Assert.Equal("+faststart", args[Array.IndexOf(args, "-movflags") + 1]);
    }

    [Fact]
    public void O_audio_sobrevive_a_conversao()
    {
        // O barulho é METADE do diagnóstico: "ouve esse tec-tec quando acelera". Um conversor que
        // mudasse para `-an` mataria o motivo de o vídeo existir, sem erro nenhum aparecer.
        var args = ConversorDeVideo.Argumentos("/tmp/e.mov", "/tmp/s.mp4", 720);

        Assert.DoesNotContain("-an", args);
        Assert.Equal("aac", args[Array.IndexOf(args, "-c:a") + 1]);
    }

    [Fact]
    public void A_entrada_e_a_saida_vao_para_onde_foram_pedidas()
    {
        var args = ConversorDeVideo.Argumentos("/tmp/entrada.mov", "/tmp/saida.mp4", 720);

        Assert.Equal("/tmp/entrada.mov", args[Array.IndexOf(args, "-i") + 1]);
        // A saída é o ÚLTIMO argumento; o ffmpeg a lê por posição.
        Assert.Equal("/tmp/saida.mp4", args[^1]);
    }

    // ── Trocar ou não trocar ───────────────────────────────────────────────

    [Fact]
    public void So_troca_o_arquivo_quando_o_convertido_fica_menor()
    {
        // Vídeo já comprimido em 720p re-codificado pode sair MAIOR. Trocar nesse caso seria o
        // conversor piorando o que recebeu: perde qualidade e ganha bytes.
        Assert.True(ConversorDeVideo.ValeTrocar(50_000_000, 7_000_000));
        Assert.False(ConversorDeVideo.ValeTrocar(7_000_000, 9_000_000));
        Assert.False(ConversorDeVideo.ValeTrocar(7_000_000, 7_000_000));
    }

    [Fact]
    public void Arquivo_convertido_vazio_nunca_substitui_o_original()
    {
        // Zero byte é o ffmpeg tendo saído mal sem dizer. Trocar aqui apagaria o vídeo do cliente.
        Assert.False(ConversorDeVideo.ValeTrocar(50_000_000, 0));
    }

    // ── A fila de conversão ────────────────────────────────────────────────

    private static Attachment Video(int tentativas = 0, DateTime? convertido = null,
        UploadStatus situacao = UploadStatus.Uploaded, DateTime? apagado = null) => new()
        {
            Kind = AttachmentKind.Video,
            UploadStatus = situacao,
            TranscodeAttempts = tentativas,
            TranscodedAt = convertido,
            DeletedAt = apagado,
        };

    [Fact]
    public void Video_recem_enviado_entra_na_fila()
    {
        Assert.True(Video().EsperaConversao);
    }

    [Fact]
    public void Foto_nunca_entra_na_fila_de_conversao()
    {
        // O worker varre a tabela que mais cresce no produto; foto entrando aqui seria trabalho
        // infinito para nada.
        Assert.False(new Attachment { Kind = AttachmentKind.Photo }.EsperaConversao);
    }

    [Fact]
    public void Video_ainda_subindo_espera_a_vez()
    {
        // `Pending` é o id reservado pelo wizard antes de o arquivo chegar: converter agora seria
        // converter o nada.
        Assert.False(Video(situacao: UploadStatus.Pending).EsperaConversao);
    }

    [Fact]
    public void Video_ja_convertido_sai_da_fila()
    {
        Assert.False(Video(convertido: DateTime.UtcNow).EsperaConversao);
    }

    [Fact]
    public void Video_apagado_sai_da_fila()
    {
        Assert.False(Video(apagado: DateTime.UtcNow).EsperaConversao);
    }

    [Fact]
    public void Depois_de_tres_tentativas_o_video_sai_da_fila_e_continua_valendo()
    {
        // ESTA É A REGRA QUE PROTEGE O CLIENTE. Vídeo que o ffmpeg não abre não melhora na quarta
        // tentativa, e insistir prenderia a fila atrás dele para sempre. Sair da fila NÃO é perder:
        // o arquivo original segue no storage e a tela o entrega como veio.
        Assert.True(Video(tentativas: 2).EsperaConversao);
        Assert.False(Video(tentativas: 3).EsperaConversao);
        Assert.Equal(3, Attachment.MaximoDeTentativasDeConversao);
    }

    // ── O retrato do carro ─────────────────────────────────────────────────

    private static FotoDoVeiculo.Candidata Candidata(AttachmentKind tipo, PhotoSlot? slot, int minutos) =>
        new(Guid.CreateVersion7(), "chave/x.bin", slot, Guid.Empty, 1,
            new DateTime(2026, 12, 13, 10, 0, 0, DateTimeKind.Utc).AddMinutes(minutos), tipo);

    [Fact]
    public void Video_nunca_vira_o_retrato_do_carro()
    {
        // A ficha do veículo passou a mostrar vídeo junto das fotos, então a MESMA `Candidata`
        // carrega os dois. Sem o filtro por `Kind`, o vídeo mais recente viraria a miniatura do
        // carro na lista de veículos — um quadro preto, e ninguém entenderia por quê.
        var escolhida = FotoDoVeiculo.Melhor([
            Candidata(AttachmentKind.Video, PhotoSlot.FrontLeft, 30),   // o mais novo
            Candidata(AttachmentKind.Photo, PhotoSlot.FrontLeft, 0),
        ]);

        Assert.NotNull(escolhida);
        Assert.Equal(AttachmentKind.Photo, escolhida!.Value.Kind);
    }

    [Fact]
    public void So_video_no_carro_significa_carro_sem_retrato_e_isso_e_correto()
    {
        // Melhor cair na silhueta do modelo do que num quadro preto.
        Assert.Null(FotoDoVeiculo.Melhor([Candidata(AttachmentKind.Video, PhotoSlot.Front, 0)]));
    }
}
