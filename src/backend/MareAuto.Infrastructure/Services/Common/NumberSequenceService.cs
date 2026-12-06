using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Common;

/// <summary>
/// <see cref="INumberSequence"/> (FUN-06). No PostgreSQL: <c>UPDATE … SET next_value = next_value + 1
/// WHERE tenant_id AND key RETURNING next_value - 1</c> — atômico, sem buraco visível, dentro da
/// transação de quem chama. Em outros provedores (testes) cai em leitura + gravação otimista.
/// </summary>
public sealed class NumberSequenceService : INumberSequence
{
    private readonly AppDbContext _db;

    public NumberSequenceService(AppDbContext db) => _db = db;

    public async Task<int> NextAsync(Guid tenantId, string key, CancellationToken ct)
    {
        if (_db.Database.IsNpgsql())
        {
            var atual = await _db.Database
                .SqlQuery<int>($"""
                    UPDATE auto.number_sequences
                       SET next_value = next_value + 1, updated_at = now()
                     WHERE tenant_id = {tenantId} AND "key" = {key}
                    RETURNING next_value - 1 AS "Value"
                    """)
                .ToListAsync(ct);
            if (atual.Count == 1) return atual[0];

            // Sequência ainda não existe (tenant antigo ou chave nova): cria começando em 1 e entrega o 1.
            await GarantirAsync(tenantId, key, ct);
            return await NextAsync(tenantId, key, ct);
        }

        // Caminho genérico (SQLite nos testes): lê e grava; o índice único (TenantId, Key) impede duplicar.
        var seq = await _db.NumberSequences
            .IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Key == key, ct);
        if (seq is null)
        {
            seq = new NumberSequence { TenantId = tenantId, Key = key, NextValue = 1 };
            _db.NumberSequences.Add(seq);
        }
        var valor = seq.NextValue;
        seq.NextValue = valor + 1;
        await _db.SaveChangesAsync(ct);
        return valor;
    }

    private async Task GarantirAsync(Guid tenantId, string key, CancellationToken ct)
    {
        var existe = await _db.NumberSequences.IgnoreQueryFilters()
            .AnyAsync(s => s.TenantId == tenantId && s.Key == key, ct);
        if (existe) return;
        _db.NumberSequences.Add(new NumberSequence { TenantId = tenantId, Key = key, NextValue = 1 });
        await _db.SaveChangesAsync(ct);
    }
}
