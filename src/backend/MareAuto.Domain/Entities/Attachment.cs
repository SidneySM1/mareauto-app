using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Arquivo ligado a qualquer entidade (DOMINIO §2.6) — polimórfico por
/// <see cref="EntityType"/> + <see cref="EntityId"/>, com <see cref="ServiceOrderId"/> como atalho de
/// consulta (a galeria da OS é uma leitura só).
///
/// <see cref="UploadStatus"/> é o que permite a OS NASCER ANTES DO UPLOAD TERMINAR (OS-03): o wizard
/// reserva ids <c>Pending</c>, a OS é criada na hora e o navegador completa cada foto depois. Foto
/// <c>Pending</c> não aparece para o cliente.
/// </summary>
public class Attachment : TenantEntity
{
    /// <summary>Nome da entidade dona: <c>ServiceOrder</c>, <c>Customer</c>, <c>Vehicle</c>, <c>AcceptanceRecord</c>…</summary>
    public string EntityType { get; set; } = nameof(ServiceOrder);

    public Guid EntityId { get; set; }

    /// <summary>Atalho: preenchido sempre que o anexo pertence a uma OS, direta ou indiretamente.</summary>
    public Guid? ServiceOrderId { get; set; }

    /// <summary>Item do orçamento a que a foto se refere (antes/depois de um serviço).</summary>
    public Guid? QuoteItemId { get; set; }

    /// <summary>Resposta de checklist a que a foto se refere (módulo <c>execucao</c>).</summary>
    public Guid? ChecklistResultId { get; set; }

    public AttachmentKind Kind { get; set; } = AttachmentKind.Photo;
    public AttachmentStage? Stage { get; set; }
    public PhotoSlot? Slot { get; set; }

    public string FileName { get; set; } = string.Empty;
    public string ContentType { get; set; } = "application/octet-stream";
    public long SizeBytes { get; set; }

    /// <summary>Chave no <c>IFileStorage</c>; vazia enquanto o upload está <c>Pending</c>.</summary>
    public string StorageKey { get; set; } = string.Empty;

    public string? Url { get; set; }
    public string? ThumbnailUrl { get; set; }

    public string? Caption { get; set; }

    /// <summary>
    /// Aparece em <c>/p/os/{token}</c>. Padrão <c>true</c> para foto de check-in e de diagnóstico
    /// (é o que dá transparência ao cliente) e <c>false</c> para documento e evidência interna —
    /// decidido em <see cref="VisibilidadePadrao"/>.
    /// </summary>
    public bool VisibleToCustomer { get; set; } = true;

    public UploadStatus UploadStatus { get; set; } = UploadStatus.Uploaded;

    /// <summary>Quando a foto foi tirada (EXIF ou momento do upload).</summary>
    public DateTime? TakenAt { get; set; }

    public Guid? UploadedById { get; set; }

    /// <summary>
    /// Quando o vídeo foi convertido para mp4/H.264 pelo <c>VideoWorker</c>. Nulo em vídeo que
    /// ainda espera (ou que falhou de vez), e SEMPRE nulo em foto e PDF — a conversão não os toca.
    ///
    /// <para>
    /// Existe porque o arquivo que o celular manda não é o arquivo que serve: iPhone em "Alta
    /// Eficiência" grava <c>.mov</c> com HEVC, que o Chrome do Android não toca, e 30 segundos de
    /// 1080p passam de 50 MB — num produto cujo armazenamento é, hoje, o volume de uma máquina só.
    /// </para>
    /// </summary>
    public DateTime? TranscodedAt { get; set; }

    /// <summary>
    /// Quantas vezes a conversão já foi tentada. O worker para em
    /// <see cref="MaximoDeTentativasDeConversao"/> — vídeo que o ffmpeg não abre não melhora na
    /// quarta tentativa, e insistir prenderia a fila atrás dele para sempre.
    /// </summary>
    public int TranscodeAttempts { get; set; }

    /// <summary>Por que a conversão falhou, para alguém poder olhar. Nulo quando deu certo.</summary>
    public string? TranscodeError { get; set; }

    /// <summary>Teto de tentativas de conversão de um mesmo vídeo.</summary>
    public const int MaximoDeTentativasDeConversao = 3;

    /// <summary>
    /// Se este anexo ainda espera conversão. Vídeo que falhou as três vezes sai da fila e CONTINUA
    /// valendo: o arquivo original está lá e a tela o entrega como veio. Perder o vídeo do cliente
    /// porque o conversor não gostou dele seria pior que guardar um arquivo grande.
    /// </summary>
    public bool EsperaConversao =>
        Kind == AttachmentKind.Video
        && UploadStatus == UploadStatus.Uploaded
        && TranscodedAt is null
        && TranscodeAttempts < MaximoDeTentativasDeConversao
        && DeletedAt is null;

    /// <summary>Soft delete (DELETE da API só marca; o arquivo segue no storage para auditoria).</summary>
    public DateTime? DeletedAt { get; set; }

    public ServiceOrder? ServiceOrder { get; set; }

    /// <summary>Visibilidade padrão por natureza e etapa do anexo (DOMINIO §2.6).</summary>
    public static bool VisibilidadePadrao(AttachmentKind kind, AttachmentStage? stage) => kind switch
    {
        AttachmentKind.Photo or AttachmentKind.Video =>
            stage is null or AttachmentStage.CheckIn or AttachmentStage.Diagnosis or AttachmentStage.Delivery or AttachmentStage.Execution,
        AttachmentKind.Invoice => true,
        _ => false,
    };
}
