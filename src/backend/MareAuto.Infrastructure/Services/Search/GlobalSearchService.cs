using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Customers;
using Microsoft.EntityFrameworkCore;
using PlacaHelper = MareAuto.Domain.Common.Placa;

namespace MareAuto.Infrastructure.Services.Search;

/// <summary>
/// Quem pode ver o quê nesta busca (REQUISITOS §3). O endpoint resolve a matriz de permissões e
/// entrega isto pronto — o serviço não conhece <c>HttpContext</c>.
/// </summary>
/// <param name="PodeVerOs"><c>os.ver</c> em qualquer modo.</param>
/// <param name="PodeVerVeiculos"><c>veiculos.ver</c>.</param>
/// <param name="PodeVerClientes"><c>clientes.ver</c>.</param>
/// <param name="PodeCriarOs"><c>os.criar</c> — sem isso a ação "Nova entrada com a placa" não aparece.</param>
/// <param name="Papel">Papel do usuário, para o recorte "só as minhas OS" (modo <c>p</c>).</param>
/// <param name="UsuarioId">Id do usuário do token, usado pelo mesmo recorte.</param>
/// <param name="Limite">Máximo por grupo (API §22: ≤ 5).</param>
public sealed record BuscaGlobalEscopo(
    bool PodeVerOs,
    bool PodeVerVeiculos,
    bool PodeVerClientes,
    bool PodeCriarOs,
    UserRole? Papel = null,
    Guid? UsuarioId = null,
    int Limite = 5);

/// <summary>Veículo achado + dono e data da última visita (API §22).</summary>
public sealed record VeiculoAchado(Vehicle Veiculo, Customer? Cliente, DateTime? UltimaVisita);

/// <summary>Cliente achado + quantos veículos tem (API §22).</summary>
public sealed record ClienteAchado(Customer Cliente, int Veiculos);

/// <summary>OS achada + o que o resumo de API §0 precisa, já carregado em lote.</summary>
public sealed record OsAchada(ServiceOrder Os, Customer? Cliente, Vehicle? Veiculo, AppUser? Mecanico);

/// <summary>
/// Resultado da busca global. <see cref="PlacaSemVeiculo"/> é o que vira a ação "Nova entrada com a
/// placa X" — o atalho que mais poupa tempo na recepção: a pessoa digita a placa do carro que acabou
/// de entrar, o sistema não conhece, e o wizard abre já preenchido.
/// </summary>
public sealed record BuscaGlobalResultado(
    TermoDeBusca Termo,
    IReadOnlyList<OsAchada> Ordens,
    IReadOnlyList<VeiculoAchado> Veiculos,
    IReadOnlyList<ClienteAchado> Clientes,
    string? PlacaSemVeiculo)
{
    public static BuscaGlobalResultado Vazio(TermoDeBusca termo) => new(termo, [], [], [], null);
}

public interface IGlobalSearchService
{
    /// <summary>
    /// Clientes (nome, telefone, documento), veículos (placa e família de modelo) e OS (número) numa
    /// chamada. Termo com menos de <see cref="TermoDeBusca.MinimoDeCaracteres"/> caracteres devolve vazio.
    /// </summary>
    Task<BuscaGlobalResultado> BuscarAsync(string? termo, BuscaGlobalEscopo escopo, CancellationToken ct);
}

/// <summary>
/// Busca global (BUS-01, API §22). Três consultas curtas sobre as colunas <c>SearchText</c> que
/// <c>clientes</c>, <c>veiculos</c> e <c>os</c> já mantêm — minúsculas e sem acento, então "jose"
/// acha "José" e "abc1d23" acha "ABC-1D23" (a coluna do veículo guarda a placa nos dois padrões).
///
/// TENANT: toda consulta sai de <c>_db.Customers/Vehicles/ServiceOrders</c> e portanto passa pelo
/// filtro global de tenant do <c>AppDbContext</c>. Nenhum <c>IgnoreQueryFilters</c>, nenhum SQL cru
/// com <c>tenant_id</c> na mão — é o que o teste <c>BuscaGlobalTests</c> prova.
///
/// POSTGRESQL × SQLITE: o caminho normal é <c>LIKE '%termo%'</c> (<c>string.Contains</c>), que o
/// Npgsql e o SQLite dos testes traduzem igual, e que no PostgreSQL usa os índices GIN trigram de
/// DOMINIO §1. SÓ no PostgreSQL existe o plano B do erro de digitação ("ciivc" → "Civic"), atrás de
/// <see cref="Trigramas"/>: <c>pg_trgm</c> não existe no SQLite, então ali o plano B simplesmente não
/// roda e a busca continua exata (ver <c>pendencias</c> do relatório do módulo).
/// </summary>
public sealed class GlobalSearchService : IGlobalSearchService
{
    private readonly AppDbContext _db;
    private readonly ICustomerSearchService _clientes;

    public GlobalSearchService(AppDbContext db, ICustomerSearchService clientes)
    {
        _db = db;
        _clientes = clientes;
    }

    /// <summary>Plano B por semelhança (<c>pg_trgm</c>) só existe no PostgreSQL.</summary>
    private bool Trigramas => _db.Database.IsNpgsql();

    public async Task<BuscaGlobalResultado> BuscarAsync(string? entrada, BuscaGlobalEscopo escopo, CancellationToken ct)
    {
        var termo = TermoDeBusca.Ler(entrada);
        if (termo.Curto) return BuscaGlobalResultado.Vazio(termo);

        var limite = Math.Clamp(escopo.Limite, 1, 20);

        var clientes = escopo.PodeVerClientes ? await ClientesAsync(termo, limite, ct) : [];
        var veiculos = escopo.PodeVerVeiculos ? await VeiculosAsync(termo, limite, ct) : [];

        // Telefone/documento não entram na SearchText da OS: o caminho é pelo cliente achado acima.
        var idsDeCliente = termo.Tipo == TipoDetectado.Telefone ? clientes.Select(c => c.Id).ToList() : [];
        var ordens = escopo.PodeVerOs ? await OrdensAsync(termo, idsDeCliente, escopo, limite, ct) : [];

        var placaSemVeiculo = termo is { Tipo: TipoDetectado.Placa, Placa: { } placa } && escopo.PodeCriarOs
            && !await ExistePlacaAsync(placa, ct)
                ? placa
                : null;

        return new BuscaGlobalResultado(
            termo,
            await ResumosDeOsAsync(ordens, ct),
            await DetalhesDeVeiculoAsync(veiculos, ct),
            await DetalhesDeClienteAsync(clientes, ct),
            placaSemVeiculo);
    }

    /// <summary>
    /// O carro já existe? Compara a placa NOS DOIS PADRÕES: quem digita <c>ABC1323</c> (antigo) está
    /// perguntando pelo mesmo carro gravado como <c>ABC1D23</c> (Mercosul), e oferecer "Nova entrada"
    /// com o veículo na tela ao lado seria um convite a cadastrar o carro duas vezes.
    /// </summary>
    private async Task<bool> ExistePlacaAsync(string placa, CancellationToken ct)
    {
        var variantes = new[] { placa, PlacaHelper.ParaMercosul(placa), PlacaHelper.ParaAntiga(placa) }
            .Where(p => !string.IsNullOrEmpty(p))
            .Select(p => p!)
            .Distinct()
            .ToList();

        return await _db.Vehicles.AsNoTracking().AnyAsync(v => v.Plate != null && variantes.Contains(v.Plate), ct);
    }

    // ───────────────────────── clientes ─────────────────────────

    /// <summary>
    /// Nome, fantasia, telefone e documento — a MESMA consulta da lista de clientes e do lookup do
    /// wizard (<see cref="ICustomerSearchService.Aplicar"/>). Reaproveitar aqui é o que garante que a
    /// busca global e a lista nunca discordem sobre quem existe.
    /// </summary>
    private async Task<List<Customer>> ClientesAsync(TermoDeBusca termo, int limite, CancellationToken ct)
    {
        var achados = await Ordenar(_clientes.Aplicar(_db.Customers.AsNoTracking(), termo.Original))
            .Take(limite).ToListAsync(ct);

        if (achados.Count > 0 || termo.Tipo != TipoDetectado.Texto || termo.Texto.Length < 3 || !Trigramas)
            return achados;

        // SÓ POSTGRESQL: nada exato, tenta por semelhança de palavra (pg_trgm).
        return await _db.Customers.AsNoTracking()
            .Where(c => EF.Functions.TrigramsAreWordSimilar(termo.Texto, c.SearchText))
            .OrderByDescending(c => EF.Functions.TrigramsWordSimilarity(termo.Texto, c.SearchText))
            .Take(limite).ToListAsync(ct);
    }

    private static IQueryable<Customer> Ordenar(IQueryable<Customer> consulta) =>
        consulta.OrderByDescending(c => c.IsActive)
                .ThenByDescending(c => c.LastVisitAt)
                .ThenBy(c => c.Name);

    private async Task<List<ClienteAchado>> DetalhesDeClienteAsync(List<Customer> clientes, CancellationToken ct)
    {
        if (clientes.Count == 0) return [];

        var ids = clientes.Select(c => c.Id).ToList();
        var porCliente = await _db.Vehicles.AsNoTracking()
            .Where(v => ids.Contains(v.CustomerId) && v.Status == VehicleStatus.Active)
            .GroupBy(v => v.CustomerId)
            .Select(g => new { Id = g.Key, Total = g.Count() })
            .ToDictionaryAsync(x => x.Id, x => x.Total, ct);

        return clientes.Select(c => new ClienteAchado(c, porCliente.GetValueOrDefault(c.Id))).ToList();
    }

    // ───────────────────────── veículos ─────────────────────────

    /// <summary>
    /// Placa (nos dois padrões, porque a <c>SearchText</c> do veículo guarda os dois) e família de
    /// modelo. Placa exata vem primeiro: quem digitou a chapa inteira quer aquele carro, não os
    /// parecidos.
    /// </summary>
    private async Task<List<Vehicle>> VeiculosAsync(TermoDeBusca termo, int limite, CancellationToken ct)
    {
        var consulta = _db.Vehicles.AsNoTracking().AsQueryable();

        if (termo.Placa is { } placa)
        {
            var alvo = Vehicle.NormalizarBusca(placa);
            consulta = consulta.Where(v => v.Plate == placa || (v.SearchText != null && v.SearchText.Contains(alvo)));
        }
        else if (termo.TemEspaco)
        {
            // Termo com espaço: tenta como foi digitado E colado — "ABC 1D23" acha a placa gravada
            // como `abc1d23`, sem deixar de achar "gol 2015" pelo modelo.
            var texto = termo.Texto;
            var colado = termo.TextoColado;
            consulta = consulta.Where(v => v.SearchText != null && (v.SearchText.Contains(texto) || v.SearchText.Contains(colado)));
        }
        else
        {
            consulta = consulta.Where(v => v.SearchText != null && v.SearchText.Contains(termo.Texto));
        }

        var achados = await Ordenar(consulta, termo).Take(limite).ToListAsync(ct);

        if (achados.Count > 0 || termo.Tipo != TipoDetectado.Texto || termo.Texto.Length < 3 || !Trigramas)
            return achados;

        // SÓ POSTGRESQL: "ciivc" ainda chega no Civic.
        return await _db.Vehicles.AsNoTracking()
            .Where(v => v.SearchText != null && EF.Functions.TrigramsAreWordSimilar(termo.Texto, v.SearchText))
            .OrderByDescending(v => EF.Functions.TrigramsWordSimilarity(termo.Texto, v.SearchText!))
            .Take(limite).ToListAsync(ct);
    }

    private static IQueryable<Vehicle> Ordenar(IQueryable<Vehicle> consulta, TermoDeBusca termo)
    {
        // Sem placa no termo não se ordena por "placa igual": `OrderBy(v => false)` vira SQL inútil.
        var ordenada = termo.Placa is { } placa
            ? consulta.OrderByDescending(v => v.Plate == placa).ThenByDescending(v => v.Status == VehicleStatus.Active)
            : consulta.OrderByDescending(v => v.Status == VehicleStatus.Active);

        return ordenada.ThenByDescending(v => v.MileageUpdatedAt).ThenBy(v => v.ModelFamily);
    }

    private async Task<List<VeiculoAchado>> DetalhesDeVeiculoAsync(List<Vehicle> veiculos, CancellationToken ct)
    {
        if (veiculos.Count == 0) return [];

        var clienteIds = veiculos.Select(v => v.CustomerId).Distinct().ToList();
        var clientes = await _db.Customers.AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var veiculoIds = veiculos.Select(v => v.Id).ToList();
        var ultimaVisita = await _db.ServiceOrders.AsNoTracking()
            .Where(o => veiculoIds.Contains(o.VehicleId) && o.DeliveredAt != null)
            .GroupBy(o => o.VehicleId)
            .Select(g => new { Id = g.Key, Em = g.Max(o => o.DeliveredAt) })
            .ToDictionaryAsync(x => x.Id, x => x.Em, ct);

        return veiculos
            .Select(v => new VeiculoAchado(v, clientes.GetValueOrDefault(v.CustomerId), ultimaVisita.GetValueOrDefault(v.Id)))
            .ToList();
    }

    // ───────────────────────── ordens de serviço ─────────────────────────

    /// <summary>
    /// Número da OS (com ou sem <c>#</c>) e, de carona, a <c>SearchText</c> (número + placa + nome do
    /// cliente). Abertas primeiro — a OS entregue em 2023 interessa menos que a que está no pátio.
    ///
    /// O recorte por papel repete a regra de <c>OsEndpoints.AplicarRecorteDoPapel</c> (mecânico e
    /// auxiliar só as suas; estoquista só as que esperam peça). É duplicação consciente: aquele
    /// método é privado do módulo <c>os</c> e este módulo não edita arquivo de outro dono.
    /// </summary>
    private async Task<List<ServiceOrder>> OrdensAsync(TermoDeBusca termo, List<Guid> idsDeCliente,
        BuscaGlobalEscopo escopo, int limite, CancellationToken ct)
    {
        var consulta = RecorteDoPapel(_db.ServiceOrders.AsNoTracking().AsQueryable(), escopo);

        if (termo.Numero is { } numero)
            consulta = consulta.Where(o => o.Number == numero || o.SearchText.Contains(termo.Texto));
        else if (termo.Placa is { } placa)
        {
            var alvo = Vehicle.NormalizarBusca(placa);
            consulta = consulta.Where(o => o.SearchText.Contains(alvo));
        }
        else if (idsDeCliente.Count > 0)
            consulta = consulta.Where(o => idsDeCliente.Contains(o.CustomerId));
        else if (termo.Tipo == TipoDetectado.Telefone)
            return [];   // telefone sem cliente casado: não há OS para achar por aqui
        else if (termo.TemEspaco)
        {
            var texto = termo.Texto;
            var colado = termo.TextoColado;
            consulta = consulta.Where(o => o.SearchText.Contains(texto) || o.SearchText.Contains(colado));
        }
        else
            consulta = consulta.Where(o => o.SearchText.Contains(termo.Texto));

        return await consulta
            .OrderByDescending(o => o.Status != ServiceOrderStatus.Delivered && o.Status != ServiceOrderStatus.Cancelled)
            .ThenByDescending(o => o.Number)
            .Take(limite)
            .ToListAsync(ct);
    }

    private static IQueryable<ServiceOrder> RecorteDoPapel(IQueryable<ServiceOrder> consulta, BuscaGlobalEscopo escopo) =>
        escopo.Papel switch
        {
            UserRole.Mechanic or UserRole.MechanicAssistant when escopo.UsuarioId is { } eu =>
                consulta.Where(o => o.LeadMechanicId == eu),
            UserRole.Stock =>
                consulta.Where(o => o.Status == ServiceOrderStatus.WaitingParts || o.Status == ServiceOrderStatus.Approved),
            _ => consulta,
        };

    private async Task<List<OsAchada>> ResumosDeOsAsync(List<ServiceOrder> ordens, CancellationToken ct)
    {
        if (ordens.Count == 0) return [];

        var clienteIds = ordens.Select(o => o.CustomerId).Distinct().ToList();
        var veiculoIds = ordens.Select(o => o.VehicleId).Distinct().ToList();
        var mecanicoIds = ordens.Where(o => o.LeadMechanicId is not null)
            .Select(o => o.LeadMechanicId!.Value).Distinct().ToList();

        var clientes = await _db.Customers.AsNoTracking().Where(c => clienteIds.Contains(c.Id)).ToDictionaryAsync(c => c.Id, ct);
        var veiculos = await _db.Vehicles.AsNoTracking().Where(v => veiculoIds.Contains(v.Id)).ToDictionaryAsync(v => v.Id, ct);
        var mecanicos = mecanicoIds.Count == 0
            ? []
            : await _db.AppUsers.AsNoTracking().Where(u => mecanicoIds.Contains(u.Id)).ToDictionaryAsync(u => u.Id, ct);

        return ordens.Select(o => new OsAchada(o,
            clientes.GetValueOrDefault(o.CustomerId),
            veiculos.GetValueOrDefault(o.VehicleId),
            o.LeadMechanicId is { } m ? mecanicos.GetValueOrDefault(m) : null)).ToList();
    }
}
