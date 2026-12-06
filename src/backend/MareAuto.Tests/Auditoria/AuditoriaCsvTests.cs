using MareAuto.API.Common;
using MareAuto.API.Endpoints.Auditoria;
using MareAuto.Domain.Entities;

namespace MareAuto.Tests.Auditoria;

/// <summary>Exportação CSV (API §21): cabeçalho, escape, fuso da oficina e recorte por tenant.</summary>
public sealed class AuditoriaCsvTests : AuditoriaTesteBase
{
    private const string CabecalhoEsperado = "Data/hora;Entidade;Identificador;Ação;Autor;Destaque;Alterações;IP";

    private static string[] Linhas(string csv) =>
        csv.TrimStart('﻿').Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Divide uma linha de CSV respeitando as aspas — é assim que o Excel lê.</summary>
    private static List<string> Celulas(string linha)
    {
        var celulas = new List<string>();
        var atual = new System.Text.StringBuilder();
        var dentroDeAspas = false;

        for (var i = 0; i < linha.Length; i++)
        {
            var c = linha[i];
            if (dentroDeAspas)
            {
                if (c == '"' && i + 1 < linha.Length && linha[i + 1] == '"') { atual.Append('"'); i++; }
                else if (c == '"') dentroDeAspas = false;
                else atual.Append(c);
            }
            else if (c == '"') dentroDeAspas = true;
            else if (c == AuditoriaConsulta.SeparadorCsv) { celulas.Add(atual.ToString()); atual.Clear(); }
            else atual.Append(c);
        }

        celulas.Add(atual.ToString());
        return celulas;
    }

    [Fact]
    public void Cabecalho_em_pt_BR_na_ordem_das_colunas()
    {
        var csv = AuditoriaConsulta.MontarCsv([], "America/Sao_Paulo");

        Assert.StartsWith("﻿", csv);                      // BOM: sem ele o Excel estraga os acentos
        Assert.Equal(CabecalhoEsperado, Linhas(csv)[0]);
        Assert.Equal(AuditoriaConsulta.ColunasCsv, Celulas(Linhas(csv)[0]));
        Assert.Equal(';', AuditoriaConsulta.SeparadorCsv);     // separador do Excel em pt-BR
    }

    [Fact]
    public void Exporta_os_registros_da_oficina_com_data_no_fuso_local()
    {
        using var db = ComoOficinaA();
        var logs = AuditoriaConsulta
            .Ordenar(AuditoriaConsulta.Filtrar(db.ActivityLogs, new AuditoriaConsulta.Filtro()), new ParametrosDePagina(1, 1, "-at", null))
            .ToList();

        var linhas = Linhas(AuditoriaConsulta.MontarCsv(logs, "America/Sao_Paulo"));

        Assert.Equal(CabecalhoEsperado, linhas[0]);
        Assert.Equal(6, linhas.Length);                        // cabeçalho + 5 registros da oficina A
        Assert.DoesNotContain(linhas, l => l.Contains("Carla Dias"));   // nada da oficina B

        // Base é 01/12/2026 12:00Z → 09:00 em São Paulo (UTC-3); a 1ª linha é o registro mais recente.
        var primeira = Celulas(linhas[1]);
        Assert.Equal("01/12/2026 09:00:00", primeira[0]);
        Assert.Equal("Usuário", primeira[1]);
        Assert.Equal("entrou", primeira[3]);
        Assert.Equal("Ana Souza", primeira[4]);
        Assert.Equal("Não", primeira[5]);
        Assert.Equal("10.0.0.1", primeira[7]);
    }

    [Fact]
    public void Destaque_sai_como_Sim_e_o_resumo_mostra_o_diff()
    {
        using var db = ComoOficinaA();
        var alterada = db.ActivityLogs.Single(l => l.Action == "service_order.updated");

        var celulas = Celulas(Linhas(AuditoriaConsulta.MontarCsv([alterada], "America/Sao_Paulo"))[1]);

        Assert.Equal("Ordem de serviço", celulas[1]);
        Assert.Equal(alterada.EntityId.ToString(), celulas[2]);
        Assert.Equal("alterou", celulas[3]);
        Assert.Equal("Sim", celulas[5]);
        Assert.Contains("Total:", celulas[6]);
        Assert.Contains("1.289,90", celulas[6]);               // dinheiro em pt-BR
        Assert.Contains("Status: Approved → InProgress", celulas[6]);
    }

    [Fact]
    public void Campo_com_separador_aspas_ou_quebra_de_linha_e_escapado()
    {
        Assert.Equal("simples", AuditoriaConsulta.Campo("simples"));
        Assert.Equal("\"a;b\"", AuditoriaConsulta.Campo("a;b"));
        Assert.Equal("\"diz \"\"oi\"\"\"", AuditoriaConsulta.Campo("diz \"oi\""));
        Assert.Equal("\"linha1\nlinha2\"", AuditoriaConsulta.Campo("linha1\nlinha2"));
        Assert.Equal(string.Empty, AuditoriaConsulta.Campo(string.Empty));
    }

    [Fact]
    public void Separador_dentro_do_texto_nao_quebra_as_colunas()
    {
        var log = new ActivityLog
        {
            TenantId = OficinaA,
            At = Base,
            EntityType = "ServiceOrder",
            EntityId = OsId,
            Action = "service_order.updated",
            ActorName = "Ana; Souza",
            ChangesJson = """{"observacao":{"de":"antes; com ponto e vírgula","para":"depois"}}""",
        };

        var celulas = Celulas(Linhas(AuditoriaConsulta.MontarCsv([log], "America/Sao_Paulo"))[1]);

        Assert.Equal(AuditoriaConsulta.ColunasCsv.Length, celulas.Count);
        Assert.Equal("Ana; Souza", celulas[4]);
        Assert.Equal("Observação: antes; com ponto e vírgula → depois", celulas[6]);
    }

    [Fact]
    public void Linha_sem_changes_json_sai_com_a_coluna_de_alteracoes_vazia()
    {
        using var db = ComoOficinaA();
        var excluido = db.ActivityLogs.Single(l => l.Action == "customer.deleted");

        var celulas = Celulas(Linhas(AuditoriaConsulta.MontarCsv([excluido], "America/Sao_Paulo"))[1]);

        Assert.Equal("Cliente", celulas[1]);
        Assert.Equal("excluiu", celulas[3]);
        Assert.Equal(string.Empty, celulas[6]);
    }

    [Fact]
    public void Nome_do_arquivo_usa_a_data_local()
    {
        Assert.Matches(@"^auditoria-\d{4}-\d{2}-\d{2}\.csv$", AuditoriaConsulta.NomeArquivoCsv("America/Sao_Paulo"));
    }
}
