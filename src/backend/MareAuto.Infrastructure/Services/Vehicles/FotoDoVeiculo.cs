using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Vehicles;

/// <summary>
/// Qual foto REAL representa este carro na ficha, na lista e para o cliente (VEI-09).
///
/// A oficina já tira quatro fotos de canto em toda entrada (OS-03). Elas ficavam penduradas só na
/// OS: a ficha do veículo mostrava a foto do MODELO vinda da Wikipedia — outro ano, outra cor, às
/// vezes outra geração — e o cliente via essa foto genérica no orçamento público, enquanto as fotos
/// do carro dele estavam no mesmo sistema, a um clique. Aqui é onde isso vira a foto do carro.
///
/// DUAS REGRAS, nesta ordem:
/// 1. a ENTRADA mais recente manda — o carro envelhece na ficha junto com o carro de verdade;
/// 2. dentro dela, o melhor ÂNGULO manda (<see cref="Preferencia"/>) — e não a última foto enviada,
///    senão a foto do carro seria qualquer coisa que o celular mandou por último.
///
/// O que NUNCA vira retrato: o painel (é o odômetro, prova do km) e a foto de avaria (um amassado
/// em close não identifica carro nenhum). Foto sem ângulo declarado entra por último: é foto de
/// entrada, provavelmente do carro, mas ninguém disse de quê.
/// </summary>
public static class FotoDoVeiculo
{
    /// <summary>
    /// Quantas fotos recentes a consulta traz antes de escolher. Com cinco fotos por entrada, dá
    /// umas oito entradas — e o que decide é a mais nova, então ler mais não mudaria a escolha.
    /// </summary>
    public const int LimiteDeCandidatas = 40;

    /// <summary>
    /// Ordem de preferência do ângulo, igual à que o wizard sugere: os cantos dianteiros primeiro
    /// (três quartos da frente é o retrato que identifica um carro), depois a frente reta, depois a
    /// traseira e as laterais. Quem não está aqui fica atrás de todo mundo.
    /// </summary>
    public static readonly PhotoSlot[] Preferencia =
    [
        PhotoSlot.FrontLeft, PhotoSlot.FrontRight, PhotoSlot.Front,
        PhotoSlot.RearRight, PhotoSlot.RearLeft, PhotoSlot.Rear,
        PhotoSlot.Right, PhotoSlot.Left,
    ];

    /// <summary>Uma foto de entrada e o que se precisa saber dela para escolher.</summary>
    public readonly record struct Candidata(Guid AnexoId, string Chave, PhotoSlot? Slot, Guid OsId, int OsNumero,
        DateTime Quando, AttachmentKind Kind = AttachmentKind.Photo, AttachmentStage? Etapa = null);

    /// <summary>Painel e avaria nunca viram retrato do carro.</summary>
    public static bool Elegivel(PhotoSlot? slot) => slot is not PhotoSlot.Dashboard and not PhotoSlot.Damage;

    /// <summary>Posição na <see cref="Preferencia"/>; sem ângulo (ou <c>Other</c>) vai para o fim.</summary>
    public static int Posto(PhotoSlot? slot)
    {
        if (slot is null) return Preferencia.Length;
        var i = Array.IndexOf(Preferencia, slot.Value);
        return i < 0 ? Preferencia.Length : i;
    }

    /// <summary>A foto que representa o carro, ou <c>null</c> quando nenhuma candidata serve.</summary>
    public static Candidata? Melhor(IEnumerable<Candidata> candidatas)
    {
        // `Kind == Photo` explícito, e não só confiando em quem consultou: desde 13/12/2026 a ficha
        // do veículo mostra VÍDEO junto das fotos, e a mesma `Candidata` passa a carregar os dois.
        // Um vídeo virando o retrato do carro deixaria a lista de veículos com um quadro preto no
        // lugar da miniatura — e ninguém entenderia por quê.
        var elegiveis = candidatas
            .Where(c => c.Kind == AttachmentKind.Photo && Elegivel(c.Slot) && !string.IsNullOrWhiteSpace(c.Chave))
            .ToList();
        if (elegiveis.Count == 0) return null;

        var ultimaEntrada = elegiveis
            .GroupBy(c => c.OsId)
            .OrderByDescending(g => g.Max(c => c.Quando))
            .First();

        return ultimaEntrada.OrderBy(c => Posto(c.Slot)).ThenByDescending(c => c.Quando).First();
    }

    /// <summary>
    /// Relê as fotos de entrada do veículo e grava a escolhida nele. Devolve <c>true</c> quando a
    /// foto MUDOU — é o que diz ao endpoint se vale um segundo commit.
    ///
    /// Não salva: quem chama decide quando gravar, porque isso roda dentro de uma requisição que já
    /// tem a sua própria unidade de trabalho.
    /// </summary>
    public static async Task<bool> RecalcularAsync(AppDbContext db, Guid tenantId, Guid veiculoId,
        CancellationToken ct = default)
    {
        var veiculo = await db.Vehicles.FirstOrDefaultAsync(v => v.Id == veiculoId && v.TenantId == tenantId, ct);
        if (veiculo is null) return false;

        // Imagem trocada à mão não é mexida (VEI-08): alguém escolheu aquela foto, e a próxima
        // entrada não desfaz escolha de gente.
        if (veiculo.PreviewImageOverridden) return false;

        var candidatas = await CandidatasAsync(db, veiculoId, LimiteDeCandidatas, ct);
        var melhor = Melhor(candidatas);

        var antes = (veiculo.PhotoStorageKey, veiculo.PhotoAttachmentId);
        veiculo.PhotoStorageKey = melhor?.Chave;
        veiculo.PhotoAttachmentId = melhor?.AnexoId;
        veiculo.PhotoTakenAt = melhor?.Quando;

        return antes != (veiculo.PhotoStorageKey, veiculo.PhotoAttachmentId);
    }

    /// <summary>
    /// As fotos de entrada do carro, da mais nova para a mais velha. É a mesma leitura que a faixa
    /// de fotos da ficha usa — por isso o limite é parâmetro.
    ///
    /// <c>DeletedAt</c> entra à mão: o filtro global do contexto é só de tenant, e foto removida que
    /// voltasse como retrato do carro seria exatamente o bug que o soft delete existe para evitar.
    /// </summary>
    /// <summary>
    /// A MÍDIA DA FICHA DO CARRO: as fotos de entrada (como sempre) <b>mais os vídeos de qualquer
    /// etapa</b>, da mais nova para a mais velha.
    ///
    /// <para>
    /// Pedido do dono em 13/12/2026, junto com a troca da aba "Fotos" por "Mídia". A regra de etapa
    /// é diferente de propósito: foto da entrada é o registro do estado em que o carro chegou, e
    /// por isso a faixa sempre foi só de <c>CheckIn</c>. Vídeo quase nunca é da entrada — é da
    /// EXECUÇÃO, o barulho, o vazamento, a peça gasta. Filtrá-lo por <c>CheckIn</c> faria a ficha
    /// prometer vídeo e não mostrar nenhum.
    /// </para>
    ///
    /// <para>
    /// Separada de <see cref="CandidatasAsync"/>, que continua existindo e continua só de foto de
    /// entrada: é dela que sai o RETRATO do carro, e aquela escolha não pode mudar por causa desta.
    /// </para>
    /// </summary>
    public static async Task<List<Candidata>> MidiaDaFichaAsync(AppDbContext db, Guid veiculoId, int limite,
        CancellationToken ct = default)
    {
        var brutas = await (
                from a in db.Attachments.AsNoTracking()
                join o in db.ServiceOrders.AsNoTracking() on a.ServiceOrderId equals o.Id
                where o.VehicleId == veiculoId
                      && a.DeletedAt == null
                      && (a.Kind == AttachmentKind.Video
                          || (a.Kind == AttachmentKind.Photo && a.Stage == AttachmentStage.CheckIn))
                      && a.UploadStatus == UploadStatus.Uploaded
                      && a.StorageKey != ""
                orderby (a.TakenAt ?? a.CreatedAt) descending
                select new { a.Id, a.StorageKey, a.Slot, a.Kind, a.Stage, OsId = o.Id, o.Number, Quando = a.TakenAt ?? a.CreatedAt })
            .Take(limite)
            .ToListAsync(ct);

        return brutas
            .Select(x => new Candidata(x.Id, x.StorageKey, x.Slot, x.OsId, x.Number, x.Quando, x.Kind, x.Stage))
            .ToList();
    }

    public static async Task<List<Candidata>> CandidatasAsync(AppDbContext db, Guid veiculoId, int limite,
        CancellationToken ct = default)
    {
        var brutas = await (
                from a in db.Attachments.AsNoTracking()
                join o in db.ServiceOrders.AsNoTracking() on a.ServiceOrderId equals o.Id
                where o.VehicleId == veiculoId
                      && a.DeletedAt == null
                      && a.Kind == AttachmentKind.Photo
                      && a.Stage == AttachmentStage.CheckIn
                      && a.UploadStatus == UploadStatus.Uploaded
                      && a.StorageKey != ""
                orderby (a.TakenAt ?? a.CreatedAt) descending
                select new { a.Id, a.StorageKey, a.Slot, OsId = o.Id, o.Number, Quando = a.TakenAt ?? a.CreatedAt })
            .Take(limite)
            .ToListAsync(ct);

        return brutas.Select(x => new Candidata(x.Id, x.StorageKey, x.Slot, x.OsId, x.Number, x.Quando)).ToList();
    }
}
