using MareAuto.API.Common;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Warranties;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Garantia;

/// <summary>
/// Entidade → DTO num lugar só: a lista, a consulta por veículo e a aba da OS devolvem o MESMO
/// <see cref="GarantiaItem"/>, com os mesmos nomes de campo — o front tipa uma vez.
///
/// Cliente, veículo, mecânico e número da OS vêm de OUTROS módulos (<c>clientes</c>, <c>veiculos</c>,
/// <c>equipe</c>, <c>os</c>). São lidos pelo mesmo <c>AppDbContext</c>, de uma vez por página
/// (<see cref="CarregarAsync"/>) — nunca uma consulta por linha.
/// </summary>
public static class GarantiaMapas
{
    /// <summary>Tudo o que uma página de garantias precisa dos outros módulos, carregado junto.</summary>
    public sealed record Contexto(
        IReadOnlyDictionary<Guid, (int Numero, Guid? MecanicoId)> Ordens,
        IReadOnlyDictionary<Guid, Customer> Clientes,
        IReadOnlyDictionary<Guid, Vehicle> Veiculos,
        IReadOnlyDictionary<Guid, string> Usuarios,
        bool TelefoneCompleto,
        DateOnly Hoje)
    {
        public static Contexto Vazio(bool telefoneCompleto) => new(
            new Dictionary<Guid, (int, Guid?)>(), new Dictionary<Guid, Customer>(),
            new Dictionary<Guid, Vehicle>(), new Dictionary<Guid, string>(),
            telefoneCompleto, DateOnly.FromDateTime(DateTime.UtcNow));
    }

    /// <summary>
    /// Carrega de uma vez as OS (número e mecânico), clientes, veículos e nomes de usuário das
    /// garantias informadas. Sem N+1 e sem referenciar tipo de outro módulo além da entidade.
    /// </summary>
    public static async Task<Contexto> CarregarAsync(AppDbContext db, IReadOnlyCollection<ServiceWarranty> garantias,
        bool telefoneCompleto, CancellationToken ct)
    {
        if (garantias.Count == 0) return Contexto.Vazio(telefoneCompleto);

        var osIds = garantias
            .SelectMany(g => g.ClaimedInServiceOrderId is { } r ? new[] { g.ServiceOrderId, r } : [g.ServiceOrderId])
            .Distinct()
            .ToList();

        var ordens = await db.ServiceOrders.AsNoTracking()
            .Where(o => osIds.Contains(o.Id))
            .Select(o => new { o.Id, o.Number, o.LeadMechanicId })
            .ToListAsync(ct);

        var clienteIds = garantias.Select(g => g.CustomerId).Distinct().ToList();
        var clientes = await db.Customers.AsNoTracking()
            .Where(c => clienteIds.Contains(c.Id))
            .ToDictionaryAsync(c => c.Id, ct);

        var veiculoIds = garantias.Select(g => g.VehicleId).Distinct().ToList();
        var veiculos = await db.Vehicles.AsNoTracking()
            .Where(v => veiculoIds.Contains(v.Id))
            .ToDictionaryAsync(v => v.Id, ct);

        var usuarioIds = ordens.Where(o => o.LeadMechanicId is not null).Select(o => o.LeadMechanicId!.Value).Distinct().ToList();
        var usuarios = usuarioIds.Count == 0
            ? new Dictionary<Guid, string>()
            : await db.AppUsers.AsNoTracking()
                .Where(u => usuarioIds.Contains(u.Id))
                .ToDictionaryAsync(u => u.Id, u => u.Name, ct);

        return new Contexto(
            ordens.ToDictionary(o => o.Id, o => (o.Number, o.LeadMechanicId)),
            clientes, veiculos, usuarios, telefoneCompleto,
            DateOnly.FromDateTime(DateTime.UtcNow));
    }

    public static GarantiaItem Item(ServiceWarranty g, Contexto ctx, uint? rowVersion = null)
    {
        var dias = g.DiasParaVencer(ctx.Hoje);
        var origem = ctx.Ordens.TryGetValue(g.ServiceOrderId, out var os) ? os : default;
        var mecanicoId = origem.MecanicoId;

        int? numeroDoRetorno = g.ClaimedInServiceOrderId is { } retorno && ctx.Ordens.TryGetValue(retorno, out var r)
            ? r.Numero
            : null;

        return new GarantiaItem(
            Id: g.Id,
            OsId: g.ServiceOrderId,
            OsNumero: origem.Numero,
            Descricao: g.Description,
            Status: g.Status,
            StatusRotulo: Rotulos.StatusDaGarantia(g.Status),
            Inicio: g.StartsAt,
            Ate: g.EndsAt,
            InicioKm: g.StartKm,
            AteKm: g.EndKm,
            ValidadeRotulo: Rotulos.ValidadeDaGarantia(g.EndsAt, g.EndKm),
            DiasParaVencer: dias,
            VencimentoRotulo: Rotulos.VencimentoDaGarantia(dias),
            Expirando: g.ExpirandoEm(ctx.Hoje, WarrantyService.JanelaDeAvisoEmDias),
            Termos: g.Terms,
            MotivoAnulacao: g.VoidReason,
            AcionadaEmOsId: g.ClaimedInServiceOrderId,
            AcionadaEmOsNumero: numeroDoRetorno,
            RetornoEmAberto: g.RetornoEmAberto,
            // Só garantia vigente e sem retorno em andamento pode abrir um novo retorno (RN-28).
            PodeAcionar: g.Status == WarrantyStatus.Active && !g.RetornoEmAberto,
            Cliente: Cliente(ctx.Clientes.GetValueOrDefault(g.CustomerId), ctx.TelefoneCompleto),
            Veiculo: Veiculo(ctx.Veiculos.GetValueOrDefault(g.VehicleId)),
            Mecanico: mecanicoId is { } m && ctx.Usuarios.TryGetValue(m, out var nome)
                ? new MecanicoDaGarantia(m, nome)
                : null,
            RowVersion: rowVersion);
    }

    public static ClienteDaGarantia? Cliente(Customer? c, bool telefoneCompleto) => c is null
        ? null
        : new ClienteDaGarantia(c.Id, c.NomeExibicao, telefoneCompleto ? c.Phone : null, Telefone.Mascarar(c.Phone));

    public static VeiculoDaGarantia? Veiculo(Vehicle? v) => v is null
        ? null
        : new VeiculoDaGarantia(v.Id, v.Plate, v.PlacaFormatada, v.PlateFormat, v.Brand, v.Model,
            v.ModelFamily, v.ModelYear, v.CurrentMileage);
}
