using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Uazapi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Workers;

/// <summary>
/// Saúde das integrações (INT-08; INTEGRACOES §0; NOTIFICACOES §7): a cada 10 minutos confere a
/// sessão da uazapi de cada oficina e grava <c>Status/StatusDetail/LastCheckedAt/PairedNumber</c>.
///
/// Dois tempos diferentes, de propósito:
/// <list type="bullet">
/// <item>o status é atualizado a cada volta (o card mostra "verificado agora");</item>
/// <item>o alerta <c>integration.session_down</c> só sai quando a sessão está fora há mais de
///   30 min e respeitando dedupe de 6 h (<c>LastAlertAt</c>) — senão o dono recebe um aviso
///   a cada 10 minutos durante um fim de semana inteiro.</item>
/// </list>
/// A IA não é "pingada" aqui: o 402/401 já marca <c>UnavailableUntil</c> e publica
/// <c>integration.ai_unavailable</c> no próprio <c>KyLlmClient</c>, e um <c>GET /models</c> a cada
/// 10 min por oficina seria tráfego sem ganho. O worker só avisa quando a janela de indisponibilidade
/// ainda está valendo e nunca houve aviso.
/// </summary>
public sealed class IntegrationHealthWorker : BackgroundService
{
    public static readonly TimeSpan Intervalo = TimeSpan.FromMinutes(10);
    public static readonly TimeSpan ToleranciaDeQueda = TimeSpan.FromMinutes(30);
    public static readonly TimeSpan DedupeDeAlerta = TimeSpan.FromHours(6);
    private static readonly TimeSpan AtrasoInicial = TimeSpan.FromSeconds(45);

    private readonly IServiceScopeFactory _escopos;
    private readonly IConfiguration _cfg;
    private readonly ILogger<IntegrationHealthWorker> _log;

    public IntegrationHealthWorker(IServiceScopeFactory escopos, IConfiguration cfg, ILogger<IntegrationHealthWorker> log)
    {
        _escopos = escopos;
        _cfg = cfg;
        _log = log;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_cfg.GetValue("Workers:Enabled", true))
        {
            _log.LogInformation("IntegrationHealthWorker desligado (Workers:Enabled=false).");
            return;
        }

        try { await Task.Delay(AtrasoInicial, stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Intervalo);
        do
        {
            try { await ExecutarVoltaAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { _log.LogError(ex, "Falha na verificação de saúde das integrações."); }
        }
        while (await AguardarAsync(timer, stoppingToken));
    }

    private static async Task<bool> AguardarAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    internal async Task ExecutarVoltaAsync(CancellationToken ct)
    {
        List<Guid> tenants;
        using (var escopo = _escopos.CreateScope())
        {
            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            tenants = await db.Tenants.AsNoTracking().Where(t => t.IsActive).Select(t => t.Id).ToListAsync(ct);
        }

        foreach (var tenantId in tenants)
        {
            ct.ThrowIfCancellationRequested();
            try { await VerificarTenantAsync(tenantId, ct); }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { throw; }
            catch (Exception ex) { _log.LogWarning(ex, "Não foi possível verificar as integrações do tenant {TenantId}.", tenantId); }
        }
    }

    private async Task VerificarTenantAsync(Guid tenantId, CancellationToken ct)
    {
        using var escopo = _escopos.CreateScope();
        var sp = escopo.ServiceProvider;

        // Recorta o tenant antes de abrir o contexto: o filtro global passa a valer.
        sp.GetRequiredService<CurrentTenant>().Definir(tenantId);

        var db = sp.GetRequiredService<AppDbContext>();
        var linhas = await db.IntegrationSettings.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId
                        && (s.Provider == IntegrationProviders.Uazapi || s.Provider == IntegrationProviders.KyLlm))
            .ToListAsync(ct);

        var uazapi = linhas.FirstOrDefault(l => l.Provider == IntegrationProviders.Uazapi);
        var kyllm = linhas.FirstOrDefault(l => l.Provider == IntegrationProviders.KyLlm);

        var mudou = false;
        if (uazapi is { Enabled: true }) mudou |= await VerificarWhatsAppAsync(sp, db, tenantId, uazapi, ct);
        if (kyllm is { Enabled: true }) mudou |= AvaliarIa(db, tenantId, kyllm);

        if (!mudou) return;

        // CommitAsync e não SaveChanges: os eventos acumulados viram Notification/OutboxMessage
        // na mesma transação (NOTIFICACOES §7).
        await sp.GetRequiredService<IUnitOfWork>().CommitAsync(ct);

        var reader = sp.GetRequiredService<IIntegrationSettingsReader>();
        reader.Invalidate(tenantId, IntegrationProviders.Uazapi);
        reader.Invalidate(tenantId, IntegrationProviders.KyLlm);
    }

    private async Task<bool> VerificarWhatsAppAsync(IServiceProvider sp, AppDbContext db, Guid tenantId,
        IntegrationSetting linha, CancellationToken ct)
    {
        // ESTE QUER A SESSÃO, e por isso pedir um `IWhatsAppSender` só está certo aqui: o container
        // devolve a ÚLTIMA implementação registrada, que é a uazapi de propósito (ver a ordem e o
        // motivo em `IntegracoesModule`). O que este método atualiza é a LINHA `IntegrationSetting`
        // da uazapi — estado do pareamento, número pareado, `OfflineSince` e o alerta de queda —,
        // tudo coisa que só existe em sessão. A Meta é configuração de plataforma, não tem linha no
        // banco e não tem pareamento para cair; perguntar a ela aqui não teria o que responder.
        //
        // A pergunta diferente — "existe canal para falar com o cliente?" — é a do banner do Radar e
        // tem outro dono: `RoteadorDeWhatsApp.AtendeClienteAsync`.
        var sender = sp.GetRequiredService<IWhatsAppSender>();
        if (sender is UazapiWhatsAppSender concreto) concreto.InvalidarStatus(tenantId);

        var status = await sender.GetStatusAsync(tenantId, ct);
        if (!status.Configured) return false;

        var agora = DateTime.UtcNow;
        var antes = (linha.Status, linha.StatusDetail, linha.PairedNumber);

        linha.Status = status.Connected ? IntegrationStatus.Ok : IntegrationStatus.Error;
        linha.StatusDetail = Cortar(status.Detail ?? UazapiWhatsAppSender.Detalhe(status.State, status.PairedNumber), 300);
        linha.LastCheckedAt = agora;
        if (status.PairedNumber is not null) linha.PairedNumber = status.PairedNumber;

        if (status.Connected)
        {
            // Voltou: zera o relógio da queda e libera o próximo alerta sem esperar as 6 h.
            linha.OfflineSince = null;
            linha.LastAlertAt = null;
            return antes != (linha.Status, linha.StatusDetail, linha.PairedNumber);
        }

        // Fora do ar: marca o início da queda na primeira volta em que caiu.
        linha.OfflineSince ??= agora;

        var foraHa = agora - linha.OfflineSince.Value;
        var podeAlertar = foraHa >= ToleranciaDeQueda
                          && (linha.LastAlertAt is null || agora - linha.LastAlertAt.Value >= DedupeDeAlerta);

        if (podeAlertar)
        {
            var pendentes = await ContarPendentesAsync(db, tenantId, ct);
            linha.LastAlertAt = agora;
            db.AddEvent(new IntegrationSessionDownEvent(tenantId, linha.Id, status.State, pendentes, linha.PairedNumber));
            _log.LogWarning("WhatsApp do tenant {TenantId} em '{Estado}' há {Minutos} min — alerta publicado.",
                tenantId, status.State, (int)foraHa.TotalMinutes);
        }

        return true;
    }

    /// <summary>
    /// Avisa sobre IA indisponível quando a janela (402/401/teto) está valendo e ninguém foi avisado.
    /// O caminho normal do aviso é o próprio <c>KyLlmClient</c>; aqui é a rede de segurança para a
    /// oficina que ficou sem crédito num lote noturno.
    /// </summary>
    private bool AvaliarIa(AppDbContext db, Guid tenantId, IntegrationSetting linha)
    {
        var agora = DateTime.UtcNow;
        var indisponivel = linha.Indisponivel(agora) || linha.Status == IntegrationStatus.Error;
        if (!indisponivel)
        {
            if (linha.LastAlertAt is null) return false;
            linha.LastAlertAt = null;
            return true;
        }

        if (linha.LastAlertAt is { } ultimo && agora - ultimo < DedupeDeAlerta) return false;

        linha.LastAlertAt = agora;
        db.AddEvent(new IntegrationAiUnavailableEvent(tenantId, linha.Id,
            linha.StatusDetail ?? "IA indisponível.", linha.UnavailableUntil));
        return true;
    }

    /// <summary>
    /// Mensagens esperando na fila, para a variável <c>{{fila.pendentes}}</c> do template.
    /// Consulta por SQL porque <c>outbox_messages</c> é do módulo <c>mensagens</c>: o worker não
    /// depende do tipo dele e, se a tabela ainda não existir, o alerta sai com 0.
    /// </summary>
    private static async Task<int> ContarPendentesAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        try
        {
            var conexao = db.Database.GetDbConnection();
            if (conexao.State != System.Data.ConnectionState.Open) await conexao.OpenAsync(ct);

            await using var cmd = conexao.CreateCommand();
            cmd.CommandText = """
                SELECT COUNT(*) FROM auto.outbox_messages
                WHERE tenant_id = @tenant AND status IN ('Pending', 'Retry')
                """;
            var p = cmd.CreateParameter();
            p.ParameterName = "@tenant";
            p.Value = tenantId;
            cmd.Parameters.Add(p);

            var r = await cmd.ExecuteScalarAsync(ct);
            return r is null or DBNull ? 0 : Convert.ToInt32(r);
        }
        catch (Exception)
        {
            return 0;
        }
    }

    private static string? Cortar(string? valor, int max) =>
        valor is null || valor.Length <= max ? valor : valor[..max];
}
