namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR da trilha de auditoria (módulo <c>auditoria</c>, PLANO §3.20) — espelhados em
/// <c>src/lib/labels/auditoria.ts</c>.
///
/// O <c>ActivityLog</c> é escrito por TODOS os módulos, e a maioria deles ainda não existe: por isso
/// cada tradução aqui é "dicionário + fallback legível", nunca um <c>switch</c> fechado. A ordem de
/// resolução é sempre a mesma:
/// <list type="number">
/// <item>chave inteira no dicionário (<c>usuario.login</c> → "entrou");</item>
/// <item>sufixo depois do último ponto num dicionário de verbos (<c>quote.sent</c> → "enviou");</item>
/// <item>humanização (<c>os.prazo_alterado</c> → "prazo alterado").</item>
/// </list>
/// Assim um módulo novo que grave <c>service_order.created</c> já aparece traduzido na tela sem
/// ninguém editar este arquivo, e o que escapar do dicionário aparece legível em vez de cru.
/// </summary>
public static partial class Rotulos
{
    // ───────────────────────── Tipo de entidade ─────────────────────────

    /// <summary>
    /// Nome da entidade na interface. Aceita <c>PascalCase</c> (como o <c>IActivityLogger</c> grava hoje:
    /// <c>"ServiceOrder"</c>) e <c>snake_case</c> (<c>"service_order"</c>), porque os dois formatos
    /// aparecem em documentação e em chaves de evento.
    /// </summary>
    public static string Entidade(string? entityType)
    {
        if (string.IsNullOrWhiteSpace(entityType)) return "—";
        var chave = NormalizarChave(entityType);
        return Entidades.TryGetValue(chave, out var rotulo) ? rotulo : Humanizar(entityType, primeiraMaiuscula: true);
    }

    /// <summary>Chave canônica de um tipo de entidade: só letras e dígitos minúsculos (<c>service_order</c> = <c>ServiceOrder</c>).</summary>
    public static string NormalizarChave(string valor)
    {
        var sb = new System.Text.StringBuilder(valor.Length);
        foreach (var c in valor)
            if (char.IsLetterOrDigit(c)) sb.Append(char.ToLowerInvariant(c));
        return sb.ToString();
    }

    private static readonly Dictionary<string, string> Entidades = new(StringComparer.Ordinal)
    {
        // Fundação
        ["tenant"] = "Oficina",
        ["tenantsettings"] = "Parâmetros da oficina",
        ["branch"] = "Filial",
        ["appuser"] = "Usuário",
        ["refreshtoken"] = "Sessão",
        ["activitylog"] = "Registro de auditoria",
        ["numbersequence"] = "Numeração",
        ["arquivo"] = "Arquivo",
        ["attachment"] = "Anexo",
        // Clientes e veículos
        ["customer"] = "Cliente",
        ["customercontact"] = "Contato do cliente",
        ["customerconsent"] = "Consentimento",
        ["vehicle"] = "Veículo",
        ["vehiclemileagelog"] = "Quilometragem",
        ["vehiclemodelimage"] = "Imagem de modelo",
        ["vehiclelookupcache"] = "Consulta de placa",
        // Catálogo
        ["servicecatalogitem"] = "Serviço",
        ["part"] = "Peça",
        ["kit"] = "Kit",
        ["kititem"] = "Item do kit",
        ["supplier"] = "Fornecedor",
        // Ordem de serviço
        ["serviceorder"] = "Ordem de serviço",
        ["serviceorderstatushistory"] = "Mudança de status",
        ["serviceordernote"] = "Observação da OS",
        ["checkininspection"] = "Check-in",
        ["vehicledamage"] = "Avaria",
        ["acceptancerecord"] = "Aceite",
        ["contactattempt"] = "Tentativa de contato",
        // Orçamento e execução
        ["quote"] = "Orçamento",
        ["quoteitem"] = "Item do orçamento",
        ["worklog"] = "Apontamento",
        ["partrequest"] = "Pedido de peça",
        ["checklisttemplate"] = "Modelo de checklist",
        ["checklistitem"] = "Item de checklist",
        ["checklistresult"] = "Checklist",
        // Agenda
        ["bay"] = "Baia",
        ["workinghours"] = "Horário de funcionamento",
        ["scheduleblock"] = "Bloqueio de agenda",
        ["appointment"] = "Agendamento",
        // Manutenção, garantia, lembretes, radar
        ["maintenancetype"] = "Tipo de manutenção",
        ["maintenanceplan"] = "Plano preventivo",
        ["maintenancerecord"] = "Manutenção realizada",
        ["maintenanceschedule"] = "Intervalo por modelo",
        ["servicewarranty"] = "Garantia",
        ["reminder"] = "Lembrete",
        ["radarsuggestion"] = "Sugestão do Radar",
        // Mensagens e integrações
        ["notificationrule"] = "Regra de notificação",
        ["messagetemplate"] = "Modelo de mensagem",
        ["notification"] = "Notificação",
        ["outboxmessage"] = "Mensagem enviada",
        ["inboundmessage"] = "Mensagem recebida",
        ["usernotificationpreference"] = "Preferência de notificação",
        ["integrationsetting"] = "Integração",
        ["aicalllog"] = "Chamada de IA",
        // Estoque, financeiro, pesquisa, relatórios
        ["stockmovement"] = "Movimento de estoque",
        ["purchaseorder"] = "Pedido de compra",
        ["purchaseorderitem"] = "Item do pedido de compra",
        ["payment"] = "Pagamento",
        ["receivable"] = "Conta a receber",
        ["commission"] = "Comissão",
        ["satisfactionsurvey"] = "Pesquisa de satisfação",
        ["scheduledreportrun"] = "Relatório agendado",
    };

    /// <summary>Tipos de entidade conhecidos, com rótulo, para montar o filtro da tela.</summary>
    public static IReadOnlyDictionary<string, string> EntidadesConhecidas => Entidades;

    // ───────────────────────── Ação ─────────────────────────

    /// <summary>
    /// Ação em terceira pessoa, para ler junto com o ator: "Ana <b>alterou</b> Ordem de serviço #1234".
    /// </summary>
    public static string Acao(string? action)
    {
        if (string.IsNullOrWhiteSpace(action)) return "—";
        var chave = action.Trim();

        if (AcoesCompletas.TryGetValue(chave, out var exata)) return exata;

        var ponto = chave.LastIndexOf('.');
        var sufixo = ponto >= 0 && ponto < chave.Length - 1 ? chave[(ponto + 1)..] : chave;

        return Verbos.TryGetValue(NormalizarChave(sufixo), out var verbo) ? verbo : Humanizar(sufixo, primeiraMaiuscula: false);
    }

    /// <summary>Chaves já gravadas pela fundação (não seguem o padrão verbo em inglês).</summary>
    private static readonly Dictionary<string, string> AcoesCompletas = new(StringComparer.OrdinalIgnoreCase)
    {
        ["usuario.login"] = "entrou",
        ["usuario.logout"] = "saiu",
        ["usuario.senha_alterada"] = "alterou a senha",
        ["usuario.senha_redefinida"] = "redefiniu a senha",
        ["usuario.recuperacao_solicitada"] = "pediu recuperação de senha",
        ["usuario.convite_aceito"] = "aceitou o convite",
        ["tenant.provisionado"] = "cadastrou a oficina",
        ["arquivo.enviado"] = "enviou um arquivo",
    };

    /// <summary>
    /// Verbo pelo sufixo da chave (<c>entidade.acao</c>). Vale em inglês (padrão das chaves de evento,
    /// PLANO §6.1) e em português, porque os dois aparecem no código hoje.
    /// </summary>
    private static readonly Dictionary<string, string> Verbos = new(StringComparer.Ordinal)
    {
        ["created"] = "criou", ["criado"] = "criou", ["criada"] = "criou", ["criou"] = "criou",
        ["updated"] = "alterou", ["alterado"] = "alterou", ["alterada"] = "alterou", ["atualizado"] = "alterou", ["alterou"] = "alterou",
        ["deleted"] = "excluiu", ["removed"] = "excluiu", ["excluido"] = "excluiu", ["removido"] = "excluiu", ["excluiu"] = "excluiu",
        ["sent"] = "enviou", ["enviado"] = "enviou", ["enviada"] = "enviou",
        ["approved"] = "aprovou", ["aprovado"] = "aprovou",
        ["rejected"] = "recusou", ["recusado"] = "recusou",
        ["cancelled"] = "cancelou", ["canceled"] = "cancelou", ["cancelado"] = "cancelou",
        ["delivered"] = "entregou", ["entregue"] = "entregou",
        ["ready"] = "marcou como pronto", ["pronto"] = "marcou como pronto",
        ["reopened"] = "reabriu", ["reaberto"] = "reabriu",
        ["assigned"] = "atribuiu", ["atribuido"] = "atribuiu",
        ["started"] = "iniciou", ["iniciado"] = "iniciou",
        ["paused"] = "pausou", ["pausado"] = "pausou",
        ["resumed"] = "retomou", ["retomado"] = "retomou",
        ["finished"] = "concluiu", ["completed"] = "concluiu", ["concluido"] = "concluiu",
        ["checkedin"] = "deu entrada", ["checkin"] = "deu entrada",
        ["exported"] = "exportou", ["exportado"] = "exportou",
        ["imported"] = "importou", ["importado"] = "importou",
        ["anonymized"] = "anonimizou", ["anonimizado"] = "anonimizou",
        ["restored"] = "restaurou", ["restaurado"] = "restaurou",
        ["expired"] = "expirou", ["expirado"] = "expirou",
        ["claimed"] = "acionou", ["acionado"] = "acionou",
        ["voided"] = "anulou", ["anulado"] = "anulou",
        ["paid"] = "registrou pagamento", ["pago"] = "registrou pagamento",
        ["signed"] = "assinou", ["assinado"] = "assinou",
        ["viewed"] = "visualizou", ["visualizado"] = "visualizou",
        ["enabled"] = "ligou", ["ligado"] = "ligou",
        ["disabled"] = "desligou", ["desligado"] = "desligou",
        ["invited"] = "convidou", ["convidado"] = "convidou",
        ["login"] = "entrou", ["logout"] = "saiu",
        ["matched"] = "abriu contato", ["skipped"] = "pulou", ["snoozed"] = "adiou",
        ["provisionado"] = "cadastrou", ["provisioned"] = "cadastrou",
    };

    /// <summary>Verbos conhecidos (sufixos), para o filtro de ação da tela oferecer as opções úteis.</summary>
    public static IReadOnlyDictionary<string, string> VerbosConhecidos => Verbos;

    // ───────────────────────── Campo do diff ─────────────────────────

    /// <summary>
    /// Rótulo de um campo do <c>changesJson</c> ("valorTotal" → "Valor total"; "status" → "Status").
    /// Fallback humanizado: o diff precisa ser legível mesmo para campo que ninguém mapeou.
    /// </summary>
    public static string CampoAuditoria(string? campo)
    {
        if (string.IsNullOrWhiteSpace(campo)) return "—";
        return Campos.TryGetValue(NormalizarChave(campo), out var rotulo) ? rotulo : Humanizar(campo, primeiraMaiuscula: true);
    }

    private static readonly Dictionary<string, string> Campos = new(StringComparer.Ordinal)
    {
        ["id"] = "Identificador",
        ["nome"] = "Nome", ["name"] = "Nome",
        ["nomefantasia"] = "Nome fantasia", ["tradename"] = "Nome fantasia",
        ["email"] = "E-mail",
        ["telefone"] = "Telefone", ["phone"] = "Telefone", ["whatsapp"] = "WhatsApp",
        ["papel"] = "Papel", ["role"] = "Papel",
        ["status"] = "Status",
        ["statusanterior"] = "Status anterior", ["fromstatus"] = "Status anterior",
        ["statusnovo"] = "Status novo", ["tostatus"] = "Status novo",
        ["ativo"] = "Ativo", ["isactive"] = "Ativo", ["active"] = "Ativo",
        ["observacao"] = "Observação", ["notes"] = "Observações", ["note"] = "Observação",
        ["motivo"] = "Motivo", ["reason"] = "Motivo", ["justificativa"] = "Justificativa",
        ["placa"] = "Placa", ["plate"] = "Placa",
        ["marca"] = "Marca", ["brand"] = "Marca",
        ["modelo"] = "Modelo", ["model"] = "Modelo", ["modelfamily"] = "Família do modelo",
        ["ano"] = "Ano", ["year"] = "Ano", ["anomodelo"] = "Ano/modelo", ["modelyear"] = "Ano/modelo",
        ["cor"] = "Cor", ["color"] = "Cor",
        ["km"] = "Quilometragem", ["kmatual"] = "Quilometragem", ["mileage"] = "Quilometragem", ["currentmileage"] = "Quilometragem",
        ["total"] = "Total", ["valortotal"] = "Valor total", ["subtotal"] = "Subtotal",
        ["valor"] = "Valor", ["amount"] = "Valor", ["price"] = "Preço", ["preco"] = "Preço",
        ["unitprice"] = "Preço unitário", ["precounitario"] = "Preço unitário",
        ["custo"] = "Custo", ["cost"] = "Custo",
        ["desconto"] = "Desconto", ["discount"] = "Desconto",
        ["quantidade"] = "Quantidade", ["quantity"] = "Quantidade", ["qtd"] = "Quantidade",
        ["prazo"] = "Prazo", ["promisedat"] = "Prazo prometido",
        ["data"] = "Data", ["date"] = "Data", ["at"] = "Data/hora",
        ["inicio"] = "Início", ["startedat"] = "Início", ["fim"] = "Fim", ["endedat"] = "Fim",
        ["mecanico"] = "Mecânico", ["mechanic"] = "Mecânico", ["responsavel"] = "Responsável",
        ["cliente"] = "Cliente", ["customer"] = "Cliente", ["customerid"] = "Cliente",
        ["veiculo"] = "Veículo", ["vehicle"] = "Veículo", ["vehicleid"] = "Veículo",
        ["numero"] = "Número", ["number"] = "Número",
        ["urgencia"] = "Urgência", ["urgency"] = "Urgência",
        ["prioridade"] = "Prioridade", ["priority"] = "Prioridade",
        ["canal"] = "Canal", ["channel"] = "Canal",
        ["ip"] = "IP",
        ["slug"] = "Identificador na URL",
        ["owneremail"] = "E-mail do dono",
        ["key"] = "Chave", ["chave"] = "Chave",
        ["contenttype"] = "Tipo do arquivo", ["sizebytes"] = "Tamanho", ["nomeoriginal"] = "Nome do arquivo",
        ["escopo"] = "Escopo", ["scope"] = "Escopo",
        ["garantiadias"] = "Garantia (dias)", ["warrantydays"] = "Garantia (dias)",
        ["garantiakm"] = "Garantia (km)", ["warrantykm"] = "Garantia (km)",
        ["consentimento"] = "Consentimento", ["consent"] = "Consentimento",
        ["template"] = "Modelo de mensagem", ["provider"] = "Provedor", ["provedor"] = "Provedor",
    };

    // ───────────────────────── Humanização ─────────────────────────

    /// <summary>
    /// Último recurso: <c>"prazo_alterado"</c> → "prazo alterado"; <c>"valorTotal"</c> → "valor total".
    /// Separa <c>snake_case</c>, <c>kebab-case</c>, pontos e <c>camelCase</c>; nunca devolve vazio.
    /// </summary>
    public static string Humanizar(string valor, bool primeiraMaiuscula)
    {
        var sb = new System.Text.StringBuilder(valor.Length + 8);
        for (var i = 0; i < valor.Length; i++)
        {
            var c = valor[i];
            if (c is '_' or '-' or '.' or ' ')
            {
                if (sb.Length > 0 && sb[^1] != ' ') sb.Append(' ');
                continue;
            }
            // Fronteira de camelCase ("valorTotal") e de sigla seguida de palavra ("CNPJCliente").
            if (char.IsUpper(c) && sb.Length > 0 && sb[^1] != ' ' &&
                (char.IsLower(valor[i - 1]) || char.IsDigit(valor[i - 1]) || (i + 1 < valor.Length && char.IsLower(valor[i + 1]))))
                sb.Append(' ');
            sb.Append(char.ToLowerInvariant(c));
        }

        var texto = sb.ToString().Trim();
        if (texto.Length == 0) return valor;
        return primeiraMaiuscula ? char.ToUpperInvariant(texto[0]) + texto[1..] : texto;
    }
}
