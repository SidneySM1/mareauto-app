namespace MareAuto.API.Endpoints.Mensagens;

// DTOs do módulo `mensagens` (API §15). Request em camelCase; enums como string.

// ── §15.1 Regras e modelos ──

/// <summary>Item do catálogo de <c>GET /api/mensagens/eventos</c>.</summary>
public sealed record EventoDto(
    string EventKey,
    string Rotulo,
    string Grupo,
    string Descricao,
    IReadOnlyList<string> Variaveis,
    RegraDto Regra,
    IReadOnlyList<TemplateDto> Templates);

public sealed record RegraDto(
    bool Enabled,
    IReadOnlyList<string> Canais,
    IReadOnlyList<string> Papeis,
    IReadOnlyList<string> PapeisFallback,
    string? GrupoJid,
    string Janela,
    string JanelaRotulo,
    // null = 1x por entidade (janela infinita)
    int? DedupeMin,
    int CoalesceMin,
    bool Marketing,
    string Severidade,
    string SeveridadeRotulo,
    bool Padrao);

public sealed record TemplateDto(
    Guid Id,
    string Canal,
    string CanalRotulo,
    string Audiencia,
    string AudienciaRotulo,
    string? Assunto,
    string Corpo,
    bool Padrao,
    IReadOnlyList<string> Avisos);

/// <summary><c>PUT /api/mensagens/eventos/{eventKey}/regra</c>. Campo ausente mantém o valor atual.</summary>
public sealed record SalvarRegraRequest(
    bool? Enabled,
    IReadOnlyList<string>? Canais,
    IReadOnlyList<string>? Papeis,
    IReadOnlyList<string>? PapeisFallback,
    string? GrupoJid,
    string? Janela,
    int? DedupeMin,
    bool? DedupeUmaVezPorEntidade,
    int? CoalesceMin,
    bool? Marketing,
    string? Severidade);

public sealed record SalvarTemplateRequest(string Corpo, string? Assunto);

public sealed record SalvarTemplateResponse(TemplateDto Template, IReadOnlyList<string> Avisos);

public sealed record PreviaRequest(string Corpo, string? EventKey);

public sealed record PreviaResponse(string Renderizado, IReadOnlyList<string> Avisos, bool Truncado);

public sealed record TesteRequest(string EventKey, string? Canal);

public sealed record VariavelDto(string Nome, string Grupo, string Descricao, string Exemplo, bool SoEmBloco);

// ── §15.2 Fila ──

public sealed record FilaItemDto(
    Guid Id,
    DateTime CriadaEm,
    DateTime AgendadaPara,
    string Destino,
    string EventKey,
    string EventRotulo,
    string Canal,
    string CanalRotulo,
    string Status,
    string StatusRotulo,
    string? MotivoSupressao,
    int Tentativas,
    string? UltimoErro,
    DateTime? EnviadaEm,
    string? ProviderMessageId,
    bool Marketing,
    EntidadeDto? Entidade);

public sealed record EntidadeDto(string Tipo, Guid Id, string Rotulo);

public sealed record FilaContadoresDto(int Pendentes, int AguardandoJanela, int Falhas24h, int Suprimidas24h);

public sealed record FilaResponse(
    IReadOnlyList<FilaItemDto> Items,
    int Total,
    int Page,
    int PageSize,
    FilaContadoresDto Contadores);

/// <summary>Detalhe da linha: inclui o corpo completo e o erro bruto (<c>GET /api/mensagens/fila/{id}</c>).</summary>
public sealed record FilaDetalheDto(FilaItemDto Resumo, string Corpo, string? MidiaUrl, string? ErroBruto, Guid? ClienteId);

public sealed record AvulsaRequest(Guid? ClienteId, string? Telefone, string Texto, Guid? OsId, string? MidiaUrl, string? MidiaTipo, string? MidiaNome);

public sealed record AvulsaResponse(Guid Id, string Status, DateTime AgendadaPara, string Destino);

public sealed record RedigirRequest(string Objetivo, Guid? OsId, string? Contexto, string? ClienteNome);

public sealed record RedigirResponse(string Mensagem, string Tom, bool Fallback);

// ── §15.3 Sino ──

public sealed record NotificacaoDto(
    Guid Id,
    string EventKey,
    string Titulo,
    string Corpo,
    string Severidade,
    string Link,
    string? EntidadeTipo,
    Guid? EntidadeId,
    DateTime CriadaEm,
    DateTime? LidaEm);

public sealed record TipoDeNotificacaoDto(string EventKey, string Rotulo, int Total);

public sealed record NotificacoesResponse(
    IReadOnlyList<NotificacaoDto> Items,
    int Total,
    int Page,
    int PageSize,
    int NaoLidas,
    IReadOnlyList<TipoDeNotificacaoDto> Tipos);

public sealed record ContadorResponse(int NaoLidas);
