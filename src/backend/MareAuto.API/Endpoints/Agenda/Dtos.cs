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
    uint? RowVersion,
    // Veio do link público (AGE-06). Com `status = Scheduled`, é PEDIDO esperando a recepção.
    bool PedidoPublico = false,
    // O veículo nas palavras de quem agendou ("Carro · Honda Civic 2008 · ABC-1D23"), quando não há
    // veículo cadastrado. Sem isto o card do pedido do link diria só "Sem veículo cadastrado".
    string? VeiculoInformado = null,
    // NIVEIS §1.4 — peso do nível do cliente que colocou este card na frente dos outros da MESMA
    // faixa de horário. 0 = não disputou faixa com ninguém, ou o nível não concede prioridade. A tela
    // mostra o selo só acima de 0: card reordenado sem explicação parece agenda bagunçada.
    int PrioridadeNivel = 0);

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

// ───────────────── Link público de agendamento (AGE-06) ─────────────────

/// <summary>Par <c>{id, rotulo}</c> para os Select da tela (tipo de veículo, papel).</summary>
public sealed record OpcaoRotulada(string Id, string Rotulo);

/// <summary><c>PUT /api/agenda/link-publico</c>. Campo ausente não muda.</summary>
public sealed record LinkPublicoRequest(
    bool? Ligado = null,
    List<Guid>? ServicoIds = null,
    List<string>? CategoriasDeVeiculo = null,
    int? AntecedenciaMinimaHoras = null,
    int? JanelaMaximaDias = null,
    int? MinutosPorEncaixe = null,
    int? PorFaixaDeHorario = null,
    bool? ConfirmacaoAutomatica = null,
    bool? AvisarGrupo = null,
    string? AvisarNumero = null,
    bool LimparAvisarNumero = false,
    List<string>? AvisarPapeis = null,
    bool? ExigirPlaca = null,
    int? MaximoEmAbertoPorTelefone = null,
    int? MaximoPorIpPorDia = null,
    string? Recado = null);

public sealed record ServicoDoCatalogoParaLink(Guid Id, string Nome, string Categoria, int Minutos);

/// <summary>
/// O que a tela precisa para explicar as escolhas: catálogo, tipos, papéis COM GENTE ATIVA, quantas
/// baias existem e se o grupo do WhatsApp já está configurado em Integrações.
/// </summary>
public sealed record ApoioDoLinkPublico(
    List<ServicoDoCatalogoParaLink> Servicos,
    List<OpcaoRotulada> TiposDeVeiculo,
    List<OpcaoRotulada> Papeis,
    int BaiasAtivas,
    bool GrupoConfigurado,
    /// <summary>
    /// Quantas unidades ATIVAS a oficina tem, quando o módulo `filiais` está ligado. Maior que 1
    /// significa que o link serve só a unidade PRINCIPAL — a configuração é uma por oficina e a
    /// disponibilidade sai da filial padrão. A tela avisa; sem isso a oficina divulgaria um link
    /// que manda todo mundo para a unidade errada sem nenhuma pista do motivo.
    /// </summary>
    int UnidadesAtivas,
    int MaximoPorFaixa);

/// <summary><c>GET/PUT /api/agenda/link-publico</c>.</summary>
public sealed record LinkPublicoResponse(
    bool Ligado,
    // A URL pronta para colar no Instagram.
    string Link,
    int VersaoDoLink,
    List<Guid> ServicoIds,
    List<string> CategoriasDeVeiculo,
    int AntecedenciaMinimaHoras,
    int JanelaMaximaDias,
    int MinutosPorEncaixe,
    int PorFaixaDeHorario,
    bool ConfirmacaoAutomatica,
    bool AvisarGrupo,
    string? AvisarNumero,
    string? AvisarNumeroFormatado,
    List<string> AvisarPapeis,
    bool ExigirPlaca,
    int MaximoEmAbertoPorTelefone,
    int MaximoPorIpPorDia,
    string? Recado,
    // Tem o mínimo para ligar (serviço, tipo de veículo e destino de aviso).
    bool PodeLigar,
    ApoioDoLinkPublico Apoio);

// ── Página pública /p/agendar/{token} ──

public sealed record HorarioPublico(
    int DiaSemana, string DiaSemanaRotulo, string? Abre, string? Fecha, string? AlmocoInicio, string? AlmocoFim, bool Fechado);

/// <summary>A oficina como o cliente a vê: onde, quando e como falar. Nada de dado interno.</summary>
public sealed record OficinaPublica(
    string Nome,
    string? LogoUrl,
    // E.164 sem "+", para montar o wa.me.
    string? Telefone,
    string? TelefoneFormatado,
    string Endereco,
    // Fuso IANA da oficina: toda hora desta resposta é hora DELA.
    string Fuso,
    List<HorarioPublico> Horarios);

public sealed record ServicoPublico(Guid Id, string Nome, int Minutos, string Categoria);

/// <summary>Um dia do link com as faixas LIVRES. Sem contagem, sem nome, sem "quase cheio".</summary>
public sealed record DiaPublico(string Data, string DiaSemanaRotulo, bool Fechado, List<string> Horarios);

public sealed record AgendarPublicoResponse(
    OficinaPublica Oficina,
    string? Recado,
    List<ServicoPublico> Servicos,
    List<OpcaoRotulada> TiposDeVeiculo,
    // Duração do encaixe para os serviços pedidos na query.
    int Minutos,
    int AntecedenciaMinimaHoras,
    int JanelaMaximaDias,
    bool ExigirPlaca,
    bool ConfirmacaoAutomatica,
    int MaximoDeServicos,
    List<DiaPublico> Dias);

/// <summary>
/// <c>POST /api/public/agendar/{token}</c>. <c>Site</c> é o campo-armadilha: invisível na tela,
/// preenchido só por robô — pedido com ele preenchido responde sucesso e não grava nada.
/// </summary>
public sealed record AgendarPublicoRequest(
    List<Guid>? ServicoIds,
    string? CategoriaDeVeiculo,
    string? Nome,
    string? Telefone,
    string? Data,
    string? Inicio,
    string? Placa = null,
    string? VeiculoDescricao = null,
    string? Observacao = null,
    string? Site = null);

/// <summary>
/// Resposta do pedido. SEM id do agendamento de propósito: quem abriu o link não precisa de um id
/// interno, e o protocolo curto já serve para citar o pedido no WhatsApp.
/// </summary>
public sealed record AgendarPublicoResultado(
    bool Ok,
    string Status,
    string StatusRotulo,
    string Data,
    string Inicio,
    string Protocolo,
    string Mensagem,
    OficinaPublica Oficina);
