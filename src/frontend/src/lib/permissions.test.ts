// TST-06: permissions.ts espelha a matriz de REQUISITOS §3.
import { describe, expect, it } from "vitest";
import { USER_ROLES } from "@/lib/api/types";
import { PERMISSION_KEYS, PERMISSOES, can, canAny, flagsFromParametros, isOwnOnly, isReadOnly, permissionFlag, permissionMode } from "./permissions";

describe("permissions", () => {
    it("tem todas as chaves da matriz com os 8 papéis", () => {
        expect(PERMISSION_KEYS.length).toBeGreaterThanOrEqual(70);
        for (const key of PERMISSION_KEYS) {
            for (const role of USER_ROLES) expect(PERMISSOES[key][role]).toBeDefined();
        }
    });

    it("✓ e — da matriz", () => {
        expect(can("Owner", "configuracoes.modulos")).toBe(true);
        expect(can("Manager", "configuracoes.modulos")).toBe(false);
        expect(can("Receptionist", "os.criar")).toBe(true);
        expect(can("MechanicAssistant", "os.criar")).toBe(false);
        expect(can("Finance", "financeiro.ver")).toBe(true);
        expect(can("Stock", "financeiro.ver")).toBe(false);
        expect(can("Stock", "estoque.movimentar")).toBe(true);
        expect(can("Sales", "relatorios.gerencial")).toBe(true);
        expect(can("Receptionist", "relatorios.gerencial")).toBe(false);
        expect(can("Mechanic", "clientes.editar")).toBe(false);
        expect(can("Finance", "agenda.ver")).toBe(false);
        expect(can("Stock", "agenda.ver")).toBe(false);
    });

    it("p = só o próprio", () => {
        expect(permissionMode("Mechanic", "os.ver")).toBe("own");
        expect(isOwnOnly("Mechanic", "os.ver")).toBe(true);
        expect(can("Mechanic", "os.ver")).toBe(true);
        expect(can("Mechanic", "os.ver", { isOwnRecord: true })).toBe(true);
        expect(can("Mechanic", "os.ver", { isOwnRecord: false })).toBe(false);
        expect(can("MechanicAssistant", "execucao.apontar", { isOwnRecord: false })).toBe(false);
        expect(can("Mechanic", "execucao.marcar_pronto")).toBe(true);
        expect(can("MechanicAssistant", "execucao.marcar_pronto")).toBe(false);
    });

    it("L = leitura", () => {
        expect(permissionMode("Stock", "clientes.ver")).toBe("read");
        expect(isReadOnly("Stock", "clientes.ver")).toBe(true);
        expect(can("Stock", "clientes.ver")).toBe(true);
        expect(can("Stock", "clientes.ver", { needsWrite: true })).toBe(false);
        expect(can("Finance", "os.ver")).toBe(true);
        expect(isReadOnly("Owner", "clientes.ver")).toBe(false);
    });

    it("f = depende de flag (com padrões de DOMINIO §2.2)", () => {
        expect(permissionFlag("orcamento.enviar")).toBe("MechanicCanSendQuote");
        expect(permissionFlag("os.entregar")).toBe("MechanicCanDeliver");
        expect(permissionFlag("clientes.telefone_completo")).toBe("MechanicSeesCustomerPhone");
        expect(permissionFlag("os.criar")).toBeUndefined();
        // padrões: MechanicCanSendQuote=true, MechanicCanDeliver=false, MechanicSeesCustomerPhone=true
        expect(can("Mechanic", "orcamento.enviar")).toBe(true);
        expect(can("Mechanic", "os.entregar")).toBe(false);
        expect(can("Mechanic", "clientes.telefone_completo")).toBe(true);
        expect(can("MechanicAssistant", "clientes.telefone_completo")).toBe(true);
        // flags do tenant
        expect(can("Mechanic", "orcamento.enviar", { flags: { MechanicCanSendQuote: false } })).toBe(false);
        expect(can("Mechanic", "os.entregar", { flags: { MechanicCanDeliver: true } })).toBe(true);
        expect(can("Mechanic", "clientes.telefone_completo", { flags: { MechanicSeesCustomerPhone: false } })).toBe(false);
        // auxiliar nunca envia orçamento, mesmo com flag
        expect(can("MechanicAssistant", "orcamento.enviar", { flags: { MechanicCanSendQuote: true } })).toBe(false);
    });

    it("chave desconhecida e papel nulo negam", () => {
        expect(can("Owner", "inexistente.acao")).toBe(false);
        expect(can(null, "os.ver")).toBe(false);
        expect(permissionMode(undefined, "os.ver")).toBe("none");
    });

    it("canAny e flags a partir dos parâmetros", () => {
        expect(canAny("Receptionist", ["mensagens.regras", "mensagens.templates"])).toBe(true);
        expect(canAny("Sales", ["mensagens.regras", "mensagens.templates"])).toBe(false);
        expect(flagsFromParametros({ mechanicCanDeliver: true })).toEqual({
            MechanicSeesCustomerPhone: true,
            MechanicCanDeliver: true,
            MechanicCanSendQuote: true,
        });
        expect(flagsFromParametros(null).MechanicCanDeliver).toBe(false);
    });
});
