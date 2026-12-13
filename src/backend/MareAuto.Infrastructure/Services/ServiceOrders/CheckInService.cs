using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Vehicles;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// Check-in completo (OS-04): o que a Nova entrada deixou pela metade. Guarda km e combustível,
/// as avarias no mapa de 18 zonas, os itens deixados no carro e o termo de entrada assinado.
///
/// <c>Concluir=true</c> é o que zera <c>ServiceOrder.CheckInIncomplete</c> — e é esse campo que os
/// gates <c>RequireFullCheckIn</c>/<c>RequireCheckInPhotos</c> consultam antes de deixar enviar o
/// orçamento (T11/T13). O checklist de entrada em si é do módulo <c>execucao</c>
/// (<c>ChecklistResult</c> com <c>ChecklistKind.CheckIn</c>).
/// </summary>
public sealed class CheckInService
{
    private readonly AppDbContext _db;
    private readonly IUnitOfWork _uow;
    private readonly IActivityLogger _log;
    private readonly AcceptanceService _aceites;
    private readonly AttachmentService _anexos;
    private readonly OsTermos _termos;
    private readonly MileageService? _km;
    private readonly IServiceOrderService? _os;

    /// <summary>
    /// <paramref name="os"/> serve só para montar o <c>OsContexto</c> do evento das fotos (OS-04).
    /// Opcional porque o resto do check-in não precisa dele — sem a porta, as fotos não são avisadas
    /// e o check-in continua funcionando.
    /// </summary>
    public CheckInService(AppDbContext db, IUnitOfWork uow, IActivityLogger log, AcceptanceService aceites,
        AttachmentService anexos, OsTermos termos, MileageService? km = null, IServiceOrderService? os = null)
    {
        _db = db;
        _uow = uow;
        _log = log;
        _aceites = aceites;
        _anexos = anexos;
        _termos = termos;
        _km = km;
        _os = os;
    }

    /// <summary>Uma avaria marcada no mapa.</summary>
    /// <param name="Zona">Código de uma das 18 zonas (DOMINIO §2.6).</param>
    /// <param name="Tipo">Risco, amassado, trincado…</param>
    /// <param name="Severidade">Leve, média, grave.</param>
    /// <param name="Descricao">Observação livre.</param>
    /// <param name="PreExistente">Já estava no carro na entrada (padrão).</param>
    /// <param name="AnexoId">Foto da avaria.</param>
    public sealed record AvariaInformada(string Zona, DamageType Tipo, DamageSeverity Severidade,
        string? Descricao = null, bool PreExistente = true, Guid? AnexoId = null);

    /// <summary>Check-in a gravar (PUT de API §7).</summary>
    public sealed record PedidoDeCheckIn(
        Guid TenantId,
        Guid OsId,
        int? Km = null,
        short? Combustivel = null,
        string? ItensDeixados = null,
        string? Observacoes = null,
        bool? ClientePresente = null,
        IReadOnlyList<AvariaInformada>? Avarias = null,
        bool Concluir = false,
        bool CorrigirKm = false,
        Guid? AtorId = null,
        string? AtorNome = null);

    /// <summary>Check-in como está hoje, para a tela abrir preenchida.</summary>
    public sealed record CheckInAtual(
        Guid? InspecaoId,
        int? Km,
        short? Combustivel,
        string? ItensDeixados,
        string? Observacoes,
        bool ClientePresente,
        bool Concluido,
        DateTime? ConcluidoEm,
        IReadOnlyList<VehicleDamage> Avarias,
        IReadOnlyList<Attachment> Fotos,
        AcceptanceRecord? Aceite,
        string TermoTexto,
        int FotosMinimas,
        bool ExigeFotos,
        bool ExigeCheckInCompleto);

    public async Task<CheckInAtual?> ObterAsync(Guid tenantId, Guid osId, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.AsNoTracking().FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return null;

        var inspecao = await _db.CheckInInspections.AsNoTracking().FirstOrDefaultAsync(i => i.ServiceOrderId == osId, ct);
        var avarias = inspecao is null
            ? []
            : await _db.VehicleDamages.AsNoTracking().Where(d => d.InspectionId == inspecao.Id).ToListAsync(ct);
        var fotos = await _anexos.DaOsAsync(tenantId, osId, ct);
        var aceite = (await _aceites.DaOsAsync(tenantId, osId, ct, AcceptanceKind.CheckIn)).FirstOrDefault();
        var settings = await SettingsAsync(tenantId, ct);

        return new CheckInAtual(
            inspecao?.Id,
            inspecao?.Mileage ?? os.MileageIn,
            inspecao?.FuelLevel ?? os.FuelLevelIn,
            os.ItemsLeftInVehicle,
            inspecao?.GeneralNotes,
            inspecao?.CustomerPresent ?? true,
            inspecao?.CompletedAt is not null && !os.CheckInIncomplete,
            inspecao?.CompletedAt,
            avarias,
            fotos.Where(f => f.Stage == AttachmentStage.CheckIn).ToList(),
            aceite,
            await _termos.TermoDeEntradaAsync(os, ct),
            settings.MinCheckInPhotos,
            settings.RequireCheckInPhotos,
            settings.RequireFullCheckIn);
    }

    /// <summary>
    /// Grava (ou completa) o check-in. Com <c>Concluir=true</c> confere os gates da oficina antes de
    /// marcar como completo: fotos mínimas quando <c>RequireCheckInPhotos</c> está ligado.
    /// </summary>
    public async Task<(CheckInInspection? Inspecao, IReadOnlyList<string> Avisos, OsErro? Erro)> SalvarAsync(
        PedidoDeCheckIn pedido, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return (null, [], new OsErro(CodigosDeErro.NaoEncontrado, "OS não encontrada."));
        if (os.Status is ServiceOrderStatus.Cancelled)
            return (null, [], new OsErro(CodigosDeErro.TransicaoInvalida, "Esta OS está cancelada."));

        var avisos = new List<string>();
        var settings = await SettingsAsync(pedido.TenantId, ct);

        var inspecao = await _db.CheckInInspections.FirstOrDefaultAsync(i => i.ServiceOrderId == os.Id, ct);
        if (inspecao is null)
        {
            inspecao = new CheckInInspection
            {
                TenantId = os.TenantId,
                ServiceOrderId = os.Id,
                Mileage = pedido.Km ?? os.MileageIn ?? 0,
                FuelLevel = pedido.Combustivel ?? os.FuelLevelIn ?? 4,
                PerformedById = pedido.AtorId,
                PerformedAt = DateTime.UtcNow,
                CustomerPresent = pedido.ClientePresente ?? true,
            };
            _db.CheckInInspections.Add(inspecao);
        }

        if (pedido.Km is { } km)
        {
            inspecao.Mileage = km;
            os.MileageIn = km;

            var veiculo = await _db.Vehicles.FirstOrDefaultAsync(v => v.Id == os.VehicleId && v.TenantId == os.TenantId, ct);
            if (veiculo is not null && _km is not null)
            {
                var r = await _km.RegistrarAsync(veiculo, km, MileageSource.CheckIn, pedido.AtorId,
                    correcao: pedido.CorrigirKm, motivoCorrecao: "Check-in da OS", osId: os.Id, ct: ct);
                if (!r.Gravado && r.Aviso is not null) avisos.Add(r.Aviso);
            }
        }

        if (pedido.Combustivel is { } combustivel)
        {
            var nivel = (short)Math.Clamp((int)combustivel, 0, 8);
            inspecao.FuelLevel = nivel;
            os.FuelLevelIn = nivel;
        }

        if (pedido.Observacoes is not null) inspecao.GeneralNotes = Corta(pedido.Observacoes, 2000);
        if (pedido.ClientePresente is { } presente) inspecao.CustomerPresent = presente;
        if (pedido.ItensDeixados is not null) os.ItemsLeftInVehicle = Corta(pedido.ItensDeixados, 1000);

        // Avarias são substituídas por completo: a tela manda o mapa inteiro a cada gravação.
        if (pedido.Avarias is not null)
        {
            var zonaInvalida = pedido.Avarias.FirstOrDefault(a => !VehicleDamage.ZonaValida(a.Zona));
            if (zonaInvalida is not null)
                return (null, avisos, new OsErro(CodigosDeErro.Validacao,
                    $"Zona de avaria desconhecida: {zonaInvalida.Zona}."));

            // SaveChanges antes de apagar/recriar: a inspeção pode ter acabado de nascer e as avarias
            // precisam do Id dela.
            await _db.SaveChangesAsync(ct);

            var antigas = await _db.VehicleDamages.Where(d => d.InspectionId == inspecao.Id).ToListAsync(ct);
            _db.VehicleDamages.RemoveRange(antigas);

            foreach (var a in pedido.Avarias)
                _db.VehicleDamages.Add(new VehicleDamage
                {
                    TenantId = os.TenantId,
                    InspectionId = inspecao.Id,
                    Zone = a.Zona,
                    DamageType = a.Tipo,
                    Severity = a.Severidade,
                    Description = Corta(a.Descricao, 300),
                    PreExisting = a.PreExistente,
                    AttachmentId = a.AnexoId,
                });
        }

        if (pedido.Concluir)
        {
            if (settings.RequireCheckInPhotos)
            {
                var fotos = await _db.Attachments.CountAsync(a =>
                    a.ServiceOrderId == os.Id && a.Stage == AttachmentStage.CheckIn && a.Kind == AttachmentKind.Photo
                    && a.DeletedAt == null && a.UploadStatus != UploadStatus.Failed, ct);
                if (fotos < settings.MinCheckInPhotos)
                    return (null, avisos, new OsErro(CodigosDeErro.FotosMinimas,
                        $"Esta oficina pede {settings.MinCheckInPhotos} fotos na entrada; há {fotos}."));
            }

            inspecao.CompletedAt = DateTime.UtcNow;
            os.CheckInIncomplete = false;

            // OS-04: as fotos da entrada vão para o cliente. UMA foto, não todas — cada mídia é uma
            // mensagem de WhatsApp, e seis mensagens seguidas no mesmo número é o caminho mais curto
            // para a Meta bloquear o chip da oficina. O texto leva o link público, onde estão todas.
            await AvisarFotosDaEntradaAsync(os, pedido.AtorId, ct);
        }

        _log.Log(os.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário", OsEventKeys.EntidadeOs, os.Id,
            pedido.Concluir ? "checkin.concluido" : "checkin.salvo",
            new { km = pedido.Km, combustivel = pedido.Combustivel, avarias = pedido.Avarias?.Count ?? 0, concluir = pedido.Concluir });

        await _uow.CommitAsync(ct);
        return (inspecao, avisos, null);
    }

    /// <summary>
    /// Termo de entrada aceito (<c>POST /api/os/{id}/checkin/aceite</c>): grava o
    /// <see cref="AcceptanceRecord"/> <c>CheckIn</c> com o texto exato e o consentimento de marketing.
    /// </summary>
    public async Task<(AcceptanceRecord? Aceite, OsErro? Erro)> RegistrarAceiteAsync(
        Guid tenantId, Guid osId, string nomeAssinante, string? assinaturaBase64, bool consentimentoMarketing,
        AcceptanceMethod metodo, string? documento, string? vinculo, Guid? testemunhaId,
        string? ip, string? userAgent, Guid? atorId, string? atorNome, CancellationToken ct)
    {
        var os = await _db.ServiceOrders.FirstOrDefaultAsync(o => o.Id == osId && o.TenantId == tenantId, ct);
        if (os is null) return (null, new OsErro(CodigosDeErro.NaoEncontrado, "OS não encontrada."));

        var termo = await _termos.TermoDeEntradaAsync(os, ct);
        var (aceite, erro) = await _aceites.RegistrarAsync(new AcceptanceService.PedidoDeAceite(
            TenantId: tenantId,
            OsId: osId,
            Tipo: AcceptanceKind.CheckIn,
            Metodo: metodo,
            NomeAssinante: nomeAssinante,
            Documento: documento,
            Vinculo: vinculo,
            TestemunhaId: testemunhaId ?? atorId,
            Ip: ip,
            UserAgent: userAgent,
            TermoTexto: termo,
            ConteudoAceito: [$"km:{os.MileageIn}", $"combustivel:{os.FuelLevelIn}", $"itens:{os.ItemsLeftInVehicle}"],
            AssinaturaBase64: assinaturaBase64,
            ConsentimentoMarketing: consentimentoMarketing,
            AtorId: atorId,
            AtorNome: atorNome), ct);

        if (erro is not null) return (null, erro);

        await _uow.CommitAsync(ct);
        return (aceite, null);
    }

    /// <summary>
    /// Publica <c>service_order.checkin_photos</c> com a MELHOR foto da entrada (OS-04).
    ///
    /// Três decisões, e cada uma evita um problema concreto:
    ///
    /// 1. <b>Uma foto, não todas.</b> Cada mídia é uma mensagem; seis seguidas no mesmo número é o
    ///    caminho mais curto para a Meta bloquear o chip da oficina. O texto leva o link público,
    ///    onde o cliente vê o álbum inteiro.
    /// 2. <b>A frente do carro primeiro.</b> É a foto que o cliente reconhece como "meu carro"; um
    ///    close de risco na porta, fora de contexto, parece cobrança de avaria.
    /// 3. <b>Sem URL absoluta, vai só o texto.</b> O provedor de WhatsApp BUSCA a URL do servidor
    ///    dele: um caminho relativo (<c>/api/arquivos/…</c>, que é o que sai sem
    ///    <c>Storage:PublicBaseUrl</c>) não resolve, e a mensagem inteira falharia. Então degrada
    ///    para texto em vez de quebrar — e o aviso fica no log para quem configura.
    /// </summary>
    private async Task AvisarFotosDaEntradaAsync(ServiceOrder os, Guid? atorId, CancellationToken ct)
    {
        if (_os is null) return;

        var fotos = await _db.Attachments.AsNoTracking()
            .Where(a => a.TenantId == os.TenantId && a.ServiceOrderId == os.Id
                        && a.Stage == AttachmentStage.CheckIn && a.Kind == AttachmentKind.Photo
                        && a.DeletedAt == null && a.UploadStatus == UploadStatus.Uploaded
                        && a.StorageKey != "")
            .ToListAsync(ct);

        if (fotos.Count == 0) return;

        // Qual foto vai no WhatsApp do cliente: a dianteira em três quartos é a que mais parece "o
        // meu carro" para quem recebe — mostra frente e lateral de uma vez. Depois os outros cantos,
        // depois a frente reta (fotos antigas usam esse slot), e por último qualquer uma que não seja
        // de AVARIA: abrir a conversa com a foto de um amassado é péssima notícia sem contexto.
        var preferencia = new[]
        {
            PhotoSlot.FrontLeft, PhotoSlot.FrontRight, PhotoSlot.RearRight, PhotoSlot.RearLeft,
            PhotoSlot.Front, PhotoSlot.Rear, PhotoSlot.Left, PhotoSlot.Right,
        };

        var escolhida = preferencia.Select(slot => fotos.FirstOrDefault(f => f.Slot == slot)).FirstOrDefault(f => f is not null)
                        ?? fotos.FirstOrDefault(f => f.Slot != PhotoSlot.Damage)
                        ?? fotos[0];

        // TTL longo de propósito: a mensagem pode esperar a janela de envio (08h–20h) e ainda ter
        // três tentativas de retry. Com a URL assinada de 1 hora, a foto venceria antes de sair.
        var url = _anexos.Url(escolhida, ValidadeDaMidia);
        if (url is null || !url.StartsWith("http", StringComparison.OrdinalIgnoreCase))
        {
            _log.Log(os.TenantId, atorId, "Sistema", OsEventKeys.EntidadeOs, os.Id, "checkin.fotos_sem_url_publica",
                new { fotos = fotos.Count, dica = "Defina Storage:PublicBaseUrl para a foto sair no WhatsApp." });
            url = null;
        }

        var ctx = await _os.ContextoAsync(os.TenantId, os.Id, ct);
        if (ctx is null) return;

        _db.AddEvent(new ServiceOrderCheckInPhotosEvent(ctx, atorId, url, escolhida.FileName));
    }

    /// <summary>
    /// Validade da URL assinada da mídia: a de <see cref="AttachmentService.ValidadeDaMidia"/> — 7
    /// dias, como manda INTEGRACOES §8, o prazo que cobre a janela de envio, os retries e o cliente
    /// abrindo a foto no dia seguinte.
    /// </summary>
    private static readonly TimeSpan ValidadeDaMidia = AttachmentService.ValidadeDaMidia;

    private async Task<TenantSettings> SettingsAsync(Guid tenantId, CancellationToken ct) =>
        await _db.TenantSettings.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct)
        ?? new TenantSettings { TenantId = tenantId };

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
