// A tarja do papel ao lado do nome. Existe porque o demo passou a usar nomes de gente ("João
// Victor Alves" no lugar de "Mecânico Demo"), e o nome de papel, apesar de feio, carregava uma
// informação real: quem é quem. Numa conferência de comissão mecânico e auxiliar aparecem na mesma
// lista, e sem a tarja não há como distinguir.
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import { RoleBadge } from "@/components/shared/role-badge";
import { USER_ROLES } from "@/lib/api/types";

const render = (e: React.ReactElement) => renderToStaticMarkup(e);

describe("RoleBadge", () => {
    it("mostra o rótulo pt-BR do papel", () => {
        expect(render(<RoleBadge papel="Mechanic" />)).toContain("Mecânico");
        expect(render(<RoleBadge papel="MechanicAssistant" />)).toContain("Auxiliar");
    });

    it("prefere o rótulo que o backend mandou", () => {
        // Quem tem `papelRotulo` na resposta não deve depender do mapa do front: um dia os dois
        // divergem, e a verdade é a do servidor.
        expect(render(<RoleBadge papel="Mechanic" rotulo="Mecânico chefe" />)).toContain("Mecânico chefe");
    });

    it("sem papel devolve NADA, e não uma tarja vazia", () => {
        // É o que permite usar sem `{papel && …}` na linha da lista.
        expect(render(<RoleBadge papel={null} />)).toBe("");
        expect(render(<RoleBadge papel={undefined} />)).toBe("");
    });

    it("todo papel tem cor — nenhum cai no genérico por esquecimento", () => {
        for (const papel of USER_ROLES) {
            const html = render(<RoleBadge papel={papel} />);
            expect(html, papel).not.toBe("");
            expect(html, papel).toContain("span");
        }
    });

    it("cor é por FAMÍLIA de papel: mecânico e auxiliar saem iguais", () => {
        // Oito cores viram confete e param de significar. Quem decide junto aparece junto.
        const classe = (html: string) => /class="([^"]*)"/.exec(html)?.[1] ?? "";

        expect(classe(render(<RoleBadge papel="Mechanic" />))).toBe(classe(render(<RoleBadge papel="MechanicAssistant" />)));
        expect(classe(render(<RoleBadge papel="Owner" />))).toBe(classe(render(<RoleBadge papel="Manager" />)));
        expect(classe(render(<RoleBadge papel="Receptionist" />))).toBe(classe(render(<RoleBadge papel="Sales" />)));
        // E famílias diferentes NÃO saem iguais, senão a cor não informa nada.
        expect(classe(render(<RoleBadge papel="Mechanic" />))).not.toBe(classe(render(<RoleBadge papel="Receptionist" />)));
    });
});
