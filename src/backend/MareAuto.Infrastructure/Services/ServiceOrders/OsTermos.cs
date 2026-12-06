using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// Renderiza os termos da oficina (<c>CheckInTermText</c> e <c>DeliveryTermText</c> de
/// <c>TenantSettings</c>) com as variáveis <c>{{oficina.nome}}</c>, <c>{{veiculo.placa}}</c>,
/// <c>{{os.numero}}</c>… — os mesmos nomes dos templates de mensagem (NOTIFICACOES §2), para a
/// oficina não precisar aprender duas sintaxes.
///
/// Usa o <see cref="ITemplateRenderer"/> do módulo <c>mensagens</c> QUANDO ele está registrado (é o
/// mecanismo que já existe — armadilha 3 das notas da Onda 1) e cai numa substituição simples quando
/// não está, para o módulo <c>os</c> rodar isolado.
/// </summary>
public sealed class OsTermos
{
    private readonly AppDbContext _db;
    private readonly ITemplateRenderer? _renderer;

    public OsTermos(AppDbContext db, ITemplateRenderer? renderer = null)
    {
        _db = db;
        _renderer = renderer;
    }

    /// <summary>Variáveis do termo a partir da OS, do cliente, do veículo e da oficina.</summary>
    public async Task<Dictionary<string, object?>> VariaveisAsync(ServiceOrder os, CancellationToken ct)
    {
        var tenant = await _db.Tenants.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(t => t.Id == os.TenantId, ct);
        var cliente = await _db.Customers.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(c => c.Id == os.CustomerId, ct);
        var veiculo = await _db.Vehicles.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(v => v.Id == os.VehicleId, ct);

        return new Dictionary<string, object?>(StringComparer.Ordinal)
        {
            ["oficina.nome"] = tenant?.NomeExibicao ?? "a oficina",
            ["oficina.telefone"] = tenant?.Phone,
            ["cliente.nome"] = cliente?.Name,
            ["cliente.primeiroNome"] = cliente?.PrimeiroNome,
            ["veiculo.modelo"] = string.IsNullOrWhiteSpace(veiculo?.ModelFamily) ? veiculo?.Model : veiculo!.ModelFamily,
            ["veiculo.versao"] = veiculo?.Model,
            ["veiculo.marca"] = veiculo?.Brand,
            ["veiculo.placa"] = veiculo?.PlacaFormatada,
            ["veiculo.ano"] = veiculo?.ModelYear,
            // Na entrega o km que importa é o de saída; na entrada, o de entrada.
            ["veiculo.km"] = os.MileageOut ?? os.MileageIn ?? veiculo?.CurrentMileage,
            ["os.numero"] = os.Number,
            ["os.total"] = os.Total,
        };
    }

    /// <summary>Texto do termo de entrada já com as variáveis resolvidas.</summary>
    public async Task<string> TermoDeEntradaAsync(ServiceOrder os, CancellationToken ct)
    {
        var s = await SettingsAsync(os.TenantId, ct);
        return await RenderizarAsync(s.CheckInTermText, os, ct);
    }

    /// <summary>Texto do termo de entrega já com as variáveis resolvidas.</summary>
    public async Task<string> TermoDeEntregaAsync(ServiceOrder os, CancellationToken ct)
    {
        var s = await SettingsAsync(os.TenantId, ct);
        return await RenderizarAsync(s.DeliveryTermText, os, ct);
    }

    /// <summary>Renderiza qualquer texto com as variáveis da OS.</summary>
    public async Task<string> RenderizarAsync(string? texto, ServiceOrder os, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(texto)) return string.Empty;
        var vars = await VariaveisAsync(os, ct);
        return Renderizar(texto, vars);
    }

    /// <summary>Substituição de <c>{{chave}}</c>; variável desconhecida sai como vazio (NOTIFICACOES §2).</summary>
    public string Renderizar(string texto, IReadOnlyDictionary<string, object?> vars)
    {
        if (_renderer is not null) return _renderer.Render(texto, vars).Text;

        var saida = texto;
        foreach (var (chave, valor) in vars)
            saida = saida.Replace("{{" + chave + "}}", valor?.ToString() ?? string.Empty, StringComparison.Ordinal);

        // Sobrou {{algo}} que ninguém conhece: vira vazio, nunca aparece a chave crua no termo.
        return System.Text.RegularExpressions.Regex.Replace(saida, @"\{\{[^}]{0,80}\}\}", string.Empty);
    }

    private async Task<TenantSettings> SettingsAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new TenantSettings { TenantId = tenantId };
}
