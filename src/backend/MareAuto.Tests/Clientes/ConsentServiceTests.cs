using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Customers;

namespace MareAuto.Tests.Clientes;

/// <summary>
/// Consentimento por finalidade (CLI-03; RN-08): transacional derivado do cadastro, marketing por
/// opt-in e flags derivadas do registro MAIS RECENTE.
/// </summary>
public sealed class ConsentServiceTests : ClientesTestBase
{
    [Fact]
    public async Task Transacional_nasce_concedido_quando_o_telefone_tem_whatsapp()
    {
        using var db = NovoNoTenant(TenantA);
        var servico = new ConsentService(db);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);

        servico.SemearNoCadastro(cliente, marketing: null, ConsentSource.Registration, usuarioId: null, evidencia: null);
        await db.SaveChangesAsync();

        Assert.True(cliente.WhatsAppTransactionalAllowed);
        Assert.False(cliente.WhatsAppMarketingAllowed);

        var registros = await servico.HistoricoAsync(cliente.Id, CancellationToken.None);
        var transacional = Assert.Single(registros);
        Assert.Equal(ConsentPurpose.Transactional, transacional.Purpose);
        Assert.True(transacional.Granted);
        Assert.Equal(ConsentSource.Registration, transacional.Source);
        Assert.Equal(ConsentService.EvidenciaCadastro, transacional.EvidenceText);
    }

    [Fact]
    public async Task Sem_whatsapp_no_telefone_o_transacional_nasce_negado()
    {
        using var db = NovoNoTenant(TenantA);
        var servico = new ConsentService(db);
        var cliente = NovoCliente(TenantA, temWhatsApp: false);
        db.Customers.Add(cliente);

        servico.SemearNoCadastro(cliente, marketing: null, ConsentSource.Registration, null, null);
        await db.SaveChangesAsync();

        Assert.False(cliente.WhatsAppTransactionalAllowed);
        var vigente = await servico.VigenteAsync(cliente.Id, ConsentChannel.WhatsApp, CancellationToken.None);
        Assert.False(vigente.Transacional);
    }

    [Fact]
    public async Task Marketing_so_existe_com_opt_in_explicito()
    {
        using var db = NovoNoTenant(TenantA);
        var servico = new ConsentService(db);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);

        servico.SemearNoCadastro(cliente, marketing: true, ConsentSource.CheckIn, usuarioId: null,
            evidencia: "autorizou no termo de check-in");
        await db.SaveChangesAsync();

        Assert.True(cliente.WhatsAppMarketingAllowed);
        var vigente = await servico.VigenteAsync(cliente.Id, ConsentChannel.WhatsApp, CancellationToken.None);
        Assert.True(vigente.Marketing);
        Assert.True(vigente.Transacional);
    }

    [Fact]
    public async Task Vale_o_registro_mais_recente_por_finalidade()
    {
        using var db = NovoNoTenant(TenantA);
        var servico = new ConsentService(db);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        servico.SemearNoCadastro(cliente, marketing: true, ConsentSource.Registration, null, null);
        await db.SaveChangesAsync();

        // Revoga, depois volta a conceder: o histórico tem três linhas de marketing e vale a última.
        // As datas são fixadas na mão porque DateTime.UtcNow tem granularidade de ~15 ms no Windows e
        // três registros do mesmo teste cairiam no mesmo instante.
        var revogacao = servico.Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Marketing, false,
            ConsentSource.Inbound, "respondeu SAIR", null);
        revogacao.CreatedAt = DateTime.UtcNow.AddMinutes(1);
        await db.SaveChangesAsync();
        Assert.False(cliente.WhatsAppMarketingAllowed);

        var volta = servico.Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Marketing, true,
            ConsentSource.Reception, "pediu para voltar a receber", null);
        volta.CreatedAt = DateTime.UtcNow.AddMinutes(2);
        await db.SaveChangesAsync();

        await servico.RecalcularFlagsAsync(cliente, CancellationToken.None);
        Assert.True(cliente.WhatsAppMarketingAllowed);

        var historico = await servico.HistoricoAsync(cliente.Id, CancellationToken.None);
        Assert.Equal(4, historico.Count);                                   // 1 transacional + 3 de marketing
        Assert.Equal(ConsentSource.Reception, historico[0].Source);         // mais recente primeiro
    }

    [Fact]
    public async Task Opt_out_de_marketing_nao_derruba_o_transacional()
    {
        using var db = NovoNoTenant(TenantA);
        var servico = new ConsentService(db);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        servico.SemearNoCadastro(cliente, marketing: true, ConsentSource.Registration, null, null);
        await db.SaveChangesAsync();

        var revogacao = servico.Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Marketing, false,
            ConsentSource.PublicLink, "decisão do cliente na página de preferências", usuarioId: null, ip: "203.0.113.7");
        revogacao.CreatedAt = DateTime.UtcNow.AddMinutes(1);
        await db.SaveChangesAsync();

        Assert.False(cliente.WhatsAppMarketingAllowed);
        Assert.True(cliente.WhatsAppTransactionalAllowed);

        var historico = await servico.HistoricoAsync(cliente.Id, CancellationToken.None);
        Assert.Equal("203.0.113.7", historico[0].Ip);
        Assert.Equal(ConsentSource.PublicLink, historico[0].Source);
    }

    [Fact]
    public async Task Sem_registro_nenhum_a_finalidade_e_negada()
    {
        using var db = NovoNoTenant(TenantA);
        var servico = new ConsentService(db);
        var cliente = NovoCliente(TenantA);
        db.Customers.Add(cliente);
        await db.SaveChangesAsync();

        var vigente = await servico.VigenteAsync(cliente.Id, ConsentChannel.WhatsApp, CancellationToken.None);
        Assert.False(vigente.Transacional);
        Assert.False(vigente.Marketing);
    }
}
