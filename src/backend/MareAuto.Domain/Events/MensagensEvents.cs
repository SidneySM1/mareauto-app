namespace MareAuto.Domain.Events;

/// <summary>
/// Eventos do módulo <c>mensagens</c> (PLANO §3.14): falha de envio agregada, resposta do cliente
/// pelo webhook e mensagem avulsa. <c>customer.opted_out</c> NÃO mora aqui: o evento é do módulo
/// <c>clientes</c> (PLANO §3.3); o webhook o publica com <see cref="GenericDomainEvent"/> para não
/// criar dois tipos com o mesmo nome no mesmo namespace.
/// </summary>
public sealed record IntegrationSendFailedEvent : DomainEvent
{
    public const string Key = "integration.send_failed";

    /// <summary>
    /// Agregado (NOTIFICACOES §3: "IA (agregado 30 min)"). O <c>EntityId</c> é <c>Guid.Empty</c> DE
    /// PROPÓSITO: a <c>DedupeKey</c> inclui a entidade, e uma chave por linha que falhou daria um
    /// aviso por mensagem em vez de um aviso por janela de 30 min. O id da última linha vai nas
    /// variáveis, e o link leva à Fila filtrada por "Falhou".
    /// </summary>
    public IntegrationSendFailedEvent(Guid tenantId, Guid outboxMessageId, int falhas, string? ultimoErro,
        string? clientePrimeiroNome)
        : base(Key, tenantId, "OutboxMessage", Guid.Empty)
    {
        Variables = new Dictionary<string, object?>
        {
            ["fila.falhas"] = falhas,
            ["fila.ultimaMensagemId"] = outboxMessageId,
            ["integracao.erro"] = ultimoErro ?? "sem detalhe",
            ["integracao.nome"] = "WhatsApp",
            ["cliente.primeiroNome"] = clientePrimeiroNome ?? "cliente",
            [DomainEventKeys.Link] = "/mensagens?aba=fila&status=Failed",
        };
    }
}

/// <summary>
/// O cliente respondeu no WhatsApp e o webhook casou a mensagem com uma OS (MSG-11). Vai para a fila
/// da OS e a Recepção; dedupe de 60 min por cliente para uma conversa inteira não virar 20 avisos.
/// </summary>
public sealed record InboundCustomerRepliedEvent : DomainEvent
{
    public const string Key = "inbound.customer_replied";

    public InboundCustomerRepliedEvent(Guid tenantId, Guid serviceOrderId, Guid customerId,
        string clientePrimeiroNome, int? osNumero, string? texto, Guid? filaUsuarioId, string? filaPapel)
        : base(Key, tenantId, "ServiceOrder", serviceOrderId)
    {
        CustomerId = customerId;
        var vars = new Dictionary<string, object?>
        {
            ["cliente.primeiroNome"] = clientePrimeiroNome,
            ["os.numero"] = osNumero,
            ["inbound.texto"] = texto,
            [DomainEventKeys.Link] = $"/os/{serviceOrderId}?aba=mensagens",
        };
        if (filaUsuarioId is not null) vars[DomainEventKeys.DestinatariosUsuarios] = new[] { filaUsuarioId.Value };
        if (!string.IsNullOrWhiteSpace(filaPapel)) vars[DomainEventKeys.DestinatariosPapeis] = new[] { filaPapel };
        Variables = vars;
    }
}

/// <summary>
/// Mensagem avulsa escrita por uma pessoa (MSG-12 / API §15.2 <c>POST /api/mensagens/avulsa</c>).
/// Dedupe 0 (pode repetir) e sem coalescência: o texto é humano, ninguém engole a mensagem de ninguém.
/// </summary>
public sealed record ServiceOrderManualMessageEvent : DomainEvent
{
    public const string Key = "service_order.manual_message";

    /// <param name="veiculoModelo">
    /// O modelo do carro, para o <c>{{3}}</c> do template. Opcional porque nem todo chamador tem a
    /// OS em mãos — mas quem tem PRECISA mandar.
    /// </param>
    /// <param name="osNumero">
    /// O número da OS, para o <c>{{4}}</c>.
    ///
    /// <para>
    /// Estes dois chegaram em 13/12/2026, depois de um cliente real receber <i>"Mensagem da Maré
    /// Auto sobre o seu — (OS —)"</i>. O template <c>service_order.manual_message</c> tem cinco
    /// parâmetros e este evento só publicava um (o texto digitado); os outros caíam no
    /// <c>ParametrosDaMeta.ValorAusente</c>, que é o travessão. O despachante NÃO consulta a OS de
    /// propósito — "o módulo dono sabe o número da OS melhor que nós" —, então quem sabe tem de
    /// contar.
    /// </para>
    /// </param>
    public ServiceOrderManualMessageEvent(Guid tenantId, Guid customerId, string texto, string telefone,
        Guid? serviceOrderId, Guid? actorId, string? midiaUrl = null, string? midiaTipo = null, string? midiaNome = null,
        string? veiculoModelo = null, int? osNumero = null)
        : base(Key, tenantId, serviceOrderId is null ? "Customer" : "ServiceOrder", serviceOrderId ?? customerId)
    {
        CustomerId = customerId;
        ActorId = actorId;
        var vars = new Dictionary<string, object?>
        {
            [DomainEventKeys.TextoPronto] = texto,
            [DomainEventKeys.TelefoneCliente] = telefone,
            [DomainEventKeys.Link] = serviceOrderId is null ? $"/clientes/{customerId}" : $"/os/{serviceOrderId}?aba=mensagens",
        };
        // Só entram quando existem: variável ausente vira travessão, e travessão é melhor que uma
        // string vazia — a Meta RECUSA parâmetro vazio e a mensagem inteira não sairia.
        if (!string.IsNullOrWhiteSpace(veiculoModelo)) vars["veiculo.modelo"] = veiculoModelo;
        if (osNumero is not null) vars["os.numero"] = osNumero;
        if (!string.IsNullOrWhiteSpace(midiaUrl))
        {
            vars[DomainEventKeys.MidiaUrl] = midiaUrl;
            vars[DomainEventKeys.MidiaTipo] = midiaTipo ?? "image";
            vars[DomainEventKeys.MidiaNome] = midiaNome;
        }
        Variables = vars;
    }
}

/// <summary>
/// Chaves RESERVADAS de <c>IDomainEvent.Variables</c> que o despachante lê como instrução, e não como
/// variável de template (começam com <c>_</c>, então nunca aparecem num <c>{{…}}</c>). Qualquer módulo
/// pode usá-las para dizer ao <c>mensagens</c> quem mais recebe e para onde o sino aponta —
/// sem import cruzado e sem o <c>mensagens</c> conhecer OS, orçamento ou peça.
/// </summary>
public static class DomainEventKeys
{
    /// <summary>Deep link do sino (obrigatório na prática; sem ele o link cai em <c>/</c>).</summary>
    public const string Link = "_link";

    /// <summary>Usuários extras (<c>Guid</c>, <c>Guid[]</c> ou <c>IEnumerable&lt;Guid&gt;</c>): mecânico da OS, agente, auxiliar.</summary>
    public const string DestinatariosUsuarios = "_destinatarios.usuarios";

    /// <summary>Papéis extras (nome de <c>UserRole</c>): fila da OS (<c>QueueRole</c>).</summary>
    public const string DestinatariosPapeis = "_destinatarios.papeis";

    /// <summary>Telefone do cliente quando quem chama já o resolveu (contato PJ com <c>ReceivesMessages</c>).</summary>
    public const string TelefoneCliente = "_destinatarios.telefoneCliente";

    /// <summary>JID de grupo para este evento, sobrepondo o da regra.</summary>
    public const string GrupoJid = "_destinatarios.grupoJid";

    /// <summary>Texto JÁ pronto (mensagem avulsa, prévia do Radar): ignora o template do canal de cliente.</summary>
    public const string TextoPronto = "_texto";

    /// <summary>Título já pronto para o in-app (sobrepõe o <c>Subject</c> do template).</summary>
    public const string TituloPronto = "_titulo";

    public const string MidiaUrl = "_midia.url";
    public const string MidiaTipo = "_midia.tipo";
    public const string MidiaNome = "_midia.nome";

    /// <summary>Header <c>Idempotency-Key</c> repassado pelo endpoint (API §0).</summary>
    public const string IdempotencyKey = "_idempotencyKey";

    /// <summary>Verdadeiro quando a mensagem foi pedida na mão e deve ignorar dedupe e coalescência.</summary>
    public const string IgnorarDedupe = "_ignorarDedupe";

    /// <summary>Prefixo de toda chave reservada — variável de template nunca começa com isto.</summary>
    public const char Prefixo = '_';
}
