using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Customers;

/// <summary>Estado vigente dos consentimentos de um cliente (o que a API devolve e o worker consulta).</summary>
public sealed record ConsentimentoVigente(bool Transacional, bool Marketing);

/// <summary>
/// Concede, revoga e consulta consentimento por finalidade (CLI-03; RN-08), mantendo as flags
/// derivadas <c>Customer.WhatsAppTransactionalAllowed</c>/<c>WhatsAppMarketingAllowed</c> coerentes.
///
/// A tabela é append-only: cada decisão é uma linha nova e vale a mais recente por (canal, finalidade).
/// Nenhum método chama <c>SaveChanges</c> — quem chama confirma com <c>IUnitOfWork.CommitAsync</c>,
/// para o consentimento, o <c>ActivityLog</c> e o evento entrarem na mesma transação.
/// </summary>
public interface IConsentService
{
    /// <summary>
    /// Consentimentos que o cadastro inicial já produz: transacional NASCE concedido quando o telefone
    /// recebe WhatsApp (execução do contrato — não bloqueia o check-in); marketing só com opt-in
    /// explícito (<paramref name="marketing"/> = true).
    /// </summary>
    void SemearNoCadastro(Customer cliente, bool? marketing, ConsentSource origem, Guid? usuarioId, string? evidencia, string? ip = null);

    /// <summary>Registra uma decisão (conceder/revogar) e recalcula as flags derivadas do cliente.</summary>
    CustomerConsent Registrar(Customer cliente, ConsentChannel canal, ConsentPurpose finalidade, bool concedido,
        ConsentSource origem, string? evidencia, Guid? usuarioId, string? ip = null, Guid? aceiteId = null);

    /// <summary>Revoga marketing (e, se pedido, também transacional) — usado pelo opt-out público e pela palavra SAIR.</summary>
    void Revogar(Customer cliente, bool marketing, bool transacional, ConsentSource origem, string? evidencia,
        Guid? usuarioId, string? ip = null);

    /// <summary>Histórico (mais recente primeiro) para a ficha do cliente.</summary>
    Task<IReadOnlyList<CustomerConsent>> HistoricoAsync(Guid clienteId, CancellationToken ct);

    /// <summary>Estado vigente lido do histórico (não das flags) — é o que a auditoria considera verdade.</summary>
    Task<ConsentimentoVigente> VigenteAsync(Guid clienteId, ConsentChannel canal, CancellationToken ct);

    /// <summary>Recalcula as flags derivadas a partir dos registros já carregados/no banco.</summary>
    Task RecalcularFlagsAsync(Customer cliente, CancellationToken ct);
}

public sealed class ConsentService : IConsentService
{
    public const string EvidenciaCadastro = "cadastro na recepção";

    private readonly AppDbContext _db;

    public ConsentService(AppDbContext db) => _db = db;

    public void SemearNoCadastro(Customer cliente, bool? marketing, ConsentSource origem, Guid? usuarioId, string? evidencia, string? ip = null)
    {
        // Transacional derivado do cadastro: existe porque o cliente contratou o serviço, não porque
        // marcou uma caixinha. Sem WhatsApp no telefone, nasce negado (não há canal para usar).
        Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Transactional, cliente.PhoneIsWhatsApp,
            origem, evidencia ?? EvidenciaCadastro, usuarioId, ip);

        if (marketing is not null)
            Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Marketing, marketing.Value,
                origem, evidencia ?? EvidenciaCadastro, usuarioId, ip);
    }

    public CustomerConsent Registrar(Customer cliente, ConsentChannel canal, ConsentPurpose finalidade, bool concedido,
        ConsentSource origem, string? evidencia, Guid? usuarioId, string? ip = null, Guid? aceiteId = null)
    {
        var registro = new CustomerConsent
        {
            TenantId = cliente.TenantId,
            CustomerId = cliente.Id,
            Customer = cliente,
            Channel = canal,
            Purpose = finalidade,
            Granted = concedido,
            Source = origem,
            EvidenceText = Corta(evidencia, 300),
            CapturedByUserId = usuarioId,
            Ip = Corta(ip, 45),
            AcceptanceRecordId = aceiteId,
        };
        _db.CustomerConsents.Add(registro);
        cliente.Consents.Add(registro);

        if (canal == ConsentChannel.WhatsApp)
        {
            if (finalidade == ConsentPurpose.Transactional) cliente.WhatsAppTransactionalAllowed = concedido;
            else cliente.WhatsAppMarketingAllowed = concedido;
        }

        return registro;
    }

    public void Revogar(Customer cliente, bool marketing, bool transacional, ConsentSource origem, string? evidencia,
        Guid? usuarioId, string? ip = null)
    {
        if (marketing)
            Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Marketing, false, origem, evidencia, usuarioId, ip);
        if (transacional)
            Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Transactional, false, origem, evidencia, usuarioId, ip);
    }

    public async Task<IReadOnlyList<CustomerConsent>> HistoricoAsync(Guid clienteId, CancellationToken ct) =>
        await _db.CustomerConsents
            .Where(c => c.CustomerId == clienteId)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

    public async Task<ConsentimentoVigente> VigenteAsync(Guid clienteId, ConsentChannel canal, CancellationToken ct)
    {
        var registros = await _db.CustomerConsents
            .Where(c => c.CustomerId == clienteId && c.Channel == canal)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        return new ConsentimentoVigente(
            Ultimo(registros, ConsentPurpose.Transactional),
            Ultimo(registros, ConsentPurpose.Marketing));
    }

    public async Task RecalcularFlagsAsync(Customer cliente, CancellationToken ct)
    {
        // Considera também o que está só no ChangeTracker (registro criado nesta mesma transação).
        var pendentes = _db.ChangeTracker.Entries<CustomerConsent>()
            .Where(e => e.Entity.CustomerId == cliente.Id && e.State == EntityState.Added)
            .Select(e => e.Entity)
            .ToList();

        var gravados = await _db.CustomerConsents
            .Where(c => c.CustomerId == cliente.Id && c.Channel == ConsentChannel.WhatsApp)
            .OrderByDescending(c => c.CreatedAt)
            .ToListAsync(ct);

        var todos = pendentes.Concat(gravados)
            .Where(c => c.Channel == ConsentChannel.WhatsApp)
            .OrderByDescending(c => c.CreatedAt)
            .ToList();

        cliente.WhatsAppTransactionalAllowed = Ultimo(todos, ConsentPurpose.Transactional);
        cliente.WhatsAppMarketingAllowed = Ultimo(todos, ConsentPurpose.Marketing);
    }

    /// <summary>Decisão vigente: o registro mais recente da finalidade; sem registro, negado.</summary>
    private static bool Ultimo(IEnumerable<CustomerConsent> registros, ConsentPurpose finalidade) =>
        registros.FirstOrDefault(c => c.Purpose == finalidade)?.Granted ?? false;

    private static string? Corta(string? valor, int max) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Length <= max ? valor.Trim() : valor.Trim()[..max];
}
