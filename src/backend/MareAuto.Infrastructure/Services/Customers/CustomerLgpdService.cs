using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Customers;

/// <summary>
/// Exportação e anonimização de dados pessoais (CLI-05; LGPD). Só Dono/Gerente chegam aqui
/// (<c>clientes.exportar</c> / <c>clientes.anonimizar</c>) e as duas ações são auditadas pelo endpoint.
/// </summary>
public interface ICustomerLgpdService
{
    /// <summary>Tudo o que o módulo `clientes` guarda do cliente, pronto para serializar em JSON.</summary>
    Task<object> ExportarAsync(Customer cliente, CancellationToken ct);

    /// <summary>
    /// Apaga os dados pessoais mantendo o histórico operacional: nome vira
    /// <see cref="NomeAnonimo"/>, telefone/documento/e-mail/endereço/nascimento/observações são
    /// limpos, contatos são removidos e os links públicos já enviados morrem
    /// (<c>PublicTokenVersion++</c>). OS, orçamentos e financeiro continuam de pé, apontando para um
    /// cliente sem identidade. Não chama <c>SaveChanges</c>.
    /// </summary>
    Task AnonimizarAsync(Customer cliente, Guid? usuarioId, CancellationToken ct);
}

public sealed class CustomerLgpdService : ICustomerLgpdService
{
    public const string NomeAnonimo = "Cliente removido";
    public const string ConfirmacaoEsperada = "ANONIMIZAR";

    private readonly AppDbContext _db;
    private readonly IConsentService _consentimentos;

    public CustomerLgpdService(AppDbContext db, IConsentService consentimentos)
    {
        _db = db;
        _consentimentos = consentimentos;
    }

    public async Task<object> ExportarAsync(Customer cliente, CancellationToken ct)
    {
        var contatos = await _db.CustomerContacts
            .Where(c => c.CustomerId == cliente.Id)
            .OrderBy(c => c.Name)
            .ToListAsync(ct);

        var consentimentos = await _consentimentos.HistoricoAsync(cliente.Id, ct);

        return new
        {
            geradoEm = DateTime.UtcNow,
            cliente = new
            {
                cliente.Id,
                tipo = cliente.Type.ToString(),
                cliente.Name,
                cliente.TradeName,
                cliente.Document,
                cliente.Phone,
                cliente.Phone2,
                cliente.PhoneIsWhatsApp,
                cliente.Email,
                cliente.BirthDate,
                endereco = new { cliente.Street, cliente.Number, cliente.Complement, cliente.District, cliente.City, cliente.State, cliente.ZipCode },
                cliente.Notes,
                cliente.Tags,
                cliente.Source,
                canalPreferido = cliente.PreferredChannel.ToString(),
                cliente.DefaultDiscountPercent,
                cliente.LastVisitAt,
                cliente.IsActive,
                cliente.CreatedAt,
                cliente.UpdatedAt,
            },
            contatos = contatos.Select(c => new
            {
                c.Id, c.Name, c.RoleLabel, c.Phone, c.Email, c.ReceivesMessages, c.IsPrimary, c.Notes, c.CreatedAt,
            }),
            consentimentos = consentimentos.Select(c => new
            {
                c.Id,
                canal = c.Channel.ToString(),
                finalidade = c.Purpose.ToString(),
                c.Granted,
                origem = c.Source.ToString(),
                c.EvidenceText,
                c.Ip,
                c.CreatedAt,
            }),
            // Veículos, OS, orçamentos, pagamentos e pesquisas são de outros módulos: o integrador
            // acrescenta as seções quando eles existirem (ver relatório do módulo).
            observacao = "Veículos, ordens de serviço e financeiro são exportados pelos respectivos módulos.",
        };
    }

    public async Task AnonimizarAsync(Customer cliente, Guid? usuarioId, CancellationToken ct)
    {
        // Revoga tudo antes de apagar: fica o registro de que o envio parou por anonimização, com data.
        _consentimentos.Revogar(cliente, marketing: true, transacional: true, ConsentSource.Reception,
            "anonimização de dados pessoais (LGPD)", usuarioId);

        var contatos = await _db.CustomerContacts.Where(c => c.CustomerId == cliente.Id).ToListAsync(ct);
        _db.CustomerContacts.RemoveRange(contatos);

        cliente.Name = NomeAnonimo;
        cliente.TradeName = null;
        cliente.Document = null;
        cliente.Phone = string.Empty;
        cliente.Phone2 = null;
        cliente.PhoneIsWhatsApp = false;
        cliente.Email = null;
        cliente.BirthDate = null;
        cliente.Street = null;
        cliente.Number = null;
        cliente.Complement = null;
        cliente.District = null;
        cliente.City = null;
        cliente.State = null;
        cliente.ZipCode = null;
        cliente.Notes = null;
        cliente.Tags = null;
        cliente.Source = null;
        cliente.ReferredByCustomerId = null;
        cliente.PreferredChannel = PreferredChannel.None;
        cliente.WhatsAppTransactionalAllowed = false;
        cliente.WhatsAppMarketingAllowed = false;
        cliente.IsActive = false;
        // Qualquer link /p/optout, /p/os ou /p/pesquisa já enviado para este cliente deixa de abrir.
        cliente.PublicTokenVersion++;
        cliente.AtualizarSearchText();
    }
}
