using MareAuto.API.Endpoints.Radar;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Tests.Radar;

/// <summary>
/// O que o CARTÃO promete (<c>RadarMapas.Cartao</c>). Um teste de mapeamento, sem banco — o que
/// importa aqui é de onde sai cada resposta.
///
/// <para>
/// O defeito que estes testes trancam apareceu na tela em 12/12/2026: o consentimento de trinta
/// clientes foi revogado DEPOIS de as sugestões existirem, e o cartão continuou oferecendo "Match"
/// porque lia <c>RadarSuggestion.Sendable</c> — uma cópia de como era na madrugada. Quem clicasse
/// abria a OS e via a mensagem ser suprimida no <c>NotificationDispatcher</c>, que confere o
/// consentimento de AGORA. A tela prometia o que o sistema já sabia que não ia fazer.
/// </para>
/// </summary>
public class RadarCartaoTests
{
    private static readonly IReadOnlyDictionary<Guid, ServicoDoRadar> SemServicos =
        new Dictionary<Guid, ServicoDoRadar>();

    /// <summary>Sugestão nascida ENVIÁVEL — é o estado gravado que não pode mais mandar na tela.</summary>
    private static RadarSuggestion Sugestao(bool nasceuEnviavel = true)
    {
        var s = new RadarSuggestion
        {
            TenantId = Guid.CreateVersion7(),
            VehicleId = Guid.CreateVersion7(),
            CustomerId = Guid.CreateVersion7(),
            Headline = "Civic 2008 de Sidney: hora do óleo",
            Body = "Troca de óleo vencida.",
            MessagePreview = "Oi Sidney, aqui é da Maré Auto. Quer agendar?",
            Sendable = nasceuEnviavel,
            ExpiresAt = DateTime.UtcNow.AddDays(6),
        };
        s.DefinirSinais([new RadarSignal(RadarSignalCodes.OilOverdue, RadarPriority.High, "Óleo vencido",
            "136.500 km", nameof(MaintenancePlan), Guid.CreateVersion7(), null, null, null)]);
        return s;
    }

    private static Customer Cliente(Action<Customer>? ajustar = null)
    {
        var c = new Customer
        {
            Name = "Sidney Mota",
            Phone = "5585988887777",
            PhoneIsWhatsApp = true,
            WhatsAppTransactionalAllowed = true,
            WhatsAppMarketingAllowed = true,
        };
        ajustar?.Invoke(c);
        return c;
    }

    private static CartaoDoRadar Cartao(RadarSuggestion s, Customer? cliente) =>
        RadarMapas.Cartao(s, veiculo: null, cliente, SemServicos, usuarioId: null, totalOs: 0, ultimaVisita: null);

    /// <summary>O defeito exato que apareceu na tela.</summary>
    [Fact]
    public void Consentimento_revogado_depois_da_geracao_deixa_o_cartao_nao_enviavel()
    {
        var sugestao = Sugestao(nasceuEnviavel: true);
        var cliente = Cliente(c => c.WhatsAppMarketingAllowed = false);

        var cartao = Cartao(sugestao, cliente);

        Assert.False(cartao.Enviavel);
        Assert.Equal("sem_autorizacao", cartao.MotivoNaoEnviavel);
        // O gravado continua lá: é histórico do que valia quando a sugestão nasceu, e é o que
        // autoriza o gerador a gastar IA no texto. Só não manda mais na tela.
        Assert.True(sugestao.Sendable);
    }

    /// <summary>
    /// O contrário também: quem AUTORIZOU depois do lote da madrugada passa a poder receber. Com o
    /// <c>Sendable</c> gravado no comando, a tela negaria um envio que o despachante faria.
    /// </summary>
    [Fact]
    public void Consentimento_concedido_depois_da_geracao_deixa_o_cartao_enviavel()
    {
        var cartao = Cartao(Sugestao(nasceuEnviavel: false), Cliente());

        Assert.True(cartao.Enviavel);
        Assert.Null(cartao.MotivoNaoEnviavel);
    }

    [Fact]
    public void Cliente_sem_telefone_fala_de_contato_e_nao_de_recusa()
    {
        var cartao = Cartao(Sugestao(), Cliente(c => c.Phone = string.Empty));

        Assert.False(cartao.Enviavel);
        Assert.Equal("sem_contato", cartao.MotivoNaoEnviavel);
    }

    [Fact]
    public void Telefone_que_nao_e_whatsapp_fala_do_cadastro()
    {
        var cartao = Cartao(Sugestao(), Cliente(c => c.PhoneIsWhatsApp = false));

        Assert.False(cartao.Enviavel);
        Assert.Equal("sem_whatsapp", cartao.MotivoNaoEnviavel);
    }

    /// <summary>
    /// Cliente que o lote achou e que sumiu da leitura (excluído, outro tenant): sem cliente não há
    /// para onde mandar, e o cartão não pode prometer envio.
    /// </summary>
    [Fact]
    public void Sem_cliente_na_leitura_o_cartao_nao_e_enviavel()
    {
        var cartao = Cartao(Sugestao(), cliente: null);

        Assert.False(cartao.Enviavel);
        Assert.Equal("sem_contato", cartao.MotivoNaoEnviavel);
    }

    /// <summary>
    /// A oferta do Radar é MARKETING: o consentimento transacional ligado (que nasce ligado) não
    /// autoriza a mensagem do Match. Se um dia alguém trocar a finalidade, este teste cai.
    /// </summary>
    [Fact]
    public void Consentimento_transacional_sozinho_nao_autoriza_a_oferta_do_radar()
    {
        var cartao = Cartao(Sugestao(), Cliente(c =>
        {
            c.WhatsAppTransactionalAllowed = true;
            c.WhatsAppMarketingAllowed = false;
        }));

        Assert.False(cartao.Enviavel);
        Assert.Equal("sem_autorizacao", cartao.MotivoNaoEnviavel);
    }
}
