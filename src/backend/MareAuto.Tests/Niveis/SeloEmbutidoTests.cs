using MareAuto.API.Common;
using MareAuto.API.Endpoints.Busca;
using MareAuto.API.Endpoints.Clientes;
using MareAuto.API.Endpoints.Os;
using MareAuto.API.Endpoints.Radar;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.Search;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Niveis;

/// <summary>
/// O SELO EMBUTIDO (API §25): o contrato é que card do cliente, lista e cabeçalho da OS, cartão do
/// Radar e resultado da busca global recebem <c>{degrau:{nome,cor,ordem}, vip:bool}</c> dentro do DTO
/// do próprio módulo, resolvido no servidor pela porta <c>ITierReader</c>.
///
/// Este arquivo guarda as três coisas que o contrato de fato exige, e que uma implementação razoável
/// errava sem nenhum teste vermelho:
/// <list type="number">
///   <item><b>o selo aparece COM dado e NÃO aparece sem</b> — cliente sem degrau e sem marca não leva
///     objeto vazio, e módulo desligado não leva nada;</item>
///   <item><b>uma consulta por LISTA, não uma por linha</b> — o <see cref="LeitorContado"/> conta as
///     chamadas e prova que a lista usa <c>SelosAsync</c> uma vez e nunca <c>SeloAsync</c>;</item>
///   <item><b>o selo é do cliente CERTO</b> — numa lista de vários clientes com níveis diferentes,
///     cada linha recebe o seu (o defeito clássico é indexar pela posição em vez do id).</item>
/// </list>
/// </summary>
public class SeloEmbutidoTests
{
    private static readonly CancellationToken Ct = CancellationToken.None;

    private static readonly Guid Tenant = Guid.CreateVersion7();

    // ───────────────────────── Dublês ─────────────────────────

    /// <summary>
    /// <see cref="ITierReader"/> que RESPONDE do que lhe deram e CONTA as chamadas. É o que prova a
    /// ausência de N+1: numa lista, <see cref="VezesEmLote"/> = 1 e <see cref="VezesAvulso"/> = 0.
    /// </summary>
    private sealed class LeitorContado : ITierReader
    {
        private readonly Dictionary<Guid, SeloDoCliente> _selos;

        public LeitorContado(params (Guid Cliente, SeloDoCliente Selo)[] selos) =>
            _selos = selos.ToDictionary(s => s.Cliente, s => s.Selo);

        public int VezesEmLote { get; private set; }
        public int VezesAvulso { get; private set; }
        public List<int> TamanhosPedidos { get; } = [];

        public Task<bool> LigadoAsync(Guid tenantId, CancellationToken ct) => Task.FromResult(true);

        public Task<SeloDoCliente?> SeloAsync(Guid tenantId, Guid clienteId, CancellationToken ct)
        {
            VezesAvulso++;
            return Task.FromResult(_selos.GetValueOrDefault(clienteId));
        }

        public Task<IReadOnlyDictionary<Guid, SeloDoCliente>> SelosAsync(
            Guid tenantId, IReadOnlyCollection<Guid> clienteIds, CancellationToken ct)
        {
            VezesEmLote++;
            TamanhosPedidos.Add(clienteIds.Count);
            IReadOnlyDictionary<Guid, SeloDoCliente> achados = clienteIds
                .Where(_selos.ContainsKey)
                .Distinct()
                .ToDictionary(id => id, id => _selos[id]);
            return Task.FromResult(achados);
        }

        public Task<BeneficiosEfetivos> BeneficiosAsync(Guid tenantId, Guid clienteId, CancellationToken ct) =>
            Task.FromResult(BeneficiosEfetivos.Nenhum);
    }

    private static SeloDoCliente Ouro(bool vip = false, string? nomeVip = "Cliente+") =>
        new(new DegrauDoSelo(Guid.CreateVersion7(), "Cliente Ouro", "amber", 3), false, vip, vip ? nomeVip : null,
            vip ? "brand" : null);

    private static SeloDoCliente SoVip(string nome = "Parceiro") =>
        new(null, false, true, nome, "purple");

    private static Customer Cliente(string nome = "Sidney Mota", Guid? id = null) => new()
    {
        Id = id ?? Guid.CreateVersion7(),
        TenantId = Tenant,
        Name = nome,
        Phone = "5585999990000",
        PhoneIsWhatsApp = true,
        Type = CustomerType.Individual,
    };

    // ───────────────────────── O mapeamento da porta para o DTO ─────────────────────────

    [Fact]
    public void Degrau_e_marca_saem_no_formato_do_contrato()
    {
        var selo = SelosDeNivel.De(Ouro(vip: true, nomeVip: "Parceiro"));

        Assert.NotNull(selo);
        // API §25: `{degrau:{nome,cor,ordem}, vip:bool}` — e só isso. Nada de id do degrau no selo:
        // ele é leitura, quem muda nível vai pela rota do módulo `niveis`.
        Assert.Equal("Cliente Ouro", selo!.Degrau?.Nome);
        Assert.Equal("amber", selo.Degrau?.Cor);
        Assert.Equal(3, selo.Degrau?.Ordem);
        Assert.True(selo.Vip);
        Assert.Equal("Parceiro", selo.VipNome);
    }

    [Fact]
    public void Cliente_sem_degrau_e_sem_marca_nao_leva_selo_nenhum()
    {
        // Objeto vazio por linha seria peso inútil na lista E obrigaria a tela a saber que
        // `{degrau:null, vip:false}` significa "nada". `null` já significa.
        Assert.Null(SelosDeNivel.De(new SeloDoCliente(null, false, false, null, null)));
        Assert.Null(SelosDeNivel.De(null));
    }

    [Fact]
    public void Marca_desligada_nao_vaza_nome_nem_cor_de_vip()
    {
        // A porta pode trazer nome/cor preenchidos com `Vip=false` (o dicionário é reaproveitado).
        // Quem publica o DTO cala os dois: senão a tela desenha "Parceiro" em quem não é.
        var selo = SelosDeNivel.De(new SeloDoCliente(
            new DegrauDoSelo(Guid.CreateVersion7(), "Cliente", "gray", 1), false, false, "Parceiro", "purple"));

        Assert.NotNull(selo);
        Assert.False(selo!.Vip);
        Assert.Null(selo.VipNome);
        Assert.Null(selo.VipCor);
    }

    [Fact]
    public void So_a_marca_sem_degrau_ainda_e_selo()
    {
        // NIVEIS §2.5: dá para ser Cliente+ sem degrau calculado. VIP não é "um degrau acima".
        var selo = SelosDeNivel.De(SoVip());

        Assert.NotNull(selo);
        Assert.Null(selo!.Degrau);
        Assert.True(selo.Vip);
        Assert.Equal("Parceiro", selo.VipNome);
    }

    // ───────────────────────── A ausência de N+1 (API §25) ─────────────────────────

    [Fact]
    public async Task Lista_pede_os_selos_numa_consulta_so_e_nunca_um_por_linha()
    {
        var ids = Enumerable.Range(0, 30).Select(_ => Guid.CreateVersion7()).ToList();
        var leitor = new LeitorContado((ids[0], Ouro()), (ids[7], SoVip()));

        var selos = await SelosDeNivel.LoteAsync(leitor, Tenant, ids, Ct);

        Assert.Equal(1, leitor.VezesEmLote);
        Assert.Equal(0, leitor.VezesAvulso);
        Assert.Equal([30], leitor.TamanhosPedidos);
        Assert.Equal(2, selos.Count);
    }

    [Fact]
    public async Task Lista_vazia_nao_consulta_nada()
    {
        var leitor = new LeitorContado();

        var selos = await SelosDeNivel.LoteAsync(leitor, Tenant, [], Ct);

        Assert.Empty(selos);
        Assert.Equal(0, leitor.VezesEmLote);
        Assert.Equal(0, leitor.VezesAvulso);
    }

    [Fact]
    public async Task Um_cliente_so_vai_pelo_avulso_e_id_nulo_nao_consulta()
    {
        var id = Guid.CreateVersion7();
        var leitor = new LeitorContado((id, Ouro()));

        Assert.NotNull(await SelosDeNivel.UmAsync(leitor, Tenant, id, Ct));
        Assert.Equal(1, leitor.VezesAvulso);

        // OS órfã de cliente (acontece em dado importado): nada de consulta, nada de selo.
        Assert.Null(await SelosDeNivel.UmAsync(leitor, Tenant, null, Ct));
        Assert.Equal(1, leitor.VezesAvulso);
    }

    [Fact]
    public async Task Porta_neutra_deixa_a_lista_sem_selo_em_silencio()
    {
        // Módulo desligado: a implementação NEUTRA responde vazio e nenhuma tela muda.
        var ids = new[] { Guid.CreateVersion7(), Guid.CreateVersion7() };

        Assert.Empty(await SelosDeNivel.LoteAsync(new TierReaderNeutro(), Tenant, ids, Ct));
        Assert.Null(await SelosDeNivel.UmAsync(new TierReaderNeutro(), Tenant, ids[0], Ct));
    }

    // ───────────────────────── Módulo `clientes` ─────────────────────────

    [Fact]
    public void Linha_da_lista_de_clientes_leva_o_selo_do_proprio_cliente()
    {
        var cliente = Cliente();
        var linha = ClientesEndpoints.Linha(cliente, telefoneCompleto: true, SelosDeNivel.De(Ouro(vip: true)));

        Assert.Equal("Cliente Ouro", linha.Selo?.Degrau?.Nome);
        Assert.True(linha.Selo?.Vip);
    }

    [Fact]
    public void Linha_sem_selo_fica_sem_selo()
    {
        var linha = ClientesEndpoints.Linha(Cliente(), telefoneCompleto: true);

        Assert.Null(linha.Selo);
    }

    [Fact]
    public async Task Cada_linha_da_lista_recebe_o_SEU_selo_e_nao_o_do_vizinho()
    {
        var ouro = Cliente("Cliente Ouro");
        var parceiro = Cliente("Amigo do Dono");
        var ninguem = Cliente("Cliente Novo");

        var leitor = new LeitorContado((ouro.Id, Ouro()), (parceiro.Id, SoVip()));
        var selos = await SelosDeNivel.LoteAsync(leitor, Tenant, [ouro.Id, parceiro.Id, ninguem.Id], Ct);

        var linhas = new[] { ouro, parceiro, ninguem }
            .Select(c => ClientesEndpoints.Linha(c, true, selos.Do(c.Id)))
            .ToList();

        Assert.Equal("Cliente Ouro", linhas[0].Selo?.Degrau?.Nome);
        Assert.Null(linhas[1].Selo?.Degrau);
        Assert.Equal("Parceiro", linhas[1].Selo?.VipNome);
        Assert.Null(linhas[2].Selo);
    }

    // ───────────────────────── Módulo `os` ─────────────────────────

    [Fact]
    public void Resumo_e_cliente_da_OS_levam_o_selo()
    {
        var cliente = Cliente();
        var selo = SelosDeNivel.De(Ouro(vip: true));

        Assert.Equal("Cliente Ouro", OsMapas.Cliente(cliente, true, selo)?.Selo?.Degrau?.Nome);

        var os = new ServiceOrder
        {
            TenantId = Tenant,
            Number = 1234,
            CustomerId = cliente.Id,
            VehicleId = Guid.CreateVersion7(),
            Status = ServiceOrderStatus.InProgress,
            CustomerComplaint = "Barulho na frente",
        };

        var resumo = OsMapas.Resumo(os, cliente, null, null, telefoneCompleto: true, selo: selo);
        Assert.Equal("Cliente Ouro", resumo.Cliente?.Selo?.Degrau?.Nome);
        Assert.True(resumo.Cliente?.Selo?.Vip);

        // Resposta de AÇÃO (transição, atribuição): sem selo, e isso não é defeito — a tela
        // recarrega a linha. O que não pode é quebrar.
        Assert.Null(OsMapas.Resumo(os, cliente, null, null, telefoneCompleto: true).Cliente?.Selo);
    }

    // ───────────────────────── Módulo `radar` ─────────────────────────

    [Fact]
    public void Cartao_do_radar_leva_o_selo_no_cliente()
    {
        var cliente = Cliente();
        var sugestao = new RadarSuggestion
        {
            TenantId = Tenant,
            CustomerId = cliente.Id,
            VehicleId = Guid.CreateVersion7(),
            Headline = "Revisão de 60 mil km",
            Body = "O Civic passou dos 60 mil.",
            MessagePreview = "Oi, Sidney!",
            ExpiresAt = DateTime.UtcNow.AddDays(7),
        };

        var cartao = RadarMapas.Cartao(sugestao, null, cliente,
            new Dictionary<Guid, ServicoDoRadar>(), usuarioId: null, totalOs: 4, ultimaVisita: null,
            SelosDeNivel.De(Ouro(vip: true, nomeVip: "Parceiro")));

        Assert.Equal("Cliente Ouro", cartao.Cliente?.Selo?.Degrau?.Nome);
        Assert.Equal("Parceiro", cartao.Cliente?.Selo?.VipNome);

        // Sem selo o cartão continua inteiro: o Radar não depende do módulo de níveis.
        var semSelo = RadarMapas.Cartao(sugestao, null, cliente,
            new Dictionary<Guid, ServicoDoRadar>(), null, 4, null);
        Assert.Null(semSelo.Cliente?.Selo);
        Assert.Equal("Revisão de 60 mil km", semSelo.Headline);
    }

    // ───────────────────────── Módulo `busca` ─────────────────────────

    [Fact]
    public void Busca_global_leva_o_selo_no_resultado_de_cliente_e_no_dono_do_veiculo()
    {
        var cliente = Cliente();
        var resultado = ResultadoDeBusca(cliente);
        var selos = new Dictionary<Guid, SeloDoClienteResponse> { [cliente.Id] = SelosDeNivel.De(Ouro(vip: true))! };

        var r = BuscaMapas.Resposta(resultado, telefoneCompleto: true, selos);

        Assert.Equal("Cliente Ouro", r.Clientes[0].Cliente.Selo?.Degrau?.Nome);
        // O MESMO cliente não pode ter selo num grupo da paleta e nenhum no de baixo.
        Assert.Equal("Cliente Ouro", r.Veiculos[0].Cliente?.Selo?.Degrau?.Nome);
        Assert.Equal("Cliente Ouro", r.Os[0].Cliente?.Selo?.Degrau?.Nome);
    }

    [Fact]
    public void Busca_global_sem_selos_responde_igual_sem_selo()
    {
        var r = BuscaMapas.Resposta(ResultadoDeBusca(Cliente()), telefoneCompleto: true);

        Assert.Null(r.Clientes[0].Cliente.Selo);
        Assert.Null(r.Veiculos[0].Cliente?.Selo);
        Assert.Null(r.Os[0].Cliente?.Selo);
        // A resposta continua a de API §22.
        Assert.Equal("placa", r.TipoDetectado);
    }

    [Fact]
    public void Ids_da_busca_saem_sem_repetir_para_o_lote_de_selos()
    {
        var cliente = Cliente();
        var outro = Cliente("Outra Pessoa");
        var resultado = ResultadoDeBusca(cliente, outro);

        var ids = BuscaMapas.ClienteIds(resultado);

        // O mesmo cliente aparece nos três grupos; o lote pede o id UMA vez.
        Assert.Equal(2, ids.Count);
        Assert.Contains(cliente.Id, ids);
        Assert.Contains(outro.Id, ids);
    }

    private static BuscaGlobalResultado ResultadoDeBusca(Customer cliente, Customer? donoDoVeiculo = null)
    {
        var veiculo = new Vehicle
        {
            TenantId = Tenant,
            CustomerId = cliente.Id,
            Plate = "ABC1D23",
            PlateFormat = PlateFormat.Mercosul,
            Brand = "Honda",
            Model = "Civic Sed. LXL 1.8",
            ModelFamily = "Civic",
            ModelYear = 2008,
        };

        var os = new ServiceOrder
        {
            TenantId = Tenant,
            Number = 1234,
            CustomerId = cliente.Id,
            VehicleId = veiculo.Id,
            Status = ServiceOrderStatus.InProgress,
            CustomerComplaint = "Barulho",
        };

        return new BuscaGlobalResultado(
            TermoDeBusca.Ler("ABC-1D23"),
            [new OsAchada(os, cliente, veiculo, null)],
            [new VeiculoAchado(veiculo, donoDoVeiculo ?? cliente, null)],
            [new ClienteAchado(cliente, 1)],
            null);
    }

    // ───────────────────────── O caminho REAL: banco → porta → DTO ─────────────────────────

    [Fact]
    public async Task Com_o_modulo_ligado_o_selo_chega_ao_DTO_vindo_do_banco()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);
        await banco.LigarVipAsync(db);

        var (prataId, _) = banco.ClienteDePrata(db, "Cliente Prata");
        var baseId = banco.CriarCliente(db, "Cliente Novo");
        banco.CriarVeiculo(db, baseId);

        await banco.Servico(db).RecalcularAsync(banco.TenantId, NiveisClienteBanco.Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);
        await banco.Servico(db).MarcarVipAsync(banco.TenantId, prataId, marcar: true, "Amigo do dono", null,
            banco.UsuarioId, "Dono", Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        var selos = await SelosDeNivel.LoteAsync(banco.Leitor(db), banco.TenantId, [prataId, baseId], Ct);

        var prata = selos.Do(prataId);
        Assert.Equal(NiveisClienteSeedDefaults.NomePrata, prata?.Degrau?.Nome);
        Assert.NotNull(prata?.Degrau?.Cor);
        Assert.True(prata!.Degrau!.Ordem > 1);
        Assert.True(prata.Vip);
        Assert.False(string.IsNullOrWhiteSpace(prata.VipNome));

        // O cliente da base tem degrau (ordem 1) e não tem marca.
        var basico = selos.Do(baseId);
        Assert.Equal(NiveisClienteSeedDefaults.NomeBase, basico?.Degrau?.Nome);
        Assert.False(basico?.Vip);
    }

    [Fact]
    public async Task Com_o_modulo_desligado_nenhum_DTO_leva_selo()
    {
        using var banco = new NiveisClienteBanco();
        using var db = banco.Novo();
        banco.LigarNiveis(db);

        var (prataId, _) = banco.ClienteDePrata(db);
        await banco.Servico(db).RecalcularAsync(banco.TenantId, NiveisClienteBanco.Agora, Ct);
        await new UowDeNiveis(db).CommitAsync(Ct);

        // O dono desliga o módulo em Configurações › Módulos: o selo some de todas as telas.
        var settings = db.TenantSettings.IgnoreQueryFilters().First(s => s.TenantId == banco.TenantId);
        settings.TiersEnabled = false;
        await db.SaveChangesAsync(Ct);

        using var outroEscopo = banco.Novo();
        var selos = await SelosDeNivel.LoteAsync(banco.Leitor(outroEscopo), banco.TenantId, [prataId], Ct);

        Assert.Empty(selos);
        Assert.Null(ClientesEndpoints.Linha(Cliente(id: prataId), true, selos.Do(prataId)).Selo);
    }
}
