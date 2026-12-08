// Chamadas do módulo `veiculos` (API.md §5). Único lugar do front que fala HTTP sobre veículo:
// cadastro, ficha, km, consulta de placa e a cascata FIPE que alimenta o wizard de entrada.
//
// As URLs de IMAGEM nunca são montadas aqui a partir de CDN de terceiro: a prévia e a bandeira vêm
// prontas do backend (`imagemUrl`, `logoUrl`) ou de `previewImageUrl`/`brandLogoUrl` abaixo, que
// apontam para `/api/vehicles/...` (CONTEXTO §4.6).
import type { FuelType, MileageSource, PlateFormat, Transmission, VehicleCategory, VehicleStatus, VeiculoResumo } from "@/lib/api/types";
import { type PageParams, type Paged, request } from "./client";

// ── Tipos ──────────────────────────────────────────────────────────────────

export interface ClienteDoVeiculo {
    id: string;
    nome: string;
    telefone: string | null;
    telefoneMascarado: string | null;
    temWhatsApp: boolean;
    tipo: string;
}

export interface OsAbertaResumo {
    id: string;
    numero: number;
    status: string;
    statusRotulo: string;
    prazo: string | null;
}

/**
 * Uma foto de entrada DESTE carro (VEI-09) — não a do modelo. A URL é do próprio backend e vai sem
 * token: quem abre a lista ou a ficha está logado.
 */
export interface FotoDoCarro {
    id: string;
    url: string;
    angulo: string | null;
    anguloRotulo: string | null;
    osNumero: number | null;
    tiradaEm: string;
}

export interface VeiculoDaLista {
    veiculo: VeiculoResumo;
    cliente: ClienteDoVeiculo | null;
    ultimaVisita: string | null;
    status: VehicleStatus;
    radarExcluido: boolean;
    kmAtualizadoEm: string | null;
    /** A foto REAL deste carro, ou `null` quando só existe a do modelo (aí a lista mostra a silhueta). */
    fotoUrl: string | null;
    /** As outras fotos da mesma entrada que deu a foto do carro; vazia quando não há. */
    fotos: FotoDoCarro[];
}

export interface DadosTecnicos {
    chassi: string | null;
    renavam: string | null;
    categoria: VehicleCategory;
    versao: string | null;
    anoModelo: number | null;
    anoFabricacao: number | null;
    combustivel: FuelType;
    cambio: Transmission | null;
    motor: string | null;
    temCorreiaDentada: boolean | null;
    kmAtual: number;
}

export interface FipeNoVeiculo {
    codigo: string | null;
    valor: number | null;
    mesReferencia: string | null;
    marcaCodigo: string | null;
    modeloCodigo: string | null;
    anoCodigo: string | null;
}

export interface KmDoHistorico {
    id: string;
    km: number;
    em: string;
    origem: MileageSource;
    origemRotulo: string;
    correcao: boolean;
    motivoCorrecao: string | null;
    osId: string | null;
}

export interface PreviaDoModelo {
    imagemUrl: string;
    source: string;
    title: string | null;
}

export interface VeiculoFicha {
    veiculo: VeiculoResumo;
    cliente: ClienteDoVeiculo | null;
    tecnicos: DadosTecnicos;
    fipe: FipeNoVeiculo | null;
    km: KmDoHistorico[];
    mediaDiariaKm: number | null;
    osAberta: OsAbertaResumo | null;
    ultimaVisita: string | null;
    observacoes: string | null;
    radarExcluido: boolean;
    radarExcluidoMotivo: string | null;
    status: VehicleStatus;
    imagemPropria: boolean;
    logoUrl: string;
    previa: PreviaDoModelo | null;
    /** A foto REAL deste carro, ou `null` quando só existe a do modelo (VEI-09). */
    fotoUrl: string | null;
    /** Fotos de entrada do carro, da mais nova para a mais velha (VEI-09). */
    fotos: FotoDoCarro[];
}

export interface PorPlacaResposta {
    veiculo: VeiculoResumo;
    cliente: ClienteDoVeiculo | null;
    osAberta: OsAbertaResumo | null;
    ultimaVisita: string | null;
}

/** `GET /api/vehicles/lookup/{placa}` — resultado normalizado de qualquer provedor. */
export interface LookupDePlaca {
    plate: string;
    brand: string | null;
    model: string | null;
    modelFamily: string | null;
    version: string | null;
    modelYear: number | null;
    manufactureYear: number | null;
    color: string | null;
    fuel: FuelType | null;
    chassis: string | null;
    renavam: string | null;
    city: string | null;
    state: string | null;
    fipeCode: string | null;
    fipeModelName: string | null;
    fipePrice: number | null;
    fipeReferenceMonth: string | null;
    source: string;
    confidence: "High" | "Medium" | "Low";
    fetchedAt: string;
    fromCache: boolean;
}

/** Item das listas da cascata FIPE — já no formato `{id, label}` que Select/ComboBox esperam. */
export interface ItemFipe {
    id: string;
    label: string;
    familia?: string | null;
    logoUrl?: string | null;
}

export interface FipeVeiculo {
    brandCode: string;
    brandName: string;
    modelCode: string;
    modelName: string;
    modelFamily: string;
    yearCode: string;
    modelYear: number | null;
    fuel: FuelType | null;
    fuelAcronym: string | null;
    price: number | null;
    codeFipe: string | null;
    referenceMonth: string | null;
    /** Rota do backend para a prévia (nunca Wikimedia). */
    imagemUrl: string | null;
    logoUrl: string | null;
}

export interface FipeNoRequest {
    codigo?: string | null;
    valor?: number | null;
    mesReferencia?: string | null;
    marcaCodigo?: string | null;
    modeloCodigo?: string | null;
    anoCodigo?: string | null;
}

export interface CriarVeiculoRequest {
    clienteId: string;
    categoria: VehicleCategory;
    marca: string;
    modelo: string;
    placa?: string | null;
    familia?: string | null;
    anoModelo?: number | null;
    anoFabricacao?: number | null;
    cor?: string | null;
    combustivel?: FuelType | null;
    cambio?: Transmission | null;
    motor?: string | null;
    kmAtual?: number | null;
    temCorreiaDentada?: boolean | null;
    chassi?: string | null;
    renavam?: string | null;
    versao?: string | null;
    observacoes?: string | null;
    fipe?: FipeNoRequest | null;
}

export type AtualizarVeiculoRequest = Partial<Omit<CriarVeiculoRequest, "clienteId">> & { clienteId?: string | null };

export interface RegistrarKmRequest {
    km: number;
    origem?: MileageSource;
    correcao?: boolean;
    motivoCorrecao?: string | null;
    osId?: string | null;
}

export interface RegistrarKmResponse {
    kmAtual: number;
    mediaDiaria: number | null;
    /** Preenchido quando o km é menor que o último: NADA foi gravado ainda (VEI-06). */
    aviso: string | null;
    registro: KmDoHistorico | null;
}

export interface AtualizarFipeResponse {
    valor: number | null;
    mesReferencia: string | null;
    anterior: number | null;
}

export interface VeiculoCriado extends VeiculoResumo {}

export interface ListarVeiculosParams extends PageParams {
    clienteId?: string;
    status?: VehicleStatus | "";
    planoStatus?: "Overdue" | "DueSoon";
}

/** Cliente mínimo para o seletor do cadastro — ponte temporária, ver comentário em `buscarClientes`. */
export interface ClienteParaSelecao {
    id: string;
    nome: string;
    telefoneMascarado: string | null;
}

// ── API ────────────────────────────────────────────────────────────────────

export const veiculosApi = {
    listar: (params: ListarVeiculosParams = {}) => request<Paged<VeiculoDaLista>>("/vehicles", { query: { ...params } }),

    /** `204` (undefined) quando a placa não existe no tenant — o wizard segue para o cadastro. */
    porPlaca: (placa: string) => request<PorPlacaResposta | undefined>(`/vehicles/por-placa/${encodeURIComponent(placa)}`),

    ficha: (id: string) => request<VeiculoFicha>(`/vehicles/${id}`),

    criar: (body: CriarVeiculoRequest) => request<VeiculoCriado>("/vehicles", { method: "POST", body }),

    atualizar: (id: string, body: AtualizarVeiculoRequest) => request<VeiculoResumo>(`/vehicles/${id}`, { method: "PUT", body }),

    alterarStatus: (id: string, status: VehicleStatus, motivo?: string) =>
        request<{ status: VehicleStatus; statusRotulo: string }>(`/vehicles/${id}/status`, { method: "PATCH", body: { status, motivo } }),

    alterarRadar: (id: string, excluido: boolean, motivo?: string) =>
        request<{ radarExcluido: boolean; motivo: string | null }>(`/vehicles/${id}/radar`, { method: "PATCH", body: { excluido, motivo } }),

    registrarKm: (id: string, body: RegistrarKmRequest) => request<RegistrarKmResponse>(`/vehicles/${id}/km`, { method: "POST", body }),

    historicoDeKm: (id: string, params: PageParams = {}) => request<Paged<KmDoHistorico>>(`/vehicles/${id}/km`, { query: { ...params } }),

    atualizarFipe: (id: string) => request<AtualizarFipeResponse>(`/vehicles/${id}/fipe/atualizar`, { method: "POST" }),

    trocarImagem: (id: string, arquivo: File) => {
        const form = new FormData();
        form.append("file", arquivo);
        return request<{ imagemUrl: string; imagemPropria: boolean }>(`/vehicles/${id}/imagem`, { method: "POST", body: form });
    },

    /** `204` (undefined) = nenhum provedor configurado; a tela cai no FIPE manual, sem erro visível. */
    lookup: (placa: string) => request<LookupDePlaca | undefined>(`/vehicles/lookup/${encodeURIComponent(placa)}`),

    // Cascata FIPE (VEI-02): categoria → marca → modelo → ano.
    marcas: (categoria: VehicleCategory) => request<ItemFipe[]>("/vehicles/fipe/marcas", { query: { categoria } }),

    modelos: (categoria: VehicleCategory, marca: string, q?: string) =>
        request<ItemFipe[]>(`/vehicles/fipe/marcas/${encodeURIComponent(marca)}/modelos`, { query: { categoria, q } }),

    anos: (categoria: VehicleCategory, marca: string, modelo: string) =>
        request<ItemFipe[]>(`/vehicles/fipe/marcas/${encodeURIComponent(marca)}/modelos/${encodeURIComponent(modelo)}/anos`, { query: { categoria } }),

    veiculoFipe: (categoria: VehicleCategory, marca: string, modelo: string, ano: string) =>
        request<FipeVeiculo>(`/vehicles/fipe/marcas/${encodeURIComponent(marca)}/modelos/${encodeURIComponent(modelo)}/anos/${encodeURIComponent(ano)}`, {
            query: { categoria },
        }),

    /** Metadados da prévia (fonte/título). `204` = sem foto; a tela usa a silhueta. */
    previa: (marca: string, familia: string, ano?: number | null) =>
        request<PreviaDoModelo | undefined>("/vehicles/preview", { query: { brand: marca, model: familia, year: ano ?? undefined } }),

    /**
     * PONTE TEMPORÁRIA: o seletor de cliente do cadastro de veículo precisa buscar clientes, mas
     * `/api/clientes` é do módulo `clientes`. Quando `clientesApi` existir, trocar por ele (uma linha).
     */
    buscarClientes: (q: string) =>
        request<Paged<ClienteParaSelecao>>("/clientes", { query: { q, pageSize: 10 } }).catch(() => ({
            items: [] as ClienteParaSelecao[],
            total: 0,
            page: 1,
            pageSize: 10,
        })),
};

// ── URLs de imagem servidas pelo próprio backend ───────────────────────────

/**
 * Prévia do modelo: rota ANÔNIMA e cacheada 30 dias, então funciona em `<img src>` dentro e fora do
 * login (inclusive nas páginas públicas `/p/*`). `model` é a FAMÍLIA (ex.: "Civic"), não o nome FIPE.
 */
export function previewImageUrl(marca?: string | null, familia?: string | null, ano?: number | null): string | null {
    if (!marca?.trim() || !familia?.trim()) return null;
    const q = new URLSearchParams({ brand: marca.trim(), model: familia.trim() });
    if (ano) q.set("year", String(ano));
    return `/api/vehicles/preview/imagem?${q.toString()}`;
}

/** Bandeira da marca: rota anônima que nunca devolve 404 (último degrau é um SVG de iniciais). */
export function brandLogoUrl(marca?: string | null): string | null {
    if (!marca?.trim()) return null;
    return `/api/vehicles/brands/${encodeURIComponent(marca.trim())}/logo`;
}

// ── Chaves do TanStack Query ───────────────────────────────────────────────

/** Chaves `["veiculos", tenantId, ...]` (PLANO §5). Dados da FIPE não são por tenant, mas a chave mantém o padrão. */
export const veiculosKeys = {
    lista: (tenantId: string | null, params: ListarVeiculosParams) => ["veiculos", tenantId, "lista", params] as const,
    ficha: (tenantId: string | null, id: string) => ["veiculos", tenantId, "ficha", id] as const,
    km: (tenantId: string | null, id: string) => ["veiculos", tenantId, "km", id] as const,
    porPlaca: (tenantId: string | null, placa: string) => ["veiculos", tenantId, "por-placa", placa] as const,
    lookup: (tenantId: string | null, placa: string) => ["veiculos", tenantId, "lookup", placa] as const,
    marcas: (tenantId: string | null, categoria: VehicleCategory) => ["veiculos", tenantId, "fipe", "marcas", categoria] as const,
    modelos: (tenantId: string | null, categoria: VehicleCategory, marca: string | null, q: string) =>
        ["veiculos", tenantId, "fipe", "modelos", categoria, marca, q] as const,
    anos: (tenantId: string | null, categoria: VehicleCategory, marca: string | null, modelo: string | null) =>
        ["veiculos", tenantId, "fipe", "anos", categoria, marca, modelo] as const,
    veiculoFipe: (tenantId: string | null, categoria: VehicleCategory, marca: string | null, modelo: string | null, ano: string | null) =>
        ["veiculos", tenantId, "fipe", "veiculo", categoria, marca, modelo, ano] as const,
    clientes: (tenantId: string | null, q: string) => ["veiculos", tenantId, "clientes", q] as const,
};

export type PlateFormatValue = PlateFormat;
