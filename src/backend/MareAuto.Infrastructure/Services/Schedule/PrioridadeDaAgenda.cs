using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Niveis;

namespace MareAuto.Infrastructure.Services.Schedule;

/// <summary>
/// A PRIORIDADE DO NÍVEL DO CLIENTE dentro da agenda (NIVEIS §1.4: "encaixe e lista de espera
/// ordenam pelo nível antes da ordem de chegada").
///
/// <para>
/// <b>Não há fila nova aqui.</b> A agenda já tem uma lista por dia e ela continua cronológica — um
/// agendamento de 14:00 nunca passa na frente de um de 08:00, porque isso não seria prioridade, seria
/// agenda errada. O que o nível decide é o EMPATE: dois carros na mesma faixa de horário (o encaixe
/// disputado, e os pedidos do link público, que a oficina pode configurar com N vagas na mesma faixa)
/// deixam de sair na ordem de chegada e saem pela prioridade do nível, com a ordem de chegada como
/// segundo critério.
/// </para>
///
/// <para>
/// <b>Por que só os empates são consultados.</b> <see cref="ITierReader"/> tem sobrecarga de LISTA
/// para o selo (<c>SelosAsync</c>) mas não para os benefícios: <c>BeneficiosAsync</c> é por cliente.
/// A agenda devolve até 42 dias de uma vez, então resolver o benefício de todo cliente do período
/// seria N+1 na tela principal da recepção — e seria N+1 à toa, porque fora do empate a prioridade
/// não muda uma linha da ordem. Falta uma sobrecarga <c>BeneficiosAsync(tenantId, clienteIds, ct)</c>
/// na porta; está no relatório de entrega, e a porta é de outro dono.
/// </para>
///
/// <para>
/// Com o módulo desligado (o padrão), <see cref="ITierReader.LigadoAsync"/> responde <c>false</c>, o
/// dicionário sai vazio e <see cref="Ordenar"/> cai em "horário, depois ordem de chegada" — que é a
/// ordem de hoje.
/// </para>
/// </summary>
public sealed class PrioridadeDaAgenda
{
    private readonly ITierReader _niveis;

    public PrioridadeDaAgenda(ITierReader? niveis = null) => _niveis = niveis ?? new TierReaderNeutro();

    /// <summary>
    /// Prioridade por cliente, apenas para os clientes que DISPUTAM faixa com outro. Dicionário vazio
    /// = nada a reordenar.
    /// </summary>
    public async Task<IReadOnlyDictionary<Guid, int>> PorClienteAsync(
        Guid tenantId, IReadOnlyCollection<Appointment> agendamentos, CancellationToken ct)
    {
        var vazio = new Dictionary<Guid, int>();
        if (agendamentos.Count < 2) return vazio;

        var emDisputa = ClientesEmDisputa(agendamentos);
        if (emDisputa.Count == 0) return vazio;

        // `LigadoAsync` NÃO é conferência de flag de negócio: é a própria porta dizendo que não há
        // nada para ler. Sem ela, a oficina sem níveis (o padrão) pagaria uma consulta por cliente
        // em disputa para receber zero.
        if (!await _niveis.LigadoAsync(tenantId, ct)) return vazio;

        var saida = new Dictionary<Guid, int>(emDisputa.Count);
        foreach (var clienteId in emDisputa)
        {
            var beneficios = await _niveis.BeneficiosAsync(tenantId, clienteId, ct);
            if (beneficios.PrioridadeAgenda > 0) saida[clienteId] = beneficios.PrioridadeAgenda;
        }
        return saida;
    }

    /// <summary>
    /// Clientes que aparecem em uma faixa (data + hora de início) com mais de um agendamento. Um
    /// agendamento sozinho na faixa não disputa nada com ninguém.
    /// </summary>
    public static IReadOnlyCollection<Guid> ClientesEmDisputa(IReadOnlyCollection<Appointment> agendamentos)
    {
        var ids = new HashSet<Guid>();
        foreach (var faixa in agendamentos.GroupBy(a => (a.Date, a.StartTime)))
        {
            if (faixa.Count() < 2) continue;
            foreach (var a in faixa)
                if (a.CustomerId is { } id) ids.Add(id);
        }
        return ids;
    }

    /// <summary>
    /// Ordena uma lista de agendamentos: HORÁRIO, depois PRIORIDADE DO NÍVEL (maior primeiro),
    /// depois ORDEM DE CHEGADA (<c>CreatedAt</c>) e o id como desempate estável.
    ///
    /// <para>
    /// Com o dicionário vazio a ordem é "horário, chegada, id" — determinística, e é o que a tela já
    /// mostrava (o <c>OrderBy(Date).ThenBy(StartTime)</c> da consulta deixava o empate por conta do
    /// banco, ou seja, pela ordem de inserção).
    /// </para>
    /// </summary>
    public static IReadOnlyList<Appointment> Ordenar(
        IEnumerable<Appointment> agendamentos, IReadOnlyDictionary<Guid, int> prioridades) =>
        agendamentos
            .OrderBy(a => a.StartTime)
            .ThenByDescending(a => Prioridade(a, prioridades))
            .ThenBy(a => a.CreatedAt)
            .ThenBy(a => a.Id)
            .ToList();

    /// <summary>Prioridade do cliente do agendamento; 0 sem cliente, sem nível ou sem benefício.</summary>
    public static int Prioridade(Appointment a, IReadOnlyDictionary<Guid, int> prioridades) =>
        a.CustomerId is { } id && prioridades.TryGetValue(id, out var peso) ? peso : 0;
}
