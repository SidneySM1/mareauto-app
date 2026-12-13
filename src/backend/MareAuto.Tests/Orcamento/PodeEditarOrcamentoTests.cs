using MareAuto.API.Endpoints.Orcamento;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// <c>podeEditar</c> do <c>GET /api/os/{id}/orcamento</c> — e o caso que estava errado desde a
/// fundação: <b>OS sem orçamento nenhum</b>.
///
/// <para>
/// O que acontecia, visto em 13/12/2026 numa OS criada na hora: a condição era
/// <c>quote is not null &amp;&amp; quote.Editavel</c>, então sem orçamento a resposta dizia
/// <c>podeEditar: false</c>. O front usa esse campo para decidir se mostra a busca do catálogo,
/// "Item avulso", "Serviço de terceiro" e "Sugerir itens" — com ele falso, a tela do orçamento
/// abria zerada e SEM NENHUM caminho para começar. "Orçar agora" levava a um beco.
/// </para>
///
/// <para>
/// E o servidor aceitaria o item: <c>QuoteService.GarantirAsync</c> cria a versão 1 ao adicionar o
/// primeiro. Era só a resposta mentindo sobre o que o próprio servidor faz — o padrão "promessa não
/// cumprida" ao contrário: a tela escondia algo que existia.
/// </para>
///
/// <para>
/// Nenhum teste pegou porque todos partiam de um orçamento já criado (<c>OrcamentoBanco</c> semeia
/// um). O estado que ninguém testava era o PRIMEIRO, que é por onde toda OS passa.
/// </para>
/// </summary>
public sealed class PodeEditarOrcamentoTests
{
    private static Quote Orcamento(QuoteStatus status) => new()
    {
        Id = Guid.CreateVersion7(),
        TenantId = Guid.CreateVersion7(),
        ServiceOrderId = Guid.CreateVersion7(),
        Version = 1,
        Status = status,
    };

    [Fact]
    public void Sem_orcamento_ainda_a_OS_aceita_edicao()
    {
        // O caso do defeito: é assim que toda OS nasce, e é quando mais se precisa de poder editar.
        Assert.True(OrcamentoEndpoints.AceitaEdicao(null));
    }

    [Theory]
    [InlineData(QuoteStatus.Draft)]
    [InlineData(QuoteStatus.Sent)]
    [InlineData(QuoteStatus.PartiallyApproved)]
    [InlineData(QuoteStatus.Approved)]
    [InlineData(QuoteStatus.Expired)]
    public void Orcamento_vivo_continua_aceitando_edicao(QuoteStatus status)
    {
        // Não é a mesma coisa que "a equipe deve mexer": é "a porta não está trancada". Rascunho,
        // enviado, decidido em parte e vencido continuam editáveis (`Quote.Editavel`), e o vencido
        // precisa disso para as três saídas de ORC-04.
        Assert.True(OrcamentoEndpoints.AceitaEdicao(Orcamento(status)));
    }

    [Theory]
    [InlineData(QuoteStatus.Rejected)]
    [InlineData(QuoteStatus.Superseded)]
    public void Recusado_e_substituido_continuam_trancados(QuoteStatus status)
    {
        // A outra metade da trava: o conserto não podia abrir o que estava fechado de propósito.
        // Mexer num recusado exige nova versão — é o que `QuoteService.GarantirAsync` responde.
        Assert.False(OrcamentoEndpoints.AceitaEdicao(Orcamento(status)));
    }
}
