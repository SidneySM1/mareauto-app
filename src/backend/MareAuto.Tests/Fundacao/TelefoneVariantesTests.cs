using MareAuto.Domain.Common;

namespace MareAuto.Tests.Fundacao;

/// <summary>
/// O NONO DÍGITO, e as 179 mensagens que nunca acharam dono.
///
/// <para>
/// O WhatsApp entrega número brasileiro de celular sem o nono dígito a partir do DDD 31:
/// <c>558594308471</c> para quem está cadastrado como <c>5585994308471</c>. A busca do
/// <c>MessagingLookup</c> era igualdade exata, então o cliente nunca era encontrado — e com ele se
/// perdia tudo o que depende de saber quem falou.
/// </para>
///
/// <para>
/// A medida, feita no banco de produção em 15/12/2026: <b>179 entradas, 179 sem cliente</b>. Das
/// 179, só uma era de um cliente cadastrado — e era justamente o <c>APROVO</c> que o dono tocou no
/// botão "Aprovar tudo" do orçamento da OS #98. A OS seguiu em "Orçamento enviado"; do lado dele,
/// estava aprovado. Com o nono dígito inserido, aquela uma casa.
/// </para>
///
/// <para>
/// O pior caso não é o orçamento: é o <b>opt-out</b>. Quem respondia SAIR ou PARAR também não era
/// encontrado, e continuava recebendo.
/// </para>
/// </summary>
public sealed class TelefoneVariantesTests
{
    private const string ComONono = "5585994308471";   // como está no cadastro
    private const string SemONono = "558594308471";    // como a Meta entrega

    [Fact]
    public void O_numero_que_a_Meta_entrega_encontra_o_cadastro_com_o_nono_digito()
    {
        // ESTE É O CASO. Sem a variante, nada abaixo acha o cliente.
        Assert.Contains(ComONono, Telefone.VariantesDeBusca(SemONono));
    }

    [Fact]
    public void O_normalizador_canonico_sozinho_nao_resolve_e_e_por_isso_que_as_variantes_existem()
    {
        // Não é defeito do `Normalizar`: com 12 dígitos ele exige FIXO (começa em 2–5), e todo
        // celular começa em 6–9. Está certo para validar cadastro, e é cego para o que o WhatsApp
        // manda. Fixar isso aqui impede que alguém "simplifique" trocando um pelo outro.
        Assert.Null(Telefone.Normalizar(SemONono));
        Assert.Equal(ComONono, Telefone.Normalizar(ComONono));
    }

    [Fact]
    public void O_caminho_de_volta_tambem_vale_para_cadastro_antigo_salvo_sem_o_nono()
    {
        Assert.Contains(SemONono, Telefone.VariantesDeBusca(ComONono));
    }

    [Theory]
    // DDD 11: o WhatsApp manda COM o 9, e a variante sem ele não atrapalha — é só mais um candidato.
    [InlineData("5511969783785", "5511969783785")]
    // Com máscara, como alguém digita na tela.
    [InlineData("(85) 99430-8471", "5585994308471")]
    // Já normalizado entra igual.
    [InlineData("5585994308471", "5585994308471")]
    public void A_forma_normalizada_esta_sempre_entre_as_variantes(string entrada, string esperado)
    {
        Assert.Contains(esperado, Telefone.VariantesDeBusca(entrada));
    }

    [Fact]
    public void Fixo_nao_ganha_nono_digito_inventado()
    {
        // `5585333344 44` é fixo (começa em 3). Inserir um 9 criaria um celular que não existe e
        // poderia casar com OUTRO cliente — pior que não achar ninguém.
        var variantes = Telefone.VariantesDeBusca("558533334444");

        Assert.DoesNotContain("5585933334444", variantes);
        Assert.Contains("558533334444", variantes);
    }

    [Fact]
    public void DDD_que_nao_existe_nao_vira_celular()
    {
        // 20 não é DDD brasileiro. Sem a guarda, "5520 9999 9999" viraria "55209...".
        Assert.DoesNotContain("5520999999999", Telefone.VariantesDeBusca("552099999999"));
    }

    [Fact]
    public void Grupo_passa_intacto_e_nao_vira_telefone()
    {
        const string grupo = "120363413355619112@g.us";
        Assert.Equal([grupo], Telefone.VariantesDeBusca(grupo));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("sem digito nenhum")]
    public void Sem_numero_a_lista_vem_vazia_e_a_consulta_nem_roda(string? entrada)
    {
        // Lista vazia é o sinal para `ClientesPorTelefoneAsync` nem consultar: `phone = ANY('{}')`
        // não casa com nada, mas gastar ida ao banco para descobrir isso é desperdício.
        Assert.Empty(Telefone.VariantesDeBusca(entrada));
    }

    [Fact]
    public void Nenhuma_variante_se_repete()
    {
        // Entram na cláusula `= ANY(@p1)`: repetida não quebra, mas denuncia que a ordem de
        // inserção mudou sem alguém reparar.
        foreach (var entrada in new[] { ComONono, SemONono, "(85) 99430-8471", "558533334444" })
        {
            var v = Telefone.VariantesDeBusca(entrada);
            Assert.Equal(v.Distinct(StringComparer.Ordinal).Count(), v.Count);
        }
    }
}
