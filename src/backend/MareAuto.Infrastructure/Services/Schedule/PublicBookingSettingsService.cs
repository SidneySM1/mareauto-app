using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Messaging;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;

namespace MareAuto.Infrastructure.Services.Schedule;

/// <summary>Edição da configuração do link (corpo do <c>PUT /api/agenda/link-publico</c>). Campo nulo não muda.</summary>
public sealed record EdicaoDoLinkPublico(
    bool? Ligado = null,
    IReadOnlyList<Guid>? ServicoIds = null,
    IReadOnlyList<string>? CategoriasDeVeiculo = null,
    int? AntecedenciaMinimaHoras = null,
    int? JanelaMaximaDias = null,
    int? MinutosPorEncaixe = null,
    int? PorFaixaDeHorario = null,
    bool? ConfirmacaoAutomatica = null,
    bool? AvisarGrupo = null,
    string? AvisarNumero = null,
    bool? LimparAvisarNumero = false,
    IReadOnlyList<string>? AvisarPapeis = null,
    bool? ExigirPlaca = null,
    int? MaximoEmAbertoPorTelefone = null,
    int? MaximoPorIpPorDia = null,
    string? Recado = null);

/// <summary>Resultado da edição: a configuração salva ou o erro de validação por campo.</summary>
public sealed class ResultadoDoLinkPublico
{
    public PublicBookingSettings? Config { get; init; }
    public string? Erro { get; init; }
    public string? Codigo { get; init; }
    public int Status { get; init; } = 200;
    public Dictionary<string, string> Campos { get; init; } = [];

    public bool Ok => Erro is null;

    public static ResultadoDoLinkPublico Validacao(Dictionary<string, string> campos) =>
        new() { Erro = "Confira os campos destacados.", Codigo = "validacao", Status = 400, Campos = campos };
}

/// <summary>
/// Configuração do link público de agendamento (AGE-06): pega-ou-cria a linha, valida a edição, monta
/// a URL que a oficina vai colar no Instagram e resolve o token de quem abre a página.
///
/// O que este serviço NÃO faz: decidir para onde o aviso vai no momento do envio. Isso é do
/// <c>NotificationDispatcher</c>, pela <c>NotificationRule</c> do evento
/// <c>appointment.public_requested</c>. Para a tela de configuração não virar uma segunda fonte de
/// verdade, <see cref="SalvarAsync"/> ESCREVE essa regra junto: grupo ligado → canal
/// <c>WhatsAppGroup</c>; papéis escolhidos → canais <c>InApp</c>/<c>WhatsAppTeam</c> e
/// <c>Roles</c>. Assim a tela de Mensagens › Regras continua mandando (quem mexer lá muda o
/// comportamento de verdade) e a tela do link é o atalho amigável do dono.
/// O único destino que a regra não sabe expressar é o NÚMERO específico; quem o atende é o
/// <see cref="PublicBookingService"/>, criando a linha de <c>OutboxMessage</c> na mão.
/// </summary>
public interface IPublicBookingSettingsService
{
    /// <summary>Configuração da oficina; cria a linha (desligada) na primeira vez.</summary>
    Task<PublicBookingSettings> ObterAsync(Guid tenantId, bool rastrear, CancellationToken ct);

    /// <summary>Configuração pelo token do link, já com a assinatura conferida; <c>null</c> para token ruim.</summary>
    Task<PublicBookingSettings?> PorTokenAsync(string? token, CancellationToken ct);

    Task<ResultadoDoLinkPublico> SalvarAsync(Guid tenantId, EdicaoDoLinkPublico pedido, CancellationToken ct);

    /// <summary>Gera outro link: incrementa a versão do token e mata o anterior (FUN-11).</summary>
    Task<PublicBookingSettings> RotacionarAsync(Guid tenantId, CancellationToken ct);

    /// <summary><c>{App:BaseUrl}/p/agendar/{token}</c> — a URL que a oficina divulga.</summary>
    string Link(PublicBookingSettings config);

    /// <summary>JID do grupo da oficina (Integrações › WhatsApp); <c>null</c> quando ninguém escolheu um.</summary>
    Task<string?> GrupoDaOficinaAsync(Guid tenantId, CancellationToken ct);
}

public sealed class PublicBookingSettingsService : IPublicBookingSettingsService
{
    private readonly AppDbContext _db;
    private readonly IPublicLinkTokens _tokens;
    private readonly IConfiguration _cfg;
    private readonly IActivityLogger _log;
    private readonly IIntegrationSettingsReader? _integracoes;

    public PublicBookingSettingsService(
        AppDbContext db, IPublicLinkTokens tokens, IConfiguration cfg, IActivityLogger log,
        IIntegrationSettingsReader? integracoes = null)
    {
        _db = db;
        _tokens = tokens;
        _cfg = cfg;
        _log = log;
        _integracoes = integracoes;
    }

    public string BaseDoFront => (_cfg["App:BaseUrl"] ?? "http://localhost:5173").TrimEnd('/');

    public string Link(PublicBookingSettings config) =>
        $"{BaseDoFront}/p/agendar/{_tokens.Create(PublicBookingSettings.EscopoDoLink, config.Id, config.PublicTokenVersion)}";

    public async Task<PublicBookingSettings> ObterAsync(Guid tenantId, bool rastrear, CancellationToken ct)
    {
        // IgnoreQueryFilters + TenantId na mão: o mesmo serviço atende a rota autenticada e a
        // anônima (onde não há claim de tenant e o recorte vem do token).
        var consulta = _db.PublicBookingSettings.IgnoreQueryFilters().Where(s => s.TenantId == tenantId);
        var config = rastrear ? await consulta.FirstOrDefaultAsync(ct) : await consulta.AsNoTracking().FirstOrDefaultAsync(ct);
        if (config is not null) return config;

        config = PublicBookingSeedDefaults.Nova(tenantId);
        _db.PublicBookingSettings.Add(config);
        await _db.SaveChangesAsync(ct);
        return config;
    }

    public async Task<PublicBookingSettings?> PorTokenAsync(string? token, CancellationToken ct)
    {
        if (!_tokens.TryReadId(token, out var id)) return null;

        var config = await _db.PublicBookingSettings.IgnoreQueryFilters().AsNoTracking()
            .FirstOrDefaultAsync(s => s.Id == id, ct);
        if (config is null) return null;

        // Token de outro escopo, de versão antiga ou assinatura errada: o chamador responde o MESMO
        // 404 genérico, sem confirmar que a oficina existe (FUN-11).
        return _tokens.Validate(token, PublicBookingSettings.EscopoDoLink, config.PublicTokenVersion) ? config : null;
    }

    public async Task<ResultadoDoLinkPublico> SalvarAsync(Guid tenantId, EdicaoDoLinkPublico p, CancellationToken ct)
    {
        var config = await ObterAsync(tenantId, rastrear: true, ct);
        var campos = new Dictionary<string, string>();

        if (p.ServicoIds is not null)
        {
            var pedidos = p.ServicoIds.Distinct().ToArray();
            if (pedidos.Length > 0)
            {
                var validos = await _db.ServiceCatalogItems.IgnoreQueryFilters().AsNoTracking()
                    .Where(s => s.TenantId == tenantId && s.IsActive && pedidos.Contains(s.Id))
                    .Select(s => s.Id)
                    .ToListAsync(ct);
                if (validos.Count != pedidos.Length)
                    campos["servicoIds"] = "Algum serviço escolhido não existe mais ou está desativado. Recarregue a lista.";
                else
                    config.AllowedServiceIds = pedidos;
            }
            else
            {
                config.AllowedServiceIds = [];
            }
        }

        if (p.CategoriasDeVeiculo is not null)
        {
            var categorias = new List<VehicleCategory>();
            foreach (var nome in p.CategoriasDeVeiculo.Distinct())
            {
                if (!Enum.TryParse<VehicleCategory>(nome, ignoreCase: true, out var categoria) || !Enum.IsDefined(categoria))
                {
                    campos["categoriasDeVeiculo"] = "Tipo de veículo desconhecido.";
                    break;
                }
                categorias.Add(categoria);
            }
            if (!campos.ContainsKey("categoriasDeVeiculo")) config.DefinirCategorias(categorias);
        }

        if (p.AvisarPapeis is not null)
        {
            var papeis = new List<UserRole>();
            foreach (var nome in p.AvisarPapeis.Distinct())
            {
                if (!Enum.TryParse<UserRole>(nome, ignoreCase: true, out var papel) || !Enum.IsDefined(papel))
                {
                    campos["avisarPapeis"] = "Papel desconhecido.";
                    break;
                }
                papeis.Add(papel);
            }
            if (!campos.ContainsKey("avisarPapeis")) config.DefinirPapeis(papeis);
        }

        if (p.AntecedenciaMinimaHoras is { } antecedencia)
        {
            if (antecedencia < PublicBookingSettings.MinimoDeAntecedenciaEmHoras
                || antecedencia > PublicBookingSettings.MaximoDeAntecedenciaEmHoras)
                campos["antecedenciaMinimaHoras"] =
                    $"A antecedência mínima vai de {PublicBookingSettings.MinimoDeAntecedenciaEmHoras} a {PublicBookingSettings.MaximoDeAntecedenciaEmHoras} horas.";
            else config.MinLeadHours = antecedencia;
        }

        if (p.JanelaMaximaDias is { } janela)
        {
            if (janela < PublicBookingSettings.MinimoDeJanelaEmDias || janela > PublicBookingSettings.MaximoDeJanelaEmDias)
                campos["janelaMaximaDias"] =
                    $"A janela vai de {PublicBookingSettings.MinimoDeJanelaEmDias} a {PublicBookingSettings.MaximoDeJanelaEmDias} dias.";
            else config.MaxLeadDays = janela;
        }

        if (p.MinutosPorEncaixe is { } minutos)
        {
            if (minutos < PublicBookingSettings.MinimoDeMinutosPorEncaixe
                || minutos > PublicBookingSettings.MaximoDeMinutosPorEncaixe)
                campos["minutosPorEncaixe"] =
                    $"O encaixe vai de {PublicBookingSettings.MinimoDeMinutosPorEncaixe} a {PublicBookingSettings.MaximoDeMinutosPorEncaixe} minutos.";
            else config.SlotDurationMinutes = minutos;
        }

        if (p.PorFaixaDeHorario is { } capacidade)
        {
            if (capacidade < 1 || capacidade > PublicBookingSettings.MaximoPorFaixa)
                campos["porFaixaDeHorario"] = $"Escolha de 1 a {PublicBookingSettings.MaximoPorFaixa} por faixa de horário.";
            else config.SlotCapacity = capacidade;
        }

        if (p.MaximoEmAbertoPorTelefone is { } porTelefone)
        {
            if (porTelefone is < 1 or > 20) campos["maximoEmAbertoPorTelefone"] = "Escolha de 1 a 20 pedidos em aberto por telefone.";
            else config.MaxOpenRequestsPerPhone = porTelefone;
        }

        if (p.MaximoPorIpPorDia is { } porIp)
        {
            if (porIp is < 1 or > 200) campos["maximoPorIpPorDia"] = "Escolha de 1 a 200 pedidos por IP por dia.";
            else config.MaxRequestsPerIpPerDay = porIp;
        }

        if (p.LimparAvisarNumero == true)
        {
            config.NotifyPhone = null;
        }
        else if (p.AvisarNumero is not null)
        {
            var numero = p.AvisarNumero.Trim();
            if (numero.Length == 0) config.NotifyPhone = null;
            else if (Telefone.Normalizar(numero) is { } normalizado) config.NotifyPhone = normalizado;
            else campos["avisarNumero"] = "Informe um número de WhatsApp válido com DDD.";
        }

        if (p.ConfirmacaoAutomatica is { } automatica) config.AutoConfirm = automatica;
        if (p.AvisarGrupo is { } grupo) config.NotifyGroup = grupo;
        if (p.ExigirPlaca is { } placa) config.RequirePlate = placa;
        if (p.Recado is not null)
        {
            var recado = p.Recado.Trim();
            config.WelcomeText = recado.Length == 0 ? null : recado.Length > 280 ? recado[..280] : recado;
        }

        if (p.Ligado is { } ligado) config.Enabled = ligado;

        // Ligar sem serviço, sem tipo de veículo ou sem destino de aviso deixaria o link no ar com
        // uma página vazia ou um pedido que ninguém vê — é erro de configuração, e a tela diz qual.
        if (config.Enabled && campos.Count == 0)
        {
            if (config.AllowedServiceIds.Length == 0)
                campos["servicoIds"] = "Escolha pelo menos um serviço que pode ser agendado pelo link.";
            if (config.AllowedVehicleCategories.Length == 0)
                campos["categoriasDeVeiculo"] = "Escolha pelo menos um tipo de veículo que a oficina aceita.";
            if (!config.TemDestinoDeAviso)
                campos["avisarPapeis"] = "Escolha para onde avisar: o grupo, um número ou pelo menos um papel.";
        }

        if (campos.Count > 0)
        {
            // Nada foi salvo: desfaz o que já tinha sido escrito na entidade rastreada.
            _db.Entry(config).State = EntityState.Unchanged;
            await _db.Entry(config).ReloadAsync(ct);
            return ResultadoDoLinkPublico.Validacao(campos);
        }

        config.UpdatedAt = DateTime.UtcNow;
        await SincronizarRegraAsync(tenantId, config, ct);

        _log.Log(nameof(PublicBookingSettings), config.Id, "agenda.link_publico.salvo", new
        {
            ligado = config.Enabled,
            servicos = config.AllowedServiceIds.Length,
            categorias = config.AllowedVehicleCategories,
            antecedenciaMinimaHoras = config.MinLeadHours,
            janelaMaximaDias = config.MaxLeadDays,
            minutosPorEncaixe = config.SlotDurationMinutes,
            porFaixaDeHorario = config.SlotCapacity,
            confirmacaoAutomatica = config.AutoConfirm,
            avisarGrupo = config.NotifyGroup,
            // Número mascarado no log: o histórico não precisa guardar o celular do dono inteiro.
            avisarNumero = Telefone.Mascarar(config.NotifyPhone),
            avisarPapeis = config.NotifyRoles,
        });

        return new ResultadoDoLinkPublico { Config = config };
    }

    public async Task<PublicBookingSettings> RotacionarAsync(Guid tenantId, CancellationToken ct)
    {
        var config = await ObterAsync(tenantId, rastrear: true, ct);
        config.PublicTokenVersion++;
        config.UpdatedAt = DateTime.UtcNow;

        _log.Log(nameof(PublicBookingSettings), config.Id, "agenda.link_publico.rotacionado",
            new { versao = config.PublicTokenVersion }, highlight: true);

        return config;
    }

    public async Task<string?> GrupoDaOficinaAsync(Guid tenantId, CancellationToken ct)
    {
        if (_integracoes is null) return null;

        var snap = await _integracoes.GetAsync<UazapiConfig, UazapiSecrets>(tenantId, IntegrationProviders.Uazapi, ct);
        if (snap is null || !snap.Enabled) return null;

        var jid = snap.Config.GrupoJid?.Trim();
        return string.IsNullOrWhiteSpace(jid) ? null : jid;
    }

    /// <summary>
    /// Traduz a escolha do dono para a <c>NotificationRule</c> de <c>appointment.public_requested</c>,
    /// que é quem o despachante lê na hora de enviar. Sem isto, desligar "avisar no grupo" na tela do
    /// link não desligaria nada: a regra continuaria com o canal de grupo e o JID padrão da oficina.
    ///
    /// <c>IsSystemDefault = false</c> porque a partir daqui a regra foi editada por uma pessoa — é o
    /// que impede o seed de Mensagens de restaurar o padrão por cima na próxima subida.
    /// </summary>
    private async Task SincronizarRegraAsync(Guid tenantId, PublicBookingSettings config, CancellationToken ct)
    {
        var regra = await _db.NotificationRules.IgnoreQueryFilters()
            .FirstOrDefaultAsync(r => r.TenantId == tenantId && r.EventKey == AgendaEventKeys.AppointmentPublicRequested, ct);

        if (regra is null)
        {
            var padrao = MessagingSeedDefaults.Buscar(AgendaEventKeys.AppointmentPublicRequested);
            if (padrao is null) return;
            regra = MessagingSeedDefaults.NovaRegra(tenantId, padrao);
            _db.NotificationRules.Add(regra);
        }

        var canais = new List<NotificationChannel>();
        if (config.NotifyRoles.Length > 0)
        {
            canais.Add(NotificationChannel.InApp);
            canais.Add(NotificationChannel.WhatsAppTeam);
        }
        if (config.NotifyGroup) canais.Add(NotificationChannel.WhatsAppGroup);

        regra.DefinirCanais(canais);
        regra.DefinirPapeis(config.Papeis);
        regra.Enabled = canais.Count > 0 || !string.IsNullOrWhiteSpace(config.NotifyPhone);
        regra.IsSystemDefault = false;
        regra.UpdatedAt = DateTime.UtcNow;
    }
}
