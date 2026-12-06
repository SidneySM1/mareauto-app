using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Customers;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Clientes;

/// <summary>CPF/CNPJ únicos por tenant quando preenchidos (RN-02) e busca sem acento (CLI-01).</summary>
public sealed class CustomerDocumentoTests : ClientesTestBase
{
    private const string Cpf = "12345678909";
    private const string Cnpj = "12345678000199";

    [Fact]
    public void Mesmo_cpf_no_mesmo_tenant_e_recusado()
    {
        using var db = NovoNoTenant(TenantA);
        db.Customers.Add(NovoCliente(TenantA, "Sidney Mota", "5585999990000", Cpf));
        db.SaveChanges();

        db.Customers.Add(NovoCliente(TenantA, "Outro Sidney", "5585988880000", Cpf));
        Assert.ThrowsAny<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public void Mesmo_cpf_em_tenants_diferentes_e_permitido()
    {
        using (var a = NovoNoTenant(TenantA))
        {
            a.Customers.Add(NovoCliente(TenantA, "Sidney A", "5585999990000", Cpf));
            a.SaveChanges();
        }

        using var b = NovoNoTenant(TenantB);
        b.Customers.Add(NovoCliente(TenantB, "Sidney B", "5585999990000", Cpf));
        b.SaveChanges();

        Assert.Single(b.Customers.ToList());                              // recorte de tenant em pé
        Assert.Equal(2, b.Customers.IgnoreQueryFilters().Count());
    }

    [Fact]
    public void Varios_clientes_sem_documento_convivem()
    {
        using var db = NovoNoTenant(TenantA);
        db.Customers.Add(NovoCliente(TenantA, "Sem Doc 1", "5585999990001"));
        db.Customers.Add(NovoCliente(TenantA, "Sem Doc 2", "5585999990002"));
        db.Customers.Add(NovoCliente(TenantA, "Sem Doc 3", "5585999990003"));
        db.SaveChanges();

        Assert.Equal(3, db.Customers.Count());
    }

    [Fact]
    public void Cnpj_tambem_e_unico_por_tenant()
    {
        using var db = NovoNoTenant(TenantA);
        db.Customers.Add(NovoCliente(TenantA, "Transportes Maré LTDA", "5585999990010", Cnpj, CustomerType.Company));
        db.SaveChanges();

        db.Customers.Add(NovoCliente(TenantA, "Outra Razão", "5585999990011", Cnpj, CustomerType.Company));
        Assert.ThrowsAny<DbUpdateException>(() => db.SaveChanges());
    }

    [Fact]
    public async Task Busca_por_documento_acha_o_duplicado()
    {
        using var db = NovoNoTenant(TenantA);
        db.Customers.Add(NovoCliente(TenantA, "Sidney Mota", "5585999990000", Cpf));
        await db.SaveChangesAsync();

        var busca = new CustomerSearchService(db);
        Assert.NotNull(await busca.PorDocumentoAsync("123.456.789-09", CancellationToken.None));
        Assert.Null(await busca.PorDocumentoAsync("98765432100", CancellationToken.None));
    }

    [Fact]
    public async Task Busca_sem_acento_por_nome_telefone_documento_e_email()
    {
        using var db = NovoNoTenant(TenantA);
        var cliente = NovoCliente(TenantA, "José Antônio Gonçalves", "5585912345678", Cpf);
        cliente.Email = "jose@email.local";
        cliente.AtualizarSearchText();
        db.Customers.Add(cliente);
        await db.SaveChangesAsync();

        var busca = new CustomerSearchService(db);

        // Nome sem acento, em minúsculas e no meio da string.
        Assert.Single(busca.Aplicar(db.Customers, "jose antonio").ToList());
        Assert.Single(busca.Aplicar(db.Customers, "GONCALVES").ToList());
        // Telefone mascarado: só os dígitos importam.
        Assert.Single(busca.Aplicar(db.Customers, "(85) 91234").ToList());
        // Documento e e-mail também caem no SearchText.
        Assert.Single(busca.Aplicar(db.Customers, "123.456.789-09").ToList());
        Assert.Single(busca.Aplicar(db.Customers, "email.local").ToList());
        Assert.Empty(busca.Aplicar(db.Customers, "maria").ToList());
    }

    [Fact]
    public async Task Lookup_por_telefone_normaliza_a_entrada()
    {
        using var db = NovoNoTenant(TenantA);
        db.Customers.Add(NovoCliente(TenantA, "Sidney Mota", "5585999990000"));
        await db.SaveChangesAsync();

        var busca = new CustomerSearchService(db);
        Assert.NotNull(await busca.PorTelefoneAsync("(85) 99999-0000", CancellationToken.None));
        Assert.NotNull(await busca.PorTelefoneAsync("5585999990000", CancellationToken.None));
        Assert.Null(await busca.PorTelefoneAsync("telefone-torto", CancellationToken.None));
    }

    [Fact]
    public void Documentos_do_seed_demo_tem_digito_verificador_valido()
    {
        // Um CPF inválido no demo faria a própria tela de edição recusar o cliente semeado.
        for (var i = 0; i < 30; i++)
        {
            Assert.True(Documentos.CpfValido(Infrastructure.Data.Seed.SeedData.CpfDemo(100_000_000 + i * 1_234_567)));
            Assert.True(Documentos.CnpjValido(Infrastructure.Data.Seed.SeedData.CnpjDemo(10_000_000 + i * 7_654_321)));
        }
    }

    [Fact]
    public void SearchText_cobre_nome_fantasia_telefones_documento_e_email()
    {
        var cliente = new Customer
        {
            Name = "Transportes Maré Alta LTDA",
            TradeName = "Maré Transportes",
            Phone = "5585999990000",
            Phone2 = "558533334444",
            Document = Cnpj,
            Email = "Contato@Mare.LOCAL",
        };
        cliente.AtualizarSearchText();

        Assert.Contains("transportes mare alta", cliente.SearchText);
        Assert.Contains("mare transportes", cliente.SearchText);
        Assert.Contains("5585999990000", cliente.SearchText);
        Assert.Contains(Cnpj, cliente.SearchText);
        Assert.Contains("contato@mare.local", cliente.SearchText);
    }
}
