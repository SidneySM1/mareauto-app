using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Messaging;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Resolução de destinatários (NOTIFICACOES §1 e §8): papéis, <c>FallbackRoles</c> com e sem usuário
/// ativo do papel principal, e os usuários/papéis extras que o evento informa.
/// </summary>
public sealed class RecipientResolverTests : MensagensTestBase
{
    private static GenericDomainEvent Evento(Guid tenantId, params (string Chave, object? Valor)[] vars)
    {
        var d = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var (chave, valor) in vars) d[chave] = valor;
        return new GenericDomainEvent("service_order.parts_requested", tenantId, "ServiceOrder", Guid.CreateVersion7(), d);
    }

    private static NotificationRule Regra(Guid tenantId, UserRole[] papeis, UserRole[]? fallback = null)
    {
        var r = new NotificationRule { TenantId = tenantId, EventKey = "service_order.parts_requested" };
        r.DefinirPapeis(papeis);
        r.DefinirPapeisFallback(fallback);
        return r;
    }

    [Fact]
    public async Task Resolve_os_usuarios_ativos_do_papel()
    {
        await using var db = NovoDb();
        CriarUsuario(db, UserRole.Stock);
        CriarUsuario(db, UserRole.Receptionist);
        var resolver = new RecipientResolver(db, new MessagingLookupVazio());

        var membros = await resolver.EquipeAsync(TenantId, Regra(TenantId, [UserRole.Stock]), Evento(TenantId), default);

        Assert.Single(membros);
        Assert.Equal(UserRole.Stock, membros[0].Papel);
    }

    [Fact]
    public async Task Sem_usuario_do_papel_principal_cai_no_fallback()
    {
        await using var db = NovoDb();
        // Oficina sem estoquista: o pedido de peça cai na Recepção, em vez de sumir.
        CriarUsuario(db, UserRole.Receptionist);
        var resolver = new RecipientResolver(db, new MessagingLookupVazio());

        var membros = await resolver.EquipeAsync(TenantId,
            Regra(TenantId, [UserRole.Stock], [UserRole.Receptionist]), Evento(TenantId), default);

        Assert.Single(membros);
        Assert.Equal(UserRole.Receptionist, membros[0].Papel);
    }

    [Fact]
    public async Task Com_usuario_do_papel_principal_o_fallback_nao_entra()
    {
        await using var db = NovoDb();
        CriarUsuario(db, UserRole.Stock);
        CriarUsuario(db, UserRole.Receptionist);
        var resolver = new RecipientResolver(db, new MessagingLookupVazio());

        var membros = await resolver.EquipeAsync(TenantId,
            Regra(TenantId, [UserRole.Stock], [UserRole.Receptionist]), Evento(TenantId), default);

        Assert.Single(membros);
        Assert.Equal(UserRole.Stock, membros[0].Papel);
    }

    [Fact]
    public async Task Usuario_inativo_nao_recebe_nem_segura_o_fallback()
    {
        await using var db = NovoDb();
        CriarUsuario(db, UserRole.Stock, ativo: false);
        CriarUsuario(db, UserRole.Receptionist);
        var resolver = new RecipientResolver(db, new MessagingLookupVazio());

        var membros = await resolver.EquipeAsync(TenantId,
            Regra(TenantId, [UserRole.Stock], [UserRole.Receptionist]), Evento(TenantId), default);

        Assert.Single(membros);
        Assert.Equal(UserRole.Receptionist, membros[0].Papel);
    }

    [Fact]
    public async Task Usuario_citado_no_evento_entra_mesmo_fora_do_papel_da_regra()
    {
        await using var db = NovoDb();
        var mecanicoId = CriarUsuario(db, UserRole.Mechanic);
        CriarUsuario(db, UserRole.Stock);
        var resolver = new RecipientResolver(db, new MessagingLookupVazio());

        var evento = Evento(TenantId, (DomainEventKeys.DestinatariosUsuarios, new[] { mecanicoId }));
        var membros = await resolver.EquipeAsync(TenantId, Regra(TenantId, [UserRole.Stock]), evento, default);

        Assert.Equal(2, membros.Count);
        Assert.Contains(membros, m => m.Id == mecanicoId);
    }

    [Fact]
    public async Task Papel_citado_no_evento_entra_como_fila_da_os()
    {
        await using var db = NovoDb();
        CriarUsuario(db, UserRole.Sales);
        var resolver = new RecipientResolver(db, new MessagingLookupVazio());

        var evento = Evento(TenantId, (DomainEventKeys.DestinatariosPapeis, new[] { "Sales" }));
        var membros = await resolver.EquipeAsync(TenantId, Regra(TenantId, []), evento, default);

        Assert.Single(membros);
        Assert.Equal(UserRole.Sales, membros[0].Papel);
    }

    [Fact]
    public void Jid_do_grupo_vem_do_evento_e_depois_da_regra()
    {
        var regra = new NotificationRule { TenantId = TenantId, GroupJid = "regra@g.us" };

        Assert.Equal("regra@g.us", RecipientResolver.GrupoJid(regra, Evento(TenantId)));
        Assert.Equal("evento@g.us",
            RecipientResolver.GrupoJid(regra, Evento(TenantId, (DomainEventKeys.GrupoJid, "evento@g.us"))));
        Assert.Null(RecipientResolver.GrupoJid(new NotificationRule(), Evento(TenantId)));
    }

    [Fact]
    public async Task Cliente_sem_o_modulo_clientes_usa_o_telefone_que_o_evento_trouxe()
    {
        await using var db = NovoDb();
        var resolver = new RecipientResolver(db, new MessagingLookupVazio());
        var clienteId = Guid.CreateVersion7();

        var evento = new GenericDomainEvent("service_order.manual_message", TenantId, "Customer", clienteId,
            new Dictionary<string, object?>
            {
                [DomainEventKeys.TelefoneCliente] = "5585999990000",
                ["cliente.nome"] = "Sidney Mota",
            })
        { CustomerId = clienteId };

        var cliente = await resolver.ClienteAsync(TenantId, evento, default);

        Assert.NotNull(cliente);
        Assert.Equal("5585999990000", cliente.Telefone);
        Assert.Equal("Sidney", cliente.PrimeiroNome);
        Assert.True(cliente.TransacionalPermitido);
        Assert.False(cliente.MarketingPermitido);
    }
}
