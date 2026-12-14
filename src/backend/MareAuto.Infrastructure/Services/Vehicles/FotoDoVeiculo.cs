using MareAuto.Domain.Entities;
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

    /// <summary>
    /// Painel e avaria são ÚLTIMO RECURSO como retrato — não mais proibidos.
    ///
    /// <para>
    /// Eram excluídos, e isso deixava carro COM foto aparecendo com a silhueta do modelo. O dono,
    /// em 13/12/2026: <i>"tem foto que eu enviei, mas continua mostrando a ilustração do modelo.
    /// Quero que mostre a foto real quando tem, seja da entrada ou de onde for, qualquer foto que o
    /// veículo tenha"</i>. Uma foto de painel é um retrato ruim; uma ilustração genérica da
    /// Wikipedia é pior, porque não é nem o carro dele.
    /// </para>
    /// </summary>
    public static bool Elegivel(PhotoSlot? slot) => slot is not PhotoSlot.Dashboard and not PhotoSlot.Damage;

    /// <summary>Posição na <see cref="Preferencia"/>; sem ângulo (ou <c>Other</c>) vai para o fim.</summary>
    public static int Posto(PhotoSlot? slot)
    {
        if (slot is null) return Preferencia.Length;
        var i = Array.IndexOf(Preferencia, slot.Value);
        return i < 0 ? Preferencia.Length : i;
    }

    /// <summary>
    /// A foto que representa o carro, ou <c>null</c> quando não há foto nenhuma.
    ///
    /// <para>
    /// <b>A ordem, e por que ela é assim.</b> Até 13/12/2026 só entrava foto de CHECK-IN, e o
    /// desempate era "a OS mais recente, melhor ângulo dela". Carro fotografado só durante o
    /// serviço ficava com a ilustração do modelo — foto existia, e a tela dizia que não.
    /// </para>
    ///
    /// <list type="number">
    ///   <item><b>Exterior antes de painel/avaria.</b> O retrato serve para RECONHECER o carro na
    ///         lista; um close de painel não identifica nada. Mas painel ainda ganha de ilustração
    ///         genérica, então ele entra como último recurso em vez de ficar de fora.</item>
    ///   <item><b>Check-in antes das outras etapas.</b> É a foto feita de propósito para registrar
    ///         o carro inteiro, nos quatro cantos — nasceu para ser esta imagem.</item>
    ///   <item><b>A OS mais recente.</b> Esta regra é mais velha que as outras e continua valendo:
    ///         o carro muda — repintura, amassado, adesivo —, e retrato velho em ângulo bonito é
    ///         pior que retrato novo em ângulo torto. Ela vem DEPOIS das duas de cima, não antes:
    ///         um painel de ontem não ganha de uma lateral do mês passado.</item>
    ///   <item><b>Ângulo, pela <see cref="Preferencia"/>, dentro daquela OS.</b> Três quartos da
    ///         frente identifica um carro melhor que qualquer outro enquadramento.</item>
    ///   <item><b>Mais recente, como desempate final.</b></item>
    /// </list>
    /// </summary>
    public static Candidata? Melhor(IEnumerable<Candidata> candidatas)
    {
        // `Kind == Photo` explícito, e não só confiando em quem consultou: desde 13/12/2026 a ficha
        // do veículo mostra VÍDEO junto das fotos, e a mesma `Candidata` passa a carregar os dois.
        // Um vídeo virando o retrato deixaria a lista de veículos com um quadro preto no lugar da
        // miniatura — e ninguém entenderia por quê.
        var fotos = candidatas
            .Where(c => c.Kind == AttachmentKind.Photo && !string.IsNullOrWhiteSpace(c.Chave))
            .ToList();

        if (fotos.Count == 0) return null;

        // Quando cada OS foi fotografada pela última vez. É por este valor que a OS mais recente
        // ganha como CONJUNTO — e não por foto solta, senão a última foto subida (que costuma ser
        // o odômetro, enviado depois dos quatro cantos) puxaria a escolha para ela.
        var ultimaDaOs = fotos
            .GroupBy(c => c.OsId)
            .ToDictionary(g => g.Key, g => g.Max(c => c.Quando));

        return fotos
            .OrderBy(c => Elegivel(c.Slot) ? 0 : 1)
            .ThenBy(c => c.Etapa == AttachmentStage.CheckIn ? 0 : 1)
            .ThenByDescending(c => ultimaDaOs[c.OsId])
            .ThenBy(c => Posto(c.Slot))
            .ThenByDescending(c => c.Quando)
            .First();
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
    /// GARANTE O RETRATO DOS VEÍCULOS QUE AINDA NÃO TÊM, em uma consulta só. Devolve quantos
    /// mudaram; quem chama decide se comita.
    ///
    /// <para>
    /// <b>Por que isto existe.</b> O retrato é um campo GRAVADO no veículo, e só era recalculado
    /// quando alguém subia foto numa OS. Quando a regra de escolha mudou em 13/12/2026 — passou a
    /// valer foto de qualquer etapa, e não só de check-in —, os carros já cadastrados continuariam
    /// com o campo vazio para sempre, mostrando a ilustração do modelo apesar de terem foto. Uma
    /// migração resolveria uma vez; isto resolve sempre, inclusive para a próxima mudança de regra.
    /// </para>
    ///
    /// <para>
    /// Só toca em quem está SEM retrato e sem escolha manual: carro que já tem imagem não é
    /// revisitado, então a lista não fica trocando de foto sozinha a cada abertura.
    /// </para>
    /// </summary>
    public static async Task<int> GarantirAsync(AppDbContext db, IReadOnlyCollection<Vehicle> veiculos,
        CancellationToken ct = default)
    {
        var semFoto = veiculos
            .Where(v => string.IsNullOrWhiteSpace(v.PhotoStorageKey) && !v.PreviewImageOverridden)
            .ToList();
        if (semFoto.Count == 0) return 0;

        var ids = semFoto.Select(v => v.Id).ToList();

        var brutas = await (
                from a in db.Attachments.AsNoTracking()
                join o in db.ServiceOrders.AsNoTracking() on a.ServiceOrderId equals o.Id
                where ids.Contains(o.VehicleId)
                      && a.DeletedAt == null
                      && a.Kind == AttachmentKind.Photo
                      && a.UploadStatus == UploadStatus.Uploaded
                      && a.StorageKey != ""
                select new { o.VehicleId, a.Id, a.StorageKey, a.Slot, a.Stage, OsId = o.Id, o.Number, Quando = a.TakenAt ?? a.CreatedAt })
            .ToListAsync(ct);

        if (brutas.Count == 0) return 0;

        var porVeiculo = brutas
            .GroupBy(x => x.VehicleId)
            .ToDictionary(
                g => g.Key,
                g => Melhor(g.Select(x => new Candidata(x.Id, x.StorageKey, x.Slot, x.OsId, x.Number, x.Quando,
                    AttachmentKind.Photo, x.Stage))));

        // AS INSTÂNCIAS QUE CHEGAM AQUI PODEM SER `AsNoTracking` — a lista de veículos lê assim, e
        // deve continuar lendo: rastrear uma página inteira para gravar em dois carros seria caro
        // em toda abertura da tela. Então as entidades rastreadas são carregadas à parte, só para
        // os que faltam (quase sempre nenhum depois da primeira passada), e o valor é copiado
        // TAMBÉM para a instância de leitura — senão a gravação aconteceria e a resposta desta
        // mesma requisição ainda sairia com a silhueta.
        var achou = porVeiculo.Where(kv => kv.Value is not null).ToDictionary(kv => kv.Key, kv => kv.Value!.Value);
        if (achou.Count == 0) return 0;

        var rastreados = await db.Vehicles.Where(v => achou.Keys.Contains(v.Id)).ToListAsync(ct);

        foreach (var veiculo in rastreados)
        {
            var melhor = achou[veiculo.Id];
            veiculo.PhotoStorageKey = melhor.Chave;
            veiculo.PhotoAttachmentId = melhor.AnexoId;
            veiculo.PhotoTakenAt = melhor.Quando;
        }

        foreach (var leitura in semFoto)
        {
            if (!achou.TryGetValue(leitura.Id, out var melhor)) continue;
            leitura.PhotoStorageKey = melhor.Chave;
            leitura.PhotoAttachmentId = melhor.AnexoId;
            leitura.PhotoTakenAt = melhor.Quando;
        }

        return rastreados.Count;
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
                      && a.UploadStatus == UploadStatus.Uploaded
                      && a.StorageKey != ""
                orderby (a.TakenAt ?? a.CreatedAt) descending
                select new { a.Id, a.StorageKey, a.Slot, a.Stage, OsId = o.Id, o.Number, Quando = a.TakenAt ?? a.CreatedAt })
            .Take(limite)
            .ToListAsync(ct);

        return brutas
            .Select(x => new Candidata(x.Id, x.StorageKey, x.Slot, x.OsId, x.Number, x.Quando, AttachmentKind.Photo, x.Stage))
            .ToList();
    }
}
