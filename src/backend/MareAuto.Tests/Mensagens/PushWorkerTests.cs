using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Push;
using MareAuto.Infrastructure.Workers;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// O <c>PushWorker</c>: quem apita, quem não apita e o que acontece com a inscrição quando o serviço
/// de push responde que ela morreu.
/// </summary>
public sealed class PushWorkerTests : MensagensTestBase
{
    /// <summary>Enviador de mentira: guarda o que foi pedido e devolve o resultado combinado.</summary>
    private sealed class EnviadorFake : IEnviadorDeWebPush
    {
        public bool Configurado { get; init; } = true;
        public Func<PushSubscription, ResultadoDePush> Responder { get; init; } = _ => ResultadoDePush.Aceito(201);
        public List<(string Endpoint, CargaDePush Carga)> Enviados { get; } = [];

        public Task<ResultadoDePush> EnviarAsync(PushSubscription inscricao, CargaDePush carga, CancellationToken ct)
        {
            Enviados.Add((inscricao.Endpoint, carga));
            return Task.FromResult(Responder(inscricao));
        }
    }

    private Guid CriarAviso(AppDbContext db, Guid userId, DateTime? criadaEm = null, DateTime? lidaEm = null)
    {
        var n = new Notification
        {
            TenantId = TenantId,
            UserId = userId,
            EventKey = "service_order.ready",
            Title = "Veículo pronto",
            Body = "Fiesta ABC-1D23 liberado",
            Link = "/os/123",
            DedupeKey = $"k-{Guid.NewGuid():N}",
            Severity = NotificationSeverity.Info,
            ReadAt = lidaEm,
        };
        if (criadaEm is DateTime quando) n.CreatedAt = quando;
        db.Notifications.Add(n);
        db.SaveChanges();
        return n.Id;
    }

    private PushSubscription CriarInscricao(AppDbContext db, Guid userId, string endpoint, DateTime? desativadaEm = null)
    {
        var s = new PushSubscription
        {
            TenantId = TenantId,
            UserId = userId,
            Endpoint = endpoint,
            P256dh = "BCVxsr7N_eNgVRqvHtD0zTZsEc6-VV-JvLexhqUzORcxaOzi6-AYWXvTBHm4bjyPjs7Vd8pZGH6SRpkNtoIAiw4",
            Auth = "BTBZMqHH6r4Tts7J_aSIgg",
            DesativadaEm = desativadaEm,
        };
        db.PushSubscriptions.Add(s);
        db.SaveChanges();
        return s;
    }

    private Task Rodar(AppDbContext db, IEnviadorDeWebPush enviador, DateTime? agora = null) =>
        PushWorker.ProcessarAsync(db, enviador, TenantId, agora ?? DateTime.UtcNow, NullLogger.Instance, default);

    // ───────────────────────── a decisão pura ─────────────────────────

    [Fact]
    public void Vale_apitar_por_aviso_novo_e_nao_lido()
    {
        var agora = DateTime.UtcNow;

        Assert.True(PushWorker.ValeApitar(agora.AddSeconds(-10), null, agora));
    }

    [Fact]
    public void Nao_vale_apitar_por_aviso_que_a_pessoa_ja_leu()
    {
        var agora = DateTime.UtcNow;

        // Abriu o sino em outra aba nos segundos entre o commit e o tique: apitar agora é só ruído.
        Assert.False(PushWorker.ValeApitar(agora.AddSeconds(-10), agora.AddSeconds(-2), agora));
    }

    [Fact]
    public void Nao_vale_apitar_por_aviso_velho()
    {
        var agora = DateTime.UtcNow;

        // Worker parado e fila acumulada: o celular do mecânico não pode apitar 40 vezes de madrugada.
        Assert.False(PushWorker.ValeApitar(agora - PushWorker.JanelaDeAviso.Add(TimeSpan.FromMinutes(1)), null, agora));
    }

    // ───────────────────────── o laço ─────────────────────────

    [Fact]
    public async Task Manda_um_push_por_aparelho_inscrito_e_carimba_a_notificacao()
    {
        using var db = NovoDb();
        var userId = CriarUsuario(db, UserRole.Mechanic);
        CriarInscricao(db, userId, "https://fcm.googleapis.com/fcm/send/celular");
        CriarInscricao(db, userId, "https://fcm.googleapis.com/fcm/send/bancada");
        var avisoId = CriarAviso(db, userId);
        var enviador = new EnviadorFake();

        await Rodar(db, enviador);

        // Dois aparelhos da MESMA pessoa: os dois precisam receber, senão o aviso chega só onde ela
        // não está.
        Assert.Equal(2, enviador.Enviados.Count);
        Assert.Equal("Veículo pronto", enviador.Enviados[0].Carga.Titulo);
        Assert.Equal("/os/123", enviador.Enviados[0].Carga.Link);
        Assert.NotNull((await db.Notifications.IgnoreQueryFilters().FirstAsync(n => n.Id == avisoId)).PushEnviadoEm);
    }

    [Fact]
    public async Task Avisa_so_o_dono_da_notificacao()
    {
        using var db = NovoDb();
        var mecanico = CriarUsuario(db, UserRole.Mechanic);
        var recepcao = CriarUsuario(db, UserRole.Receptionist);
        CriarInscricao(db, mecanico, "https://fcm.googleapis.com/fcm/send/mecanico");
        CriarInscricao(db, recepcao, "https://fcm.googleapis.com/fcm/send/recepcao");
        CriarAviso(db, mecanico);
        var enviador = new EnviadorFake();

        await Rodar(db, enviador);

        Assert.Equal("https://fcm.googleapis.com/fcm/send/mecanico", Assert.Single(enviador.Enviados).Endpoint);
    }

    [Fact]
    public async Task Notificacao_sem_aparelho_inscrito_e_carimbada_sem_push()
    {
        using var db = NovoDb();
        var userId = CriarUsuario(db, UserRole.Owner);
        var avisoId = CriarAviso(db, userId);
        var enviador = new EnviadorFake();

        await Rodar(db, enviador);

        Assert.Empty(enviador.Enviados);
        // Sem o carimbo a linha seria repescada a cada 10 s para sempre.
        Assert.NotNull((await db.Notifications.IgnoreQueryFilters().FirstAsync(n => n.Id == avisoId)).PushEnviadoEm);
    }

    [Fact]
    public async Task Notificacao_ja_lida_e_carimbada_sem_push()
    {
        using var db = NovoDb();
        var userId = CriarUsuario(db, UserRole.Owner);
        CriarInscricao(db, userId, "https://fcm.googleapis.com/fcm/send/x");
        var avisoId = CriarAviso(db, userId, lidaEm: DateTime.UtcNow);
        var enviador = new EnviadorFake();

        await Rodar(db, enviador);

        Assert.Empty(enviador.Enviados);
        Assert.NotNull((await db.Notifications.IgnoreQueryFilters().FirstAsync(n => n.Id == avisoId)).PushEnviadoEm);
    }

    [Fact]
    public async Task Notificacao_velha_e_carimbada_sem_push()
    {
        using var db = NovoDb();
        var userId = CriarUsuario(db, UserRole.Owner);
        CriarInscricao(db, userId, "https://fcm.googleapis.com/fcm/send/x");
        CriarAviso(db, userId, criadaEm: DateTime.UtcNow - PushWorker.JanelaDeAviso.Add(TimeSpan.FromHours(2)));
        var enviador = new EnviadorFake();

        await Rodar(db, enviador);

        Assert.Empty(enviador.Enviados);
    }

    [Fact]
    public async Task Inscricao_desativada_nao_recebe()
    {
        using var db = NovoDb();
        var userId = CriarUsuario(db, UserRole.Owner);
        CriarInscricao(db, userId, "https://fcm.googleapis.com/fcm/send/morta", desativadaEm: DateTime.UtcNow);
        CriarAviso(db, userId);
        var enviador = new EnviadorFake();

        await Rodar(db, enviador);

        Assert.Empty(enviador.Enviados);
    }

    [Fact]
    public async Task Resposta_410_desativa_a_inscricao()
    {
        using var db = NovoDb();
        var userId = CriarUsuario(db, UserRole.Owner);
        var inscricao = CriarInscricao(db, userId, "https://fcm.googleapis.com/fcm/send/apagada");
        CriarAviso(db, userId);
        var enviador = new EnviadorFake { Responder = _ => ResultadoDePush.Morta(410) };

        await Rodar(db, enviador);

        var depois = await db.PushSubscriptions.IgnoreQueryFilters().FirstAsync(s => s.Id == inscricao.Id);
        Assert.NotNull(depois.DesativadaEm);
        Assert.NotNull(depois.UltimoErro);
    }

    [Fact]
    public async Task Falha_passageira_nao_desativa_a_inscricao()
    {
        using var db = NovoDb();
        var userId = CriarUsuario(db, UserRole.Owner);
        var inscricao = CriarInscricao(db, userId, "https://fcm.googleapis.com/fcm/send/instavel");
        CriarAviso(db, userId);
        var enviador = new EnviadorFake { Responder = _ => ResultadoDePush.Falha(503, "HTTP 503") };

        await Rodar(db, enviador);

        // Um 503 do FCM não é motivo para deixar a pessoa sem aviso daqui para a frente: o erro fica
        // registrado, a inscrição continua de pé e o próximo aviso tenta de novo.
        var depois = await db.PushSubscriptions.IgnoreQueryFilters().FirstAsync(s => s.Id == inscricao.Id);
        Assert.Null(depois.DesativadaEm);
        Assert.Equal("HTTP 503", depois.UltimoErro);
    }

    [Fact]
    public async Task Envio_aceito_registra_a_data_e_limpa_o_erro_anterior()
    {
        using var db = NovoDb();
        var userId = CriarUsuario(db, UserRole.Owner);
        var inscricao = CriarInscricao(db, userId, "https://fcm.googleapis.com/fcm/send/ok");
        inscricao.UltimoErro = "HTTP 503";
        db.SaveChanges();
        CriarAviso(db, userId);

        await Rodar(db, new EnviadorFake());

        var depois = await db.PushSubscriptions.IgnoreQueryFilters().FirstAsync(s => s.Id == inscricao.Id);
        Assert.NotNull(depois.UltimoEnvioEm);
        Assert.Null(depois.UltimoErro);
    }

    [Fact]
    public async Task Sem_vapid_nada_e_enviado_e_nada_e_carimbado()
    {
        using var db = NovoDb();
        var userId = CriarUsuario(db, UserRole.Owner);
        CriarInscricao(db, userId, "https://fcm.googleapis.com/fcm/send/x");
        var avisoId = CriarAviso(db, userId);
        var enviador = new EnviadorFake { Configurado = false };

        await Rodar(db, enviador);

        Assert.Empty(enviador.Enviados);
        // O carimbo NÃO pode cair aqui: no dia em que a chave for configurada, o aviso recente ainda
        // deve apitar. Carimbar seria "fingir que mandou".
        Assert.Null((await db.Notifications.IgnoreQueryFilters().FirstAsync(n => n.Id == avisoId)).PushEnviadoEm);
    }

    [Fact]
    public async Task Rodar_duas_vezes_nao_apita_duas_vezes()
    {
        using var db = NovoDb();
        var userId = CriarUsuario(db, UserRole.Owner);
        CriarInscricao(db, userId, "https://fcm.googleapis.com/fcm/send/x");
        CriarAviso(db, userId);
        var enviador = new EnviadorFake();

        await Rodar(db, enviador);
        await Rodar(db, enviador);

        Assert.Single(enviador.Enviados);
    }
}
