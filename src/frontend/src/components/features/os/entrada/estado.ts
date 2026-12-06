// Estado do wizard de Nova entrada (TELAS §3.5, OS-03): um objeto só, para o rascunho em localStorage
// (2 h) e para montar o corpo de `POST /api/os/entrada` (API §7) em um lugar.
// Meta: 60 segundos. Então nada é obrigatório além de placa-ou-modelo, nome do cliente e queixa.
import type { PhotoSlot, ServiceOrderPriority, VehicleCategory, VeiculoResumo } from "@/lib/api/types";
import type { EntradaRequest } from "@/lib/api/os";
import type { FipeVeiculo } from "@/lib/api/veiculos";
import type { VehicleComboBoxValue } from "@/components/shared/vehicle-combo-box";

export interface FotoDaEntrada {
    /** Chave local (as fotos existem antes de ter id no servidor). */
    key: string;
    slot: PhotoSlot | null;
    /** `URL.createObjectURL` — revogada ao sair da tela. */
    previewUrl: string;
    /** Id devolvido por `POST /api/arquivos`; null enquanto sobe. */
    arquivoId: string | null;
    status: "enviando" | "enviada" | "falhou";
    file: File;
}

export interface EntradaEstado {
    // 1. Placa e veículo
    placa: string;
    semPlaca: boolean;
    categoria: VehicleCategory;
    /** Veículo já cadastrado ("É este"). Com id, marca/modelo/FIPE não vão no corpo. */
    veiculoId: string | null;
    veiculoResumo: VeiculoResumo | null;
    fipeCodigos: VehicleComboBoxValue;
    fipe: FipeVeiculo | null;
    marcaLivre: string;
    modeloLivre: string;
    familia: string;
    cor: string;

    // 2. Cliente
    clienteId: string | null;
    clienteNome: string;
    clienteTelefone: string;
    clienteTemWhatsApp: boolean;

    // 3. Queixa e km
    queixa: string;
    km: number | null;
    /** 0–8 (DOMINIO §2.6); a tela usa 5 chips. */
    combustivel: number | null;
    clienteAguardando: boolean;

    // 5. Confirmar
    prazo: string | null;
    mecanicoId: string | null;
    prioridade: ServiceOrderPriority;
    enviarWhatsApp: boolean;
    mensagemWhatsApp: string;

    // Contexto vindo da URL
    agendamentoId: string | null;
    osContatoId: string | null;
    garantiaOsId: string | null;
    garantiaItemIds: string[];
}

export const ESTADO_INICIAL: EntradaEstado = {
    placa: "",
    semPlaca: false,
    categoria: "Car",
    veiculoId: null,
    veiculoResumo: null,
    fipeCodigos: { brandCode: null, modelCode: null, yearCode: null },
    fipe: null,
    marcaLivre: "",
    modeloLivre: "",
    familia: "",
    cor: "",
    clienteId: null,
    clienteNome: "",
    clienteTelefone: "",
    clienteTemWhatsApp: true,
    queixa: "",
    km: null,
    combustivel: null,
    clienteAguardando: false,
    prazo: null,
    mecanicoId: null,
    prioridade: "Normal",
    enviarWhatsApp: true,
    mensagemWhatsApp: "",
    agendamentoId: null,
    osContatoId: null,
    garantiaOsId: null,
    garantiaItemIds: [],
};

// ── Validação por passo (o botão Continuar só olha o passo atual) ──────────

export const TOTAL_PASSOS = 5;

/** Marca e modelo finais (FIPE tem precedência; texto livre é o caminho quando a FIPE falha). */
export function marcaModelo(e: EntradaEstado) {
    return {
        marca: e.fipe?.brandName ?? e.marcaLivre.trim(),
        modelo: e.fipe?.modelName ?? e.modeloLivre.trim(),
        familia: e.familia.trim() || e.fipe?.modelFamily || "",
    };
}

export function passoValido(passo: number, e: EntradaEstado): boolean {
    const { marca, modelo } = marcaModelo(e);
    switch (passo) {
        case 0:
            // Veículo existente basta; novo precisa de placa (ou "sem placa") e de marca + modelo.
            if (e.veiculoId) return true;
            if (!e.semPlaca && e.placa.length < 7) return false;
            return !!marca && !!modelo;
        case 1:
            return !!e.clienteId || e.clienteNome.trim().length >= 2;
        case 2:
            return e.queixa.trim().length >= 3;
        case 3:
            return true; // fotos são opcionais (aviso de uma linha quando RequireCheckInPhotos)
        case 4:
            return true;
        default:
            return false;
    }
}

/** O que falta para criar a OS, em linguagem de recepção. */
export function faltando(e: EntradaEstado): string[] {
    const falta: string[] = [];
    const { marca, modelo } = marcaModelo(e);
    if (!e.veiculoId && !e.semPlaca && e.placa.length < 7) falta.push("placa");
    if (!e.veiculoId && (!marca || !modelo)) falta.push("marca e modelo");
    if (!e.clienteId && e.clienteNome.trim().length < 2) falta.push("nome do cliente");
    if (e.queixa.trim().length < 3) falta.push("o que o cliente relatou");
    return falta;
}

// ── Corpo de POST /api/os/entrada ─────────────────────────────────────────

export function montarPayload(e: EntradaEstado, fotos: FotoDaEntrada[], criarMesmoAssim = false): EntradaRequest {
    const { marca, modelo, familia } = marcaModelo(e);
    const enviadas = fotos.filter((f) => f.status === "enviada" && f.arquivoId);
    const pendentes = fotos.filter((f) => f.status !== "enviada").length;

    return {
        veiculo: e.veiculoId
            ? { id: e.veiculoId, placa: e.veiculoResumo?.placa ?? null }
            : {
                  id: null,
                  placa: e.semPlaca ? null : e.placa,
                  categoria: e.categoria,
                  marca,
                  modelo,
                  familia: familia || undefined,
                  anoModelo: e.fipe?.modelYear ?? null,
                  cor: e.cor || null,
                  combustivel: e.fipe?.fuel ?? null,
                  fipe: e.fipe
                      ? { codigo: e.fipe.codeFipe, valor: e.fipe.price, mesReferencia: e.fipe.referenceMonth }
                      : null,
              },
        cliente: e.clienteId
            ? { id: e.clienteId }
            : { id: null, nome: e.clienteNome.trim(), telefone: e.clienteTelefone || undefined, temWhatsApp: e.clienteTemWhatsApp },
        queixa: e.queixa.trim(),
        km: e.km,
        combustivel: e.combustivel,
        clienteAguardando: e.clienteAguardando,
        prazo: e.prazo,
        mecanicoId: e.mecanicoId,
        prioridade: e.prioridade,
        arquivos: enviadas.map((f) => ({ arquivoId: f.arquivoId!, ...(f.slot ? { slot: f.slot } : {}) })),
        fotosPendentes: pendentes || undefined,
        enviarWhatsApp: e.enviarWhatsApp,
        mensagemWhatsApp: e.enviarWhatsApp ? e.mensagemWhatsApp || null : null,
        agendamentoId: e.agendamentoId,
        osContatoId: e.osContatoId,
        garantiaOsId: e.garantiaOsId,
        garantiaItemIds: e.garantiaItemIds.length ? e.garantiaItemIds : undefined,
        ...(criarMesmoAssim ? { criarMesmoAssim: true } : {}),
    };
}

// ── Rascunho local (2 h) ──────────────────────────────────────────────────

const CHAVE = "mare_os_entrada_rascunho";
const VALIDADE_MS = 2 * 60 * 60 * 1000;

interface RascunhoGravado {
    em: number;
    passo: number;
    estado: EntradaEstado;
}

/** Grava sem as fotos: Blob não serializa e a foto é refeita em segundos. */
export function salvarRascunho(estado: EntradaEstado, passo: number) {
    try {
        const vazio = !estado.placa && !estado.clienteNome && !estado.queixa && !estado.veiculoId;
        if (vazio) return;
        localStorage.setItem(CHAVE, JSON.stringify({ em: Date.now(), passo, estado } satisfies RascunhoGravado));
    } catch {
        // Modo privado / cota cheia: o wizard continua, só sem rascunho.
    }
}

export function lerRascunho(): RascunhoGravado | null {
    try {
        const bruto = localStorage.getItem(CHAVE);
        if (!bruto) return null;
        const dados = JSON.parse(bruto) as RascunhoGravado;
        if (!dados?.estado || Date.now() - dados.em > VALIDADE_MS) {
            localStorage.removeItem(CHAVE);
            return null;
        }
        return { ...dados, estado: { ...ESTADO_INICIAL, ...dados.estado } };
    } catch {
        return null;
    }
}

export function limparRascunho() {
    try {
        localStorage.removeItem(CHAVE);
    } catch {
        /* nada a fazer */
    }
}

/** Texto de 1 linha que identifica o rascunho no banner "Continuar a entrada…". */
export function descreverRascunho(estado: EntradaEstado): string {
    if (estado.placa) return `placa ${estado.placa}`;
    if (estado.veiculoResumo?.placaFormatada) return `placa ${estado.veiculoResumo.placaFormatada}`;
    const { marca, familia } = marcaModelo(estado);
    if (marca) return `${marca} ${familia}`.trim();
    if (estado.clienteNome) return estado.clienteNome;
    return "sem placa";
}
