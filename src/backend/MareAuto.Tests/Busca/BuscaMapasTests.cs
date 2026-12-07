using MareAuto.API.Endpoints.Busca;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Search;

namespace MareAuto.Tests.Busca;

/// <summary>
/// Resultado → DTO de API §22, com a regra do telefone no meio. Vale um teste próprio porque é a
/// única parte do módulo onde um dado SENSÍVEL pode escapar: um <c>Pode(ctx, …)</c> no lugar do
/// <c>ModoEfetivo</c> entregaria o telefone completo ao mecânico com a flag desligada.
/// </summary>
public class BuscaMapasTests
{
    private static TenantSettings Settings(bool mecanicoVeTelefone) =>
        new() { MechanicSeesCustomerPhone = mecanicoVeTelefone };

    [Theory]
    [InlineData(UserRole.Owner)]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Sales)]
    [InlineData(UserRole.Finance)]
    public void Quem_tem_a_permissao_total_ve_o_telefone(UserRole papel)
    {
        Assert.True(BuscaMapas.PodeVerTelefone(papel, Settings(false)));
    }

    [Theory]
    [InlineData(UserRole.Mechanic)]
    [InlineData(UserRole.MechanicAssistant)]
    public void Mecanico_e_auxiliar_dependem_da_flag_da_oficina(UserRole papel)
    {
        Assert.False(BuscaMapas.PodeVerTelefone(papel, Settings(false)));
        Assert.True(BuscaMapas.PodeVerTelefone(papel, Settings(true)));
        // Sem settings carregadas o modo `f` FECHA: nunca abrir por omissão.
        Assert.False(BuscaMapas.PodeVerTelefone(papel, null));
    }

    [Fact]
    public void Estoquista_e_token_sem_papel_nunca_veem_o_telefone()
    {
        Assert.False(BuscaMapas.PodeVerTelefone(UserRole.Stock, Settings(true)));
        Assert.False(BuscaMapas.PodeVerTelefone(null, Settings(true)));
    }

    [Fact]
    public void Resposta_mascara_o_telefone_de_quem_nao_pode_ver()
    {
        var resultado = Resultado();

        var aberta = BuscaMapas.Resposta(resultado, telefoneCompleto: true);
        Assert.Equal("5585999990000", aberta.Clientes[0].Cliente.Telefone);
        Assert.Equal("5585999990000", aberta.Veiculos[0].Cliente?.Telefone);

        var fechada = BuscaMapas.Resposta(resultado, telefoneCompleto: false);
        Assert.Null(fechada.Clientes[0].Cliente.Telefone);
        Assert.Null(fechada.Veiculos[0].Cliente?.Telefone);
        // O mascarado vem SEMPRE: a recepção precisa conferir os últimos dígitos ao telefone.
        Assert.Equal("(85) 9****-0000", fechada.Clientes[0].Cliente.TelefoneMascarado);
        Assert.Equal("(85) 9****-0000", fechada.Veiculos[0].Cliente?.TelefoneMascarado);
    }

    [Fact]
    public void Resposta_leva_o_tipo_detectado_em_minusculas_e_os_tres_grupos()
    {
        var r = BuscaMapas.Resposta(Resultado(), true);

        Assert.Equal("placa", r.TipoDetectado);
        Assert.Equal("ABC-1D23", r.Q);
        Assert.Single(r.Veiculos);
        Assert.Single(r.Clientes);
        Assert.Empty(r.Os);
        Assert.Equal("Civic", r.Veiculos[0].Veiculo.Familia);
        Assert.Equal("ABC-1D23", r.Veiculos[0].Veiculo.PlacaFormatada);
        Assert.Equal(2, r.Clientes[0].Veiculos);
    }

    [Fact]
    public void Placa_sem_veiculo_vira_a_acao_de_nova_entrada_com_rotulo_pronto()
    {
        var resultado = Resultado() with { PlacaSemVeiculo = "XYZ9A88" };
        var acao = Assert.Single(BuscaMapas.Acoes(resultado));

        Assert.Equal("nova_entrada", acao.Tipo);
        Assert.Equal("XYZ9A88", acao.Placa);              // normalizada, é o que vai no link
        Assert.Equal("XYZ-9A88", acao.PlacaFormatada);    // formatada, é o que a pessoa lê
        Assert.Equal("Nova entrada com a placa XYZ-9A88", acao.Rotulo);
    }

    [Fact]
    public void Sem_placa_sobrando_nao_ha_acao()
    {
        Assert.Empty(BuscaMapas.Acoes(Resultado()));
        Assert.Empty(BuscaMapas.Resposta(Resultado(), true).Acoes);
    }

    // ───────────────────────── cenário ─────────────────────────

    private static BuscaGlobalResultado Resultado()
    {
        var tenant = Guid.CreateVersion7();
        var cliente = new Customer
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenant,
            Name = "Sidney Mota",
            Phone = "5585999990000",
            PhoneIsWhatsApp = true,
            Type = CustomerType.Individual,
        };
        var veiculo = new Vehicle
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenant,
            CustomerId = cliente.Id,
            Plate = "ABC1D23",
            PlateFormat = PlateFormat.Mercosul,
            Brand = "Honda",
            Model = "Civic Sed. LXL 1.8 Flex",
            ModelFamily = "Civic",
            ModelYear = 2008,
            CurrentMileage = 146_900,
        };

        return new BuscaGlobalResultado(
            TermoDeBusca.Ler("ABC-1D23"),
            [],
            [new VeiculoAchado(veiculo, cliente, new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc))],
            [new ClienteAchado(cliente, 2)],
            null);
    }
}
