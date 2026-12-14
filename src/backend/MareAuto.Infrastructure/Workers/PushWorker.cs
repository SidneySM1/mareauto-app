using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Push;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Workers;

/// <summary>
/// Faz o celular da EQUIPE apitar quando o canal Sino dispara. Tique de 10 s; por tenant: pesca as
/// <c>Notification</c> ainda sem <c>PushEnviadoEm</c>, manda uma por aparelho inscrito e carimba.
///
/// <para>
/// <b>Por que um worker, e não push direto no <c>NotificationDispatcher</c>.</b> O despachante roda
/// DENTRO da transação da mutação e de propósito não dá <c>SaveChanges</c> — se a aprovação do
/// orçamento voltar atrás, nenhum aviso nasce. Chamar o FCM ali seria o caso clássico de efeito
/// externo irreversível dentro de transação: o rollback desfaria a notificação no banco e o aparelho
/// já teria apitado sobre algo que não aconteceu. Fora, lendo o que foi COMMITADO, isso não existe.
/// </para>
///
/// <para>
/// <b>Por que não entrou na <c>OutboxMessage</c>, que já tem fila, retry e tela.</b> Aquela fila é a
/// do WhatsApp: <c>Destination</c> é telefone, o ritmo de 20/min existe para não queimar a instância
/// da uazapi, e a tela /mensagens → Fila é onde a recepção confere o que o CLIENTE recebeu. Endereço
/// de push de aparelho da equipe misturado ali poluiria justamente a tela que precisa estar limpa, e
/// herdaria um retry de 30 min que para push é errado (ver <c>EnviadorDeWebPush</c>). A
/// <c>Notification</c> já é a linha por pessoa, com título, corpo e link prontos — faltava só o
/// carimbo.
/// </para>
///
/// <para>
/// <b>Sem par VAPID no ambiente o worker nem entra no laço</b>: zero consulta ao banco, zero carimbo,
/// e o sino segue como sempre foi.
/// </para>
/// </summary>
public sealed class PushWorker : BackgroundService
{
    /// <summary>
    /// 10 s. O aviso de oficina vive de ser imediato; o tique é barato porque o índice parcial de
    /// <c>notifications</c> só guarda o que ainda não foi tratado.
    /// </summary>
    private static readonly TimeSpan Tique = TimeSpan.FromSeconds(10);

    /// <summary>Mesma folga do OutboxWorker: deixa a API subir antes de consultar.</summary>
    private static readonly TimeSpan AtrasoInicial = TimeSpan.FromSeconds(20);

    /// <summary>
    /// Notificação mais velha que isto é carimbada SEM apitar. Depois de uma parada do worker (ou de
    /// um deploy no fim do expediente), a fila acumulada apitaria tudo de uma vez — dezenas de avisos
    /// sobre OS já fechadas, de madrugada. A alternativa (apitar tudo) é pior que a escolhida
    /// (carimbar em silêncio): o sino guarda a lista inteira, e é lá que a pessoa vê o que perdeu.
    /// </summary>
    public static readonly TimeSpan JanelaDeAviso = TimeSpan.FromMinutes(15);

    /// <summary>Teto por tenant por tique: um lote grande não pode segurar os outros tenants.</summary>
    public const int TamanhoDoLote = 100;

    private readonly IServiceScopeFactory _escopos;
    private readonly IConfiguration _cfg;
    private readonly ILogger<PushWorker> _log;

    public PushWorker(IServiceScopeFactory escopos, IConfiguration cfg, ILogger<PushWorker> log)
    {
        _escopos = escopos;
        _cfg = cfg;
        _log = log;
    }

    /// <summary>
    /// Vale apitar por esta notificação? Pura, para o teste cobrir os três casos sem banco.
    ///
    /// <para>
    /// Já lida = não: a pessoa viu pelo sino em outra aba nos segundos entre o commit e o tique, e
    /// apitar depois disso é o tipo de ruído que faz desligar a permissão.
    /// </para>
    /// </summary>
    public static bool ValeApitar(DateTime criadaEm, DateTime? lidaEm, DateTime agora) =>
        lidaEm is null && agora - criadaEm <= JanelaDeAviso;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!_cfg.GetValue("Workers:Enabled", true))
        {
            _log.LogInformation("PushWorker desligado (Workers:Enabled=false).");
            return;
        }

        try { await Task.Delay(AtrasoInicial, stoppingToken); }
        catch (OperationCanceledException) { return; }

        using var timer = new PeriodicTimer(Tique);
        do
        {
            try { await RodarTiqueAsync(stoppingToken); }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { return; }
            catch (Exception ex) { _log.LogError(ex, "Falha no tique do PushWorker."); }
        }
        while (await AguardarAsync(timer, stoppingToken));
    }

    private static async Task<bool> AguardarAsync(PeriodicTimer timer, CancellationToken ct)
    {
        try { return await timer.WaitForNextTickAsync(ct); }
        catch (OperationCanceledException) { return false; }
    }

    private async Task RodarTiqueAsync(CancellationToken ct)
    {
        List<Guid> tenants;
        using (var escopo = _escopos.CreateScope())
        {
            // Sem VAPID não há o que fazer, e o carimbo também não deve ser dado: no dia em que a
            // chave for configurada, as notificações que nasceram nos últimos 15 min ainda apitam.
            if (!escopo.ServiceProvider.GetRequiredService<IEnviadorDeWebPush>().Configurado) return;

            var db = escopo.ServiceProvider.GetRequiredService<AppDbContext>();
            tenants = await db.Notifications.IgnoreQueryFilters()
                .Where(n => n.PushEnviadoEm == null)
                .Select(n => n.TenantId)
                .Distinct()
                .ToListAsync(ct);
        }

        foreach (var tenantId in tenants)
        {
            ct.ThrowIfCancellationRequested();
            await ProcessarTenantAsync(tenantId, ct);
        }
    }

    /// <summary>Um escopo por tenant, como o OutboxWorker: <c>CurrentTenant</c> recortado.</summary>
    public Task ProcessarTenantAsync(Guid tenantId, CancellationToken ct)
    {
        using var escopo = _escopos.CreateScope();
        var sp = escopo.ServiceProvider;
        sp.GetRequiredService<CurrentTenant>().Definir(tenantId);

        return ProcessarAsync(
            sp.GetRequiredService<AppDbContext>(),
            sp.GetRequiredService<IEnviadorDeWebPush>(),
            tenantId, DateTime.UtcNow, _log, ct);
    }

    /// <summary>
    /// O laço em si, sem contêiner nenhum: recebe o <c>db</c>, o enviador e o relógio. É o que o teste
    /// exercita — montar escopo de DI num teste para conferir um carimbo seria ritual sem ganho, e
    /// <c>agora</c> como parâmetro é o que permite testar a janela de 15 min sem esperar 15 min.
    /// </summary>
    public static async Task ProcessarAsync(AppDbContext db, IEnviadorDeWebPush enviador, Guid tenantId,
        DateTime agora, ILogger log, CancellationToken ct)
    {
        if (!enviador.Configurado) return;

        var pendentes = await db.Notifications.IgnoreQueryFilters()
            .Where(n => n.TenantId == tenantId && n.PushEnviadoEm == null)
            .OrderBy(n => n.CreatedAt)
            .Take(TamanhoDoLote)
            .ToListAsync(ct);
        if (pendentes.Count == 0) return;

        // As inscrições dos usuários DESTE lote, de uma vez: um lote de 100 avisos para a mesma
        // recepção não pode virar 100 consultas.
        var usuarios = pendentes.Select(n => n.UserId).Distinct().ToList();
        var inscricoes = await db.PushSubscriptions.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId && usuarios.Contains(s.UserId) && s.DesativadaEm == null)
            .ToListAsync(ct);
        var porUsuario = inscricoes.GroupBy(s => s.UserId).ToDictionary(g => g.Key, g => g.ToList());

        foreach (var notificacao in pendentes)
        {
            ct.ThrowIfCancellationRequested();

            // O carimbo vem ANTES do envio, inclusive quando não vale apitar e quando não há aparelho
            // inscrito: é marca de "já passei por aqui". Carimbar depois deixaria a linha sendo
            // repescada a cada 10 s enquanto o serviço de push estivesse fora.
            notificacao.PushEnviadoEm = agora;

            if (!ValeApitar(notificacao.CreatedAt, notificacao.ReadAt, agora)) continue;
            if (!porUsuario.TryGetValue(notificacao.UserId, out var aparelhos)) continue;

            var carga = CargaDePush.De(notificacao);
            foreach (var aparelho in aparelhos)
                await EnviarAsync(enviador, aparelho, carga, log, ct);
        }

        await db.SaveChangesAsync(ct);
    }

    private static async Task EnviarAsync(IEnviadorDeWebPush enviador, PushSubscription aparelho, CargaDePush carga,
        ILogger log, CancellationToken ct)
    {
        var resultado = await enviador.EnviarAsync(aparelho, carga, ct);

        if (resultado.Ok)
        {
            aparelho.UltimoEnvioEm = DateTime.UtcNow;
            aparelho.UltimoErro = null;
            return;
        }

        aparelho.UltimoErro = resultado.Erro;

        if (resultado.InscricaoMorta)
        {
            aparelho.DesativadaEm = DateTime.UtcNow;
            log.LogInformation("Inscrição de push {Id} do usuário {UserId} desativada: {Erro}",
                aparelho.Id, aparelho.UserId, resultado.Erro);
            return;
        }

        // Falha transitória: a inscrição FICA ativa e o próximo aviso tenta de novo. Não há retry
        // deste aviso — ver `EnviadorDeWebPush`.
        log.LogWarning("Push para a inscrição {Id} falhou ({Status}): {Erro}",
            aparelho.Id, resultado.Status, resultado.Erro);
    }
}
