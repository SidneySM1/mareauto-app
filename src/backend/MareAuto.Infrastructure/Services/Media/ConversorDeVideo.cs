using System.Diagnostics;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Media;

/// <summary>
/// Converte o vídeo que o celular gravou no vídeo que serve: <b>mp4 / H.264 / AAC, 720p</b>.
///
/// <para>
/// <b>Por que existe.</b> O arquivo que chega não é utilizável como está. O iPhone em "Alta
/// Eficiência" — padrão da Apple há anos — grava <c>.mov</c> com HEVC, que o Chrome do Android não
/// reproduz: o cliente abriria a página pública e veria um retângulo preto. E 30 segundos de 1080p
/// passam de 50 MB, num produto cujo armazenamento é hoje o volume de UMA máquina, sem backup
/// automático (<c>docs/DEPLOY.md</c> §5 e §10).
/// </para>
///
/// <para>
/// <b>Por que no servidor e não no navegador.</b> Comprimir no celular só é possível
/// re-codificando em tempo real (um vídeo de um minuto custa um minuto de espera do mecânico, com
/// o pátio parado) e o resultado sai em WebM no Android — trocaria um problema de compatibilidade
/// por outro. Aqui a conversão é assíncrona: o vídeo aparece na tela assim que sobe, e troca de
/// arquivo sozinho quando fica pronto.
/// </para>
/// </summary>
public sealed class ConversorDeVideo
{
    private readonly IConfiguration _cfg;
    private readonly ILogger<ConversorDeVideo> _log;

    public ConversorDeVideo(IConfiguration cfg, ILogger<ConversorDeVideo> log)
    {
        _cfg = cfg;
        _log = log;
    }

    /// <summary>Caminho do ffmpeg (<c>Video:FfmpegPath</c>). Vazio desliga a conversão.</summary>
    public string Caminho => _cfg.GetValue("Video:FfmpegPath", "ffmpeg") ?? "";

    /// <summary>Altura máxima do vídeo convertido (<c>Video:MaxHeight</c>, padrão 720).</summary>
    public int AlturaMaxima => _cfg.GetValue("Video:MaxHeight", 720);

    /// <summary>
    /// Teto de tempo de uma conversão (<c>Video:TimeoutSeconds</c>, padrão 300). A EC2 é
    /// compartilhada com o neohub: um ffmpeg preso seguraria CPU indefinidamente, e o que se perde
    /// matando é uma conversão — o vídeo original continua lá, servível.
    /// </summary>
    public int TimeoutSegundos => _cfg.GetValue("Video:TimeoutSeconds", 300);

    /// <summary>Se a conversão está ligada neste servidor.</summary>
    public bool Disponivel => !string.IsNullOrWhiteSpace(Caminho);

    /// <summary>
    /// OS ARGUMENTOS DO FFMPEG. Separado da execução e público porque é a parte que erra e a única
    /// que dá para testar sem ter o binário instalado — a suíte roda em container de SDK, sem
    /// ffmpeg, e um teste que precisasse dele não rodaria em lugar nenhum.
    ///
    /// <para>Cada escolha, e o que ela evita:</para>
    /// <list type="bullet">
    ///   <item><c>-map_metadata -1</c>: joga fora metadado do arquivo original — inclusive a
    ///         GEOLOCALIZAÇÃO que o celular grava. O vídeo vai para a página pública do cliente;
    ///         mandar junto a coordenada de onde se filmou seria vazamento silencioso.</item>
    ///   <item>escala que só REDUZ, nunca amplia, com largura par forçada: o H.264 exige dimensão
    ///         par, e dimensão ímpar faz o ffmpeg abortar.</item>
    ///   <item><c>-c:v libx264 -preset veryfast</c>: H.264 toca em tudo que a oficina usa.
    ///         <c>veryfast</c> porque a CPU é compartilhada — qualidade de arquivo é secundária
    ///         diante de prender a máquina.</item>
    ///   <item><c>-crf 28</c>: qualidade constante em vez de taxa fixa. Vídeo de peça parada ocupa
    ///         pouco; vídeo de motor em movimento ganha os bits de que precisa.</item>
    ///   <item><c>-movflags +faststart</c>: move o índice para o começo do arquivo. Sem isto o
    ///         vídeo só começa a tocar depois de baixar inteiro — no 4G do pátio, parece travado.</item>
    ///   <item><c>-c:a aac -b:a 96k -ac 1</c>: mono, porque o que importa é o RUÍDO DO MOTOR, e
    ///         estéreo dobraria o áudio sem dizer nada a mais. Tirar o áudio, nunca: o barulho é
    ///         metade do diagnóstico.</item>
    ///   <item><c>-y</c>: o destino é um temporário recém-criado; perguntar travaria o processo.</item>
    /// </list>
    /// </summary>
    public static string[] Argumentos(string entrada, string saida, int alturaMaxima)
    {
        // A aspa simples faz parte do filtro do ffmpeg e é passada LITERAL: os argumentos vão por
        // `ArgumentList`, um a um, sem shell no meio — não há o que escapar nem como injetar.
        var escala = "scale=-2:'min(" + alturaMaxima + ",ih)'";

        return
        [
            "-nostdin", "-hide_banner", "-loglevel", "error", "-y",
            "-i", entrada,
            "-map_metadata", "-1",
            "-vf", escala,
            "-c:v", "libx264", "-preset", "veryfast", "-crf", "28", "-pix_fmt", "yuv420p",
            "-movflags", "+faststart",
            "-c:a", "aac", "-b:a", "96k", "-ac", "1",
            saida,
        ];
    }

    /// <summary>
    /// Vale a pena ficar com o convertido? Só se ele for MENOR que o original — e isto não é
    /// detalhe: vídeo já comprimido em 720p re-codificado pode sair MAIOR, e trocar um arquivo bom
    /// por um pior e maior seria o conversor piorando o que recebeu. Quando não vale, o original
    /// fica e o anexo é marcado como convertido assim mesmo: ele já está no formato que serve.
    /// </summary>
    public static bool ValeTrocar(long tamanhoOriginal, long tamanhoConvertido) =>
        tamanhoConvertido > 0 && tamanhoConvertido < tamanhoOriginal;

    /// <summary>
    /// Roda o ffmpeg. Devolve o caminho do arquivo convertido ou a falha, sem lançar: quem chama é
    /// um worker de fundo, e exceção ali derrubaria o laço inteiro por causa de um vídeo torto.
    /// </summary>
    public async Task<(string? Saida, string? Erro)> ConverterAsync(string entrada, string saida, CancellationToken ct)
    {
        if (!Disponivel) return (null, "Conversão de vídeo desligada neste servidor (Video:FfmpegPath vazio).");

        var psi = new ProcessStartInfo(Caminho)
        {
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        foreach (var a in Argumentos(entrada, saida, AlturaMaxima)) psi.ArgumentList.Add(a);

        try
        {
            using var processo = Process.Start(psi);
            if (processo is null) return (null, "Não foi possível iniciar o ffmpeg.");

            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TimeSpan.FromSeconds(TimeoutSegundos));

            var erroDoFfmpeg = await processo.StandardError.ReadToEndAsync(limite.Token);
            await processo.WaitForExitAsync(limite.Token);

            if (processo.ExitCode != 0)
                return (null, $"ffmpeg saiu com código {processo.ExitCode}. {Resumo(erroDoFfmpeg)}");

            return File.Exists(saida) && new FileInfo(saida).Length > 0
                ? (saida, null)
                : (null, "ffmpeg terminou sem gerar arquivo.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            // Estourou o tempo, não a parada do serviço. Matar é de propósito: ver acima.
            return (null, $"A conversão passou de {TimeoutSegundos}s e foi interrompida.");
        }
        catch (Exception e)
        {
            _log.LogWarning(e, "ffmpeg falhou em {Entrada}", entrada);
            return (null, $"Falha ao executar o ffmpeg: {e.Message}");
        }
    }

    /// <summary>A última linha útil do ffmpeg, cortada — o erro vai para uma coluna de 400.</summary>
    private static string Resumo(string? saidaDeErro)
    {
        if (string.IsNullOrWhiteSpace(saidaDeErro)) return "";
        var linha = saidaDeErro.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .LastOrDefault(l => l.Length > 0) ?? "";
        return linha.Length <= 250 ? linha : linha[..250];
    }
}
