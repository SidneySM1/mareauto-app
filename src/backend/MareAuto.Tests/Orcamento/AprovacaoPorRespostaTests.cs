using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Quotes;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// ORC-12 — "responda APROVO" contra o banco de verdade.
///
/// O que estes testes guardam não é a feature: é a TRAVA. Aprovar pela palavra é cômodo e, sem
/// cuidado, perigoso — o cliente lê dois itens no semáforo, alguém acrescenta um terceiro de R$ 900,
/// e a resposta que chega depois aprovaria os três. Por isso a palavra só vale enquanto o conteúdo
/// for o que ele leu, e por isso "não consegui aprovar" NUNCA é silêncio.
/// </summary>
public class AprovacaoPorRespostaTests
{
    private static PedidoDeAprovacaoPorResposta Pedido(Guid tenantId, Guid osId) =>
        new(tenantId, osId, Guid.CreateVersion7(), "Sidney Mota", "APROVO", Guid.CreateVersion7(), "5585999990000");

    private static AprovacaoPorResposta Servico(OrcamentoBanco.Servicos s) =>
        new(s.Db, s.Quotes, s.Aprovacao);

    /// <summary>OS com orçamento de dois itens, já ENVIADO (que é quando o carimbo nasce).</summary>
    private static async Task<Guid> OsComOrcamentoEnviadoAsync(OrcamentoBanco banco, OrcamentoBanco.Servicos s)
    {
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Pastilhas de freio dianteiras", PrecoUnitario: 420m),
            banco.RecepcaoId, "Recepção", null, default);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Troca de óleo e filtro", PrecoUnitario: 310m),
            banco.RecepcaoId, "Recepção", null, default);

        var envio = await s.Quotes.EnviarAsync(banco.TenantId, os.Id,
            new QuoteService.PedidoDeEnvio(Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);
        Assert.True(envio.Ok, envio.Erro?.Mensagem);
        s.Despachante.Eventos.Clear();
        return os.Id;
    }

    [Fact]
    public async Task Aprova_tudo_e_a_prova_diz_que_veio_do_WhatsApp()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s);

        var r = await Servico(s).TentarAprovarAsync(Pedido(banco.TenantId, osId));

        Assert.True(r.Aprovou, r.Motivo.ToString());
        Assert.Equal(2, r.ItensAprovados);
        Assert.Equal(730m, r.Total);

        var aceite = await db.AcceptanceRecords.FirstAsync(a => a.ServiceOrderId == osId);
        Assert.Equal(AcceptanceMethod.WhatsAppReply, aceite.Method);
        Assert.Equal(DecisionChannel.WhatsApp, aceite.DecisionChannel);
        Assert.Equal("Sidney Mota", aceite.SignerName);
        // A frase que alguém vai querer ler seis meses depois.
        Assert.Contains("APROVO", aceite.TermTextSnapshot);
        Assert.Contains("5585999990000", aceite.TermTextSnapshot);
        // Sem IP nem user-agent: a resposta veio por WhatsApp, não por navegador. Preencher com o
        // IP do webhook seria registrar prova falsa.
        Assert.Null(aceite.Ip);
        Assert.Null(aceite.UserAgent);
    }

    [Fact]
    public async Task Item_acrescentado_DEPOIS_do_envio_impede_a_aprovacao()
    {
        // O caso que justifica a trava inteira.
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, osId,
            new QuoteService.NovoItem(Descricao: "Rolamento dianteiro", PrecoUnitario: 900m),
            banco.RecepcaoId, "Recepção", null, default);

        var r = await Servico(s).TentarAprovarAsync(Pedido(banco.TenantId, osId));

        Assert.False(r.Aprovou);
        Assert.Equal(MotivoDaAprovacaoPorResposta.ConteudoMudouDepoisDoEnvio, r.Motivo);
        // E NADA foi aprovado: nem os dois itens originais.
        Assert.Empty(await db.AcceptanceRecords.Where(a => a.ServiceOrderId == osId).ToListAsync());
        var quoteId = (await db.Quotes.FirstAsync(q => q.ServiceOrderId == osId)).Id;
        Assert.DoesNotContain(await db.QuoteItems.Where(i => i.QuoteId == quoteId).ToListAsync(),
            i => i.ApprovalStatus == ApprovalStatus.Approved);
    }

    [Fact]
    public async Task Orcamento_sem_carimbo_nao_aprova_sozinho()
    {
        // Orçamento enviado antes de ORC-12 existir. Sem carimbo não há como saber o que o cliente
        // leu, e aprovar no escuro é o que a trava evita.
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s);

        var quote = await db.Quotes.FirstAsync(q => q.ServiceOrderId == osId);
        quote.SentContentHash = null;
        await db.SaveChangesAsync();

        var r = await Servico(s).TentarAprovarAsync(Pedido(banco.TenantId, osId));

        Assert.False(r.Aprovou);
        Assert.Equal(MotivoDaAprovacaoPorResposta.SemCarimboDeEnvio, r.Motivo);
    }

    [Fact]
    public async Task Sem_orcamento_aguardando_a_palavra_nao_significa_aprovacao()
    {
        // "APROVO" solto numa conversa sem orçamento aberto é só uma palavra.
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        var r = await Servico(s).TentarAprovarAsync(Pedido(banco.TenantId, os.Id));

        Assert.False(r.Aprovou);
        Assert.Equal(MotivoDaAprovacaoPorResposta.SemOrcamentoAguardando, r.Motivo);
    }

    [Fact]
    public async Task Responder_APROVO_duas_vezes_nao_aprova_duas_vezes()
    {
        // Cliente ansioso manda de novo. A segunda não pode gerar outro aceite.
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s);

        var primeira = await Servico(s).TentarAprovarAsync(Pedido(banco.TenantId, osId));
        Assert.True(primeira.Aprovou, primeira.Motivo.ToString());
        var segunda = await Servico(s).TentarAprovarAsync(Pedido(banco.TenantId, osId));

        Assert.False(segunda.Aprovou);
        Assert.Equal(MotivoDaAprovacaoPorResposta.NadaPendente, segunda.Motivo);
        Assert.Single(await db.AcceptanceRecords.Where(a => a.ServiceOrderId == osId).ToListAsync());
    }

    [Fact]
    public async Task A_OS_anda_para_aprovado_como_se_tivesse_vindo_do_link()
    {
        // O caminho da palavra não pode ser um atalho que deixa a OS num estado diferente.
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var osId = await OsComOrcamentoEnviadoAsync(banco, s);

        await Servico(s).TentarAprovarAsync(Pedido(banco.TenantId, osId));

        var quote = await db.Quotes.FirstAsync(q => q.ServiceOrderId == osId);
        Assert.Equal(QuoteStatus.Approved, quote.Status);
        Assert.Equal(DecisionChannel.WhatsApp, quote.DecisionChannel);
        Assert.NotNull(quote.AcceptanceRecordId);
        Assert.Contains("quote.approved", s.Despachante.Chaves);
    }
}
