using MareAuto.API.Common;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.API.Endpoints.Financeiro;
using MareAuto.Infrastructure.Services.Email;
using MareAuto.Infrastructure.Services.Finance;
using MareAuto.Infrastructure.Services.Security;
using MareAuto.Infrastructure.Services.Storage;
using MareAuto.Infrastructure.Services.Team;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.API.Endpoints.Equipe;

/// <summary>
/// <c>/api/equipe</c> (API §2): lista de membros, convite por e-mail com papel (reaproveitando o
/// mecanismo de convite da fundação — token opaco com SHA-256 em <c>AppUser.InviteTokenHash</c>, aceite
/// em <c>POST /api/auth/convite/{token}/aceitar</c>), reenvio e cancelamento de convite, troca de papel,
/// ativar/desativar e o perfil do próprio usuário (dados, foto, tema, senha).
///
/// Usa o <see cref="AppUser"/> da fundação — nenhuma entidade nova. As regras de EQP-01/EQP-02
/// (Gerente não cria Owner; ninguém se rebaixa nem se desativa; o último Owner ativo é intocável)
/// ficam em <see cref="TeamRules"/>, puras e testáveis. Toda mutação grava <c>ActivityLog</c>.
/// </summary>
public sealed class EquipeEndpoints : IEndpointModule
{
    /// <summary>Código de erro das regras de equipe que não são validação de campo (API §0).</summary>
    public const string CodigoOperacaoInvalida = "operacao_invalida";

    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/equipe").WithTags("Equipe").RequireAuthorization();

        // Perfil antes do /{id:guid}: "perfil" não casa com a restrição de Guid, mas a ordem deixa a intenção clara.
        g.MapGet("/perfil", VerPerfil);
        g.MapPut("/perfil", SalvarPerfil);
        g.MapPut("/perfil/senha", TrocarSenhaDoPerfil);

        g.MapGet("/", Listar);
        g.MapGet("/{id:guid}", Detalhe);
        g.MapPost("/convites", Convidar);
        g.MapPost("/{id:guid}/reenviar-convite", ReenviarConvite);
        g.MapDelete("/{id:guid}/convite", CancelarConvite);
        g.MapPut("/{id:guid}", Atualizar);
        g.MapPatch("/{id:guid}/ativo", MudarAtivo);
        g.MapPost("/{id:guid}/conta-fixa-salario", GerarContaFixaDeSalario);

        // POST /{id}/reatribuir-os (API §2, EQP-04/P1) NÃO é mapeado aqui: a ação mexe em ServiceOrder,
        // entidade do módulo `os`, e a permissão é `execucao.reatribuir_lote`. O dono da rota é
        // `execucao`; a equipe entrega só a tela (features/equipe/reassign-modal).
    }

    // ───────────────────────── Leitura ─────────────────────────

    /// <summary>Lista paginada com papel, status e último acesso; filtros <c>q</c>, <c>papel</c>, <c>ativo</c>, <c>status</c>.</summary>
    private static async Task<IResult> Listar(AppDbContext db, IFileStorage storage, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Equipe.Ver) is { } erro) return erro;

        var p = Paginacao.Ler(ctx.Request);
        var query = db.AppUsers.AsNoTracking().Include(u => u.Branch).AsQueryable();

        if (!string.IsNullOrWhiteSpace(p.Q))
        {
            var termo = $"%{p.Q.Trim()}%";
            query = query.Where(u => EF.Functions.ILike(u.Name, termo) || EF.Functions.ILike(u.Email, termo));
        }

        var papelFiltro = ctx.Request.Query["papel"].FirstOrDefault();
        if (UserRoles.TryParse(papelFiltro, out var papel)) query = query.Where(u => u.Role == papel);

        if (bool.TryParse(ctx.Request.Query["ativo"].FirstOrDefault(), out var ativo)) query = query.Where(u => u.IsActive == ativo);

        var total = await query.CountAsync(ct);
        // Ordem fixa: ativos primeiro, depois papel na ordem canônica (O G R C M A F E) e nome.
        var itens = await query
            .OrderByDescending(u => u.IsActive)
            .ThenBy(u => u.Role)
            .ThenBy(u => u.Name)
            .Aplicar(p)
            .ToListAsync(ct);

        var agora = DateTime.UtcNow;
        var filtroStatus = ctx.Request.Query["status"].FirstOrDefault();

        // Salário só para quem pode ver dinheiro. UMA consulta para o lote inteiro, não uma por
        // linha — a lista da equipe é curta, mas o hábito é o que mantém a tela rápida.
        var veDinheiro = Permissoes.Pode(ctx, Permissoes.Financeiro.Ver);
        var comContaFixa = await ChavesComContaFixaAsync(db, itens.Select(u => u.Id), ct);

        var membros = itens
            .Select(u => Mapear(u, agora, storage, null, veDinheiro, comContaFixa.Contains(u.Id)))
            .ToList();
        if (Enum.TryParse<MembroStatus>(filtroStatus, ignoreCase: true, out var status))
        {
            // Status é derivado (senha + convite + ativo), então o recorte acontece depois da consulta;
            // a equipe de uma oficina tem dezenas de linhas, não milhares.
            membros = membros.Where(m => m.Status == status).ToList();
            total = membros.Count;
        }

        return Results.Ok(Paginacao.Montar(membros, total, p));
    }

    /// <summary>Detalhe: quem tem <c>equipe.ver</c> ou o próprio usuário (API §2).</summary>
    private static async Task<IResult> Detalhe(Guid id, AppDbContext db, IFileStorage storage, HttpContext ctx, CancellationToken ct)
    {
        if (Usuario.UserId(ctx) != id && Permissoes.Exigir(ctx, Permissoes.Equipe.Ver) is { } erro) return erro;

        var u = await db.AppUsers.AsNoTracking().Include(x => x.Branch).FirstOrDefaultAsync(x => x.Id == id, ct);
        if (u is null) return NaoEncontrado();

        var veDinheiro = Permissoes.Pode(ctx, Permissoes.Financeiro.Ver);
        var comContaFixa = await ChavesComContaFixaAsync(db, [u.Id], ct);
        return Results.Ok(Mapear(u, DateTime.UtcNow, storage, null, veDinheiro, comContaFixa.Contains(u.Id)));
    }

    // ───────────────────────── Convite ─────────────────────────

    /// <summary>
    /// Cria o membro com convite pendente (sem senha), publica <c>team.invited</c> e manda o convite
    /// por e-mail. O link TAMBÉM volta na resposta (EQP-02): o e-mail pode não sair — servidor sem
    /// SES, caixa que recusa — e aí quem convidou passa o link pelo WhatsApp e ninguém fica parado.
    /// </summary>
    private static async Task<IResult> Convidar(ConvidarRequest req, AppDbContext db, IPasswordService senhas, IUnitOfWork uow,
        IActivityLogger log, IConfiguration cfg, EntregaDeAcessoPorEmail entrega, IFileStorage storage, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Equipe.Convidar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var fields = new Dictionary<string, string>();
        var nome = req.Nome?.Trim();
        var email = req.Email?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(nome) || nome.Length < 2) fields["nome"] = "Informe o nome de quem você está convidando.";
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@') || email.Length > 160) fields["email"] = "Informe um e-mail válido para o convite.";
        if (!string.IsNullOrWhiteSpace(req.Telefone) && !Telefone.EhValido(req.Telefone))
            fields["telefone"] = "Telefone inválido. Use DDD + número, ex.: (85) 99999-0000.";
        if (!UserRoles.TryParse(req.Papel, out var papel)) fields["papel"] = "Escolha um papel para o convidado.";
        if (fields.Count > 0) return Erros.Validacao(fields);

        var atorPapel = Usuario.Papel(ctx) ?? UserRole.Receptionist;
        if (TeamRules.PodeAtribuirPapel(atorPapel, papel) != TeamRuleFailure.Nenhuma)
            return Erros.BadRequest("Só o dono da oficina pode convidar outro dono. Escolha outro papel.", Erros.Codigos.PapelNaoPermitido);

        // E-mail é único por tenant (DOMINIO §2.1): a mesma pessoa pode existir em duas oficinas.
        if (await db.AppUsers.AnyAsync(u => u.Email == email, ct))
            return Erros.Conflict("Já existe alguém na equipe com este e-mail.", Erros.Codigos.EmailJaCadastrado);

        var filial = await db.Branches.Where(b => b.IsDefault).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null) return Erros.Unauthorized();

        var membro = new AppUser
        {
            TenantId = tenantId,
            Name = Corta(nome!, 120),
            Email = email!,
            Role = papel,
            Phone = Telefone.Normalizar(req.Telefone),
            BranchId = filial,
            IsActive = true,
            NotifyByWhatsApp = true,
            CalendarColor = CorPadrao(papel),
        };
        var (token, hash) = senhas.NovoToken();
        var expira = DateTime.UtcNow.Add(SeedData.ValidadeDoConvite);
        membro.InviteTokenHash = hash;
        membro.InviteExpiresAt = expira;
        db.AppUsers.Add(membro);

        var conviteUrl = LinkDoConvite(cfg, token);
        db.AddEvent(new TeamInvitedEvent(tenantId, membro.Id, membro.Name, membro.Email, membro.Role.ToString(),
            conviteUrl, expira, tenant.NomeExibicao, Usuario.UserId(ctx)));
        log.Log("AppUser", membro.Id, "equipe.convidado", new { email = membro.Email, papel = membro.Role.ToString() }, highlight: true);
        await uow.CommitAsync(ct);

        // Depois do commit, nunca antes: o convite só vale com o hash do token gravado. Falha de
        // envio não desfaz o convite nem muda a resposta — o link continua vindo nela (EQP-02), e o
        // motivo de não ter saído fica no log. Ver EntregaDeAcessoPorEmail.
        await entrega.ConviteDeEquipeAsync(membro.Email, membro.Name, tenant.NomeExibicao,
            Rotulos.Papel(membro.Role), conviteUrl, expira, ct);

        return Results.Created($"/api/equipe/{membro.Id}",
            new ConviteCriadoResponse(membro.Id, conviteUrl, expira, Mapear(membro, DateTime.UtcNow, storage)));
    }

    /// <summary>Novo token de 7 dias para quem ainda não aceitou (o antigo deixa de valer).</summary>
    private static async Task<IResult> ReenviarConvite(Guid id, AppDbContext db, IPasswordService senhas, IUnitOfWork uow,
        IActivityLogger log, IConfiguration cfg, EntregaDeAcessoPorEmail entrega, IFileStorage storage, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Equipe.Convidar) is { } erro) return erro;
        if (!Usuario.TryTenant(ctx, out var tenantId)) return Erros.Unauthorized();

        var membro = await db.AppUsers.Include(u => u.Branch).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (membro is null) return NaoEncontrado();
        if (TeamRules.PodeMexerNoConvite(membro) != TeamRuleFailure.Nenhuma)
            return Erros.BadRequest("Esta pessoa já aceitou o convite. Use \"Recuperar senha\" se ela não conseguir entrar.", CodigoOperacaoInvalida);

        var tenant = await db.Tenants.AsNoTracking().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (tenant is null) return Erros.Unauthorized();

        var (token, hash) = senhas.NovoToken();
        var expira = DateTime.UtcNow.Add(SeedData.ValidadeDoConvite);
        membro.InviteTokenHash = hash;
        membro.InviteExpiresAt = expira;
        membro.IsActive = true;

        var conviteUrl = LinkDoConvite(cfg, token);
        db.AddEvent(new TeamInvitedEvent(tenantId, membro.Id, membro.Name, membro.Email, membro.Role.ToString(),
            conviteUrl, expira, tenant.NomeExibicao, Usuario.UserId(ctx)));
        log.Log("AppUser", membro.Id, "equipe.convite_reenviado", new { email = membro.Email, expiraEm = expira });
        await uow.CommitAsync(ct);

        // "Reenviar" é o botão que a recepção aperta justamente quando a pessoa diz que não recebeu:
        // aqui o e-mail SAIR é o ponto do endpoint, e o link na resposta é o plano B.
        await entrega.ConviteDeEquipeAsync(membro.Email, membro.Name, tenant.NomeExibicao,
            Rotulos.Papel(membro.Role), conviteUrl, expira, ct);

        return Results.Ok(new ConviteCriadoResponse(membro.Id, conviteUrl, expira, Mapear(membro, DateTime.UtcNow, storage)));
    }

    /// <summary>
    /// Cancela um convite pendente. Quem nunca entrou não tem histórico (OS, apontamento, log de ator),
    /// então a linha sai do banco em vez de virar um "inativo" que polui a lista para sempre.
    /// </summary>
    private static async Task<IResult> CancelarConvite(Guid id, AppDbContext db, IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Equipe.Convidar) is { } erro) return erro;

        var membro = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (membro is null) return NaoEncontrado();
        if (TeamRules.PodeMexerNoConvite(membro) != TeamRuleFailure.Nenhuma)
            return Erros.BadRequest("Esta pessoa já aceitou o convite. Para tirá-la da equipe, desative o acesso.", CodigoOperacaoInvalida);

        log.Log("AppUser", membro.Id, "equipe.convite_cancelado", new { email = membro.Email, papel = membro.Role.ToString() }, highlight: true);
        db.AppUsers.Remove(membro);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ───────────────────────── Edição ─────────────────────────

    /// <summary>
    /// Nome, papel, telefone, especialidades, comissão padrão, cor e filial (API §2). A troca de papel
    /// vale no PRÓXIMO acesso: o papel vive no claim <c>role</c> do access token (8 h) e não se revoga a
    /// sessão por isso — fica auditado com <c>highlight</c> e a resposta avisa a tela.
    /// </summary>
    private static async Task<IResult> Atualizar(Guid id, AtualizarMembroRequest req, AppDbContext db, IActivityLogger log,
        IFileStorage storage, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Equipe.Editar) is { } erro) return erro;

        var membro = await db.AppUsers.Include(u => u.Branch).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (membro is null) return NaoEncontrado();

        var fields = new Dictionary<string, string>();
        var nome = req.Nome?.Trim();
        if (req.Nome is not null && (string.IsNullOrWhiteSpace(nome) || nome.Length < 2)) fields["nome"] = "Informe o nome do membro.";
        if (!string.IsNullOrWhiteSpace(req.Telefone) && !Telefone.EhValido(req.Telefone))
            fields["telefone"] = "Telefone inválido. Use DDD + número, ex.: (85) 99999-0000.";
        if (req.ComissaoPercentual is { } c && (c < 0 || c > 100)) fields["comissaoPercentual"] = "A comissão vai de 0 a 100%.";
        if (req.Cor is not null && req.Cor.Length > 0 && !CorValida(req.Cor)) fields["cor"] = "Use uma cor no formato #RRGGBB.";

        UserRole? novoPapel = null;
        if (req.Papel is not null)
        {
            if (!UserRoles.TryParse(req.Papel, out var papel)) fields["papel"] = "Papel desconhecido.";
            else novoPapel = papel;
        }
        if (req.FilialId is { } filialId && !await db.Branches.AnyAsync(b => b.Id == filialId, ct))
            fields["filialId"] = "Filial não encontrada.";
        if (fields.Count > 0) return Erros.Validacao(fields);

        var atorId = Usuario.UserId(ctx) ?? Guid.Empty;
        var atorPapel = Usuario.Papel(ctx) ?? UserRole.Receptionist;

        var papelAnterior = membro.Role;
        if (novoPapel is { } papelNovo && papelNovo != papelAnterior)
        {
            var ownersAtivos = await db.AppUsers.CountAsync(u => u.Role == UserRole.Owner && u.IsActive, ct);
            if (ErroDeRegra(TeamRules.PodeTrocarPapel(atorId, atorPapel, membro, papelNovo, ownersAtivos), "papel") is { } falha)
                return falha;
            membro.Role = papelNovo;
        }

        if (nome is not null) membro.Name = Corta(nome, 120);
        if (req.Telefone is not null) membro.Phone = Telefone.Normalizar(req.Telefone);
        if (req.Especialidades is not null)
        {
            // Array vazio limpa a lista (a coluna é text[] anulável, não um array vazio).
            var especialidades = req.Especialidades
                .Where(e => !string.IsNullOrWhiteSpace(e))
                .Select(e => Corta(e.Trim(), 40))
                .Take(12)
                .ToArray();
            membro.Specialties = especialidades.Length > 0 ? especialidades : null;
        }
        if (req.AtendeNoPatio is { } atende)
        {
            // Recusa em vez de ignorar: marcar "também mecânico" numa recepcionista não é pedido
            // que o servidor deva atender em silêncio — quem mandou isso entendeu errado a tela,
            // e ignorar calado esconde o engano até alguém procurar a pessoa na agenda.
            if (atende && !UserRoles.AceitaAtenderNoPatio(membro.Role))
                return Erros.Validacao(new Dictionary<string, string>
                {
                    ["atendeNoPatio"] = $"\"Também atende no pátio\" vale só para Dono e Gerente. {Rotulos.Papel(membro.Role)} já aparece como responsável conforme o papel.",
                });

            membro.AtendeNoPatio = atende;
        }
        // Trocar para um papel que não aceita o marcador desliga o marcador junto: Dono que vira
        // Recepção não pode continuar na lista de mecânicos por uma coluna que ninguém mais vê.
        if (!UserRoles.AceitaAtenderNoPatio(membro.Role)) membro.AtendeNoPatio = false;

        // Salário é DADO SENSÍVEL e tem permissão própria: `equipe.ver` é Dono e Gerente, mas
        // quem decide o que a oficina paga é `financeiro.pagar`. Recusa em vez de ignorar — quem
        // mandou o campo sem poder precisa saber que não entrou.
        if (req.SalarioMensal is not null || req.DiaDoPagamento is not null)
        {
            if (Permissoes.Exigir(ctx, Permissoes.Financeiro.Pagar) is { } semDinheiro) return semDinheiro;

            if (req.SalarioMensal is { } salario)
            {
                if (salario < 0m)
                    return Erros.Validacao(new Dictionary<string, string> { ["salarioMensal"] = "O salário não pode ser negativo." });

                // Zero LIMPA o campo: "não tem salário cadastrado" e "salário zero" são a mesma
                // coisa na prática, e guardar 0 faria a conta fixa nascer sem valor.
                membro.SalarioMensal = salario > 0m ? Math.Round(salario, 2, MidpointRounding.AwayFromZero) : null;
            }

            if (req.DiaDoPagamento is { } dia)
                membro.DiaDoPagamento = dia is >= 1 and <= 31 ? dia : null;
        }

        if (req.ComissaoPercentual is not null) membro.DefaultCommissionPercent = req.ComissaoPercentual;
        if (req.Cor is not null) membro.CalendarColor = req.Cor.Length == 0 ? null : req.Cor.ToLowerInvariant();
        if (req.FilialId is not null) membro.BranchId = req.FilialId;
        if (req.NotificarPorWhatsApp is not null) membro.NotifyByWhatsApp = req.NotificarPorWhatsApp.Value;
        membro.UpdatedAt = DateTime.UtcNow;

        var trocouPapel = membro.Role != papelAnterior;
        log.Log("AppUser", membro.Id, trocouPapel ? TeamRules.AcaoPapelAlterado : "equipe.editado",
            trocouPapel
                ? TeamRules.AuditoriaDeTrocaDePapel(papelAnterior, membro.Role)
                : new { nome = membro.Name, telefone = membro.Phone, especialidades = membro.Specialties, comissao = membro.DefaultCommissionPercent },
            highlight: trocouPapel);

        try
        {
            await db.SaveChangesAsync(ct);
        }
        catch (DbUpdateConcurrencyException)
        {
            return Erros.ConflitoEdicao();
        }

        // A filial pode ter mudado: busca o nome novo para a resposta não mostrar o anterior.
        var filialNome = membro.BranchId is { } novaFilial
            ? await db.Branches.Where(b => b.Id == novaFilial).Select(b => b.Name).FirstOrDefaultAsync(ct)
            : null;
        var veDinheiro = Permissoes.Pode(ctx, Permissoes.Financeiro.Ver);
        var comContaFixa = await ChavesComContaFixaAsync(db, [membro.Id], ct);

        return Results.Ok(new
        {
            membro = Mapear(membro, DateTime.UtcNow, storage, filialNome, veDinheiro, comContaFixa.Contains(membro.Id)),
            papelVigenteNoProximoAcesso = trocouPapel,
        });
    }

    /// <summary>
    /// Ativa ou desativa (API §2). Desativar preserva o histórico (EQP-02) e derruba as sessões vivas —
    /// sem isso o refresh token continuaria valendo por 30 dias.
    /// </summary>
    private static async Task<IResult> MudarAtivo(Guid id, AtivoRequest req, AppDbContext db, IActivityLogger log,
        IFileStorage storage, HttpContext ctx, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Equipe.Editar) is { } erro) return erro;

        var membro = await db.AppUsers.Include(u => u.Branch).FirstOrDefaultAsync(u => u.Id == id, ct);
        if (membro is null) return NaoEncontrado();

        var atorId = Usuario.UserId(ctx) ?? Guid.Empty;
        var atorPapel = Usuario.Papel(ctx) ?? UserRole.Receptionist;
        var ownersAtivos = await db.AppUsers.CountAsync(u => u.Role == UserRole.Owner && u.IsActive, ct);
        if (ErroDeRegra(TeamRules.PodeMudarAtivo(atorId, atorPapel, membro, req.Ativo, ownersAtivos), "ativo") is { } falha)
            return falha;

        if (membro.IsActive != req.Ativo)
        {
            membro.IsActive = req.Ativo;
            membro.UpdatedAt = DateTime.UtcNow;
            if (!req.Ativo)
            {
                var agora = DateTime.UtcNow;
                var vivos = await db.RefreshTokens.Where(r => r.UserId == membro.Id && r.RevokedAt == null && r.ExpiresAt > agora).ToListAsync(ct);
                foreach (var r in vivos) r.RevokedAt = agora;
            }
            log.Log("AppUser", membro.Id, req.Ativo ? "equipe.ativado" : "equipe.desativado", new { ativo = req.Ativo }, highlight: true);
            await db.SaveChangesAsync(ct);
        }

        return Results.Ok(Mapear(membro, DateTime.UtcNow, storage));
    }

    // ───────────────────────── Perfil (próprio usuário) ─────────────────────────

    private static async Task<IResult> VerPerfil(AppDbContext db, IFileStorage storage, HttpContext ctx, CancellationToken ct)
    {
        var userId = Usuario.UserId(ctx);
        if (userId is null) return Erros.Unauthorized();

        var u = await db.AppUsers.AsNoTracking().Include(x => x.Branch).FirstOrDefaultAsync(x => x.Id == userId, ct);
        return u is null ? NaoEncontrado() : Results.Ok(MapearPerfil(u, storage));
    }

    /// <summary>Nome, telefone, foto (chave de <c>POST /api/arquivos</c>), tema/densidade e aviso por WhatsApp.</summary>
    private static async Task<IResult> SalvarPerfil(AtualizarPerfilRequest req, AppDbContext db, IActivityLogger log,
        IFileStorage storage, HttpContext ctx, CancellationToken ct)
    {
        var userId = Usuario.UserId(ctx);
        if (userId is null) return Erros.Unauthorized();

        var u = await db.AppUsers.Include(x => x.Branch).FirstOrDefaultAsync(x => x.Id == userId, ct);
        if (u is null) return NaoEncontrado();

        var fields = new Dictionary<string, string>();
        var nome = req.Nome?.Trim();
        if (req.Nome is not null && (string.IsNullOrWhiteSpace(nome) || nome.Length < 2)) fields["nome"] = "Informe seu nome.";
        if (!string.IsNullOrWhiteSpace(req.Telefone) && !Telefone.EhValido(req.Telefone))
            fields["telefone"] = "Telefone inválido. Use DDD + número, ex.: (85) 99999-0000.";
        if (req.Preferencias?.Tema is { } tema && tema.Length > 0 && !PreferenciasDto.TemasValidos.Contains(tema))
            fields["preferencias.tema"] = "Tema inválido. Use claro, escuro ou do sistema.";
        if (req.Preferencias?.Densidade is { } densidade && densidade.Length > 0 && !PreferenciasDto.DensidadesValidas.Contains(densidade))
            fields["preferencias.densidade"] = "Densidade inválida.";
        // A CHAVE é o que vai para a coluna (varchar(500)), então é o tamanho dela que se mede. Medir
        // o que chegou rejeitaria a foto no dia do S3: a URL pré-assinada passa dos 400 caracteres
        // sozinha (credencial, data, validade e assinatura na query), e a pessoa levaria um
        // "endereço muito longo" sem ter digitado endereço nenhum.
        var avatar = EnderecoDeArquivo.ParaGravar(req.AvatarUrl);
        if (avatar is { Length: > 400 }) fields["avatarUrl"] = "Endereço da foto muito longo.";
        if (fields.Count > 0) return Erros.Validacao(fields);

        if (nome is not null) u.Name = Corta(nome, 120);
        if (req.Telefone is not null) u.Phone = Telefone.Normalizar(req.Telefone);
        // A foto entra pela CHAVE, não pela URL que o upload devolveu: no S3 aquela URL é
        // pré-assinada e vence em uma hora, e gravada ela levaria o avatar da pessoa consigo. Quem
        // monta a URL de volta é `FotoDePerfil`, a cada leitura.
        if (req.AvatarUrl is not null) u.AvatarUrl = avatar is { Length: > 0 } ? avatar : null;
        if (req.NotificarPorWhatsApp is not null) u.NotifyByWhatsApp = req.NotificarPorWhatsApp.Value;
        if (req.Preferencias is not null)
        {
            var atual = PreferenciasJson.Ler(u.PreferencesJson);
            u.PreferencesJson = PreferenciasJson.Gravar(new PreferenciasDto(
                string.IsNullOrWhiteSpace(req.Preferencias.Tema) ? atual.Tema : req.Preferencias.Tema,
                string.IsNullOrWhiteSpace(req.Preferencias.Densidade) ? atual.Densidade : req.Preferencias.Densidade));
        }
        u.UpdatedAt = DateTime.UtcNow;

        log.Log("AppUser", u.Id, "perfil.editado", new { nome = u.Name, telefone = u.Phone, avatar = u.AvatarUrl is not null });
        await db.SaveChangesAsync(ct);
        return Results.Ok(MapearPerfil(u, storage));
    }

    /// <summary>
    /// Mesma regra de <c>PUT /api/auth/senha</c> (confere a senha atual, aplica a política e derruba as
    /// sessões). A rota existe porque a tela de Perfil é da equipe (API §2) e o front já chama este caminho.
    /// </summary>
    private static async Task<IResult> TrocarSenhaDoPerfil(TrocarSenhaPerfilRequest req, AppDbContext db, IPasswordService senhas,
        IActivityLogger log, HttpContext ctx, CancellationToken ct)
    {
        var userId = Usuario.UserId(ctx);
        if (userId is null) return Erros.Unauthorized();

        var fields = new Dictionary<string, string>();
        if (string.IsNullOrEmpty(req.SenhaAtual)) fields["senhaAtual"] = "Informe a senha atual.";
        if (senhas.ValidarPolitica(req.NovaSenha) is { } erro) fields["novaSenha"] = erro;
        if (fields.Count > 0) return Erros.Validacao(fields);

        var u = await db.AppUsers.FirstOrDefaultAsync(x => x.Id == userId, ct);
        if (u is null || !u.IsActive) return Erros.Forbidden("Usuário desativado. Fale com o gerente.", Erros.Codigos.UsuarioInativo);
        if (!senhas.Verify(u, req.SenhaAtual!))
            return Erros.Validacao(new Dictionary<string, string> { ["senhaAtual"] = "Senha atual incorreta." });

        u.PasswordHash = senhas.Hash(u, req.NovaSenha!);
        u.UpdatedAt = DateTime.UtcNow;

        var agora = DateTime.UtcNow;
        var vivos = await db.RefreshTokens.Where(r => r.UserId == u.Id && r.RevokedAt == null && r.ExpiresAt > agora).ToListAsync(ct);
        foreach (var r in vivos) r.RevokedAt = agora;

        log.Log("AppUser", u.Id, "perfil.senha_alterada", highlight: true);
        await db.SaveChangesAsync(ct);
        return Results.NoContent();
    }

    // ───────────────────────── Utilitários ─────────────────────────

    private static IResult NaoEncontrado() => Erros.NotFound("Membro da equipe não encontrado.");

    /// <summary>Traduz a falha de <see cref="TeamRules"/> no erro da API (§0, §2); <c>null</c> quando liberou.</summary>
    private static IResult? ErroDeRegra(TeamRuleFailure falha, string campo) => falha switch
    {
        TeamRuleFailure.Nenhuma => null,
        TeamRuleFailure.PapelNaoPermitido => Erros.BadRequest(
            "Só o dono da oficina pode mexer no papel de um dono.", Erros.Codigos.PapelNaoPermitido,
            new Dictionary<string, string> { [campo] = "Ação permitida apenas ao dono." }),
        TeamRuleFailure.UltimoOwner => Erros.BadRequest(
            "Esta é a única pessoa com papel de dono ativa. Promova outra pessoa a dono antes de mudar esta.",
            Erros.Codigos.UltimoOwner),
        TeamRuleFailure.AlvoProprio => Erros.BadRequest(
            "Você não pode mudar o próprio papel nem desativar o próprio acesso. Peça a outro dono ou gerente.",
            CodigoOperacaoInvalida),
        _ => Erros.BadRequest("Esta pessoa já aceitou o convite.", CodigoOperacaoInvalida),
    };

    private static string LinkDoConvite(IConfiguration cfg, string token) =>
        $"{Auth.AuthEndpoints.BaseDoApp(cfg)}/convite/{token}";

    /// <param name="veDinheiro">
    /// Quem tem <c>financeiro.ver</c>. Salário é dado sensível: sem isso os campos saem NULOS, e
    /// nulo aqui quer dizer "não dá para saber" — não "esta pessoa não tem salário".
    /// </param>
    /// <param name="temContaFixa">Já existe conta fixa do salário desta pessoa.</param>
    /// <summary>
    /// <c>POST /api/equipe/{id}/conta-fixa-salario</c> — o salário da ficha vira uma conta fixa
    /// mensal (FIN-05).
    ///
    /// <para>
    /// <b>Não é folha de pagamento, e isso é decisão.</b> O sistema REPETE o valor que alguém
    /// definiu; não calcula nada. Hora extra, falta, adiantamento e encargo dependem do ponto e do
    /// contador, e um salário calculado errado é pior que salário nenhum — alguém paga o chute.
    /// Mudou o valor, muda a regra, e vale para a frente.
    /// </para>
    ///
    /// <para>
    /// Idempotente por <c>payroll|{usuarioId}</c>: chamar duas vezes devolve a MESMA regra. Sem
    /// isso, dois cliques fariam o mesmo salário sair duas vezes todo mês.
    /// </para>
    /// </summary>
    private static async Task<IResult> GerarContaFixaDeSalario(Guid id, ContaFixaDeSalarioRequest? req,
        AppDbContext db, IPayableScheduleService contasFixas, HttpContext ctx, CancellationToken ct)
    {
        if (await FinanceiroAcesso.ExigirAsync(ctx, db, Permissoes.Financeiro.Pagar, ct) is { } erro) return erro;

        var membro = await db.AppUsers.FirstOrDefaultAsync(u => u.Id == id, ct);
        if (membro is null) return NaoEncontrado();

        var valor = req?.Valor ?? membro.SalarioMensal ?? 0m;
        if (valor <= 0m)
            return Erros.Validacao(new Dictionary<string, string>
            {
                ["salarioMensal"] = "Informe o salário desta pessoa antes de gerar a conta fixa.",
            });

        var dia = req?.DiaDoPagamento ?? membro.DiaDoPagamento ?? 5;
        if (dia is < 1 or > 31) dia = 5;

        var categoria = await db.ExpenseCategories.AsNoTracking()
            .Where(c => c.Code == ExpenseCategoryCodes.Payroll && c.IsActive)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(ct);

        if (categoria is null)
            return Erros.Conflict("A categoria \"Salários e pró-labore\" não existe nesta oficina. "
                + "Restaure as categorias padrão em Configurações.", Erros.Codigos.OperacaoInvalida);

        // A âncora é o PRÓXIMO dia de pagamento, nunca um do passado: gerar a conta fixa em 20/12
        // não pode fazer nascer a de dezembro já vencida.
        var hoje = DateOnly.FromDateTime(DateTime.UtcNow);
        var inicio = new DateOnly(hoje.Year, hoje.Month, Math.Min(dia, DateTime.DaysInMonth(hoje.Year, hoje.Month)));
        if (inicio < hoje) inicio = inicio.AddMonths(1);

        var (regra, geradas, falha) = await contasFixas.CriarAsync(new PedidoDeContaFixa(
            Usuario.Tenant(ctx), categoria.Value, $"Salário de {membro.Name}", valor,
            RecurrenceFrequency.Monthly, inicio,
            DiaDoMes: dia, Favorecido: membro.Name,
            Origem: PayableOrigin.Payroll,
            ChaveDeOrigem: Infrastructure.Services.Finance.PayableAutomation.ChaveDoSalario(membro.Id),
            AtorId: Usuario.UserId(ctx)), ct);

        if (falha is not null) return FinanceiroAcesso.ErroHttp(falha);

        // Grava o que foi usado, para a ficha e a regra não discordarem no mês seguinte.
        membro.SalarioMensal = Math.Round(valor, 2, MidpointRounding.AwayFromZero);
        membro.DiaDoPagamento = dia;
        await db.SaveChangesAsync(ct);

        return Results.Ok(new
        {
            contaFixaId = regra!.Id,
            // A PRIMEIRA criada, não `regra.NextDueDate` — que é a próxima A GERAR e já pulou as
            // que couberam na janela de adiantamento. A tela diz "a primeira vence em…", e com o
            // NextDueDate ela anunciava março quando a primeira era janeiro.
            primeiroVencimento = geradas.Count > 0 ? geradas[0].DueDate : regra.NextDueDate,
            proximoVencimento = regra.NextDueDate,
            geradas = geradas.Count,
        });
    }

    /// <summary>
    /// Quem, do lote, já tem conta fixa de salário (ativa ou pausada). Encerrada não conta: a
    /// pessoa pode voltar a ter salário, e o botão precisa estar lá para isso.
    /// </summary>
    private static async Task<HashSet<Guid>> ChavesComContaFixaAsync(AppDbContext db, IEnumerable<Guid> ids,
        CancellationToken ct)
    {
        var lista = ids.Distinct().ToList();
        if (lista.Count == 0) return [];

        var chaves = lista.ToDictionary(Infrastructure.Services.Finance.PayableAutomation.ChaveDoSalario);
        var achadas = await db.PayableSchedules.AsNoTracking()
            .Where(r => r.SourceKey != null && chaves.Keys.Contains(r.SourceKey)
                && r.Status != Domain.Enums.PayableScheduleStatus.Ended)
            .Select(r => r.SourceKey!)
            .ToListAsync(ct);

        return achadas.Select(c => chaves[c]).ToHashSet();
    }

    private static MembroDto Mapear(AppUser u, DateTime agora, IFileStorage storage, string? filial = null,
        bool veDinheiro = false, bool temContaFixa = false)
    {
        var status = TeamRules.Status(u, agora);
        return new MembroDto(
            u.Id,
            u.Name,
            u.Email,
            u.Role.ToString(),
            Rotulos.Papel(u.Role),
            status,
            Rotulos.StatusMembro(status),
            u.IsActive,
            u.Phone,
            Telefone.Formatar(u.Phone),
            FotoDePerfil.Url(storage, u),
            u.CalendarColor,
            u.Specialties ?? [],
            u.AtendeNoPatio,
            veDinheiro ? u.SalarioMensal : null,
            veDinheiro ? u.DiaDoPagamento : null,
            temContaFixa,
            Rotulos.PapelCompleto(u.Role, u.AtendeNoPatio),
            u.DefaultCommissionPercent,
            u.NotifyByWhatsApp,
            u.BranchId,
            filial ?? u.Branch?.Name,
            u.LastLoginAt,
            TeamRules.ConvitePendente(u) ? u.InviteExpiresAt : null,
            u.CreatedAt);
    }

    private static PerfilResponse MapearPerfil(AppUser u, IFileStorage storage) => new(
        u.Id,
        u.Name,
        u.Email,
        u.Role.ToString(),
        Rotulos.Papel(u.Role),
        u.Phone,
        Telefone.Formatar(u.Phone),
        FotoDePerfil.Url(storage, u),
        u.CalendarColor,
        u.Specialties ?? [],
        u.NotifyByWhatsApp,
        PreferenciasJson.Ler(u.PreferencesJson),
        u.BranchId,
        u.Branch?.Name,
        u.LastLoginAt);

    private static string Corta(string valor, int max) => valor.Length <= max ? valor : valor[..max];

    private static bool CorValida(string cor) =>
        cor.Length == 7 && cor[0] == '#' && cor[1..].All(char.IsAsciiHexDigit);

    /// <summary>Cor inicial na agenda por papel, para dois mecânicos não nascerem com a mesma cor do dono.</summary>
    private static string CorPadrao(UserRole papel) => papel switch
    {
        UserRole.Owner => "#0e7490",
        UserRole.Manager => "#b54708",
        UserRole.Receptionist => "#027a48",
        UserRole.Sales => "#175cd3",
        UserRole.Mechanic => "#6941c6",
        UserRole.MechanicAssistant => "#c11574",
        UserRole.Finance => "#b42318",
        _ => "#344054",
    };
}
