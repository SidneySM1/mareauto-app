using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Texto pt-BR de um evento por canal e público (DOMINIO §2.14; MSG-03). Corpo com variáveis
/// <c>{{a.b}}</c> e blocos condicionais <c>{{#a.b}}…{{/a.b}}</c> (NOTIFICACOES §2), limite de 1000
/// caracteres. <c>UX(TenantId, EventKey, Channel, Audience)</c>.
/// </summary>
public class MessageTemplate : TenantEntity
{
    public string EventKey { get; set; } = string.Empty;
    public TemplateChannel Channel { get; set; } = TemplateChannel.WhatsApp;
    public Audience Audience { get; set; } = Audience.Customer;

    /// <summary>Título do in-app e assunto do e-mail; nulo no WhatsApp.</summary>
    public string? Subject { get; set; }

    public string Body { get; set; } = string.Empty;

    /// <summary>Ainda igual ao seed — "Restaurar padrão" volta para cá e o seed pode atualizar.</summary>
    public bool IsSystemDefault { get; set; } = true;

    public Guid? UpdatedByUserId { get; set; }

    /// <summary>Limite de MSG-03: nenhuma mensagem sai com mais que isto.</summary>
    public const int TamanhoMaximo = 1000;
}
