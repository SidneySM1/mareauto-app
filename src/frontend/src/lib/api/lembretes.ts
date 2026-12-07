// Lembretes (API.md §13): a fila do dia — quem precisa de um contato hoje, por quê, e o que fazer.
// Toda chamada HTTP do módulo mora aqui; páginas e componentes só usam `lembretesApi`.
// O integrador registra em `lib/api/index.ts` como `lembretes`.
//
// Contrato VINCULANTE: nomes de rota e de campo vêm de API.md §13 — o backend é escrito contra o
// mesmo documento. Três ACRÉSCIMOS deste módulo, documentados no relatório do agente:
//   · `contadores` na resposta da lista (os chips de TELAS §3.22 precisam contar o recorte inteiro,
//     não a página — número de chip que muda ao virar a página não serve para decidir nada);
//   · `data=atrasados|semana|todos|YYYY-MM-DD` além de `hoje` (a fila precisa separar o atrasado);
//   · `responsavelId` e `osId` no filtro (a ficha do cliente e a da OS reaproveitam a mesma lista).
import { request } from "./client";
import type { PageParams, Paged } from "./client";
import type { PlateFormat, ReminderChannel, ReminderStatus, ReminderType, SuppressedReason } from "./types";

// ── Tipos de resposta ──────────────────────────────────────────────────────

export interface ClienteDoLembrete {
    id: string;
    nome: string;
    /** null para quem não tem `clientes.telefone_completo`. */
    telefone: string | null;
    telefoneMascarado: string;
    temWhatsApp: boolean;
}

export interface VeiculoDoLembrete {
    id: string;
    placa: string | null;
    placaFormatada: string;
    formatoPlaca: PlateFormat;
    marca: string;
    modelo: string;
    familia: string;
    anoModelo: number | null;
    kmAtual: number;
}

export interface ResponsavelDoLembrete {
    id: string;
    nome: string;
}

export interface LembreteItem {
    id: string;
    tipo: ReminderType;
    /** "Manutenção preventiva", "Garantia vencendo"… (pronto do back). */
    tipoRotulo: string;
    status: ReminderStatus;
    /** "Na fila", "Enviado", "Concluído"… */
    statusRotulo: string;
    canal: ReminderChannel;
    /** "WhatsApp do cliente", "Só tarefa interna"… */
    canalRotulo: string;
    /** ISO-8601 UTC. */
    vencimento: string;
    /** Dias até vencer no fuso da oficina; negativo quando atrasado. */
    diasAteVencer: number;
    /** "hoje", "amanhã", "atrasado 3 dias". */
    vencimentoRotulo: string;
    atrasado: boolean;
    /** O que dizer ao cliente (automático: o motivo; manual: o texto escrito). */
    motivo: string | null;
    cliente: ClienteDoLembrete | null;
    veiculo: VeiculoDoLembrete | null;
    responsavel: ResponsavelDoLembrete | null;
    osId: string | null;
    osNumero: number | null;
    agendamentoId: string | null;
    planoId: string | null;
    garantiaId: string | null;
    enviadoEm: string | null;
    /** `OutboxMessage` gerada — é dela que vêm `agendadaPara` e `motivoSupressao`. */
    mensagemId: string | null;
    /** Quando a mensagem vai sair (janela de envio do tenant); null se não saiu. */
    agendadaPara: string | null;
    /** Por que a mensagem NÃO vai sair. */
    motivoSupressao: SuppressedReason | null;
    motivoSupressaoRotulo: string | null;
    /** Há o que enviar: na fila, fala com o cliente e o tipo gera mensagem. */
    podeEnviar: boolean;
    criadoEm: string;
}

export interface ContadoresDeLembrete {
    /** Quantos na fila por tipo (chave = `ReminderType`). */
    porTipo: Partial<Record<ReminderType, number>>;
    naFila: number;
    atrasados: number;
    hoje: number;
    enviados: number;
    concluidos: number;
    cancelados: number;
    /** Na fila com a mensagem suprimida — rendem um telefonema. */
    suprimidos: number;
}

export interface LembretesResposta extends Paged<LembreteItem> {
    contadores: ContadoresDeLembrete;
}

export interface EnvioDeLembreteResposta {
    id: string;
    status: ReminderStatus;
    statusRotulo: string;
    agendadaPara: string | null;
    motivoSupressao: SuppressedReason | null;
    motivoSupressaoRotulo: string | null;
    /** Erro deste item (lote parcial é sucesso: um cliente sem consentimento não derruba os outros). */
    erro: string | null;
    code: string | null;
}

export interface EnvioEmLoteResposta {
    itens: EnvioDeLembreteResposta[];
    enviados: number;
    suprimidos: number;
    falhas: number;
}

// ── Filtros e payloads ─────────────────────────────────────────────────────

/** Escopo de data da fila. `hoje` INCLUI o atrasado — fila que esconde o de ontem perde cliente. */
export type EscopoDeData = "hoje" | "atrasados" | "semana" | "todos";

export interface LembretesFiltro extends PageParams {
    /** `hoje` (padrão), `atrasados`, `semana`, `todos` ou uma data `YYYY-MM-DD`. */
    data?: EscopoDeData | string | null;
    /** Um ou vários tipos (vira `tipo=MaintenanceDue,Birthday`). */
    tipo?: ReminderType[] | null;
    /** Uma ou várias situações. */
    status?: ReminderStatus[] | null;
    clienteId?: string | null;
    veiculoId?: string | null;
    osId?: string | null;
    responsavelId?: string | null;
}

export interface NovoLembretePayload {
    clienteId: string;
    /** `YYYY-MM-DD` (dia na oficina, tratado às 09:00 locais) ou ISO-8601 completo. */
    vencimento?: string | null;
    canal?: ReminderChannel | null;
    /** Obrigatório quando o canal fala com o cliente. */
    mensagem?: string | null;
    veiculoId?: string | null;
    responsavelId?: string | null;
    /** Só `"Custom"` é aceito: os outros tipos são gerados pelos jobs. */
    tipo?: "Custom";
}

// ── Cliente ────────────────────────────────────────────────────────────────

export const lembretesApi = {
    /** Fila paginada com os contadores dos chips (TELAS §3.22). */
    listar: (filtro: LembretesFiltro = {}) =>
        request<LembretesResposta>("/lembretes", {
            query: {
                data: filtro.data,
                tipo: filtro.tipo?.length ? filtro.tipo.join(",") : undefined,
                status: filtro.status?.length ? filtro.status.join(",") : undefined,
                clienteId: filtro.clienteId,
                veiculoId: filtro.veiculoId,
                osId: filtro.osId,
                responsavelId: filtro.responsavelId,
                q: filtro.q,
                page: filtro.page,
                pageSize: filtro.pageSize,
            },
        }),

    /** Lembrete livre com data, canal, texto e responsável (LEM-02). */
    criar: (dados: NovoLembretePayload) =>
        request<LembreteItem>("/lembretes", { method: "POST", body: { ...dados, tipo: "Custom" } }),

    /**
     * "Enviar agora": respeita consentimento e janela (devolve `agendadaPara`) e ignora dedupe,
     * porque foi uma pessoa que pediu (NOTIFICACOES §5 item 6). Nunca ignora opt-out.
     */
    enviar: (id: string) => request<EnvioDeLembreteResposta>(`/lembretes/${id}/enviar`, { method: "POST" }),

    /** Seleção múltipla: devolve POR ITEM o horário agendado ou o motivo da supressão. */
    enviarLote: (ids: string[]) => request<EnvioEmLoteResposta>("/lembretes/enviar-lote", { method: "POST", body: { ids } }),

    /** Empurra o vencimento e põe o lembrete em "Adiado" (volta à fila no novo dia). */
    adiar: (id: string, dias: number) => request<LembreteItem>(`/lembretes/${id}/adiar`, { method: "POST", body: { dias } }),

    /** Resolvido no telefone ou no balcão. */
    concluir: (id: string) => request<LembreteItem>(`/lembretes/${id}/concluir`, { method: "POST" }),

    /** Descartado; o motivo vai só para o histórico. */
    cancelar: (id: string, motivo?: string) =>
        request<LembreteItem>(`/lembretes/${id}/cancelar`, { method: "POST", body: { motivo } }),
};

/** Chaves do TanStack Query do módulo (CONTEXTO §5.2): sempre ["lembretes", tenantId, ...]. */
export const lembretesKeys = {
    todas: (tenantId: string | null | undefined) => ["lembretes", tenantId ?? null] as const,
    lista: (tenantId: string | null | undefined, filtro: LembretesFiltro) =>
        ["lembretes", tenantId ?? null, "lista", filtro] as const,
    doCliente: (tenantId: string | null | undefined, clienteId: string) =>
        ["lembretes", tenantId ?? null, "cliente", clienteId] as const,
    doVeiculo: (tenantId: string | null | undefined, veiculoId: string) =>
        ["lembretes", tenantId ?? null, "veiculo", veiculoId] as const,
};
