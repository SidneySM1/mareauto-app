using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Stock;
using MareAuto.Infrastructure.Services.Stock.Jobs;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Estoque;

/// <summary>
/// <c>stock.below_minimum</c> (EST-02): o job que avisa o estoquista e o gerente.
///
/// O que estes testes protegem é o CONTRATO COM O DESPACHANTE, não a conta: a chave tem de ser
/// exatamente <c>stock.below_minimum</c> (a seed de <c>mensagens</c> tem uma regra só por chave) e a
/// entidade tem de ser <c>Part</c>/<c>partId</c>, porque é dela que sai a chave de dedupe
/// <c>{tenant}|{evento}|{entidade}:{id}|{destino}|{canal}</c> — com outra entidade o aviso sairia dez
/// vezes por dia.
/// </summary>
public class StockBelowMinimumJobTests
{
    private static StockBelowMinimumJob Montar(EstoqueBanco banco, EstoqueBanco.Servicos s) =>
        new(s.Db, s.Uow, s.Estoque, NullLogger<StockBelowMinimumJob>.Instance);

    [Fact]
    public void Chave_e_intervalo_sao_o_contrato_com_o_SchedulerWorker()
    {
        using var banco = new EstoqueBanco();
        using var db = banco.Novo();
        var job = Montar(banco, banco.Montar(db));

        Assert.Equal("stock.below_minimum", job.Key);
        // Uma hora, não 24: o SchedulerWorker guarda a última execução em memória, e com 24 h um
        // processo que reinicia todo dia nunca completaria a janela. O dedupe diário é do despachante.
        Assert.Equal(TimeSpan.FromHours(1), job.Interval);
    }

    [Fact]
    public async Task Publica_um_evento_por_peca_abaixo_do_minimo_com_a_entidade_do_dedupe()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        var falta = await banco.CriarPecaAsync(db, "JOB-FALTA", saldo: 1m, custoMedio: 20m, minimo: 5m, unidade: "UN");
        await banco.CriarPecaAsync(db, "JOB-OK", saldo: 10m, custoMedio: 10m, minimo: 2m);
        await banco.CriarPecaAsync(db, "JOB-SEM-MINIMO", saldo: 0m, custoMedio: 10m, minimo: null);

        await Montar(banco, s).RunAsync(banco.TenantId, DateTime.UtcNow, default);

        var evento = Assert.Single(s.Despachante.Eventos);
        Assert.Equal("stock.below_minimum", evento.EventKey);
        // Entidade = PEÇA: é o que faz o dedupe de 24 h ser por peça (NOTIFICACOES §3/§5).
        Assert.Equal(nameof(Part), evento.EntityType);
        Assert.Equal(falta.Id, evento.EntityId);
        Assert.Equal(banco.TenantId, evento.TenantId);

        // Variáveis dos templates semeados (NOTIFICACOES §4).
        Assert.Equal(falta.Name, evento.Variables["peca.nome"]);
        Assert.Equal(1m, evento.Variables["peca.saldo"]);
        Assert.Equal(5m, evento.Variables["peca.minimo"]);
    }

    [Fact]
    public async Task Avisa_pelo_DISPONIVEL_e_nao_pelo_saldo_fisico()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        // 5 na prateleira, 4 reservados para uma OS aberta, mínimo 2 → disponível 1, abaixo do mínimo.
        // Avisar pelo físico (5) faria o estoquista olhar a prateleira, ver as peças lá e ignorar o
        // alerta — e a peça do próximo cliente não existiria.
        var peca = await banco.CriarPecaAsync(db, "JOB-RESERVADA", saldo: 5m, custoMedio: 10m, minimo: 2m, reservado: 4m);

        await Montar(banco, s).RunAsync(banco.TenantId, DateTime.UtcNow, default);

        var evento = Assert.Single(s.Despachante.Eventos);
        Assert.Equal(peca.Id, evento.EntityId);
        Assert.Equal(1m, evento.Variables["peca.saldo"]);
    }

    [Fact]
    public async Task Modulo_desligado_nao_publica_nada()
    {
        using var banco = new EstoqueBanco(s => s.StockEnabled = false);
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        await banco.CriarPecaAsync(db, "JOB-OFF", saldo: 0m, custoMedio: 10m, minimo: 5m);

        await Montar(banco, s).RunAsync(banco.TenantId, DateTime.UtcNow, default);

        // Oficina que não usa estoque não quer ser avisada do mínimo de peças que não controla.
        Assert.Empty(s.Despachante.Eventos);
    }

    [Fact]
    public async Task Peca_inativa_nao_entra_no_aviso()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        await banco.CriarPecaAsync(db, "JOB-INATIVA", saldo: 0m, custoMedio: 10m, minimo: 5m, ativa: false);

        await Montar(banco, s).RunAsync(banco.TenantId, DateTime.UtcNow, default);

        Assert.Empty(s.Despachante.Eventos);
    }

    [Fact]
    public async Task Respeita_o_teto_por_execucao_comecando_pelas_mais_criticas()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        // Mais peças faltando do que o teto: um catálogo recém-cadastrado com mínimo em tudo não
        // pode transformar o sino em ruído no dia em que ele mais importa.
        var total = StockBelowMinimumJob.TetoPorExecucao + 5;
        for (var i = 0; i < total; i++)
            await banco.CriarPecaAsync(db, $"JOB-LOTE-{i:D2}", saldo: 0m, custoMedio: 10m, minimo: i + 1);

        await Montar(banco, s).RunAsync(banco.TenantId, DateTime.UtcNow, default);

        Assert.Equal(StockBelowMinimumJob.TetoPorExecucao, s.Despachante.Eventos.Count);

        // As mais críticas (mínimo maior, saldo igual a zero) entraram primeiro.
        var avisadas = s.Despachante.Eventos.Select(e => (decimal)e.Variables["peca.minimo"]!).ToList();
        Assert.Equal(total, (int)avisadas.Max());
    }

    [Fact]
    public async Task Sem_peca_faltando_nao_abre_transacao_nem_publica()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        await banco.CriarPecaAsync(db, "JOB-CHEIA", saldo: 50m, custoMedio: 10m, minimo: 5m);

        await Montar(banco, s).RunAsync(banco.TenantId, DateTime.UtcNow, default);

        Assert.Empty(s.Despachante.Eventos);
    }

    [Fact]
    public async Task Movimento_que_cruza_o_minimo_aparece_no_job_em_seguida()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var peca = await banco.CriarPecaAsync(db, "JOB-CRUZA", saldo: 5m, custoMedio: 19.90m, minimo: 4m);

        var antes = Montar(banco, s);
        await antes.RunAsync(banco.TenantId, DateTime.UtcNow, default);
        Assert.Empty(s.Despachante.Eventos);

        var baixa = await s.Estoque.MovimentarAsync(new NovoMovimento(
            banco.TenantId, peca.Id, StockMovementType.Out, 2m, "Troca de óleo", AtorId: banco.EstoquistaId), default);
        Assert.True(baixa.Ok, baixa.Erro?.Mensagem);
        Assert.True(baixa.AbaixoDoMinimo);

        s.Despachante.Eventos.Clear();
        await Montar(banco, s).RunAsync(banco.TenantId, DateTime.UtcNow, default);

        var evento = Assert.Single(s.Despachante.Eventos);
        Assert.Equal(peca.Id, evento.EntityId);
    }

    [Fact]
    public async Task Peca_de_outro_tenant_nao_vaza_no_aviso()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        await banco.CriarPecaAsync(db, "JOB-TENANT", saldo: 0m, custoMedio: 10m, minimo: 3m);

        // Outro tenant, mesmo banco: o job recorta por TenantId na mão (o worker roda sem filtro).
        var outro = Guid.CreateVersion7();
        await using (var semTenant = banco.NovoLeitor())
        {
            semTenant.Tenants.Add(new Tenant { Id = outro, Name = "Outra Oficina", Slug = "outra", Timezone = "America/Sao_Paulo" });
            semTenant.TenantSettings.Add(new TenantSettings { TenantId = outro, StockEnabled = true });
            var peca = new Part
            {
                TenantId = outro, Sku = "OUTRA-1", Name = "Peça da outra", Unit = "UN",
                SalePrice = 10m, StockQuantity = 0m, MinStockQuantity = 9m, IsActive = true, SearchText = "peca da outra",
            };
            semTenant.Parts.Add(peca);
            await semTenant.SaveChangesAsync();
        }

        await Montar(banco, s).RunAsync(banco.TenantId, DateTime.UtcNow, default);

        var evento = Assert.Single(s.Despachante.Eventos);
        Assert.Equal(banco.TenantId, evento.TenantId);
    }

    [Fact]
    public async Task Recorte_do_aviso_e_o_mesmo_da_lista_de_reposicao()
    {
        using var banco = new EstoqueBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        await banco.CriarPecaAsync(db, "REC-1", saldo: 0m, custoMedio: 10m, minimo: 3m);
        await banco.CriarPecaAsync(db, "REC-2", saldo: 2m, custoMedio: 10m, minimo: 5m);
        await banco.CriarPecaAsync(db, "REC-OK", saldo: 9m, custoMedio: 10m, minimo: 5m);

        // Uma consulta só para as duas coisas: um painel que mostra "abaixo do mínimo" diferente do
        // que o aviso manda é a pior forma de perder a confiança de quem compra.
        var abaixo = await s.Estoque.AbaixoDoMinimoAsync(banco.TenantId, default);
        await Montar(banco, s).RunAsync(banco.TenantId, DateTime.UtcNow, default);

        Assert.Equal(2, abaixo.Count);
        Assert.Equal(abaixo.Select(p => p.Id).OrderBy(x => x),
            s.Despachante.Eventos.Select(e => e.EntityId).OrderBy(x => x));
    }
}
