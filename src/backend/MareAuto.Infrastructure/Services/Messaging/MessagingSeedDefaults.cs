using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// Catálogo padrão do módulo <c>mensagens</c>: as **59** <see cref="NotificationRule"/> de
/// NOTIFICACOES §3 e os templates pt-BR de §4 (PLANO §4.1 semeia exatamente isto por tenant).
/// É a fonte única do "Restaurar padrão" e do catálogo de <c>GET /api/mensagens/eventos</c>.
///
/// Convenção de templates (a chave única é tenant+evento+canal+audiência):
/// <list type="bullet">
/// <item><c>(WhatsApp, Customer)</c> = texto ao CLIENTE;</item>
/// <item><c>(InApp, Team)</c> = título + corpo do SINO; serve também ao WhatsApp da equipe quando não
///   há texto próprio;</item>
/// <item><c>(WhatsApp, Team)</c> = texto ao WhatsApp da equipe e ao GRUPO, já com dados minimizados
///   (primeiro nome, modelo, placa parcial — MSG-09);</item>
/// <item><c>(Email, Team)</c> = e-mail (P2), só onde o §4 dá texto de e-mail.</item>
/// </list>
/// Papéis da regra são só os papéis FIXOS do catálogo. "Mecânico atribuído", "agente", "fila da OS" e
/// "mecânico original" chegam nas chaves reservadas do evento (<c>DomainEventKeys</c>), porque o
/// módulo <c>mensagens</c> não conhece OS.
/// </summary>
public static class MessagingSeedDefaults
{
    /// <summary>
    /// Quantas regras o catálogo tem — conferido por teste (NOTIFICACOES §3). Era 58 até o link
    /// público de agendamento (AGE-06) acrescentar <c>appointment.public_requested</c>, e 63 até
    /// a aprovação por resposta (ORC-12) acrescentar <c>quote.reply_needs_check</c>.
    /// </summary>
    public const int TotalDeEventos = 67;

    public const string GrupoCliente = "Cliente";
    public const string GrupoEquipe = "Equipe";
    public const string GrupoResumos = "Resumos";
    public const string GrupoIntegracoes = "Integrações";

    /// <summary>Um evento do catálogo: roteamento padrão + textos padrão.</summary>
    public sealed record EventoPadrao(
        string Key,
        string Rotulo,
        string Grupo,
        string Descricao,
        NotificationChannel[] Canais,
        UserRole[] Papeis,
        UserRole[]? PapeisFallback,
        WindowKind Janela,
        int? DedupeMinutos,
        int CoalesceMinutos,
        bool Marketing,
        NotificationSeverity Severidade,
        TemplatePadrao[] Templates,
        bool LigadoPorPadrao = true);

    public sealed record TemplatePadrao(TemplateChannel Canal, Audience Audiencia, string? Assunto, string Corpo);

    // Atalhos para a tabela ficar legível.
    private const NotificationChannel IA = NotificationChannel.InApp;
    private const NotificationChannel WC = NotificationChannel.WhatsAppCustomer;
    private const NotificationChannel WT = NotificationChannel.WhatsAppTeam;
    private const NotificationChannel WG = NotificationChannel.WhatsAppGroup;
    private const NotificationChannel EM = NotificationChannel.Email;

    private const WindowKind JC = WindowKind.Customer;
    private const WindowKind JT = WindowKind.Team;
    private const WindowKind JN = WindowKind.None;

    private const NotificationSeverity Info = NotificationSeverity.Info;
    private const NotificationSeverity Aviso = NotificationSeverity.Warning;
    private const NotificationSeverity Critico = NotificationSeverity.Critical;

    private const UserRole Dono = UserRole.Owner;
    private const UserRole Gerente = UserRole.Manager;
    private const UserRole Recepcao = UserRole.Receptionist;
    private const UserRole Comercial = UserRole.Sales;
    private const UserRole Mecanico = UserRole.Mechanic;
    private const UserRole Auxiliar = UserRole.MechanicAssistant;
    private const UserRole Financeiro = UserRole.Finance;
    private const UserRole Estoquista = UserRole.Stock;

    // Janelas de dedupe em minutos (NOTIFICACOES §3). `null` = 1× por entidade.
    private const int UmaHora = 60;
    private const int UmDia = 1440;
    private const int TresDias = 4320;
    private const int TrintaDias = 43200;
    private const int UmAno = 525600;
    private const int UmaSemana = 10080;

    private static TemplatePadrao Cliente(string corpo) => new(TemplateChannel.WhatsApp, Audience.Customer, null, corpo);
    private static TemplatePadrao Sino(string titulo, string corpo) => new(TemplateChannel.InApp, Audience.Team, titulo, corpo);
    private static TemplatePadrao Grupo(string corpo) => new(TemplateChannel.WhatsApp, Audience.Team, null, corpo);
    private static TemplatePadrao Email(string assunto, string corpo) => new(TemplateChannel.Email, Audience.Team, assunto, corpo);

    /// <summary>O catálogo. A ORDEM é a de NOTIFICACOES §3 (a tela Mensagens › Regras mostra assim).</summary>
    public static readonly IReadOnlyList<EventoPadrao> Eventos =
    [
        new("service_order.contact_opened", "Novo atendimento (Contato)", GrupoEquipe,
            "OS criada em Contato (match do Radar ou contato manual).",
            [IA, WT], [Recepcao, Comercial], null, JT, 5, 0, false, Info,
            [Sino("Novo atendimento",
                "{{veiculo.modelo}} de {{cliente.primeiroNome}} — OS #{{os.numero}} em Contato{{#os.origemRadar}} (match de {{usuario.nome}} no Radar){{/os.origemRadar}}. Acompanhe a resposta do cliente.")]),

        new("service_order.checked_in", "Veículo recebido", GrupoCliente,
            "Entrada registrada: avisa o cliente, o mecânico atribuído e o grupo.",
            [WC, IA, WG], [], null, JC, UmDia, 0, false, Info,
            [Cliente("Oi {{cliente.primeiroNome}}! 🚗 Seu {{veiculo.modelo}} ({{veiculo.placa}}) já está com a gente aqui na {{oficina.nome}} — OS nº {{os.numero}}. Acompanhe tudo por aqui, em tempo real: {{os.link}}"),
             Sino("Nova OS #{{os.numero}}", "{{veiculo.modelo}} {{veiculo.placa}} de {{cliente.primeiroNome}}. Queixa: {{os.queixa}}"),
             Grupo("🚗 Entrada: {{veiculo.modelo}} {{veiculo.placaParcial}} ({{cliente.primeiroNome}}) — OS #{{os.numero}}")]),

        new("service_order.checkin_photos", "Fotos da entrada", GrupoCliente,
            "Fotos do check-in enviadas ao cliente para registro.",
            [WC], [], null, JC, null, 0, false, Info,
            // A FOTO vai anexada (uma só, a frente do carro) e o LINK leva ao álbum inteiro: seis
            // mídias seguidas no mesmo número é o caminho mais curto para a Meta bloquear o chip.
            [Cliente("{{cliente.primeiroNome}}, 📸 registramos o seu {{veiculo.modelo}} na entrada (OS {{os.numero}}). Todas as fotos ficam guardadas aqui: {{os.link}}")]),

        new("service_order.assigned", "OS atribuída a um mecânico", GrupoEquipe,
            "Mecânico (ou auxiliar) recebeu ou trocou de OS.",
            [IA, WT], [], null, JT, 5, 0, false, Info,
            [Sino("OS #{{os.numero}} para você", "{{veiculo.modelo}} {{veiculo.placa}} de {{cliente.primeiroNome}}. Queixa: {{os.queixa}}")]),

        new("service_order.diagnosis_done", "Diagnóstico concluído", GrupoEquipe,
            "O mecânico salvou o diagnóstico: hora de montar o orçamento.",
            [IA], [Recepcao, Comercial], null, JN, 5, 0, false, Info,
            [Sino("Diagnóstico concluído", "OS #{{os.numero}} ({{veiculo.modelo}}) — {{mecanico.nome}} concluiu o diagnóstico. Monte ou revise o orçamento.")]),

        new("quote.sent", "Orçamento enviado", GrupoCliente,
            "Orçamento enviado ao cliente. Sai sempre: nunca é coalescido.",
            [WC, IA], [Recepcao], null, JC, UmaHora, 0, false, Info,
            // ORC-11: a mensagem passou a MOSTRAR os itens. Antes dizia só o total e mandava o
            // link — quem só queria dizer "pode fazer" tinha de abrir uma página para saber o que
            // ia pagar. O bloco `{{#orcamento.itens}}` some sozinho quando não há o que decidir.
            [Cliente("{{cliente.primeiroNome}}, seu orçamento está pronto! 🧾\n{{veiculo.modelo}} · OS #{{os.numero}}\n\n{{#orcamento.itens}}{{orcamento.itens}}\n\n{{/orcamento.itens}}Total: {{orcamento.total}} ⏳ vale até {{orcamento.validade}}\n\nPara aprovar TUDO, responda APROVO.\nPara escolher item por item: {{orcamento.link}}\nQualquer dúvida, é só responder. 😉"),
             Sino("Orçamento enviado", "OS #{{os.numero}}: {{orcamento.total}} enviado a {{cliente.primeiroNome}}.")]),

        new("quote.reply_needs_check", "Cliente respondeu APROVO e precisa de conferência", GrupoEquipe,
            "ORC-12: o cliente escreveu APROVO no WhatsApp, mas não deu para aprovar sozinho — "
            + "normalmente porque o orçamento mudou depois do envio. Ele ACHA que autorizou.",
            [IA], [Recepcao], [Comercial], JN, UmaHora, 0, false, Aviso,
            [Sino("Cliente respondeu APROVO — confira",
                "{{cliente.primeiroNome}} respondeu APROVO na OS #{{os.numero}}, mas {{resumo.motivoAprovacao}}.")]),

        new("quote.reminder", "Orçamento sem resposta", GrupoCliente,
            "Lembrete após QuoteReminderHours sem resposta do cliente.",
            [WC, IA], [Comercial], null, JC, null, 0, false, Info,
            [Cliente("Oi {{cliente.primeiroNome}}, tudo bem? 😊 O orçamento do seu {{veiculo.modelo}} ainda está esperando seu ok. Ficou alguma dúvida? A gente explica com todo o gosto: {{orcamento.link}}"),
             Sino("Orçamento sem resposta", "OS #{{os.numero}} aguarda {{cliente.primeiroNome}} há 24 h. Vale um contato.")]),

        new("quote.approved", "Orçamento aprovado", GrupoCliente,
            "Aprovação total: confirma ao cliente e avisa mecânico, recepção e grupo.",
            [WC, IA, WT, WG], [Recepcao], null, JC, null, 0, false, Info,
            [Cliente("Obrigado pela confiança, {{cliente.primeiroNome}}! 🙌 Orçamento da OS {{os.numero}} aprovado — seu {{veiculo.modelo}} já entrou na fila da equipe. Previsão: {{os.previsao}}. Avisamos assim que ficar pronto! 🔧"),
             Sino("Orçamento aprovado", "{{cliente.primeiroNome}} aprovou a OS #{{os.numero}} ({{veiculo.placa}}). Total {{orcamento.total}}."),
             Grupo("✅ Aprovado: OS #{{os.numero}} {{veiculo.modelo}} — {{orcamento.total}}")]),

        new("quote.partially_approved", "Aprovação parcial", GrupoEquipe,
            "O cliente aprovou parte dos itens.",
            [IA, WG], [Recepcao, Comercial], null, JN, null, 0, false, Info,
            [Sino("Aprovação parcial", "OS #{{os.numero}}: {{cliente.primeiroNome}} aprovou {{orcamento.itensAprovados}} de {{orcamento.itensTotal}} itens ({{orcamento.total}}).")]),

        new("quote.rejected", "Orçamento recusado", GrupoEquipe,
            "Recusa total: decidir entre liberar o veículo ou fazer contato.",
            [IA, WG], [Comercial, Recepcao, Gerente, Dono], null, JN, null, 0, false, Aviso,
            [Sino("Orçamento recusado", "OS #{{os.numero}} ({{veiculo.modelo}} de {{cliente.primeiroNome}}) recusado. Motivo: {{orcamento.motivoRecusa}}. Liberar o veículo ou fazer contato?")]),

        new("quote.expired", "Orçamento venceu", GrupoEquipe,
            "Passou da validade sem resposta.",
            [IA], [Recepcao, Comercial], null, JN, null, 0, false, Aviso,
            [Sino("Orçamento venceu", "OS #{{os.numero}}: orçamento venceu em {{orcamento.validade}}. Ações: renovar validade, nova versão ou liberar sem serviço.")]),

        new("quote.additional_pending", "Serviço adicional encontrado", GrupoEquipe,
            "O mecânico incluiu item novo: revisar antes de enviar ao cliente.",
            [IA], [Recepcao, Comercial], null, JN, 5, 0, false, Info,
            [Sino("Serviço adicional encontrado", "OS #{{os.numero}}: {{mecanico.nome}} adicionou {{orcamento.itemExtra}}. Revise e envie ao cliente.")]),

        new("quote.additional_authorization", "Autorização de serviço adicional", GrupoCliente,
            "Pedido de autorização do item extra ao cliente.",
            [WC], [], null, JC, null, 0, false, Info,
            [Cliente("{{cliente.primeiroNome}}, uma coisinha 🔍: durante o serviço no {{veiculo.modelo}} encontramos {{orcamento.itemExtra}} ({{orcamento.itemExtraValor}}). Autoriza? Dá uma olhada nos detalhes e responda por aqui: {{orcamento.link}}")]),

        new("quote.update_requested", "Cliente pediu orçamento atualizado", GrupoEquipe,
            "Pedido feito no link público de um orçamento vencido.",
            [IA], [Recepcao], null, JN, UmaHora, 0, false, Info,
            [Sino("Cliente pediu orçamento atualizado", "{{cliente.primeiroNome}} ({{veiculo.modelo}}) pediu atualização do orçamento vencido da OS #{{os.numero}}.")]),

        new("service_order.in_progress", "Serviço iniciado", GrupoCliente,
            "Execução começou.",
            [WC], [], null, JC, null, 30, false, Info,
            [Cliente("{{cliente.primeiroNome}}, mão na massa! 🔧 Começamos o serviço no seu {{veiculo.modelo}} (OS {{os.numero}}). Previsão: {{os.previsao}}. Acompanhe por aqui: {{os.link}}")]),

        new("service_order.waiting_parts", "Aguardando peças", GrupoCliente,
            "O serviço parou esperando peça.",
            [WC, IA], [Estoquista, Recepcao], [Recepcao], JC, UmDia, 0, false, Info,
            [Cliente("{{cliente.primeiroNome}}, seu {{veiculo.modelo}} está esperando a chegada das peças 📦. Nova previsão: {{os.previsao}} — assim que chegarem, retomamos e te avisamos!"),
             Sino("OS aguardando peças", "OS #{{os.numero}} aguarda {{peca.nome}}.")]),

        new("service_order.parts_requested", "Pedido de peça", GrupoEquipe,
            "O mecânico pediu peça; sem estoquista ativo, cai na Recepção.",
            [IA, WT], [Estoquista], [Recepcao], JT, 5, 0, false, Info,
            [Sino("Pedido de peça", "{{mecanico.nome}} pediu {{peca.qtd}}× {{peca.nome}} para a OS #{{os.numero}}{{#peca.bloqueante}} e não consegue continuar sem ela{{/peca.bloqueante}}.")]),

        new("service_order.parts_received", "Peças chegaram", GrupoEquipe,
            "Peça separada/entregue: pode retomar o serviço.",
            [IA, WT], [Recepcao], null, JT, 5, 0, false, Info,
            [Sino("Peças chegaram", "Peças da OS #{{os.numero}} ({{veiculo.modelo}}) chegaram. Pode retomar.")]),

        new("service_order.eta_changed", "Previsão alterada", GrupoCliente,
            "Mudou o prazo prometido.",
            [WC, IA], [Recepcao], null, JC, UmaHora, 30, false, Info,
            [Cliente("{{cliente.primeiroNome}}, a previsão de entrega do seu {{veiculo.modelo}} mudou para {{os.previsao}} ⏱️. Desculpe o transtorno, tá? Qualquer dúvida, estamos aqui. 🙏"),
             Sino("Previsão alterada", "OS #{{os.numero}} ({{veiculo.modelo}}): nova previsão {{os.previsao}}. Motivo: {{os.motivo}}.")]),

        new("service_order.ready", "Veículo pronto", GrupoCliente,
            "Pronto para retirada. Sai sempre: nunca é coalescido.",
            [WC, IA, WG], [Recepcao], null, JC, null, 0, false, Info,
            [Cliente("Boa notícia, {{cliente.primeiroNome}}! 🎉 Seu {{veiculo.modelo}} ({{veiculo.placa}}) está prontinho. Total: {{os.total}} · 🕐 retirada: {{oficina.horario}}. Detalhes: {{os.link}}"),
             Sino("Veículo pronto", "OS #{{os.numero}} pronta para entrega."),
             Grupo("🏁 Pronto: {{veiculo.modelo}} {{veiculo.placaParcial}} — OS #{{os.numero}}")]),

        new("service_order.ready_not_collected", "Pronto e não retirado", GrupoCliente,
            "24 h no sino; 48 h no WhatsApp e a cada 3 dias (máx. 3).",
            [IA, WC], [Recepcao], null, JC, TresDias, 0, false, Aviso,
            [Cliente("Oi {{cliente.primeiroNome}}! 🚗 Seu {{veiculo.modelo}} está pronto desde {{os.prontoEm}} e esperando você aqui na {{oficina.nome}}. Quer combinar um horário para a retirada? 🕐\nDetalhes e contato: {{os.link}}"),
             Sino("Pronto e não retirado", "OS #{{os.numero}} pronta desde {{os.prontoEm}}.")]),

        new("service_order.delivered", "Veículo entregue", GrupoCliente,
            "Entrega concluída; o Financeiro é avisado quando há saldo em aberto.",
            [WC, IA, WG], [Financeiro], null, JC, null, 0, false, Info,
            [Cliente("Obrigado pela confiança, {{cliente.primeiroNome}}! 🤝 Seu {{veiculo.modelo}} foi entregue — boa estrada! 🛣️ O resumo do serviço, as garantias e o recibo ficam guardados aqui: {{os.link}}"),
             Sino("Entrega com saldo em aberto", "OS #{{os.numero}} entregue a {{cliente.nome}} com saldo de {{os.saldo}}."),
             Grupo("🤝 Entregue: OS #{{os.numero}} {{veiculo.modelo}} — {{os.total}}")]),

        new("service_order.cancelled", "OS cancelada", GrupoCliente,
            "Cancelamento em qualquer etapa; o cliente só é avisado se já tinha entrada ou orçamento.",
            [WC, IA, WG], [Recepcao], null, JC, null, 0, false, Info,
            [Cliente("{{cliente.primeiroNome}}, a OS {{os.numero}} do seu {{veiculo.modelo}} foi cancelada conforme combinado. Quando precisar, a porta está aberta — é só chamar! 👋"),
             Sino("OS cancelada", "OS #{{os.numero}} cancelada: {{os.motivo}}")]),

        new("service_order.promised_at_overdue", "Prazo estourado", GrupoEquipe,
            "Passou do prazo prometido mais a tolerância.",
            [IA, WT], [Gerente, Dono, Recepcao], null, JT, null, 0, false, Aviso,
            [Sino("Prazo estourado", "OS #{{os.numero}} ({{veiculo.placa}}) passou do prazo prometido {{os.prazo}} e está {{os.status}}.")]),

        new("service_order.stale", "OS paradas", GrupoEquipe,
            "Às 09:00, OS sem movimento há mais que StaleOsHours (agregado).",
            [IA], [Gerente, Dono], null, JN, UmDia, 0, false, Aviso,
            [Sino("OS paradas", "{{resumo.qtdParadas}} OS sem movimento há mais de 48 h. Ex.: #{{os.numero}} ({{veiculo.modelo}}) em {{os.status}}.")]),

        new("service_order.reopened", "OS reaberta", GrupoEquipe,
            "Alguém reabriu uma OS entregue ou cancelada.",
            [IA], [Gerente, Dono, Recepcao], null, JN, 5, 0, false, Aviso,
            [Sino("OS reaberta", "{{usuario.nome}} reabriu a OS #{{os.numero}}: {{os.motivo}}")]),

        new("service_order.manual_message", "Mensagem avulsa ao cliente", GrupoCliente,
            "Texto escrito na hora por uma pessoa (sem modelo): respeita a janela e o opt-out, mas não o dedupe.",
            [WC], [], null, JC, 0, 0, false, Info, []),

        new("appointment.created", "Agendamento criado", GrupoCliente,
            "Horário marcado.",
            [WC, IA], [Recepcao], null, JC, null, 0, false, Info,
            [Cliente("Agendado, {{cliente.primeiroNome}}! ✅ {{agendamento.data}} às {{agendamento.hora}} para {{agendamento.servico}} no {{veiculo.modelo}}, aqui na {{oficina.nome}}. 📍 {{oficina.endereco}}. Até lá!"),
             Sino("Novo agendamento", "{{agendamento.data}} {{agendamento.hora}} — {{veiculo.modelo}} de {{cliente.primeiroNome}}")]),

        // Link público de agendamento (AGE-06). Só EQUIPE: quem fala com o cliente é
        // `appointment.created` — na hora, quando a confirmação é automática; na confirmação da
        // recepção, quando é manual. Os canais e os papéis desta regra são mantidos em dia pela tela
        // Configurações › Link de agendamento (`PublicBookingSettingsService.SincronizarRegraAsync`):
        // é ela que traduz "avisar no grupo / avisar estes papéis" para cá.
        // Severidade Aviso porque, no modo manual, o pedido ESPERA alguém — não é informativo.
        new("appointment.public_requested", "Agendamento pelo link público", GrupoEquipe,
            "O cliente marcou sozinho pelo link público (Instagram, status do WhatsApp, Google).",
            [IA, WT, WG], [Recepcao], [Gerente], JN, null, 0, false, Aviso,
            [Sino("Agendamento pelo link",
                "{{agendamento.data}} às {{agendamento.hora}} — {{agendamento.contato}} ({{agendamento.telefone}}) para {{agendamento.servico}}{{#veiculo.modelo}}, {{veiculo.modelo}}{{/veiculo.modelo}}. Situação: {{agendamento.confirmacao}}."),
             Grupo("🗓️ Pelo link: {{agendamento.data}} às {{agendamento.hora}} — {{agendamento.servico}} ({{agendamento.contato}}). {{agendamento.confirmacao}}.")]),

        new("appointment.reminder_24h", "Lembrete de agendamento (24 h)", GrupoCliente,
            "Um dia antes do horário.",
            [WC], [], null, JC, null, 0, false, Info,
            [Cliente("⏰ Lembrete: amanhã, {{agendamento.data}} às {{agendamento.hora}}, seu {{veiculo.modelo}} tem horário na {{oficina.nome}}. Responda CONFIRMAR — ou nos avise se precisar remarcar, sem problema nenhum. 😉")]),

        new("appointment.confirmed", "Agendamento confirmado", GrupoEquipe,
            "O cliente confirmou (link público ou resposta CONFIRMAR).",
            [IA], [Recepcao], null, JN, null, 0, false, Info,
            [Sino("Agendamento confirmado", "{{cliente.primeiroNome}} confirmou {{agendamento.data}} às {{agendamento.hora}}.")]),

        new("appointment.rescheduled_or_cancelled", "Agendamento remarcado ou cancelado", GrupoCliente,
            "Mudança de horário.",
            [WC, IA], [Recepcao], null, JC, UmaHora, 0, false, Info,
            [Cliente("{{cliente.primeiroNome}}, seu horário foi {{agendamento.acao}}: 📅 {{agendamento.data}} às {{agendamento.hora}}. Qualquer coisa, fale com a gente. 😊"),
             Sino("Agendamento alterado", "{{cliente.primeiroNome}} ({{veiculo.modelo}}): {{agendamento.acao}} para {{agendamento.data}} às {{agendamento.hora}}.")]),

        new("appointment.no_show", "Não compareceu", GrupoEquipe,
            "O cliente não veio no horário.",
            [IA], [Recepcao], null, JN, null, 0, false, Aviso,
            [Sino("Não compareceu", "{{cliente.primeiroNome}} não veio às {{agendamento.hora}} ({{veiculo.modelo}}). Reagendar?")]),

        new("team.daily_agenda", "Agenda do dia", GrupoEquipe,
            "Às 07:30, agendamentos do dia e carros no pátio.",
            [IA, WG], [Recepcao, Mecanico, Auxiliar], null, JN, UmDia, 0, false, Info,
            [Sino("Agenda de hoje", "{{agendamento.data}}: {{resumo.agendaLista}}. No pátio: {{resumo.patio}}.")]),

        new("payment.received", "Pagamento recebido", GrupoCliente,
            "Pagamento registrado. Sai sempre: nunca é coalescido.",
            [WC, IA], [Financeiro], null, JC, 0, 0, false, Info,
            [Cliente("Pagamento confirmado! ✅ Recebemos {{pagamento.valor}} via {{pagamento.forma}} da OS {{os.numero}}. Obrigado, {{cliente.primeiroNome}}! 🙏 Seu recibo: {{os.link}}"),
             Sino("Pagamento recebido", "OS #{{os.numero}}: {{pagamento.valor}} ({{pagamento.forma}})")]),

        new("payment.pending", "Pagamento combinado para depois", GrupoCliente,
            "Entrega com \"Pagar depois\".",
            [WC, IA], [Financeiro], null, JC, UmDia, 0, false, Info,
            [Cliente("{{cliente.primeiroNome}}, combinado! 🤝 O pagamento da OS {{os.numero}} ({{pagamento.valor}}) fica para {{parcela.vencimento}}. Se quiser adiantar, o PIX é este: {{pagamento.pix}} Obrigado pela confiança!"),
             Sino("Pagamento combinado para depois", "OS #{{os.numero}}: {{pagamento.valor}} de {{cliente.nome}} para {{parcela.vencimento}} (autorizado por {{usuario.nome}}).")]),

        new("receivable.overdue", "Parcela vencida", GrupoCliente,
            "3 e 10 dias após o vencimento (máx. 2 avisos).",
            [IA, WC], [Financeiro, Dono], null, JC, TresDias, 0, false, Aviso,
            [Cliente("Oi {{cliente.primeiroNome}}, tudo bem? 🙂 Ficou um valor em aberto de {{parcela.valor}} da OS {{os.numero}}, vencido em {{parcela.vencimento}}. Dá para resolver pelo PIX aqui: {{pagamento.pix}} Se já pagou, desconsidere — e nos avise! 🙏"),
             Sino("Parcela vencida", "{{cliente.nome}} — {{parcela.valor}} vencida em {{parcela.vencimento}}.")]),

        // ── Contas a pagar (FIN-05) ─────────────────────────────────────────────────────────
        //
        // NENHUM dos três tem canal `WC` nem template de `Audience.Customer`, e os records de
        // domínio não definem `CustomerId`: o cliente não tem nada a ver com o aluguel, o salário
        // e o contador da oficina. Há teste cravando isso.

        new("payable.due_today", "Contas a pagar de hoje", GrupoEquipe,
            "Briefing da manhã: o que vence hoje e o que está em atraso. Uma vez por dia.",
            [IA, WG], [Financeiro, Dono, Gerente], null, JT, UmDia, 0, false, Info,
            [Grupo("💸 *Contas de hoje:* {{contas.qtdHoje}} — {{contas.totalHoje}}{{#contas.qtdVencidas}}\n⚠️ Em atraso: {{contas.qtdVencidas}} — {{contas.totalVencido}}{{/contas.qtdVencidas}}"),
             Sino("Contas a pagar de hoje", "Vencem hoje: {{contas.qtdHoje}} ({{contas.totalHoje}}).{{#contas.qtdVencidas}} Em atraso: {{contas.qtdVencidas}} ({{contas.totalVencido}}).{{/contas.qtdVencidas}}")]),

        new("payable.overdue", "Conta a pagar vencida", GrupoEquipe,
            "Conta vencida e em aberto. Máximo 2 avisos por conta. NÃO vai ao grupo.",
            [IA, WT], [Financeiro, Dono], null, JT, TresDias, 0, false, Aviso,
            [Grupo("⚠️ Conta vencida: {{conta.favorecido}} — {{conta.valor}}, vencimento {{conta.vencimento}}. Conta #{{conta.numero}}."),
             Sino("Conta a pagar vencida", "{{conta.favorecido}} — {{conta.valor}} venceu em {{conta.vencimento}} ({{conta.categoria}}).")]),

        new("payable.created_automatically", "Conta lançada pelo sistema", GrupoEquipe,
            "O sistema criou uma dívida em nome da oficina (pedido recebido, comissão aprovada). Só o sino.",
            [IA], [Financeiro, Gerente], null, JN, null, 0, false, Info,
            [Sino("Conta lançada pelo sistema", "{{conta.favorecido}} — {{conta.valor}} para {{conta.vencimento}}. Origem: {{conta.origem}}. Confira antes de pagar.")]),

        new("stock.below_minimum", "Estoque mínimo", GrupoEquipe,
            "Saldo de uma peça abaixo do mínimo.",
            [IA, WG], [Estoquista, Gerente], null, JN, UmDia, 0, false, Aviso,
            [Sino("Estoque mínimo", "{{peca.nome}} com {{peca.saldo}} un. (mínimo {{peca.minimo}}).")]),

        new("maintenance.due", "Manutenção preventiva por vencer", GrupoCliente,
            "Plano preventivo DueSoon/Overdue. Marketing: exige opt-in e conta no teto semanal.",
            [WC, IA], [Recepcao], null, JC, TrintaDias, 0, true, Info,
            // O link vem num BLOCO condicional: oficina sem link público publicado manda a frase sem
            // ele ("Responda aqui 🗓️") em vez de um link quebrado (ver NotificationDispatcher).
            [Cliente("Oi {{cliente.primeiroNome}}! 🔧 Pelo nosso registro, o {{veiculo.modelo}} ({{veiculo.placa}}) está chegando na hora da {{manutencao.item}} ({{manutencao.previsao}}). Quer agendar? Responda aqui{{#link.agenda}} ou escolha um horário: {{link.agenda}}{{/link.agenda}} 🗓️ Para não receber lembretes: {{link.optout}}"),
             Sino("Lembretes de manutenção do dia", "{{resumo.qtdLembretes}} lembretes enviados hoje.")]),


        // ── Níveis (NIVEIS.md) ────────────────────────────────────────────
        // Quatro eventos, e a assimetria entre eles é a decisão: SUBIR é comemorativo e pode chegar
        // ao cliente; CAIR e PERDER a marca são só internos. Avisar alguém de que foi rebaixado não
        // ajuda ninguém e estraga a relação que o nível existe para cuidar (NIVEIS §1.6 e §2.6).
        //
        // `tier_up` e `vip_granted` nascem como MARKETING: é mensagem de relacionamento, exige
        // opt-in e conta no teto semanal. Quem decide se o cliente recebe não é esta regra — é o
        // benefício "avisar subida" do degrau e o `AnnounceToCustomer` da marca; sem eles o evento
        // sai sem `CustomerId` e só acende o sino da equipe.
        new("customer.tier_up", "Cliente subiu de nível", GrupoCliente,
            "Cálculo diário promoveu o cliente. Marketing: exige opt-in e conta no teto semanal.",
            [WC, IA], [Recepcao, Comercial], null, JC, null, 0, true, Info,
            [Cliente("{{cliente.primeiroNome}}, você subiu para {{nivel.para}}! 🏆 Obrigado por confiar na {{oficina.nome}} — a partir de agora você tem as vantagens desse nível. Para não receber mensagens assim: {{link.optout}}"),
             Sino("Cliente subiu de nível", "{{cliente.nome}} passou de {{nivel.de}} para {{nivel.para}} ({{nivel.motivo}}).")]),

        new("customer.tier_down", "Cliente caiu de nível", GrupoEquipe,
            "Cálculo diário rebaixou o cliente depois da carência. NUNCA vai ao cliente.",
            [IA], [Dono, Gerente], null, JN, null, 0, false, Info,
            [Sino("Cliente caiu de nível", "{{cliente.nome}} passou de {{nivel.de}} para {{nivel.para}} ({{nivel.motivo}}).")]),

        new("customer.vip_granted", "Cliente+ concedido", GrupoCliente,
            "Ganhou a marca Cliente+ (na mão ou pela regra). Ao cliente só se a oficina ligou o aviso.",
            [WC, IA], [Recepcao, Comercial], null, JC, null, 0, true, Info,
            [Cliente("{{cliente.primeiroNome}}, agora você é {{vip.nome}} na {{oficina.nome}}! ⭐ É o nosso jeito de agradecer quem é de casa. Para não receber mensagens assim: {{link.optout}}"),
             Sino("Cliente+ concedido", "{{cliente.nome}} agora é {{vip.nome}} ({{vip.motivo}}).")]),

        new("customer.vip_removed", "Cliente+ removido", GrupoEquipe,
            "Perdeu a marca Cliente+. NUNCA vai ao cliente — perder a marca não é notícia que se dá.",
            [IA], [Dono, Gerente], null, JN, null, 0, false, Info,
            [Sino("Cliente+ removido", "{{cliente.nome}} deixou de ser {{vip.nome}} ({{vip.motivo}}).")]),
        new("warranty.expiring", "Garantia vencendo", GrupoCliente,
            "Garantia vence em até 15 dias. Marketing.",
            [WC, IA], [Comercial], null, JC, null, 0, true, Info,
            [Cliente("{{cliente.primeiroNome}}, um aviso de amigo 🛡️: a garantia de {{garantia.descricao}} do seu {{veiculo.modelo}} vence em {{garantia.fim}}. Quer uma checagem antes, sem compromisso? Para não receber lembretes: {{link.optout}}"),
             Sino("Garantia vencendo", "{{garantia.descricao}} do {{veiculo.modelo}} de {{cliente.primeiroNome}} vence em {{garantia.fim}}. Vale oferecer uma checagem.")]),

        new("warranty.claimed", "Retorno em garantia", GrupoEquipe,
            "OS aberta em garantia de outra OS.",
            [IA], [Gerente, Dono], null, JN, null, 0, false, Aviso,
            [Sino("Retorno em garantia", "OS #{{os.numero}} aberta em garantia da OS #{{resumo.osOriginal}} ({{veiculo.modelo}}).")]),

        new("radar.queue_ready", "Radar pronto", GrupoEquipe,
            "O lote do dia foi gerado.",
            [IA], [Gerente, Dono, Comercial], null, JN, UmDia, 0, false, Info,
            [Sino("Radar pronto", "O Radar preparou {{resumo.qtdSugestoes}} sugestões para hoje.")]),

        new("radar.matched", "Sugestão do Radar enviada", GrupoCliente,
            "Match do Radar: só o cliente recebe (a equipe é avisada por service_order.contact_opened). Marketing.",
            [WC], [], null, JC, null, 0, true, Info,
            [Cliente("{{radar.sugestao}} Para não receber sugestões: {{link.optout}}")]),

        new("radar.no_reply", "Sem resposta do Radar", GrupoEquipe,
            "Passou RadarContactNoReplyHours sem resposta do cliente.",
            [IA], [], null, JN, null, 0, false, Info,
            [Sino("Sem resposta do Radar", "{{cliente.primeiroNome}} ({{veiculo.modelo}}) não respondeu à sugestão da OS #{{os.numero}} há 72 h. Ligar?")]),

        new("radar.rule_review", "Regra do Radar para revisar", GrupoEquipe,
            "3º \"não se aplica\" seguido no mesmo sinal.",
            [IA], [Gerente, Dono], null, JN, TrintaDias, 0, false, Aviso,
            [Sino("Regra do Radar para revisar", "O sinal {{radar.sinal}} foi marcado como não se aplica 3 vezes seguidas. Revise o intervalo em Configurações › Manutenção.")]),

        new("inbound.customer_replied", "Cliente respondeu", GrupoEquipe,
            "O webhook casou a resposta do WhatsApp com uma OS.",
            [IA], [Recepcao], null, JN, UmaHora, 0, false, Info,
            [Sino("Cliente respondeu", "{{cliente.primeiroNome}} respondeu no WhatsApp sobre a OS #{{os.numero}}.")]),

        new("post_delivery.follow_up", "Acompanhamento pós-entrega", GrupoCliente,
            "FollowUpDelayDays após a entrega: \"tudo certo?\".",
            [WC], [], null, JC, null, 0, false, Info,
            [Cliente("{{cliente.primeiroNome}}, tudo certo com o {{veiculo.modelo}} depois do serviço? 🙂 Se aparecer qualquer coisa, é só responder aqui que a gente resolve.")]),

        new("survey.sent", "Pesquisa de satisfação enviada", GrupoCliente,
            "SurveyDelayHours após a entrega.",
            [WC], [], null, JC, null, 0, false, Info,
            [Cliente("{{cliente.primeiroNome}}, de 0 a 10, quanto você recomendaria a {{oficina.nome}}? ⭐ Leva 10 segundinhos e ajuda muito: {{pesquisa.link}}")]),

        new("survey.answered", "Avaliação recebida", GrupoEquipe,
            "O cliente respondeu a pesquisa.",
            [IA], [Gerente, Dono], null, JN, null, 0, false, Info,
            [Sino("Avaliação recebida", "Nota {{pesquisa.nota}} de {{cliente.primeiroNome}} ({{veiculo.modelo}}): {{pesquisa.comentario}}")]),

        new("survey.low_score", "Avaliação baixa", GrupoEquipe,
            "Nota ≤ 6: retornar no mesmo dia.",
            [IA, WT], [Gerente, Dono], null, JT, null, 0, false, Critico,
            [Sino("Avaliação baixa", "Nota {{pesquisa.nota}} de {{cliente.nome}} na OS #{{os.numero}}: \"{{pesquisa.comentario}}\". Retornar hoje.")]),

        new("customer.birthday", "Aniversário do cliente", GrupoCliente,
            "Às 10:00 do aniversário. Marketing e DESLIGADO por padrão.",
            [WC], [], null, JC, UmAno, 0, true, Info,
            [Cliente("Feliz aniversário, {{cliente.primeiroNome}}! 🎉🎂 A equipe da {{oficina.nome}} deseja um dia ótimo — e estrada livre! 🚗 Para não receber mensagens: {{link.optout}}")],
            LigadoPorPadrao: false),

        new("customer.opted_out", "Cliente pediu para não receber mensagens", GrupoEquipe,
            "Opt-out pelo link público ou pela palavra SAIR no WhatsApp.",
            [IA], [Recepcao], null, JN, UmaHora, 0, false, Info,
            [Sino("Cliente pediu para não receber mensagens", "{{cliente.nome}} desativou {{resumo.tipoOptOut}}.")]),

        new("team.invited", "Convite para a equipe", GrupoEquipe,
            "Link de convite para criar a senha (7 dias).",
            [EM, WT], [], null, JN, 0, 0, false, Info,
            [Grupo("{{usuario.nome}}, você foi convidado para a equipe da {{oficina.nome}} no Maré Auto como {{papel}}. Crie sua senha: {{convite.link}} (válido por 7 dias)."),
             Email("Convite para a equipe da {{oficina.nome}}",
                "{{usuario.nome}}, você foi convidado para a equipe da {{oficina.nome}} no Maré Auto como {{papel}}. Crie sua senha: {{convite.link}} (válido por 7 dias).")]),

        new("team.password_reset", "Recuperação de senha", GrupoEquipe,
            "Link de redefinição de senha (1 hora).",
            [EM, WT], [], null, JN, 0, 0, false, Info,
            [Grupo("Para redefinir sua senha no Maré Auto use este link (válido por 1 hora): {{senha.link}}. Se não foi você, ignore."),
             Email("Redefinir sua senha no Maré Auto",
                "Para redefinir sua senha no Maré Auto use este link (válido por 1 hora): {{senha.link}}. Se não foi você, ignore.")]),

        new("integration.session_down", "WhatsApp desconectado", GrupoIntegracoes,
            "Sessão da uazapi fora do ar há mais de 30 min.",
            [IA, EM], [Dono, Gerente], null, JN, 360, 0, false, Critico,
            [Sino("WhatsApp desconectado", "A sessão do WhatsApp está em '{{integracao.erro}}' há mais de 30 min. {{fila.pendentes}} mensagens aguardando. Reconecte pelo QR Code em Integrações."),
             Email("WhatsApp desconectado na {{oficina.nome}}", "A sessão do WhatsApp está em '{{integracao.erro}}' há mais de 30 min. {{fila.pendentes}} mensagens aguardando. Reconecte pelo QR Code em Integrações.")]),

        new("integration.ai_unavailable", "IA indisponível", GrupoIntegracoes,
            "KyLLM sem crédito ou com chave inválida; o sistema segue por regras.",
            [IA, EM], [Dono, Gerente], null, JN, 360, 0, false, Critico,
            [Sino("IA indisponível", "{{integracao.nome}}: {{integracao.erro}}. O sistema segue funcionando sem IA (Radar por regras). Verifique créditos ou chave em Integrações."),
             Email("IA indisponível na {{oficina.nome}}", "{{integracao.nome}}: {{integracao.erro}}. O sistema segue funcionando sem IA (Radar por regras). Verifique créditos ou chave em Integrações.")]),

        new("integration.send_failed", "Mensagens não enviadas", GrupoIntegracoes,
            "Linhas da fila que falharam após 3 tentativas (agregado em 30 min).",
            [IA], [Recepcao, Gerente], null, JN, 30, 0, false, Aviso,
            [Sino("Mensagens não enviadas", "{{fila.falhas}} mensagem(ns) falharam após 3 tentativas. Ex.: {{cliente.primeiroNome}}: {{integracao.erro}}. Veja em Mensagens › Fila.")]),

        new("summary.daily_owner", "Resumo do dia", GrupoResumos,
            "No DailySummaryHour, para dono e gerente.",
            [WT, WG, IA], [Dono, Gerente], null, JN, UmDia, 0, false, Info,
            [Grupo("📊 {{oficina.nome}} — {{resumo.data}}\nRecebido: {{resumo.recebido}} (a receber {{resumo.aReceber}})\nOS: {{resumo.abertas}} abertas · {{resumo.entregues}} entregues\nOrçamentos: {{resumo.orcEnviados}} enviados · {{resumo.orcAprovados}} aprovados ({{resumo.taxa}})\nPátio: {{resumo.patio}} carros ({{resumo.patioParado}} há +3 dias)\nAmanhã: {{resumo.agendaAmanha}} agendamentos\nRadar: {{resumo.matches}} matches · Avaliações: {{resumo.avaliacoes}}"),
             Sino("Resumo do dia", "Recebido {{resumo.recebido}} · {{resumo.entregues}} entregues · {{resumo.abertas}} OS abertas · pátio {{resumo.patio}}.")]),

        new("summary.weekly", "Resumo da semana", GrupoResumos,
            "Segunda, 08:00, para dono, gerente e comercial.",
            [WT, WG, IA], [Dono, Gerente, Comercial], null, JN, UmaSemana, 0, false, Info,
            [Grupo("📈 Semana {{resumo.periodo}} — {{oficina.nome}}\nFaturamento {{resumo.faturamento}} ({{resumo.variacao}} vs anterior) · Ticket {{resumo.ticket}}\nOS por mecânico: {{resumo.porMecanico}}\nTop serviços: {{resumo.topServicos}}\nOrçamentos a recuperar: {{resumo.recusados}} · Clientes sem retorno 6m+: {{resumo.inativos}}\nRadar: {{resumo.radarConversao}} de conversão"),
             Sino("Resumo da semana", "Faturamento {{resumo.faturamento}} ({{resumo.variacao}}) · ticket {{resumo.ticket}}.")]),
    ];

    private static readonly Dictionary<string, EventoPadrao> PorChave =
        Eventos.ToDictionary(e => e.Key, StringComparer.Ordinal);

    public static EventoPadrao? Buscar(string? eventKey) =>
        eventKey is not null && PorChave.TryGetValue(eventKey, out var e) ? e : null;

    public static bool Existe(string? eventKey) => eventKey is not null && PorChave.ContainsKey(eventKey);

    public static IReadOnlyList<string> Chaves => Eventos.Select(e => e.Key).ToList();

    /// <summary>Monta a entidade da regra a partir do padrão (usado pelo seed e pelo "Restaurar padrão").</summary>
    public static NotificationRule NovaRegra(Guid tenantId, EventoPadrao e)
    {
        var regra = new NotificationRule
        {
            TenantId = tenantId,
            EventKey = e.Key,
            Enabled = e.LigadoPorPadrao,
            WindowKind = e.Janela,
            GroupJid = null,
            DedupeWindowMinutes = e.DedupeMinutos,
            CoalesceMinutes = e.CoalesceMinutos,
            IsMarketing = e.Marketing,
            Severity = e.Severidade,
            IsSystemDefault = true,
        };
        regra.DefinirCanais(e.Canais);
        regra.DefinirPapeis(e.Papeis);
        regra.DefinirPapeisFallback(e.PapeisFallback);
        return regra;
    }

    public static MessageTemplate NovoTemplate(Guid tenantId, string eventKey, TemplatePadrao t) => new()
    {
        TenantId = tenantId,
        EventKey = eventKey,
        Channel = t.Canal,
        Audience = t.Audiencia,
        Subject = t.Assunto,
        Body = t.Corpo,
        IsSystemDefault = true,
    };

    /// <summary>Quantos templates o catálogo tem (conferido por teste).</summary>
    public static int TotalDeTemplates => Eventos.Sum(e => e.Templates.Length);
}
