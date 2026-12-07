// Garantia por item (API.md §12): a tela `/garantias`, a aba Garantias da OS e o acionamento do
// retorno. Toda chamada HTTP do módulo mora aqui; páginas e componentes só usam `garantiaApi`.
// O integrador registra em `lib/api/index.ts` como `garantia`.
//
// Contrato VINCULANTE: nomes de rota e de campo vêm de API.md §12 — o backend é escrito contra o
// mesmo documento. Duas rotas são ACRÉSCIMO deste módulo, documentadas no relatório do agente:
// `GET /api/garantias/os/{osId}` (a aba precisa das garantias da OS e das do veículo) e
// `POST /api/garantias/acionar` (registra o lado da garantia do retorno e publica `warranty.claimed`;
// a ABERTURA da OS continua em `POST /api/os/{id}/garantia/abrir`, do módulo `os`).
import { request } from "./client";
import type { PageParams, Paged } from "./client";
import type { PlateFormat, WarrantyStatus } from "./types";

// ── Tipos de resposta ──────────────────────────────────────────────────────

export interface ClienteDaGarantia {
    id: string;
    nome: string;
    /** null para quem não tem `clientes.telefone_completo`. */
    telefone: string | null;
    telefoneMascarado: string;
}

export interface VeiculoDaGarantia {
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

export interface MecanicoDaGarantia {
    id: string;
    nome: string;
}

export interface GarantiaItem {
    id: string;
    osId: string;
    /** 0 enquanto a OS não puder ser lida. */
    osNumero: number;
    descricao: string;
    status: WarrantyStatus;
    statusRotulo: string;
    /** `YYYY-MM-DD` (data da entrega). */
    inicio: string;
    /** null em garantia só por km. */
    ate: string | null;
    inicioKm: number;
    /** null em garantia só por prazo. */
    ateKm: number | null;
    /** "até 06/03/2027 ou 152.010 km". */
    validadeRotulo: string;
    /** Negativo quando já passou; null sem prazo. */
    diasParaVencer: number | null;
    /** "vence em 9 dias". */
    vencimentoRotulo: string;
    /** Vigente e dentro da janela de aviso (15 dias). */
    expirando: boolean;
    termos: string | null;
    motivoAnulacao: string | null;
    acionadaEmOsId: string | null;
    acionadaEmOsNumero: number | null;
    /** Retorno aberto e ainda não entregue. */
    retornoEmAberto: boolean;
    /** Vigente e sem retorno em andamento: é a única situação em que se abre um retorno. */
    podeAcionar: boolean;
    cliente: ClienteDaGarantia | null;
    veiculo: VeiculoDaGarantia | null;
    mecanico: MecanicoDaGarantia | null;
    /** `xmin` para o PUT; null fora do PostgreSQL. */
    rowVersion: number | null;
}

export interface ContadoresDeGarantia {
    vigentes: number;
    expirando: number;
    acionadas: number;
    expiradas: number;
    anuladas: number;
}

export interface GarantiasResposta extends Paged<GarantiaItem> {
    contadores: ContadoresDeGarantia;
}

export interface GarantiasDoVeiculo {
    vigentes: GarantiaItem[];
    expiradas: GarantiaItem[];
    acionadas: GarantiaItem[];
    anuladas: GarantiaItem[];
}

export interface GarantiasDaOs {
    /** Garantias geradas por esta OS. */
    daOs: GarantiaItem[];
    /** Outras vigentes do mesmo veículo — as acionáveis. */
    doVeiculo: GarantiaItem[];
    /** OS original, quando esta é um retorno em garantia. */
    garantiaDeOsId: string | null;
    garantiaDeOsNumero: number | null;
    /** Antes da entrega a lista `daOs` é previsão, não garantia. */
    entregue: boolean;
}

export interface AcionamentoRegistrado {
    garantias: GarantiaItem[];
    osDeRetornoId: string;
    osDeRetornoNumero: number;
}

// ── Filtros e payloads ─────────────────────────────────────────────────────

export interface GarantiasFiltro extends PageParams {
    /** Uma ou várias situações (vira `status=Active,Expired`). */
    status?: WarrantyStatus[] | null;
    placa?: string | null;
    /** Presente liga a aba Expirando (padrão 15 dias). */
    expirandoEmDias?: number | null;
    veiculoId?: string | null;
    clienteId?: string | null;
    osId?: string | null;
}

export interface EditarGarantiaPayload {
    /** `YYYY-MM-DD`. */
    ateData?: string | null;
    ateKm?: number | null;
    termos?: string | null;
    /** Só `"Void"` (anulação); exige `motivo`. */
    status?: WarrantyStatus | null;
    motivo?: string | null;
    limparAteData?: boolean;
    limparAteKm?: boolean;
    rowVersion?: number | null;
}

// ── Cliente ────────────────────────────────────────────────────────────────

export const garantiaApi = {
    /** Lista paginada com os contadores das abas de TELAS §3.21. */
    listar: (filtro: GarantiasFiltro = {}) =>
        request<GarantiasResposta>("/garantias", {
            query: {
                status: filtro.status?.length ? filtro.status.join(",") : undefined,
                placa: filtro.placa,
                expirandoEmDias: filtro.expirandoEmDias,
                veiculoId: filtro.veiculoId,
                clienteId: filtro.clienteId,
                osId: filtro.osId,
                q: filtro.q,
                page: filtro.page,
                pageSize: filtro.pageSize,
            },
        }),

    /** Vigentes, expiradas, acionadas e anuladas de um veículo (API §12). */
    porVeiculo: (veiculoId: string) => request<GarantiasDoVeiculo>(`/garantias/veiculo/${veiculoId}`),

    /** Garantias da OS + as vigentes do veículo (aba Garantias do detalhe). */
    porOs: (osId: string) => request<GarantiasDaOs>(`/garantias/os/${osId}`),

    /** Prazo, km e termos, ou a anulação com motivo (`garantia.editar` — Dono e Gerente). */
    editar: (id: string, dados: EditarGarantiaPayload) =>
        request<GarantiaItem>(`/garantias/${id}`, { method: "PUT", body: dados }),

    /** Anula com motivo obrigatório — atalho sobre `editar`, que é o que a VoidModal usa. */
    anular: (id: string, motivo: string, rowVersion?: number | null) =>
        request<GarantiaItem>(`/garantias/${id}`, { method: "PUT", body: { status: "Void", motivo, rowVersion } }),

    /**
     * Registra que a OS de retorno está acionando estas garantias e publica `warranty.claimed`.
     * Idempotente: chamar de novo com o mesmo retorno não republica o aviso.
     */
    acionar: (osDeRetornoId: string, garantiaIds?: string[]) =>
        request<AcionamentoRegistrado>("/garantias/acionar", {
            method: "POST",
            body: { osDeRetornoId, garantiaIds },
        }),
};

/** Chaves do TanStack Query do módulo (CONTEXTO §5.2): sempre ["garantia", tenantId, ...]. */
export const garantiaKeys = {
    todas: (tenantId: string | null | undefined) => ["garantia", tenantId ?? null] as const,
    lista: (tenantId: string | null | undefined, filtro: GarantiasFiltro) => ["garantia", tenantId ?? null, "lista", filtro] as const,
    veiculo: (tenantId: string | null | undefined, veiculoId: string) => ["garantia", tenantId ?? null, "veiculo", veiculoId] as const,
    os: (tenantId: string | null | undefined, osId: string) => ["garantia", tenantId ?? null, "os", osId] as const,
};
