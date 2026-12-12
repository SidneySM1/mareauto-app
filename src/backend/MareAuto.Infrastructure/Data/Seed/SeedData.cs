using System.Globalization;
using System.Text;
using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Common;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Orquestração de arranque e provisionamento (CONTEXTO §4.5; PLANO §4.1). Este arquivo é da
/// fundação; cada módulo entrega <c>SeedData.&lt;Modulo&gt;.cs</c> (partial) e registra seus hooks em
/// <see cref="PorTenant"/> (roda em TODO provisionamento: catálogo, tipos de manutenção, templates…)
/// e <see cref="Demo"/> (só no tenant de demonstração: clientes, veículos, OS…) a partir do seu
/// <c>Add&lt;Modulo&gt;()</c>. Os hooks DEVEM ser idempotentes: rodam a cada arranque com <c>Seed:Demo=true</c>.
/// </summary>
public static partial class SeedData
{
    /// <summary>Hooks executados dentro de <see cref="ProvisionarTenantAsync"/>, após as linhas da fundação existirem.</summary>
    public static readonly List<Func<AppDbContext, Guid, CancellationToken, Task>> PorTenant = new();

    /// <summary>Hooks executados em <see cref="SeedDemoAsync"/> para o tenant demo (idempotentes).</summary>
    public static readonly List<Func<AppDbContext, Guid, CancellationToken, Task>> Demo = new();

    /// <summary>
    /// Hooks do tenant demo que precisam do PLANO PREVENTIVO JÁ RECALCULADO — rodam depois de
    /// <c>RecalcularPlanoPreventivoAsync</c>, e não na fila <see cref="Demo"/>.
    /// </summary>
    /// <remarks>
    /// O plano só pode ser calculado quando os veículos E o histórico de OS existem, então o
    /// recálculo ficou FORA da fila de hooks, no fim de tudo (foi a correção de um defeito da Onda
    /// 2a, em que o plano era calculado antes do histórico e saía com zero itens vencidos em vez de
    /// 66). Só que isso cria o problema inverso para quem LÊ o plano: o seed de `lembretes` procura
    /// planos <c>DueSoon</c>/<c>Overdue</c> para criar os lembretes de preventiva e, num banco novo,
    /// rodava antes do recálculo e não achava nenhum — a lista de lembretes do demo nascia sem a
    /// preventiva, silenciosamente, e a idempotência impedia a segunda tentativa. Esta fila existe
    /// para esse caso. Quem depende de dado DERIVADO por outro módulo registra aqui.
    /// </remarks>
    public static readonly List<Func<AppDbContext, Guid, CancellationToken, Task>> DemoAposPlano = new();

    public const string DemoSlug = "demo";
    public const string DemoNome = "Maré Auto Demo";
    public const string DemoDominio = "mareauto.site";
    public const string DemoEmail = $"rubens@{DemoDominio}";
    public const string DemoSenha = "Rubens@123";

    /// <summary>
    /// O login do Owner ANTES de 12/12/2026 (<c>demo@mareauto.local</c> / <c>Demo@123</c>), e o
    /// domínio que os demais usavam. Existe só para <see cref="RenomearLoginsAntigosAsync"/>
    /// converter um demo já semeado — some quando não houver mais banco daquela época.
    /// </summary>
    /// <summary>O dono da oficina de demonstração — é o nome que aparece no topo da tela.</summary>
    public const string DemoOwnerNome = "Rubens Levi";

    private const string DemoEmailAntigo = "demo@mareauto.local";
    private const string DemoDominioAntigo = "mareauto.local";

    /// <summary>
    /// Arranque: <c>MigrateAsync</c> e, com <c>Seed:Demo=true</c>, o tenant de demonstração.
    /// Sem nenhuma migration no assembly (Fase 0, antes do integrador gerar a primeira) não há
    /// tabelas para semear: avisa e sai, em vez de usar <c>EnsureCreated</c> e brigar com a migration depois.
    /// </summary>
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDbContext>();
        var cfg = sp.GetRequiredService<IConfiguration>();
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("MareAuto.Infrastructure.Seed");

        if (!db.Database.IsRelational())
            return;

        var migrations = db.Database.GetMigrations().ToList();
        if (migrations.Count == 0)
        {
            log.LogWarning("Nenhuma migration encontrada em MareAuto.Infrastructure. O banco não foi tocado e o seed não rodou. " +
                           "Gere a migration (dotnet ef migrations add Inicial --project MareAuto.Infrastructure --startup-project MareAuto.Host --output-dir Data/Migrations).");
            return;
        }

        await db.Database.MigrateAsync(ct);
        log.LogInformation("Banco migrado ({Qtd} migrations).", migrations.Count);

        if (cfg.GetValue("Seed:Demo", false))
        {
            sp.GetRequiredService<CurrentTenant>().Limpar();
            var tenantDemo = await SeedDemoAsync(db, ct);
            await RecalcularPlanoPreventivoAsync(sp, tenantDemo, log, ct);

            // Só agora os planos têm status DueSoon/Overdue; ver DemoAposPlano.
            foreach (var hook in DemoAposPlano)
                await hook(db, tenantDemo, ct);
            if (DemoAposPlano.Count > 0)
                log.LogInformation("Seed demo: {Qtd} hook(s) pós-plano concluído(s).", DemoAposPlano.Count);

            // Níveis por ÚLTIMO, depois de tudo (NIVEIS §4): as métricas do cliente e da equipe saem
            // de OS entregues, apontamento, garantia, NPS e plano preventivo. Rodar antes daria
            // aderência zerada para todo mundo, ninguém alcançaria Ouro, e a demo mostraria a feature
            // funcionando errado — que é pior que não mostrar.
            await RecalcularNiveisAsync(sp, tenantDemo, log, ct);

            log.LogInformation("Tenant de demonstração '{Slug}' pronto ({Email} / {Senha}).", DemoSlug, DemoEmail, DemoSenha);
        }
    }

    /// <summary>
    /// Recalcula o plano preventivo do tenant depois de TODOS os hooks, e não como um hook a mais.
    /// </summary>
    /// <remarks>
    /// ── POR QUE FORA DA FILA DE HOOKS (integração, 06/12/2026) ──────────────────
    ///
    /// Os hooks rodam na ordem em que os módulos são registrados, e aqui duas necessidades se
    /// cruzam: os TIPOS de manutenção precisam existir ANTES do catálogo (que liga cada serviço ao
    /// seu tipo por código), e o PLANO precisa ser calculado DEPOIS das ordens de serviço (que
    /// criam o histórico de manutenção). Como manutenção registra os dois hooks de uma vez, não há
    /// ordem única que satisfaça as duas — então o cálculo sai da fila e acontece no fim.
    ///
    /// Sem isto, o tenant de demonstração abriria com todo item "sem registro" e o Radar nasceria
    /// sem nada a sugerir, embora o histórico estivesse ali. O worker das 02:00 arrumaria sozinho,
    /// mas só no dia seguinte — tarde demais para quem acabou de subir o sistema para ver.
    ///
    /// Silencioso de propósito quando o módulo de manutenção não está registrado: é opcional.
    /// </remarks>
    private static async Task RecalcularPlanoPreventivoAsync(IServiceProvider sp, Guid tenantId, ILogger log, CancellationToken ct)
    {
        var calculadora = sp.GetService<Services.Maintenance.IMaintenancePlanCalculator>();
        if (calculadora is null) return;

        try
        {
            await calculadora.RecalcularTenantAsync(tenantId, ct);
        }
        catch (Exception ex)
        {
            // O seed não pode derrubar o arranque: o plano é consequência, não pré-requisito.
            log.LogWarning(ex, "Não foi possível recalcular o plano preventivo do tenant de demonstração.");
        }
    }


    /// <summary>
    /// Classifica cliente e equipe no tenant de demonstração, pelos caminhos REAIS (os mesmos do job
    /// das 02:00) — e não escrevendo nível na mão, que mostraria uma tela que o cálculo não produz.
    ///
    /// Depois de tudo, pelo mesmo motivo do plano preventivo: nível é consequência de movimento.
    /// Falha aqui NÃO derruba o arranque; a demo sobe sem selo e o job conserta na próxima janela.
    /// </summary>
    private static async Task RecalcularNiveisAsync(IServiceProvider sp, Guid tenantId, ILogger log, CancellationToken ct)
    {
        var cliente = sp.GetService<Services.Niveis.INiveisClienteService>();
        var equipe = sp.GetService<Services.NiveisEquipe.INiveisEquipeService>();
        if (cliente is null && equipe is null) return;

        try
        {
            if (cliente is not null) await cliente.RecalcularAsync(tenantId, DateTime.UtcNow, ct);
            if (equipe is not null) await equipe.RecalcularAsync(tenantId, ct);
            if (cliente is not null) await MarcarUmClientePlusAsync(sp, cliente, tenantId, log, ct);
            log.LogInformation("Seed demo: níveis recalculados.");
        }
        catch (Exception ex)
        {
            log.LogWarning(ex, "Não foi possível recalcular os níveis do tenant de demonstração.");
        }
    }

    /// <summary>
    /// Marca UM cliente de Cliente+ na demo, pelo caminho real (<c>MarcarVipAsync</c>, com motivo e
    /// auditoria) — nunca escrevendo <c>is_vip</c> à mão.
    ///
    /// Por que isto existe: a escada da demo fica quase toda no degrau base, e **está certa**. Os
    /// clientes de demonstração têm dois serviços e tíquete de ~R$ 500, então ninguém alcança
    /// "3 serviços em 12 meses ou R$ 2.000" — o único que tem os três serviços está inadimplente, e a
    /// regra o recusa de propósito. Sem nenhum selo na tela, quem abre a demo conclui que o módulo
    /// não funciona.
    ///
    /// A marca manual resolve isso sem inventar dado: ela é a decisão HUMANA que a feature existe
    /// para suportar, e é justamente o que mostra a separação entre degrau e VIP (NIVEIS §2) — um
    /// cliente no degrau "Cliente" com o selo Cliente+ do lado. Fabricar um "Cliente Ouro" na mão
    /// mostraria uma tela que o cálculo não produz, que é pior do que mostrar pouco.
    /// </summary>
    private static async Task MarcarUmClientePlusAsync(
        IServiceProvider sp, Services.Niveis.INiveisClienteService servico, Guid tenantId, ILogger log, CancellationToken ct)
    {
        var db = sp.GetRequiredService<AppDbContext>();

        var jaTem = await db.CustomerTierStates.IgnoreQueryFilters()
            .AnyAsync(s => s.TenantId == tenantId && s.IsVip, ct);
        if (jaTem) return;

        // O cliente com mais serviços entregues: é quem o dono da oficina de verdade escolheria.
        var escolhido = await db.CustomerTierStates.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId)
            .OrderByDescending(s => s.ServicesLast12m)
            .ThenByDescending(s => s.SpentLast12m)
            .Select(s => s.CustomerId)
            .FirstOrDefaultAsync(ct);

        if (escolhido == Guid.Empty) return;

        // O serviço grava `ActivityLog` pela sobrecarga que lê o TENANT AMBIENTE — e o seed roda com
        // ele LIMPO de propósito (`Limpar()` no arranque, para poder tocar qualquer tenant sem o
        // filtro global atrapalhar). Sem definir aqui, `MarcarVipAsync` lança
        // "ActivityLogger.Log sem tenant atual" e a marca não acontece. Devolvo ao estado anterior no
        // fim: o que vier depois no arranque conta com o tenant limpo.
        var atual = sp.GetRequiredService<Services.Common.CurrentTenant>();
        atual.Definir(tenantId, nome: "Seed de demonstração");

        try
        {
            var r = await servico.MarcarVipAsync(
                tenantId, escolhido, marcar: true,
                motivo: "Cliente de casa desde a abertura da oficina (marcado na demonstração).",
                ate: null, actorId: null, actorNome: "Seed de demonstração", ct);

            if (!r.Ok)
            {
                log.LogWarning("Seed demo: não foi possível marcar o Cliente+ ({Erro}).", r.Erro);
                return;
            }

            // O serviço NÃO comita (quem comita é o endpoint, para log e mudança caírem na mesma
            // transação) — então aqui o commit é por conta do seed. Sem ele a marca "funcionava",
            // não dava erro nenhum e simplesmente não existia no banco.
            //
            // O commit também despacha os eventos de domínio, e é por isso que vale dizer: a marca
            // dispara `customer.vip_granted`, que é MARKETING. Ele só chega ao cliente com
            // `AnnounceToCustomer` ligado, e o seed o deixa DESLIGADO — aqui sai apenas o sino da
            // equipe. Numa oficina com a uazapi ligada, inverter isso mandaria WhatsApp de verdade
            // a partir de um seed.
            await sp.GetRequiredService<IUnitOfWork>().CommitAsync(ct);
        }
        finally
        {
            atual.Limpar();
        }
    }
    // ───────────────────────── Provisionamento ─────────────────────────

    /// <summary>Pedido de nova oficina (API §1, <c>POST /api/admin/tenants</c>). <c>Senha</c> nula = convite ao Owner.</summary>
    public sealed record NovoTenant(
        string Nome,
        string OwnerNome,
        string OwnerEmail,
        string? Slug = null,
        string? NomeFantasia = null,
        string? Cnpj = null,
        string? Telefone = null,
        string? Timezone = null,
        string? OwnerTelefone = null,
        string? Senha = null);

    public sealed record TenantProvisionado(Tenant Tenant, AppUser Owner, Branch FilialPadrao, string? ConviteToken, DateTime? ConviteExpiraEm);

    public static readonly TimeSpan ValidadeDoConvite = TimeSpan.FromDays(7);

    /// <summary>
    /// Cria Tenant + TenantSettings (padrões de DOMINIO §2.2) + filial padrão + sequências OS/PO + Owner
    /// (ativo com senha, ou com convite pendente) e roda os hooks <see cref="PorTenant"/>. Tudo numa
    /// transação quando o provedor suportar. Quem chama publica <c>team.invited</c> e grava o ActivityLog.
    /// </summary>
    public static async Task<TenantProvisionado> ProvisionarTenantAsync(AppDbContext db, NovoTenant pedido, CancellationToken ct)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(pedido.Nome);
        ArgumentException.ThrowIfNullOrWhiteSpace(pedido.OwnerNome);
        ArgumentException.ThrowIfNullOrWhiteSpace(pedido.OwnerEmail);

        var senhas = new PasswordService();
        var slug = await SlugUnicoAsync(db, pedido.Slug ?? pedido.NomeFantasia ?? pedido.Nome, ct);
        var email = pedido.OwnerEmail.Trim().ToLowerInvariant();

        var propria = db.Database.CurrentTransaction is null && db.Database.IsRelational();
        var tx = propria ? await db.Database.BeginTransactionAsync(ct) : null;
        try
        {
            var tenant = new Tenant
            {
                Name = pedido.Nome.Trim(),
                TradeName = string.IsNullOrWhiteSpace(pedido.NomeFantasia) ? null : pedido.NomeFantasia.Trim(),
                Document = Documentos.NormalizarCnpj(pedido.Cnpj),
                Phone = Telefone.Normalizar(pedido.Telefone),
                Timezone = FusoHorario.EhValido(pedido.Timezone) ? pedido.Timezone! : Tenant.FusoPadrao,
                Slug = slug,
                IsActive = true,
                PublicTokenVersion = 1,
            };
            db.Tenants.Add(tenant);

            db.TenantSettings.Add(new TenantSettings
            {
                TenantId = tenant.Id,
                DeliveryTermText = TermoDeEntregaPadrao,
                CheckInTermText = TermoDeCheckInPadrao,
                ComplaintChipsJson = JsonSerializer.Serialize(ChipsDeQueixaPadrao),
            });

            var filial = new Branch
            {
                TenantId = tenant.Id,
                Name = tenant.NomeExibicao,
                Phone = tenant.Phone,
                IsDefault = true,
                IsActive = true,
            };
            db.Branches.Add(filial);

            db.NumberSequences.Add(new NumberSequence { TenantId = tenant.Id, Key = NumberSequenceKeys.ServiceOrder, NextValue = 1 });
            db.NumberSequences.Add(new NumberSequence { TenantId = tenant.Id, Key = NumberSequenceKeys.PurchaseOrder, NextValue = 1 });

            var owner = new AppUser
            {
                TenantId = tenant.Id,
                Name = pedido.OwnerNome.Trim(),
                Email = email,
                Role = UserRole.Owner,
                Phone = Telefone.Normalizar(pedido.OwnerTelefone),
                BranchId = filial.Id,
                IsActive = true,
                NotifyByWhatsApp = true,
                CalendarColor = "#0e7490",
            };

            string? conviteToken = null;
            DateTime? conviteExpira = null;
            if (!string.IsNullOrEmpty(pedido.Senha))
            {
                owner.PasswordHash = senhas.Hash(owner, pedido.Senha);
            }
            else
            {
                var (token, hash) = senhas.NovoToken();
                conviteToken = token;
                conviteExpira = DateTime.UtcNow.Add(ValidadeDoConvite);
                owner.InviteTokenHash = hash;
                owner.InviteExpiresAt = conviteExpira;
            }
            db.AppUsers.Add(owner);

            await db.SaveChangesAsync(ct);

            foreach (var hook in PorTenant)
                await hook(db, tenant.Id, ct);

            if (tx is not null) await tx.CommitAsync(ct);
            return new TenantProvisionado(tenant, owner, filial, conviteToken, conviteExpira);
        }
        catch
        {
            if (tx is not null) await tx.RollbackAsync(CancellationToken.None);
            throw;
        }
        finally
        {
            if (tx is not null) await tx.DisposeAsync();
        }
    }

    // ───────────────────────── Demo ─────────────────────────

    /// <summary>Usuários demo além do Owner: (prefixo do e-mail, nome, papel) — PLANO §4.1.</summary>
    /// <summary>
    /// A equipe de demonstração. Nomes de GENTE, não rótulos de papel ("Mecânico Demo", "Auxiliar
    /// Demo"), porque é isto que o dono vê ao abrir a oficina de exemplo — e tela com nome de papel
    /// no lugar do nome parece tela de teste, não sistema.
    ///
    /// O papel continua reconhecível: ele vira a TARJA ao lado do nome nas telas que listam gente
    /// (comissões, equipe, pátio). O e-mail de acesso sai do <c>Prefixo</c> e NÃO muda — é por ele
    /// que se entra no demo (gerente@, recepcao@, mecanico@…).
    /// </summary>
    public static readonly IReadOnlyList<(string Prefixo, string Nome, UserRole Papel)> UsuariosDemo =
    [
        ("gerente", "Juliana Prado", UserRole.Manager),
        ("recepcao", "Camila Nogueira", UserRole.Receptionist),
        ("comercial", "Rafael Lima", UserRole.Sales),
        ("mecanico", "João Victor Alves", UserRole.Mechanic),
        ("auxiliar", "Diego Ramos", UserRole.MechanicAssistant),
        ("financeiro", "Patrícia Souza", UserRole.Finance),
        ("estoque", "Marcos Ferreira", UserRole.Stock),
    ];

    /// <summary>
    /// Converte um demo semeado ANTES de 12/12/2026, quando o Owner era
    /// <c>demo@mareauto.local / Demo@123</c> e a equipe usava <c>@mareauto.local</c>.
    /// </summary>
    /// <remarks>
    /// Sem isto, trocar as constantes não mudaria nada num banco que já existe: a criação de
    /// usuário é idempotente POR E-MAIL, então o login antigo continuaria valendo, o novo nunca
    /// nasceria, e o log diria "tenant pronto (rubens@… / Rubens@123)" — uma credencial que não
    /// entra. Mesma armadilha que o bloco dos nomes "… Demo" logo abaixo resolve, e mesma
    /// estreiteza: só o tenant de demonstração, só os endereços daquela época.
    ///
    /// A SENHA É REESCRITA JUNTO. O hash depende do usuário, então mudar só o e-mail deixaria a
    /// senha antiga valendo com o endereço novo — pior que não mexer, porque o que está escrito
    /// na documentação passaria a ser falso sem erro nenhum.
    /// </remarks>
    private static async Task RenomearLoginsAntigosAsync(
        AppDbContext db, Guid tenantId, PasswordService senhas, CancellationToken ct)
    {
        var sufixoAntigo = "@" + DemoDominioAntigo;
        var antigos = await db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.Email.EndsWith(sufixoAntigo))
            .ToListAsync(ct);
        if (antigos.Count == 0) return;

        // Se o endereço novo já existir (demo semeado do zero e depois reaberto com um resíduo do
        // antigo), renomear criaria DOIS usuários com o mesmo e-mail — e o índice único derruba o
        // arranque inteiro. Nesse caso o resíduo é deixado como está, sem login válido.
        var jaExistem = await db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.Email.EndsWith("@" + DemoDominio))
            .Select(u => u.Email).ToListAsync(ct);

        foreach (var u in antigos)
        {
            var novo = u.Email.Equals(DemoEmailAntigo, StringComparison.OrdinalIgnoreCase)
                ? DemoEmail
                : u.Email[..^sufixoAntigo.Length] + "@" + DemoDominio;

            if (jaExistem.Contains(novo, StringComparer.OrdinalIgnoreCase)) continue;

            u.Email = novo;
            if (novo.Equals(DemoEmail, StringComparison.OrdinalIgnoreCase)) u.Name = DemoOwnerNome;
            u.PasswordHash = senhas.Hash(u, DemoSenha);
            u.UpdatedAt = DateTime.UtcNow;
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Cria (se não existir) o tenant "Maré Auto Demo" com Owner <c>rubens@mareauto.site / Rubens@123</c>
    /// e um usuário por papel com a mesma senha; depois roda os hooks <see cref="Demo"/> (idempotentes).
    /// </summary>
    public static async Task<Guid> SeedDemoAsync(AppDbContext db, CancellationToken ct)
    {
        var tenant = await db.Tenants.FirstOrDefaultAsync(t => t.Slug == DemoSlug, ct);
        if (tenant is null)
        {
            var r = await ProvisionarTenantAsync(db, new NovoTenant(
                Nome: DemoNome,
                OwnerNome: DemoOwnerNome,
                OwnerEmail: DemoEmail,
                Slug: DemoSlug,
                NomeFantasia: DemoNome,
                Telefone: "5585999990000",
                Timezone: Tenant.FusoPadrao,
                Senha: DemoSenha), ct);
            tenant = r.Tenant;
        }

        var senhas = new PasswordService();
        await RenomearLoginsAntigosAsync(db, tenant.Id, senhas, ct);

        var filial = await db.Branches.IgnoreQueryFilters()
            .Where(b => b.TenantId == tenant.Id && b.IsDefault).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);
        var existentes = await db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenant.Id).Select(u => u.Email).ToListAsync(ct);

        var cores = new[] { "#b54708", "#027a48", "#175cd3", "#6941c6", "#c11574", "#b42318", "#344054" };
        var i = 0;
        foreach (var (prefixo, nome, papel) in UsuariosDemo)
        {
            var email = $"{prefixo}@{DemoDominio}";
            var cor = cores[i++ % cores.Length];
            if (existentes.Contains(email)) continue;
            var u = new AppUser
            {
                TenantId = tenant.Id,
                Name = nome,
                Email = email,
                Role = papel,
                BranchId = filial,
                IsActive = true,
                CalendarColor = cor,
                Specialties = papel == UserRole.Mechanic ? ["Freios", "Suspensão", "Motor"] : null,
            };
            u.PasswordHash = senhas.Hash(u, DemoSenha);
            db.AppUsers.Add(u);
        }
        await db.SaveChangesAsync(ct);

        // Troca o NOME DE PLACEHOLDER de quem já existe. A criação acima é idempotente por e-mail,
        // então um demo antigo ficaria para sempre com "Mecânico Demo", "Auxiliar Demo" — e o pedido
        // era justamente deixar isso realista. Narrow de propósito: só o tenant de demonstração, só
        // quem ainda tem o nome terminando em " Demo", e o e-mail (que é o login) nunca muda.
        var placeholders = await db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenant.Id && u.Name.EndsWith(" Demo"))
            .ToListAsync(ct);

        if (placeholders.Count > 0)
        {
            var porEmail = UsuariosDemo.ToDictionary(x => $"{x.Prefixo}@{DemoDominio}", x => x.Nome, StringComparer.OrdinalIgnoreCase);
            foreach (var u in placeholders)
                if (porEmail.TryGetValue(u.Email, out var nomeNovo))
                {
                    u.Name = nomeNovo;
                    u.UpdatedAt = DateTime.UtcNow;
                }

            await db.SaveChangesAsync(ct);
        }

        // OS PADRÕES POR OFICINA RODAM AQUI TAMBÉM, e não só no provisionamento.
        //
        // `ProvisionarTenantAsync` executa os hooks `PorTenant` uma vez, quando a oficina NASCE. Isso
        // basta para uma oficina nova, e deixa de bastar em dois casos que acontecem de verdade:
        //
        //   · a oficina já existia quando o módulo entrou no sistema — foi o que ocorreu na integração
        //     de 06/12/2026: o tenant de demonstração tinha sido criado antes de catálogo, manutenção e
        //     mensagens existirem, então abriu sem nenhum serviço, sem os 23 tipos de manutenção e sem
        //     as 58 regras de notificação, e nada no log denunciava a ausência;
        //   · um módulo novo ganha padrões depois (um tipo de manutenção a mais, um template novo).
        //
        // Os hooks são idempotentes por contrato (cada um só cria o que falta e nunca sobrescreve o que
        // a oficina editou), então repetir é seguro e é o que mantém os padrões completos.
        foreach (var hook in PorTenant)
            await hook(db, tenant.Id, ct);

        foreach (var hook in Demo)
            await hook(db, tenant.Id, ct);

        return tenant.Id;
    }

    // ───────────────────────── Utilitários ─────────────────────────

    /// <summary>Slug kebab-case sem acento (≤ 40), com sufixo numérico se já existir.</summary>
    public static async Task<string> SlugUnicoAsync(AppDbContext db, string base_, CancellationToken ct)
    {
        var slug = Slugificar(base_);
        if (slug.Length == 0) slug = "oficina";
        var candidato = slug;
        var n = 2;
        while (await db.Tenants.AnyAsync(t => t.Slug == candidato, ct))
        {
            var sufixo = "-" + n++;
            candidato = slug[..Math.Min(slug.Length, 40 - sufixo.Length)] + sufixo;
        }
        return candidato;
    }

    public static string Slugificar(string texto)
    {
        var semAcento = texto.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark);
        var sb = new StringBuilder();
        var hifen = false;
        foreach (var c in semAcento)
        {
            if (char.IsAsciiLetterOrDigit(c)) { sb.Append(char.ToLowerInvariant(c)); hifen = false; }
            else if (!hifen && sb.Length > 0) { sb.Append('-'); hifen = true; }
        }
        var s = sb.ToString().TrimEnd('-');
        return s.Length <= 40 ? s : s[..40].TrimEnd('-');
    }

    public static readonly string[] ChipsDeQueixaPadrao =
    [
        "Barulho", "Freio", "Motor falhando", "Luz no painel", "Vazamento", "Ar-condicionado",
        "Suspensão", "Embreagem", "Não liga", "Superaquecimento", "Revisão", "Troca de óleo",
        "Alinhamento/balanceamento", "Elétrica", "Pneus", "Outro",
    ];

    public const string TermoDeCheckInPadrao =
        "Autorizo a {{oficina.nome}} a realizar a inspeção e o diagnóstico do veículo {{veiculo.modelo}}, placa {{veiculo.placa}}, " +
        "inclusive teste em via pública quando necessário ao diagnóstico. Declaro que retirei do veículo objetos de valor e que os itens " +
        "deixados estão relacionados no check-in. Estou ciente de que o veículo deve ser retirado em até 5 dias após o aviso de pronto, " +
        "podendo ser cobrada diária de pátio após esse prazo, e de que a oficina não se responsabiliza por itens não relacionados.";

    public const string TermoDeEntregaPadrao =
        "Declaro ter recebido o veículo {{veiculo.modelo}}, placa {{veiculo.placa}}, com {{veiculo.km}} km, após a execução dos serviços " +
        "relacionados na ordem de serviço nº {{os.numero}} da {{oficina.nome}}. Conferi o veículo e os itens deixados no check-in. " +
        "Os serviços e peças têm garantia conforme indicado em cada item, válida mediante uso adequado do veículo e apresentação desta OS.";
}
