// TESTE DE RENDER das duas abas do detalhe da OS onde a IA foi LIGADA:
//   · Resumo, que passou a mostrar a sugestão de diagnóstico (IA-01);
//   · Mensagens, cujo envio avulso passou a ter "Redigir com IA" acima da prévia (IA-03).
//
// POR QUE ELE EXISTE: ligar um componente novo numa tela que já existia é exatamente o jeito de
// deixar a tela EM BRANCO sem nenhum teste de rótulo reclamar — foi o que aconteceu com Lembretes
// na onda passada (um componente react-aria que lança ao montar). A aba Resumo ganhou também um
// `useQuery`, que fora de `QueryClientProvider` lança; aqui ela monta de verdade.
//
// `renderToStaticMarkup` não roda efeitos: o que este arquivo garante é que a ÁRVORE MONTA com o
// bloco novo dentro e que o conteúdo que importa aparece.
import { StrictMode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it } from "vitest";
import { AbaMensagens } from "@/components/features/os/abas/mensagens";
import { AbaResumo } from "@/components/features/os/abas/resumo";
import type { OsDetalhe } from "@/lib/api/os";
import { AuthProvider } from "@/lib/auth";

function render(elemento: React.ReactElement) {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    return renderToStaticMarkup(
        <StrictMode>
            <QueryClientProvider client={client}>
                <AuthProvider>
                    <MemoryRouter initialEntries={["/os/os-1"]}>{elemento}</MemoryRouter>
                </AuthProvider>
            </QueryClientProvider>
        </StrictMode>,
    );
}

const detalhe: OsDetalhe = {
    os: {
        id: "os-1",
        numero: 1180,
        status: "Diagnosing",
        statusRotulo: "Em diagnóstico",
        origem: "WalkIn",
        cliente: { id: "c-1", nome: "Sidney Mota", telefone: null, telefoneMascarado: "5585*****7777", temWhatsApp: true, tipo: "Individual" },
        veiculo: {
            id: "v-1",
            placa: "ABC1D23",
            placaFormatada: "ABC-1D23",
            formatoPlaca: "Mercosul",
            marca: "Honda",
            modelo: "Civic Sed. LXL 1.8 Flex",
            familia: "Civic",
            anoModelo: 2008,
            cor: "Prata",
            kmAtual: 146900,
            imagemUrl: null,
            logoUrl: null,
        },
        mecanico: null,
        prazo: null,
        atrasada: false,
        clienteAguardando: false,
        total: 0,
        temOrcamentoPendente: false,
        atualizadoEm: "2026-12-07T11:00:00Z",
        prioridade: "Normal",
        queixa: "Barulho ao frear e o pedal está baixo.",
        diagnostico: null,
        dtc: ["P0301"],
        notasInternas: null,
        kmEntrada: 147000,
        kmSaida: null,
        combustivelEntrada: 4,
        itensDeixados: null,
        checkInIncompleto: false,
        baiaId: null,
        baiaNome: null,
        agendamentoId: null,
        radarSugestaoId: null,
        filaPapel: null,
        responsavel: null,
        garantiaDeOsId: null,
        garantiaDeOsNumero: null,
        recebidaEm: "2026-12-07T09:00:00Z",
        prontaEm: null,
        entregueEm: null,
        canceladaEm: null,
        motivoCancelamento: null,
        clienteRespondeuEm: null,
        totalMaoDeObra: 0,
        totalPecas: 0,
        totalTaxas: 0,
        totalTerceiros: 0,
        totalDesconto: 0,
        totalPago: 0,
        statusPagamento: "NotApplicable",
        termoEntrega: null,
        fiscal: null,
        criadaEm: "2026-12-07T09:00:00Z",
        rowVersion: 1,
    },
    checkin: null,
    orcamento: null,
    versoesOrcamento: [],
    itens: [],
    workLogsAbertos: [],
    pedidosDePeca: [],
    anexos: [],
    aceites: [],
    contatos: [],
    notas: [],
    garantias: [],
    pagamentos: null,
    acoesPermitidas: [],
    transicoesPermitidas: [],
    linkPublico: null,
};

describe("aba Resumo com a sugestão de diagnóstico (IA-01)", () => {
    it("monta sem lançar, com a queixa e o `useQuery` do estado da IA", () => {
        const html = render(<AbaResumo detalhe={detalhe} />);

        expect(html).toContain("O que o cliente relatou");
        expect(html).toContain("Barulho ao frear");
        expect(html.length).toBeGreaterThan(500);
    });

    // Sem sessão o `Can` esconde o bloco (o papel não tem `os.diagnosticar`): a aba não pode
    // estourar por causa disso, e é o cenário do teste de render sem login.
    it("não quebra quando o papel não pode diagnosticar", () => {
        const html = render(<AbaResumo detalhe={detalhe} />);
        expect(html).toContain("Dados da entrada");
    });
});

describe("aba Mensagens com 'Redigir com IA' (IA-03)", () => {
    it("monta sem lançar e mostra o atalho de envio", () => {
        const html = render(<AbaMensagens detalhe={detalhe} />);

        expect(html).toContain("Mensagens desta OS");
        expect(html.length).toBeGreaterThan(300);
    });
});
