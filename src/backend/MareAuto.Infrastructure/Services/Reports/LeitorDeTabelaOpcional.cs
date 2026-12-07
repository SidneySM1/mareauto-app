using System.Data;
using System.Data.Common;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Storage;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>
/// Lê a tabela de um módulo que PODE NÃO EXISTIR (<c>radar</c>, <c>estoque</c>) sem acoplar o
/// relatório à entidade dele e sem derrubar a tela quando ele não está no ar.
///
/// POR QUE ISTO EXISTE. O Início é a primeira tela que o dono vê, e o cartão do Radar faz parte
/// dela (TELAS §3.2). Mas <c>RadarSuggestion</c> é entidade do módulo <c>radar</c> e
/// <c>StockMovement</c> do <c>estoque</c> — PLANO §3 proíbe um módulo de referenciar a entidade do
/// outro, e os dois são opcionais. Sem esta ponte, só havia duas saídas ruins: ou o Início não
/// mostra Radar (e perde o que mais rende), ou o módulo <c>relatorios</c> não compila sozinho.
///
/// COMO DEGRADA, em três camadas:
/// <list type="number">
///   <item><see cref="Existe"/> consulta o MODELO do EF, não o banco: se nenhum
///   <c>IEntityTypeConfiguration&lt;RadarSuggestion&gt;</c> foi compilado no assembly, a entidade
///   não está no modelo e a resposta é "indisponível" sem tocar no banco;</item>
///   <item>o nome da tabela, do schema e de CADA COLUNA sai do modelo (e não de string fixa), com
///   <c>snake_case</c> só como último recurso: se o módulo <c>radar</c> renomear uma coluna, a
///   leitura acompanha;</item>
///   <item>qualquer exceção na consulta vira log de depuração e resultado vazio — a tabela pode
///   existir no modelo e ainda não existir no banco (migration não gerada).</item>
/// </list>
///
/// É ADO.NET porque não há <c>DbSet</c> para estas tabelas aqui, e o delimitador de identificador
/// vem do próprio provedor (<see cref="ISqlGenerationHelper"/>): no PostgreSQL a tabela é
/// <c>auto.radar_suggestions</c>, mas no SQLite dos testes o EF cria UM identificador chamado
/// <c>"auto.radar_suggestions"</c> — escrever o SQL na mão com o schema solto funcionaria num e
/// falharia no outro, em silêncio, que é exatamente o tipo de defeito que este repositório já pagou.
/// </summary>
public sealed class LeitorDeTabelaOpcional
{
    private readonly AppDbContext _db;
    private readonly ILogger _log;

    public LeitorDeTabelaOpcional(AppDbContext db, ILogger log)
    {
        _db = db;
        _log = log;
    }

    /// <summary>Tabela resolvida no modelo: nome já delimitado para o provedor e colunas por propriedade.</summary>
    public sealed record Tabela(string NomeSql, IReadOnlyDictionary<string, string> Colunas)
    {
        /// <summary>
        /// Coluna de uma propriedade, já delimitada. Propriedade que o módulo não declarou cai no
        /// <c>snake_case</c> do nome — a consulta então falha e degrada, em vez de somar errado.
        /// </summary>
        public string Coluna(string propriedade) =>
            Colunas.TryGetValue(propriedade, out var c) ? c : AppDbContext.SnakeCase(propriedade);
    }

    /// <summary>A entidade está no modelo? (Módulo compilado na árvore.)</summary>
    public bool Existe(string nomeDaEntidade) => Buscar(nomeDaEntidade) is not null;

    /// <summary>
    /// Resolve nome de tabela e colunas; <c>null</c> quando a entidade não está no modelo.
    /// </summary>
    public Tabela? Resolver(string nomeDaEntidade)
    {
        var et = Buscar(nomeDaEntidade);
        if (et is null) return null;

        var tabela = et.GetTableName();
        if (string.IsNullOrEmpty(tabela)) return null;

        var schema = et.GetSchema() ?? _db.Model.GetDefaultSchema();
        var helper = _db.GetService<ISqlGenerationHelper>();
        var identificador = StoreObjectIdentifier.Table(tabela, schema);

        var colunas = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var p in et.GetProperties())
        {
            var coluna = p.GetColumnName(identificador) ?? p.GetColumnName();
            if (!string.IsNullOrEmpty(coluna)) colunas[p.Name] = helper.DelimitIdentifier(coluna);
        }

        return new Tabela(helper.DelimitIdentifier(tabela, schema), colunas);
    }

    private IEntityType? Buscar(string nomeDaEntidade) =>
        _db.Model.GetEntityTypes().FirstOrDefault(t =>
            string.Equals(t.ClrType.Name, nomeDaEntidade, StringComparison.Ordinal));

    /// <summary>
    /// Executa a consulta e entrega cada linha ao leitor. Devolve <c>false</c> quando nada pôde ser
    /// lido (tabela ausente no banco, coluna diferente, provedor não relacional) — e quem chama usa
    /// isso para mostrar "não foi possível calcular", nunca zero.
    /// </summary>
    public async Task<bool> LerAsync(string sql, Action<DbCommand> parametros, Action<DbDataReader> porLinha,
        string modulo, CancellationToken ct)
    {
        if (!_db.Database.IsRelational()) return false;

        var conexao = _db.Database.GetDbConnection();
        var abriAqui = conexao.State != ConnectionState.Open;
        try
        {
            if (abriAqui) await conexao.OpenAsync(ct);

            await using var cmd = conexao.CreateCommand();
            cmd.CommandText = sql;
            if (_db.Database.CurrentTransaction is not null)
                cmd.Transaction = _db.Database.CurrentTransaction.GetDbTransaction();
            parametros(cmd);

            await using var leitor = await cmd.ExecuteReaderAsync(ct);
            while (await leitor.ReadAsync(ct)) porLinha(leitor);
            return true;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _log.LogDebug(ex, "Relatórios: leitura do módulo `{Modulo}` indisponível.", modulo);
            return false;
        }
        finally
        {
            if (abriAqui && conexao.State == ConnectionState.Open) await conexao.CloseAsync();
        }
    }

    public static void Parametro(DbCommand cmd, string nome, object? valor)
    {
        var p = cmd.CreateParameter();
        p.ParameterName = nome;
        p.Value = valor ?? DBNull.Value;
        cmd.Parameters.Add(p);
    }

    /// <summary>Int de uma coluna que pode vir nula, bigint (PostgreSQL) ou long (SQLite).</summary>
    public static int Inteiro(DbDataReader leitor, int indice) =>
        leitor.IsDBNull(indice) ? 0 : Convert.ToInt32(leitor.GetValue(indice));

    public static decimal Decimal(DbDataReader leitor, int indice) =>
        leitor.IsDBNull(indice) ? 0m : Convert.ToDecimal(leitor.GetValue(indice));
}
