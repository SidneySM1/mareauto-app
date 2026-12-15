using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Meta;

namespace MareAuto.Tests.Meta;

/// <summary>
/// O ELO QUE FALTAVA: o que o SISTEMA manda bate com o que o TEMPLATE da Meta espera.
///
/// <para>
/// Havia trava para o catálogo (<c>TemplatesDaMetaTests</c>) e para o botão
/// (<c>TokenDoBotaoTests</c>), e nenhuma para a contagem de PARÂMETROS. E é por aí que a Meta
/// recusa: template aprovado com <c>{{5}}</c> recebendo quatro valores volta <c>132000</c>
/// ("número de parâmetros diferente do aprovado"), a mensagem não sai, e o <c>OutboxWorker</c> cai
/// para a uazapi — o canal que, por decisão do dono, é o último.
/// </para>
///
/// <para>
/// O erro não aparece em desenvolvimento: sem credencial da Meta tudo sai pela uazapi em texto
/// livre, onde contagem de parâmetro não existe. Ele só se manifesta em produção, numa mensagem,
/// depois que alguém acrescentou uma variável ao template e esqueceu do mapa — ou o contrário.
/// </para>
///
/// <para>
/// Escrito em 14/12/2026, quando o dono perguntou se o sistema estava "100% alinhado com todos os
/// templates". O catálogo estava; esta conta ninguém tinha feito.
/// </para>
/// </summary>
public sealed class CatalogoBateComOSistemaTests
{
    [Fact]
    public void Todo_template_do_catalogo_tem_a_lista_de_variaveis_do_evento()
    {
        // Sem a lista, `ParametrosDaMeta.Json` devolve nulo e o envio pela Meta é bloqueado antes
        // da rede — a mensagem ao cliente simplesmente não sai por lá.
        var semLista = TemplatesDaMeta.Todos
            .Where(t => ParametrosDaMeta.Nomes(t.EventKey) is null)
            .Select(t => t.EventKey)
            .ToList();

        Assert.Equal([], semLista);
    }

    [Fact]
    public void A_contagem_de_variaveis_bate_com_a_do_template()
    {
        // ESTE É O TESTE QUE IMPORTA. Cada `{{n}}` do corpo aprovado precisa de um valor, na ordem.
        // A Meta não nomeia parâmetro posicional: sobrando ou faltando, ela recusa a mensagem
        // inteira com 132000.
        var fora = new List<string>();

        foreach (var t in TemplatesDaMeta.Todos)
        {
            var nomes = ParametrosDaMeta.Nomes(t.EventKey);
            if (nomes is null) continue; // o teste acima já reclama destes

            if (nomes.Count != t.Parametros)
                fora.Add($"{t.Nome}: template espera {t.Parametros}, o sistema manda {nomes.Count}");
        }

        Assert.Equal([], fora);
    }

    [Fact]
    public void Nenhuma_variavel_aparece_duas_vezes_no_mesmo_evento()
    {
        // Parâmetro repetido quase sempre é cópia-e-cola: a segunda ocupa a posição de outra, e a
        // mensagem sai aprovada e ERRADA — o pior desfecho, porque não gera erro nenhum.
        var repetidas = new List<string>();

        foreach (var evento in ParametrosDaMeta.Eventos)
        {
            var nomes = ParametrosDaMeta.Nomes(evento)!;
            var distintas = nomes.Distinct(StringComparer.Ordinal).Count();
            if (distintas != nomes.Count) repetidas.Add(evento);
        }

        Assert.Equal([], repetidas);
    }

    [Fact]
    public void Todo_evento_com_lista_de_variaveis_tem_template_no_catalogo()
    {
        // O contrário do primeiro teste: lista escrita para um evento que não tem template é código
        // morto que parece vivo — alguém a mantém achando que ela faz alguma coisa.
        var nomes = TemplatesDaMeta.Todos.Select(t => t.EventKey).ToHashSet(StringComparer.Ordinal);
        var orfas = ParametrosDaMeta.Eventos.Where(e => !nomes.Contains(e)).ToList();

        Assert.Equal([], orfas);
    }
}
