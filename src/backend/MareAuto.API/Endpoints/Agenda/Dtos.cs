namespace MareAuto.API.Endpoints.Agenda;

// Corpos e respostas da agenda (API §10). Request em camelCase (padrão do System.Text.Json);
// datas "2026-12-08" e horas "08:00" como strings, porque é o que o front manda e o que a recepção lê.

// ───────────────────────── Requests ─────────────────────────

/// <summary><c>POST /api/agenda</c>.</summary>
public sealed record NovoAgendamentoRequest(
    string? Data,
    string? Inicio,
    int? Minutos,
    Guid? OsId = null,
    Guid? ClienteId = null,
    Guid? VeiculoId = null,
    string? ContatoNome = null,
    string? ContatoTelefone = null,
    List<Guid>? ServicoIds = null,
    Guid? BaiaId = null,
    Guid? MecanicoId = null,
    Guid? FilialId = null,
    string? Motivo = null,
    string? Origem = null,
    string? Observacao = null,
    bool EnviarConfirmacao = true,
    bool Forcar = false);

/// <summary><c>PUT /api/agenda/{id}</c> — reagendar/editar. Campo ausente não muda.</summary>
public sealed record EditarAgendamentoRequest(
    string? Data = null,
    string? Inicio = null,
    int? Minutos = null,
    Guid? BaiaId = null,
    bool LimparBaia = false,
    Guid? MecanicoId = null,
    bool LimparMecanico = false,
    List<Guid>? ServicoIds = null,
    string? Motivo = null,
    string? Observacao = null,
    uint? RowVersion = null,
    bool Forcar = false);

/// <summary><c>POST /api/agenda/{id}/cancelar</c>.</summary>
public sealed record CancelarAgendamentoRequest(string? Motivo = null);

/// <summary><c>POST</c>/<c>PUT /api/agenda/bloqueios</c>.</summary>
public sealed record BloqueioRequest(
    Guid? BaiaId,
    Guid? MecanicoId,
    string? Inicio,
    string? Fim,
    string? Motivo,
    string? Rrule = null,
    Guid? FilialId = null);

// ───────────────────────── Respostas ─────────────────────────

/// <summary>Pessoa/veículo/recurso resumidos no card do agendamento.</summary>
public sealed record ClienteDoAgendamento(Guid? Id, string Nome, string? Telefone, string? TelefoneMascarado, bool TemWhatsApp, bool Cadastrado);

public sealed record VeiculoDoAgendamento(Guid Id, string? Placa, string? PlacaFormatada, string FormatoPlaca, string Marca, string Familia, int? AnoModelo, string? ImagemUrl, string? LogoUrl);

public sealed record RecursoResumo(Guid Id, string Nome, string? Cor = null, string? Tipo = null, string? TipoRotulo = null);

/// <summary>Um card da agenda (API §10: <c>dias[].agendamentos[]</c>).</summary>
public sealed record AgendamentoResponse(
    Guid Id,
    string Data,
    string Inicio,
    string Fim,
    int Minutos,
    string Status,
    string StatusRotulo,
    ClienteDoAgendamento Cliente,
    VeiculoDoAgendamento? Veiculo,
    List<RecursoResumo> Servicos,
    RecursoResumo? Mecanico,
    RecursoResumo? Baia,
    Guid? OsId,
    int? OsNumero,
    string? OsStatus,
    bool PodeDarEntrada,
    string Motivo,
    string Origem,
    string OrigemRotulo,
    string? Observacao,
    string? ConfirmadoEm,
    string? ChegouEm,
    string? MotivoCancelamento,
    uint? RowVersion);

/// <summary>Horário de funcionamento de um dia (<c>dias[].horario</c>).</summary>
public sealed record HorarioDoDiaResponse(int DiaSemana, string DiaSemanaRotulo, string? Abre, string? Fecha, string? AlmocoInicio, string? AlmocoFim, bool Fechado);

/// <summary>Bloqueio já expandido para o dia (<c>dias[].bloqueios[]</c>).</summary>
public sealed record BloqueioResponse(
    Guid Id, string Data, string Inicio, string Fim, string Motivo,
    Guid? BaiaId, string? BaiaNome, Guid? MecanicoId, string? MecanicoNome,
    bool OficinaToda, bool Recorrente, string? Rrule);

public sealed record DiaDaAgendaResponse(
    string Data,
    int DiaSemana,
    HorarioDoDiaResponse Horario,
    List<BloqueioResponse> Bloqueios,
    List<AgendamentoResponse> Agendamentos);

/// <summary><c>GET /api/agenda</c>: os dias pedidos mais os recursos para as colunas da tela.</summary>
public sealed record AgendaResponse(
    string De,
    string Ate,
    string Fuso,
    List<DiaDaAgendaResponse> Dias,
    List<RecursoResumo> Baias,
    List<RecursoResumo> Mecanicos);

/// <summary><c>GET /api/agenda/disponibilidade</c>.</summary>
public sealed record SlotResponse(string Inicio, string Fim, bool Livre, string? Motivo);

public sealed record DisponibilidadeResponse(string Data, int Minutos, HorarioDoDiaResponse Horario, List<SlotResponse> Slots);

/// <summary>
/// <c>GET /api/agenda/opcoes</c> — baias, mecânicos, serviços com duração e os 7 horários. Rota EXTRA
/// (não está em API §10): a tela precisa das colunas e dos chips de serviço num pedido só, e buscar
/// isso em três módulos diferentes deixaria o slideout dependente deles.
/// </summary>
public sealed record ServicoDaAgenda(Guid Id, string Nome, int Minutos, string Categoria);

public sealed record OpcoesDaAgendaResponse(
    List<RecursoResumo> Baias,
    List<RecursoResumo> Mecanicos,
    List<ServicoDaAgenda> Servicos,
    List<HorarioDoDiaResponse> Horarios,
    int PassoMinutos,
    int DuracaoPadraoMinutos,
    bool PodeSobreReservar,
    bool PodeEditar,
    bool PodeDarEntrada,
    bool OsDisponivel,
    string Fuso);

/// <summary>Resposta das ações: o agendamento, os avisos de conflito e o que fazer em seguida.</summary>
public sealed record AcaoDaAgendaResponse(
    AgendamentoResponse Agendamento,
    List<string> Avisos,
    Guid? OsId = null,
    int? OsNumero = null,
    string? WizardUrl = null);
