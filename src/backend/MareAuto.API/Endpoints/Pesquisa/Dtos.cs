namespace MareAuto.API.Endpoints.Pesquisa;

// ───────────────────────── Internas (API §19) ─────────────────────────

/// <summary>Cliente na lista de respostas — só o necessário para identificar e ligar de volta.</summary>
public sealed record ClienteDaPesquisa(Guid Id, string Nome, string PrimeiroNome, string? Telefone, string? TelefoneMascarado);

public sealed record MecanicoDaPesquisa(Guid Id, string Nome);

/// <summary>Uma resposta (ou um convite ainda sem resposta) na tela de Satisfação (TELAS §3.23).</summary>
public sealed record PesquisaItem(
    Guid Id,
    Guid OsId,
    int OsNumero,
    short? Nota,
    // Faixa do NPS (Promoter/Passive/Detractor); nula enquanto não há resposta.
    string? Categoria,
    string? CategoriaRotulo,
    string? Comentario,
    DateTime? EnviadaEm,
    DateTime? RespondidaEm,
    ClienteDaPesquisa Cliente,
    string Veiculo,
    string? Placa,
    MecanicoDaPesquisa? Mecanico,
    bool RetornoNecessario,
    bool RetornoFeito,
    string? RetornoNotas,
    Guid? RetornoFeitoPorId,
    string? RetornoFeitoPorNome);

/// <summary>KPIs do período (API §19: "Respostas + <c>nps</c> do período").</summary>
public sealed record ResumoDasPesquisas(
    int Respostas,
    int Enviadas,
    decimal? TaxaDeResposta,
    decimal? Media,
    int? Nps,
    int Promotores,
    int Neutros,
    int Detratores,
    int RetornosPendentes);

/// <summary>NPS por mecânico (TELAS §3.23) — também alimenta o filtro, sem depender do módulo equipe.</summary>
public sealed record MecanicoComNps(Guid Id, string Nome, int Respostas, decimal? Media, int? Nps);

public sealed record PesquisasResposta(
    IReadOnlyList<PesquisaItem> Items,
    int Total,
    int Page,
    int PageSize,
    ResumoDasPesquisas Resumo,
    IReadOnlyList<MecanicoComNps> Mecanicos);

/// <summary>
/// <c>POST /api/pesquisas/{id}/retorno</c> — <c>{nota, feitoPor}</c> de API §19. <c>nota</c> é a
/// ANOTAÇÃO do retorno (o que foi combinado com o cliente), não a nota do NPS; <c>notas</c> é aceito
/// como sinônimo para quem escrever o campo no plural.
/// </summary>
public sealed record RegistrarRetornoRequest(string? Nota, string? Notas, Guid? FeitoPor)
{
    public string? Texto => string.IsNullOrWhiteSpace(Nota) ? Notas : Nota;
}

public sealed record RetornoRegistrado(Guid Id, bool RetornoFeito, string? RetornoNotas, Guid? RetornoFeitoPorId);

// ───────────────────────── Pública (API §19) ─────────────────────────

public sealed record OficinaDaPesquisa(string Nome, string? LogoUrl, string? Telefone);

/// <summary>
/// <c>GET /api/public/pesquisa/{token}</c>. Sem dado sensível: nome da oficina, veículo, a pergunta
/// e se já foi respondida. Token ruim responde o mesmo <c>404 link_invalido</c> de sempre.
/// </summary>
public sealed record PesquisaPublica(
    OficinaDaPesquisa Oficina,
    string Veiculo,
    string? Placa,
    int? OsNumero,
    bool Respondida,
    string PerguntaTexto,
    short? Nota,
    string? Comentario,
    DateTime? RespondidaEm,
    string? LinkAvaliacao);

public sealed record ResponderPesquisaRequest(short? Nota, string? Comentario);

/// <summary>Resposta gravada: texto de agradecimento e, para nota ≥ 9, o link de avaliação pública.</summary>
public sealed record PesquisaRespondida(string Obrigado, string? LinkAvaliacao, short Nota);
