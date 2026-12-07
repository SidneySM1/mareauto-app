using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Search;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Busca;

/// <summary>
/// <c>GlobalSearchService</c> (BUS-01, API §22): um termo, três grupos, e nada que atravesse a
/// fronteira da oficina.
/// </summary>
public class BuscaGlobalTests : BuscaBanco
{
    public BuscaGlobalTests() => Semear();

    // ───────────────────────── vazamento entre oficinas ─────────────────────────

    /// <summary>
    /// O teste que mais importa deste módulo. As duas oficinas têm "Sidney Mota", o telefone
    /// 5585999990000, o Civic ABC-1D23 e uma OS #1234 — tudo com os MESMOS termos de busca. Se o
    /// filtro de tenant falhar em qualquer uma das consultas, aparece aqui em dobro.
    /// </summary>
    [Theory]
    [InlineData("ABC1D23")]
    [InlineData("Sidney")]
    [InlineData("5585999990000")]
    [InlineData("1234")]
    [InlineData("Civic")]
    public async Task Busca_de_uma_oficina_nao_enxerga_dado_da_outra(string termo)
    {
        using var db = NoTenant(OficinaA);
        var a = await Servico(db).BuscarAsync(termo, Dono(), CancellationToken.None);

        Assert.All(a.Clientes, c => Assert.Equal(OficinaA, c.Cliente.TenantId));
        Assert.All(a.Veiculos, v => Assert.Equal(OficinaA, v.Veiculo.TenantId));
        Assert.All(a.Ordens, o => Assert.Equal(OficinaA, o.Os.TenantId));
        Assert.All(a.Veiculos.Where(v => v.Cliente is not null), v => Assert.Equal(OficinaA, v.Cliente!.TenantId));
        Assert.All(a.Ordens.Where(o => o.Cliente is not null), o => Assert.Equal(OficinaA, o.Cliente!.TenantId));
        Assert.All(a.Ordens.Where(o => o.Veiculo is not null), o => Assert.Equal(OficinaA, o.Veiculo!.TenantId));

        using var outro = NoTenant(OficinaB);
        var b = await Servico(outro).BuscarAsync(termo, Dono(), CancellationToken.None);

        Assert.All(b.Clientes, c => Assert.Equal(OficinaB, c.Cliente.TenantId));
        Assert.All(b.Veiculos, v => Assert.Equal(OficinaB, v.Veiculo.TenantId));
        Assert.All(b.Ordens, o => Assert.Equal(OficinaB, o.Os.TenantId));

        // E as duas acharam algo: um filtro que zera tudo "passaria" nas asserções acima.
        var achouA = a.Clientes.Count + a.Veiculos.Count + a.Ordens.Count;
        var achouB = b.Clientes.Count + b.Veiculos.Count + b.Ordens.Count;
        Assert.True(achouA > 0, $"a oficina A não achou nada para “{termo}”");
        Assert.True(achouB > 0, $"a oficina B não achou nada para “{termo}”");

        // Nenhum id aparece nas duas respostas.
        Assert.Empty(a.Clientes.Select(x => x.Cliente.Id).Intersect(b.Clientes.Select(x => x.Cliente.Id)));
        Assert.Empty(a.Veiculos.Select(x => x.Veiculo.Id).Intersect(b.Veiculos.Select(x => x.Veiculo.Id)));
        Assert.Empty(a.Ordens.Select(x => x.Os.Id).Intersect(b.Ordens.Select(x => x.Os.Id)));
    }

    [Fact]
    public async Task Placa_existente_na_outra_oficina_ainda_oferece_nova_entrada_aqui()
    {
        // A placa ABC-1D23 existe nas duas; numa terceira oficina (sem dados) tem de parecer nova.
        using var db = NoTenant(Guid.CreateVersion7());
        var r = await Servico(db).BuscarAsync("ABC-1D23", Dono(), CancellationToken.None);

        Assert.Empty(r.Veiculos);
        Assert.Equal("ABC1D23", r.PlacaSemVeiculo);
    }

    // ───────────────────────── veículos ─────────────────────────

    [Theory]
    [InlineData("ABC1D23")]
    [InlineData("abc-1d23")]
    [InlineData("ABC1323")]    // a MESMA placa no padrão antigo (Placa.ParaAntiga)
    [InlineData("ABC 1D23")]   // digitada com espaço: cai em texto e é achada pela forma colada
    public async Task Acha_veiculo_pela_placa_em_qualquer_grafia(string termo)
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync(termo, Dono(), CancellationToken.None);

        var achado = Assert.Single(r.Veiculos);
        Assert.Equal("ABC1D23", achado.Veiculo.Plate);
        Assert.Equal("Sidney Mota", achado.Cliente?.Name);
        Assert.Equal(new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc), achado.UltimaVisita);
        // Nunca oferecer "Nova entrada" com o carro na tela ao lado — é convite a cadastrar em dobro.
        Assert.Null(r.PlacaSemVeiculo);
    }

    [Fact]
    public async Task Modelo_com_ano_nao_e_confundido_com_placa()
    {
        // "GOL2015" casa com o padrão antigo de placa: se a detecção não exigisse um token único,
        // buscar "gol 2015" não acharia nenhum Gol e ofereceria "Nova entrada com a placa GOL-2015".
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync("gol 2015", Dono(), CancellationToken.None);

        Assert.Equal(TipoDetectado.Texto, r.Termo.Tipo);
        Assert.Null(r.PlacaSemVeiculo);
        Assert.Contains(r.Veiculos, v => v.Veiculo.ModelFamily == "Gol");
    }

    [Theory]
    [InlineData("Civic", "Civic")]
    [InlineData("civic", "Civic")]
    [InlineData("Gol", "Gol")]
    [InlineData("volks", "Gol")]
    public async Task Acha_veiculo_pela_familia_de_modelo(string termo, string familia)
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync(termo, Dono(), CancellationToken.None);

        Assert.NotEmpty(r.Veiculos);
        Assert.Contains(r.Veiculos, v => v.Veiculo.ModelFamily == familia);
    }

    [Fact]
    public async Task Placa_valida_que_nao_existe_oferece_nova_entrada()
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync("XYZ9A88", Dono(), CancellationToken.None);

        Assert.Equal(TipoDetectado.Placa, r.Termo.Tipo);
        Assert.Equal("XYZ9A88", r.PlacaSemVeiculo);
        Assert.Empty(r.Veiculos);
    }

    [Fact]
    public async Task Sem_os_criar_nao_oferece_nova_entrada()
    {
        using var db = NoTenant(OficinaA);
        var semCriar = new BuscaGlobalEscopo(true, true, true, PodeCriarOs: false, UserRole.Finance);
        var r = await Servico(db).BuscarAsync("XYZ9A88", semCriar, CancellationToken.None);

        Assert.Null(r.PlacaSemVeiculo);
    }

    // ───────────────────────── clientes ─────────────────────────

    [Theory]
    [InlineData("jose")]            // sem acento acha "José Antônio"
    [InlineData("José")]
    [InlineData("antonio")]
    public async Task Acha_cliente_por_nome_sem_acento(string termo)
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync(termo, Dono(), CancellationToken.None);

        Assert.Contains(r.Clientes, c => c.Cliente.Name.StartsWith("José"));
    }

    [Theory]
    [InlineData("5585999990000")]
    [InlineData("85999990000")]
    [InlineData("(85) 99999-0000")]
    public async Task Acha_cliente_pelo_telefone_com_ou_sem_mascara(string termo)
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync(termo, Dono(), CancellationToken.None);

        var achado = Assert.Single(r.Clientes);
        Assert.Equal("Sidney Mota", achado.Cliente.Name);
        Assert.Equal(1, achado.Veiculos);
    }

    [Theory]
    [InlineData("12345678909")]
    [InlineData("123.456.789-09")]
    public async Task Acha_cliente_pelo_documento(string termo)
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync(termo, Dono(), CancellationToken.None);

        Assert.Contains(r.Clientes, c => c.Cliente.Document == "12345678909");
    }

    [Fact]
    public async Task Telefone_tambem_traz_as_OS_do_cliente()
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync("5585999990000", Dono(), CancellationToken.None);

        Assert.Equal(TipoDetectado.Telefone, r.Termo.Tipo);
        Assert.NotEmpty(r.Ordens);
        Assert.All(r.Ordens, o => Assert.Equal("Sidney Mota", o.Cliente?.Name));
        // Aberta antes de entregue: a #1234 está em execução, a #1200 foi entregue.
        Assert.Equal(1234, r.Ordens[0].Os.Number);
    }

    [Fact]
    public async Task Telefone_que_nao_casa_com_ninguem_nao_traz_OS()
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync("5511333334444", Dono(), CancellationToken.None);

        Assert.Empty(r.Clientes);
        Assert.Empty(r.Ordens);
    }

    // ───────────────────────── ordens de serviço ─────────────────────────

    [Theory]
    [InlineData("1234")]
    [InlineData("#1234")]
    public async Task Acha_OS_pelo_numero(string termo)
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync(termo, Dono(), CancellationToken.None);

        Assert.Equal(TipoDetectado.Numero, r.Termo.Tipo);
        Assert.Contains(r.Ordens, o => o.Os.Number == 1234);
        var achada = r.Ordens.First(o => o.Os.Number == 1234);
        Assert.Equal("Sidney Mota", achada.Cliente?.Name);
        Assert.Equal("ABC1D23", achada.Veiculo?.Plate);
    }

    [Fact]
    public async Task Placa_tambem_acha_as_OS_daquele_carro()
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync("ABC-1D23", Dono(), CancellationToken.None);

        Assert.Equal(2, r.Ordens.Count);
        Assert.Equal(1234, r.Ordens[0].Os.Number);   // aberta primeiro
        Assert.Equal(1200, r.Ordens[1].Os.Number);
    }

    [Fact]
    public async Task Mecanico_so_ve_as_OS_dele()
    {
        var mecanicoId = Guid.CreateVersion7();

        Tenant.TenantId = null;
        using (var seed = Novo())
        {
            var os = seed.ServiceOrders.IgnoreQueryFilters().First(o => o.Number == 1234 && o.TenantId == OficinaA);
            os.LeadMechanicId = mecanicoId;
            seed.SaveChanges();
        }

        using var db = NoTenant(OficinaA);
        var escopo = new BuscaGlobalEscopo(true, true, true, true, UserRole.Mechanic, mecanicoId);
        var minhas = await Servico(db).BuscarAsync("ABC-1D23", escopo, CancellationToken.None);
        Assert.Equal(new[] { 1234 }, minhas.Ordens.Select(o => o.Os.Number).ToArray());

        var deOutro = new BuscaGlobalEscopo(true, true, true, true, UserRole.Mechanic, Guid.CreateVersion7());
        var nenhuma = await Servico(db).BuscarAsync("ABC-1D23", deOutro, CancellationToken.None);
        Assert.Empty(nenhuma.Ordens);
        // O veículo continua visível: `veiculos.ver` é ✓ para o mecânico (REQUISITOS §3).
        Assert.NotEmpty(nenhuma.Veiculos);
    }

    [Fact]
    public async Task Estoquista_so_ve_OS_esperando_peca_ou_aprovada()
    {
        using var db = NoTenant(OficinaA);
        var escopo = new BuscaGlobalEscopo(true, true, true, false, UserRole.Stock);
        var r = await Servico(db).BuscarAsync("ABC-1D23", escopo, CancellationToken.None);

        Assert.Empty(r.Ordens);   // as duas estão InProgress/Delivered
    }

    // ───────────────────────── escopo e limites ─────────────────────────

    [Fact]
    public async Task Grupo_sem_permissao_nao_e_consultado()
    {
        using var db = NoTenant(OficinaA);
        var soVeiculos = new BuscaGlobalEscopo(PodeVerOs: false, PodeVerVeiculos: true, PodeVerClientes: false,
            PodeCriarOs: false, UserRole.Stock);

        var r = await Servico(db).BuscarAsync("Sidney", soVeiculos, CancellationToken.None);
        Assert.Empty(r.Ordens);
        Assert.Empty(r.Clientes);
    }

    [Fact]
    public async Task Termo_curto_devolve_vazio_sem_consultar()
    {
        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync("a", Dono(), CancellationToken.None);

        Assert.True(r.Termo.Curto);
        Assert.Empty(r.Ordens);
        Assert.Empty(r.Veiculos);
        Assert.Empty(r.Clientes);
        Assert.Null(r.PlacaSemVeiculo);
    }

    [Fact]
    public async Task Cada_grupo_respeita_o_limite_de_cinco()
    {
        Tenant.TenantId = null;
        using (var seed = Novo())
        {
            var dono = Cliente(OficinaA, "Frota Civic Ltda", "5585977770000");
            seed.Customers.Add(dono);
            seed.SaveChanges();

            // Oito Civics: o limite tem de cortar em 5.
            for (var i = 0; i < 8; i++)
                seed.Vehicles.Add(Veiculo(OficinaA, dono.Id, null, familia: "Civic"));
            seed.SaveChanges();
        }

        using var db = NoTenant(OficinaA);
        var r = await Servico(db).BuscarAsync("Civic", Dono(), CancellationToken.None);

        Assert.Equal(5, r.Veiculos.Count);
    }
}
