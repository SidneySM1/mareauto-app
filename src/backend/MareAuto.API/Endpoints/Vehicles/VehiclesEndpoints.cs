using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Vehicles;
using MareAuto.Infrastructure.Services.Vehicles.PlateLookup;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Vehicles;

/// <summary>
/// <c>/api/vehicles</c> (API §5) — cadastro, ficha, km, status e a cascata FIPE que alimenta o wizard
/// de entrada. O prefixo fica em inglês por exigência de CONTEXTO §4.6 (as duas rotas de imagem são
/// citadas nominalmente lá e viram <c>&lt;img src&gt;</c> em páginas públicas).
///
/// Princípio que atravessa o módulo: NADA bloqueia a entrada do veículo. Sem provedor de placa, sem
/// FIPE no ar, sem imagem na Wikipedia, sem chassi — o veículo entra com o que houver.
/// </summary>
public sealed class VehiclesEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup(Rotas.Base).WithTags("Veiculos").RequireAuthorization();

        g.MapGet("/", Listar);
        g.MapGet("/por-placa/{placa}", PorPlaca);
        g.MapGet("/lookup/{placa}", Lookup).RequireRateLimiting(LimiteDeRequisicoes.LookupPlaca);

        // Cascata FIPE: literais antes de "/{id}" — o roteamento prefere segmento literal, mas o
        // id também é restrito a guid para não haver dúvida.
        g.MapGet("/fipe/marcas", Marcas);
        g.MapGet("/fipe/marcas/{marca}/modelos", Modelos);
        g.MapGet("/fipe/marcas/{marca}/modelos/{modelo}/anos", Anos);
        g.MapGet("/fipe/marcas/{marca}/modelos/{modelo}/anos/{ano}", VeiculoFipe);

        g.MapGet("/{id:guid}", Ficha);
        g.MapPost("/", Criar);
        g.MapPut("/{id:guid}", Atualizar);
        g.MapPatch("/{id:guid}/status", AlterarStatus);
        g.MapPatch("/{id:guid}/radar", AlterarRadar);
        g.MapPost("/{id:guid}/km", RegistrarKm);
        g.MapGet("/{id:guid}/km", HistoricoDeKm);
        g.MapPost("/{id:guid}/fipe/atualizar", AtualizarFipe);
        g.MapPost("/{id:guid}/imagem", TrocarImagem)
            .RequireRateLimiting(LimiteDeRequisicoes.Upload)
            .DisableAntiforgery();
    }

    // ───────────────────────── Lista e ficha ─────────────────────────

    /// <summary>
    /// Lista paginada (TELAS §3.15). Busca por placa (nos dois formatos), modelo, família, final do
    /// chassi, cor e nome do cliente (VEI-01).
    /// </summary>
    private static async Task<IResult> Listar(
        HttpContext ctx, AppDbContext db, LeitoresDeOutrosModulos leitores, IFileStorage storage, IUnitOfWork uow,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var p = Paginacao.Ler(ctx.Request);
        var query = db.Vehicles.AsNoTracking();

        if (Guid.TryParse(ctx.Request.Query["clienteId"], out var clienteId))
            query = query.Where(v => v.CustomerId == clienteId);

        if (Enum.TryParse<VehicleStatus>(ctx.Request.Query["status"], ignoreCase: true, out var status))
            query = query.Where(v => v.Status == status);
        else if (string.IsNullOrEmpty(ctx.Request.Query["status"]))
            query = query.Where(v => v.Status == VehicleStatus.Active);

        var buscaClientes = new List<Guid>();
        if (p.Q is { Length: > 0 })
        {
            var termo = Vehicle.NormalizarBusca(p.Q);
            var placaMercosul = Placa.ParaMercosul(p.Q);
            var placaAntiga = Placa.ParaAntiga(p.Q);

            // Busca por nome do cliente: resolve os ids antes (Customer é de outro módulo).
            buscaClientes = await leitores.IdsPorNomeAsync(tenantId, p.Q, ct);

            query = query.Where(v =>
                (v.SearchText != null && v.SearchText.Contains(termo))
                || (placaMercosul != null && v.Plate == placaMercosul)
                || (placaAntiga != null && v.Plate == placaAntiga)
                || buscaClientes.Contains(v.CustomerId));
        }

        var total = await query.CountAsync(ct);
        var itens = await query
            .OrderByDescending(v => v.MileageUpdatedAt ?? v.CreatedAt)
            .Aplicar(p)
            .ToListAsync(ct);

        var clientes = await leitores.ClientesAsync(tenantId, itens.Select(v => v.CustomerId).ToList(), ct);
        var visitas = await leitores.UltimasVisitasAsync(tenantId, itens.Select(v => v.Id).ToList(), ct);
        var telefoneCompleto = Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto);

        // CARRO COM FOTO NÃO PODE APARECER COM SILHUETA. O retrato é um campo gravado no veículo e
        // só era recalculado quando alguém subia foto numa OS — então todo carro anterior à regra
        // nova (qualquer etapa, não só check-in) continuaria com o campo vazio para sempre. Isto
        // completa quem está faltando, nesta página, numa consulta só, e grava.
        if (await FotoDoVeiculo.GarantirAsync(db, itens, ct) > 0) await uow.CommitAsync(ct);

        var fotosExtras = await FotosDaListaAsync(db, storage, itens, ct);

        var linhas = itens.Select(v =>
        {
            clientes.TryGetValue(v.CustomerId, out var cliente);
            return new VeiculoDaLista(
                VeiculoResumo.De(v, ImagemDoCarro.Url(storage, v)),
                Mapeamentos.Cliente(cliente, telefoneCompleto),
                visitas.TryGetValue(v.Id, out var visita) ? visita : null,
                v.Status,
                v.RadarExcluded,
                v.MileageUpdatedAt,
                ImagemDoCarro.Url(storage, v),
                fotosExtras.TryGetValue(v.Id, out var fotos) ? fotos : []);
        }).ToList();

        return Results.Ok(Paginacao.Montar(linhas, total, p));
    }

    /// <summary>
    /// Busca pela placa no wizard de entrada (VEI-02): achou → card "É este"; não achou → <c>204</c> e o
    /// wizard segue para a consulta de placa/FIPE. Casa os dois formatos da mesma placa.
    /// </summary>
    private static async Task<IResult> PorPlaca(
        string placa, HttpContext ctx, AppDbContext db, LeitoresDeOutrosModulos leitores, IFileStorage storage,
        CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var (normalizada, _, _) = Mapeamentos.LerPlaca(placa);
        if (normalizada is null) return Results.NoContent();

        var mercosul = Placa.ParaMercosul(normalizada);
        var antiga = Placa.ParaAntiga(normalizada);

        var veiculo = await db.Vehicles.AsNoTracking()
            .Where(v => v.Status == VehicleStatus.Active
                        && (v.Plate == normalizada || (mercosul != null && v.Plate == mercosul) || (antiga != null && v.Plate == antiga)))
            .FirstOrDefaultAsync(ct);
        if (veiculo is null) return Results.NoContent();

        var cliente = await leitores.ClienteAsync(tenantId, veiculo.CustomerId, ct);
        var osAberta = await leitores.OsAbertaAsync(tenantId, veiculo.Id, ct);

        return Results.Ok(new
        {
            veiculo = VeiculoResumo.De(veiculo, ImagemDoCarro.Url(storage, veiculo)),
            cliente = Mapeamentos.Cliente(cliente, Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto)),
            osAberta = osAberta is null ? null : new OsAbertaResumo(osAberta.Id, osAberta.Numero, osAberta.Status, RotuloDeStatus(osAberta.Status), osAberta.Prazo),
            ultimaVisita = await leitores.UltimaVisitaAsync(tenantId, veiculo.Id, ct),
        });
    }

    private static async Task<IResult> Ficha(
        Guid id, HttpContext ctx, AppDbContext db, LeitoresDeOutrosModulos leitores,
        IVehicleImageProvider imagens, IFileStorage storage, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Ver) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var v = await db.Vehicles.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return Erros.NotFound("Veículo não encontrado.");

        // Mesmo preenchimento da lista: carro com foto não pode mostrar a ilustração do modelo só
        // porque o retrato foi calculado sob uma regra antiga. Não faz nada quando já há retrato.
        if (await FotoDoVeiculo.GarantirAsync(db, [v], ct) > 0) await uow.CommitAsync(ct);

        var km = await db.VehicleMileageLogs.AsNoTracking()
            .Where(l => l.VehicleId == id)
            .OrderByDescending(l => l.RecordedAt)
            .Take(50)
            .ToListAsync(ct);

        var cliente = await leitores.ClienteAsync(tenantId, v.CustomerId, ct);
        var osAberta = await leitores.OsAbertaAsync(tenantId, id, ct);

        // A prévia já em cache aparece com fonte/título; sem cache a ficha mostra a silhueta e a
        // imagem chega pela rota anônima no primeiro <img src>.
        PreviaDoModelo? previa = null;
        var cache = await imagens.GetAsync(v.Brand, v.ModelFamily, v.ModelYear, ct);
        if (cache is not null)
            previa = new PreviaDoModelo(Rotas.Previa(v.Brand, v.ModelFamily, v.ModelYear)!, cache.Source, cache.Title);

        return Results.Ok(new VeiculoFicha(
            VeiculoResumo.De(v, ImagemDoCarro.Url(storage, v)),
            Mapeamentos.Cliente(cliente, Permissoes.Pode(ctx, Permissoes.Clientes.TelefoneCompleto)),
            new DadosTecnicos(v.Vin, v.Renavam, v.Category, v.Version, v.ModelYear, v.ManufactureYear,
                v.FuelType, v.Transmission, v.EngineInfo, v.HasTimingBelt, v.CurrentMileage),
            v.FipeCode is null && v.FipeValue is null && v.FipeBrandCode is null
                ? null
                : new FipeNoVeiculo(v.FipeCode, v.FipeValue, v.FipeReferenceMonth, v.FipeBrandCode, v.FipeModelCode, v.FipeYearCode),
            km.Select(Mapeamentos.Km).ToList(),
            v.AverageDailyKm,
            osAberta is null ? null : new OsAbertaResumo(osAberta.Id, osAberta.Numero, osAberta.Status, RotuloDeStatus(osAberta.Status), osAberta.Prazo),
            await leitores.UltimaVisitaAsync(tenantId, id, ct),
            v.Notes,
            v.RadarExcluded,
            v.RadarExcludedReason,
            v.Status,
            v.PreviewImageOverridden,
            Rotas.Logo(v.Brand),
            previa,
            ImagemDoCarro.Url(storage, v),
            // VEI-09: as fotos que a oficina já tirou deste carro em toda entrada. Antes elas só
            // existiam penduradas em cada OS, e o histórico visual do carro não existia em lugar
            // nenhum — que é justamente o que resolve uma discussão de "isso já estava assim".
            // `MidiaDaFichaAsync` e não `CandidatasAsync`: a faixa da ficha mostra foto de entrada
            // E VÍDEO DE QUALQUER ETAPA desde 13/12/2026. A outra continua sendo a do RETRATO do
            // carro, que é só foto de entrada e não pode mudar por causa desta.
            (await FotoDoVeiculo.MidiaDaFichaAsync(db, id, LimiteDaGaleria, ct)).Select(c => Foto(storage, c)).ToList()));
    }

    /// <summary>Quanta mídia a ficha mostra. Umas duas entradas e meia de histórico.</summary>
    private const int LimiteDaGaleria = 12;

    /// <summary>
    /// Quantas fotos o popover da lista mostra por carro. Quatro porque é o padrão que a oficina
    /// tira na entrada — os quatro cantos. O resto fica na ficha.
    /// </summary>
    private const int LimiteDoPopover = 4;

    private static FotoDoCarro Foto(IFileStorage storage, FotoDoVeiculo.Candidata c) => new(
        c.AnexoId,
        ImagemDoCarro.Url(storage, c.Chave),
        c.Slot?.ToString(),
        c.Slot is { } slot ? Rotulos.PosicaoDaFoto(slot) : null,
        c.OsNumero,
        c.Quando,
        c.Kind.ToString(),
        c.Etapa?.ToString());

    /// <summary>
    /// As outras fotos da MESMA entrada que deu a foto de cada carro da página (VEI-09) — é o que o
    /// popover da lista mostra.
    ///
    /// A âncora é a foto escolhida, e não "as N fotos mais recentes destes carros", porque isso
    /// deixa a consulta exata e limitada: no máximo uma entrada por linha da página. Sem âncora não
    /// há como pedir "as N mais recentes de CADA carro" numa consulta só, e qualquer teto global
    /// faria um carro com muita foto comer a cota do vizinho — o vizinho ficaria sem popover sem que
    /// ninguém entendesse por quê.
    ///
    /// Carro com imagem trocada à mão fica de fora (não tem âncora): a oficina escolheu uma imagem,
    /// e a galeria inteira continua na ficha.
    /// </summary>
    private static async Task<Dictionary<Guid, IReadOnlyList<FotoDoCarro>>> FotosDaListaAsync(
        AppDbContext db, IFileStorage storage, List<Vehicle> itens, CancellationToken ct)
    {
        var ancoras = itens.Where(v => v.PhotoAttachmentId is not null).Select(v => v.PhotoAttachmentId!.Value).ToList();
        if (ancoras.Count == 0) return [];

        var osIds = await db.Attachments.AsNoTracking()
            .Where(a => ancoras.Contains(a.Id) && a.ServiceOrderId != null)
            .Select(a => a.ServiceOrderId!.Value)
            .Distinct()
            .ToListAsync(ct);
        if (osIds.Count == 0) return [];

        var fotos = await (
                from a in db.Attachments.AsNoTracking()
                join o in db.ServiceOrders.AsNoTracking() on a.ServiceOrderId equals o.Id
                where osIds.Contains(o.Id)
                      && a.DeletedAt == null
                      && a.Kind == AttachmentKind.Photo
                      && a.UploadStatus == UploadStatus.Uploaded
                      && a.StorageKey != ""
                select new { o.VehicleId, a.Id, a.StorageKey, a.Slot, a.Stage, OsId = o.Id, o.Number, Quando = a.TakenAt ?? a.CreatedAt })
            .ToListAsync(ct);

        return fotos
            .GroupBy(f => f.VehicleId)
            .ToDictionary(
                g => g.Key,
                g => (IReadOnlyList<FotoDoCarro>)g
                    // A MESMA ORDEM DO RETRATO (`FotoDoVeiculo.Melhor`): exterior antes de
                    // painel/avaria, entrada antes das outras etapas, depois ângulo e recência.
                    // Se o popover mostrasse outra ordem, a primeira miniatura dele não seria a
                    // foto grande do carro — e a pessoa acharia que são de veículos diferentes.
                    .OrderBy(f => FotoDoVeiculo.Elegivel(f.Slot) ? 0 : 1)
                    .ThenBy(f => f.Stage == AttachmentStage.CheckIn ? 0 : 1)
                    .ThenBy(f => FotoDoVeiculo.Posto(f.Slot))
                    .ThenByDescending(f => f.Quando)
                    .Take(LimiteDoPopover)
                    .Select(f => Foto(storage, new FotoDoVeiculo.Candidata(f.Id, f.StorageKey, f.Slot, f.OsId, f.Number, f.Quando, AttachmentKind.Photo, f.Stage)))
                    .ToList());
    }

    // ───────────────────────── Escrita ─────────────────────────

    private static async Task<IResult> Criar(
        CriarVeiculoRequest req, HttpContext ctx, AppDbContext db, IActivityLogger log, IUnitOfWork uow,
        IFileStorage storage, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Editar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var campos = new Dictionary<string, string>();
        if (req.ClienteId == Guid.Empty) campos["clienteId"] = "Escolha o cliente dono do veículo.";
        if (string.IsNullOrWhiteSpace(req.Marca)) campos["marca"] = "Informe a marca.";
        if (string.IsNullOrWhiteSpace(req.Modelo)) campos["modelo"] = "Informe o modelo.";

        var (placa, formato, erroPlaca) = Mapeamentos.LerPlaca(req.Placa);
        if (erroPlaca is not null) campos["placa"] = erroPlaca;

        var chassi = Normalizar(req.Chassi);
        if (chassi is not null && Documentos.NormalizarVin(chassi) is null)
            campos["chassi"] = "Chassi inválido. São 17 caracteres, sem as letras I, O e Q.";

        var renavam = Normalizar(req.Renavam);
        if (renavam is not null && !Documentos.RenavamValido(renavam))
            campos["renavam"] = "RENAVAM inválido. Confira os 11 dígitos.";

        if (campos.Count > 0) return Erros.Validacao(campos);

        if (placa is not null && await PlacaEmUsoAsync(db, placa, null, ct) is { } emUso)
            return PlacaDuplicada(emUso);

        var veiculo = new Vehicle
        {
            TenantId = tenantId,
            CustomerId = req.ClienteId,
            Plate = placa,
            PlateFormat = formato,
            Vin = chassi is null ? null : Documentos.NormalizarVin(chassi),
            Renavam = renavam is null ? null : Documentos.NormalizarRenavam(renavam),
            Category = req.Categoria,
            Brand = req.Marca.Trim(),
            Model = req.Modelo.Trim(),
            ModelFamily = ModelFamily.OuDerivar(req.Familia, req.Modelo),
            Version = Normalizar(req.Versao),
            ModelYear = req.AnoModelo,
            ManufactureYear = req.AnoFabricacao ?? req.AnoModelo,
            Color = Normalizar(req.Cor),
            FuelType = req.Combustivel ?? FuelType.Flex,
            Transmission = req.Cambio,
            EngineInfo = Normalizar(req.Motor),
            HasTimingBelt = req.TemCorreiaDentada,
            CurrentMileage = Math.Max(0, req.KmAtual ?? 0),
            MileageUpdatedAt = req.KmAtual is > 0 ? DateTime.UtcNow : null,
            Notes = Normalizar(req.Observacoes),
            Status = VehicleStatus.Active,
            BrandLogoUrl = Rotas.Logo(req.Marca),
        };
        AplicarFipe(veiculo, req.Fipe);
        veiculo.PreviewImageUrl = Rotas.Previa(veiculo.Brand, veiculo.ModelFamily, veiculo.ModelYear);
        veiculo.AtualizarSearchText();
        db.Vehicles.Add(veiculo);

        if (veiculo.CurrentMileage > 0)
        {
            db.VehicleMileageLogs.Add(new VehicleMileageLog
            {
                TenantId = tenantId,
                VehicleId = veiculo.Id,
                Mileage = veiculo.CurrentMileage,
                RecordedAt = DateTime.UtcNow,
                Source = MileageSource.Manual,
                RecordedById = Usuario.UserId(ctx),
            });
        }

        log.Log("Vehicle", veiculo.Id, "veiculo.criado", new
        {
            placa = veiculo.Plate,
            marca = veiculo.Brand,
            modelo = veiculo.Model,
            familia = veiculo.ModelFamily,
            clienteId = veiculo.CustomerId,
            km = veiculo.CurrentMileage,
        });

        await uow.CommitAsync(ct);
        return Results.Created($"{Rotas.Base}/{veiculo.Id}", VeiculoResumo.De(veiculo, ImagemDoCarro.Url(storage, veiculo)));
    }

    private static async Task<IResult> Atualizar(
        Guid id, AtualizarVeiculoRequest req, HttpContext ctx, AppDbContext db, IActivityLogger log, IUnitOfWork uow,
        IFileStorage storage, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Editar) is { } erro) return erro;

        var v = await db.Vehicles.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return Erros.NotFound("Veículo não encontrado.");

        var campos = new Dictionary<string, string>();
        var antes = new { v.Plate, v.Brand, v.Model, v.ModelFamily, v.CustomerId, v.Status };

        if (req.Placa is not null)
        {
            var (placa, formato, erroPlaca) = Mapeamentos.LerPlaca(req.Placa);
            if (erroPlaca is not null) campos["placa"] = erroPlaca;
            else
            {
                if (placa is not null && placa != v.Plate && await PlacaEmUsoAsync(db, placa, id, ct) is { } emUso)
                    return PlacaDuplicada(emUso);
                v.Plate = placa;
                v.PlateFormat = formato;
            }
        }

        if (req.Chassi is not null)
        {
            var chassi = Normalizar(req.Chassi);
            if (chassi is null) v.Vin = null;
            else if (Documentos.NormalizarVin(chassi) is { } vin) v.Vin = vin;
            else campos["chassi"] = "Chassi inválido. São 17 caracteres, sem as letras I, O e Q.";
        }

        if (req.Renavam is not null)
        {
            var renavam = Normalizar(req.Renavam);
            if (renavam is null) v.Renavam = null;
            else if (Documentos.RenavamValido(renavam)) v.Renavam = Documentos.NormalizarRenavam(renavam);
            else campos["renavam"] = "RENAVAM inválido. Confira os 11 dígitos.";
        }

        if (campos.Count > 0) return Erros.Validacao(campos);

        if (req.ClienteId is { } novoCliente && novoCliente != Guid.Empty) v.CustomerId = novoCliente;
        if (req.Categoria is { } categoria) v.Category = categoria;
        if (!string.IsNullOrWhiteSpace(req.Marca)) { v.Brand = req.Marca.Trim(); v.BrandLogoUrl = Rotas.Logo(v.Brand); }
        if (!string.IsNullOrWhiteSpace(req.Modelo)) v.Model = req.Modelo.Trim();
        // Família: respeita o que o usuário escreveu (VEI-03) e só deriva quando ele limpa o campo.
        if (req.Familia is not null) v.ModelFamily = ModelFamily.OuDerivar(req.Familia, v.Model);
        else if (!string.IsNullOrWhiteSpace(req.Modelo)) v.ModelFamily = ModelFamily.Derivar(v.Model);
        if (req.Versao is not null) v.Version = Normalizar(req.Versao);
        if (req.AnoModelo is { } anoModelo) v.ModelYear = anoModelo;
        if (req.AnoFabricacao is { } anoFab) v.ManufactureYear = anoFab;
        if (req.Cor is not null) v.Color = Normalizar(req.Cor);
        if (req.Combustivel is { } combustivel) v.FuelType = combustivel;
        if (req.Cambio is { } cambio) v.Transmission = cambio;
        if (req.Motor is not null) v.EngineInfo = Normalizar(req.Motor);
        if (req.TemCorreiaDentada is { } correia) v.HasTimingBelt = correia;
        if (req.Observacoes is not null) v.Notes = Normalizar(req.Observacoes);
        AplicarFipe(v, req.Fipe);

        if (!v.PreviewImageOverridden)
            v.PreviewImageUrl = Rotas.Previa(v.Brand, v.ModelFamily, v.ModelYear);
        v.AtualizarSearchText();

        log.Log("Vehicle", v.Id, "veiculo.editado", new
        {
            antes,
            depois = new { v.Plate, v.Brand, v.Model, v.ModelFamily, v.CustomerId, v.Status },
        });

        await uow.CommitAsync(ct);
        return Results.Ok(VeiculoResumo.De(v, ImagemDoCarro.Url(storage, v)));
    }

    private static async Task<IResult> AlterarStatus(
        Guid id, StatusVeiculoRequest req, HttpContext ctx, AppDbContext db, IActivityLogger log, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Editar) is { } erro) return erro;

        var v = await db.Vehicles.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return Erros.NotFound("Veículo não encontrado.");

        // Voltar para Active só é possível se nenhum outro veículo ativo ocupar a placa.
        if (req.Status == VehicleStatus.Active && v.Plate is not null && await PlacaEmUsoAsync(db, v.Plate, id, ct) is { } emUso)
            return PlacaDuplicada(emUso);

        var anterior = v.Status;
        v.Status = req.Status;
        if (req.Status != VehicleStatus.Active)
        {
            // Fora de Active o veículo sai do Radar e dos lembretes (VEI-07).
            v.RadarExcluded = true;
            v.RadarExcludedReason = Recortar(req.Motivo, 120) ?? Rotulos.StatusDoVeiculo(req.Status);
        }

        log.Log("Vehicle", v.Id, "veiculo.status", new { de = anterior.ToString(), para = req.Status.ToString(), motivo = req.Motivo });
        await uow.CommitAsync(ct);
        return Results.Ok(new { status = v.Status, statusRotulo = Rotulos.StatusDoVeiculo(v.Status) });
    }

    private static async Task<IResult> AlterarRadar(
        Guid id, RadarVeiculoRequest req, HttpContext ctx, AppDbContext db, IActivityLogger log, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Editar) is { } erro) return erro;

        var v = await db.Vehicles.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return Erros.NotFound("Veículo não encontrado.");

        if (req.Excluido && string.IsNullOrWhiteSpace(req.Motivo))
            return Erros.BadRequest("Diga por que este veículo não deve ser sugerido no Radar.");

        v.RadarExcluded = req.Excluido;
        v.RadarExcludedReason = req.Excluido ? Recortar(req.Motivo, 120) : null;

        log.Log("Vehicle", v.Id, "veiculo.radar", new { excluido = req.Excluido, motivo = v.RadarExcludedReason });
        await uow.CommitAsync(ct);
        return Results.Ok(new { radarExcluido = v.RadarExcluded, motivo = v.RadarExcludedReason });
    }

    /// <summary>
    /// Registra km (VEI-06). Km menor que o último SEM <c>correcao</c>: devolve <c>200</c> com
    /// <c>aviso</c> e NÃO grava — a tela pergunta o motivo e repete com <c>correcao=true</c>.
    /// </summary>
    private static async Task<IResult> RegistrarKm(
        Guid id, RegistrarKmRequest req, HttpContext ctx, AppDbContext db, MileageService km,
        IActivityLogger log, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Editar) is { } erro) return erro;

        if (req.Km < 0 || req.Km > 9_999_999)
            return Erros.Validacao(new Dictionary<string, string> { ["km"] = "Informe a quilometragem do painel (até 9.999.999)." });

        var v = await db.Vehicles.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return Erros.NotFound("Veículo não encontrado.");

        var correcao = req.Correcao == true;
        if (correcao && string.IsNullOrWhiteSpace(req.MotivoCorrecao))
            return Erros.BadRequest("Diga o motivo da correção (odômetro trocado, erro anterior, digitação).");

        var registro = await km.RegistrarAsync(v, req.Km, req.Origem ?? MileageSource.Manual, Usuario.UserId(ctx),
            correcao, req.MotivoCorrecao, req.OsId, ct: ct);

        if (!registro.Gravado)
            return Results.Ok(new RegistrarKmResponse(v.CurrentMileage, v.AverageDailyKm, registro.Aviso, null));

        log.Log("Vehicle", v.Id, "veiculo.km", new
        {
            km = req.Km,
            origem = (req.Origem ?? MileageSource.Manual).ToString(),
            correcao = registro.Log?.IsCorrection,
            motivo = registro.Log?.CorrectionReason,
        });

        await uow.CommitAsync(ct);
        return Results.Ok(new RegistrarKmResponse(registro.KmAtual, registro.MediaDiaria, null,
            registro.Log is null ? null : Mapeamentos.Km(registro.Log)));
    }

    private static async Task<IResult> HistoricoDeKm(Guid id, HttpContext ctx, AppDbContext db, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Ver) is { } erro) return erro;

        if (!await db.Vehicles.AnyAsync(v => v.Id == id, ct)) return Erros.NotFound("Veículo não encontrado.");

        var p = Paginacao.Ler(ctx.Request);
        var query = db.VehicleMileageLogs.AsNoTracking().Where(l => l.VehicleId == id);
        var total = await query.CountAsync(ct);
        var itens = await query.OrderByDescending(l => l.RecordedAt).Aplicar(p).ToListAsync(ct);

        return Results.Ok(Paginacao.Montar(itens.Select(Mapeamentos.Km).ToList(), total, p));
    }

    /// <summary>
    /// Refaz a consulta FIPE pelos códigos salvos (API §5). Sem códigos → <c>409 fipe_sem_codigos</c>
    /// (o botão da ficha fica desabilitado com tooltip); provedor fora → <c>502</c>.
    /// </summary>
    private static async Task<IResult> AtualizarFipe(
        Guid id, HttpContext ctx, AppDbContext db, IFipeClient fipe, IActivityLogger log, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Editar) is { } erro) return erro;

        var v = await db.Vehicles.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return Erros.NotFound("Veículo não encontrado.");

        if (string.IsNullOrWhiteSpace(v.FipeBrandCode) || string.IsNullOrWhiteSpace(v.FipeModelCode) || string.IsNullOrWhiteSpace(v.FipeYearCode))
            return Erros.Conflict("Este veículo não tem códigos da FIPE salvos. Escolha marca, modelo e ano pela FIPE para poder atualizar o valor.", "fipe_sem_codigos");

        var atual = await fipe.GetVehicleAsync(v.Category, v.FipeBrandCode, v.FipeModelCode, v.FipeYearCode, ct);
        if (atual is null)
            return Erros.ProvedorIndisponivel("A tabela FIPE não respondeu agora. Tente de novo em instantes.");

        var anterior = v.FipeValue;
        v.FipeValue = atual.Price;
        v.FipeCode = atual.CodeFipe ?? v.FipeCode;
        v.FipeReferenceMonth = atual.ReferenceMonth;

        log.Log("Vehicle", v.Id, "veiculo.fipe_atualizada", new { de = anterior, para = v.FipeValue, mes = v.FipeReferenceMonth });
        await uow.CommitAsync(ct);

        return Results.Ok(new AtualizarFipeResponse(v.FipeValue, v.FipeReferenceMonth, anterior));
    }

    /// <summary>
    /// Troca a prévia por um arquivo do usuário (VEI-08). Grava <c>PreviewImageOverridden</c> para a
    /// Wikipedia não sobrescrever depois.
    /// </summary>
    private static async Task<IResult> TrocarImagem(
        Guid id, HttpContext ctx, AppDbContext db, IFileStorage storage, IConfiguration cfg,
        IActivityLogger log, IUnitOfWork uow, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.Editar) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        if (!ctx.Request.HasFormContentType) return Erros.BadRequest("Envie a imagem como multipart/form-data no campo 'file'.");

        var v = await db.Vehicles.FirstOrDefaultAsync(x => x.Id == id, ct);
        if (v is null) return Erros.NotFound("Veículo não encontrado.");

        var maxMb = cfg.GetValue("Storage:MaxUploadMb", 10);
        var form = await ctx.Request.ReadFormAsync(ct);
        var arquivo = form.Files.GetFile("file") ?? form.Files.FirstOrDefault();
        if (arquivo is null || arquivo.Length == 0) return Erros.BadRequest("Nenhuma imagem enviada. Use o campo 'file'.");
        if (arquivo.Length > maxMb * 1024L * 1024L) return Erros.ArquivoGrande(maxMb);

        var tipo = arquivo.ContentType;
        if (string.IsNullOrWhiteSpace(tipo) || !tipo.StartsWith("image/", StringComparison.OrdinalIgnoreCase))
            return Erros.BadRequest("Envie uma imagem (JPG, PNG ou WebP).");

        var chave = IFileStorage.NovaChave(tenantId, "veiculos", arquivo.FileName, v.Id);
        await using var stream = arquivo.OpenReadStream();
        var salvo = await storage.SaveAsync(chave, tipo, stream, ct);

        // As DUAS colunas guardam a CHAVE, nunca `salvo.Url`: aquela URL vem assinada e vence (1 h
        // no disco, 1 h pré-assinada no S3), e gravada ela envelhece na linha do banco — era prévia
        // quebrada no deck do Radar, sem erro nenhum para explicar. Quem serve assina na hora.
        v.PreviewImageUrl = salvo.Key;
        v.PreviewImageOverridden = true;
        // A foto escolhida à mão é a foto REAL deste carro, e vai pela mesma porta da foto de
        // entrada (VEI-09).
        v.PhotoStorageKey = salvo.Key;
        v.PhotoAttachmentId = null;
        v.PhotoTakenAt = DateTime.UtcNow;

        log.Log("Vehicle", v.Id, "veiculo.imagem_trocada", new { key = salvo.Key, contentType = tipo });
        await uow.CommitAsync(ct);

        return Results.Ok(new { imagemUrl = ImagemDoCarro.Url(storage, v), imagemPropria = true });
    }

    // ───────────────────────── Consulta de placa ─────────────────────────

    /// <summary>
    /// Consulta de placa nos provedores (API §5). <c>204</c> sem provedor configurado — e o front cai
    /// no FIPE manual sem mostrar erro, porque a consulta é um atalho, não um requisito.
    /// </summary>
    private static async Task<IResult> Lookup(string placa, HttpContext ctx, PlateLookupService servico, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Veiculos.ConsultarPlaca) is { } erro) return erro;
        var tenantId = Usuario.Tenant(ctx);

        var (normalizada, _, erroPlaca) = Mapeamentos.LerPlaca(placa);
        if (normalizada is null)
            return Erros.Validacao(new Dictionary<string, string> { ["placa"] = erroPlaca ?? "Placa inválida. Use AAA-9999 ou AAA9A99." });

        var r = await servico.ConsultarAsync(tenantId, normalizada, ignorarCache: false, ct);
        return r.Status switch
        {
            PlateLookupStatus.Found when r.Valor is not null => Results.Ok(LookupResponse.De(r.Valor, r.DoCache)),
            PlateLookupStatus.NotConfigured => Results.NoContent(),
            PlateLookupStatus.NotFound => Erros.NotFound("Não achamos esta placa na consulta. Preencha pela FIPE.", "placa_nao_encontrada"),
            _ => Erros.ProvedorIndisponivel(r.Erro ?? "A consulta de placa não respondeu. Preencha pela FIPE."),
        };
    }

    // ───────────────────────── Cascata FIPE ─────────────────────────

    private static async Task<IResult> Marcas(HttpContext ctx, IFipeClient fipe, CancellationToken ct)
    {
        var categoria = Categoria(ctx);
        var marcas = await fipe.GetBrandsAsync(categoria, ct);
        return Results.Ok(marcas.Select(m => new ItemFipe(m.Code, m.Name, null, Rotas.Logo(m.Name))).ToList());
    }

    /// <summary>
    /// Modelos da marca, filtrados no BACKEND por <c>q</c> sem acento e sem caixa (a lista da FIPE tem
    /// centenas de itens e mandar tudo para o celular travaria a tela).
    /// </summary>
    private static async Task<IResult> Modelos(string marca, HttpContext ctx, IFipeClient fipe, CancellationToken ct)
    {
        var categoria = Categoria(ctx);
        var modelos = await fipe.GetModelsAsync(categoria, marca, ct);

        var q = ctx.Request.Query["q"].FirstOrDefault();
        IEnumerable<FipeModel> filtrados = modelos;
        if (!string.IsNullOrWhiteSpace(q))
        {
            var alvo = ModelFamily.SemAcento(q.Trim());
            filtrados = modelos.Where(m => ModelFamily.SemAcento(m.Name).Contains(alvo, StringComparison.Ordinal));
        }

        return Results.Ok(filtrados.Select(m => new ItemFipe(m.Code, m.Name, ModelFamily.Derivar(m.Name))).ToList());
    }

    private static async Task<IResult> Anos(string marca, string modelo, HttpContext ctx, IFipeClient fipe, CancellationToken ct)
    {
        var anos = await fipe.GetYearsAsync(Categoria(ctx), marca, modelo, ct);
        return Results.Ok(anos.Select(a => new ItemFipe(a.Code, a.Name)).ToList());
    }

    private static async Task<IResult> VeiculoFipe(string marca, string modelo, string ano, HttpContext ctx, IFipeClient fipe, CancellationToken ct)
    {
        var v = await fipe.GetVehicleAsync(Categoria(ctx), marca, modelo, ano, ct);
        return v is null
            ? Erros.NotFound("Este veículo não está na tabela FIPE atual. Pode preencher marca e modelo à mão.")
            : Results.Ok(FipeVeiculoResponse.De(v));
    }

    // ───────────────────────── Auxiliares ─────────────────────────

    /// <summary>Categoria da query (<c>?categoria=Car</c>); padrão <c>Car</c> — a FIPE exige a tabela (VEI-04).</summary>
    internal static VehicleCategory Categoria(HttpContext ctx) =>
        Enum.TryParse<VehicleCategory>(ctx.Request.Query["categoria"], ignoreCase: true, out var c) ? c : VehicleCategory.Car;

    private static void AplicarFipe(Vehicle v, FipeNoRequest? fipe)
    {
        if (fipe is null) return;
        v.FipeCode = fipe.Codigo ?? v.FipeCode;
        v.FipeValue = fipe.Valor ?? v.FipeValue;
        v.FipeReferenceMonth = fipe.MesReferencia ?? v.FipeReferenceMonth;
        v.FipeBrandCode = fipe.MarcaCodigo ?? v.FipeBrandCode;
        v.FipeModelCode = fipe.ModeloCodigo ?? v.FipeModelCode;
        v.FipeYearCode = fipe.AnoCodigo ?? v.FipeYearCode;
    }

    /// <summary>Veículo ATIVO que já ocupa a placa no tenant (RN-03); <c>null</c> quando está livre.</summary>
    private static async Task<Vehicle?> PlacaEmUsoAsync(AppDbContext db, string placa, Guid? exceto, CancellationToken ct)
    {
        var mercosul = Placa.ParaMercosul(placa);
        var antiga = Placa.ParaAntiga(placa);
        return await db.Vehicles.AsNoTracking()
            .Where(v => v.Status == VehicleStatus.Active
                        && (exceto == null || v.Id != exceto)
                        && (v.Plate == placa || (mercosul != null && v.Plate == mercosul) || (antiga != null && v.Plate == antiga)))
            .FirstOrDefaultAsync(ct);
    }

    private static IResult PlacaDuplicada(Vehicle existente) =>
        Results.Conflict(new
        {
            error = $"Já existe um veículo ativo com a placa {existente.PlacaFormatada}.",
            code = "placa_duplicada",
            veiculoId = existente.Id,
        });

    private static string RotuloDeStatus(string status) =>
        Enum.TryParse<ServiceOrderStatus>(status, out var s) ? Rotulos.Status(s) : status;

    private static string? Normalizar(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor.Trim();

    private static string? Recortar(string? valor, int max) =>
        Normalizar(valor) is { } v ? (v.Length <= max ? v : v[..max]) : null;
}
