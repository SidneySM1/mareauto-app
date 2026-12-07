// Este arquivo existe por causa de UMA falha que já aconteceu e não acende luz nenhuma: o módulo
// exporta `<modulo>PublicRoutes` em `pages/<modulo>/routes.tsx`, o integrador esquece de somar em
// `MODULE_PUBLIC_ROUTES` no `main.tsx`, e a rota simplesmente NÃO EXISTE. Compila, os testes do
// módulo passam, o `vite build` passa... e o cliente que recebe o link pelo WhatsApp cai na página
// de "não encontrado". Foi assim com `/p/agendar/:token` (AGE-06).
//
// Em vez de testar um módulo, este teste lê os arquivos como TEXTO e cobra todos: todo
// `export const …Routes` de `pages/*/routes.tsx` tem que estar importado e espalhado no `main.tsx`.
//
// Texto via `?raw` do Vite (e `import.meta.glob`), e não `node:fs`: `tsconfig.app.json` não liga os
// tipos do Node — a mesma razão documentada em `lib/pwa.test.ts`. Ler em vez de importar o módulo é
// de propósito: importar o `main.tsx` executaria `createRoot`, e a suíte roda em Node, sem DOM.
import { describe, expect, it } from "vitest";
import MAIN from "./main.tsx?raw";

const ROUTES = import.meta.glob("./pages/*/routes.tsx", { query: "?raw", import: "default", eager: true }) as Record<string, string>;

interface ExportDeRotas {
    modulo: string;
    nome: string;
    publica: boolean;
}

/** Nomes exportados por cada `pages/<modulo>/routes.tsx` (ex.: `agendaRoutes`, `agendaPublicRoutes`). */
function exportsDeRotas(): ExportDeRotas[] {
    const achados: ExportDeRotas[] = [];

    for (const [caminho, texto] of Object.entries(ROUTES)) {
        const partes = caminho.split("/");
        const modulo = partes[partes.length - 2] ?? caminho;
        for (const m of texto.matchAll(/export const (\w+?(?:Public)?Routes)\s*:/g))
            achados.push({ modulo, nome: m[1], publica: m[1].endsWith("PublicRoutes") });
    }

    return achados;
}

describe("main.tsx — registro das rotas dos módulos", () => {
    const exportados = exportsDeRotas();

    it("encontra os routes.tsx dos módulos (se isto zerar, o teste virou decoração)", () => {
        expect(exportados.length).toBeGreaterThan(20);
        expect(exportados.some((e) => e.nome === "agendaPublicRoutes")).toBe(true);
    });

    it.each(exportados)("importa e espalha `$nome` ($modulo)", ({ nome }) => {
        expect(MAIN, `${nome} não é importado em main.tsx`).toContain(nome);
        expect(MAIN, `${nome} é importado mas nunca espalhado (...${nome})`).toContain(`...${nome},`);
    });

    it("as rotas públicas ficam em MODULE_PUBLIC_ROUTES, FORA do AppLayout", () => {
        const bloco = MAIN.match(/const MODULE_PUBLIC_ROUTES[^=]*=\s*\[(?<miolo>[\s\S]*?)\];/)?.groups?.miolo ?? "";
        expect(bloco).not.toBe("");

        for (const { nome } of exportados.filter((e) => e.publica))
            expect(bloco, `${nome} precisa estar em MODULE_PUBLIC_ROUTES (sem sessão, sem menu)`).toContain(`...${nome},`);
    });

    it("rotas públicas não entram em MODULE_ROUTES (lá dentro exigiriam sessão)", () => {
        const bloco = MAIN.match(/const MODULE_ROUTES[^=]*=\s*\[(?<miolo>[\s\S]*?)\];/)?.groups?.miolo ?? "";
        expect(bloco).not.toBe("");

        for (const { nome } of exportados.filter((e) => e.publica)) expect(bloco).not.toContain(`...${nome},`);
    });
});
