using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Meta;

namespace MareAuto.Tests.Meta;

/// <summary>
/// QUANDO VALE O PLANO B — a regra que decide se uma recusa da Meta pode sair pela sessão.
///
/// <para>
/// O caso, medido em 13/12/2026 na OS #96: o aviso "Veículo recebido" morreu com
/// <c>(#132001) Template name does not exist in the translation</c>. Conferido um a um contra a
/// conta: os 28 templates do catálogo EXISTEM lá e 27 estão <c>APPROVED</c>. O que falhou,
/// <c>koryumm_service_order_checked_in</c>, estava <c>PENDING</c> — na fila de revisão da Meta,
/// com <c>rejected_reason: NONE</c>. Não havia nada a consertar no código: havia alguém esperando.
/// </para>
///
/// <para>
/// Um template esperando aprovação não pode custar o aviso do cliente. O <c>OutboxWorker</c> passa
/// a mandar o texto pela sessão quando — e SÓ quando — a recusa é do template. Esta é a parte da
/// decisão que dá para testar sem rede, e é a que erra feio se for frouxa demais: cair na sessão
/// num erro de token ou de janela de 24 h seria insistir onde a resposta foi não, e repetir a
/// mensagem num número que já recusou.
/// </para>
/// </summary>
public sealed class RecusaDeTemplateTests
{
    [Theory]
    [InlineData(132000)] // parâmetro diferente do aprovado
    [InlineData(132001)] // nome não existe naquele idioma — o nosso caso, template PENDING
    [InlineData(132005)] // texto do template não bate
    [InlineData(132007)] // formato do parâmetro
    [InlineData(132012)] // formato do parâmetro
    [InlineData(132015)] // template pausado por qualidade
    [InlineData(132999)] // o fim da família
    public void A_familia_132xxx_e_do_template_e_aceita_o_plano_B(int codigo)
    {
        Assert.True(MetaWhatsAppSender.RecusaDeTemplate(codigo));
    }

    [Theory]
    [InlineData(190)]    // token inválido ou expirado
    [InlineData(131047)] // fora da janela de 24 h — é justamente por isto que existe template
    [InlineData(131026)] // o número não tem WhatsApp
    [InlineData(131031)] // conta bloqueada por violação de política
    [InlineData(131042)] // pendência de cobrança
    [InlineData(130429)] // limite de envio
    [InlineData(133000)] // número não registrado na Cloud API
    [InlineData(131999)] // vizinho de baixo da família
    [InlineData(null)]   // sem código: erro de rede ou resposta sem corpo
    public void O_resto_nao_melhora_trocando_de_provedor(int? codigo)
    {
        Assert.False(MetaWhatsAppSender.RecusaDeTemplate(codigo));
    }

    [Fact]
    public void O_resultado_carrega_a_classificacao_ate_o_worker()
    {
        // `ProblemaDeTemplate` é o que o `OutboxWorker` lê. Sem ele a informação morria no
        // `catch` do enviador, e a mensagem morria junto.
        var deTemplate = SendResult.Falha(404, "132001", retryable: false, problemaDeTemplate: true);
        var deOutraCoisa = SendResult.Falha(400, "número inválido", retryable: false);

        Assert.True(deTemplate.ProblemaDeTemplate);
        Assert.False(deOutraCoisa.ProblemaDeTemplate);

        // E o sucesso nunca é problema de template — o plano B não pode disparar sobre um envio
        // que deu certo e mandar a mesma mensagem duas vezes.
        Assert.False(SendResult.Sucesso("wamid.123").ProblemaDeTemplate);
    }
}
