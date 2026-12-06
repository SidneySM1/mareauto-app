// Estado do wizard de Nova entrada: é a lógica que decide o que vai no corpo de
// `POST /api/os/entrada` (API §7). Erro aqui cria OS errada, então o teste cobre os três caminhos
// reais do balcão: veículo novo pela FIPE, veículo já cadastrado e foto ainda subindo.
import { beforeEach, describe, expect, it, vi } from "vitest";
import type { FipeVeiculo } from "@/lib/api/veiculos";
import type { VeiculoResumo } from "@/lib/api/types";
import {
    ESTADO_INICIAL,
    type EntradaEstado,
    type FotoDaEntrada,
    descreverRascunho,
    faltando,
    lerRascunho,
    limparRascunho,
    marcaModelo,
    montarPayload,
    passoValido,
    salvarRascunho,
} from "./estado";

const FIPE: FipeVeiculo = {
    brandCode: "25",
    brandName: "Honda",
    modelCode: "4321",
    modelName: "Civic Sed. LXL 1.8 Flex 16V Aut.",
    modelFamily: "Civic",
    yearCode: "2008-1",
    modelYear: 2008,
    fuel: "Flex",
    fuelAcronym: "F",
    price: 38500,
    codeFipe: "014065-1",
    referenceMonth: "dezembro de 2026",
    imagemUrl: "/api/vehicles/preview/imagem?brand=Honda&model=Civic&year=2008",
    logoUrl: "/api/vehicles/brands/Honda/logo",
};

const VEICULO: VeiculoResumo = {
    id: "v1",
    placa: "ABC1D23",
    placaFormatada: "ABC-1D23",
    formatoPlaca: "Mercosul",
    marca: "Honda",
    modelo: "Civic Sed. LXL 1.8",
    familia: "Civic",
    anoModelo: 2008,
    cor: "Prata",
    kmAtual: 146900,
    imagemUrl: null,
    logoUrl: null,
};

function novoCarro(patch: Partial<EntradaEstado> = {}): EntradaEstado {
    return {
        ...ESTADO_INICIAL,
        placa: "ABC1D23",
        fipe: FIPE,
        cor: "Prata",
        clienteId: "c1",
        clienteNome: "Sidney Mota",
        clienteTelefone: "5585999990000",
        queixa: "Barulho na frente ao frear",
        km: 146900,
        combustivel: 4,
        ...patch,
    };
}

describe("marca e modelo", () => {
    it("a FIPE tem precedência sobre o texto livre", () => {
        const estado = novoCarro({ marcaLivre: "Honda errado", modeloLivre: "qualquer" });
        expect(marcaModelo(estado)).toEqual({ marca: "Honda", modelo: FIPE.modelName, familia: "Civic" });
    });

    it("sem FIPE usa o texto livre (caminho de quando a tabela está fora)", () => {
        const estado = novoCarro({ fipe: null, marcaLivre: " Fiat ", modeloLivre: " Uno Mille ", familia: " Uno " });
        expect(marcaModelo(estado)).toEqual({ marca: "Fiat", modelo: "Uno Mille", familia: "Uno" });
    });
});

describe("validação por passo", () => {
    it("passo 1 exige placa (ou sem placa) mais marca e modelo", () => {
        expect(passoValido(0, ESTADO_INICIAL)).toBe(false);
        expect(passoValido(0, novoCarro())).toBe(true);
        // Sem placa (zero km / estrangeira) ainda precisa de modelo
        expect(passoValido(0, { ...ESTADO_INICIAL, semPlaca: true })).toBe(false);
        expect(passoValido(0, { ...ESTADO_INICIAL, semPlaca: true, fipe: FIPE })).toBe(true);
        // Veículo já cadastrado basta
        expect(passoValido(0, { ...ESTADO_INICIAL, veiculoId: "v1", veiculoResumo: VEICULO })).toBe(true);
    });

    it("passo 2 aceita cliente existente ou só o nome", () => {
        expect(passoValido(1, ESTADO_INICIAL)).toBe(false);
        expect(passoValido(1, { ...ESTADO_INICIAL, clienteNome: "Jô" })).toBe(true);
        expect(passoValido(1, { ...ESTADO_INICIAL, clienteId: "c1" })).toBe(true);
    });

    it("passo 3 exige a queixa; fotos e confirmação não travam", () => {
        expect(passoValido(2, { ...ESTADO_INICIAL, queixa: "ok" })).toBe(false);
        expect(passoValido(2, { ...ESTADO_INICIAL, queixa: "luz do óleo" })).toBe(true);
        expect(passoValido(3, ESTADO_INICIAL)).toBe(true);
        expect(passoValido(4, ESTADO_INICIAL)).toBe(true);
    });

    it("o que falta é dito em linguagem de recepção", () => {
        expect(faltando(ESTADO_INICIAL)).toEqual(["placa", "marca e modelo", "nome do cliente", "o que o cliente relatou"]);
        expect(faltando(novoCarro())).toEqual([]);
    });
});

describe("corpo de POST /api/os/entrada", () => {
    it("veículo novo manda a FIPE e os dados do carro", () => {
        const payload = montarPayload(novoCarro(), []);
        expect(payload.veiculo).toMatchObject({
            id: null,
            placa: "ABC1D23",
            categoria: "Car",
            marca: "Honda",
            familia: "Civic",
            anoModelo: 2008,
            cor: "Prata",
        });
        expect(payload.veiculo.fipe).toEqual({ codigo: "014065-1", valor: 38500, mesReferencia: "dezembro de 2026" });
        expect(payload.cliente).toEqual({ id: "c1" });
        expect(payload.km).toBe(146900);
        expect(payload.combustivel).toBe(4);
        expect(payload.criarMesmoAssim).toBeUndefined();
    });

    it("veículo já cadastrado manda só o id (o backend não recria nada)", () => {
        const payload = montarPayload(novoCarro({ veiculoId: "v1", veiculoResumo: VEICULO }), []);
        expect(payload.veiculo).toEqual({ id: "v1", placa: "ABC1D23" });
    });

    it("sem placa manda placa nula em vez de string vazia", () => {
        const payload = montarPayload(novoCarro({ placa: "", semPlaca: true }), []);
        expect(payload.veiculo.placa).toBeNull();
    });

    it("cliente novo vai com nome e telefone para a criação ser transacional", () => {
        const payload = montarPayload(novoCarro({ clienteId: null }), []);
        expect(payload.cliente).toEqual({ id: null, nome: "Sidney Mota", telefone: "5585999990000", temWhatsApp: true });
    });

    it("separa fotos enviadas de fotosPendentes (a OS não espera upload)", () => {
        const fotos = [
            { key: "1", slot: "Front", previewUrl: "blob:1", arquivoId: "a1", status: "enviada", file: new File([], "1.jpg") },
            { key: "2", slot: "Rear", previewUrl: "blob:2", arquivoId: null, status: "enviando", file: new File([], "2.jpg") },
            { key: "3", slot: null, previewUrl: "blob:3", arquivoId: null, status: "falhou", file: new File([], "3.jpg") },
        ] as FotoDaEntrada[];
        const payload = montarPayload(novoCarro(), fotos);
        expect(payload.arquivos).toEqual([{ arquivoId: "a1", slot: "Front" }]);
        expect(payload.fotosPendentes).toBe(2);
    });

    it("sem foto nenhuma não manda fotosPendentes: 0", () => {
        expect(montarPayload(novoCarro(), []).fotosPendentes).toBeUndefined();
    });

    it("WhatsApp desligado não manda texto de mensagem", () => {
        const payload = montarPayload(novoCarro({ enviarWhatsApp: false, mensagemWhatsApp: "oi" }), []);
        expect(payload.mensagemWhatsApp).toBeNull();
    });

    it("criarMesmoAssim só aparece quando o usuário confirma o conflito de OS aberta", () => {
        expect(montarPayload(novoCarro(), [], true).criarMesmoAssim).toBe(true);
    });

    it("retorno em garantia carrega os itens cobertos", () => {
        const payload = montarPayload(novoCarro({ garantiaOsId: "os-antiga", garantiaItemIds: ["i1", "i2"] }), []);
        expect(payload.garantiaOsId).toBe("os-antiga");
        expect(payload.garantiaItemIds).toEqual(["i1", "i2"]);
    });
});

// O vitest roda em Node (sem jsdom neste projeto): um localStorage de mentira em memória basta para
// testar a regra, que é das funções e não do navegador.
function localStorageFalso() {
    const mapa = new Map<string, string>();
    return {
        getItem: (k: string) => mapa.get(k) ?? null,
        setItem: (k: string, v: string) => void mapa.set(k, String(v)),
        removeItem: (k: string) => void mapa.delete(k),
        clear: () => mapa.clear(),
        key: (i: number) => [...mapa.keys()][i] ?? null,
        get length() {
            return mapa.size;
        },
    } as Storage;
}

describe("rascunho local (2 h)", () => {
    beforeEach(() => {
        vi.stubGlobal("localStorage", localStorageFalso());
    });

    it("grava e devolve o que estava na tela", () => {
        salvarRascunho(novoCarro(), 2);
        const lido = lerRascunho();
        expect(lido?.passo).toBe(2);
        expect(lido?.estado.queixa).toBe("Barulho na frente ao frear");
    });

    it("não grava wizard vazio (nada para retomar)", () => {
        salvarRascunho(ESTADO_INICIAL, 0);
        expect(lerRascunho()).toBeNull();
    });

    it("descarta rascunho com mais de 2 horas", () => {
        salvarRascunho(novoCarro(), 1);
        const bruto = JSON.parse(localStorage.getItem("mare_os_entrada_rascunho")!);
        bruto.em = Date.now() - 3 * 60 * 60 * 1000;
        localStorage.setItem("mare_os_entrada_rascunho", JSON.stringify(bruto));
        expect(lerRascunho()).toBeNull();
    });

    it("limpar apaga", () => {
        salvarRascunho(novoCarro(), 0);
        limparRascunho();
        expect(lerRascunho()).toBeNull();
    });

    it("descreve o rascunho pela placa, pelo modelo ou pelo cliente", () => {
        expect(descreverRascunho(novoCarro())).toBe("placa ABC1D23");
        expect(descreverRascunho(novoCarro({ placa: "", veiculoResumo: VEICULO }))).toBe("placa ABC-1D23");
        expect(descreverRascunho(novoCarro({ placa: "", fipe: null, marcaLivre: "Fiat", familia: "Uno" }))).toBe("Fiat Uno");
        expect(descreverRascunho({ ...ESTADO_INICIAL, clienteNome: "Maria" })).toBe("Maria");
        expect(descreverRascunho(ESTADO_INICIAL)).toBe("sem placa");
    });
});
