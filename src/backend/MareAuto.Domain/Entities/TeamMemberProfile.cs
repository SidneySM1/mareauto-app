using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// O nível de UMA pessoa da equipe, 1:1 com <c>AppUser</c> (NIVEIS §3.1). É entidade própria, e não
/// colunas novas em <c>AppUser</c>, porque <c>AppUser</c> é da fundação e o módulo <c>niveis</c> não
/// edita entidade de outro dono.
///
/// <para>
/// As métricas ficam CONGELADAS aqui no último cálculo, e não são recalculadas a cada abertura de
/// tela: a janela é de 90 dias e a conta passa por <c>work_logs</c>, <c>checklist_results</c>,
/// garantias e pesquisas de todas as ordens da pessoa. Ler isso na hora, para cada linha da lista da
/// equipe, seria uma varredura por pessoa no celular do gerente.
/// </para>
///
/// <para>
/// <b>Queda de nível não acontece sozinha</b> (NIVEIS §3.4). Quando o cálculo conclui que a pessoa
/// caiu, ele NÃO mexe em <see cref="TeamLevelId"/>: escreve a sugestão em
/// <see cref="SuggestedLevelId"/> / <see cref="SuggestedReason"/> / <see cref="SuggestedAt"/>, que é
/// o que <c>GET /api/niveis/equipe/pendentes</c> mostra, e espera o gerente confirmar em
/// <c>POST /api/niveis/equipe/{userId}/nivel</c>. Subida é automática. Uma sugestão por pessoa, então
/// o cálculo rodar duas vezes no mesmo dia não empilha pendência.
/// </para>
/// </summary>
public class TeamMemberProfile : TenantEntity
{
    /// <summary><c>app_users.id</c> — Guid solto, sem navegação (<c>AppUser</c> é de outro módulo). Único por oficina.</summary>
    public Guid UserId { get; set; }

    /// <summary>Degrau atual; nulo até o primeiro cálculo (a tela mostra "sem nível ainda").</summary>
    public Guid? TeamLevelId { get; set; }

    /// <summary>Pontuação 0–100 do último cálculo: a média das métricas pelos pesos de <c>MetricasDaEquipe</c>.</summary>
    public int Points { get; set; }

    /// <summary>Desde quando está neste degrau (muda só quando o degrau muda).</summary>
    public DateTime? LevelSince { get; set; }

    /// <summary>Observação do gerente sobre a pessoa (NIVEIS §3.1, <c>Notes</c>). Nunca sai para o cliente.</summary>
    public string? Notes { get; set; }

    // ───────────────── Métricas congeladas (NIVEIS §3.2, janela de 90 dias) ─────────────────

    /// <summary>Ordens entregues em que foi o mecânico responsável.</summary>
    public int CompletedOrders { get; set; }

    /// <summary>
    /// Tempo apontado sobre o tempo do catálogo, em percentual (<c>100</c> = exatamente o padrão).
    /// <b>É faixa saudável, não corrida</b> (NIVEIS §3.2): 60% não é melhor que 100%, é serviço
    /// apressado. Nulo quando não houve item com tempo de catálogo E apontamento para comparar.
    /// </summary>
    public decimal? TimeAdherencePercent { get; set; }

    /// <summary>Percentual das ordens dela que voltaram em garantia. Indicador invertido. Nulo sem ordem na janela.</summary>
    public decimal? WarrantyReturnPercent { get; set; }

    /// <summary>Percentual das ordens dela com o checklist inteiro respondido. Nulo quando nenhuma tinha checklist.</summary>
    public decimal? ChecklistCompletePercent { get; set; }

    /// <summary>Média das notas da pesquisa de satisfação (0–10). Nulo sem resposta — silêncio do cliente não é nota baixa.</summary>
    public decimal? NpsAverage { get; set; }

    /// <summary>Quantas pesquisas foram respondidas (o tamanho da amostra por trás de <see cref="NpsAverage"/>).</summary>
    public int NpsAnswers { get; set; }

    /// <summary>
    /// Percentual das ordens com prazo prometido que saíram no prazo, <b>descontando</b> o tempo em
    /// "aguardando peças" (NIVEIS §3.2: peça que atrasou não é culpa de quem está com a chave na mão).
    /// Nulo quando nenhuma ordem tinha prazo.
    /// </summary>
    public decimal? OnTimePercent { get; set; }

    /// <summary>
    /// A CONTA ABERTA do último cálculo, jsonb: os contadores crus de cada métrica (minutos
    /// apontados, minutos de catálogo, quantas no prazo, quanto tempo esperou peça…). Existe porque
    /// NIVEIS §3.4 exige que cada um veja "a conta aberta de como o número saiu" — e o percentual
    /// sozinho não explica nada.
    /// </summary>
    public string? MetricsJson { get; set; }

    public DateTime? CalculatedAt { get; set; }

    // ───────────────── Queda sugerida, esperando confirmação humana ─────────────────

    /// <summary>Degrau que o cálculo sugeriu (sempre ABAIXO do atual); nulo = nada pendente.</summary>
    public Guid? SuggestedLevelId { get; set; }

    /// <summary>Motivo em português da sugestão ("deixou de cumprir: retorno em garantia ≤ 3").</summary>
    public string? SuggestedReason { get; set; }

    public DateTime? SuggestedAt { get; set; }

    /// <summary>Há queda sugerida esperando o gerente.</summary>
    public bool TemQuedaPendente => SuggestedLevelId is not null;

    /// <summary>Limpa a sugestão pendente (o gerente confirmou, ou a pessoa voltou a cumprir).</summary>
    public void LimparSugestao()
    {
        SuggestedLevelId = null;
        SuggestedReason = null;
        SuggestedAt = null;
    }
}
