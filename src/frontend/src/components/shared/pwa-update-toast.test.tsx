// TESTE DE RENDER do aviso de versão nova. Mesmo motivo do `pwa-install.test.tsx`: tela em branco
// não aparece em teste de rótulo, só em teste que monta a árvore.
import { StrictMode } from "react";
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import {
    AvisoDeNovaVersao,
    DESCRICAO_NOVA_VERSAO,
    PwaUpdateToast,
    ROTULO_ADIAR,
    ROTULO_ATUALIZAR,
    TITULO_NOVA_VERSAO,
} from "@/components/shared/pwa-update-toast";

const render = (elemento: React.ReactElement) => renderToStaticMarkup(<StrictMode>{elemento}</StrictMode>);

describe("AvisoDeNovaVersao", () => {
    it("oferece Atualizar agora e uma saída", () => {
        const html = render(<AvisoDeNovaVersao aoAtualizar={() => {}} aoFechar={() => {}} />);

        expect(html).toContain(TITULO_NOVA_VERSAO);
        expect(html).toContain(ROTULO_ATUALIZAR);
        expect(html).toContain(ROTULO_ADIAR);
    });

    // O texto é a promessa do desenho: a troca só acontece quando o usuário mandar. O mecânico
    // pode estar no meio de um check-in com seis fotos tiradas e nada gravado.
    it("promete que nada se perde até o toque", () => {
        expect(DESCRICAO_NOVA_VERSAO).toContain("Nada do que está na tela se perde");
        expect(render(<AvisoDeNovaVersao aoAtualizar={() => {}} aoFechar={() => {}} />)).toContain(DESCRICAO_NOVA_VERSAO);
    });
});

describe("PwaUpdateToast", () => {
    it("monta sem lançar e não desenha nada por si — é só um ouvinte", () => {
        expect(render(<PwaUpdateToast />)).toBe("");
    });
});
