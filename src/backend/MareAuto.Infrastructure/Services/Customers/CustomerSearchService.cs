using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Customers;

/// <summary>
/// Busca de clientes por nome (sem acento), telefone (só dígitos), documento e e-mail — a mesma
/// consulta usada pela lista, pelo <c>CustomerLookup</c> do wizard de entrada e pela busca global.
/// Tudo recai sobre <c>Customer.SearchText</c> (minúsculas, sem acento), que já contém nome, fantasia,
/// telefones, documento e e-mail; assim é um índice só e o mesmo resultado em todos os lugares.
/// </summary>
public interface ICustomerSearchService
{
    /// <summary>Aplica o termo livre à consulta. Termo vazio devolve a consulta intacta.</summary>
    IQueryable<Customer> Aplicar(IQueryable<Customer> consulta, string? termo);

    /// <summary>Cliente pelo telefone exato (normalizado). Usado por `os`/`agenda`/webhook de entrada.</summary>
    Task<Customer?> PorTelefoneAsync(string? telefone, CancellationToken ct);

    /// <summary>Cliente pelo CPF/CNPJ (normalizado), para a checagem de duplicidade (RN-02).</summary>
    Task<Customer?> PorDocumentoAsync(string? documento, CancellationToken ct);
}

public sealed class CustomerSearchService : ICustomerSearchService
{
    private readonly AppDbContext _db;

    public CustomerSearchService(AppDbContext db) => _db = db;

    public IQueryable<Customer> Aplicar(IQueryable<Customer> consulta, string? termo)
    {
        if (string.IsNullOrWhiteSpace(termo)) return consulta;

        var digitos = Telefone.SoDigitos(termo);

        // Termo sem letra nenhuma é telefone ou documento: compara só os dígitos, porque a máscara
        // digitada ("(85) 91234", "123.456.789-09") nunca casaria com o que está gravado.
        if (digitos.Length >= 4 && !termo.Any(char.IsLetter))
        {
            var normalizado = Telefone.Normalizar(termo);
            return consulta.Where(c => c.SearchText.Contains(digitos)
                                       || (normalizado != null && c.Phone == normalizado));
        }

        var texto = Customer.NormalizarBusca(termo);
        if (texto.Length == 0) return consulta;

        return consulta.Where(c => c.SearchText.Contains(texto));
    }

    public async Task<Customer?> PorTelefoneAsync(string? telefone, CancellationToken ct)
    {
        var normalizado = Telefone.Normalizar(telefone);
        if (normalizado is null) return null;
        return await _db.Customers
            .Where(c => c.Phone == normalizado || c.Phone2 == normalizado)
            .OrderByDescending(c => c.IsActive)
            .ThenByDescending(c => c.LastVisitAt)
            .FirstOrDefaultAsync(ct);
    }

    public async Task<Customer?> PorDocumentoAsync(string? documento, CancellationToken ct)
    {
        var normalizado = Documentos.NormalizarCpf(documento) ?? Documentos.NormalizarCnpj(documento);
        if (normalizado is null) return null;
        return await _db.Customers.FirstOrDefaultAsync(c => c.Document == normalizado, ct);
    }
}
