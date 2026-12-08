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
            s.Sendable,
            MotivoNaoEnviavel(cliente),
            s.AiFallback,
            s.ExpiresAt,
            s.PuladaPor(usuarioId),
            s.ShownCount);
    }


    /// <summary>
    /// Qual dado falta para poder mandar WhatsApp (a ordem importa: o que falta PRIMEIRO é o que a
    /// badge mostra). Espelha <c>RadarContexto.Enviavel</c> — telefone preenchido, telefone que é
    /// WhatsApp e consentimento de marketing — e é lido do cliente DE AGORA, não do que estava
    /// gravado quando a sugestão nasceu.
    ///
    /// "Não quer mensagens" é acusação séria: só sai quando o cliente tem telefone, tem WhatsApp e
    /// ainda assim pediu para não receber. Faltando o telefone, o que falta é CONTATO.
    /// </summary>
    internal static string? MotivoNaoEnviavel(Customer? c)
    {
        if (c is null) return "sem_contato";
        if (string.IsNullOrWhiteSpace(c.Phone)) return "sem_contato";
        if (!c.PhoneIsWhatsApp) return "sem_whatsapp";
        if (!c.WhatsAppMarketingAllowed) return "sem_autorizacao";
        return null;
    }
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
            fotoDoCarro ?? v.PreviewImageUrl ?? ImagemDoModelo(v), v.BrandLogoUrl ?? LogoDaMarca(v.Brand), v.Category);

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
