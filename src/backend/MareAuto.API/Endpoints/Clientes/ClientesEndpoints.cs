using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Customers;
using MareAuto.Infrastructure.Services.Niveis;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Clientes;

/// <summary>
/// <c>/api/clientes</c> (API §4): lista com busca, lookup por telefone, ficha 360, cadastro/edição,
/// contatos, consentimentos, LGPD (exportar/anonimizar) e os proxies de CEP/CNPJ.
///
/// Três regras valem em todas as rotas: (1) telefone só sai completo para quem tem
/// <c>clientes.telefone_completo</c> com a flag do tenant resolvida; (2) toda mutação grava
/// <c>ActivityLog</c> e confirma com <c>IUnitOfWork.CommitAsync</c> (eventos na mesma transação);
/// (3) telefone duplicado avisa e não bloqueia, CPF/CNPJ duplicado bloqueia (RN-01, RN-02).
/// </summary>
public sealed class ClientesEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/clientes").WithTags("Clientes").RequireAuthorization();

        g.MapGet("", Listar);
        g.MapGet("/por-telefone", PorTelefone);
        g.MapGet("/{id:guid}", Detalhe);
        g.MapPost("", Criar);
        g.MapPut("/{id:guid}", Atualizar);
        g.MapPatch("/{id:guid}/ativo", AlterarAtivo);

        g.MapGet("/{id:guid}/contatos", ListarContatos);
        g.MapPost("/{id:guid}/contatos", CriarContato);
        g.MapPut("/{id:guid}/contatos/{contatoId:guid}", AtualizarContato);
        g.MapDelete("/{id:guid}/contatos/{contatoId:guid}", RemoverContato);

        g.MapGet("/{id:guid}/consentimentos", ListarConsentimentos);
        g.MapPost("/{id:guid}/consentimentos", RegistrarConsentimento);

        g.MapGet("/{id:guid}/lgpd/exportar", Exportar);
        g.MapPost("/{id:guid}/lgpd/anonimizar", Anonimizar);

        // Importação por planilha é Onda 2 (CLI-06): o modelo já existe, a prévia e a carga não.
        g.MapGet("/importacao/modelo", ModeloImportacao);
        g.MapPost("/importacao/previa", ImportacaoEmBreve);
        g.MapPost("/importacao", ImportacaoEmBreve);

        // Conveniências de preenchimento: autenticado, sem permissão própria (API §4).
        g.MapGet("/cep/{cep}", BuscarCep).RequireRateLimiting(LimiteDeRequisicoes.Api);
        g.MapGet("/cnpj/{cnpj}", BuscarCnpj).RequireRateLimiting(LimiteDeRequisicoes.Api);
    }

    // ───────────────────────── Lista e lookup ─────────────────────────

    private static async Task<IResult> Listar(AppDbContext db, ICustomerSearchService busca, ITierReader selos,
        HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Ver) is { } erro) return erro;

        var tenantId = Usuario.Tenant(ctx);
        var p = Paginacao.Ler(ctx.Request);
        var telefoneCompleto = await PodeVerTelefoneAsync(db, ctx, ct);

        var consulta = db.Customers.AsNoTracking().AsQueryable();
        consulta = busca.Aplicar(consulta, p.Q);

        if (Enum.TryParse<CustomerType>(ctx.Request.Query["tipo"], ignoreCase: true, out var tipo))
            consulta = consulta.Where(c => c.Type == tipo);

        var tag = ctx.Request.Query["tag"].FirstOrDefault();
        if (!string.IsNullOrWhiteSpace(tag))
            consulta = consulta.Where(c => c.Tags != null && c.Tags.Contains(tag));

        // `semVisitaDesde=2026-06-01`: inclui quem nunca visitou — é justamente o público do Radar.
        if (DateTime.TryParse(ctx.Request.Query["semVisitaDesde"], out var desde))
        {
            var limite = DateTime.SpecifyKind(desde, DateTimeKind.Utc);
            consulta = consulta.Where(c => c.LastVisitAt == null || c.LastVisitAt < limite);
        }

        if (bool.TryParse(ctx.Request.Query["ativo"], out var ativo))
            consulta = consulta.Where(c => c.IsActive == ativo);

        var total = await consulta.CountAsync(ct);
        var ordenada = p.CampoOrdenacao switch
        {
            "nome" => p.Descendente ? consulta.OrderByDescending(c => c.Name) : consulta.OrderBy(c => c.Name),
            "ultimaVisita" => p.Descendente ? consulta.OrderByDescending(c => c.LastVisitAt) : consulta.OrderBy(c => c.LastVisitAt),
            "criadoEm" => p.Descendente ? consulta.OrderByDescending(c => c.CreatedAt) : consulta.OrderBy(c => c.CreatedAt),
            _ => consulta.OrderBy(c => c.Name),
        };

        var itens = await ordenada.Aplicar(p).ToListAsync(ct);

        // UMA consulta de selo para a página inteira (API §25). Um `SeloAsync` por linha seria N+1
        // justamente na lista que a recepção abre no celular.
        var selosDaPagina = await SelosDeNivel.LoteAsync(selos, tenantId, itens.Select(c => c.Id).ToList(), ct);

        return Results.Ok(Paginacao.Montar(
            itens.Select(c => Linha(c, telefoneCompleto, selosDaPagina.Do(c.Id))).ToList(), total, p));
    }

    private static async Task<IResult> PorTelefone(AppDbContext db, ICustomerSearchService busca, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Ver) is { } erro) return erro;

        var entrada = ctx.Request.Query["telefone"].FirstOrDefault();
        if (string.IsNullOrWhiteSpace(entrada))
            return Erros.BadRequest("Informe o telefone na query (?telefone=).");

        if (!Telefone.TryNormalizar(entrada, out _))
            return Erros.BadRequest("Telefone inválido. Use DDD + número, ex.: (85) 99999-0000.", Erros.Codigos.TelefoneInvalido);

        var cliente = await busca.PorTelefoneAsync(entrada, ct);
        if (cliente is null) return Results.NoContent();

        var telefoneCompleto = await PodeVerTelefoneAsync(db, ctx, ct);

        // Os veículos ATIVOS do cliente. Estava `[]` com um comentário dizendo que o integrador
        // ligaria — e é esta lista que faz o atalho valer: a recepção digita o telefone e escolhe o
        // carro, em vez de digitar placa, marca e modelo de novo. Usa o `VeiculoResumo` do módulo
        // `os`, que é o resumo COMPARTILHADO (API §0), e não um terceiro formato de veículo.
        var veiculos = await db.Vehicles.AsNoTracking()
            .Where(v => v.CustomerId == cliente.Id && v.Status == VehicleStatus.Active)
            .OrderByDescending(v => v.MileageUpdatedAt)
            .ThenBy(v => v.Model)
            .Take(10)
            .ToListAsync(ct);

        return Results.Ok(new ClientePorTelefone(
            cliente.Id,
            cliente.Name,
            telefoneCompleto ? cliente.Phone : null,
            Telefone.Mascarar(cliente.Phone),
            cliente.PhoneIsWhatsApp,
            cliente.Type,
            new ConsentimentosResumo(cliente.WhatsAppTransactionalAllowed, cliente.WhatsAppMarketingAllowed),
            cliente.IsActive,
            veiculos.Select(v => Os.OsMapas.Veiculo(v)!).ToList()));
    }

    // ───────────────────────── Ficha ─────────────────────────

    private static async Task<IResult> Detalhe(Guid id, AppDbContext db, IConsentService consentimentos, IPublicLinkTokens tokens,
        IConfiguration cfg, ITierReader selos, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Ver) is { } erro) return erro;

        var cliente = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Erros.NotFound("Cliente não encontrado.");

        var selo = await SelosDeNivel.UmAsync(selos, Usuario.Tenant(ctx), cliente.Id, ct);

        var telefoneCompleto = await PodeVerTelefoneAsync(db, ctx, ct);

        var contatos = await db.CustomerContacts.AsNoTracking()
            .Where(c => c.CustomerId == id)
            .OrderByDescending(c => c.IsPrimary).ThenBy(c => c.Name)
            .ToListAsync(ct);

        var historico = await consentimentos.HistoricoAsync(id, ct);

        return Results.Ok(new ClienteDetalhe(
            cliente.Id,
            cliente.Name,
            cliente.TradeName,
            cliente.Type,
            Rotulos.TipoDeCliente(cliente.Type),
            telefoneCompleto ? cliente.Phone : null,
            Telefone.Mascarar(cliente.Phone),
            telefoneCompleto ? cliente.Phone2 : null,
            cliente.PhoneIsWhatsApp,
            cliente.Document,
            FormatarDocumento(cliente.Document),
            cliente.Email,
            cliente.BirthDate,
            new EnderecoResposta(cliente.ZipCode, cliente.Street, cliente.Number, cliente.Complement, cliente.District, cliente.City, cliente.State),
            cliente.Notes,
            cliente.Tags,
            cliente.Source,
            cliente.ReferredByCustomerId,
            cliente.PreferredChannel,
            Rotulos.CanalPreferido(cliente.PreferredChannel),
            cliente.DefaultDiscountPercent,
            new ConsentimentosResumo(cliente.WhatsAppTransactionalAllowed, cliente.WhatsAppMarketingAllowed),
            cliente.IsActive,
            cliente.CreatedAt,
            cliente.UpdatedAt,
            contatos.Select(c => Contato(c, telefoneCompleto)).ToList(),
            historico.Select(Consentimento).ToList(),
            await ResumoDaFichaAsync(db, cliente, ct),
            LinkOptOut(cliente, tokens, cfg),
            selo));
    }

    // ───────────────────────── Cadastro e edição ─────────────────────────

    private static async Task<IResult> Criar(ClienteRequest req, AppDbContext db, IUnitOfWork uow, IConsentService consentimentos,
        ICustomerSearchService busca, IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Editar) is { } erro) return erro;

        var fields = new Dictionary<string, string>();
        var nome = req.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(nome) || nome.Length < 2) fields["nome"] = "Informe o nome do cliente.";

        if (!Telefone.TryNormalizar(req.Telefone, out var telefone))
            fields["telefone"] = "Telefone inválido. Use DDD + número, ex.: (85) 99999-0000.";

        var tipo = req.Tipo ?? CustomerType.Individual;
        var documento = await ValidarDocumentoAsync(req.Documento, tipo, busca, null, fields, ct);
        ValidarComuns(req, fields);
        if (fields.Count > 0) return RespostaDeValidacao(fields);

        var cliente = new Customer
        {
            Type = tipo,
            Name = nome!,
            Phone = telefone,
            PhoneIsWhatsApp = req.TemWhatsApp ?? true,
            Document = documento,
            PreferredChannel = req.CanalPreferido ?? PreferredChannel.WhatsApp,
        };
        Aplicar(cliente, req);
        cliente.AtualizarSearchText();
        db.Customers.Add(cliente);

        // Transacional nasce concedido (execução do contrato); marketing só com opt-in explícito.
        consentimentos.SemearNoCadastro(cliente, req.ConsentimentoMarketing, ConsentSource.Registration,
            Usuario.UserId(ctx), ConsentService.EvidenciaCadastro, Usuario.Ip(ctx));

        // Telefone duplicado avisa e não bloqueia (RN-01): é comum marido e mulher darem o mesmo número.
        var avisos = new List<string>();
        var mesmoTelefone = await db.Customers.AsNoTracking()
            .Where(c => c.Phone == telefone && c.Id != cliente.Id)
            .Select(c => c.Name)
            .FirstOrDefaultAsync(ct);
        if (mesmoTelefone is not null)
            avisos.Add($"Já existe cliente com este telefone: {mesmoTelefone} ({Telefone.Formatar(telefone)}).");

        log.Log(nameof(Customer), cliente.Id, "cliente.criado",
            new { nome = cliente.Name, telefone = cliente.Phone, tipo = cliente.Type.ToString(), documento = cliente.Document });
        await uow.CommitAsync(ct);

        return Results.Created($"/api/clientes/{cliente.Id}", new ClienteCriado(
            cliente.Id,
            cliente.Name,
            cliente.Phone,
            cliente.PhoneIsWhatsApp,
            new ConsentimentosResumo(cliente.WhatsAppTransactionalAllowed, cliente.WhatsAppMarketingAllowed),
            avisos));
    }

    private static async Task<IResult> Atualizar(Guid id, ClienteRequest req, AppDbContext db, IUnitOfWork uow,
        IConsentService consentimentos, ICustomerSearchService busca, IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Editar) is { } erro) return erro;

        var cliente = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Erros.NotFound("Cliente não encontrado.");

        var fields = new Dictionary<string, string>();
        var nome = req.Nome?.Trim();
        if (string.IsNullOrWhiteSpace(nome) || nome.Length < 2) fields["nome"] = "Informe o nome do cliente.";
        if (!Telefone.TryNormalizar(req.Telefone, out var telefone))
            fields["telefone"] = "Telefone inválido. Use DDD + número, ex.: (85) 99999-0000.";

        var tipo = req.Tipo ?? cliente.Type;
        var documento = await ValidarDocumentoAsync(req.Documento, tipo, busca, cliente.Id, fields, ct);
        ValidarComuns(req, fields);
        if (fields.Count > 0) return RespostaDeValidacao(fields);

        var antes = new { cliente.Name, cliente.Phone, cliente.Document, cliente.PhoneIsWhatsApp, tipo = cliente.Type.ToString() };
        var whatsAppAntes = cliente.PhoneIsWhatsApp;

        cliente.Type = tipo;
        cliente.Name = nome!;
        cliente.Phone = telefone;
        cliente.PhoneIsWhatsApp = req.TemWhatsApp ?? cliente.PhoneIsWhatsApp;
        cliente.Document = documento;
        cliente.PreferredChannel = req.CanalPreferido ?? cliente.PreferredChannel;
        Aplicar(cliente, req);
        cliente.AtualizarSearchText();

        // Desligar "tem WhatsApp" tira o canal: o transacional cai junto, com evidência (RN-08).
        if (whatsAppAntes && !cliente.PhoneIsWhatsApp)
            consentimentos.Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Transactional, false,
                ConsentSource.Reception, "telefone marcado como sem WhatsApp", Usuario.UserId(ctx), Usuario.Ip(ctx));
        else if (!whatsAppAntes && cliente.PhoneIsWhatsApp)
            consentimentos.Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Transactional, true,
                ConsentSource.Reception, "telefone marcado como WhatsApp", Usuario.UserId(ctx), Usuario.Ip(ctx));

        log.Log(nameof(Customer), cliente.Id, "cliente.atualizado", new
        {
            antes,
            depois = new { cliente.Name, cliente.Phone, cliente.Document, cliente.PhoneIsWhatsApp, tipo = cliente.Type.ToString() },
        });
        await uow.CommitAsync(ct);

        return Results.NoContent();
    }

    private static async Task<IResult> AlterarAtivo(Guid id, ClienteAtivoRequest req, AppDbContext db, IUnitOfWork uow,
        IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Editar) is { } erro) return erro;

        var cliente = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Erros.NotFound("Cliente não encontrado.");

        if (cliente.IsActive == req.Ativo) return Results.NoContent();

        cliente.IsActive = req.Ativo;
        log.Log(nameof(Customer), cliente.Id, req.Ativo ? "cliente.reativado" : "cliente.desativado");
        await uow.CommitAsync(ct);
        return Results.NoContent();
    }

    // ───────────────────────── Contatos ─────────────────────────

    private static async Task<IResult> ListarContatos(Guid id, AppDbContext db, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Ver) is { } erro) return erro;
        if (!await db.Customers.AnyAsync(c => c.Id == id, ct)) return Erros.NotFound("Cliente não encontrado.");

        var telefoneCompleto = await PodeVerTelefoneAsync(db, ctx, ct);
        var contatos = await db.CustomerContacts.AsNoTracking()
            .Where(c => c.CustomerId == id)
            .OrderByDescending(c => c.IsPrimary).ThenBy(c => c.Name)
            .ToListAsync(ct);

        return Results.Ok(contatos.Select(c => Contato(c, telefoneCompleto)).ToList());
    }

    private static async Task<IResult> CriarContato(Guid id, ContatoRequest req, AppDbContext db, IUnitOfWork uow,
        IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Editar) is { } erro) return erro;

        var cliente = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Erros.NotFound("Cliente não encontrado.");

        var fields = ValidarContato(req, out var nome, out var telefone);
        if (fields.Count > 0) return Erros.Validacao(fields);

        var contato = new CustomerContact
        {
            TenantId = cliente.TenantId,
            CustomerId = cliente.Id,
            Name = nome,
            Phone = telefone,
            RoleLabel = Limpar(req.Relacao, 60),
            Email = Limpar(req.Email, 160)?.ToLowerInvariant(),
            ReceivesMessages = req.RecebeMensagens ?? true,
            IsPrimary = req.Principal ?? false,
            Notes = Limpar(req.Observacoes, 500),
        };
        db.CustomerContacts.Add(contato);

        if (contato.IsPrimary) await DesmarcarOutrosPrincipaisAsync(db, cliente.Id, contato.Id, ct);

        log.Log(nameof(CustomerContact), contato.Id, "cliente.contato_criado",
            new { clienteId = cliente.Id, contato.Name, contato.Phone });
        await uow.CommitAsync(ct);

        return Results.Created($"/api/clientes/{id}/contatos/{contato.Id}", Contato(contato, true));
    }

    private static async Task<IResult> AtualizarContato(Guid id, Guid contatoId, ContatoRequest req, AppDbContext db,
        IUnitOfWork uow, IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Editar) is { } erro) return erro;

        var contato = await db.CustomerContacts.FirstOrDefaultAsync(c => c.Id == contatoId && c.CustomerId == id, ct);
        if (contato is null) return Erros.NotFound("Contato não encontrado.");

        var fields = ValidarContato(req, out var nome, out var telefone);
        if (fields.Count > 0) return Erros.Validacao(fields);

        contato.Name = nome;
        contato.Phone = telefone;
        contato.RoleLabel = Limpar(req.Relacao, 60);
        contato.Email = Limpar(req.Email, 160)?.ToLowerInvariant();
        contato.ReceivesMessages = req.RecebeMensagens ?? contato.ReceivesMessages;
        contato.IsPrimary = req.Principal ?? contato.IsPrimary;
        contato.Notes = Limpar(req.Observacoes, 500);

        if (contato.IsPrimary) await DesmarcarOutrosPrincipaisAsync(db, id, contato.Id, ct);

        log.Log(nameof(CustomerContact), contato.Id, "cliente.contato_atualizado", new { clienteId = id, contato.Name });
        await uow.CommitAsync(ct);
        return Results.NoContent();
    }

    private static async Task<IResult> RemoverContato(Guid id, Guid contatoId, AppDbContext db, IUnitOfWork uow,
        IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Editar) is { } erro) return erro;

        var contato = await db.CustomerContacts.FirstOrDefaultAsync(c => c.Id == contatoId && c.CustomerId == id, ct);
        if (contato is null) return Erros.NotFound("Contato não encontrado.");

        db.CustomerContacts.Remove(contato);
        log.Log(nameof(CustomerContact), contato.Id, "cliente.contato_removido", new { clienteId = id, contato.Name });
        await uow.CommitAsync(ct);
        return Results.NoContent();
    }

    // ───────────────────────── Consentimentos ─────────────────────────

    private static async Task<IResult> ListarConsentimentos(Guid id, AppDbContext db, IConsentService consentimentos,
        HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Ver) is { } erro) return erro;
        if (!await db.Customers.AnyAsync(c => c.Id == id, ct)) return Erros.NotFound("Cliente não encontrado.");

        var historico = await consentimentos.HistoricoAsync(id, ct);
        var vigente = await consentimentos.VigenteAsync(id, ConsentChannel.WhatsApp, ct);
        return Results.Ok(new
        {
            vigente = new ConsentimentosResumo(vigente.Transacional, vigente.Marketing),
            historico = historico.Select(Consentimento).ToList(),
        });
    }

    private static async Task<IResult> RegistrarConsentimento(Guid id, ConsentimentoRequest req, AppDbContext db,
        IUnitOfWork uow, IConsentService consentimentos, IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Editar) is { } erro) return erro;

        var cliente = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Erros.NotFound("Cliente não encontrado.");

        var canal = req.Canal ?? ConsentChannel.WhatsApp;
        var finalidade = req.Finalidade ?? ConsentPurpose.Marketing;
        var origem = req.Origem ?? ConsentSource.Reception;

        // Evidência é o que sustenta o consentimento numa fiscalização: exigimos ao conceder.
        if (req.Concedido && string.IsNullOrWhiteSpace(req.Evidencia))
            return Erros.Validacao(new Dictionary<string, string>
            {
                ["evidencia"] = "Diga como o cliente autorizou (ex.: \"autorizou por telefone em 06/12\").",
            });

        var registro = consentimentos.Registrar(cliente, canal, finalidade, req.Concedido, origem,
            req.Evidencia, Usuario.UserId(ctx), Usuario.Ip(ctx), req.AceiteId);

        var tipo = Rotulos.FinalidadeDeConsentimento(finalidade);
        log.Log(nameof(Customer), cliente.Id, req.Concedido ? "cliente.consentimento_concedido" : "cliente.consentimento_revogado",
            new { canal = canal.ToString(), finalidade = finalidade.ToString(), origem = origem.ToString(), evidencia = req.Evidencia });

        // Revogar é opt-out: a Recepção precisa saber para não insistir no contato.
        if (!req.Concedido)
            db.AddEvent(new CustomerOptedOutEvent(cliente, tipo, Rotulos.OrigemDeConsentimento(origem), Usuario.UserId(ctx)));

        await uow.CommitAsync(ct);
        return Results.Created($"/api/clientes/{id}/consentimentos/{registro.Id}", Consentimento(registro));
    }

    // ───────────────────────── LGPD ─────────────────────────

    private static async Task<IResult> Exportar(Guid id, AppDbContext db, ICustomerLgpdService lgpd, IUnitOfWork uow,
        IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Exportar) is { } erro) return erro;

        var cliente = await db.Customers.AsNoTracking().FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Erros.NotFound("Cliente não encontrado.");

        var pacote = await lgpd.ExportarAsync(cliente, ct);

        // Exportação de dado pessoal é evento auditável (PLANO §6 item 14), mesmo sendo um GET.
        log.Log(nameof(Customer), cliente.Id, "cliente.exportado", new { nome = cliente.Name }, highlight: true);
        await uow.CommitAsync(ct);

        return Results.Ok(pacote);
    }

    private static async Task<IResult> Anonimizar(Guid id, AnonimizarRequest req, AppDbContext db, ICustomerLgpdService lgpd,
        IUnitOfWork uow, IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Anonimizar) is { } erro) return erro;

        if (!string.Equals(req.Confirmacao?.Trim(), CustomerLgpdService.ConfirmacaoEsperada, StringComparison.Ordinal))
            return Erros.BadRequest($"Para confirmar, envie confirmacao = \"{CustomerLgpdService.ConfirmacaoEsperada}\". A ação não pode ser desfeita.");

        var cliente = await db.Customers.FirstOrDefaultAsync(c => c.Id == id, ct);
        if (cliente is null) return Erros.NotFound("Cliente não encontrado.");

        if (cliente.Name == CustomerLgpdService.NomeAnonimo)
            return Results.NoContent();   // idempotente: já está anonimizado

        var nomeAntes = cliente.Name;
        await lgpd.AnonimizarAsync(cliente, Usuario.UserId(ctx), ct);

        log.Log(nameof(Customer), cliente.Id, "cliente.anonimizado", new { nomeAntes }, highlight: true);
        await uow.CommitAsync(ct);
        return Results.NoContent();
    }

    // ───────────────────────── Importação (Onda 2) ─────────────────────────

    private static IResult ModeloImportacao(ICustomerImportService importacao, HttpContext ctx)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Editar) is { } erro) return erro;
        return Results.File(System.Text.Encoding.UTF8.GetBytes(importacao.ModeloCsv()),
            "text/csv; charset=utf-8", "modelo-clientes.csv");
    }

    private static IResult ImportacaoEmBreve(HttpContext ctx)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Clientes.Editar) is { } erro) return erro;
        return Results.Json(new
        {
            error = "A importação por planilha ainda não está disponível. Baixe o modelo e guarde a planilha: avisaremos quando ligar.",
            code = CustomerImportService.CodigoNaoImplementado,
        }, statusCode: StatusCodes.Status501NotImplemented);
    }

    // ───────────────────────── CEP / CNPJ ─────────────────────────

    private static async Task<IResult> BuscarCep(string cep, ICepCnpjClient clientes, CancellationToken ct)
    {
        var endereco = await clientes.BuscarCepAsync(cep, ct);
        if (endereco is null)
            return Erros.NotFound("CEP não encontrado. Preencha o endereço na mão.", "cep_nao_encontrado");

        return Results.Ok(new CepResposta(endereco.Cep, endereco.Logradouro, endereco.Bairro, endereco.Cidade, endereco.Uf, endereco.Complemento));
    }

    private static async Task<IResult> BuscarCnpj(string cnpj, ICepCnpjClient clientes, CancellationToken ct)
    {
        if (!Documentos.CnpjValido(cnpj))
            return Erros.BadRequest("CNPJ inválido. Confira os dígitos.", Erros.Codigos.Validacao,
                new Dictionary<string, string> { ["cnpj"] = "CNPJ inválido." });

        var cadastro = await clientes.BuscarCnpjAsync(cnpj, ct);
        if (cadastro is null)
            return Erros.NotFound("CNPJ não encontrado. Preencha os dados na mão.", "cnpj_nao_encontrado");

        return Results.Ok(new CnpjResposta(
            cadastro.Cnpj,
            cadastro.RazaoSocial,
            cadastro.Fantasia,
            cadastro.Telefone,
            cadastro.Email,
            new EnderecoResposta(cadastro.Cep, cadastro.Logradouro, cadastro.Numero, cadastro.Complemento, cadastro.Bairro, cadastro.Cidade, cadastro.Uf)));
    }

    // ───────────────────────── Apoio ─────────────────────────

    /// <summary>
    /// <c>clientes.telefone_completo</c> em modo <c>f</c> (Mecânico/Auxiliar) depende de
    /// <c>MechanicSeesCustomerPhone</c>, por isso precisa das settings do tenant (PLANO §6 item 14).
    /// </summary>

    /// <summary>
    /// Os números da ficha 360 (TELAS §3.14). Escrito pelo INTEGRADOR, e é por isso que estava
    /// zerado: `ClienteResumoFicha` precisa de OS, pesquisa, financeiro e veículos, e o dono do
    /// módulo `clientes` não vai ler tabela de outro módulo — ele deixou o `new (0, 0, …)` com o
    /// comentário dizendo que faltava ligar. Faltava mesmo: a ficha mostrava zero para todo cliente,
    /// inclusive para quem tinha dez OS entregues.
    ///
    /// Duas decisões aqui:
    ///
    /// · **Saldo em aberto só com o Financeiro ligado.** Sem o módulo, `receivables` não é alimentado
    ///   e somar zero daria "R$ 0,00 em aberto" — que a recepção leria como "este cliente não deve
    ///   nada", uma afirmação que o sistema não pode fazer. Desligado, vem `null`: a tela some com a
    ///   linha em vez de mentir.
    ///
    /// · **Ticket médio sobre OS ENTREGUES**, não sobre todas: OS aberta tem total parcial e ainda
    ///   vai mudar, e incluí-la faria o ticket médio cair a cada carro que entra na oficina.
    /// </summary>
    /// <remarks>Público para ter teste: `MareAuto.Tests` não tem `InternalsVisibleTo`.</remarks>
    public static async Task<ClienteResumoFicha> ResumoDaFichaAsync(AppDbContext db, Customer cliente, CancellationToken ct)
    {
        var os = db.ServiceOrders.AsNoTracking().Where(o => o.CustomerId == cliente.Id);

        var contagens = await os
            .GroupBy(_ => 1)
            .Select(g => new
            {
                Total = g.Count(),
                Abertas = g.Count(o => o.Status != ServiceOrderStatus.Delivered && o.Status != ServiceOrderStatus.Cancelled),
                // `Average` sobre conjunto vazio explode no provedor; a soma/contagem das entregues
                // divide no C#, que trata o zero sem drama.
                EntregueTotal = g.Sum(o => o.Status == ServiceOrderStatus.Delivered ? o.Total : 0m),
                Entregues = g.Count(o => o.Status == ServiceOrderStatus.Delivered),
            })
            .FirstOrDefaultAsync(ct);

        var notas = await db.SatisfactionSurveys.AsNoTracking()
            .Where(s => s.CustomerId == cliente.Id && s.Score != null)
            .Select(s => (int)s.Score!.Value)
            .ToListAsync(ct);

        var veiculos = await db.Vehicles.AsNoTracking()
            .CountAsync(v => v.CustomerId == cliente.Id && v.Status == VehicleStatus.Active, ct);

        var settings = await db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(s => s.TenantId == cliente.TenantId, ct);

        decimal? saldo = null;
        if (settings?.FinanceEnabled == true)
            saldo = await db.Receivables.AsNoTracking()
                .Where(r => r.CustomerId == cliente.Id && (r.Status == ReceivableStatus.Pending || r.Status == ReceivableStatus.Overdue))
                .SumAsync(r => r.Amount - r.PaidAmount, ct);

        return new ClienteResumoFicha(
            OsAbertas: contagens?.Abertas ?? 0,
            OsTotal: contagens?.Total ?? 0,
            UltimaVisita: cliente.LastVisitAt,
            TicketMedio: contagens is { Entregues: > 0 } c ? decimal.Round(c.EntregueTotal / c.Entregues, 2) : null,
            NpsMedio: notas.Count > 0 ? Math.Round(notas.Average(), 1) : null,
            SaldoEmAberto: saldo,
            Veiculos: veiculos);
    }
    private static async Task<bool> PodeVerTelefoneAsync(AppDbContext db, HttpContext ctx, CancellationToken ct)
    {
        var papel = Usuario.Papel(ctx);
        if (papel is null) return false;

        var modo = Permissoes.ModoDe(papel.Value, Permissoes.Clientes.TelefoneCompleto);
        if (modo != Permissoes.Modo.Flag) return modo is Permissoes.Modo.Total or Permissoes.Modo.Proprio;

        var settings = await db.TenantSettings.AsNoTracking().FirstOrDefaultAsync(ct);
        return Permissoes.ModoEfetivo(papel.Value, Permissoes.Clientes.TelefoneCompleto, settings) == Permissoes.Modo.Total;
    }

    /// <summary>Documento normalizado e válido, único por tenant (RN-02). Devolve <c>null</c> quando vazio.</summary>
    private static async Task<string?> ValidarDocumentoAsync(string? entrada, CustomerType tipo, ICustomerSearchService busca,
        Guid? clienteAtual, Dictionary<string, string> fields, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(entrada)) return null;

        var esperadoCnpj = tipo == CustomerType.Company;
        var normalizado = esperadoCnpj ? Documentos.NormalizarCnpj(entrada) : Documentos.NormalizarCpf(entrada);
        var valido = esperadoCnpj ? Documentos.CnpjValido(entrada) : Documentos.CpfValido(entrada);

        if (normalizado is null || !valido)
        {
            fields["documento"] = esperadoCnpj ? "CNPJ inválido. Confira os dígitos." : "CPF inválido. Confira os dígitos.";
            return null;
        }

        var existente = await busca.PorDocumentoAsync(normalizado, ct);
        if (existente is not null && existente.Id != clienteAtual)
        {
            fields["documento"] = esperadoCnpj
                ? $"Já existe um cliente com este CNPJ: {existente.Name}."
                : $"Já existe um cliente com este CPF: {existente.Name}.";
            fields["__duplicado"] = existente.Id.ToString();
            return null;
        }

        return normalizado;
    }

    /// <summary>
    /// Duplicidade de documento tem código próprio (<c>documento_duplicado</c>, API §4) com o id do
    /// cliente existente, para a tela oferecer "abrir o cliente que já existe".
    /// </summary>
    private static IResult RespostaDeValidacao(Dictionary<string, string> fields)
    {
        if (fields.TryGetValue("__duplicado", out var clienteId))
        {
            var mensagem = fields.TryGetValue("documento", out var m) ? m : "Já existe um cliente com este documento.";
            return Results.Conflict(new { error = mensagem, code = "documento_duplicado", clienteId });
        }
        fields.Remove("__duplicado");
        return Erros.Validacao(fields);
    }

    private static void ValidarComuns(ClienteRequest req, Dictionary<string, string> fields)
    {
        if (!string.IsNullOrWhiteSpace(req.Telefone2) && !Telefone.EhValido(req.Telefone2))
            fields["telefone2"] = "Segundo telefone inválido. Use DDD + número.";

        if (!string.IsNullOrWhiteSpace(req.Email) && (!req.Email.Contains('@') || req.Email.Length > 160))
            fields["email"] = "E-mail inválido.";

        if (req.DescontoPadrao is { } desconto && (desconto < 0 || desconto > 100))
            fields["descontoPadrao"] = "Desconto deve ficar entre 0 e 100 %.";

        if (!string.IsNullOrWhiteSpace(req.Uf) && req.Uf.Trim().Length != 2)
            fields["uf"] = "UF deve ter 2 letras (ex.: CE).";

        if (req.Nascimento is { } nascimento && nascimento > DateOnly.FromDateTime(DateTime.UtcNow))
            fields["nascimento"] = "Data de nascimento não pode ser no futuro.";

        if (req.Tipo == CustomerType.Individual && !string.IsNullOrWhiteSpace(req.NomeFantasia))
            fields["nomeFantasia"] = "Nome fantasia é só para pessoa jurídica.";
    }

    private static Dictionary<string, string> ValidarContato(ContatoRequest req, out string nome, out string telefone)
    {
        var fields = new Dictionary<string, string>();
        nome = req.Nome?.Trim() ?? string.Empty;
        telefone = string.Empty;

        if (nome.Length < 2) fields["nome"] = "Informe o nome do contato.";
        if (!Telefone.TryNormalizar(req.Telefone, out telefone))
            fields["telefone"] = "Telefone inválido. Use DDD + número, ex.: (85) 99999-0000.";
        if (!string.IsNullOrWhiteSpace(req.Email) && !req.Email.Contains('@'))
            fields["email"] = "E-mail inválido.";
        return fields;
    }

    /// <summary>Só um contato principal por cliente — o novo ganha e os outros são rebaixados.</summary>
    private static async Task DesmarcarOutrosPrincipaisAsync(AppDbContext db, Guid clienteId, Guid manter, CancellationToken ct)
    {
        var outros = await db.CustomerContacts
            .Where(c => c.CustomerId == clienteId && c.Id != manter && c.IsPrimary)
            .ToListAsync(ct);
        foreach (var c in outros) c.IsPrimary = false;
    }

    private static void Aplicar(Customer cliente, ClienteRequest req)
    {
        cliente.TradeName = cliente.Type == CustomerType.Company ? Limpar(req.NomeFantasia, 160) : null;
        cliente.Phone2 = Telefone.Normalizar(req.Telefone2);
        cliente.Email = Limpar(req.Email, 160)?.ToLowerInvariant();
        cliente.BirthDate = req.Nascimento;
        cliente.ZipCode = Telefone.SoDigitos(req.Cep ?? string.Empty) is { Length: 8 } cep ? cep : null;
        cliente.Street = Limpar(req.Logradouro, 160);
        cliente.Number = Limpar(req.Numero, 20);
        cliente.Complement = Limpar(req.Complemento, 80);
        cliente.District = Limpar(req.Bairro, 80);
        cliente.City = Limpar(req.Cidade, 80);
        cliente.State = Limpar(req.Uf, 2)?.ToUpperInvariant();
        cliente.Notes = Limpar(req.Observacoes, 4000);
        cliente.Tags = req.Tags is { Length: > 0 }
            ? req.Tags.Select(t => t.Trim()).Where(t => t.Length > 0).Distinct().Take(20).ToArray()
            : null;
        cliente.Source = Limpar(req.Origem, 40);
        cliente.ReferredByCustomerId = req.IndicadoPorClienteId;
        cliente.DefaultDiscountPercent = req.DescontoPadrao;
    }

    private static string? Limpar(string? valor, int max) =>
        string.IsNullOrWhiteSpace(valor) ? null : valor.Trim().Length <= max ? valor.Trim() : valor.Trim()[..max];

    private static string? FormatarDocumento(string? documento) => documento is null
        ? null
        : Documentos.TipoDe(documento) switch
        {
            Documentos.Tipo.Cpf => Documentos.FormatarCpf(documento),
            Documentos.Tipo.Cnpj => Documentos.FormatarCnpj(documento),
            _ => documento,
        };

    internal static string LinkOptOut(Customer cliente, IPublicLinkTokens tokens, IConfiguration cfg) =>
        $"{Auth.AuthEndpoints.BaseDoApp(cfg)}/p/optout/{tokens.Create(PublicLinkScopes.OptOut, cliente.Id, cliente.PublicTokenVersion)}";

    /// <summary>
    /// <c>Customer</c> → linha da lista. <c>public</c> como <c>OsMapas</c>/<c>BuscaMapas</c>, e pelo
    /// mesmo motivo: é o mapeamento do módulo e tem teste de unidade — inclusive o do selo de nível,
    /// que é dado de leitura embutido e não pode aparecer na linha do cliente errado.
    /// </summary>
    public static ClienteLista Linha(Customer c, bool telefoneCompleto, SeloDoClienteResponse? selo = null) => new(
        c.Id,
        c.Name,
        c.TradeName,
        c.Type,
        Rotulos.TipoDeCliente(c.Type),
        telefoneCompleto ? c.Phone : null,
        Telefone.Mascarar(c.Phone),
        c.PhoneIsWhatsApp,
        telefoneCompleto ? c.Document : null,
        telefoneCompleto ? FormatarDocumento(c.Document) : null,
        c.Email,
        c.City,
        c.Tags,
        c.LastVisitAt,
        new ConsentimentosResumo(c.WhatsAppTransactionalAllowed, c.WhatsAppMarketingAllowed),
        c.IsActive,
        selo);

    private static ContatoResposta Contato(CustomerContact c, bool telefoneCompleto) => new(
        c.Id,
        c.Name,
        c.RoleLabel,
        telefoneCompleto ? c.Phone : null,
        Telefone.Mascarar(c.Phone),
        c.Email,
        c.ReceivesMessages,
        c.IsPrimary,
        c.Notes);

    private static ConsentimentoResposta Consentimento(CustomerConsent c) => new(
        c.Id,
        c.Channel,
        Rotulos.CanalDeConsentimento(c.Channel),
        c.Purpose,
        Rotulos.FinalidadeDeConsentimento(c.Purpose),
        c.Granted,
        c.Source,
        Rotulos.OrigemDeConsentimento(c.Source),
        c.EvidenceText,
        c.CapturedByUserId,
        c.Ip,
        c.CreatedAt);

    /// <summary>
    /// Transferência de veículo entre clientes (API §4, RN-07) é do módulo `veiculos`: ele é dono da
    /// entidade <c>Vehicle</c> e do histórico que precisa seguir junto. Rota declarada lá.
    /// </summary>
    internal const string RotaTransferirVeiculo = "/api/clientes/{id}/veiculos/{veiculoId}/transferir";
}
