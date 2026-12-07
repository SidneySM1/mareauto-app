using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Schedule;

/// <summary>Um serviço oferecido na página pública (sem preço: a página não cotiza, só marca horário).</summary>
public sealed record ServicoDoLinkPublico(Guid Id, string Nome, int Minutos, string Categoria);

/// <summary>Um dia da página pública com as faixas LIVRES. Nunca vai contagem nem quem ocupou o resto.</summary>
public sealed record DiaDoLinkPublico(DateOnly Data, bool Fechado, IReadOnlyList<TimeOnly> Horarios);

/// <summary>Pedido vindo do formulário público (<c>POST /api/public/agendar/{token}</c>).</summary>
public sealed record PedidoDoLinkPublico(
    IReadOnlyList<Guid> ServicoIds,
    string? CategoriaDeVeiculo,
    string? Nome,
    string? Telefone,
    DateOnly? Data,
    TimeOnly? Inicio,
    string? Placa = null,
    string? VeiculoDescricao = null,
    string? Observacao = null,
    string? Ip = null,
    string? Armadilha = null);

/// <summary>Resultado do pedido: o agendamento criado, ou o erro já em português com o código da API.</summary>
public sealed class ResultadoDoPedidoPublico
{
    public Appointment? Agendamento { get; init; }

    /// <summary>Protocolo curto que a página mostra ao cliente (nunca o Guid — ver <see cref="PublicBookingService"/>).</summary>
    public string? Protocolo { get; init; }

    public string? Erro { get; init; }
    public string? Codigo { get; init; }
    public int Status { get; init; } = 200;
    public Dictionary<string, string> Campos { get; init; } = [];

    public bool Ok => Erro is null;

    public static ResultadoDoPedidoPublico Validacao(Dictionary<string, string> campos) =>
        new() { Erro = "Confira os campos destacados.", Codigo = "validacao", Status = 400, Campos = campos };

    public static ResultadoDoPedidoPublico Falha(string erro, string codigo, int status) =>
        new() { Erro = erro, Codigo = codigo, Status = status };
}

/// <summary>Códigos de erro do link público (API §24).</summary>
public static class CodigosDoLinkPublico
{
    public const string LinkInvalido = "link_invalido";
    public const string AgendamentoDesligado = "agendamento_desligado";
    public const string HorarioOcupado = "horario_ocupado";
    public const string MuitosPedidos = "muitos_pedidos";
}

/// <summary>
/// O link público de agendamento (AGE-06): o que a página anônima mostra e o que ela aceita.
///
/// Três coisas definem este serviço:
/// <list type="number">
/// <item><b>Reaproveitamento.</b> Horário de funcionamento, bloqueios e fuso vêm do
///   <see cref="IAvailabilityService"/> — o mesmo que a agenda interna usa. O que é próprio daqui é a
///   CAPACIDADE por faixa (<c>SlotCapacity</c>), que a agenda interna não tem: lá uma baia ocupada é
///   conflito, aqui a faixa aceita N encaixes.</item>
/// <item><b>Hostilidade.</b> A rota é anônima. Nada do que o navegador manda é confiado: a
///   disponibilidade é RECALCULADA no servidor, o serviço e o tipo de veículo são conferidos contra a
///   lista permitida, e há teto por telefone e por IP. A resposta nunca diz quantos agendamentos
///   existem nem de quem são.</item>
/// <item><b>Um conceito só.</b> O pedido É um <see cref="Appointment"/> com <c>Source = Portal</c>.
///   Não existe tabela de "pedido": confirmar é o mesmo botão da agenda interna.</item>
/// </list>
/// </summary>
public interface IPublicBookingService
{
    /// <summary>Serviços que o link oferece, na ordem em que a página mostra.</summary>
    Task<IReadOnlyList<ServicoDoLinkPublico>> ServicosAsync(PublicBookingSettings config, CancellationToken ct);

    /// <summary>Duração do encaixe para os serviços escolhidos (soma arredondada para a grade de 30 min).</summary>
    Task<int> MinutosAsync(PublicBookingSettings config, IReadOnlyCollection<Guid>? servicoIds, CancellationToken ct);

    /// <summary>Dias da janela com as faixas LIVRES, já no fuso da oficina.</summary>
    Task<IReadOnlyList<DiaDoLinkPublico>> DiasAsync(PublicBookingSettings config, int minutos, CancellationToken ct);

    /// <summary>Recebe o pedido. Nada é salvo aqui: quem chama confirma com <c>IUnitOfWork.CommitAsync</c>.</summary>
    Task<ResultadoDoPedidoPublico> SolicitarAsync(
        PublicBookingSettings config, PedidoDoLinkPublico pedido, CancellationToken ct);

    /// <summary>Agora no fuso da oficina (tudo que o cliente vê é hora local — nunca UTC cru).</summary>
    Task<DateTime> AgoraLocalAsync(Guid tenantId, CancellationToken ct);
}

public sealed class PublicBookingService : IPublicBookingService
{
    /// <summary>Teto de serviços por pedido: mais que isso é orçamento, não encaixe.</summary>
    public const int MaximoDeServicos = 4;

    public const int MinimoDoNome = 2;
    public const int MaximoDoNome = 120;
    public const int MaximoDaObservacao = 300;

    /// <summary>Tentativas de pegar um assento livre na faixa quando dois clientes clicam junto.</summary>
    public const int TentativasDeAssento = 3;

    private readonly AppDbContext _db;
    private readonly IAvailabilityService _disponibilidade;
    private readonly IActivityLogger _log;

    public PublicBookingService(AppDbContext db, IAvailabilityService disponibilidade, IActivityLogger log)
    {
        _db = db;
        _disponibilidade = disponibilidade;
        _log = log;
    }

    public async Task<DateTime> AgoraLocalAsync(Guid tenantId, CancellationToken ct)
    {
        var fuso = await _disponibilidade.FusoAsync(tenantId, ct);
        return TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, fuso);
    }

    public async Task<IReadOnlyList<ServicoDoLinkPublico>> ServicosAsync(PublicBookingSettings config, CancellationToken ct)
    {
        if (config.AllowedServiceIds.Length == 0) return [];

        var ids = config.AllowedServiceIds;
        var itens = await _db.ServiceCatalogItems.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == config.TenantId && s.IsActive && ids.Contains(s.Id))
            .Select(s => new { s.Id, s.Name, s.StandardMinutes, s.Category, s.SortOrder })
            .ToListAsync(ct);

        // A ordem é a que a oficina escolheu na configuração; o resto (serviço desativado depois)
        // simplesmente não aparece.
        var ordem = ids.Select((id, i) => (id, i)).ToDictionary(x => x.id, x => x.i);
        return itens
            .OrderBy(s => ordem.GetValueOrDefault(s.Id, int.MaxValue))
            .Select(s => new ServicoDoLinkPublico(
                s.Id, s.Name, s.StandardMinutes > 0 ? s.StandardMinutes : config.SlotDurationMinutes, s.Category))
            .ToList();
    }

    /// <summary>
    /// Tamanho do encaixe do link, em minutos. A grade pública anda de encaixe em encaixe — e não de
    /// 30 em 30 como a agenda interna — porque é o encaixe que a oficina configurou como unidade de
    /// atendimento, e porque dois pedidos do link nunca podem se sobrepor PARCIALMENTE: o índice
    /// único de assento só casa horários IGUAIS. Com a grade no tamanho do encaixe, "08:00" e "09:00"
    /// são caixas separadas, não metades que se cruzam.
    /// </summary>
    public static int Passo(PublicBookingSettings config) =>
        Math.Clamp(config.SlotDurationMinutes,
            PublicBookingSettings.MinimoDeMinutosPorEncaixe,
            PublicBookingSettings.MaximoDeMinutosPorEncaixe);

    public async Task<int> MinutosAsync(PublicBookingSettings config, IReadOnlyCollection<Guid>? servicoIds, CancellationToken ct)
    {
        var passo = Passo(config);
        if (servicoIds is null || servicoIds.Count == 0) return passo;

        // Só os serviços PERMITIDOS entram na soma: um id solto na query não pode esticar o encaixe.
        var permitidos = servicoIds.Where(config.PermiteServico).Distinct().ToList();
        if (permitidos.Count == 0) return passo;

        var soma = await _db.ServiceCatalogItems.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == config.TenantId && permitidos.Contains(s.Id))
            .SumAsync(s => (int?)s.StandardMinutes, ct) ?? 0;

        // Arredonda para cima em encaixes inteiros: 45 min de serviço num encaixe de 60 reserva 60.
        return soma <= 0 ? passo : (int)Math.Ceiling(soma / (double)passo) * passo;
    }

    public async Task<IReadOnlyList<DiaDoLinkPublico>> DiasAsync(PublicBookingSettings config, int minutos, CancellationToken ct)
    {
        var agoraLocal = await AgoraLocalAsync(config.TenantId, ct);
        var de = DateOnly.FromDateTime(agoraLocal);
        var ate = config.UltimoDia(agoraLocal);
        if (ate < de) ate = de;
        return await CalcularAsync(config, de, ate, minutos, agoraLocal, ct);
    }

    /// <summary>
    /// O cálculo de verdade: um dia ou a janela toda, com a MESMA conta. A página pede a janela; o
    /// POST pede só o dia escolhido — e é por usarem este mesmo método que o que o cliente vê e o que
    /// o servidor aceita não podem divergir.
    /// </summary>
    private async Task<List<DiaDoLinkPublico>> CalcularAsync(
        PublicBookingSettings config, DateOnly de, DateOnly ate, int minutos, DateTime agoraLocal, CancellationToken ct)
    {
        var primeiroInstante = config.PrimeiroInstante(agoraLocal);
        var horarios = await _disponibilidade.HorariosAsync(config.TenantId, null, ct);
        var bloqueios = await _disponibilidade.BloqueiosAsync(config.TenantId, de, ate, ct);

        // UMA consulta para a janela inteira: a rota é anônima e 30 dias não podem virar 30 idas ao
        // banco. A contagem por faixa é feita em memória, abaixo.
        var ocupados = await _db.Appointments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == config.TenantId
                        && a.Date >= de && a.Date <= ate
                        && a.Status != AppointmentStatus.Cancelled
                        && a.Status != AppointmentStatus.NoShow)
            .Select(a => new { a.Date, a.StartTime, a.EndTime })
            .ToListAsync(ct);

        var porDia = ocupados.GroupBy(a => a.Date)
            .ToDictionary(g => g.Key, g => g.Select(a => (a.StartTime, a.EndTime)).ToList());

        var dias = new List<DiaDoLinkPublico>();
        for (var data = de; data <= ate; data = data.AddDays(1))
        {
            if (!horarios.TryGetValue((int)data.DayOfWeek, out var horario)
                || horario.IsClosed || horario.OpensAt is null || horario.ClosesAt is null)
            {
                dias.Add(new DiaDoLinkPublico(data, true, []));
                continue;
            }

            // Bloqueio da OFICINA TODA fecha a faixa. Bloqueio de UMA baia ou de UM mecânico não:
            // o link não escolhe recurso, e quem distribui as baias é a recepção ao confirmar.
            var bloqueiosDoDia = bloqueios.Where(b => b.Data == data && b.OficinaToda).ToList();
            var doDia = porDia.GetValueOrDefault(data) ?? [];

            var livres = new List<TimeOnly>();
            foreach (var inicio in Faixas(horario, minutos, Passo(config)))
            {
                var fim = AvailabilityService.Somar(inicio, minutos);

                if (horario.BreakStart is { } ai && horario.BreakEnd is { } af
                    && AvailabilityService.Sobrepoe(inicio, fim, ai, af)) continue;

                if (bloqueiosDoDia.Any(b => AvailabilityService.Sobrepoe(inicio, fim, b.Inicio, b.Fim))) continue;

                // Antecedência mínima: hoje às 14:00 não aparece se o cliente abriu às 13:00 e a
                // oficina pede 2 h. Comparação em hora LOCAL, que é a do cliente na página.
                if (data.ToDateTime(inicio) < primeiroInstante) continue;

                var naFaixa = doDia.Count(a => AvailabilityService.Sobrepoe(inicio, fim, a.StartTime, a.EndTime));
                if (naFaixa >= config.SlotCapacity) continue;

                livres.Add(inicio);
            }

            dias.Add(new DiaDoLinkPublico(data, false, livres));
        }

        return dias;
    }

    public async Task<ResultadoDoPedidoPublico> SolicitarAsync(
        PublicBookingSettings config, PedidoDoLinkPublico p, CancellationToken ct)
    {
        if (!config.Enabled)
            return ResultadoDoPedidoPublico.Falha(
                "Esta oficina não está recebendo agendamentos pelo link agora. Fale com ela pelo WhatsApp.",
                CodigosDoLinkPublico.AgendamentoDesligado, 409);

        var campos = new Dictionary<string, string>();

        // ── Identificação de quem pediu ────────────────────────────────────
        var nome = (p.Nome ?? string.Empty).Trim();
        if (nome.Length < MinimoDoNome) campos["nome"] = "Diga seu nome para a oficina saber quem chega.";
        else if (nome.Length > MaximoDoNome) nome = nome[..MaximoDoNome];

        var telefone = Telefone.Normalizar(p.Telefone);
        if (telefone is null) campos["telefone"] = "Informe um WhatsApp válido com DDD, só números.";

        // ── Serviços ───────────────────────────────────────────────────────
        var servicoIds = (p.ServicoIds ?? []).Distinct().ToList();
        if (servicoIds.Count == 0) campos["servicoIds"] = "Escolha o que você precisa.";
        else if (servicoIds.Count > MaximoDeServicos)
            campos["servicoIds"] = $"Escolha até {MaximoDeServicos} serviços. Para mais, fale com a oficina.";
        else if (!config.PermiteServicos(servicoIds))
            campos["servicoIds"] = "Esse serviço não é agendado pelo link. Escolha um da lista.";

        // ── Tipo de veículo (pedido explícito do dono) ─────────────────────
        VehicleCategory? categoria = null;
        if (!Enum.TryParse<VehicleCategory>(p.CategoriaDeVeiculo, ignoreCase: true, out var lida) || !Enum.IsDefined(lida))
            campos["categoriaDeVeiculo"] = "Escolha o tipo do seu veículo.";
        else if (!config.PermiteCategoria(lida))
            campos["categoriaDeVeiculo"] = "A oficina não atende esse tipo de veículo pelo link.";
        else categoria = lida;

        // ── Placa ──────────────────────────────────────────────────────────
        string? placa = null;
        var placaDigitada = (p.Placa ?? string.Empty).Trim();
        if (placaDigitada.Length > 0)
        {
            placa = Placa.Normalizar(placaDigitada);
            if (placa is null) campos["placa"] = "Placa inválida. Use AAA-9999 ou AAA9A99.";
        }
        else if (config.RequirePlate)
        {
            campos["placa"] = "Informe a placa do veículo.";
        }

        // ── Data e hora ────────────────────────────────────────────────────
        var agoraLocal = await AgoraLocalAsync(config.TenantId, ct);
        if (p.Data is not { } data || p.Inicio is not { } inicio)
        {
            campos["data"] = "Escolha o dia e o horário.";
            data = DateOnly.FromDateTime(agoraLocal);
            inicio = TimeOnly.MinValue;
        }
        else
        {
            if (data.ToDateTime(inicio) < config.PrimeiroInstante(agoraLocal))
                campos["inicio"] = config.MinLeadHours > 0
                    ? $"Escolha um horário com pelo menos {config.MinLeadHours} h de antecedência."
                    : "Escolha um horário que ainda não passou.";
            else if (data > config.UltimoDia(agoraLocal))
                campos["data"] = $"A oficina abre a agenda do link até {config.MaxLeadDays} dias à frente.";
        }

        if (campos.Count > 0) return ResultadoDoPedidoPublico.Validacao(campos);

        var minutos = await MinutosAsync(config, servicoIds, ct);

        // ── Teto por telefone e por IP (a rota é anônima, e não há CAPTCHA) ─
        if (await LimiteEstouradoAsync(config, telefone!, p.Ip, agoraLocal, ct) is { } limite) return limite;

        // ── A faixa existe e ainda cabe? (recalculado no servidor, SEMPRE) ─
        // Nada do que o navegador manda é confiado: nem que o horário esteja na grade, nem que a
        // oficina abra naquele dia, nem que ainda haja vaga. É a MESMA conta que a página usou.
        var dia = (await CalcularAsync(config, data, data, minutos, agoraLocal, ct)).FirstOrDefault();
        if (dia is null || dia.Fechado || !dia.Horarios.Contains(inicio)) return FaixaCheia();

        var assentos = await AssentosOcupadosAsync(config, data, inicio, minutos, ct);
        var assento = PrimeiroAssentoLivre(assentos.Chaves, data, inicio, config.SlotCapacity);
        if (assentos.Ocupados >= config.SlotCapacity || assento is null) return FaixaCheia();

        // ── Quem é o cliente: casa pelo telefone, NUNCA cadastra ───────────
        // Pedido de curioso não vira ficha de cliente: o cadastro nasce na entrada (wizard de Nova
        // entrada), que é quando alguém da oficina olha o carro. Se o telefone já é de um cliente,
        // vinculamos — e aí ele ganha a confirmação e o lembrete de 24 h sem cadastro duplicado.
        var cliente = await _db.Customers.IgnoreQueryFilters().AsNoTracking()
            .Where(c => c.TenantId == config.TenantId && c.IsActive && c.Phone == telefone)
            .OrderBy(c => c.CreatedAt)
            .Select(c => new { c.Id, c.Name })
            .FirstOrDefaultAsync(ct);

        var nomesDeServico = await NomesDeServicoAsync(config.TenantId, servicoIds, ct);
        var motivo = Motivo(nomesDeServico);

        // FILIAL: o link público é de UMA unidade — a principal. `PublicBookingSettings` tem uma
        // linha por oficina e nenhuma coluna de filial, e a disponibilidade é lida com `filialId:
        // null`, que cai na filial padrão. Numa oficina com `MultiBranchEnabled` e duas unidades,
        // todo pedido do link cai na principal, com o horário dela.
        //
        // Estampar a filial padrão aqui é o mínimo honesto: sem isso o agendamento nasce SEM filial
        // e a agenda de cada unidade teria de adivinhar de quem ele é. A tela de configuração avisa
        // a limitação quando há mais de uma unidade ativa (ver `PublicBookingSettingsService`).
        // Link por filial é feature de verdade (uma config por unidade, ou um seletor na página
        // pública) e entra com o módulo `filiais`, que é P2.
        var filialPadrao = await _db.Branches.IgnoreQueryFilters().AsNoTracking()
            .Where(b => b.TenantId == config.TenantId && b.IsDefault)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        var agendamento = new Appointment
        {
            TenantId = config.TenantId,
            BranchId = filialPadrao,
            CustomerId = cliente?.Id,
            // Nome e telefone digitados ficam SEMPRE: é o que a recepção lê no card, mesmo quando o
            // telefone casou com um cadastro (pode ser a esposa marcando no número do marido).
            ContactName = nome,
            ContactPhone = telefone,
            Date = data,
            StartTime = inicio,
            EndTime = AvailabilityService.Somar(inicio, minutos),
            EstimatedMinutes = minutos,
            Status = config.AutoConfirm ? AppointmentStatus.Confirmed : AppointmentStatus.Scheduled,
            ConfirmedAt = config.AutoConfirm ? DateTime.UtcNow : null,
            Reason = motivo,
            ServiceCatalogItemIds = [.. servicoIds],
            Source = AppointmentSource.Portal,
            Notes = Observacao(p.Observacao),
            PublicRequestedAt = DateTime.UtcNow,
            PublicRequestIp = Corta(p.Ip, 45),
            PublicBookingSlotKey = Appointment.ChaveDeAssento(data, inicio, assento.Value),
            ContactVehicleCategory = categoria,
            ContactVehicleDescription = Corta(p.VeiculoDescricao?.Trim(), 80),
            ContactVehiclePlate = placa,
        };
        _db.Appointments.Add(agendamento);

        var vars = new AgendaVariaveis(
            data, inicio, motivo,
            VeiculoModelo: agendamento.ContactVehicleDescription,
            VeiculoPlaca: Placa.Formatar(placa),
            ContatoNome: cliente?.Name ?? nome,
            ContatoTelefone: Telefone.Formatar(telefone));

        // Aviso à oficina: sino + WhatsApp da equipe + grupo, pela regra de
        // `appointment.public_requested` que a tela de configuração mantém em dia.
        _db.AddEvent(new AppointmentPublicRequestedEvent(
            config.TenantId, agendamento.Id, cliente?.Id, vars, config.AutoConfirm));

        // Confirmação automática: o cliente já pode receber o "Agendado ✅". No modo manual, esse
        // evento sai quando a recepção confirma (AppointmentService.ConfirmarAsync) — prometer
        // horário que ninguém olhou seria mentir para o cliente.
        if (config.AutoConfirm)
            _db.AddEvent(new AppointmentCreatedEvent(config.TenantId, agendamento.Id, cliente?.Id, null, vars));

        // Número específico (o celular do dono): o despachante só sabe grupo, cliente e equipe, então
        // esta linha nasce aqui — do mesmo jeito que a mensagem avulsa de Mensagens (API §15.2).
        AvisarNumeroEscolhido(config, agendamento, vars);

        _log.Log(config.TenantId, null, ActivityLogger.AtorSistema, nameof(Appointment), agendamento.Id,
            "agenda.agendamento.pedido_publico", new
            {
                data,
                inicio = inicio.ToString("HH\\:mm"),
                minutos,
                servicos = nomesDeServico,
                categoria = categoria?.ToString(),
                placa,
                clienteId = cliente?.Id,
                contato = nome,
                telefone = Telefone.Mascarar(telefone),
                confirmacaoAutomatica = config.AutoConfirm,
                assento = agendamento.PublicBookingSlotKey,
                ip = p.Ip,
            }, highlight: !config.AutoConfirm);

        return new ResultadoDoPedidoPublico { Agendamento = agendamento, Protocolo = Protocolo(agendamento.Id) };
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>
    /// Protocolo de 6 caracteres derivado do id. Existe para o cliente poder citar o pedido no
    /// WhatsApp SEM a página devolver o Guid do agendamento: com o Guid, quem recebeu um link
    /// qualquer passaria a ter um id interno válido para tentar em outra rota.
    /// </summary>
    public static string Protocolo(Guid id) => Convert.ToHexString(id.ToByteArray().AsSpan(0, 3));

    /// <summary>Faixas do dia, de encaixe em encaixe, em que a duração inteira cabe antes de fechar.</summary>
    private static IEnumerable<TimeOnly> Faixas(WorkingHours horario, int minutos, int passo)
    {
        var abre = horario.OpensAt!.Value;
        var fecha = horario.ClosesAt!.Value;
        var guarda = 0;

        for (var hora = abre; AvailabilityService.Somar(hora, minutos) <= fecha; hora = AvailabilityService.Somar(hora, passo))
        {
            yield return hora;
            // Guarda contra horário mal cadastrado (fecha antes de abrir) virar laço infinito.
            if (++guarda > 200) break;
        }
    }

    /// <summary>
    /// Quantos agendamentos ATIVOS cruzam a faixa e quais assentos do link já estão tomados nela.
    /// Os dois números juntos: o primeiro respeita o que a agenda interna marcou (sem assento), o
    /// segundo é o que o índice único vai cobrar.
    /// </summary>
    private async Task<(int Ocupados, HashSet<string> Chaves)> AssentosOcupadosAsync(
        PublicBookingSettings config, DateOnly data, TimeOnly inicio, int minutos, CancellationToken ct)
    {
        var fim = AvailabilityService.Somar(inicio, minutos);

        var doDia = await _db.Appointments.IgnoreQueryFilters().AsNoTracking()
            .Where(a => a.TenantId == config.TenantId && a.Date == data
                        && a.Status != AppointmentStatus.Cancelled && a.Status != AppointmentStatus.NoShow)
            .Select(a => new { a.StartTime, a.EndTime, a.PublicBookingSlotKey })
            .ToListAsync(ct);

        var naFaixa = doDia.Where(a => AvailabilityService.Sobrepoe(inicio, fim, a.StartTime, a.EndTime)).ToList();
        var chaves = naFaixa
            .Where(a => a.PublicBookingSlotKey is not null)
            .Select(a => a.PublicBookingSlotKey!)
            .ToHashSet(StringComparer.Ordinal);

        return (naFaixa.Count, chaves);
    }

    /// <summary>
    /// Menor assento ainda livre nesta faixa; <c>null</c> quando todos estão tomados. Compara a CHAVE
    /// inteira (e não o sufixo): o assento 1 e o assento 11 têm de ser coisas diferentes.
    /// </summary>
    private static int? PrimeiroAssentoLivre(HashSet<string> ocupadas, DateOnly data, TimeOnly inicio, int capacidade)
    {
        for (var i = 0; i < capacidade; i++)
            if (!ocupadas.Contains(Appointment.ChaveDeAssento(data, inicio, i))) return i;
        return null;
    }

    private static ResultadoDoPedidoPublico FaixaCheia() =>
        ResultadoDoPedidoPublico.Falha(
            "Esse horário acabou de ser preenchido. Escolha outro, por favor.",
            CodigosDoLinkPublico.HorarioOcupado, 409);

    /// <summary>
    /// Teto por telefone (pedidos em aberto) e por IP (nas últimas 24 h). Sem CAPTCHA, é isto mais a
    /// confirmação manual que seguram o abuso: quem quiser entupir a agenda precisa de telefones e
    /// IPs diferentes, e mesmo assim a recepção vê os pedidos antes de virarem compromisso.
    /// </summary>
    private async Task<ResultadoDoPedidoPublico?> LimiteEstouradoAsync(
        PublicBookingSettings config, string telefone, string? ip, DateTime agoraLocal, CancellationToken ct)
    {
        var hoje = DateOnly.FromDateTime(agoraLocal);

        var emAberto = await _db.Appointments.IgnoreQueryFilters().CountAsync(
            a => a.TenantId == config.TenantId
                 && a.PublicRequestedAt != null
                 && a.ContactPhone == telefone
                 && a.Date >= hoje
                 && (a.Status == AppointmentStatus.Scheduled || a.Status == AppointmentStatus.Confirmed), ct);

        if (emAberto >= config.MaxOpenRequestsPerPhone)
            return ResultadoDoPedidoPublico.Falha(
                emAberto == 1
                    ? "Você já tem um horário marcado com esta oficina. Fale com ela pelo WhatsApp para marcar outro."
                    : "Você já tem horários marcados com esta oficina. Fale com ela pelo WhatsApp para marcar outro.",
                CodigosDoLinkPublico.MuitosPedidos, 429);

        if (!string.IsNullOrWhiteSpace(ip))
        {
            var desde = DateTime.UtcNow.AddDays(-1);
            var doIp = await _db.Appointments.IgnoreQueryFilters().CountAsync(
                a => a.TenantId == config.TenantId
                     && a.PublicRequestIp == ip
                     && a.PublicRequestedAt != null
                     && a.PublicRequestedAt >= desde, ct);

            if (doIp >= config.MaxRequestsPerIpPerDay)
                return ResultadoDoPedidoPublico.Falha(
                    "Chegaram muitos pedidos deste aparelho hoje. Tente de novo amanhã ou fale com a oficina pelo WhatsApp.",
                    CodigosDoLinkPublico.MuitosPedidos, 429);
        }

        return null;
    }

    /// <summary>
    /// Avisa o número escolhido na configuração ("o celular do dono"). Texto montado aqui, curto e
    /// sem dado de terceiro: o que o dono precisa ler no sinal de notificação.
    /// </summary>
    private void AvisarNumeroEscolhido(PublicBookingSettings config, Appointment agendamento, AgendaVariaveis vars)
    {
        var destino = Telefone.Normalizar(config.NotifyPhone);
        if (destino is null) return;

        var linhas = new List<string>
        {
            config.AutoConfirm ? "🗓️ Agendamento pelo link" : "🗓️ Pedido de agendamento pelo link",
            $"{vars.Data:dd/MM} às {vars.Hora:HH\\:mm} — {vars.Servico}",
            $"{vars.ContatoNome} · {vars.ContatoTelefone}",
        };
        if (!string.IsNullOrWhiteSpace(vars.VeiculoModelo)) linhas.Add(vars.VeiculoModelo!);
        if (!config.AutoConfirm) linhas.Add("Confirme na Agenda do Maré Auto.");

        var corpo = string.Join("\n", linhas);

        _db.OutboxMessages.Add(new OutboxMessage
        {
            TenantId = config.TenantId,
            Channel = OutboxChannel.WhatsAppText,
            Destination = destino,
            Body = corpo.Length > MessageTemplate.TamanhoMaximo ? corpo[..MessageTemplate.TamanhoMaximo] : corpo,
            EventKey = AgendaEventKeys.AppointmentPublicRequested,
            EntityType = nameof(Appointment),
            EntityId = agendamento.Id,
            DedupeKey = DedupePolicy.Chave(config.TenantId, AgendaEventKeys.AppointmentPublicRequested,
                nameof(Appointment), agendamento.Id, destino, nameof(NotificationChannel.WhatsAppTeam)),
            ScheduledFor = DateTime.UtcNow,
            Status = OutboxStatus.Pending,
        });
    }

    private async Task<IReadOnlyList<string>> NomesDeServicoAsync(Guid tenantId, IReadOnlyCollection<Guid> ids, CancellationToken ct)
    {
        if (ids.Count == 0) return [];
        return await _db.ServiceCatalogItems.IgnoreQueryFilters().AsNoTracking()
            .Where(s => s.TenantId == tenantId && ids.Contains(s.Id))
            .OrderBy(s => s.Name)
            .Select(s => s.Name)
            .ToListAsync(ct);
    }

    /// <summary>Motivo do card: os serviços escolhidos, que é como a recepção lê na agenda.</summary>
    private static string Motivo(IReadOnlyList<string> servicos)
    {
        var juntos = string.Join(", ", servicos);
        if (juntos.Length == 0) return "Agendamento pelo link";
        return juntos.Length > 200 ? juntos[..200] : juntos;
    }

    /// <summary>Observação do cliente marcada como tal: a recepção precisa saber quem escreveu aquilo.</summary>
    private static string? Observacao(string? texto)
    {
        var limpo = texto?.Trim();
        if (string.IsNullOrWhiteSpace(limpo)) return null;
        if (limpo.Length > MaximoDaObservacao) limpo = limpo[..MaximoDaObservacao];
        return $"Pelo link: {limpo}";
    }

    private static string? Corta(string? texto, int max) =>
        string.IsNullOrWhiteSpace(texto) ? null : texto.Length <= max ? texto : texto[..max];
}
