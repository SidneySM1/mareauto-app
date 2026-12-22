using MareAuto.API.Endpoints.Radar;
using MareAuto.Domain.Entities;

namespace MareAuto.Tests.Radar;

/// <summary>
/// O CURSOR QUE VOLTAVA AO COMEÇO SEM AVISAR.
///
/// <para>
/// O cursor do deck do Radar era só o id do último cartão entregue. Quando esse id não era
/// encontrado na lista, o início voltava a ZERO — e a fila recomeçava do primeiro cartão, em
/// silêncio, como se a pessoa tivesse chegado ao fim e dado a volta.
/// </para>
///
/// <para>
/// E não é caso raro: a lista é remontada a cada pedido, então basta alguém dar Match ou pular
/// AQUELE cartão entre uma página e a seguinte para o id sumir. Quem estava rolando via os dez
/// primeiros de novo e concluía que o sistema travou — foi assim que o "10 de 37" apareceu
/// repetindo cartão.
/// </para>
///
/// <para>
/// O cursor passou a ser <c>{posição}:{id}</c>. O id continua mandando quando existe (a ordem
/// pode ter mudado); a posição é a rede para quando ele não existe mais.
/// </para>
/// </summary>
public sealed class CursorDaFilaTests
{
    private static List<RadarSuggestion> Fila(int quantos) =>
        [.. Enumerable.Range(0, quantos).Select(i => new RadarSuggestion
        {
            Id = Guid.Parse($"00000000-0000-0000-0000-{i:D12}"),
        })];

    private static Guid IdDe(int i) => Guid.Parse($"00000000-0000-0000-0000-{i:D12}");

    [Fact]
    public void Sem_cursor_comeca_do_primeiro()
    {
        Assert.Equal(0, RadarEndpoints.InicioDoCursor(Fila(10), null));
        Assert.Equal(0, RadarEndpoints.InicioDoCursor(Fila(10), ""));
        Assert.Equal(0, RadarEndpoints.InicioDoCursor(Fila(10), "   "));
    }

    [Fact]
    public void Com_o_id_na_lista_segue_do_proximo()
    {
        Assert.Equal(4, RadarEndpoints.InicioDoCursor(Fila(10), $"3:{IdDe(3)}"));
    }

    [Fact]
    public void O_id_manda_quando_a_ordem_mudou_de_lugar()
    {
        // A ordem é embaralhada por usuário e por dia; a posição gravada pode ter envelhecido.
        // Achando o id, ele é a verdade — e a posição salva é ignorada de propósito.
        Assert.Equal(8, RadarEndpoints.InicioDoCursor(Fila(10), $"2:{IdDe(7)}"));
    }

    [Fact]
    public void O_ID_QUE_SUMIU_NAO_VOLTA_AO_COMECO()
    {
        // ESTE É O DEFEITO. O cartão do cursor foi decidido entre uma página e outra, então não
        // está mais na lista. Antes, `inicio` ficava 0 e a pessoa via os dez primeiros de novo.
        var sumido = Guid.Parse("11111111-1111-1111-1111-111111111111");

        Assert.Equal(6, RadarEndpoints.InicioDoCursor(Fila(10), $"5:{sumido}"));
    }

    [Fact]
    public void Posicao_maior_que_a_fila_para_no_fim_em_vez_de_estourar()
    {
        // A fila encolheu enquanto a pessoa rolava (vários cartões decididos por outra pessoa).
        var sumido = Guid.Parse("11111111-1111-1111-1111-111111111111");

        Assert.Equal(4, RadarEndpoints.InicioDoCursor(Fila(4), $"99:{sumido}"));
    }

    [Fact]
    public void Cursor_antigo_so_com_id_continua_valendo()
    {
        // Compatibilidade: um deck aberto antes do deploy manda o formato velho.
        Assert.Equal(4, RadarEndpoints.InicioDoCursor(Fila(10), IdDe(3).ToString()));
    }

    [Fact]
    public void Cursor_antigo_com_id_ja_decidido_para_em_vez_de_recomecar()
    {
        // Sem posição não dá para saber onde a pessoa estava. Parar mostra "acabou" e um F5
        // devolve a fila inteira; recomeçar mostraria cartão repetido e esconderia o resto.
        var sumido = Guid.Parse("11111111-1111-1111-1111-111111111111");

        Assert.Equal(10, RadarEndpoints.InicioDoCursor(Fila(10), sumido.ToString()));
    }

    [Fact]
    public void Lixo_no_cursor_nao_derruba_nem_recomeca_calado()
    {
        Assert.Equal(10, RadarEndpoints.InicioDoCursor(Fila(10), "nao-e-guid"));
        Assert.Equal(10, RadarEndpoints.InicioDoCursor(Fila(10), "abc:def"));
    }

    [Fact]
    public void A_pagina_anda_para_a_frente_sem_repetir_nem_pular()
    {
        var fila = Fila(25);
        var vistos = new List<Guid>();
        string? cursor = null;

        for (var volta = 0; volta < 10; volta++)
        {
            var pagina = RadarEndpoints.Paginar(fila, cursor, 10, out cursor);
            vistos.AddRange(pagina.Select(s => s.Id));
            if (cursor is null) break;
        }

        Assert.Equal(25, vistos.Count);
        Assert.Equal(25, vistos.Distinct().Count());
        Assert.Equal(fila.Select(s => s.Id), vistos);
    }

    [Fact]
    public void O_cursor_da_ultima_pagina_e_nulo()
    {
        RadarEndpoints.Paginar(Fila(10), null, 10, out var cursor);

        Assert.Null(cursor);
    }

    [Fact]
    public void O_cursor_carrega_posicao_e_id()
    {
        RadarEndpoints.Paginar(Fila(25), null, 10, out var cursor);

        Assert.Equal($"9:{IdDe(9)}", cursor);
    }
}
