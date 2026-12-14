using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// Anexos da OS (OS-03/OS-05/OS-11). A regra que manda aqui: <b>a OS nasce antes de o upload
/// terminar</b>. O wizard envia as fotos que conseguiu por <c>POST /api/arquivos</c>, cria a OS, e
/// para as que ainda estão subindo pede ids reservados (<see cref="ReservarAsync"/>,
/// <c>UploadStatus=Pending</c>) que o navegador completa depois com
/// <c>PUT /api/os/{id}/anexos/{anexoId}</c>. Foto <c>Pending</c> ou apagada nunca aparece ao cliente.
///
/// Os bytes vão para o <see cref="IFileStorage"/> da fundação (disco ou S3, conforme a oficina
/// configurou); aqui só fica a linha de <see cref="Attachment"/> com a chave.
/// </summary>
public sealed class AttachmentService
{
    private readonly AppDbContext _db;
    private readonly IFileStorage _storage;
    private readonly IActivityLogger _log;
    private readonly IConfiguration _cfg;

    public AttachmentService(AppDbContext db, IFileStorage storage, IActivityLogger log, IConfiguration cfg)
    {
        _db = db;
        _storage = storage;
        _log = log;
        _cfg = cfg;
    }

    /// <summary>Teto de upload da oficina (<c>Storage:MaxUploadMb</c>, padrão 10 MB).</summary>
    public int MaxUploadMb => _cfg.GetValue("Storage:MaxUploadMb", 10);

    /// <summary>
    /// Teto de VÍDEO (<c>Storage:MaxVideoUploadMb</c>, padrão 150 MB). Separado do teto de foto, e
    /// generoso de propósito: o arquivo que chega é o que o celular gravou, e é o
    /// <c>VideoWorker</c> que o encolhe depois. Recusar na porta por tamanho obrigaria o mecânico a
    /// resolver compressão no pátio, que é exatamente o que o servidor existe para fazer por ele.
    ///
    /// 150 MB cobre com folga um minuto de 1080p de iPhone (~110 MB). Acima disso é filmagem longa,
    /// que não é o uso — e aí a recusa é informação honesta, não obstáculo.
    /// </summary>
    public int MaxVideoUploadMb => _cfg.GetValue("Storage:MaxVideoUploadMb", 150);

    /// <summary>O teto que vale para este arquivo. Vídeo tem o seu; todo o resto usa o da oficina.</summary>
    public int TetoMb(string? contentType) => EhVideo(contentType) ? MaxVideoUploadMb : MaxUploadMb;

    /// <summary>Se o tipo é de vídeo. Uma linha só, porque três lugares perguntavam isso.</summary>
    public static bool EhVideo(string? contentType) =>
        contentType?.StartsWith("video/", StringComparison.OrdinalIgnoreCase) == true;

    /// <summary>
    /// Validade da URL de anexo que vai para o WhatsApp: 7 dias (INTEGRACOES §8), e NÃO a hora
    /// padrão do provedor. Quem busca o arquivo é o provedor de WhatsApp, depois — a mensagem
    /// espera a janela de envio (08h–20h para cliente) e ainda tem três tentativas (1, 5 e 30 min).
    /// Com uma hora, a mídia vence antes de sair e a mensagem falha sem ninguém entender por quê.
    ///
    /// Fica aqui, e não em cada chamador, porque já houve duas cópias desta decisão e uma terceira
    /// chamada que esqueceu de passar validade nenhuma.
    /// </summary>
    public static readonly TimeSpan ValidadeDaMidia = TimeSpan.FromDays(7);

    /// <summary>Tipos aceitos nos anexos da OS — a mesma lista de <c>POST /api/arquivos</c> (API §23).</summary>
    /// <summary>
    /// Tipos aceitos nos anexos da OS — a mesma lista de <c>POST /api/arquivos</c> (API §23).
    ///
    /// <para>
    /// <b>Por que mais de um tipo de vídeo.</b> Só <c>video/mp4</c> recusava o iPhone na cara do
    /// mecânico: no ajuste "Alta Eficiência" (o padrão da Apple há anos) ele grava <c>.mov</c> com
    /// HEVC. O Android manda <c>video/3gpp</c> em alguns aparelhos antigos e <c>video/webm</c>
    /// quando a gravação vem do próprio navegador. Todos entram aqui porque o
    /// <c>VideoWorker</c> converte para mp4/H.264 logo depois — aceitar o que o aparelho gravou e
    /// normalizar no servidor é o oposto de exigir que a oficina saiba de codec.
    /// </para>
    /// </summary>
    public static readonly HashSet<string> TiposAceitos = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/jpeg", "image/png", "image/webp", "image/gif", "image/heic",
        "application/pdf",
        "video/mp4", "video/quicktime", "video/webm", "video/3gpp", "video/x-matroska",
    };

    /// <summary>
    /// Grava um arquivo novo já enviado (multipart). <paramref name="stage"/> e
    /// <paramref name="slot"/> organizam a galeria; a visibilidade padrão vem de
    /// <see cref="Attachment.VisibilidadePadrao"/> e pode ser sobreposta.
    /// </summary>
    public async Task<(Attachment? Anexo, OsErro? Erro)> SalvarAsync(
        Guid tenantId, Guid osId, Stream conteudo, string nomeArquivo, string contentType, long tamanho,
        AttachmentKind kind = AttachmentKind.Photo, AttachmentStage? stage = null, PhotoSlot? slot = null,
        string? legenda = null, bool? visivelCliente = null, Guid? quoteItemId = null, Guid? checklistResultId = null,
        Guid? atorId = null, string? atorNome = null, string entityType = "ServiceOrder", Guid? entityId = null,
        CancellationToken ct = default)
    {
        if (tamanho <= 0)
            return (null, new OsErro(CodigosDeErro.Validacao, "Arquivo vazio. Escolha outro arquivo."));

        // O TIPO É DESCOBERTO ANTES DO TAMANHO, e a ordem importa: vídeo tem teto próprio
        // (`MaxVideoUploadMb`) porque chega como o celular gravou e é o servidor que o encolhe.
        // Medir contra o teto de foto recusaria todo vídeo na porta.
        var tipo = string.IsNullOrWhiteSpace(contentType) ? TipoPelaExtensao(nomeArquivo) : contentType;
        if (!TiposAceitos.Contains(tipo))
            return (null, new OsErro(CodigosDeErro.Validacao, "Tipo de arquivo não aceito. Envie imagem, PDF ou vídeo."));

        if (ExcedeTeto(tamanho, tipo) is { } grande) return (null, grande);

        var id = Guid.CreateVersion7();
        var chave = IFileStorage.NovaChave(tenantId, "os", nomeArquivo, id);
        var salvo = await _storage.SaveAsync(chave, tipo, conteudo, ct);

        var anexo = new Attachment
        {
            Id = id,
            TenantId = tenantId,
            EntityType = entityType,
            EntityId = entityId ?? osId,
            ServiceOrderId = osId,
            QuoteItemId = quoteItemId,
            ChecklistResultId = checklistResultId,
            Kind = kind,
            Stage = stage,
            Slot = slot,
            FileName = Corta(nomeArquivo, 260)!,
            ContentType = tipo,
            SizeBytes = salvo.SizeBytes,
            StorageKey = salvo.Key,
            Url = salvo.Url,
            Caption = Corta(legenda, 200),
            VisibleToCustomer = visivelCliente ?? Attachment.VisibilidadePadrao(kind, stage),
            UploadStatus = UploadStatus.Uploaded,
            TakenAt = DateTime.UtcNow,
            UploadedById = atorId,
        };
        _db.Attachments.Add(anexo);

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", "Attachment", anexo.Id, "anexo.enviado",
            new { osId, stage = stage?.ToString(), slot = slot?.ToString(), kind = kind.ToString(), tamanho = salvo.SizeBytes });

        return (anexo, null);
    }

    /// <summary>
    /// Reserva ids para fotos que AINDA estão subindo (OS-03): a OS não espera a rede.
    /// <paramref name="slots"/> é opcional e casa posicionalmente com a quantidade.
    /// </summary>
    public IReadOnlyList<Attachment> ReservarAsync(Guid tenantId, Guid osId, int quantidade,
        AttachmentStage stage = AttachmentStage.CheckIn, IReadOnlyList<PhotoSlot>? slots = null,
        Guid? atorId = null, string? atorNome = null)
    {
        var reservados = new List<Attachment>();
        var quantos = Math.Clamp(quantidade, 0, 20);
        for (var i = 0; i < quantos; i++)
        {
            var anexo = new Attachment
            {
                TenantId = tenantId,
                EntityType = "ServiceOrder",
                EntityId = osId,
                ServiceOrderId = osId,
                Kind = AttachmentKind.Photo,
                Stage = stage,
                Slot = slots is not null && i < slots.Count ? slots[i] : null,
                FileName = "pendente.jpg",
                ContentType = "image/jpeg",
                SizeBytes = 0,
                StorageKey = string.Empty,
                VisibleToCustomer = Attachment.VisibilidadePadrao(AttachmentKind.Photo, stage),
                UploadStatus = UploadStatus.Pending,
                UploadedById = atorId,
            };
            _db.Attachments.Add(anexo);
            reservados.Add(anexo);
        }

        if (reservados.Count > 0)
            _log.Log(tenantId, atorId, atorNome ?? "Usuário", "ServiceOrder", osId, "anexos.reservados",
                new { quantidade = reservados.Count, stage = stage.ToString() });

        return reservados;
    }

    /// <summary>Completa um anexo reservado com os bytes que chegaram depois.</summary>
    public async Task<(Attachment? Anexo, OsErro? Erro)> ConcluirAsync(Guid tenantId, Guid anexoId,
        Stream conteudo, string nomeArquivo, string contentType, long tamanho,
        Guid? atorId = null, string? atorNome = null, CancellationToken ct = default)
    {
        var anexo = await _db.Attachments.FirstOrDefaultAsync(a => a.Id == anexoId && a.TenantId == tenantId, ct);
        if (anexo is null || anexo.DeletedAt is not null)
            return (null, new OsErro(CodigosDeErro.NaoEncontrado, "Anexo não encontrado."));

        var tipo = string.IsNullOrWhiteSpace(contentType) ? TipoPelaExtensao(nomeArquivo) : contentType;
        if (!TiposAceitos.Contains(tipo))
            return (null, new OsErro(CodigosDeErro.Validacao, "Tipo de arquivo não aceito. Envie imagem, PDF ou vídeo."));

        // Mesma ordem do `SalvarAsync`: o teto depende do tipo.
        if (ExcedeTeto(tamanho, tipo) is { } grande)
        {
            anexo.UploadStatus = UploadStatus.Failed;
            return (null, grande);
        }

        var chave = IFileStorage.NovaChave(tenantId, "os", nomeArquivo, anexo.Id);
        var salvo = await _storage.SaveAsync(chave, tipo, conteudo, ct);

        anexo.FileName = Corta(nomeArquivo, 260)!;
        anexo.ContentType = tipo;
        anexo.SizeBytes = salvo.SizeBytes;
        anexo.StorageKey = salvo.Key;
        anexo.Url = salvo.Url;
        anexo.UploadStatus = UploadStatus.Uploaded;
        anexo.TakenAt ??= DateTime.UtcNow;

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", "Attachment", anexo.Id, "anexo.concluido",
            new { osId = anexo.ServiceOrderId, tamanho = salvo.SizeBytes });

        return (anexo, null);
    }

    /// <summary>Legenda e visibilidade (o resto de um anexo não se edita).</summary>
    public async Task<(Attachment? Anexo, OsErro? Erro)> AtualizarAsync(Guid tenantId, Guid anexoId,
        string? legenda, bool? visivelCliente, Guid? atorId = null, string? atorNome = null, CancellationToken ct = default)
    {
        var anexo = await _db.Attachments.FirstOrDefaultAsync(a => a.Id == anexoId && a.TenantId == tenantId, ct);
        if (anexo is null || anexo.DeletedAt is not null)
            return (null, new OsErro(CodigosDeErro.NaoEncontrado, "Anexo não encontrado."));

        if (legenda is not null) anexo.Caption = Corta(legenda, 200);
        if (visivelCliente is not null) anexo.VisibleToCustomer = visivelCliente.Value;

        _log.Log(tenantId, atorId, atorNome ?? "Usuário", "Attachment", anexo.Id, "anexo.editado",
            new { legenda = anexo.Caption, visivelCliente = anexo.VisibleToCustomer });

        return (anexo, null);
    }

    /// <summary>
    /// Soft delete: a linha fica com <c>DeletedAt</c> e o arquivo PERMANECE no storage. Foto de
    /// check-in é prova; apagar de verdade destruiria a defesa da oficina numa discussão de avaria.
    /// </summary>
    public async Task<OsErro?> RemoverAsync(Guid tenantId, Guid anexoId, Guid? atorId = null, string? atorNome = null,
        CancellationToken ct = default)
    {
        var anexo = await _db.Attachments.FirstOrDefaultAsync(a => a.Id == anexoId && a.TenantId == tenantId, ct);
        if (anexo is null || anexo.DeletedAt is not null)
            return new OsErro(CodigosDeErro.NaoEncontrado, "Anexo não encontrado.");

        anexo.DeletedAt = DateTime.UtcNow;
        _log.Log(tenantId, atorId, atorNome ?? "Usuário", "Attachment", anexo.Id, "anexo.removido",
            new { osId = anexo.ServiceOrderId, arquivo = anexo.FileName });
        return null;
    }

    /// <summary>
    /// Grava a assinatura (<c>data:image/png;base64,…</c>) como anexo <c>Signature</c>, invisível ao
    /// cliente na galeria — ela aparece no termo, não no álbum de fotos.
    /// </summary>
    public async Task<Attachment?> SalvarAssinaturaAsync(Guid tenantId, Guid osId, string? dataUrl,
        Guid? atorId = null, CancellationToken ct = default)
    {
        var bytes = BytesDeDataUrl(dataUrl);
        if (bytes is null || bytes.Length == 0) return null;

        var id = Guid.CreateVersion7();
        var chave = IFileStorage.NovaChave(tenantId, "os-assinaturas", "assinatura.png", id);
        using var ms = new MemoryStream(bytes);
        var salvo = await _storage.SaveAsync(chave, "image/png", ms, ct);

        var anexo = new Attachment
        {
            Id = id,
            TenantId = tenantId,
            EntityType = "AcceptanceRecord",
            EntityId = osId,
            ServiceOrderId = osId,
            Kind = AttachmentKind.Signature,
            Stage = null,
            FileName = "assinatura.png",
            ContentType = "image/png",
            SizeBytes = salvo.SizeBytes,
            StorageKey = salvo.Key,
            Url = salvo.Url,
            VisibleToCustomer = false,
            UploadStatus = UploadStatus.Uploaded,
            TakenAt = DateTime.UtcNow,
            UploadedById = atorId,
        };
        _db.Attachments.Add(anexo);
        return anexo;
    }

    /// <summary>Anexos vivos da OS (sem os apagados), em ordem de criação.</summary>
    public Task<List<Attachment>> DaOsAsync(Guid tenantId, Guid osId, CancellationToken ct, bool somenteVisiveis = false) =>
        _db.Attachments.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.ServiceOrderId == osId && a.DeletedAt == null
                        && (!somenteVisiveis || (a.VisibleToCustomer && a.UploadStatus == UploadStatus.Uploaded)))
            .OrderBy(a => a.CreatedAt)
            .ToListAsync(ct);

    /// <summary>
    /// URL servível do anexo (token curto no provedor local; pré-assinada no S3).
    ///
    /// <paramref name="validade"/> existe para a mídia do WhatsApp: a mensagem pode esperar a janela
    /// de envio e os retries, e com o TTL padrão de uma hora a foto venceria antes de o provedor
    /// buscá-la (INTEGRACOES §8 fixa 7 dias para esse caso).
    /// </summary>
    public string? Url(Attachment anexo, TimeSpan? validade = null) =>
        string.IsNullOrEmpty(anexo.StorageKey) ? null : _storage.GetUrl(anexo.StorageKey, validade);

    /// <summary>Converte <c>data:image/png;base64,AAA…</c> (ou base64 puro) em bytes; <c>null</c> se não der.</summary>
    public static byte[]? BytesDeDataUrl(string? dataUrl)
    {
        if (string.IsNullOrWhiteSpace(dataUrl)) return null;
        var payload = dataUrl;
        var virgula = dataUrl.IndexOf(',');
        if (dataUrl.StartsWith("data:", StringComparison.OrdinalIgnoreCase) && virgula > 0)
            payload = dataUrl[(virgula + 1)..];
        try { return Convert.FromBase64String(payload.Trim()); }
        catch (FormatException) { return null; }
    }

    /// <summary>
    /// O erro de "arquivo grande", ou <c>null</c> se couber. Pura e num lugar só: os dois caminhos
    /// de upload tinham a mesma conta copiada, e a cópia é como um deles ficaria para trás quando o
    /// teto de vídeo entrou.
    /// </summary>
    public OsErro? ExcedeTeto(long tamanho, string? contentType)
    {
        var teto = TetoMb(contentType);
        if (tamanho <= teto * 1024L * 1024L) return null;

        return new OsErro(CodigosDeErro.ArquivoGrande, EhVideo(contentType)
            ? $"Vídeo maior que {teto} MB. Grave um trecho mais curto e tente de novo."
            : $"Arquivo maior que {teto} MB. Reduza o tamanho e tente de novo.");
    }

    private static string TipoPelaExtensao(string nome) => Path.GetExtension(nome).ToLowerInvariant() switch
    {
        ".jpg" or ".jpeg" => "image/jpeg",
        ".png" => "image/png",
        ".webp" => "image/webp",
        ".gif" => "image/gif",
        ".heic" => "image/heic",
        ".pdf" => "application/pdf",
        ".mp4" or ".m4v" => "video/mp4",
        // `.mov` é o que o iPhone entrega na maioria dos aparelhos em uso.
        ".mov" => "video/quicktime",
        ".webm" => "video/webm",
        ".3gp" or ".3gpp" => "video/3gpp",
        ".mkv" => "video/x-matroska",
        _ => "application/octet-stream",
    };

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
