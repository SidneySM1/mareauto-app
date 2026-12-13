using MareAuto.API.Common;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Radar;

namespace MareAuto.API.Endpoints.Radar;

/// <summary>
/// Entidade → DTO num lugar só. O cartão da fila, o do detalhe e o da resposta do Match são o MESMO
/// objeto: o front tipa uma vez e o deck não precisa recarregar nada depois de uma ação.
///
/// As URLs de imagem e de logo apontam para o PRÓPRIO backend (CONTEXTO §4.6). No Radar isso importa
/// mais do que em qualquer outra tela: o cartão é meia tela de foto do modelo, e um CDN de terceiro
/// bloqueado no Wi-Fi da oficina deixaria o deck inteiro cinza.
///
/// <b>A classe é <c>public</c> como <c>OsMapas</c> e <c>BuscaMapas</c></b>, e pelo mesmo motivo:
/// mapeamento entidade → DTO tem teste de unidade. Era <c>internal</c>, e <c>MareAuto.Tests</c> não
/// tem <c>InternalsVisibleTo</c> — o cartão ficaria sem teste do mapeamento, que é o que esta classe
/// faz. Só o que o teste exercita abriu (<see cref="Cartao"/> e <see cref="Cliente"/>); o resto
/// segue <c>internal</c>.
/// </summary>
public static class RadarMapas
{
    /// <summary>
    /// Cartão completo (API §14). <paramref name="selo"/> é o nível do cliente já resolvido pela
    /// porta <c>ITierReader</c> e vem do dicionário montado em lote para a fila (API §25).
    /// </summary>
    public static CartaoDoRadar Cartao(RadarSuggestion s, Vehicle? veiculo, Customer? cliente,
        IReadOnlyDictionary<Guid, ServicoDoRadar> servicos, Guid? usuarioId, int totalOs, DateOnly? ultimaVisita,
        SeloDoClienteResponse? selo = null, string? fotoDoCarro = null)
    {
        var sinais = s.Sinais().Select(Sinal).ToList();

        // ENVIÁVEL É DO MOMENTO DA LEITURA, não do momento em que a sugestão nasceu.
        //
        // `RadarSuggestion.Sendable` é gravado na geração e continua existindo como HISTÓRICO (ver a
        // propriedade): serve para o gerador saber em quais sugestões vale gastar IA no texto. Ele
        // NÃO decide mais o que o cartão promete. Medido em produção em 12/12/2026: o consentimento
        // de trinta clientes foi revogado DEPOIS do lote da madrugada, o cartão continuou oferecendo
        // "Match" e a mensagem era suprimida no `NotificationDispatcher`, que confere o
        // consentimento de agora — a tela prometia o que o sistema já sabia que não ia fazer.
        //
        // Agora a flag e o motivo saem da MESMA leitura do cliente de agora, pela regra única de
        // `ConsentimentoDeWhatsApp` (a mesma que o despachante usa): duas verdades aqui seria o
        // mesmo defeito de volta, só com outro nome.
        var motivoNaoEnviavel = MotivoNaoEnviavel(cliente);

        return new CartaoDoRadar(
            s.Id,
            s.Priority,
            Rotulos.RadarPrioridade(s.Priority),
            s.Score,
            Veiculo(veiculo, fotoDoCarro),
            Cliente(cliente, totalOs, ultimaVisita, selo),
            s.Headline,
            s.Body,
            s.MessagePreview,
            sinais,
            s.SuggestedServiceIds
                .Select(id => servicos.TryGetValue(id, out var servico) ? servico : null)
                .Where(servico => servico is not null)
                .Select(servico => servico!)
                .ToList(),
            s.EstimatedKm,
            s.KmEstimated,
            motivoNaoEnviavel is null,
            motivoNaoEnviavel,
            s.AiFallback,
            s.ExpiresAt,
            s.PuladaPor(usuarioId),
            s.ShownCount);
    }


    /// <summary>
    /// Qual dado falta para poder mandar WhatsApp, no código que o front entende (a ordem importa:
    /// o que falta PRIMEIRO é o que a badge mostra). A REGRA não está aqui — está em
    /// <see cref="ConsentimentoDeWhatsApp"/>, a mesma que o <c>NotificationDispatcher</c> aplica no
    /// envio; aqui só se traduz o veredito para o contrato da tela. É lido do cliente DE AGORA,
    /// nunca do que estava gravado quando a sugestão nasceu.
    ///
    /// Marketing, e não transacional: a mensagem do Radar é oferta de serviço (DOMINIO §5.1).
    ///
    /// "Não quer mensagens" é acusação séria: só sai quando o cliente tem telefone, tem WhatsApp e
    /// ainda assim pediu para não receber. Faltando o telefone, o que falta é CONTATO.
    /// </summary>
    internal static string? MotivoNaoEnviavel(Customer? c) =>
        (c is null ? ImpedimentoDeWhatsApp.SemContato : c.ImpedimentoDoWhatsApp(marketing: true)) switch
        {
            ImpedimentoDeWhatsApp.SemContato => "sem_contato",
            ImpedimentoDeWhatsApp.SemWhatsApp => "sem_whatsapp",
            ImpedimentoDeWhatsApp.SemAutorizacao => "sem_autorizacao",
            _ => null,
        };
    internal static SinalDoRadar Sinal(RadarSignal sinal) =>
        new(sinal.Code,
            sinal.Priority,
            Rotulos.RadarPrioridade(sinal.Priority),
            sinal.Label,
            sinal.Detail,
            sinal.SourceEntityType,
            sinal.SourceEntityId,
            sinal.SourceDate,
            sinal.SourceLabel,
            Rotulos.RadarOrigem(sinal.SourceEntityType),
            sinal.MaintenanceTypeId,
            Rotulos.RadarSinal(sinal.Code));

    /// <summary>
    /// <paramref name="fotoDoCarro"/> já vem ASSINADO (<c>ImagemDoCarro.Url</c>): um
    /// <c>&lt;img&gt;</c> não manda <c>Authorization</c>, então URL de arquivo sem token volta
    /// 404. Sem ele, cai na imagem do modelo — o comportamento de hoje.
    /// </summary>
    internal static VeiculoDoRadar? Veiculo(Vehicle? v, string? fotoDoCarro = null) => v is null
        ? null
        : new VeiculoDoRadar(v.Id, v.Plate, v.PlacaFormatada, v.PlateFormat, v.Brand, v.Model, v.ModelFamily,
            v.ModelYear, v.Color, v.CurrentMileage,
            // VEI-09: no deck do Radar isso vale dobrado — quem decide o match reconhece o
            // carro que já passou pela oficina, não a foto de catálogo do modelo.
            //
            // Sem `PreviewImageUrl` aqui, pelo mesmo motivo que `OsMapas.Veiculo` já não usa: a
            // troca manual de imagem guarda a CHAVE do arquivo, e chave crua num `<img src>` volta
            // 404 (antes guardava a URL assinada, que vencia em uma hora e dava o mesmo 404). A
            // foto real deste carro chega por `fotoDoCarro`, já assinada; sem ela, a do modelo.
            fotoDoCarro ?? ImagemDoModelo(v), v.BrandLogoUrl ?? LogoDaMarca(v.Brand), v.Category);

    public static ClienteDoRadar? Cliente(Customer? c, int totalOs, DateOnly? ultimaVisita,
        SeloDoClienteResponse? selo = null) => c is null
        ? null
        : new ClienteDoRadar(c.Id, RadarFormato.PrimeiroNome(c.Name), c.NomeExibicao, c.PhoneIsWhatsApp,
            c.WhatsAppMarketingAllowed,
            ultimaVisita ?? (c.LastVisitAt is { } v ? DateOnly.FromDateTime(v) : null),
            totalOs,
            selo);

    internal static DestinatarioDaPrevia? Destinatario(Customer? c, bool telefoneCompleto) => c is null
        ? null
        : new DestinatarioDaPrevia(c.Id, c.NomeExibicao, RadarFormato.PrimeiroNome(c.Name),
            telefoneCompleto ? c.Phone : null, Telefone.Mascarar(c.Phone),
            c.PhoneIsWhatsApp, c.WhatsAppMarketingAllowed);

    /// <summary>Prévia servida pelo próprio backend; anônima e cacheada, funciona dentro e fora do login.</summary>
    internal static string? ImagemDoModelo(Vehicle v) =>
        string.IsNullOrWhiteSpace(v.Brand) || string.IsNullOrWhiteSpace(v.ModelFamily)
            ? null
            : $"/api/vehicles/preview/imagem?brand={Uri.EscapeDataString(v.Brand)}" +
              $"&model={Uri.EscapeDataString(v.ModelFamily)}" +
              (v.ModelYear is null ? string.Empty : $"&year={v.ModelYear}");

    internal static string? LogoDaMarca(string? marca) =>
        string.IsNullOrWhiteSpace(marca) ? null : $"/api/vehicles/brands/{Uri.EscapeDataString(marca)}/logo";

    internal static OsDoHistorico Historico(ServiceOrder os) =>
        new(os.Id, os.Number, os.Status, Rotulos.Status(os.Status), os.DeliveredAt,
            os.MileageOut ?? os.MileageIn, os.Total, os.CustomerComplaint);

    internal static PlanoDoHistorico Plano(MaintenancePlan p, string tipo) =>
        new(p.Id, tipo, p.Status, Rotulos.StatusDoPlano(p.Status), p.LastDoneAt, p.LastDoneKm, p.NextDueAt, p.NextDueKm);

    internal static MensagemDoHistorico Mensagem(OutboxMessage m) =>
        new(m.Id, m.EventKey, m.Body, m.Status, m.SentAt);

    internal static SugestaoAnterior Anterior(RadarSuggestion s) =>
        new(s.Id, s.Priority, s.Status, Rotulos.RadarSituacao(s.Status), s.Headline, s.GeneratedAt,
            s.DecidedAt, s.NotApplicableReason);

    internal static DecisaoResponse Decisao(RadarDecisao decisao) =>
        new(decisao.Sugestao!.Id, decisao.Sugestao.Status, Rotulos.RadarSituacao(decisao.Sugestao.Status),
            decisao.DesfazerAte, decisao.SinaisParaRevisar);

    internal static ServicoDoRadar Servico(ServiceCatalogItem s) => new(s.Id, s.Name, s.Price);
}
