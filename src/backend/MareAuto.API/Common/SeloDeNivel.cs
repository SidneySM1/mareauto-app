using MareAuto.Infrastructure.Services.Niveis;

namespace MareAuto.API.Common;

/// <summary>
/// O degrau dentro do selo embutido (API §25: <c>{degrau:{nome,cor,ordem}, vip:bool}</c>).
///
/// Sem <c>id</c> de propósito: o selo é LEITURA. Quem quiser mexer no degrau de um cliente vai por
/// <c>POST /api/niveis/clientes/{id}/degrau</c>, que é do módulo <c>niveis</c> — mandar o id aqui
/// convidaria a lista de OS a virar uma tela de edição de nível.
/// </summary>
public sealed record DegrauDoSeloResponse(string Nome, string? Cor, int Ordem);

/// <summary>
/// O selo do cliente como os OUTROS módulos o entregam EMBUTIDO no próprio DTO (API §25:
/// "o selo NÃO se busca por aqui em lista"). Card do cliente, cabeçalho e lista da OS, cartão do
/// Radar e resultado da busca global levam este objeto — uma chamada por linha de lista seria N+1 no
/// celular da recepção.
///
/// <b>Degrau e Cliente+ são coisas DIFERENTES</b> (NIVEIS §2.5): degrau é histórico (quantas ordens,
/// quanto gastou, quanto tempo de casa) e Cliente+ é relação (o amigo do dono, a frota). Convivem no
/// mesmo cliente, por isso são dois campos e não uma escada só — e o selo de Cliente+ é visualmente
/// distinto na tela, com nome e cor próprios da oficina.
///
/// <b>Nunca em página pública</b> (NIVEIS §1.5): nenhuma rota de <c>/api/public/</c> devolve este
/// objeto. Nível é leitura interna.
/// </summary>
/// <param name="Degrau">Degrau efetivo (o fixado na mão enquanto vale, senão o calculado); nulo antes do primeiro cálculo.</param>
/// <param name="Vip">A marca Cliente+ está valendo neste cliente.</param>
/// <param name="VipNome">Como a oficina chamou a marca ("Cliente+", "Parceiro"); nulo sem marca.</param>
/// <param name="VipCor">Cor da marca; nula sem marca.</param>
public sealed record SeloDoClienteResponse(DegrauDoSeloResponse? Degrau, bool Vip, string? VipNome, string? VipCor);

/// <summary>
/// Ponte entre a porta <see cref="ITierReader"/> e o selo embutido no DTO de cada módulo. Mora em
/// <c>Common</c> porque é CROSS-MODULE por contrato: API §25 manda o mesmo objeto em quatro módulos
/// (<c>clientes</c>, <c>os</c>, <c>radar</c>, <c>busca</c>), e uma cópia por módulo seria quatro
/// verdades para a mesma forma — foi assim que o front acabou com dois tipos de telefone.
///
/// <b>Com o módulo desligado tudo degrada em silêncio</b>: a porta devolve dicionário vazio, o
/// mapeamento devolve <c>null</c> e o selo simplesmente não existe no JSON. Nenhum módulo consumidor
/// pergunta pela flag.
/// </summary>
public static class SelosDeNivel
{
    /// <summary>
    /// Selo da porta → selo do DTO. <c>null</c> quando não há NADA a mostrar (sem degrau e sem
    /// marca): assim a lista não carrega um objeto vazio por linha e o front não precisa de
    /// <c>{selo &amp;&amp; ...}</c> — o componente já devolve nada sozinho.
    /// </summary>
    public static SeloDoClienteResponse? De(SeloDoCliente? selo)
    {
        if (selo is null) return null;
        if (selo.Degrau is null && !selo.Vip) return null;

        return new SeloDoClienteResponse(
            selo.Degrau is { } d ? new DegrauDoSeloResponse(d.Nome, d.Cor, d.Ordem) : null,
            selo.Vip,
            selo.Vip ? selo.VipNome : null,
            selo.Vip ? selo.VipCor : null);
    }

    /// <summary>Selo de UM cliente (ficha, cabeçalho da OS, detalhe do cartão).</summary>
    public static async Task<SeloDoClienteResponse?> UmAsync(ITierReader leitor, Guid tenantId, Guid? clienteId,
        CancellationToken ct) =>
        clienteId is { } id ? De(await leitor.SeloAsync(tenantId, id, ct)) : null;

    /// <summary>
    /// Selos de uma LISTA, em UMA consulta (<see cref="ITierReader.SelosAsync"/>). Cliente sem selo
    /// não entra no dicionário: ausência é "sem selo", nunca erro. É este método que toda lista,
    /// kanban, fila e busca usa — um <c>SeloAsync</c> por linha é o N+1 que API §25 proíbe.
    /// </summary>
    public static async Task<IReadOnlyDictionary<Guid, SeloDoClienteResponse>> LoteAsync(ITierReader leitor,
        Guid tenantId, IReadOnlyCollection<Guid> clienteIds, CancellationToken ct)
    {
        if (clienteIds.Count == 0) return Vazio;

        var crus = await leitor.SelosAsync(tenantId, clienteIds, ct);
        if (crus.Count == 0) return Vazio;

        var saida = new Dictionary<Guid, SeloDoClienteResponse>(crus.Count);
        foreach (var (clienteId, selo) in crus)
            if (De(selo) is { } pronto)
                saida[clienteId] = pronto;

        return saida;
    }

    /// <summary>Atalho de leitura num dicionário de lote: id nulo ou ausente devolve <c>null</c>.</summary>
    public static SeloDoClienteResponse? Do(this IReadOnlyDictionary<Guid, SeloDoClienteResponse> selos,
        Guid? clienteId) =>
        clienteId is { } id ? selos.GetValueOrDefault(id) : null;

    public static readonly IReadOnlyDictionary<Guid, SeloDoClienteResponse> Vazio =
        new Dictionary<Guid, SeloDoClienteResponse>();
}
