using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Customers;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Clientes;

/// <summary>Anonimização e exportação LGPD (CLI-05).</summary>
public sealed class CustomerAnonimizacaoTests : ClientesTestBase
{
    private const string Cpf = "12345678909";

    [Fact]
    public async Task Anonimizar_apaga_dado_pessoal_e_mantem_o_registro()
    {
        using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA, "Sidney Mota", "5585999990000", Cpf);
        cliente.Email = "sidney@email.local";
        cliente.BirthDate = new DateOnly(1985, 4, 12);
        cliente.City = "Fortaleza";
        cliente.Street = "Av. Beira Mar";
        cliente.Notes = "Cliente antigo";
        cliente.Tags = ["antigo"];
        cliente.AtualizarSearchText();
        db.Customers.Add(cliente);
        db.CustomerContacts.Add(new CustomerContact
        {
            TenantId = TenantA, CustomerId = cliente.Id, Name = "Esposa", Phone = "5585988887777",
        });
        await db.SaveChangesAsync();

        var versaoAntes = cliente.PublicTokenVersion;
        var servico = new CustomerLgpdService(db, new ConsentService(db));
        await servico.AnonimizarAsync(cliente, usuarioId: null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Equal(CustomerLgpdService.NomeAnonimo, cliente.Name);
        Assert.Null(cliente.Document);
        Assert.Equal(string.Empty, cliente.Phone);
        Assert.Null(cliente.Phone2);
        Assert.Null(cliente.Email);
        Assert.Null(cliente.BirthDate);
        Assert.Null(cliente.City);
        Assert.Null(cliente.Street);
        Assert.Null(cliente.Notes);
        Assert.Null(cliente.Tags);
        Assert.False(cliente.IsActive);
        Assert.False(cliente.PhoneIsWhatsApp);
        Assert.Equal(PreferredChannel.None, cliente.PreferredChannel);

        // O registro continua existindo (OS e financeiro apontam para ele)…
        Assert.Equal(1, await db.Customers.CountAsync());
        // …sem contatos e sem link público válido.
        Assert.Empty(await db.CustomerContacts.ToListAsync());
        Assert.Equal(versaoAntes + 1, cliente.PublicTokenVersion);
        // E a busca não acha mais o nome antigo.
        Assert.DoesNotContain("sidney", cliente.SearchText);
    }

    [Fact]
    public async Task Anonimizar_revoga_os_dois_consentimentos_com_evidencia()
    {
        using var db = NovoNoTenant(TenantA);
        var consentimentos = new ConsentService(db);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        consentimentos.SemearNoCadastro(cliente, marketing: true, ConsentSource.Registration, null, null);
        await db.SaveChangesAsync();

        await new CustomerLgpdService(db, consentimentos).AnonimizarAsync(cliente, null, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.False(cliente.WhatsAppTransactionalAllowed);
        Assert.False(cliente.WhatsAppMarketingAllowed);

        var historico = await consentimentos.HistoricoAsync(cliente.Id, CancellationToken.None);
        var revogacoes = historico.Where(c => !c.Granted).ToList();
        Assert.Equal(2, revogacoes.Count);
        Assert.All(revogacoes, r => Assert.Contains("anonimização", r.EvidenceText));
    }

    [Fact]
    public async Task Anonimizar_o_documento_libera_o_cpf_para_outro_cliente()
    {
        using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA, "Sidney Mota", "5585999990000", Cpf);
        db.Customers.Add(cliente);
        await db.SaveChangesAsync();

        await new CustomerLgpdService(db, new ConsentService(db)).AnonimizarAsync(cliente, null, CancellationToken.None);
        await db.SaveChangesAsync();

        // O índice único é parcial: sem documento, a linha sai do índice e o CPF volta a estar livre.
        db.Customers.Add(NovoCliente(TenantA, "Homônimo", "5585988880000", Cpf));
        await db.SaveChangesAsync();
        Assert.Equal(2, await db.Customers.CountAsync());
    }

    [Fact]
    public async Task Exportar_traz_cliente_contatos_e_consentimentos()
    {
        using var db = NovoNoTenant(TenantA);
        var consentimentos = new ConsentService(db);
        var cliente = NovoCliente(TenantA, "Sidney Mota", "5585999990000", Cpf);
        db.Customers.Add(cliente);
        db.CustomerContacts.Add(new CustomerContact
        {
            TenantId = TenantA, CustomerId = cliente.Id, Name = "Esposa", Phone = "5585988887777",
        });
        consentimentos.SemearNoCadastro(cliente, marketing: true, ConsentSource.Registration, null, null);
        await db.SaveChangesAsync();

        var pacote = await new CustomerLgpdService(db, consentimentos).ExportarAsync(cliente, CancellationToken.None);
        var json = System.Text.Json.JsonSerializer.Serialize(pacote);

        Assert.Contains("Sidney Mota", json);
        Assert.Contains(Cpf, json);
        Assert.Contains("Esposa", json);
        Assert.Contains("Marketing", json);
        Assert.Contains("Transactional", json);
    }
}
