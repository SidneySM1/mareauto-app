using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Messaging;
using MareAuto.Infrastructure.Services.Meta;

namespace MareAuto.Tests.Meta;

/// <summary>
/// A TRAVA QUE FALTAVA: o EVENTO produz o token do botão — não o teste.
///
/// <para>
/// <c>TokenDoBotaoTests</c> tinha a tabela certa e media a coisa errada. Ele ENTREGA a variável
/// (<c>Vars("os.link", Link)</c>) e confere se <c>TokenDoBotao</c> sabe extrair o sufixo. Isso prova
/// que a função funciona; não prova que alguém lhe passa a variável. A tabela daquele teste era uma
/// declaração de intenção — "este evento deve levar <c>os.link</c>" — e nada conferia a intenção
/// contra o código.
/// </para>
///
/// <para>
/// O que isso custou, em 15/12/2026: dos nove templates que ganharam botão de URL na véspera,
/// QUATRO tinham eventos que nunca publicaram variável de link nenhuma —
/// <c>service_order.manual_message</c>, <c>post_delivery.follow_up</c>, <c>payment.pending</c> e
/// <c>receivable.overdue</c>. Em todos, <c>MetaWhatsAppSender.Impedimento</c> recusava antes da
/// rede, o <c>OutboxWorker</c> caía para a uazapi e a linha ficava <b>Sent</b>. Nenhum alarme: a
/// mensagem chega, do número errado e sem botão, com o motivo guardado em <c>LastError</c> — onde
/// ninguém olha. Foi descoberto rodando um atendimento inteiro no navegador, não por teste.
/// </para>
///
/// <para>
/// Por isso este teste CONSTRÓI o evento de verdade, do jeito que o módulo dono constrói, e só
/// então pergunta pelo token. É a única pergunta que importa: <i>a mensagem sai pela Meta?</i>
/// </para>
/// </summary>
public sealed class EventoProduzOTokenDoBotaoTests
{
    private const string LinkDaOs = "https://app.mareauto.site/p/os/OXCiAYCT33Gfz-OgZ7uneoVX2xPi6oAFoRrd_wOpIPw";
    private const string LinkDoOrcamento = LinkDaOs + "/orcamento";
    private const string LinkDaPesquisa = "https://app.mareauto.site/p/pesquisa/qK8vN2sTt0bQw1ZrY7cLm4HdXeJu";

    private static readonly Guid Tenant = Guid.Parse("00000000-0000-0000-0000-0000000000a1");
    private static readonly Guid OsId = Guid.Parse("00000000-0000-0000-0000-0000000000b2");
    private static readonly Guid ClienteId = Guid.Parse("00000000-0000-0000-0000-0000000000c3");
    private static readonly Guid Ator = Guid.Parse("00000000-0000-0000-0000-0000000000d4");

    /// <summary>O contexto que o módulo <c>os</c> monta em <c>ServiceOrderService.ContextoDeAsync</c>.</summary>
    private static OsContexto Os() => new(
        TenantId: Tenant, ServiceOrderId: OsId, CustomerId: ClienteId, Numero: 98,
        Status: ServiceOrderStatus.Ready, StatusRotulo: "Pronto",
        ClienteNome: "Sidney Mota", ClientePrimeiroNome: "Sidney", VeiculoModelo: "Civic",
        VeiculoPlaca: "HXJ-8G65", Total: 469m, LinkPublico: LinkDaOs);

    private static QuoteContexto Orcamento() => new(
        QuoteId: Guid.NewGuid(), Versao: 1, Round: 1, Total: 469m, TotalAprovado: 0m,
        ItensTotal: 4, ItensAprovados: 0, Link: LinkDoOrcamento);

    private static Receivable Parcela() => new()
    {
        Id = Guid.NewGuid(), TenantId = Tenant, CustomerId = ClienteId, ServiceOrderId = OsId,
        Amount = 469m, DueDate = new DateOnly(2026, 12, 20),
    };

    /// <summary>
    /// Todo evento, como o módulo dono dele o publica — com o link que o módulo tem em mãos.
    ///
    /// <para>
    /// Faltar um aqui é o próprio defeito: o teste de cobertura logo abaixo confere que esta lista
    /// cobre TODO template com botão do catálogo, então um template novo sem evento aqui reprova.
    /// </para>
    /// </summary>
    public static TheoryData<string, IDomainEvent> Eventos() => new()
    {
        { OsEventKeys.CheckedIn, new ServiceOrderCheckedInEvent(Os(), Ator) },
        { OsEventKeys.CheckInPhotos, new ServiceOrderCheckInPhotosEvent(Os(), Ator, "https://cdn/x.jpg", "frente.jpg") },
        { OsEventKeys.InProgress, new ServiceOrderInProgressEvent(Os(), Ator) },
        { OsEventKeys.WaitingParts, new ServiceOrderWaitingPartsEvent(Os(), Ator, "pastilha dianteira") },
        { OsEventKeys.EtaChanged, new ServiceOrderEtaChangedEvent(Os(), Ator, "peça atrasou") },
        { OsEventKeys.Ready, new ServiceOrderReadyEvent(Os(), Ator) },
        { OsEventKeys.ReadyNotCollected, new ServiceOrderReadyNotCollectedEvent(Os(), "13/12/2026") },
        { OsEventKeys.Delivered, new ServiceOrderDeliveredEvent(Os(), Ator) },
        { OsEventKeys.Cancelled, new ServiceOrderCancelledEvent(Os(), Ator, "OS duplicada", avisarCliente: true) },

        { QuoteEventKeys.Sent, new QuoteSentEvent(Os(), Orcamento(), Ator) },
        { QuoteEventKeys.Reminder, new QuoteReminderEvent(Os(), Orcamento()) },
        { QuoteEventKeys.Approved, new QuoteApprovedEvent(Os(), Orcamento(), Ator) },
        { QuoteEventKeys.AdditionalAuthorization, new QuoteAdditionalAuthorizationEvent(Os(), Orcamento(), Ator) },

        // Os três do dinheiro e o do pós-entrega: é aqui que o link passou a ser exigido de quem
        // publica, em 15/12/2026. Antes disso estes quatro saíam sem token nenhum.
        { FinanceiroEventKeys.PaymentReceived,
            new PaymentReceivedEvent(new Payment { Id = Guid.NewGuid(), TenantId = Tenant, CustomerId = ClienteId,
                                                   ServiceOrderId = OsId, Amount = 469m }, 98, "PIX", LinkDaOs) },
        { FinanceiroEventKeys.PaymentPending,
            new PaymentPendingEvent(Parcela(), 469m, 98, null, "Rubens", "Sidney Mota", LinkDaOs) },
        { FinanceiroEventKeys.ReceivableOverdue,
            new ReceivableOverdueEvent(Parcela(), 98, null, "Sidney Mota", manual: false, linkDaOs: LinkDaOs) },
        { LembretesEventKeys.PostDeliveryFollowUp,
            new PostDeliveryFollowUpEvent(Tenant, OsId, ClienteId, 98, "Civic", "HXJ8G65", LinkDaOs) },

        // A pesquisa leva o PRÓPRIO link, não o da OS: o botão abre a pergunta, não o resumo.
        { SurveySentEvent.Key,
            new SurveySentEvent(new SatisfactionSurvey { Id = Guid.NewGuid(), TenantId = Tenant, CustomerId = ClienteId,
                                                         ServiceOrderId = OsId }, LinkDaPesquisa, 98, "Civic") },
    };

    [Theory]
    [MemberData(nameof(Eventos))]
    public void O_evento_publica_uma_variavel_de_link_que_vira_token(string eventKey, IDomainEvent evento)
    {
        // A pergunta inteira: com as variáveis que o evento REALMENTE publica, sai token?
        var token = ParametrosDaMeta.TokenDoBotao(eventKey, evento.Variables);

        Assert.False(string.IsNullOrWhiteSpace(token),
            $"{eventKey}: o evento não publica nenhuma de {{os.link, orcamento.link, pesquisa.link}}. "
            + "A Meta recusa o template, a mensagem cai na uazapi e a linha fica Sent — sem ninguém ver.");
        Assert.DoesNotContain("://", token);
    }

    [Fact]
    public void A_lista_acima_cobre_todo_template_com_botao_do_catalogo()
    {
        // Sem isto a trava envelhece em silêncio: alguém marca `botaoUrl: true` num décimo nono
        // template, não acrescenta o evento aqui, e o teste de cima continua verde porque só olha o
        // que a lista traz.
        var naLista = Eventos().Select(linha => (string)linha[0]!).ToHashSet(StringComparer.Ordinal);
        var noCatalogo = TemplatesDaMeta.Todos.Where(t => t.TemBotaoUrl).Select(t => t.EventKey);

        var faltando = noCatalogo.Where(e => !naLista.Contains(e)).ToList();

        Assert.Equal([], faltando);
    }

    [Fact]
    public void Mensagem_avulsa_nao_tem_botao_porque_pode_nao_ter_OS()
    {
        // Esta é a exceção, e está aqui para ninguém "consertar" o catálogo de volta.
        //
        // `ServiceOrderManualMessageEvent` existe COM e SEM ordem de serviço: a tela de Mensagens
        // manda avulsa para um cliente, e um lembrete pessoal não tem OS. Sem OS não há link
        // público. Botão na Meta é tudo-ou-nada — o template exige o sufixo em TODO envio —, então
        // marcá-lo condenaria os envios sem OS à uazapi para sempre.
        var template = TemplatesDaMeta.PorEventKey(ServiceOrderManualMessageEvent.Key);

        Assert.NotNull(template);
        Assert.False(template!.TemBotaoUrl);

        var semOs = new ServiceOrderManualMessageEvent(Tenant, ClienteId, "Oi!", "5585999990000",
            serviceOrderId: null, actorId: Ator);
        Assert.Null(ParametrosDaMeta.TokenDoBotao(semOs.EventKey, semOs.Variables));
    }
}
