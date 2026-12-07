// Clientes (API.md §4) e opt-out público (§4.1). Toda chamada HTTP do módulo mora aqui; as páginas e
// os componentes só usam `clientesApi`. O integrador registra em `lib/api/index.ts` como `clientes`.
import { request, requestBlob } from "./client";
import type { PageParams, Paged } from "./client";
import type { ConsentChannel, ConsentPurpose, ConsentSource, CustomerType, PreferredChannel, SeloDeNivel, VeiculoResumo } from "./types";

// ── Tipos de resposta ──────────────────────────────────────────────────────

export interface ConsentimentosResumo {
    /** Avisos sobre o serviço (nasce concedido — execução do contrato). */
    transacional: boolean;
    /** Lembretes e sugestões de manutenção (opt-in). */
    marketing: boolean;
}

export interface ClienteLista {
    id: string;
    nome: string;
    nomeFantasia: string | null;
    tipo: CustomerType;
    tipoRotulo: string;
    /** null para quem não tem `clientes.telefone_completo`. */
    telefone: string | null;
    telefoneMascarado: string | null;
    temWhatsApp: boolean;
    documento: string | null;
    documentoFormatado: string | null;
    email: string | null;
    cidade: string | null;
    tags: string[] | null;
    ultimaVisita: string | null;
    consentimentos: ConsentimentosResumo;
    ativo: boolean;
    /** Nível do cliente, embutido (API §25): uma consulta para a página inteira, nunca uma por linha. */
    selo?: SeloDeNivel | null;
}

export interface ContatoCliente {
    id: string;
    nome: string;
    relacao: string | null;
    telefone: string | null;
    telefoneMascarado: string | null;
    email: string | null;
    recebeMensagens: boolean;
    principal: boolean;
    observacoes: string | null;
}

export interface ConsentimentoRegistro {
    id: string;
    canal: ConsentChannel;
    canalRotulo: string;
    finalidade: ConsentPurpose;
    finalidadeRotulo: string;
    concedido: boolean;
    origem: ConsentSource;
    origemRotulo: string;
    evidencia: string | null;
    registradoPorUsuarioId: string | null;
    ip: string | null;
    em: string;
}

export interface EnderecoCliente {
    cep: string | null;
    logradouro: string | null;
    numero: string | null;
    complemento: string | null;
    bairro: string | null;
    cidade: string | null;
    uf: string | null;
}

export interface ResumoFichaCliente {
    osAbertas: number;
    osTotal: number;
    ultimaVisita: string | null;
    ticketMedio: number | null;
    npsMedio: number | null;
    saldoEmAberto: number | null;
    veiculos: number;
}

export interface ClienteDetalhe {
    id: string;
    nome: string;
    nomeFantasia: string | null;
    tipo: CustomerType;
    tipoRotulo: string;
    telefone: string | null;
    telefoneMascarado: string | null;
    telefone2: string | null;
    temWhatsApp: boolean;
    documento: string | null;
    documentoFormatado: string | null;
    email: string | null;
    nascimento: string | null;
    endereco: EnderecoCliente;
    observacoes: string | null;
    tags: string[] | null;
    origem: string | null;
    indicadoPorClienteId: string | null;
    canalPreferido: PreferredChannel;
    canalPreferidoRotulo: string;
    descontoPadrao: number | null;
    consentimentos: ConsentimentosResumo;
    ativo: boolean;
    criadoEm: string;
    atualizadoEm: string | null;
    contatos: ContatoCliente[];
    historico: ConsentimentoRegistro[];
    resumo: ResumoFichaCliente;
    /** `{{link.optout}}` do cliente, para copiar numa mensagem manual. */
    linkOptOut: string;
    /**
     * Selo de nível da ficha (NIVEIS §1.5), com o nome e a cor da marca Cliente+. Benefícios
     * efetivos e histórico continuam em `GET /api/niveis/clientes/{id}` (API §25.2).
     */
    selo?: SeloDeNivel | null;
}

export interface ClienteCriado {
    id: string;
    nome: string;
    telefone: string | null;
    temWhatsApp: boolean;
    consentimentos: ConsentimentosResumo;
    /** Telefone duplicado avisa e não bloqueia (RN-01). */
    avisos: string[];
}

export interface ClientePorTelefone {
    id: string;
    nome: string;
    telefone: string | null;
    telefoneMascarado: string | null;
    temWhatsApp: boolean;
    tipo: CustomerType;
    consentimentos: ConsentimentosResumo;
    ativo: boolean;
    /** Veículos ATIVOS do cliente (até 10, o de km mais recente primeiro): é o que faz o atalho do
     * telefone valer — escolher o carro em vez de digitar placa, marca e modelo de novo. */
    veiculos: VeiculoResumo[];
}

export interface CepResposta {
    cep: string;
    logradouro: string | null;
    bairro: string | null;
    cidade: string | null;
    uf: string | null;
    complemento: string | null;
}

export interface CnpjResposta {
    cnpj: string;
    razaoSocial: string;
    fantasia: string | null;
    telefone: string | null;
    email: string | null;
    endereco: EnderecoCliente;
}

// ── Tipos de requisição ────────────────────────────────────────────────────

/** Mínimo aceito pela API: `nome` + `telefone` (RN-01). */
export interface ClientePayload {
    nome: string;
    telefone: string;
    temWhatsApp?: boolean;
    tipo?: CustomerType;
    nomeFantasia?: string | null;
    documento?: string | null;
    telefone2?: string | null;
    email?: string | null;
    nascimento?: string | null;
    cep?: string | null;
    logradouro?: string | null;
    numero?: string | null;
    complemento?: string | null;
    bairro?: string | null;
    cidade?: string | null;
    uf?: string | null;
    observacoes?: string | null;
    tags?: string[] | null;
    origem?: string | null;
    indicadoPorClienteId?: string | null;
    canalPreferido?: PreferredChannel | null;
    descontoPadrao?: number | null;
    /** Só na criação: opt-in de marketing coletado na recepção. */
    consentimentoMarketing?: boolean | null;
}

export interface ContatoPayload {
    nome: string;
    telefone: string;
    relacao?: string | null;
    email?: string | null;
    recebeMensagens?: boolean;
    principal?: boolean;
    observacoes?: string | null;
}

export interface ConsentimentoPayload {
    canal?: ConsentChannel;
    finalidade: ConsentPurpose;
    concedido: boolean;
    /** Obrigatória ao conceder: é a evidência que a LGPD pede. */
    evidencia?: string | null;
    origem?: ConsentSource;
}

export interface ClientesFiltro extends PageParams {
    tipo?: CustomerType;
    tag?: string;
    /** ISO date: traz quem não aparece desde então (inclui quem nunca visitou). */
    semVisitaDesde?: string;
    ativo?: boolean;
}

// ── Público (API §4.1) ─────────────────────────────────────────────────────

export interface OptOutPreferencias {
    cliente: { primeiroNome: string };
    oficina: { nome: string; logoUrl: string | null; telefone: string | null };
    marketingAtivo: boolean;
    transacionalAtivo: boolean;
}

export const clientesApi = {
    listar: (filtro: ClientesFiltro = {}) =>
        request<Paged<ClienteLista>>("/clientes", {
            query: {
                page: filtro.page,
                pageSize: filtro.pageSize,
                sort: filtro.sort,
                q: filtro.q,
                tipo: filtro.tipo,
                tag: filtro.tag,
                semVisitaDesde: filtro.semVisitaDesde,
                ativo: filtro.ativo,
            },
        }),

    /** 200 com o cliente ou 204 sem corpo (→ `null`). Usado pelo `CustomerLookup` do wizard de entrada. */
    porTelefone: (telefone: string) => request<ClientePorTelefone | undefined>("/clientes/por-telefone", { query: { telefone } }).then((r) => r ?? null),

    obter: (id: string) => request<ClienteDetalhe>(`/clientes/${id}`),

    /** 409 `documento_duplicado` traz `clienteId` em `error.data` para a tela oferecer "abrir o existente". */
    criar: (payload: ClientePayload) => request<ClienteCriado>("/clientes", { method: "POST", body: payload }),

    atualizar: (id: string, payload: ClientePayload) => request<void>(`/clientes/${id}`, { method: "PUT", body: payload }),

    alterarAtivo: (id: string, ativo: boolean) => request<void>(`/clientes/${id}/ativo`, { method: "PATCH", body: { ativo } }),

    contatos: (id: string) => request<ContatoCliente[]>(`/clientes/${id}/contatos`),
    criarContato: (id: string, payload: ContatoPayload) => request<ContatoCliente>(`/clientes/${id}/contatos`, { method: "POST", body: payload }),
    atualizarContato: (id: string, contatoId: string, payload: ContatoPayload) =>
        request<void>(`/clientes/${id}/contatos/${contatoId}`, { method: "PUT", body: payload }),
    removerContato: (id: string, contatoId: string) => request<void>(`/clientes/${id}/contatos/${contatoId}`, { method: "DELETE" }),

    consentimentos: (id: string) => request<{ vigente: ConsentimentosResumo; historico: ConsentimentoRegistro[] }>(`/clientes/${id}/consentimentos`),
    registrarConsentimento: (id: string, payload: ConsentimentoPayload) =>
        request<ConsentimentoRegistro>(`/clientes/${id}/consentimentos`, { method: "POST", body: payload }),

    /** JSON com tudo o que a oficina guarda do cliente (só Dono/Gerente; auditado). */
    exportarLgpd: (id: string) => request<Record<string, unknown>>(`/clientes/${id}/lgpd/exportar`),
    anonimizar: (id: string) => request<void>(`/clientes/${id}/lgpd/anonimizar`, { method: "POST", body: { confirmacao: "ANONIMIZAR" } }),

    /** CSV modelo da importação (a carga em si é Onda 2 e responde 501 `importacao_em_breve`). */
    modeloImportacao: () => requestBlob("/clientes/importacao/modelo"),

    /** 404 `cep_nao_encontrado` quando o CEP não existe — preenchimento é conveniência, não bloqueia. */
    cep: (cep: string) => request<CepResposta>(`/clientes/cep/${cep.replace(/\D/g, "")}`),
    cnpj: (cnpj: string) => request<CnpjResposta>(`/clientes/cnpj/${cnpj.replace(/\D/g, "")}`),

    /** Página pública `/p/optout/:token` — sem sessão. 404 `link_invalido`. */
    optOut: {
        obter: (token: string) => request<OptOutPreferencias>(`/public/optout/${encodeURIComponent(token)}`, { noRefresh: true }),
        salvar: (token: string, preferencias: { marketing: boolean; transacional?: boolean }) =>
            request<{ ok: boolean; marketingAtivo: boolean; transacionalAtivo: boolean }>(`/public/optout/${encodeURIComponent(token)}`, {
                method: "POST",
                body: preferencias,
                noRefresh: true,
            }),
    },
};

/** Chaves do TanStack Query do módulo (CONTEXTO §5.2): sempre ["clientes", tenantId, ...]. */
export const clientesKeys = {
    lista: (tenantId: string | null | undefined, filtro: ClientesFiltro) => ["clientes", tenantId ?? null, "lista", filtro] as const,
    ficha: (tenantId: string | null | undefined, id: string) => ["clientes", tenantId ?? null, "ficha", id] as const,
    consentimentos: (tenantId: string | null | undefined, id: string) => ["clientes", tenantId ?? null, "consentimentos", id] as const,
    porTelefone: (tenantId: string | null | undefined, telefone: string) => ["clientes", tenantId ?? null, "por-telefone", telefone] as const,
};
