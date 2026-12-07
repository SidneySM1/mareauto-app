using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Radar;

namespace MareAuto.Tests.Ia;

/// <summary>
/// IA-03 — redigir mensagem ao cliente (IA.md §6).
///
/// Cada recusa aqui é uma mensagem que NÃO pode chegar ao WhatsApp de um cliente pelo número da
/// oficina: link (cheira a golpe e derruba a reputação do número), preço que a oficina não combinou,
/// enxurrada de emoji, texto longo que ninguém lê, mensagem sem o nome da pessoa. Quando qualquer
/// uma falha, o texto vira o determinístico do objetivo — a tela continua oferecendo algo para
/// editar, com <c>fallback:true</c> e o motivo.
///
/// A validação é a MESMA do Radar (<c>RadarTextService.MensagemValida</c>), de propósito: duas
/// implementações da mesma regra divergem no primeiro ajuste, e aí uma das duas telas passa a mandar
/// link.
/// </summary>
public class IaMensagemServiceTests
{
    private static async Task<(IaBanco Banco, IaBanco.Servicos S, IaContextoDaOs Ctx)> MontarAsync(
        IaBanco.KyLlmFake? ia = null, IaEstado? estado = null)
    {
        var banco = new IaBanco();
        var db = banco.Novo();
        var s = banco.Montar(db, ia, estado);
        var ctx = await banco.ContextoAsync(s);
        return (banco, s, ctx);
    }

    private static string Resposta(string mensagem, string tom = "cordial") =>
        System.Text.Json.JsonSerializer.Serialize(new { mensagem, tom });

    // ───────────────────────── Caminho com IA ─────────────────────────

    [Fact]
    public async Task Mensagem_boa_e_aproveitada()
    {
        var texto = "Oi Sidney, aqui é da Maré Auto. Já estamos com o seu Civic na rampa e amanhã trazemos novidade. Pode ser?";
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = Resposta(texto, "direto") });
        using var _d = banco;

        var r = await s.Mensagem.RedigirAsync(ctx, "avisar_atraso", null, CancellationToken.None);

        Assert.False(r.Fallback);
        Assert.Null(r.Motivo);
        Assert.Equal(texto, r.Mensagem);
        Assert.Equal("direto", r.Tom);
    }

    [Fact]
    public async Task Chamada_usa_o_caso_de_uso_a_temperatura_e_o_timeout_de_IA_md()
    {
        var ia = new IaBanco.KyLlmFake
        {
            Resposta = Resposta("Oi Sidney, aqui é da Maré Auto. Tudo certo com o seu Civic. Posso ajudar em algo?"),
        };
        var (banco, s, ctx) = await MontarAsync(ia);
        using var _d = banco;

        await s.Mensagem.RedigirAsync(ctx, "agradecer", null, CancellationToken.None);

        Assert.Equal(AiUseCase.MessageDraft, ia.Usos[0]);
        Assert.Equal(IaMensagemService.Temperatura, ia.Opcoes[0].Temperature);
        Assert.Equal(IaMensagemService.Timeout, ia.Opcoes[0].Timeout);
    }

    [Theory]
    [InlineData("Oi Sidney, acompanhe em http://mare.local/os/1180", "link")]
    [InlineData("Oi Sidney, veja em www.mareauto.com", "link")]
    [InlineData("Oi Sidney, acesse mareauto.com.br", "link")]
    [InlineData("Oi Sidney, o serviço sai por R$ 1.250,00", "preço")]
    [InlineData("Oi Sidney, fica em 1250,00 no total", "preço")]
    [InlineData("Oi Sidney, são 1250 reais no serviço", "preço")]
    [InlineData("Oi Sidney 🎉🚗🔧 seu carro está pronto!", "emojis")]
    [InlineData("Olá, prezado cliente, seu veículo está pronto para retirada.", "nome do cliente")]
    public async Task Mensagem_que_viola_a_regra_cai_no_fallback_com_o_motivo(string texto, string pedacoDoMotivo)
    {
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = Resposta(texto) });
        using var _d = banco;

        var r = await s.Mensagem.RedigirAsync(ctx, "livre", null, CancellationToken.None);

        Assert.True(r.Fallback);
        Assert.NotEqual(texto, r.Mensagem);
        Assert.Contains(pedacoDoMotivo, r.Motivo);
        // E o texto que sobrou é válido: é o determinístico.
        Assert.True(RadarTextService.MensagemValida(r.Mensagem, "Sidney", out _));
    }

    [Fact]
    public async Task Mensagem_longa_demais_cai_no_fallback()
    {
        var longa = "Oi Sidney, " + new string('a', IaMensagemService.TamanhoMaximo);
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = Resposta(longa) });
        using var _d = banco;

        var r = await s.Mensagem.RedigirAsync(ctx, "livre", null, CancellationToken.None);

        Assert.True(r.Fallback);
        Assert.True(r.Mensagem.Length <= IaMensagemService.TamanhoMaximo);
    }

    [Fact]
    public async Task Dois_emojis_passam_e_acento_nao_conta_como_emoji()
    {
        var texto = "Oi Sidney, aqui é da Maré Auto 🙂. A revisão do seu Civic terminou. Quer buscar hoje? 👍";
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = Resposta(texto) });
        using var _d = banco;

        var r = await s.Mensagem.RedigirAsync(ctx, "agradecer", null, CancellationToken.None);

        Assert.False(r.Fallback);
        Assert.Equal(2, RadarTextService.ContarEmojis(r.Mensagem));
    }

    [Fact]
    public async Task Resposta_sem_a_chave_mensagem_cai_no_fallback()
    {
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { Resposta = """{"texto":"Oi Sidney"}""" });
        using var _d = banco;

        var r = await s.Mensagem.RedigirAsync(ctx, "livre", null, CancellationToken.None);

        Assert.True(r.Fallback);
        Assert.False(string.IsNullOrWhiteSpace(r.Motivo));
    }

    [Fact]
    public async Task Tom_ausente_vira_cordial()
    {
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake
        {
            Resposta = """{"mensagem":"Oi Sidney, aqui é da Maré Auto. O seu Civic está pronto. Quer buscar hoje?"}""",
        });
        using var _d = banco;

        var r = await s.Mensagem.RedigirAsync(ctx, "livre", null, CancellationToken.None);

        Assert.False(r.Fallback);
        Assert.Equal("cordial", r.Tom);
    }

    // ───────────────────────── Nada bloqueia o trabalho ─────────────────────────

    [Fact]
    public async Task Sem_chave_nem_chama_a_ia_e_devolve_o_texto_do_objetivo()
    {
        var ia = new IaBanco.KyLlmFake { Configurado = false, Resposta = Resposta("Oi Sidney, tudo bem?") };
        var (banco, s, ctx) = await MontarAsync(ia);
        using var _d = banco;

        var r = await s.Mensagem.RedigirAsync(ctx, "confirmar_agendamento", null, CancellationToken.None);

        Assert.Equal(0, ia.Chamadas);
        Assert.True(r.Fallback);
        Assert.Contains("Sidney", r.Mensagem);
        Assert.False(string.IsNullOrWhiteSpace(r.Motivo));
    }

    [Fact]
    public async Task Uso_desligado_no_card_nem_chama_a_ia()
    {
        var ia = new IaBanco.KyLlmFake { Resposta = Resposta("Oi Sidney, tudo bem?") };
        var desligado = new IaEstado(true, Diagnostico: true, Orcamento: true, Mensagens: false, "kyllm-rapido", null);
        var (banco, s, ctx) = await MontarAsync(ia, desligado);
        using var _d = banco;

        var r = await s.Mensagem.RedigirAsync(ctx, "agradecer", null, CancellationToken.None);

        Assert.Equal(0, ia.Chamadas);
        Assert.True(r.Fallback);
        Assert.Contains("desligado", r.Motivo);
    }

    [Theory]
    [InlineData("creditos_esgotados")]
    [InlineData("timeout")]
    [InlineData("rede")]
    public async Task Falha_da_ia_cai_no_fallback_sem_erro_ao_usuario(string codigo)
    {
        var (banco, s, ctx) = await MontarAsync(new IaBanco.KyLlmFake { ErroCodigo = codigo });
        using var _d = banco;

        var r = await s.Mensagem.RedigirAsync(ctx, "explicar_orcamento", null, CancellationToken.None);

        Assert.True(r.Fallback);
        Assert.EndsWith(".", r.Motivo);
        Assert.True(RadarTextService.MensagemValida(r.Mensagem, "Sidney", out _));
    }

    // ───────────────────────── Fallback determinístico ─────────────────────────

    [Fact]
    public async Task Fallback_vale_para_todos_os_objetivos_de_IA_md_6()
    {
        var (banco, s, ctx) = await MontarAsync();
        using var _d = banco;

        foreach (var objetivo in IaTermos.Objetivos)
        {
            var r = IaMensagemService.Fallback(ctx, objetivo, null);

            Assert.True(r.Fallback);
            Assert.True(RadarTextService.MensagemValida(r.Mensagem, "Sidney", out var motivo),
                $"{objetivo}: mensagem de fallback inválida ({motivo}) → {r.Mensagem}");
            Assert.Contains("Maré Auto", r.Mensagem);
            Assert.Contains("Civic", r.Mensagem);
        }
    }

    [Fact]
    public async Task Objetivo_desconhecido_vira_livre_e_nao_quebra()
    {
        var ia = new IaBanco.KyLlmFake { Configurado = false };
        var (banco, s, ctx) = await MontarAsync(ia);
        using var _d = banco;

        var r = await s.Mensagem.RedigirAsync(ctx, "pedir_pizza", null, CancellationToken.None);

        Assert.True(r.Fallback);
        Assert.True(RadarTextService.MensagemValida(r.Mensagem, "Sidney", out _));
    }

    [Fact]
    public async Task Fallback_de_veiculo_sem_modelo_fala_seu_carro()
    {
        var banco = new IaBanco(ajustarVeiculo: v => { v.ModelFamily = ""; v.Model = ""; });
        using var _d = banco;
        var s = banco.Montar(banco.Novo());
        var ctx = await banco.ContextoAsync(s);

        var r = IaMensagemService.Fallback(ctx, "agradecer", null);

        Assert.Contains("seu carro", r.Mensagem);
        Assert.True(RadarTextService.MensagemValida(r.Mensagem, "Sidney", out _));
    }

    [Fact]
    public async Task Fallback_de_cliente_sem_nome_nao_escreve_oi_voce()
    {
        var banco = new IaBanco(ajustarCliente: c => c.Name = " ");
        using var _d = banco;
        var s = banco.Montar(banco.Novo());
        var ctx = await banco.ContextoAsync(s);

        var r = IaMensagemService.Fallback(ctx, "agradecer", null);

        Assert.DoesNotContain("Oi você", r.Mensagem);
        Assert.StartsWith("Oi, aqui é da Maré Auto.", r.Mensagem);
    }

    [Fact]
    public async Task Fallback_nao_leva_preco_nem_link()
    {
        var (banco, s, ctx) = await MontarAsync();
        using var _d = banco;

        // A OS de teste tem Total = 1.250,00 — e o texto de fallback não cita valor nenhum.
        foreach (var objetivo in IaTermos.Objetivos)
        {
            var r = IaMensagemService.Fallback(ctx, objetivo, null);
            Assert.False(RadarTextService.TemPreco(r.Mensagem), $"{objetivo}: fallback com preço");
            Assert.False(RadarTextService.TemUrl(r.Mensagem), $"{objetivo}: fallback com link");
        }
    }
}
