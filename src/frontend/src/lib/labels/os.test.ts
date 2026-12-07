// Rótulos e formatadores do módulo `os`. O que importa aqui: nenhum enum de DOMINIO §7 fica sem
// rótulo, as 18 zonas de avaria são exatamente as do domínio, o combustível vai e volta de 0–8 e os
// formatadores pt-BR não quebram com nulo.
import { describe, expect, it } from "vitest";
import { SERVICE_ORDER_STATUSES } from "@/lib/api/types";
import {
    ACCEPTANCE_KIND_LABELS,
    ACCEPTANCE_METHOD_LABELS,
    ATTACHMENT_KIND_LABELS,
    ATTACHMENT_STAGE_LABELS,
    CHECKIN_PHOTO_SLOTS,
    CONTACT_CHANNEL_LABELS,
    CONTACT_RESULT_LABELS,
    DAMAGE_SEVERITY_LABELS,
    DAMAGE_TYPE_LABELS,
    DAMAGE_ZONES,
    FISCAL_DOCUMENT_TYPE_LABELS,
    FUEL_LEVEL_CHIPS,
    NOTE_VISIBILITY_LABELS,
    PAYMENT_STATUS_LABELS,
    PHOTO_SLOT_LABELS,
    STATUS_PUBLICO_HINTS,
    STATUS_PUBLICO_LABELS,
    STATUS_STEPPER_FLOW,
    UPLOAD_STATUS_LABELS,
    cancelReasonLabel,
    cancelReasons,
    damageZoneLabel,
    dataCurta,
    fuelLevelLabel,
    kmLabel,
    moneyLabel,
    osStatusLabel,
    osStatusPublicoLabel,
    prazoRelativo,
} from "./os";

// Listas fechadas de DOMINIO §7 / §2.6, repetidas aqui de propósito: se o domínio mudar, o teste cai.
const DAMAGE_TYPES = ["Scratch", "Dent", "Crack", "Paint", "Missing", "Wear"];
const DAMAGE_SEVERITIES = ["Light", "Medium", "Severe"];
const ATTACHMENT_KINDS = ["Photo", "Video", "Document", "Signature", "ApprovalEvidence", "Invoice", "Other"];
const ATTACHMENT_STAGES = ["CheckIn", "Diagnosis", "Execution", "Delivery", "Other"];
const PHOTO_SLOTS = ["FrontLeft", "FrontRight", "RearRight", "RearLeft", "Dashboard", "Front", "Rear", "Left", "Right", "Damage", "Other"];
const UPLOAD_STATUSES = ["Pending", "Uploaded", "Failed"];
const ACCEPTANCE_KINDS = ["CheckIn", "QuoteApproval", "Delivery"];
const ACCEPTANCE_METHODS = ["ScreenSignature", "PublicLink", "ManualEvidence", "ThirdParty", "Refused"];
const CONTACT_CHANNELS = ["Phone", "WhatsApp", "InPerson"];
const CONTACT_RESULTS = ["NoAnswer", "WillThink", "WantsSchedule", "NotInterested", "Other"];
const FISCAL_TYPES = ["None", "NFSe", "NFe", "Cupom"];
const PAYMENT_STATUSES = ["Pending", "Partial", "Paid", "Later", "NotApplicable"];
const NOTE_VISIBILITIES = ["Internal", "Customer"];
const ZONE_CODES = [
    "front_bumper",
    "hood",
    "windshield",
    "roof",
    "door_fl",
    "door_fr",
    "door_rl",
    "door_rr",
    "fender_fl",
    "fender_fr",
    "quarter_rl",
    "quarter_rr",
    "trunk",
    "rear_bumper",
    "glass_left",
    "glass_right",
    "mirrors",
    "wheels",
];

function esperaCobertura(mapa: Record<string, string>, valores: string[], nome: string) {
    expect(Object.keys(mapa).sort(), `${nome}: chaves`).toEqual([...valores].sort());
    for (const valor of valores) expect(mapa[valor], `${nome}.${valor}`).toBeTruthy();
}

describe("rótulos dos enums do módulo os", () => {
    it("cobre todos os valores de DOMINIO §7", () => {
        esperaCobertura(DAMAGE_TYPE_LABELS, DAMAGE_TYPES, "DamageType");
        esperaCobertura(DAMAGE_SEVERITY_LABELS, DAMAGE_SEVERITIES, "DamageSeverity");
        esperaCobertura(ATTACHMENT_KIND_LABELS, ATTACHMENT_KINDS, "AttachmentKind");
        esperaCobertura(ATTACHMENT_STAGE_LABELS, ATTACHMENT_STAGES, "AttachmentStage");
        esperaCobertura(PHOTO_SLOT_LABELS, PHOTO_SLOTS, "PhotoSlot");
        esperaCobertura(UPLOAD_STATUS_LABELS, UPLOAD_STATUSES, "UploadStatus");
        esperaCobertura(ACCEPTANCE_KIND_LABELS, ACCEPTANCE_KINDS, "AcceptanceKind");
        esperaCobertura(ACCEPTANCE_METHOD_LABELS, ACCEPTANCE_METHODS, "AcceptanceMethod");
        esperaCobertura(CONTACT_CHANNEL_LABELS, CONTACT_CHANNELS, "ContactChannel");
        esperaCobertura(CONTACT_RESULT_LABELS, CONTACT_RESULTS, "ContactResult");
        esperaCobertura(FISCAL_DOCUMENT_TYPE_LABELS, FISCAL_TYPES, "FiscalDocumentType");
        esperaCobertura(PAYMENT_STATUS_LABELS, PAYMENT_STATUSES, "PaymentStatus");
        esperaCobertura(NOTE_VISIBILITY_LABELS, NOTE_VISIBILITIES, "NoteVisibility");
    });

    it("tem rótulo e dica pública para todo status da OS", () => {
        for (const status of SERVICE_ORDER_STATUSES) {
            expect(STATUS_PUBLICO_LABELS[status], status).toBeTruthy();
            expect(STATUS_PUBLICO_HINTS[status], status).toBeTruthy();
            expect(osStatusLabel(status)).toBeTruthy();
            expect(osStatusPublicoLabel(status)).toBe(STATUS_PUBLICO_LABELS[status]);
        }
    });

    it("o fluxo do stepper usa só status válidos, do recebimento à entrega", () => {
        expect(STATUS_STEPPER_FLOW[0]).toBe("CheckedIn");
        expect(STATUS_STEPPER_FLOW[STATUS_STEPPER_FLOW.length - 1]).toBe("Delivered");
        for (const status of STATUS_STEPPER_FLOW) expect(SERVICE_ORDER_STATUSES).toContain(status);
        // Sem repetição: o stepper não pode desenhar o mesmo passo duas vezes.
        expect(new Set(STATUS_STEPPER_FLOW).size).toBe(STATUS_STEPPER_FLOW.length);
    });
});

describe("zonas de avaria", () => {
    it("são exatamente as 18 do domínio", () => {
        expect(DAMAGE_ZONES).toHaveLength(18);
        expect(DAMAGE_ZONES.map((z) => z.code).sort()).toEqual([...ZONE_CODES].sort());
    });

    it("cada zona tem rótulo em pt-BR e caixa dentro do SVG", () => {
        for (const zona of DAMAGE_ZONES) {
            expect(zona.label.length, zona.code).toBeGreaterThan(2);
            expect(zona.x).toBeGreaterThanOrEqual(0);
            expect(zona.y).toBeGreaterThanOrEqual(0);
            expect(zona.x + zona.w).toBeLessThanOrEqual(100);
            expect(zona.y + zona.h).toBeLessThanOrEqual(100);
        }
    });

    it("traduz o código e devolve o próprio código quando é desconhecido", () => {
        expect(damageZoneLabel("hood")).toBe("Capô");
        expect(damageZoneLabel("asa_delta")).toBe("asa_delta");
    });
});

describe("combustível 0–8 com 5 chips", () => {
    it("tem os 5 chips de PLANO §6.5", () => {
        expect(FUEL_LEVEL_CHIPS.map((c) => c.value)).toEqual([0, 2, 4, 6, 8]);
        expect(FUEL_LEVEL_CHIPS.map((c) => c.label)).toEqual(["Reserva", "1/4", "1/2", "3/4", "Cheio"]);
    });

    it("rotula valores fora dos chips em oitavos e aguenta nulo", () => {
        expect(fuelLevelLabel(4)).toBe("1/2");
        expect(fuelLevelLabel(3)).toBe("3/8");
        expect(fuelLevelLabel(7)).toBe("7/8");
        expect(fuelLevelLabel(null)).toBe("—");
        expect(fuelLevelLabel(99)).toBe("Cheio");
        expect(fuelLevelLabel(-3)).toBe("Reserva");
    });
});

describe("motivos de cancelamento", () => {
    it("dá motivos específicos por status e cai no padrão fora deles", () => {
        expect(cancelReasons("Contact").map((m) => m.id)).toEqual(["sem_retorno", "nao_quer", "outro"]);
        expect(cancelReasons("Scheduled").map((m) => m.id)).toContain("no_show");
        expect(cancelReasons("QuoteSent").map((m) => m.id)).toContain("recusa_total");
        expect(cancelReasons("InProgress").map((m) => m.id)).toContain("cliente_desistiu");
    });

    it("traduz o motivo gravado e não esconde código desconhecido", () => {
        expect(cancelReasonLabel("no_show")).toBe("Não compareceu");
        expect(cancelReasonLabel("motivo_novo")).toBe("motivo_novo");
        expect(cancelReasonLabel(null)).toBe("—");
    });
});

describe("formatadores", () => {
    it("km e dinheiro em pt-BR, nulo vira travessão", () => {
        expect(kmLabel(146900)).toBe("146.900 km");
        expect(kmLabel(0)).toBe("0 km");
        expect(kmLabel(null)).toBe("—");
        expect(moneyLabel(1289.9).replace(/ /g, " ")).toBe("R$ 1.289,90");
        expect(moneyLabel(null)).toBe("—");
    });

    it("datas inválidas não quebram a tela", () => {
        expect(dataCurta(null)).toBe("—");
        expect(dataCurta("não é data")).toBe("—");
        expect(dataCurta("2026-12-06T14:03:00Z")).toMatch(/\d{2}\/\d{2}\/2026/);
    });

    it("prazo relativo fala como a oficina fala", () => {
        const agora = new Date("2026-12-06T12:00:00Z");
        expect(prazoRelativo("2026-12-06T12:30:00Z", agora)).toBe("em 30 min");
        expect(prazoRelativo("2026-12-06T11:30:00Z", agora)).toBe("há 30 min");
        expect(prazoRelativo("2026-12-06T15:00:00Z", agora)).toBe("em 3 h");
        expect(prazoRelativo("2026-12-08T12:00:00Z", agora)).toBe("em 2 dias");
        expect(prazoRelativo("2026-12-05T12:00:00Z", agora)).toBe("há 1 dia");
        expect(prazoRelativo(null, agora)).toBe("sem prazo");
    });
});

describe("slots de foto do check-in", () => {
    it("são 5 guias, todas com rótulo", () => {
        expect(CHECKIN_PHOTO_SLOTS).toHaveLength(5);
        for (const slot of CHECKIN_PHOTO_SLOTS) expect(PHOTO_SLOT_LABELS[slot]).toBeTruthy();
    });

    it("são os quatro CANTOS mais o painel, e não as quatro fotos retas", () => {
        // Geometria, não estética: quatro cantos cobrem os quatro lados E as duas pontas; quatro
        // retas deixam os cantos de fora, que é onde mora o amassado de estacionamento.
        expect(CHECKIN_PHOTO_SLOTS).toEqual(["FrontLeft", "FrontRight", "RearRight", "RearLeft", "Dashboard"]);
        expect(CHECKIN_PHOTO_SLOTS).not.toContain("Front");
        expect(CHECKIN_PHOTO_SLOTS).not.toContain("Damage");
    });

    it("a ordem é a volta ao redor do carro, em sentido único", () => {
        // Quem está com o celular na mão anda em volta UMA vez, sem voltar atrás; o painel fica no
        // fim, que é quando a pessoa entra no carro para ver o km.
        const voltaCompleta = ["FrontLeft", "FrontRight", "RearRight", "RearLeft"];
        expect(CHECKIN_PHOTO_SLOTS.slice(0, 4)).toEqual(voltaCompleta);
        expect(CHECKIN_PHOTO_SLOTS[CHECKIN_PHOTO_SLOTS.length - 1]).toBe("Dashboard");
    });

    it("as retas continuam existindo, para as fotos já gravadas", () => {
        // Tirar `Front`/`Rear`/`Left`/`Right` do tipo quebraria a leitura das fotos antigas: o slot
        // é gravado como TEXTO no banco.
        for (const reta of ["Front", "Rear", "Left", "Right"] as const) expect(PHOTO_SLOT_LABELS[reta]).toBeTruthy();
    });
});
