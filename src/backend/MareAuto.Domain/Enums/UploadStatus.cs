namespace MareAuto.Domain.Enums;

/// <summary>
/// Estado do upload do anexo (DOMINIO §7; OS-03). A OS NASCE ANTES DE O UPLOAD TERMINAR: o wizard
/// reserva ids <see cref="Pending"/> e o navegador completa depois com
/// <c>PUT /api/os/{id}/anexos/{anexoId}</c>.
/// </summary>
public enum UploadStatus
{
    Pending,
    Uploaded,
    Failed,
}
