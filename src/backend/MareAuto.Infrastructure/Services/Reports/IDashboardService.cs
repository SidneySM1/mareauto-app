using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Reports;

/// <summary>
/// O que ESTE usuário pode ver no Início, já resolvido pelo endpoint a partir de
/// <c>API/Common/Permissoes.cs</c> (REQUISITOS §3).
///
/// POR QUE BOOLEANOS E NÃO A MATRIZ. <c>Permissoes</c> vive em <c>MareAuto.API</c> e a
/// Infrastructure não referencia a API (CONTEXTO §4.1) — se o serviço quisesse decidir permissão,
/// ou a camada invertia, ou a matriz virava duas. O endpoint traduz uma vez; o serviço só obedece.
/// E o efeito colateral é bom: o teste monta o perfil do mecânico à mão e prova que ele não vê
/// dinheiro, sem precisar de um HttpContext.
/// </summary>
/// <param name="UsuarioId">Para os recortes "só o meu" (OS atribuída, agenda do mecânico).</param>
/// <param name="Papel">Decide o LAYOUT (Comercial vê funil, mecânico vê o dia) — TELAS §1.3.</param>
/// <param name="VeOs">`os.ver` em qualquer modo.</param>
/// <param name="SoAsProprias">`os.ver` em modo `p` (mecânico, auxiliar): tudo recortado por responsável.</param>
/// <param name="VeAgenda">`agenda.ver`; com <paramref name="SoAsProprias"/> mostra só os dele.</param>
/// <param name="VeDinheiro">`financeiro.ver` — e só com <c>FinanceEnabled</c> os KPIs de dinheiro aparecem.</param>
/// <param name="VeRadar">`radar.ver`.</param>
/// <param name="VeFilaDeMensagens">`mensagens.fila` — mensagens que falharam.</param>
/// <param name="VePedidosDePeca">`execucao.pedir_peca` ou `estoque.ver` — pedidos de peça abertos.</param>
/// <param name="VePesquisa">`pesquisa.ver` — avaliações ≤ 6.</param>
/// <param name="VeIntegracoes">`integracoes.ver` (Dono/Gerente) — banner de integração em erro.</param>
/// <param name="VeGerencial">`relatorios.gerencial` — funil do Radar e atalhos de relatório.</param>
/// <param name="VeEquipe">`equipe.ver` — item "equipe convidada" do checklist.</param>
/// <param name="VeConfiguracoes">`configuracoes.editar` — é quem pode CUMPRIR o checklist de boas-vindas.</param>
public sealed record PerfilDoInicio(
    Guid? UsuarioId,
    UserRole Papel,
    bool VeOs = false,
    bool SoAsProprias = false,
    bool VeAgenda = false,
    bool VeDinheiro = false,
    bool VeRadar = false,
    bool VeFilaDeMensagens = false,
    bool VePedidosDePeca = false,
    bool VePesquisa = false,
    bool VeIntegracoes = false,
    bool VeGerencial = false,
    bool VeEquipe = false,
    bool VeConfiguracoes = false);

/// <summary>Os números grandes da faixa de KPIs (TELAS §3.2).</summary>
/// <param name="Escopo">
/// <c>oficina</c> ou <c>proprio</c>: é o que faz a faixa se chamar "Pátio" para a Recepção e
/// "Meu dia" para o mecânico, com o MESMO componente e sem o front adivinhar.
/// </param>
/// <param name="FaturamentoDoDia">
/// <c>null</c> quando o módulo financeiro está desligado ou o papel não vê dinheiro — NUNCA zero.
/// Zero é um fato ("hoje não entrou nada"); ausência é outro ("não dá para saber"), e o cartão
/// muda de texto conforme.
/// </param>
/// <param name="AReceber">A receber em aberto; mesma regra do anterior.</param>
/// <param name="APagarHoje">
/// O que a oficina paga HOJE (FIN-05). Mesma regra de nulo das duas anteriores: desligado ou sem
/// acesso é <c>null</c>, nunca zero — "hoje não vence nada" é informação, "não dá para saber" é outra.
/// </param>
/// <param name="APagarVencido">O que já venceu e segue em aberto; mesma regra.</param>
public sealed record KpisDoInicio(
    string Escopo,
    IReadOnlyDictionary<ServiceOrderStatus, int> PatioPorStatus,
    int NoPatio,
    int AguardandoCliente,
    int Prontos,
    int Atrasadas,
    int AguardandoPecas,
    decimal? FaturamentoDoDia,
    decimal? AReceber,
    decimal? APagarHoje,
    decimal? APagarVencido);

/// <summary>
/// Uma linha de "Precisa de atenção" (TELAS §3.2). Sempre com link: lista que não leva a lugar
/// nenhum é relatório, não fila de trabalho.
/// </summary>
/// <param name="Tipo">Chave estável em inglês (<c>quotes_waiting</c>, <c>overdue</c>…) para o front escolher ícone.</param>
/// <param name="Severidade">Pinta o item: <c>Critical</c> em vermelho, <c>Warning</c> em amarelo.</param>
public sealed record ItemDeAtencao(
    string Tipo,
    string Rotulo,
    int Quantidade,
    string Link,
    NotificationSeverity Severidade);

/// <summary>Agendamento de hoje no Início (até 6 + "Ver agenda").</summary>
public sealed record AgendaDeHojeItem(
    Guid Id,
    string Hora,
    string Cliente,
    string? Veiculo,
    string? Placa,
    string Motivo,
    AppointmentStatus Status,
    Guid? OsId);

/// <summary>Cartão do Radar no Início. <paramref name="Disponivel"/> falso = "ligue o Radar para ver".</summary>
public sealed record RadarNoInicio(bool Disponivel, string? Motivo, int NovasHoje, int MatchesHoje, int NaFila);

/// <summary>Integração com erro para o banner (Dono/Gerente).</summary>
public sealed record IntegracaoComErro(string Provider, string Nome, string? Detalhe, DateTime? DesdeQuando);

/// <summary>Um item do checklist de boas-vindas (first-run, dismissível).</summary>
public sealed record ItemDeBoasVindas(string Chave, string Rotulo, bool Feito, string Link);

/// <summary>Checklist de boas-vindas; <c>null</c> quando tudo está feito (não se mostra o que acabou).</summary>
public sealed record BoasVindas(IReadOnlyList<ItemDeBoasVindas> Itens, int Feitos, int Total);

/// <summary>Cartão do pátio no "Meu dia" do mecânico (mesmo conteúdo de <c>/patio</c>, só o dele e só hoje).</summary>
public sealed record CardDoMeuDia(
    Guid Id,
    int Numero,
    ServiceOrderStatus Status,
    string? Placa,
    string? Veiculo,
    string Cliente,
    string Queixa,
    DateTime? Prazo,
    bool Atrasada,
    bool ClienteAguardando,
    int PedidosDePecaAbertos);

/// <summary>OS em Contato do Comercial (TELAS §3.2: lista com "Registrar contato").</summary>
public sealed record OsEmContato(
    Guid Id,
    int Numero,
    string Cliente,
    string? Veiculo,
    string? Placa,
    DateTime CriadaEm,
    int Tentativas,
    ServiceOrderOrigin Origem);

/// <summary>
/// Bloco que não pôde ser calculado. O Início NUNCA cai por causa de um bloco: o cartão aparece com
/// o motivo em português e o resto da tela continua de pé (TELAS §3.2, "erro por bloco").
/// </summary>
public sealed record AvisoDeBloco(string Bloco, string Motivo);

/// <summary>Resposta de <c>GET /api/inicio</c> (API §20). Blocos nulos = não são deste papel.</summary>
public sealed record InicioDoDia(
    UserRole Papel,
    string Saudacao,
    DateOnly Hoje,
    KpisDoInicio? Kpis,
    IReadOnlyList<ItemDeAtencao> Atencao,
    IReadOnlyList<AgendaDeHojeItem>? AgendaHoje,
    int TotalDaAgendaHoje,
    RadarNoInicio? Radar,
    IReadOnlyList<IntegracaoComErro>? IntegracoesComErro,
    BoasVindas? FirstRun,
    IReadOnlyList<CardDoMeuDia>? MeuDia,
    FunilDoRadar? FunilRadar,
    IReadOnlyList<OsEmContato>? OsEmContato,
    IReadOnlyList<AvisoDeBloco> Avisos);

/// <summary>Início por papel (REL-01; TELAS §3.2; API §20 <c>GET /api/inicio</c>).</summary>
public interface IDashboardService
{
    Task<InicioDoDia> MontarAsync(Guid tenantId, PerfilDoInicio perfil, CancellationToken ct);
}
