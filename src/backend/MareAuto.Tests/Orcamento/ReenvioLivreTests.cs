using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Quotes;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// REENVIAR O ORÇAMENTO É LIVRE — pedido do dono em 13/12/2026, e um defeito medido na OS #96.
///
/// <para>
/// O que acontecia: com o carro já pronto, o botão "Enviar para aprovação" continuava na tela,
/// abria a gaveta de envio, e o servidor devolvia 409 com <i>"A OS não pode ir para o próximo
/// status: esta mudança de status não existe no fluxo da OS"</i>. Uma frase sobre STATUS para quem
/// só queria mandar o link de novo porque o cliente perdeu a mensagem.
/// </para>
///
/// <para>
/// A causa: <c>EnviarAsync</c> forçava a OS para <c>QuoteSent</c>. De <c>Pronto</c> — ou de
/// <c>Em execução</c>, ou de <c>Aprovado</c> — essa transição não existe, e com razão: o fluxo da
/// oficina não anda para trás. Mas reenviar não é andar para trás; é conversa com o cliente.
/// </para>
///
/// <para>
/// As duas metades que este arquivo tranca:
/// <list type="number">
///   <item>depois que a OS passou do orçamento, reenviar FUNCIONA e não mexe no status dela;</item>
///   <item>reenviar NÃO rebaixa decisão já tomada — um aprovado continua aprovado, senão o
///         cabeçalho diria "aguardando cliente" com os itens marcados como feitos.</item>
/// </list>
/// </para>
/// </summary>
public sealed class ReenvioLivreTests
{
    [Theory]
    [InlineData(ServiceOrderStatus.Approved)]
    [InlineData(ServiceOrderStatus.InProgress)]
    [InlineData(ServiceOrderStatus.WaitingParts)]
    [InlineData(ServiceOrderStatus.Ready)]
    [InlineData(ServiceOrderStatus.Delivered)]
    public async Task Depois_que_a_OS_passa_do_orcamento_o_reenvio_funciona_e_nao_mexe_no_status(ServiceOrderStatus status)
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            ValidadeDias: 7, Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        // A OS andou: o carro já está aprovado/em execução/pronto/entregue.
        os.Status = status;
        await db.SaveChangesAsync();
        s.Despachante.Eventos.Clear();

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            ValidadeDias: 7, Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        // Nenhuma transição: o carro continua onde está. É o coração do conserto.
        Assert.Null(r.TransicaoAplicada);
        Assert.Equal(status, r.Os!.Status);
        // E o link sai de novo, que é o ponto de reenviar.
        Assert.Contains("/p/os/", r.Link);
    }

    [Fact]
    public async Task Reenviar_nao_rebaixa_um_orcamento_ja_aprovado()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            ValidadeDias: 7, Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        var quote = await s.Quotes.VigenteAsync(banco.TenantId, os.Id, default);
        quote!.Status = QuoteStatus.Approved;
        os.Status = ServiceOrderStatus.InProgress;
        await db.SaveChangesAsync();

        var antesDoEnvio = quote.SentAt;

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            ValidadeDias: 7, Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        // Continua APROVADO. Voltar para `Sent` faria o cabeçalho dizer "aguardando cliente"
        // enquanto a execução mostra os itens feitos — e o aceite registrado viraria pendente.
        Assert.Equal(QuoteStatus.Approved, r.Quote!.Status);
        // Mas o carimbo de envio é novo: é um envio de verdade, e o `SentContentHash` precisa
        // valer para o conteúdo de AGORA, senão o "responda APROVO" aprovaria outra coisa.
        Assert.NotEqual(antesDoEnvio, r.Quote.SentAt);
        Assert.NotNull(r.Quote.SentContentHash);
    }

    [Fact]
    public async Task Antes_do_orcamento_a_transicao_continua_acontecendo()
    {
        // A outra metade da trava: o conserto não podia desligar o fluxo normal. Numa OS que ainda
        // não passou do orçamento, enviar CONTINUA levando a OS para "Orçamento enviado" (T11).
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            ValidadeDias: 7, Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        Assert.Equal("T11", r.TransicaoAplicada);
        Assert.Equal(ServiceOrderStatus.QuoteSent, r.Os!.Status);
    }

    [Fact]
    public async Task OS_cancelada_nao_reenvia()
    {
        // `Cancelled` ficou DE FORA da lista de propósito: orçamento de OS cancelada não volta a
        // circular. A recusa aqui é a mesma de antes, e continua certa.
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        os.Status = ServiceOrderStatus.Cancelled;
        await db.SaveChangesAsync();

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, new QuoteService.PedidoDeEnvio(
            Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        Assert.False(r.Ok);
    }
}
