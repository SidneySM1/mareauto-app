using System.Globalization;
using System.Text;
using MareAuto.API.Common;
using MareAuto.Infrastructure.Services.Reports;

namespace MareAuto.API.Endpoints.Relatorios;

/// <summary>
/// "Exportar CSV" de cada cartão de TELAS §3.24 (API §20 <c>GET /api/relatorios/*/csv</c>).
///
/// Duas decisões que parecem detalhe e não são, as duas pelo mesmo motivo — quem abre o arquivo é o
/// contador da oficina, no Excel em português:
/// <list type="bullet">
///   <item>separador <c>;</c> (com vírgula o Excel pt-BR joga tudo numa coluna só);</item>
///   <item>BOM UTF-8 no começo (sem ele "Mão de obra" vira "MÃ£o de obra").</item>
/// </list>
/// Mesma convenção do CSV de auditoria, de propósito: dois formatos de CSV no mesmo sistema é um
/// problema de suporte esperando para acontecer.
/// </summary>
public static class CsvDeRelatorio
{
    public const char Separador = ';';

    private static readonly CultureInfo PtBr = CultureInfo.GetCultureInfo("pt-BR");

    public static string Faturamento(RelatorioDeFaturamento r)
    {
        var sb = Comecar(["Período", "Mão de obra", "Peças", "Terceiros", "Taxas", "Descontos", "Total", "OS entregues"]);
        foreach (var b in r.Baldes)
            Linha(sb, [b.Rotulo, Moeda(b.MaoDeObra), Moeda(b.Pecas), Moeda(b.Terceiros), Moeda(b.Taxas),
                Moeda(b.Descontos), Moeda(b.Total), b.OsEntregues.ToString(PtBr)]);

        Linha(sb, ["Total", Moeda(r.Totais.MaoDeObra), Moeda(r.Totais.Pecas), Moeda(r.Totais.Terceiros),
            Moeda(r.Totais.Taxas), Moeda(r.Totais.Descontos), Moeda(r.Totais.Total), r.Totais.OsEntregues.ToString(PtBr)]);
        return sb.ToString();
    }

    public static string Os(RelatorioDeOs r)
    {
        var sb = Comecar(["Bloco", "Chave", "Valor"]);
        foreach (var s in r.PorStatus) Linha(sb, ["Por status", Rotulos.Status(s.Key), s.Value.ToString(PtBr)]);
        foreach (var o in r.PorOrigem) Linha(sb, ["Por origem", Rotulos.OrigemDaOs(o.Key), o.Value.ToString(PtBr)]);
        foreach (var t in r.TempoPorEtapa)
            Linha(sb, ["Tempo por etapa (h)", Rotulos.Status(t.Status), Numero(t.HorasMedias) + $" ({t.Amostras} amostras)"]);

        Linha(sb, ["Resumo", "Criadas", r.Criadas.ToString(PtBr)]);
        Linha(sb, ["Resumo", "Entregues", r.Entregues.ToString(PtBr)]);
        Linha(sb, ["Resumo", "Canceladas", r.Canceladas.ToString(PtBr)]);
        if (r.HorasDePortaAPorta is { } portaAPorta)
            Linha(sb, ["Resumo", "Horas de porta a porta", Numero(portaAPorta)]);

        Linha(sb, ["Orçamentos", "Enviados", r.Aprovacao.Enviados.ToString(PtBr)]);
        Linha(sb, ["Orçamentos", "Aprovados", r.Aprovacao.Aprovados.ToString(PtBr)]);
        Linha(sb, ["Orçamentos", "Parcialmente aprovados", r.Aprovacao.ParcialmenteAprovados.ToString(PtBr)]);
        Linha(sb, ["Orçamentos", "Recusados", r.Aprovacao.Recusados.ToString(PtBr)]);
        Linha(sb, ["Orçamentos", "Taxa por orçamento", Numero((double)r.Aprovacao.TaxaPorOrcamento) + "%"]);
        Linha(sb, ["Orçamentos", "Taxa por item", Numero((double)r.Aprovacao.TaxaPorItem) + "%"]);
        return sb.ToString();
    }

    public static string Mecanicos(IReadOnlyList<ProdutividadeDeMecanico> linhas)
    {
        var sb = Comecar(["Mecânico", "Horas apontadas", "Horas vendidas", "Eficiência", "OS concluídas",
            "Retrabalho (h)", "Retornos em garantia", "Ticket médio", "Faturamento", "NPS", "Avaliações"]);
        foreach (var m in linhas)
            Linha(sb, [m.Nome, Numero(m.HorasApontadas), Numero(m.HorasVendidas), Numero((double)m.Eficiencia) + "%",
                m.OsConcluidas.ToString(PtBr), Numero(m.HorasDeRetrabalho), m.RetornosEmGarantia.ToString(PtBr),
                Moeda(m.TicketMedio), Moeda(m.Faturamento), m.Nps?.ToString(PtBr) ?? "—", m.Avaliacoes.ToString(PtBr)]);
        return sb.ToString();
    }

    public static string Clientes(RelatorioDeClientes r)
    {
        var sb = Comecar(["Indicador", "Valor"]);
        Linha(sb, ["Ticket médio", Moeda(r.TicketMedio)]);
        Linha(sb, ["Clientes atendidos", r.ClientesAtendidos.ToString(PtBr)]);
        Linha(sb, ["Novos no período", r.Novos.ToString(PtBr)]);
        Linha(sb, ["Recorrentes no período", r.Recorrentes.ToString(PtBr)]);
        Linha(sb, ["Visitas por cliente (12 meses)", Numero((double)r.RecorrenciaMedia12m)]);
        Linha(sb, ["Sem retorno há 6 meses ou mais", r.SemRetorno6Meses.ToString(PtBr)]);
        Linha(sb, ["Clientes ativos", r.Ativos.ToString(PtBr)]);
        return sb.ToString();
    }

    public static string Catalogo(RelatorioDeCatalogo r)
    {
        var sb = Comecar(["Lista", "Item", "Vezes", "Total"]);
        foreach (var i in r.TopServicos) Linha(sb, ["Top serviços", i.Descricao, i.Vezes.ToString(PtBr), Moeda(i.Total)]);
        foreach (var i in r.TopPecas) Linha(sb, ["Top peças", i.Descricao, i.Vezes.ToString(PtBr), Moeda(i.Total)]);
        foreach (var i in r.MaisRecusados) Linha(sb, ["Mais recusados", i.Descricao, i.Vezes.ToString(PtBr), Moeda(i.Total)]);
        return sb.ToString();
    }

    public static string Radar(FunilDoRadar f)
    {
        var sb = Comecar(["Etapa", "Quantidade"]);
        if (!f.Disponivel)
        {
            Linha(sb, ["Radar indisponível", "—"]);
            return sb.ToString();
        }

        Linha(sb, [Rotulos.EtapaDoFunil("geradas"), f.Geradas.ToString(PtBr)]);
        Linha(sb, [Rotulos.EtapaDoFunil("exibidas"), f.Exibidas.ToString(PtBr)]);
        Linha(sb, [Rotulos.EtapaDoFunil("matches"), f.Matches.ToString(PtBr)]);
        Linha(sb, [Rotulos.EtapaDoFunil("respondidas"), f.Respondidas.ToString(PtBr)]);
        Linha(sb, [Rotulos.EtapaDoFunil("agendadas"), f.Agendadas.ToString(PtBr)]);
        Linha(sb, [Rotulos.EtapaDoFunil("entregues"), f.Entregues.ToString(PtBr)]);
        Linha(sb, ["Receita", Moeda(f.Receita)]);

        if (f.PorUsuario.Count > 0)
        {
            sb.AppendLine();
            Linha(sb, ["Usuário", "Matches", "Entregues", "Receita"]);
            foreach (var u in f.PorUsuario)
                Linha(sb, [u.Nome, u.Matches.ToString(PtBr), u.Entregues.ToString(PtBr), Moeda(u.Receita)]);
        }

        return sb.ToString();
    }

    public static string Financeiro(RelatorioFinanceiro r)
    {
        var sb = Comecar(["Forma de pagamento", "Quantidade", "Total", "Líquido"]);
        foreach (var f in r.PorForma)
            Linha(sb, [Rotulos.FormaDePagamento(f.Forma), f.Quantidade.ToString(PtBr), Moeda(f.Total), Moeda(f.Liquido)]);

        sb.AppendLine();
        Linha(sb, ["Indicador", "Valor"]);
        Linha(sb, ["Recebido", Moeda(r.Recebido)]);
        Linha(sb, ["Estornado", Moeda(r.Estornado)]);
        Linha(sb, ["A receber", Moeda(r.AReceber)]);
        Linha(sb, ["Vencido", Moeda(r.Vencido)]);
        Linha(sb, ["Parcelas vencidas", r.ParcelasVencidas.ToString(PtBr)]);
        Linha(sb, ["Comissões a pagar", Moeda(r.ComissoesPendentes)]);
        Linha(sb, ["Comissões pagas", Moeda(r.ComissoesPagas)]);
        Linha(sb, ["Pago no período", Moeda(r.Pago)]);
        Linha(sb, ["A pagar em aberto", Moeda(r.APagar)]);
        Linha(sb, ["A pagar vencido", Moeda(r.VencidoAPagar)]);
        Linha(sb, ["Contas vencidas", r.ContasVencidas.ToString()]);
        Linha(sb, ["Resultado de caixa", Moeda(r.ResultadoDeCaixa)]);

        if (r.PorCategoria.Count > 0)
        {
            sb.AppendLine();
            Linha(sb, ["Despesa por categoria", "Natureza", "Contas", "Total"]);
            foreach (var d in r.PorCategoria)
                Linha(sb, [d.Categoria, Rotulos.NaturezaDaDespesa(d.Natureza), d.Quantidade.ToString(), Moeda(d.Total)]);
        }
        return sb.ToString();
    }

    public static string Estoque(RelatorioDeEstoque r)
    {
        var sb = Comecar(["Lista", "SKU", "Peça", "Saldo", "Reservado", "Mínimo", "Custo médio",
            "Valor em estoque", "Dias parado", "Giro no período"]);

        foreach (var p in r.AbaixoDoMinimo) Peca(sb, "Abaixo do mínimo", p);
        foreach (var p in r.Parados) Peca(sb, "Parado", p);

        sb.AppendLine();
        Linha(sb, ["Indicador", "Valor"]);
        Linha(sb, ["Valor total em estoque", Moeda(r.ValorTotalEmEstoque)]);
        Linha(sb, ["Peças ativas", r.TotalDePecas.ToString(PtBr)]);
        if (!r.MovimentosDisponiveis)
            Linha(sb, ["Giro e dias parados", "módulo de estoque desligado"]);
        return sb.ToString();
    }

    public static string Resumos(IReadOnlyList<ResumoEnviado> linhas)
    {
        var sb = Comecar(["Resumo", "Dia", "Enviado em", "Destino"]);
        foreach (var r in linhas)
            Linha(sb, [r.Rotulo, r.Dia.ToString("dd/MM/yyyy", PtBr),
                r.EnviadoEm.ToString("dd/MM/yyyy HH:mm", PtBr), r.Destino]);
        return sb.ToString();
    }

    // ───────────────────────── Apoio ─────────────────────────

    private static void Peca(StringBuilder sb, string lista, PecaNoEstoque p) =>
        Linha(sb, [lista, p.Sku, p.Nome, Numero((double)p.Saldo), Numero((double)p.Reservado),
            p.Minimo is null ? "—" : Numero((double)p.Minimo.Value),
            p.CustoMedio is null ? "—" : Moeda(p.CustoMedio.Value),
            Moeda(p.ValorEmEstoque),
            p.DiasParado?.ToString(PtBr) ?? "—",
            Numero((double)p.GiroNoPeriodo)]);

    private static StringBuilder Comecar(string[] colunas)
    {
        var sb = new StringBuilder();
        sb.Append('﻿'); // BOM: sem ele o Excel pt-BR estraga os acentos
        Linha(sb, colunas);
        return sb;
    }

    private static void Linha(StringBuilder sb, string[] campos) =>
        sb.AppendLine(string.Join(Separador, campos.Select(Campo)));

    /// <summary>Escapa um campo: aspas duplicadas e cercas quando há separador, aspas ou quebra de linha.</summary>
    public static string Campo(string valor)
    {
        if (string.IsNullOrEmpty(valor)) return string.Empty;
        var precisa = valor.Contains(Separador) || valor.Contains('"') || valor.Contains('\n') || valor.Contains('\r');
        return precisa ? $"\"{valor.Replace("\"", "\"\"")}\"" : valor;
    }

    private static string Moeda(decimal valor) => valor.ToString("N2", PtBr);

    private static string Numero(double valor) => valor.ToString("N1", PtBr);

    /// <summary>Nome do arquivo baixado: <c>relatorio-faturamento-2026-12-01-a-2026-12-06.csv</c>.</summary>
    public static string NomeDoArquivo(string relatorio, PeriodoDeRelatorio periodo) =>
        $"relatorio-{relatorio}-{periodo.De:yyyy-MM-dd}-a-{periodo.Ate:yyyy-MM-dd}.csv";
}
