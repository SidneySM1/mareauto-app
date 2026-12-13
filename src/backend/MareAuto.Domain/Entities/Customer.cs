using MareAuto.Domain.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.Domain.Entities;

/// <summary>
/// Cliente da oficina — PF ou PJ (DOMINIO §2.3; CLI-01). Mínimo para existir: nome + telefone (RN-01).
/// <see cref="Document"/> guarda CPF/CNPJ só com o conteúdo (dígitos, ou letras+dígitos no CNPJ
/// alfanumérico) e é único por tenant quando preenchido (RN-02).
///
/// As duas flags <see cref="WhatsAppTransactionalAllowed"/> e <see cref="WhatsAppMarketingAllowed"/> são
/// DERIVADAS do último <see cref="CustomerConsent"/> de cada finalidade: existem para o
/// <c>OutboxWorker</c> decidir o envio com uma leitura só, e quem as recalcula é o
/// <c>ConsentService</c> — nunca escreva nelas na mão.
/// </summary>
public class Customer : TenantEntity
{
    public CustomerType Type { get; set; } = CustomerType.Individual;

    /// <summary>Nome da pessoa (PF) ou razão social (PJ).</summary>
    public string Name { get; set; } = string.Empty;

    /// <summary>Nome fantasia (só PJ).</summary>
    public string? TradeName { get; set; }

    /// <summary>CPF (11 dígitos) ou CNPJ (14 posições) sem máscara; nulo quando não informado.</summary>
    public string? Document { get; set; }

    /// <summary>E.164 sem <c>+</c> (<c>5585999990000</c>), normalizado por <see cref="Telefone"/>.</summary>
    public string Phone { get; set; } = string.Empty;

    public string? Phone2 { get; set; }

    /// <summary>O telefone principal recebe WhatsApp. Padrão true (RN-01).</summary>
    public bool PhoneIsWhatsApp { get; set; } = true;

    public string? Email { get; set; }

    /// <summary>Data de nascimento (PF) — alimenta <c>customer.birthday</c>, disparado pelo job de `lembretes`.</summary>
    public DateOnly? BirthDate { get; set; }

    public string? Street { get; set; }
    public string? Number { get; set; }
    public string? Complement { get; set; }
    public string? District { get; set; }
    public string? City { get; set; }
    public string? State { get; set; }
    public string? ZipCode { get; set; }

    public string? Notes { get; set; }

    /// <summary>Etiquetas livres (frota, indicação, VIP…). <c>text[]</c> no PostgreSQL.</summary>
    public string[]? Tags { get; set; }

    /// <summary>Indicação, Google, Passante, Radar, Outro (CLI-01).</summary>
    public string? Source { get; set; }

    public Guid? ReferredByCustomerId { get; set; }

    public PreferredChannel PreferredChannel { get; set; } = PreferredChannel.WhatsApp;

    /// <summary>Desconto contratual de frota/PJ, sugerido como item <c>Discount</c> no orçamento (RN-13).</summary>
    public decimal? DefaultDiscountPercent { get; set; }

    /// <summary>Derivado do consentimento mais recente (canal WhatsApp, finalidade Transactional).</summary>
    public bool WhatsAppTransactionalAllowed { get; set; } = true;

    /// <summary>Derivado do consentimento mais recente (canal WhatsApp, finalidade Marketing).</summary>
    public bool WhatsAppMarketingAllowed { get; set; }

    /// <summary>Atualizado quando uma OS do cliente vai para <c>Delivered</c> (módulo `os`).</summary>
    public DateTime? LastVisitAt { get; set; }

    /// <summary>
    /// Versão do token de escopo <c>optout</c> (FUN-11). Incrementar revoga todos os links
    /// <c>/p/optout/{token}</c> já enviados ao cliente.
    /// </summary>
    public int PublicTokenVersion { get; set; } = 1;

    public bool IsActive { get; set; } = true;

    /// <summary>
    /// Nome + fantasia + telefones + documento + e-mail sem acento e em minúsculas, para busca com
    /// trigram (DOMINIO §1). Mantida por <see cref="AtualizarSearchText"/> a cada escrita: a coluna não é
    /// gerada pelo banco porque <c>unaccent()</c> não é imutável e o PostgreSQL recusa a expressão.
    /// </summary>
    public string SearchText { get; set; } = string.Empty;

    public ICollection<CustomerContact> Contacts { get; set; } = new List<CustomerContact>();
    public ICollection<CustomerConsent> Consents { get; set; } = new List<CustomerConsent>();

    /// <summary>Primeiro nome para os templates (<c>{{cliente.primeiroNome}}</c>).</summary>
    public string PrimeiroNome =>
        string.IsNullOrWhiteSpace(Name) ? string.Empty : Name.Trim().Split(' ', StringSplitOptions.RemoveEmptyEntries)[0];

    /// <summary>O que aparece na interface: fantasia quando houver (PJ), senão o nome/razão social.</summary>
    public string NomeExibicao => string.IsNullOrWhiteSpace(TradeName) ? Name : TradeName;

    /// <summary>
    /// O que falta para mandar WhatsApp a ESTE cliente AGORA — a regra única de
    /// <see cref="ConsentimentoDeWhatsApp"/> aplicada aos campos do cadastro. Quem mostra o motivo
    /// na tela (o cartão do Radar) e quem decide o envio (despachante, Match) leem daqui, para
    /// nunca discordarem.
    /// </summary>
    public ImpedimentoDeWhatsApp ImpedimentoDoWhatsApp(bool marketing) =>
        ConsentimentoDeWhatsApp.Avaliar(Phone, PhoneIsWhatsApp, WhatsAppMarketingAllowed, WhatsAppTransactionalAllowed, marketing);

    /// <inheritdoc cref="ImpedimentoDoWhatsApp"/>
    public bool PodeReceberWhatsApp(bool marketing) =>
        ImpedimentoDoWhatsApp(marketing) is ImpedimentoDeWhatsApp.Nenhum;

    /// <summary>Recalcula <see cref="SearchText"/>. Chame sempre que nome, telefone, documento ou e-mail mudarem.</summary>
    public void AtualizarSearchText() =>
        SearchText = NormalizarBusca(string.Join(' ',
            new[] { Name, TradeName, Phone, Phone2, Document, Email }.Where(v => !string.IsNullOrWhiteSpace(v))));

    /// <summary>
    /// Minúsculas, sem acento e com espaços colapsados — o mesmo tratamento aplicado ao termo digitado,
    /// para "jose" achar "José" (CLI/DOMINIO §1). Fica aqui, e não em <c>Domain/Common</c>, porque
    /// <c>Common</c> é da fundação e este módulo não edita arquivo de outro dono.
    /// </summary>
    public static string NormalizarBusca(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return string.Empty;
        var decomposto = valor.Normalize(System.Text.NormalizationForm.FormD);
        var sb = new System.Text.StringBuilder(decomposto.Length);
        var espaco = true;
        foreach (var c in decomposto)
        {
            if (System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c) == System.Globalization.UnicodeCategory.NonSpacingMark)
                continue;
            if (char.IsWhiteSpace(c))
            {
                if (!espaco) { sb.Append(' '); espaco = true; }
                continue;
            }
            sb.Append(char.ToLowerInvariant(c));
            espaco = false;
        }
        return sb.ToString().TrimEnd();
    }
}
