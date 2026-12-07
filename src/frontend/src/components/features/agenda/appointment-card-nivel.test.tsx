// Selo de prioridade do nível no card da agenda (NIVEIS §1.4).
//
// TESTE DE RENDER: o componente é realmente renderizado com `renderToStaticMarkup` (a suíte roda em
// Node, sem DOM) e o HTML é inspecionado. O que ele trava: o selo aparece SÓ quando houve disputa de
// faixa e o nível deu prioridade — com o módulo desligado (`prioridadeNivel: 0`) a agenda fica
// exatamente como está hoje, sem selo nenhum.
import { renderToStaticMarkup } from "react-dom/server";
import { describe, expect, it } from "vitest";
import type { Agendamento } from "@/lib/api/agenda";
import { AppointmentCard } from "./appointment-card";

const html = (node: React.ReactNode) => renderToStaticMarkup(node);

function agendamento(prioridadeNivel: number): Agendamento {
    return {
        id: "a-1",
        data: "2026-12-15",
        inicio: "09:00",
        fim: "10:00",
        minutos: 60,
        status: "Scheduled",
        statusRotulo: "A confirmar",
        cliente: {
            id: "c-1",
            nome: "Sidney Mota",
            telefone: "5585999990000",
            telefoneMascarado: "(85) 9****-0000",
            temWhatsApp: true,
            cadastrado: true,
        },
        veiculo: null,
        servicos: [],
        mecanico: null,
        baia: null,
        osId: null,
        osNumero: null,
        osStatus: null,
        podeDarEntrada: true,
        motivo: "Revisão",
        origem: "Phone",
        origemRotulo: "Telefone",
        observacao: null,
        confirmadoEm: null,
        chegouEm: null,
        motivoCancelamento: null,
        rowVersion: null,
        pedidoPublico: false,
        veiculoInformado: null,
        prioridadeNivel,
    };
}

describe("prioridade do nível no card da agenda", () => {
    it("sem prioridade (módulo desligado) não mostra selo nenhum", () => {
        const saida = html(<AppointmentCard agendamento={agendamento(0)} />);

        expect(saida).toContain("Sidney Mota");
        expect(saida).not.toContain("Prioridade");
    });

    it("com prioridade mostra o selo que explica a ordem", () => {
        const saida = html(<AppointmentCard agendamento={agendamento(2)} />);

        expect(saida).toContain("Prioridade do nível");
    });

    it("na grade estreita o selo encurta em vez de desaparecer", () => {
        const saida = html(<AppointmentCard agendamento={agendamento(2)} compact />);

        expect(saida).toContain("Prior.");
    });
});
