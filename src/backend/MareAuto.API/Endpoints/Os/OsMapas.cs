using MareAuto.API.Common;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.ServiceOrders;
using MareAuto.Infrastructure.Services.ServiceOrders;

namespace MareAuto.API.Endpoints.Os;

/// <summary>
/// Entidade → DTO num lugar só. A lista, o Kanban, o detalhe e as respostas de ação devolvem o MESMO
/// <see cref="OsResumo"/>, com os mesmos nomes de campo de API §0 — o front tipa uma vez e usa em
/// todas as telas.
///
/// A máscara de telefone é decidida aqui: sem <c>clientes.telefone_completo</c> resolvido (a flag
/// <c>MechanicSeesCustomerPhone</c> inclusa), o número sai só mascarado.
/// </summary>
public static class OsMapas
{
    /// <summary>
    /// <paramref name="selo"/> é o nível do cliente já resolvido pela porta <c>ITierReader</c>
    /// (API §25). Em LISTA ele vem do dicionário de <c>SelosDeNivel.LoteAsync</c> — uma consulta para
    /// a página inteira; um <c>SeloAsync</c> por linha seria o N+1 que o contrato proíbe. Ausente =
    /// sem selo, nunca erro.
    /// </summary>
    public static ClienteResumo? Cliente(Customer? c, bool telefoneCompleto, SeloDoClienteResponse? selo = null) => c is null
        ? null
        : new ClienteResumo(c.Id, c.NomeExibicao, telefoneCompleto ? c.Phone : null,
            Telefone.Mascarar(c.Phone), c.PhoneIsWhatsApp, c.Type, selo,
            TemDocumento: !string.IsNullOrWhiteSpace(c.Document));

    /// <summary>
    /// VEI-09: a foto real do carro ganha da imagem do modelo — é o carro deste cliente, com a cor
    /// certa, e não um exemplar genérico da Wikipedia.
    ///
    /// <paramref name="fotoDoCarro"/> vem PRONTO de quem chama, porque cada chamador assina de um
    /// jeito: tela logada usa <c>ImagemDoCarro.Url</c> (token na query, que é o que um
    /// <c>&lt;img&gt;</c> consegue mandar, já que ele não manda <c>Authorization</c>), e página
    /// pública usa a sua própria rota por token. Montar a URL aqui dentro não dá: o mapeador é
    /// estático e não alcança o storage que assina.
    ///
    /// É opcional porque este mapeador é o fundo de uma pilha longa (resumo da OS, Kanban, pátio,
    /// busca) e nem todo chamador tem o storage à mão. Sem a foto, cai na imagem do MODELO — que é
    /// exatamente o que a tela mostra hoje. Esquecer custa a foto real naquela tela, nunca uma
    /// imagem quebrada.
    /// </summary>
    public static VeiculoResumo? Veiculo(Vehicle? v, string? fotoDoCarro = null) => v is null
        ? null
        : new VeiculoResumo(v.Id, v.Plate, v.PlacaFormatada, v.PlateFormat, v.Brand, v.Model,
            v.ModelFamily, v.ModelYear, v.Color, v.CurrentMileage,
            // Sem `PreviewImageUrl` aqui: quando a oficina troca a imagem à mão, aquilo é a CHAVE
            // do arquivo (antes era a URL de 1 hora, que envelhecia gravada), e chave crua num
            // `<img src>` volta 404. A foto real deste carro chega assinada por `fotoDoCarro`.
            fotoDoCarro ?? ImagemDoModelo(v), v.BrandLogoUrl ?? LogoDaMarca(v.Brand));

    /// <summary>
    /// <paramref name="avatar"/> é a foto do mecânico JÁ ASSINADA (<see cref="FotoDePerfil"/>): no
    /// banco está a CHAVE, e chave crua num <c>&lt;img src&gt;</c> volta 404. Opcional pelo mesmo
    /// motivo de <c>fotoDoCarro</c> — este mapeador é o fundo de uma pilha longa (lista, Kanban,
    /// pátio, busca) e nem todo chamador tem o storage à mão. Sem ele a tela mostra as INICIAIS,
    /// que é o que ela já mostra hoje: a URL que ficava gravada vencia em uma hora e o
    /// <c>&lt;img&gt;</c> anônimo voltava 404 em silêncio.
    /// </summary>
    public static UsuarioResumo? Usuario(AppUser? u, string? avatar = null) => u is null
        ? null
        : new UsuarioResumo(u.Id, u.Name, u.Role, avatar, u.CalendarColor);

    /// <summary>Prévia servida pelo PRÓPRIO backend (CONTEXTO §4.6: nunca um CDN de terceiro).</summary>
    public static string? ImagemDoModelo(Vehicle v) =>
        string.IsNullOrWhiteSpace(v.Brand) || string.IsNullOrWhiteSpace(v.ModelFamily)
            ? null
            : $"/api/vehicles/preview/imagem?brand={Uri.EscapeDataString(v.Brand)}" +
              $"&model={Uri.EscapeDataString(v.ModelFamily)}" +
              (v.ModelYear is null ? string.Empty : $"&year={v.ModelYear}");

    public static string? LogoDaMarca(string? marca) =>
        string.IsNullOrWhiteSpace(marca) ? null : $"/api/vehicles/brands/{Uri.EscapeDataString(marca)}/logo";

    /// <summary>
    /// <paramref name="selo"/> vai no fim (e com padrão) para as dezenas de respostas de AÇÃO da OS
    /// continuarem chamando este mapeador sem mudar: quem monta lista, Kanban ou detalhe passa o selo;
    /// a resposta de uma transição não precisa dele, porque a tela recarrega a linha.
    /// </summary>
    /// <remarks>
    /// <paramref name="fotoDoCarro"/>, quando vem, é a foto REAL daquele carro (URL já assinada) e
    /// substitui a imagem do modelo. Opcional porque a maioria dos chamadores não tem o storage à
    /// mão — esquecer custa a foto real naquela tela, nunca uma imagem quebrada.
    /// </remarks>
    public static OsResumo Resumo(ServiceOrder os, Customer? cliente, Vehicle? veiculo, AppUser? mecanico,
        bool telefoneCompleto, uint? rowVersion = null, SeloDoClienteResponse? selo = null,
        string? fotoDoCarro = null, string? avatarDoMecanico = null) =>
        new(os.Id, os.Number, os.Status, Rotulos.Status(os.Status), os.Origin,
            Cliente(cliente, telefoneCompleto, selo), Veiculo(veiculo, fotoDoCarro), Usuario(mecanico, avatarDoMecanico),
            os.PromisedAt, os.EstaAtrasada(DateTime.UtcNow), os.CustomerWaiting, os.Total,
            os.HasPendingQuote, os.UpdatedAt ?? os.CreatedAt, os.Priority, os.CheckInIncomplete, rowVersion);

    public static HistoricoItem Historico(ServiceOrderStatusHistory h) =>
        new(h.Id, h.FromStatus, h.ToStatus, h.FromStatus is null ? null : Rotulos.Status(h.FromStatus.Value),
            Rotulos.Status(h.ToStatus), h.ActorName, h.Note, h.At);

    public static NotaDaOs Nota(ServiceOrderNote n) =>
        new(n.Id, n.Body, n.Visibility, Rotulos.VisibilidadeDaNota(n.Visibility), n.AuthorName, n.CreatedAt);

    public static AnexoDaOs Anexo(Attachment a, string? url) =>
        new(a.Id, a.FileName, a.ContentType, a.SizeBytes, a.Kind, a.Stage, a.Slot, a.Caption,
            a.VisibleToCustomer, a.UploadStatus, url, a.TakenAt);

    public static AvariaDaOs Avaria(VehicleDamage d) =>
        new(d.Id, d.Zone, Rotulos.ZonaDoVeiculo(d.Zone), d.DamageType, Rotulos.TipoDeAvaria(d.DamageType),
            d.Severity, Rotulos.GravidadeDaAvaria(d.Severity), d.Description, d.PreExisting, d.AttachmentId);

    public static AceiteDaOs Aceite(AcceptanceRecord a) =>
        new(a.Id, a.Kind, Rotulos.TipoDeAceite(a.Kind), a.Method, Rotulos.MetodoDeAceite(a.Method),
            a.SignerName, a.SignerDocument, a.Relationship, a.AcceptedAt, a.DocumentHash,
            a.SignatureAttachmentId is not null);

    public static ContatoDaOs Contato(ContactAttempt c) =>
        new(c.Id, c.Channel, Rotulos.CanalDeContato(c.Channel), c.Result, Rotulos.ResultadoDeContato(c.Result),
            c.Note, c.NextAttemptAt, c.ActorName, c.CreatedAt);

    public static GarantiaDaOs Garantia(OsBridge.GarantiaResumo g) =>
        new(g.Id, g.Descricao, g.Fim, g.FimKm, g.Status);

    public static FiscalDaOs Fiscal(ServiceOrder os) =>
        new(os.FiscalDocumentType, Rotulos.DocumentoFiscal(os.FiscalDocumentType),
            os.FiscalDocumentNumber, os.FiscalDocumentIssuedAt, os.FiscalDocumentUrl);

    public static TimelineItemDto Timeline(TimelineService.ItemDaTimeline i) =>
        new(i.Tipo, i.Quando, i.Titulo, i.Detalhe, i.Autor, i.Estado, i.ReferenciaId, i.Url);

    /// <summary>
    /// Ações que a tela pode oferecer no status atual (campo <c>acoesPermitidas</c> de API §7).
    /// Derivadas das transições permitidas pela máquina de estados — a tela nunca mostra um botão que
    /// o servidor vai recusar.
    /// </summary>
    public static IReadOnlyList<string> Acoes(ServiceOrderStatus status, IReadOnlyList<ServiceOrderStatus> alvos,
        bool checkInIncompleto)
    {
        var acoes = new List<string>();
        if (checkInIncompleto && status is not (ServiceOrderStatus.Delivered or ServiceOrderStatus.Cancelled))
            acoes.Add("completar_checkin");

        foreach (var alvo in alvos)
        {
            var acao = (status, alvo) switch
            {
                (ServiceOrderStatus.Contact, ServiceOrderStatus.Scheduled) => "agendar",
                (_, ServiceOrderStatus.CheckedIn) => "receber_veiculo",
                (_, ServiceOrderStatus.Diagnosing) => "iniciar_diagnostico",
                (_, ServiceOrderStatus.QuoteSent) => "enviar_orcamento",
                (ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Approved) => "aprovar_orcamento",
                (ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Approved) => "confirmar_estimativa",
                (_, ServiceOrderStatus.InProgress) when status == ServiceOrderStatus.WaitingParts => "retomar",
                (_, ServiceOrderStatus.InProgress) when status == ServiceOrderStatus.Ready => "retrabalhar",
                (_, ServiceOrderStatus.InProgress) when status == ServiceOrderStatus.Delivered => "reabrir",
                (_, ServiceOrderStatus.InProgress) => "iniciar_servico",
                (_, ServiceOrderStatus.WaitingParts) => "aguardar_pecas",
                (ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Ready) => "liberar_sem_servico",
                (_, ServiceOrderStatus.Ready) => "marcar_pronto",
                (_, ServiceOrderStatus.Delivered) => "entregar",
                (ServiceOrderStatus.Cancelled, _) => "desfazer_cancelamento",
                (_, ServiceOrderStatus.Cancelled) => "cancelar",
                _ => null,
            };
            if (acao is not null && !acoes.Contains(acao)) acoes.Add(acao);
        }
        return acoes;
    }

    /// <summary>Etapas do acompanhamento público (stepper em linguagem de cliente, OS-13).</summary>
    public static IReadOnlyList<EtapaPublica> EtapasPublicas(ServiceOrderStatus atual)
    {
        // Linha do tempo que o cliente entende: contato/agendamento não aparecem quando o carro já
        // está na oficina, e "aguardando peças" só aparece se for o estado atual.
        var trilha = new List<ServiceOrderStatus>
        {
            ServiceOrderStatus.CheckedIn,
            ServiceOrderStatus.QuoteSent,
            ServiceOrderStatus.Approved,
            ServiceOrderStatus.InProgress,
            ServiceOrderStatus.Ready,
            ServiceOrderStatus.Delivered,
        };

        if (atual is ServiceOrderStatus.Contact or ServiceOrderStatus.Scheduled)
            trilha.Insert(0, atual);
        if (atual == ServiceOrderStatus.Diagnosing)
            trilha.Insert(1, ServiceOrderStatus.Diagnosing);
        if (atual == ServiceOrderStatus.WaitingParts)
            trilha.Insert(trilha.IndexOf(ServiceOrderStatus.InProgress) + 1, ServiceOrderStatus.WaitingParts);
        if (atual == ServiceOrderStatus.Cancelled)
            trilha = [ServiceOrderStatus.Cancelled];

        var indiceAtual = trilha.IndexOf(atual);
        return trilha.Select((s, i) => new EtapaPublica(s, Rotulos.EtapaPublica(s),
            Concluida: indiceAtual >= 0 && i < indiceAtual,
            Atual: s == atual)).ToList();
    }

    /// <summary>Motivos que impedem a próxima ação, para a tela avisar antes de o usuário tentar.</summary>
    public static IReadOnlyList<string> Pendencias(ServiceOrderStateMachine.Fatos fatos, ServiceOrderStatus status)
    {
        var alvo = status switch
        {
            ServiceOrderStatus.CheckedIn or ServiceOrderStatus.Diagnosing => ServiceOrderStatus.QuoteSent,
            ServiceOrderStatus.InProgress => ServiceOrderStatus.Ready,
            ServiceOrderStatus.Ready => ServiceOrderStatus.Delivered,
            _ => (ServiceOrderStatus?)null,
        };
        if (alvo is null) return [];

        var transicao = ServiceOrderStateMachine.Buscar(status, alvo.Value);
        return transicao is null ? [] : ServiceOrderStateMachine.PreCondicoes(transicao, fatos);
    }
}
