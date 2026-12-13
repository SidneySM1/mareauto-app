namespace MareAuto.Domain.Common;

/// <summary>
/// O que falta para poder mandar WhatsApp a um cliente. A ordem dos valores é a ordem em que o
/// problema é reportado: o que falta PRIMEIRO é o que a tela mostra, porque é o primeiro que a
/// recepção tem como resolver.
/// </summary>
public enum ImpedimentoDeWhatsApp
{
    /// <summary>Dá para mandar.</summary>
    Nenhum = 0,

    /// <summary>Cliente sem telefone nenhum — o que falta é CONTATO, não autorização.</summary>
    SemContato,

    /// <summary>Tem telefone, mas o cadastro diz que aquele número não recebe WhatsApp.</summary>
    SemWhatsApp,

    /// <summary>Tem WhatsApp e PEDIU para não receber (desta finalidade).</summary>
    SemAutorizacao,
}

/// <summary>
/// <b>A regra de "pode mandar WhatsApp para este cliente", em um lugar só.</b>
///
/// <para>
/// Ela estava escrita de novo em cada lugar que precisava dela — gerador do Radar, cartão do Radar,
/// prévia do Match, o próprio Match, <c>NotificationDispatcher</c> e <c>OutboxWorker</c> — e isso
/// não é só repetição: é a tela podendo DISCORDAR do envio. Em 12/12/2026 o cartão do Radar
/// prometia "Match" para trinta clientes cujo consentimento tinha sido revogado, porque o cartão
/// lia uma cópia antiga da resposta e o despachante lia a de agora. Com a regra aqui, as duas
/// perguntas são a MESMA pergunta, e a única diferença legítima passa a ser QUANDO ela é feita.
/// </para>
///
/// <para>
/// As três condições (telefone, telefone que é WhatsApp, consentimento da finalidade) são as de
/// <c>DOMINIO.md</c> §2.3 e §5.1 e as mesmas que <c>NOTIFICACOES.md</c> §7 item 3 cobra do
/// despachante. A finalidade importa: marketing (Radar, campanhas, aniversário) olha
/// <c>WhatsAppMarketingAllowed</c>; transacional (OS pronta, orçamento) olha
/// <c>WhatsAppTransactionalAllowed</c>, que nasce ligado.
/// </para>
/// </summary>
public static class ConsentimentoDeWhatsApp
{
    /// <summary>
    /// O que falta, ou <see cref="ImpedimentoDeWhatsApp.Nenhum"/>. <paramref name="marketing"/>
    /// escolhe QUAL consentimento vale — a mesma escolha que <c>NotificationRule.IsMarketing</c>
    /// faz no despachante.
    /// </summary>
    public static ImpedimentoDeWhatsApp Avaliar(string? telefone, bool telefoneEhWhatsApp,
        bool marketingPermitido, bool transacionalPermitido, bool marketing)
    {
        if (string.IsNullOrWhiteSpace(telefone)) return ImpedimentoDeWhatsApp.SemContato;
        if (!telefoneEhWhatsApp) return ImpedimentoDeWhatsApp.SemWhatsApp;
        if (!(marketing ? marketingPermitido : transacionalPermitido)) return ImpedimentoDeWhatsApp.SemAutorizacao;
        return ImpedimentoDeWhatsApp.Nenhum;
    }

    /// <inheritdoc cref="Avaliar"/>
    public static bool Permite(string? telefone, bool telefoneEhWhatsApp,
        bool marketingPermitido, bool transacionalPermitido, bool marketing) =>
        Avaliar(telefone, telefoneEhWhatsApp, marketingPermitido, transacionalPermitido, marketing)
            is ImpedimentoDeWhatsApp.Nenhum;
}
