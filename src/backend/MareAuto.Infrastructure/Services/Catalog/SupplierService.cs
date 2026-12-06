using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Catalog;

/// <summary>
/// Fornecedores do catálogo (CAT-06). Concentra a normalização (documento só dígitos, telefone E.164)
/// e as duas perguntas que outros módulos fazem: "este fornecedor existe e está ativo?" e "qual o
/// nome dele?" — o orçamento (item terceirizado) e as compras passam por aqui em vez de repetir a
/// consulta. Nada de SaveChanges: quem chama confirma com o <c>IUnitOfWork</c>.
/// </summary>
public sealed class SupplierService
{
    private readonly AppDbContext _db;

    public SupplierService(AppDbContext db) => _db = db;

    /// <summary>Erro de validação de fornecedor: campo → mensagem (vira <c>400 validacao</c> no endpoint).</summary>
    public sealed record Validacao(Dictionary<string, string> Fields)
    {
        public bool Ok => Fields.Count == 0;
    }

    public sealed record DadosFornecedor(
        string? Nome,
        string? Documento,
        string? Telefone,
        string? Email,
        string? Contato,
        int? PrazoEntregaDias,
        string? Observacoes,
        bool? Ativo);

    /// <summary>
    /// Valida e aplica os dados no fornecedor (novo ou existente). Documento é opcional, mas quando
    /// vem precisa ser CPF ou CNPJ válido e inédito na oficina — fornecedor duplicado estraga o
    /// histórico de compras.
    /// </summary>
    public async Task<Validacao> AplicarAsync(Supplier destino, DadosFornecedor dados, CancellationToken ct)
    {
        var fields = new Dictionary<string, string>();

        var nome = dados.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(nome) || nome.Length < 2)
            fields["nome"] = "Informe o nome do fornecedor.";
        else if (nome.Length > 160)
            fields["nome"] = "Nome muito longo (máximo 160 caracteres).";

        var documento = SoDigitos(dados.Documento);
        if (documento is not null && !Documentos.DocumentoValido(documento))
            fields["documento"] = "CPF ou CNPJ inválido. Confira os dígitos ou deixe em branco.";

        string? telefone = null;
        if (!string.IsNullOrWhiteSpace(dados.Telefone))
        {
            telefone = Telefone.Normalizar(dados.Telefone);
            if (telefone is null) fields["telefone"] = "Telefone inválido. Use DDD + número, ex.: (85) 99999-0000.";
        }

        var email = dados.Email?.Trim().ToLowerInvariant();
        if (!string.IsNullOrWhiteSpace(email) && (!email.Contains('@') || email.Length > 160))
            fields["email"] = "Informe um e-mail válido ou deixe em branco.";

        if (dados.PrazoEntregaDias is < 0 or > 365)
            fields["prazoEntregaDias"] = "Prazo de entrega entre 0 e 365 dias.";

        if (documento is not null && !fields.ContainsKey("documento"))
        {
            var jaExiste = await _db.Suppliers
                .AnyAsync(f => f.Id != destino.Id && f.Document == documento, ct);
            if (jaExiste) fields["documento"] = "Já existe um fornecedor com este CPF/CNPJ.";
        }

        if (fields.Count > 0) return new Validacao(fields);

        destino.Name = nome!;
        destino.Document = documento;
        destino.Phone = telefone;
        destino.Email = string.IsNullOrWhiteSpace(email) ? null : email;
        destino.ContactName = Limitar(dados.Contato, 120);
        destino.LeadTimeDays = dados.PrazoEntregaDias;
        destino.Notes = Limitar(dados.Observacoes, 2000);
        if (dados.Ativo is not null) destino.IsActive = dados.Ativo.Value;
        CatalogText.Atualizar(destino);

        return new Validacao([]);
    }

    /// <summary>O fornecedor existe nesta oficina (e está ativo, se exigido)? Usado pelo orçamento e pelas compras.</summary>
    public Task<bool> ExisteAsync(Guid id, bool exigirAtivo, CancellationToken ct) =>
        _db.Suppliers.AnyAsync(f => f.Id == id && (!exigirAtivo || f.IsActive), ct);

    public async Task<IReadOnlyDictionary<Guid, string>> NomesAsync(IEnumerable<Guid> ids, CancellationToken ct)
    {
        var alvo = ids.Distinct().ToArray();
        if (alvo.Length == 0) return new Dictionary<Guid, string>();
        return await _db.Suppliers.Where(f => alvo.Contains(f.Id)).ToDictionaryAsync(f => f.Id, f => f.Name, ct);
    }

    private static string? SoDigitos(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var digitos = new string(valor.Where(char.IsAsciiDigit).ToArray());
        return digitos.Length == 0 ? null : digitos;
    }

    private static string? Limitar(string? valor, int max)
    {
        var texto = valor?.Trim();
        if (string.IsNullOrEmpty(texto)) return null;
        return texto.Length <= max ? texto : texto[..max];
    }
}
