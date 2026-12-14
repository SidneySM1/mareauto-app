using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Media;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Workers;

/// <summary>
/// Encolhe os vídeos que a oficina sobe: pesca os anexos de vídeo ainda não convertidos, passa cada
/// um pelo ffmpeg (mp4/H.264/720p) e TROCA o arquivo no storage.
///
/// <para>
/// <b>Por que depois do upload e não durante.</b> Converter na requisição seguraria o mecânico com
/// o celular na mão por dezenas de segundos, com o carro na frente dele. Assim o vídeo aparece na
/// tela assim que sobe — já dá para ver — e troca de arquivo sozinho quando fica pronto. A chave do
/// storage NÃO MUDA, então nenhuma URL já enviada por WhatsApp quebra no meio do caminho.
/// </para>
///
/// <para>
/// <b>Um por vez, de propósito.</b> A EC2 é compartilhada com o neohub (<c>docs/DEPLOY.md</c> §9) e
/// ffmpeg come CPU com prazer. Dois em paralelo deixariam a API lenta para todo mundo por causa de
/// um vídeo que ninguém está esperando. Um por tique é mais lento e não atrapalha ninguém.
/// </para>
///
/// <para>
/// <b>Falhar não perde o vídeo.</b> Depois de <see cref="Attachment.MaximoDeTentativasDeConversao"/>
/// tentativas o anexo sai da fila e CONTINUA SERVÍVEL: o arquivo original está no storage e a tela
/// o entrega como veio. Perder o vídeo do cliente porque o conversor não gostou dele seria pior que
/// guardar um arquivo grande — e é por isso que nada aqui apaga nada.
/// </para>
/// </summary>
public sealed class VideoWorker : BackgroundService
{
    /// <summary>
    /// 20 s. Mais lento que o do push de propósito: ninguém espera a conversão, e um tique raro em
    /// cima de um índice pequeno é barato.
    /// </summary>
    private static readonly TimeSpan Tique = TimeSpan.FromSeconds(20);

    /// <summary>Deixa a API subir e atender antes de competir por CPU com ela.</summary>
    private static readonly TimeSpan AtrasoInicial = TimeSpan.FromSeconds(30);

    private readonly IServiceScopeFactory _escopos;
    private readonly IConfiguration _cfg;
    private readonly ILogger<VideoWorker> _log;

    public VideoWorker(IServiceScopeFactory escopos, IConfiguration cfg, ILogger<VideoWorker> log)
    {
        _escopos = escopos;
        _cfg = cfg;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_cfg.GetValue("Workers:Enabled", true))
        {
            _log.LogInformation("VideoWorker desligado (Workers:Enabled=false).");
            return;
        }

        try { await Task.Delay(AtrasoInicial, stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Tique);
        do
        {
            try { await RodarTiqueAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { _log.LogError(ex, "Falha no tique do VideoWorker."); }
        }
        while (await AguardarAsync(timer, stoppingToken));
    }

    private static async Task<bool> AguardarAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    private async Task RodarTiqueAsync(CancellationToken ct)
    {
        using var escopo = _escopos.CreateScope();
        var conversor = escopo.ServiceProvider.GetRequiredService<ConversorDeVideo>();

        // Sem ffmpeg configurado o worker não toca no banco e NÃO CARIMBA nada: no dia em que o
        // binário entrar, os vídeos que já subiram continuam na fila esperando conversão.
        if (!conversor.Disponivel) return;

        var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();

        // `IgnoreQueryFilters` porque o worker não tem tenant no contexto — e o anexo é tratado
        // pelo id, sem nunca cruzar dado de um tenant com o de outro.
        var anexo = await db.Attachments.IgnoreQueryFilters()
            .Where(a => a.Kind == AttachmentKind.Video
                        && a.UploadStatus == UploadStatus.Uploaded
                        && a.TranscodedAt == null
                        && a.TranscodeAttempts < Attachment.MaximoDeTentativasDeConversao
                        && a.DeletedAt == null
                        && a.StorageKey != "")
            .OrderBy(a => a.CreatedAt)
            .FirstOrDefaultAsync(ct);

        if (anexo is null) return;

        // A TENTATIVA É CONTADA ANTES DE TENTAR. Se o processo morrer no meio da conversão (deploy,
        // OOM, a máquina reiniciando), o vídeo não volta para a fila eternamente: ele já gastou uma
        // tentativa. Contar depois faria um vídeo que derruba o ffmpeg derrubá-lo para sempre.
        anexo.TranscodeAttempts++;
        await db.SaveChangesAsync(ct);

        var storage = escopo.ServiceProvider.GetRequiredService<IFileStorage>();
        var (ok, erro) = await ConverterAsync(storage, conversor, anexo, ct);

        anexo.TranscodeError = erro;
        if (ok) anexo.TranscodedAt = DateTime.UtcNow;
        else if (anexo.TranscodeAttempts >= Attachment.MaximoDeTentativasDeConversao)
            _log.LogWarning("Vídeo {Id} desistiu da conversão depois de {N} tentativas: {Erro}",
                anexo.Id, anexo.TranscodeAttempts, erro);

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Baixa, converte e troca. Tudo em arquivo temporário, apagado no <c>finally</c> aconteça o que
    /// acontecer — o container tem disco pequeno e vídeo esquecido em <c>/tmp</c> enche rápido.
    /// </summary>
    private async Task<(bool Ok, string? Erro)> ConverterAsync(IFileStorage storage, ConversorDeVideo conversor,
        Attachment anexo, CancellationToken ct)
    {
        var pasta = Path.Combine(Path.GetTempPath(), "mare-video");
        Directory.CreateDirectory(pasta);
        var entrada = Path.Combine(pasta, $"{anexo.Id}-entrada{Path.GetExtension(anexo.FileName)}");
        var saida = Path.Combine(pasta, $"{anexo.Id}-saida.mp4");

        try
        {
            using (var original = await storage.OpenAsync(anexo.StorageKey, ct))
            {
                if (original is null) return (false, "O arquivo original sumiu do storage.");
                await using var arquivo = File.Create(entrada);
                await original.Content.CopyToAsync(arquivo, ct);
            }

            var (convertido, erro) = await conversor.ConverterAsync(entrada, saida, ct);
            if (convertido is null) return (false, erro);

            var tamanhoNovo = new FileInfo(convertido).Length;

            // JÁ ESTAVA BOM. O convertido não ficou menor, então trocar só gastaria qualidade. O
            // anexo é marcado como convertido assim mesmo: ele não precisa de conversão nenhuma, e
            // deixá-lo na fila faria o worker remoê-lo a cada tique.
            if (!ConversorDeVideo.ValeTrocar(anexo.SizeBytes, tamanhoNovo))
            {
                _log.LogInformation("Vídeo {Id} ficou como estava: convertido ({Novo}) não é menor que o original ({Velho}).",
                    anexo.Id, tamanhoNovo, anexo.SizeBytes);
                return (true, null);
            }

            // A CHAVE É A MESMA. Sobrescrever em vez de criar outra chave é o que mantém válida
            // qualquer URL já despachada — inclusive a que foi para o WhatsApp do cliente, que vale
            // sete dias (`AttachmentService.ValidadeDaMidia`).
            var tamanhoVelho = anexo.SizeBytes;
            await using (var pronto = File.OpenRead(convertido))
            {
                var salvo = await storage.SaveAsync(anexo.StorageKey, "video/mp4", pronto, ct);
                anexo.SizeBytes = salvo.SizeBytes;
                anexo.ContentType = "video/mp4";
                anexo.Url = salvo.Url;
            }

            _log.LogInformation("Vídeo {Id} convertido: {Velho} → {Novo} bytes.", anexo.Id, tamanhoVelho, anexo.SizeBytes);
            return (true, null);
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception e)
        {
            _log.LogWarning(e, "Falha ao converter o vídeo {Id}", anexo.Id);
            return (false, Corta(e.Message));
        }
        finally
        {
            foreach (var caminho in new[] { entrada, saida })
                try { if (File.Exists(caminho)) File.Delete(caminho); } catch { /* disco cheio não é motivo para derrubar o worker */ }
        }
    }

    /// <summary>A coluna de erro tem 400; cortar aqui evita exceção de truncamento no SaveChanges.</summary>
    private static string Corta(string v) => v.Length <= 380 ? v : v[..380];
}
