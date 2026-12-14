using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Um aparelho da EQUIPE inscrito para receber push no navegador (Web Push, RFC 8030/8291).
/// Uma linha por par (pessoa, navegador): o mesmo mecânico tem uma do celular e outra do computador
/// da bancada, e cada uma precisa receber — por isso a chave não é o usuário.
///
/// <para>
/// <b>Por que não existe linha de CLIENTE aqui.</b> O dono do carro é avisado por WhatsApp, que já
/// funciona e chega sem ele instalar nada. Push exige o site aberto uma vez, permissão concedida e,
/// no iPhone, o app na tela inicial — três passos que ninguém pede ao cliente.
/// </para>
///
/// <para>
/// <see cref="P256dh"/> e <see cref="Auth"/> vêm do navegador e são o material da criptografia do
/// corpo (RFC 8291): sem eles o serviço de push até aceita a mensagem, mas o aparelho não consegue
/// abrir. São armazenados como o navegador os entrega, em base64url.
/// </para>
///
/// <para>
/// <b>Inscrição morta não é apagada na primeira falha.</b> Só <c>404</c>/<c>410</c> do serviço de
/// push significam "este endereço não existe mais" — qualquer outro erro é transitório (rede, 500,
/// 429) e apagar ali deixaria a pessoa sem aviso sem ela ter feito nada. Daí
/// <see cref="DesativadaEm"/> em vez de <c>DELETE</c>: o motivo fica legível e a pessoa pode se
/// inscrever de novo pelo mesmo botão.
/// </para>
/// </summary>
public class PushSubscription : TenantEntity
{
    /// <summary>Quem recebe. Sempre alguém da equipe: o sino só existe para a equipe.</summary>
    public Guid UserId { get; set; }

    /// <summary>URL do serviço de push do navegador (FCM, Mozilla, WNS). Única no sistema.</summary>
    public string Endpoint { get; set; } = string.Empty;

    /// <summary>Chave pública P-256 do navegador, base64url (65 bytes decodificados).</summary>
    public string P256dh { get; set; } = string.Empty;

    /// <summary>Segredo de autenticação do navegador, base64url (16 bytes decodificados).</summary>
    public string Auth { get; set; } = string.Empty;

    /// <summary>
    /// Para a pessoa reconhecer o aparelho numa lista ("Chrome no Android"). Só informativo — nunca
    /// entra em decisão de envio.
    /// </summary>
    public string? UserAgent { get; set; }

    /// <summary>Último push aceito pelo serviço. Nulo = ainda não recebeu nenhum.</summary>
    public DateTime? UltimoEnvioEm { get; set; }

    /// <summary>Quando o serviço de push disse que este endereço não existe mais.</summary>
    public DateTime? DesativadaEm { get; set; }

    /// <summary>Último erro de envio, para a inscrição morta dizer por que morreu.</summary>
    public string? UltimoErro { get; set; }

    public bool Ativa => DesativadaEm is null;
}
