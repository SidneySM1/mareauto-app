using MareAuto.API.Common;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Reports;

namespace MareAuto.API.Endpoints.Relatorios;

// DTOs do módulo relatorios (API §20). Os serviços da Infrastructure devolvem enums; aqui cada
// enum sai ACOMPANHADO do rótulo pt-BR pronto — o front não traduz status, e `Rotulos` é a fonte
// única do servidor (NF-07). Nomes de campo em camelCase pelo System.Text.Json.

/// <summary>Uma contagem por status, com o rótulo pronto para a coluna/legenda.</summary>
public sealed record ContagemPorStatus(ServiceOrderStatus Status, string Rotulo, int Quantidade);

/// <summary>Uma contagem por origem da OS ("quantas do Radar").</summary>
public sealed record ContagemPorOrigem(ServiceOrderOrigin Origem, string Rotulo, int Quantidade);

// ───────────────────────── GET /api/inicio ─────────────────────────

public sealed record KpisDoInicioDto(
    string Escopo,
    IReadOnlyList<ContagemPorStatus> PatioPorStatus,
    int NoPatio,
    int AguardandoCliente,
    int Prontos,
    int Atrasadas,
    int AguardandoPecas,
    decimal? FaturamentoDia,
    decimal? AReceber,
    decimal? APagarHoje,
    decimal? APagarVencido);

public sealed record ItemDeAtencaoDto(
    string Tipo,
    string TipoRotulo,
    string Rotulo,
    int Quantidade,
    string Link,
    NotificationSeverity Severidade,
    string SeveridadeRotulo);

public sealed record AgendaDeHojeDto(
    Guid Id,
    string Hora,
    string Cliente,
    string? Veiculo,
    string? Placa,
    string Motivo,
    AppointmentStatus Status,
    string StatusRotulo,
    Guid? OsId);

public sealed record CardDoMeuDiaDto(
    Guid Id,
    int Numero,
    ServiceOrderStatus Status,
    string StatusRotulo,
    string? Placa,
    string? Veiculo,
    string Cliente,
    string Queixa,
    DateTime? Prazo,
    bool Atrasada,
    bool ClienteAguardando,
    int PedidosDePecaAbertos);

public sealed record OsEmContatoDto(
    Guid Id,
    int Numero,
    string Cliente,
    string? Veiculo,
    string? Placa,
    DateTime CriadaEm,
    int Tentativas,
    ServiceOrderOrigin Origem,
    string OrigemRotulo);

public sealed record ItemDeBoasVindasDto(string Chave, string Rotulo, bool Feito, string Link);

public sealed record BoasVindasDto(IReadOnlyList<ItemDeBoasVindasDto> Itens, int Feitos, int Total);

/// <summary>Funil do Radar como a tela desenha (etapas em ordem + taxas).</summary>
public sealed record FunilDoRadarDto(
    bool Disponivel,
    int Geradas,
    int Exibidas,
    int Matches,
    int Respondidas,
    int Agendadas,
    int Entregues,
    decimal Receita,
    decimal TaxaDeMatch,
    decimal TaxaDeConversao,
    IReadOnlyList<EtapaDoFunilDto> Etapas,
    IReadOnlyList<MatchesPorUsuarioDto> PorUsuario);

public sealed record EtapaDoFunilDto(string Chave, string Rotulo, int Quantidade);

public sealed record MatchesPorUsuarioDto(Guid UsuarioId, string Nome, int Matches, int Entregues, decimal Receita);

/// <summary>Resposta de <c>GET /api/inicio</c> (API §20).</summary>
public sealed record InicioDto(
    UserRole Papel,
    string PapelRotulo,
    string Saudacao,
    DateOnly Hoje,
    KpisDoInicioDto? Kpis,
    IReadOnlyList<ItemDeAtencaoDto> Atencao,
    IReadOnlyList<AgendaDeHojeDto>? AgendaHoje,
    int TotalDaAgendaHoje,
    RadarNoInicio? Radar,
    IReadOnlyList<IntegracaoComErro>? IntegracoesComErro,
    BoasVindasDto? FirstRun,
    IReadOnlyList<CardDoMeuDiaDto>? MeuDia,
    FunilDoRadarDto? FunilRadar,
    IReadOnlyList<OsEmContatoDto>? OsEmContato,
    IReadOnlyList<AvisoDeBloco> Avisos);

// ───────────────────────── GET /api/relatorios/* ─────────────────────────

public sealed record RelatorioDeOsDto(
    string Periodo,
    IReadOnlyList<ContagemPorStatus> PorStatus,
    IReadOnlyList<ContagemPorOrigem> PorOrigem,
    int Criadas,
    int Entregues,
    int Canceladas,
    IReadOnlyList<TempoPorEtapaDto> TempoPorEtapa,
    double? HorasDePortaAPorta,
    AprovacaoDeOrcamento Aprovacao);

public sealed record TempoPorEtapaDto(ServiceOrderStatus Status, string Rotulo, double HorasMedias, int Amostras);

public sealed record RecebimentoPorFormaDto(PaymentMethod Forma, string Rotulo, int Quantidade, decimal Total, decimal Liquido);

public sealed record RelatorioFinanceiroDto(
    string Periodo,
    IReadOnlyList<RecebimentoPorFormaDto> PorForma,
    decimal Recebido,
    decimal Estornado,
    decimal AReceber,
    decimal Vencido,
    int ParcelasVencidas,
    decimal ComissoesPendentes,
    decimal ComissoesPagas,
    decimal Pago,
    decimal APagar,
    decimal VencidoAPagar,
    int ContasVencidas,
    IReadOnlyList<DespesaPorCategoriaDto> PorCategoria,
    decimal ResultadoDeCaixa);

public sealed record DespesaPorCategoriaDto(Guid CategoriaId, string Categoria, string Natureza,
    int Quantidade, decimal Total);

public sealed record ResumoEnviadoDto(
    Guid Id,
    string Chave,
    string Rotulo,
    DateOnly Dia,
    DateTime EnviadoEm,
    string Destino,
    IReadOnlyDictionary<string, string> Resumo);

/// <summary>Resposta de <c>POST /api/relatorios/resumos/enviar-agora</c>.</summary>
public sealed record EnvioDeResumoDto(bool Enviado, string Mensagem, DateOnly Dia);

/// <summary>Conversões serviço → DTO. Estáticas e sem estado: dá para testar sem HTTP.</summary>
public static class RelatoriosMapas
{
    public static IReadOnlyList<ContagemPorStatus> PorStatus(IReadOnlyDictionary<ServiceOrderStatus, int> mapa) =>
        mapa.OrderBy(p => (int)p.Key)
            .Select(p => new ContagemPorStatus(p.Key, Rotulos.Status(p.Key), p.Value))
            .ToList();

    public static IReadOnlyList<ContagemPorOrigem> PorOrigem(IReadOnlyDictionary<ServiceOrderOrigin, int> mapa) =>
        mapa.OrderByDescending(p => p.Value)
            .Select(p => new ContagemPorOrigem(p.Key, Rotulos.OrigemDaOs(p.Key), p.Value))
            .ToList();

    public static KpisDoInicioDto Kpis(KpisDoInicio k) =>
        new(k.Escopo, PorStatus(k.PatioPorStatus), k.NoPatio, k.AguardandoCliente, k.Prontos,
            k.Atrasadas, k.AguardandoPecas, k.FaturamentoDoDia, k.AReceber, k.APagarHoje, k.APagarVencido);

    public static ItemDeAtencaoDto Atencao(ItemDeAtencao i) =>
        new(i.Tipo, Rotulos.TipoDeAtencao(i.Tipo), i.Rotulo, i.Quantidade, i.Link, i.Severidade,
            Rotulos.Severidade(i.Severidade));

    public static AgendaDeHojeDto Agenda(AgendaDeHojeItem a) =>
        new(a.Id, a.Hora, a.Cliente, a.Veiculo, a.Placa, a.Motivo, a.Status,
            Rotulos.StatusDoAgendamento(a.Status), a.OsId);

    public static CardDoMeuDiaDto MeuDia(CardDoMeuDia c) =>
        new(c.Id, c.Numero, c.Status, Rotulos.Status(c.Status), c.Placa, c.Veiculo, c.Cliente,
            c.Queixa, c.Prazo, c.Atrasada, c.ClienteAguardando, c.PedidosDePecaAbertos);

    public static OsEmContatoDto EmContato(OsEmContato o) =>
        new(o.Id, o.Numero, o.Cliente, o.Veiculo, o.Placa, o.CriadaEm, o.Tentativas, o.Origem,
            Rotulos.OrigemDaOs(o.Origem));

    public static BoasVindasDto BoasVindas(Infrastructure.Services.Reports.BoasVindas b) =>
        new(b.Itens.Select(i => new ItemDeBoasVindasDto(i.Chave, Rotulos.ItemDeBoasVindas(i.Chave), i.Feito, i.Link)).ToList(),
            b.Feitos, b.Total);

    /// <summary>
    /// O funil vira também uma LISTA ORDENADA de etapas, porque é assim que a tela desenha o
    /// gráfico: sem isso o front teria de repetir a ordem das etapas e os rótulos.
    /// </summary>
    public static FunilDoRadarDto Funil(FunilDoRadar f) =>
        new(f.Disponivel, f.Geradas, f.Exibidas, f.Matches, f.Respondidas, f.Agendadas, f.Entregues,
            f.Receita, f.TaxaDeMatch, f.TaxaDeConversao,
            [
                new("geradas", Rotulos.EtapaDoFunil("geradas"), f.Geradas),
                new("exibidas", Rotulos.EtapaDoFunil("exibidas"), f.Exibidas),
                new("matches", Rotulos.EtapaDoFunil("matches"), f.Matches),
                new("respondidas", Rotulos.EtapaDoFunil("respondidas"), f.Respondidas),
                new("agendadas", Rotulos.EtapaDoFunil("agendadas"), f.Agendadas),
                new("entregues", Rotulos.EtapaDoFunil("entregues"), f.Entregues),
            ],
            f.PorUsuario.Select(u => new MatchesPorUsuarioDto(u.UsuarioId, u.Nome, u.Matches, u.Entregues, u.Receita)).ToList());

    public static RelatorioDeOsDto Os(RelatorioDeOs r) =>
        new(r.Periodo, PorStatus(r.PorStatus), PorOrigem(r.PorOrigem), r.Criadas, r.Entregues, r.Canceladas,
            r.TempoPorEtapa.Select(t => new TempoPorEtapaDto(t.Status, Rotulos.Status(t.Status), t.HorasMedias, t.Amostras)).ToList(),
            r.HorasDePortaAPorta, r.Aprovacao);

    public static RelatorioFinanceiroDto Financeiro(RelatorioFinanceiro r) =>
        new(r.Periodo,
            r.PorForma.Select(f => new RecebimentoPorFormaDto(f.Forma, Rotulos.FormaDePagamento(f.Forma), f.Quantidade, f.Total, f.Liquido)).ToList(),
            r.Recebido, r.Estornado, r.AReceber, r.Vencido, r.ParcelasVencidas,
            r.ComissoesPendentes, r.ComissoesPagas,
            r.Pago, r.APagar, r.VencidoAPagar, r.ContasVencidas,
            r.PorCategoria.Select(d => new DespesaPorCategoriaDto(
                d.CategoriaId, d.Categoria, Rotulos.NaturezaDaDespesa(d.Natureza), d.Quantidade, d.Total)).ToList(),
            r.ResultadoDeCaixa);

    public static InicioDto Inicio(InicioDoDia i) =>
        new(i.Papel,
            Rotulos.Papel(i.Papel),
            i.Saudacao,
            i.Hoje,
            i.Kpis is null ? null : Kpis(i.Kpis),
            i.Atencao.Select(Atencao).ToList(),
            i.AgendaHoje?.Select(Agenda).ToList(),
            i.TotalDaAgendaHoje,
            i.Radar,
            i.IntegracoesComErro,
            i.FirstRun is null ? null : BoasVindas(i.FirstRun),
            i.MeuDia?.Select(MeuDia).ToList(),
            i.FunilRadar is null ? null : Funil(i.FunilRadar),
            i.OsEmContato?.Select(EmContato).ToList(),
            i.Avisos);
}
