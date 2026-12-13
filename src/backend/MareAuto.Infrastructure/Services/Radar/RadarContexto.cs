using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// Tudo o que as regras do Radar precisam saber sobre UM veículo, já carregado do banco
/// (IA.md §9 passo 5: "com dados pré-carregados"). O avaliador dos 23 sinais é uma função PURA
/// sobre este objeto — nenhuma consulta dentro do laço, e teste sem banco quando interessa só a regra.
/// </summary>
/// <param name="Veiculo">Veículo ativo, não excluído do Radar.</param>
/// <param name="Cliente">Dono, ativo e com telefone.</param>
/// <param name="Hoje">Dia local da oficina (fuso do tenant).</param>
/// <param name="KmProjetado">Km estimado para hoje (RN-06); nulo quando não há base.</param>
/// <param name="KmEstimado">Verdadeiro quando o km é projeção — o texto diz "cerca de".</param>
/// <param name="Planos">Plano preventivo do veículo, item por item, com o tipo resolvido.</param>
/// <param name="Checklists">Resultados de checklist <c>Attention</c>/<c>Replace</c>, do mais novo para o mais antigo.</param>
/// <param name="ItensRecusados">Itens de orçamento recusados/adiados/pulados (com urgência e data).</param>
/// <param name="Garantias">Garantias vigentes do veículo.</param>
/// <param name="Registros">Registros de manutenção (de OS, declarados, importados) para "foi coberto depois?".</param>
/// <param name="OsEntregues">OS entregues, do mais novo para o mais antigo.</param>
/// <param name="UltimoContatoEm">Última mensagem enviada ou OS do cliente (relacionamento).</param>
/// <param name="NotaRecente">NPS dos últimos 60 dias (penalidade e pedido de avaliação).</param>
/// <param name="PedidoDeAvaliacaoPendente">NPS ≥ 9 recente sem <c>ReviewLinkShownAt</c>.</param>
/// <param name="GoogleReviewConfigurado">O tenant tem <c>GoogleReviewUrl</c>.</param>
/// <param name="MarketingSemResposta">Mensagens de marketing sem resposta nos últimos 90 dias (penalidade).</param>
/// <param name="SinaisDescartados">Códigos com "não se aplica" há menos de 180 dias (exclusão 6 de §5.1).</param>
/// <param name="Settings">Parâmetros do tenant (dias de "perto do vencimento", etc.).</param>
public sealed record RadarVeiculoContexto(
    Vehicle Veiculo,
    Customer Cliente,
    DateOnly Hoje,
    int? KmProjetado,
    bool KmEstimado,
    IReadOnlyList<RadarPlanoDoVeiculo> Planos,
    IReadOnlyList<RadarChecklistDoVeiculo> Checklists,
    IReadOnlyList<RadarItemRecusado> ItensRecusados,
    IReadOnlyList<RadarGarantiaDoVeiculo> Garantias,
    IReadOnlyList<RadarRegistroDeManutencao> Registros,
    IReadOnlyList<RadarOsEntregue> OsEntregues,
    DateOnly? UltimoContatoEm,
    short? NotaRecente,
    bool PedidoDeAvaliacaoPendente,
    bool GoogleReviewConfigurado,
    int MarketingSemResposta,
    IReadOnlySet<string> SinaisDescartados,
    TenantSettings Settings,
    /// <summary>Média MEDIDA de km por dia (RN-06); zero quando não houve leitura suficiente.</summary>
    decimal MediaDiariaKm = 0,
    /// <summary>A média caiu no padrão do tenant em vez de sair de duas leituras reais do odômetro.</summary>
    bool MediaDeKmEstimada = true)
{
    /// <summary>
    /// Quanto o dono roda por SEMANA, que é como se fala disso ("uns 300 por semana"). Nulo
    /// enquanto a média for o chute do tenant: dizer ao modelo que o cliente roda 280 km por semana
    /// quando ninguém mediu nada é inventar fato, e o texto sairia com uma precisão que não existe.
    /// </summary>
    public int? KmPorSemana => MediaDeKmEstimada || MediaDiariaKm <= 0
        ? null
        : (int)Math.Round(MediaDiariaKm * 7, MidpointRounding.AwayFromZero);

    /// <summary>Km para o texto: o projetado quando existe, senão o odômetro gravado.</summary>
    public int KmParaTexto => KmProjetado ?? Veiculo.CurrentMileage;

    /// <summary>
    /// Dá para mandar WhatsApp de marketing (DOMINIO §5.1, último parágrafo) — pela regra única de
    /// <see cref="ConsentimentoDeWhatsApp"/>, a mesma do despachante. Aqui a resposta vale para o
    /// INSTANTE DA GERAÇÃO: é o que vai para <c>RadarSuggestion.Sendable</c> (histórico) e o que
    /// decide se vale gastar IA no texto. Quem decide o envio pergunta de novo, na hora.
    /// </summary>
    public bool Enviavel => Cliente.PodeReceberWhatsApp(marketing: true);

    /// <summary>Existe registro do tipo DEPOIS da data (o serviço já foi coberto)?</summary>
    public bool CobertoDepois(Guid? tipoId, DateOnly depoisDe) =>
        tipoId is { } id && Registros.Any(r => r.TipoId == id && r.RealizadoEm >= depoisDe);

    /// <summary>Alguma OS entregue a partir da data (cobre "nenhuma OS no intervalo")?</summary>
    public bool OsEntregueDesde(DateOnly data) => OsEntregues.Any(o => o.EntregueEm >= data);

    /// <summary>Plano de um código de tipo (<see cref="MaintenanceTypeCodes"/>).</summary>
    public RadarPlanoDoVeiculo? Plano(string codigo) =>
        Planos.FirstOrDefault(p => string.Equals(p.Codigo, codigo, StringComparison.OrdinalIgnoreCase));

    /// <summary>Planos de vários códigos, na ordem em que foram pedidos.</summary>
    public IEnumerable<RadarPlanoDoVeiculo> PlanosDe(params string[] codigos) =>
        codigos.Select(Plano).Where(p => p is not null)!;
}

/// <summary>Um item do plano preventivo do veículo com o tipo já resolvido (DOMINIO §2.10).</summary>
/// <param name="PlanoId">Id do <c>MaintenancePlan</c> — origem do chip de evidência.</param>
/// <param name="TipoId">Tipo de manutenção.</param>
/// <param name="Codigo">Código estável do tipo (<c>OilChange</c>…).</param>
/// <param name="Nome">Nome em pt-BR ("Troca de óleo e filtro").</param>
/// <param name="Criticidade">Segurança / Motor / Conforto.</param>
/// <param name="Status">Status derivado pelo <c>MaintenancePlanCalculator</c> (RN-30).</param>
/// <param name="UltimaEm">Data da última execução conhecida.</param>
/// <param name="UltimoKm">Km da última execução conhecida.</param>
/// <param name="ProximoKm">Próximo vencimento em km.</param>
/// <param name="ProximoEm">Próximo vencimento em data.</param>
/// <param name="IntervaloKm">Intervalo efetivo em km.</param>
/// <param name="IntervaloMeses">Intervalo efetivo em meses.</param>
public sealed record RadarPlanoDoVeiculo(
    Guid PlanoId,
    Guid TipoId,
    string Codigo,
    string Nome,
    MaintenanceCriticality Criticidade,
    PlanStatus Status,
    DateOnly? UltimaEm,
    int? UltimoKm,
    int? ProximoKm,
    DateOnly? ProximoEm,
    int? IntervaloKm,
    int? IntervaloMeses)
{
    public bool Vencido => Status == PlanStatus.Overdue;
    public bool PertoDeVencer => Status == PlanStatus.DueSoon;
    public bool SemRegistro => Status == PlanStatus.NoRecord;

    /// <summary>"vencido por 400 km", "vencido há 18 dias", "sem registro" — o detalhe do chip.</summary>
    public string Situacao(DateOnly hoje, int? kmAtual)
    {
        if (SemRegistro) return "sem registro";

        if (ProximoKm is { } km && kmAtual is { } atual && atual > km)
            return $"vencido por {RadarFormato.Km(atual - km)}";

        if (ProximoEm is { } data && data < hoje)
        {
            var dias = hoje.DayNumber - data.DayNumber;
            return $"vencido há {dias} {(dias == 1 ? "dia" : "dias")}";
        }

        if (ProximoEm is { } proxima) return $"vence {RadarFormato.Prazo(proxima, hoje)}";
        if (ProximoKm is { } proximo) return $"vence em {RadarFormato.Km(proximo)}";
        return Status.ToString();
    }
}

/// <summary>
/// Um resultado de checklist que pede atenção (DOMINIO §5.2: pastilhas, pneu, bateria, item de
/// segurança). Guarda a OS e quem registrou porque é isso que o chip de evidência mostra:
/// "Checklist de freios — OS #1180, 20/11/2025, registrado por Ana".
/// </summary>
/// <param name="ResultadoId">Id do <c>ChecklistResult</c>.</param>
/// <param name="TipoId">Tipo de manutenção do item, quando o template o liga.</param>
/// <param name="CodigoDoTipo">Código do tipo (para casar com o sinal).</param>
/// <param name="Criticidade">Criticidade do tipo (<c>Safety</c> vira sinal crítico).</param>
/// <param name="Rotulo">Rótulo do item no checklist ("Pastilhas dianteiras").</param>
/// <param name="Estado">OK / Atenção / Trocar / Ausente.</param>
/// <param name="TwiOk">Indicador de desgaste do pneu (falso = no limite).</param>
/// <param name="OsId">OS em que foi registrado.</param>
/// <param name="OsNumero">Número da OS.</param>
/// <param name="Data">Dia do registro.</param>
/// <param name="RegistradoPor">Nome de quem registrou.</param>
public sealed record RadarChecklistDoVeiculo(
    Guid ResultadoId,
    Guid? TipoId,
    string? CodigoDoTipo,
    MaintenanceCriticality? Criticidade,
    string Rotulo,
    ChecklistState Estado,
    bool? TwiOk,
    Guid OsId,
    int OsNumero,
    DateOnly Data,
    string? RegistradoPor)
{
    public bool PedeTroca => Estado == ChecklistState.Replace || TwiOk == false;
    public bool PedeAtencao => Estado is ChecklistState.Attention or ChecklistState.Replace || TwiOk == false;

    /// <summary>"OS #1180, 20/11/2025, registrado por Ana".</summary>
    public string Evidencia() =>
        string.IsNullOrWhiteSpace(RegistradoPor)
            ? $"OS #{OsNumero}, {RadarFormato.Data(Data)}"
            : $"OS #{OsNumero}, {RadarFormato.Data(Data)}, registrado por {RegistradoPor}";
}

/// <summary>Item de orçamento que o cliente não aprovou (DOMINIO §5.2: recusa de segurança/recomendada).</summary>
/// <param name="ItemId">Id do <c>QuoteItem</c>.</param>
/// <param name="TipoId">Tipo de manutenção do item (para saber se foi coberto depois).</param>
/// <param name="Descricao">Descrição como foi orçada ("Pastilhas dianteiras").</param>
/// <param name="Urgencia">Segurança / Recomendado / Pode esperar.</param>
/// <param name="Situacao">Recusado / Adiado (e <c>Skipped</c> da execução vira <c>Deferred</c> aqui).</param>
/// <param name="OsId">OS do orçamento.</param>
/// <param name="OsNumero">Número da OS.</param>
/// <param name="Data">Data da decisão.</param>
/// <param name="ServicoId">Serviço do catálogo, para sugerir o mesmo item de novo.</param>
public sealed record RadarItemRecusado(
    Guid ItemId,
    Guid? TipoId,
    string Descricao,
    Urgency Urgencia,
    ApprovalStatus Situacao,
    Guid OsId,
    int OsNumero,
    DateOnly Data,
    Guid? ServicoId);

/// <summary>Garantia vigente do veículo (DOMINIO §5.2 <c>warranty_expiring</c>).</summary>
/// <param name="Id">Id da <c>ServiceWarranty</c>.</param>
/// <param name="Descricao">O que foi garantido.</param>
/// <param name="Fim">Data de fim.</param>
/// <param name="DiasParaVencer">Dias até o fim (negativo = vencida).</param>
public sealed record RadarGarantiaDoVeiculo(Guid Id, string Descricao, DateOnly? Fim, int DiasParaVencer);

/// <summary>Execução conhecida de um tipo de manutenção (de OS, declarada, importada ou do Radar).</summary>
public sealed record RadarRegistroDeManutencao(Guid TipoId, DateOnly RealizadoEm, int? Km);

/// <summary>OS entregue do veículo (confiança da pontuação e "nenhuma OS no intervalo").</summary>
public sealed record RadarOsEntregue(Guid Id, int Numero, DateOnly EntregueEm, int? Km);
