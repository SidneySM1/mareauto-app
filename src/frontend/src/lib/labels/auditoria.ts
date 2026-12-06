// Rótulos pt-BR da auditoria — espelho de `MareAuto.API.Common.Rotulos.Auditoria.cs` (CONTEXTO §6).
//
// O ActivityLog é escrito por TODOS os módulos, e a maioria ainda não existe: por isso cada tradução é
// "dicionário + fallback legível", nunca um mapa fechado. O backend já manda `entidadeRotulo`,
// `acaoRotulo` e o `rotulo` de cada campo do diff; estas funções servem para (a) montar as opções dos
// filtros no cliente e (b) garantir texto em português se algum rótulo vier vazio.
import type { AuditoriaTipoValor } from "@/lib/api/auditoria";

/** Tipos de entidade conhecidos (chave normalizada: só letras e dígitos minúsculos). */
export const AUDITORIA_ENTIDADE_LABELS: Record<string, string> = {
    // Fundação
    tenant: "Oficina",
    tenantsettings: "Parâmetros da oficina",
    branch: "Filial",
    appuser: "Usuário",
    refreshtoken: "Sessão",
    activitylog: "Registro de auditoria",
    numbersequence: "Numeração",
    arquivo: "Arquivo",
    attachment: "Anexo",
    // Clientes e veículos
    customer: "Cliente",
    customercontact: "Contato do cliente",
    customerconsent: "Consentimento",
    vehicle: "Veículo",
    vehiclemileagelog: "Quilometragem",
    vehiclemodelimage: "Imagem de modelo",
    vehiclelookupcache: "Consulta de placa",
    // Catálogo
    servicecatalogitem: "Serviço",
    part: "Peça",
    kit: "Kit",
    kititem: "Item do kit",
    supplier: "Fornecedor",
    // Ordem de serviço
    serviceorder: "Ordem de serviço",
    serviceorderstatushistory: "Mudança de status",
    serviceordernote: "Observação da OS",
    checkininspection: "Check-in",
    vehicledamage: "Avaria",
    acceptancerecord: "Aceite",
    contactattempt: "Tentativa de contato",
    // Orçamento e execução
    quote: "Orçamento",
    quoteitem: "Item do orçamento",
    worklog: "Apontamento",
    partrequest: "Pedido de peça",
    checklisttemplate: "Modelo de checklist",
    checklistitem: "Item de checklist",
    checklistresult: "Checklist",
    // Agenda
    bay: "Baia",
    workinghours: "Horário de funcionamento",
    scheduleblock: "Bloqueio de agenda",
    appointment: "Agendamento",
    // Manutenção, garantia, lembretes, radar
    maintenancetype: "Tipo de manutenção",
    maintenanceplan: "Plano preventivo",
    maintenancerecord: "Manutenção realizada",
    maintenanceschedule: "Intervalo por modelo",
    servicewarranty: "Garantia",
    reminder: "Lembrete",
    radarsuggestion: "Sugestão do Radar",
    // Mensagens e integrações
    notificationrule: "Regra de notificação",
    messagetemplate: "Modelo de mensagem",
    notification: "Notificação",
    outboxmessage: "Mensagem enviada",
    inboundmessage: "Mensagem recebida",
    usernotificationpreference: "Preferência de notificação",
    integrationsetting: "Integração",
    aicalllog: "Chamada de IA",
    // Estoque, financeiro, pesquisa, relatórios
    stockmovement: "Movimento de estoque",
    purchaseorder: "Pedido de compra",
    purchaseorderitem: "Item do pedido de compra",
    payment: "Pagamento",
    receivable: "Conta a receber",
    commission: "Comissão",
    satisfactionsurvey: "Pesquisa de satisfação",
    scheduledreportrun: "Relatório agendado",
};

/** Chaves de ação que não seguem o padrão verbo em inglês (as que a fundação já grava). */
export const AUDITORIA_ACAO_LABELS: Record<string, string> = {
    "usuario.login": "entrou",
    "usuario.logout": "saiu",
    "usuario.senha_alterada": "alterou a senha",
    "usuario.senha_redefinida": "redefiniu a senha",
    "usuario.recuperacao_solicitada": "pediu recuperação de senha",
    "usuario.convite_aceito": "aceitou o convite",
    "tenant.provisionado": "cadastrou a oficina",
    "arquivo.enviado": "enviou um arquivo",
};

/** Verbo pelo sufixo de `entidade.acao`, em inglês (padrão das chaves de evento) e em português. */
export const AUDITORIA_VERBO_LABELS: Record<string, string> = {
    created: "criou",
    criado: "criou",
    criada: "criou",
    criou: "criou",
    updated: "alterou",
    alterado: "alterou",
    alterada: "alterou",
    atualizado: "alterou",
    alterou: "alterou",
    deleted: "excluiu",
    removed: "excluiu",
    excluido: "excluiu",
    removido: "excluiu",
    excluiu: "excluiu",
    sent: "enviou",
    enviado: "enviou",
    enviada: "enviou",
    approved: "aprovou",
    aprovado: "aprovou",
    rejected: "recusou",
    recusado: "recusou",
    cancelled: "cancelou",
    canceled: "cancelou",
    cancelado: "cancelou",
    delivered: "entregou",
    entregue: "entregou",
    ready: "marcou como pronto",
    pronto: "marcou como pronto",
    reopened: "reabriu",
    reaberto: "reabriu",
    assigned: "atribuiu",
    atribuido: "atribuiu",
    started: "iniciou",
    iniciado: "iniciou",
    paused: "pausou",
    pausado: "pausou",
    resumed: "retomou",
    retomado: "retomou",
    finished: "concluiu",
    completed: "concluiu",
    concluido: "concluiu",
    checkedin: "deu entrada",
    checkin: "deu entrada",
    exported: "exportou",
    exportado: "exportou",
    imported: "importou",
    importado: "importou",
    anonymized: "anonimizou",
    anonimizado: "anonimizou",
    restored: "restaurou",
    restaurado: "restaurou",
    expired: "expirou",
    expirado: "expirou",
    claimed: "acionou",
    acionado: "acionou",
    voided: "anulou",
    anulado: "anulou",
    paid: "registrou pagamento",
    pago: "registrou pagamento",
    signed: "assinou",
    assinado: "assinou",
    viewed: "visualizou",
    visualizado: "visualizou",
    enabled: "ligou",
    ligado: "ligou",
    disabled: "desligou",
    desligado: "desligou",
    invited: "convidou",
    convidado: "convidou",
    login: "entrou",
    logout: "saiu",
    matched: "abriu contato",
    skipped: "pulou",
    snoozed: "adiou",
    provisionado: "cadastrou",
    provisioned: "cadastrou",
};

/** Campos do `changesJson` com rótulo próprio (chave normalizada). */
export const AUDITORIA_CAMPO_LABELS: Record<string, string> = {
    id: "Identificador",
    nome: "Nome",
    name: "Nome",
    email: "E-mail",
    telefone: "Telefone",
    phone: "Telefone",
    papel: "Papel",
    role: "Papel",
    status: "Status",
    ativo: "Ativo",
    isactive: "Ativo",
    observacao: "Observação",
    notes: "Observações",
    motivo: "Motivo",
    reason: "Motivo",
    placa: "Placa",
    plate: "Placa",
    marca: "Marca",
    modelo: "Modelo",
    ano: "Ano",
    cor: "Cor",
    km: "Quilometragem",
    kmatual: "Quilometragem",
    mileage: "Quilometragem",
    total: "Total",
    valortotal: "Valor total",
    subtotal: "Subtotal",
    valor: "Valor",
    preco: "Preço",
    price: "Preço",
    custo: "Custo",
    desconto: "Desconto",
    quantidade: "Quantidade",
    prazo: "Prazo",
    promisedat: "Prazo prometido",
    data: "Data",
    at: "Data/hora",
    mecanico: "Mecânico",
    cliente: "Cliente",
    veiculo: "Veículo",
    numero: "Número",
    urgencia: "Urgência",
    prioridade: "Prioridade",
    canal: "Canal",
    ip: "IP",
    slug: "Identificador na URL",
};

/** Chave canônica: só letras e dígitos minúsculos (`service_order` = `ServiceOrder`). */
export function normalizarChave(valor: string): string {
    return valor.replace(/[^\p{L}\p{N}]/gu, "").toLowerCase();
}

/**
 * Último recurso para qualquer chave sem tradução: "prazo_alterado" → "prazo alterado",
 * "valorTotal" → "valor total". Nunca devolve vazio.
 */
export function humanizar(valor: string, primeiraMaiuscula: boolean): string {
    const texto = valor
        .replace(/[_\-.]+/g, " ")
        .replace(/([\p{Ll}\p{N}])(\p{Lu})/gu, "$1 $2")
        .replace(/(\p{Lu}+)(\p{Lu}\p{Ll})/gu, "$1 $2")
        .replace(/\s+/g, " ")
        .trim()
        .toLowerCase();
    if (!texto) return valor;
    return primeiraMaiuscula ? texto[0].toUpperCase() + texto.slice(1) : texto;
}

/** Nome da entidade na interface. Aceita `ServiceOrder` e `service_order`. */
export function auditoriaEntidadeLabel(entidade: string | null | undefined): string {
    if (!entidade?.trim()) return "—";
    return AUDITORIA_ENTIDADE_LABELS[normalizarChave(entidade)] ?? humanizar(entidade, true);
}

/** Ação em terceira pessoa, para ler junto com o ator: "Ana alterou Ordem de serviço". */
export function auditoriaAcaoLabel(acao: string | null | undefined): string {
    const chave = acao?.trim();
    if (!chave) return "—";
    if (AUDITORIA_ACAO_LABELS[chave.toLowerCase()]) return AUDITORIA_ACAO_LABELS[chave.toLowerCase()];
    const sufixo = chave.includes(".") ? chave.slice(chave.lastIndexOf(".") + 1) : chave;
    return AUDITORIA_VERBO_LABELS[normalizarChave(sufixo)] ?? humanizar(sufixo, false);
}

/** Rótulo de um campo do diff ("valorTotal" → "Valor total"). */
export function auditoriaCampoLabel(campo: string | null | undefined): string {
    if (!campo?.trim()) return "—";
    return AUDITORIA_CAMPO_LABELS[normalizarChave(campo)] ?? humanizar(campo, true);
}

/** Opções do filtro de ação: os verbos distintos, em ordem alfabética. */
export const AUDITORIA_VERBOS_DISTINTOS: { id: string; label: string }[] = Object.entries(AUDITORIA_VERBO_LABELS)
    .filter(([id]) => /^[a-z]+$/.test(id))
    .reduce<{ id: string; label: string }[]>((lista, [id, label]) => {
        if (!lista.some((item) => item.label === label)) lista.push({ id, label });
        return lista;
    }, [])
    .sort((a, b) => a.label.localeCompare(b.label, "pt-BR"));

// ── Formatação de valores do diff ──────────────────────────────────────────

const MOEDA = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });
const NUMERO = new Intl.NumberFormat("pt-BR", { maximumFractionDigits: 2 });

/** "vazio" em itálico na tela: o valor ausente é informação, não um buraco. */
export const AUDITORIA_VALOR_VAZIO = "vazio";

/**
 * Valor de um campo do diff em pt-BR, pelo `tipo` que o backend inferiu. `timezone` é o da oficina
 * (`tenant.timezone` do /me): auditoria se confere no horário de quem trabalha, não em UTC.
 */
export function auditoriaValorFormatado(valor: string | null, tipo: AuditoriaTipoValor, timezone?: string): string {
    if (valor === null || valor === "") return AUDITORIA_VALOR_VAZIO;

    switch (tipo) {
        case "booleano":
            return valor === "true" ? "Sim" : "Não";

        case "dinheiro": {
            const numero = Number(valor);
            return Number.isFinite(numero) ? MOEDA.format(numero) : valor;
        }

        case "numero": {
            const numero = Number(valor);
            return Number.isFinite(numero) ? NUMERO.format(numero) : valor;
        }

        case "data":
            return auditoriaDataFormatada(valor, timezone, { semHoraQuandoMeiaNoite: true });

        case "json":
            // Objeto/lista: reindenta para caber legível no detalhe.
            try {
                return JSON.stringify(JSON.parse(valor), null, 2);
            } catch {
                return valor;
            }

        default:
            return valor;
    }
}

/** Data/hora no fuso da oficina: "06/12/2026 14:03". Valor sem hora sai só com a data. */
export function auditoriaDataFormatada(
    iso: string,
    timezone?: string,
    { semHoraQuandoMeiaNoite = false, comSegundos = false }: { semHoraQuandoMeiaNoite?: boolean; comSegundos?: boolean } = {},
): string {
    // "2026-12-06" não tem hora nem fuso: converter viraria 05/12 em São Paulo. Formata direto.
    const apenasDia = /^(\d{4})-(\d{2})-(\d{2})$/.exec(iso);
    if (apenasDia) return `${apenasDia[3]}/${apenasDia[2]}/${apenasDia[1]}`;

    const data = new Date(iso);
    if (Number.isNaN(data.getTime())) return iso;

    const soData = semHoraQuandoMeiaNoite && /T00:00(:00)?(\.0+)?(Z|$)/.test(iso);
    return new Intl.DateTimeFormat("pt-BR", {
        timeZone: timezone || undefined,
        day: "2-digit",
        month: "2-digit",
        year: "numeric",
        ...(soData ? {} : { hour: "2-digit", minute: "2-digit", ...(comSegundos ? { second: "2-digit" } : {}) }),
    }).format(data);
}

/** Hora curta no fuso da oficina ("14:03") — usada na coluna agrupada por dia. */
export function auditoriaHoraFormatada(iso: string, timezone?: string): string {
    const data = new Date(iso);
    if (Number.isNaN(data.getTime())) return "";
    return new Intl.DateTimeFormat("pt-BR", { timeZone: timezone || undefined, hour: "2-digit", minute: "2-digit" }).format(data);
}
