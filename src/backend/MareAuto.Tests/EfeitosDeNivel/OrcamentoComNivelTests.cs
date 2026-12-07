using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.NiveisEquipe;
using MareAuto.Infrastructure.Services.Quotes;
using MareAuto.Tests.Orcamento;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.EfeitosDeNivel;

/// <summary>
/// O desconto e o limite de desconto do nível dentro do <c>orcamento</c> (NIVEIS §1.4 e §3.3).
///
/// Cada efeito é provado três vezes, que é o que o contrato exige:
/// <list type="number">
///   <item>o efeito APLICADO com o módulo ligado;</item>
///   <item>o comportamento IDÊNTICO ao de hoje com o módulo desligado;</item>
///   <item>a regra do MAIOR VENCE, que é a parte que não pode errar — desconto do nível nunca reduz
///   desconto dado na mão, e limite de nível nunca aperta o limite da oficina.</item>
/// </list>
/// </summary>
public class OrcamentoComNivelTests
{
    // ───────────────────────── desconto sugerido pelo nível ─────────────────────────

    [Fact]
    public async Task Modulo_desligado_nao_sugere_desconto_nenhum()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        // Régua provisionada (como em toda oficina), FLAGS DESLIGADAS (como em toda oficina nova).
        using (var semTenant = banco.NovoSemTenant())
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);

        var os = await banco.CriarOsAsync(s);
        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        var nivel = await s.Quotes.DescontoDoNivelAsync(banco.TenantId, os.Id, default);

        Assert.False(nivel.Existe);
        Assert.Equal(0m, nivel.Percentual);
        Assert.Null(nivel.Fonte);
    }

    [Fact]
    public async Task Degrau_ouro_sugere_o_percentual_do_degrau_com_a_fonte()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.ClassificarAsync(semTenant, banco.TenantId, banco.ClienteId,
                NiveisClienteSeedDefaults.NomeOuro);
        }

        var os = await banco.CriarOsAsync(s);
        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        var nivel = await s.Quotes.DescontoDoNivelAsync(banco.TenantId, os.Id, default);

        // 10 % é o padrão semeado do degrau Ouro (NIVEIS §1.3).
        Assert.True(nivel.Existe);
        Assert.Equal(10m, nivel.Percentual);
        Assert.Equal(FonteDeBeneficio.Degrau, nivel.Fonte);
        Assert.False(nivel.JaAtendido);
    }

    [Fact]
    public async Task Melhor_dos_dois_o_vip_vence_quando_concede_mais()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId, vip: true);
            await NiveisDeTeste.AjustarBeneficiosDoVipAsync(semTenant, banco.TenantId,
                new BeneficiosDeNivel { DescontoPercentual = 15m });
            // Degrau Prata (5 %) + Cliente+ (15 %) = 15 %, NUNCA 20 % (NIVEIS §2.4).
            await NiveisDeTeste.ClassificarAsync(semTenant, banco.TenantId, banco.ClienteId,
                NiveisClienteSeedDefaults.NomePrata, vip: true);
        }

        var os = await banco.CriarOsAsync(s);
        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        var nivel = await s.Quotes.DescontoDoNivelAsync(banco.TenantId, os.Id, default);

        Assert.Equal(15m, nivel.Percentual);
        Assert.Equal(FonteDeBeneficio.Vip, nivel.Fonte);
    }

    [Fact]
    public async Task Aplicar_o_desconto_do_nivel_grava_a_linha_dizendo_de_onde_veio()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.ClassificarAsync(semTenant, banco.TenantId, banco.ClienteId,
                NiveisClienteSeedDefaults.NomeOuro);
        }

        var os = await banco.CriarOsAsync(s);
        var criada = await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        var (_, _, totais, nivel, erro) = await s.Quotes.AplicarDescontoDoNivelAsync(banco.TenantId, os.Id,
            podeDescontoAcimaDoLimite: false, banco.GerenteId, "Gerente", null, default);

        Assert.Null(erro);
        Assert.Equal(10m, nivel.Percentual);
        // 189,90 × 10 % = 18,99 (arredondamento do próprio orçamento, não um inventado aqui).
        Assert.Equal(18.99m, totais.Desconto);
        Assert.Equal(10m, totais.PercentualDeDesconto);

        var linha = await db.QuoteItems.AsNoTracking()
            .FirstAsync(i => i.QuoteId == criada.Quote!.Id && i.Type == QuoteItemType.Discount);
        Assert.Contains("nível do cliente", linha.Description);
    }

    [Fact]
    public async Task Maior_vence_o_desconto_manual_maior_nao_e_reduzido_pelo_nivel()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.ClassificarAsync(semTenant, banco.TenantId, banco.ClienteId,
                NiveisClienteSeedDefaults.NomeOuro);
        }

        var os = await banco.CriarOsAsync(s);
        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        // Alguém deu 20 % na mão (com a permissão de passar do limite).
        await s.Quotes.AplicarDescontoAsync(banco.TenantId, os.Id, percentual: true, 20m,
            podeDescontoAcimaDoLimite: true, banco.GerenteId, "Gerente", null, default);

        var (_, _, totais, nivel, erro) = await s.Quotes.AplicarDescontoDoNivelAsync(banco.TenantId, os.Id,
            podeDescontoAcimaDoLimite: true, banco.GerenteId, "Gerente", null, default);

        Assert.Null(erro);
        Assert.True(nivel.JaAtendido);
        Assert.Equal(20m, nivel.PercentualAtual);
        Assert.Equal(20m, nivel.PercentualEfetivo);
        // O desconto na OS continua 20 %: o do nível (10 %) não encostou nele.
        Assert.Equal(20m, totais.PercentualDeDesconto);
    }

    [Fact]
    public async Task Maior_vence_o_desconto_do_nivel_sobrepoe_o_manual_menor()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.ClassificarAsync(semTenant, banco.TenantId, banco.ClienteId,
                NiveisClienteSeedDefaults.NomeOuro);
        }

        var os = await banco.CriarOsAsync(s);
        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        await s.Quotes.AplicarDescontoAsync(banco.TenantId, os.Id, percentual: true, 3m,
            podeDescontoAcimaDoLimite: false, banco.RecepcaoId, "Recepção", null, default);

        var (_, _, totais, nivel, erro) = await s.Quotes.AplicarDescontoDoNivelAsync(banco.TenantId, os.Id,
            podeDescontoAcimaDoLimite: false, banco.GerenteId, "Gerente", null, default);

        Assert.Null(erro);
        Assert.False(nivel.JaAtendido);
        Assert.Equal(10m, totais.PercentualDeDesconto);
    }

    // ───────────────────────── limite de desconto do nível da equipe ─────────────────────────

    [Fact]
    public async Task Limite_com_modulo_desligado_e_so_o_da_oficina()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);

        var limite = await s.Quotes.LimiteDeDescontoAsync(banco.TenantId, banco.MecanicoId, default);

        Assert.Equal(10m, limite.Efetivo);
        Assert.Equal(10m, limite.DaOficina);
        Assert.Null(limite.DoNivel);
        Assert.Equal("oficina", limite.Fonte);
    }

    [Fact]
    public async Task Limite_do_nivel_ganha_quando_e_maior()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            // Especialista: 15 % de limite no padrão semeado, contra os 10 % da oficina.
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeEspecialista);
        }

        var limite = await s.Quotes.LimiteDeDescontoAsync(banco.TenantId, banco.MecanicoId, default);

        Assert.Equal(15m, limite.Efetivo);
        Assert.Equal(10m, limite.DaOficina);
        Assert.Equal(15m, limite.DoNivel);
        Assert.Equal("nivel", limite.Fonte);
    }

    [Fact]
    public async Task Limite_do_nivel_menor_nao_aperta_o_da_oficina()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            // Auxiliar: limite 0 no padrão semeado. Maior-vence mantém os 10 % da oficina.
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeAuxiliar);
        }

        var limite = await s.Quotes.LimiteDeDescontoAsync(banco.TenantId, banco.MecanicoId, default);

        Assert.Equal(10m, limite.Efetivo);
        Assert.Equal("oficina", limite.Fonte);
    }

    [Fact]
    public async Task Desconto_de_12_por_cento_passa_para_o_especialista_e_barra_para_a_recepcao()
    {
        using var banco = new OrcamentoBanco();
        using var db = banco.Novo();
        var s = banco.Montar(db);

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.PromoverAsync(semTenant, banco.TenantId, banco.MecanicoId,
                NiveisEquipeSeedDefaults.NomeEspecialista);
        }

        var os = await banco.CriarOsAsync(s);
        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        // Especialista (limite 15 %): passa sem a permissão de gerência.
        var (_, _, _, erroDoEspecialista) = await s.Quotes.AplicarDescontoAsync(banco.TenantId, os.Id,
            percentual: true, 12m, podeDescontoAcimaDoLimite: false, banco.MecanicoId, "Mecânico", null, default);
        Assert.Null(erroDoEspecialista);

        // Recepção (sem nível, limite 10 % da oficina): o mesmo desconto é barrado.
        var (_, _, _, erroDaRecepcao) = await s.Quotes.AplicarDescontoAsync(banco.TenantId, os.Id,
            percentual: true, 12m, podeDescontoAcimaDoLimite: false, banco.RecepcaoId, "Recepção", null, default);
        Assert.NotNull(erroDaRecepcao);
        Assert.Equal(CodigosDeOrcamento.DescontoRequerAprovacao, erroDaRecepcao!.Code);
    }
}
