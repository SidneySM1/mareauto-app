// TESTE DE RENDER do pagamento com cobrança PIX (FIN-09).
//
// POR QUE ELE EXISTE: na onda passada a tela de Lembretes subiu EM BRANCO porque um componente
// LANÇAVA ao montar, e nenhum teste de rótulo pegou. Aqui o risco é o mesmo e o preço é maior: é a
// tela do balcão, com o cliente esperando para pagar.
//
// O que fica travado:
//   · o painel monta nos quatro estados (sem cobrança, pendente, pago, vencida);
//   · o formulário de pagamento monta COM e SEM intermediário configurado — e o seletor de modo só
//     aparece quando há intermediário, que é o pedido do dono ("tem que estar configurado um dos 2,
//     aí vai aparecer a opção");
//   · o QR em PNG base64 do Asaas aparece como imagem (o nosso SVG é outro caminho de código).
import { StrictMode } from "react";
import { QueryClient, QueryClientProvider } from "@tanstack/react-query";
import { renderToStaticMarkup } from "react-dom/server";
import { MemoryRouter } from "react-router";
import { describe, expect, it } from "vitest";
import type { Cobranca, FinanceiroDaOs } from "@/lib/api/financeiro";
import type { PaymentMethod } from "@/lib/api/types";
import { AuthProvider } from "@/lib/auth";
import { ChargePanel } from "./charge-panel";
import { PaymentForm } from "./payment-form";

function render(elemento: React.ReactElement) {
    const client = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    return renderToStaticMarkup(
        <StrictMode>
            <QueryClientProvider client={client}>
                <MemoryRouter>
                    <AuthProvider>{elemento}</AuthProvider>
                </MemoryRouter>
            </QueryClientProvider>
        </StrictMode>,
    );
}

const MEIOS: PaymentMethod[] = ["Pix", "Credit", "Boleto"];

const cobranca: Cobranca = {
    id: "cob-1",
    provedor: "Asaas",
    provedorRotulo: "Asaas",
    situacao: "Pending",
    situacaoRotulo: "Esperando pagamento",
    valor: 389.9,
    copiaECola: "00020126580014br.gov.bcb.pix0136chave-aleatoria-de-teste5204000053039865802BR",
    qrImagemBase64: "iVBORw0KGgoAAAANSUhEUg==",
    txId: "OS93",
    expiraEm: "2026-12-07T23:00:00Z",
    pagoEm: null,
    pagamentoId: null,
    metodo: "Pix",
    metodoRotulo: "PIX",
    parcelas: 1,
    checkoutUrl: null,
    valorLiquido: null,
};

const financeiro: FinanceiroDaOs = {
    osId: "os-1",
    numero: 93,
    statusDaOs: "Ready",
    total: 389.9,
    pago: 0,
    saldo: 389.9,
    situacao: "Pending",
    situacaoRotulo: "Em aberto",
    pagamentos: [],
    parcelas: [],
    sinalPercent: 0,
    sinalValor: 0,
    pixCopiaECola: null,
    pixQrSvg: null,
    podePagarDepois: true,
    podeReceber: true,
    maxParcelasCartao: 12,
    comissoes: 0,
    pixProvedor: "Asaas",
    pixAutomatico: true,
    cobranca: null,
    meiosDeCobranca: ["Pix", "Credit", "Boleto"],
    maxParcelasCobranca: 6,
    permiteClienteEscolher: true,
};

describe("ChargePanel", () => {
    it("sem cobrança convida a gerar, com o valor à mostra", () => {
        const html = render(
            <ChargePanel osId="os-1" cobranca={null} valor={389.9} provedorRotulo="Asaas" meios={MEIOS} maxParcelas={6} permiteClienteEscolher podeReceber />,
        );

        expect(html).toContain("Cobrar R$");
        expect(html).toContain("389,90");
        // A promessa que diferencia o intermediário do PIX estático.
        expect(html).toContain("sozinha");
    });

    it("pendente mostra o QR do provedor e o copia-e-cola", () => {
        const html = render(
            <ChargePanel
                osId="os-1"
                cobranca={cobranca}
                valor={389.9}
                provedorRotulo="Asaas"
                meios={MEIOS}
                maxParcelas={6}
                permiteClienteEscolher
                podeReceber
            />,
        );

        expect(html).toContain("data:image/png;base64,");
        expect(html).toContain("00020126580014br.gov.bcb.pix");
        expect(html).toContain("Esperando pagamento");
        // E diz que NÃO precisa registrar à mão (o oposto do rodapé do PIX estático).
        expect(html).toContain("não precisa registrar");
    });

    it("pago mostra a confirmação e não mostra mais QR", () => {
        const html = render(
            <ChargePanel
                osId="os-1"
                cobranca={{ ...cobranca, situacao: "Paid", situacaoRotulo: "Pago", pagoEm: "2026-12-07T22:10:00Z", pagamentoId: "pag-1" }}
                valor={389.9}
                provedorRotulo="Asaas"
                meios={MEIOS}
                maxParcelas={6}
                permiteClienteEscolher
                podeReceber
            />,
        );

        expect(html).toContain("confirmado");
        expect(html).not.toContain("Copiar código PIX");
    });

    it("vencida ou cancelada volta a oferecer outra cobrança", () => {
        const html = render(
            <ChargePanel
                osId="os-1"
                cobranca={{ ...cobranca, situacao: "Expired", situacaoRotulo: "QR vencido" }}
                valor={389.9}
                provedorRotulo="Asaas"
                meios={MEIOS}
                maxParcelas={6}
                permiteClienteEscolher
                podeReceber
            />,
        );

        expect(html).toContain("Cobrar R$");
        expect(html).toContain("qr vencido");
    });

    it("sem permissão de receber o botão fica desabilitado", () => {
        const html = render(
            <ChargePanel
                osId="os-1"
                cobranca={null}
                valor={389.9}
                provedorRotulo="Asaas"
                meios={MEIOS}
                maxParcelas={6}
                permiteClienteEscolher
                podeReceber={false}
            />,
        );

        expect(html).toContain("disabled");
    });

    it("cartão não mostra QR nenhum — só o link da página do provedor", () => {
        const html = render(
            <ChargePanel
                osId="os-1"
                cobranca={{
                    ...cobranca,
                    metodo: "Credit",
                    metodoRotulo: "Cartão de crédito",
                    parcelas: 3,
                    copiaECola: null,
                    qrImagemBase64: null,
                    checkoutUrl: "https://checkout.stripe.com/c/pay/cs_1",
                }}
                valor={389.9}
                provedorRotulo="Stripe"
                meios={MEIOS}
                maxParcelas={6}
                permiteClienteEscolher
                podeReceber
            />,
        );

        expect(html).toContain("Abrir página de pagamento");
        expect(html).toContain("https://checkout.stripe.com/c/pay/cs_1");
        expect(html).toContain("em 3×");
        // A frase que explica por que não tem campo de cartão aqui.
        expect(html).toContain("nunca vê o número");
        expect(html).not.toContain("data:image/png;base64,");
    });

    it("boleto mostra a linha digitável para copiar e avisa do prazo", () => {
        const html = render(
            <ChargePanel
                osId="os-1"
                cobranca={{
                    ...cobranca,
                    metodo: "Boleto",
                    metodoRotulo: "Boleto",
                    copiaECola: "34191790010104351004791020150008291070026000",
                    qrImagemBase64: null,
                    checkoutUrl: "https://sandbox.asaas.com/i/pay_1",
                }}
                valor={389.9}
                provedorRotulo="Asaas"
                meios={MEIOS}
                maxParcelas={6}
                permiteClienteEscolher
                podeReceber
            />,
        );

        expect(html).toContain("34191790010104351004791020150008291070026000");
        expect(html).toContain("Copiar linha digitável");
        // Boleto não serve para liberar o carro agora, e a tela diz isso.
        expect(html).toContain("3 dias úteis");
    });

    it("link aberto diz que o cliente escolhe como pagar", () => {
        const html = render(
            <ChargePanel
                osId="os-1"
                cobranca={{
                    ...cobranca,
                    metodo: null,
                    metodoRotulo: "O cliente escolhe",
                    copiaECola: null,
                    qrImagemBase64: null,
                    checkoutUrl: "https://checkout.stripe.com/c/pay/cs_2",
                }}
                valor={389.9}
                provedorRotulo="Stripe"
                meios={MEIOS}
                maxParcelas={6}
                permiteClienteEscolher
                podeReceber
            />,
        );

        expect(html).toContain("o cliente escolhe como pagar");
    });

    it("oferece os meios habilitados e esconde os desligados", () => {
        const html = render(
            <ChargePanel
                osId="os-1"
                cobranca={null}
                valor={389.9}
                provedorRotulo="Asaas"
                meios={["Pix"]}
                maxParcelas={6}
                permiteClienteEscolher={false}
                podeReceber
            />,
        );

        expect(html).toContain("Gera o QR na hora");
        // Cartão e boleto desligados em Integrações não aparecem no balcão.
        expect(html).not.toContain("Cartão de crédito");
        expect(html).not.toContain("Boleto");
        expect(html).not.toContain("O cliente escolhe");
    });

    it("parcelas só aparecem no cartão", () => {
        const semCartao = render(
            <ChargePanel
                osId="os-1"
                cobranca={null}
                valor={389.9}
                provedorRotulo="Asaas"
                meios={["Pix"]}
                maxParcelas={6}
                permiteClienteEscolher={false}
                podeReceber
            />,
        );
        const comCartao = render(
            <ChargePanel
                osId="os-1"
                cobranca={null}
                valor={389.9}
                provedorRotulo="Asaas"
                meios={["Credit"]}
                maxParcelas={6}
                permiteClienteEscolher={false}
                podeReceber
            />,
        );

        expect(semCartao).not.toContain("Parcelas");
        expect(comCartao).toContain("Parcelas");
    });

    it("pago no cartão mostra o meio, as parcelas e o líquido do provedor", () => {
        const html = render(
            <ChargePanel
                osId="os-1"
                cobranca={{
                    ...cobranca,
                    situacao: "Paid",
                    situacaoRotulo: "Pago",
                    metodo: "Credit",
                    metodoRotulo: "Cartão de crédito",
                    parcelas: 3,
                    valorLiquido: 376.43,
                    pagamentoId: "pag-1",
                }}
                valor={389.9}
                provedorRotulo="Asaas"
                meios={MEIOS}
                maxParcelas={6}
                permiteClienteEscolher
                podeReceber
            />,
        );

        expect(html).toContain("Cartão de crédito");
        expect(html).toContain("em 3×");
        // A tarifa do provedor é o que separa o bruto da OS do que cai na conta.
        expect(html).toContain("376,43");
    });
});

describe("PaymentForm com PIX", () => {
    it("com intermediário configurado oferece cobrar ou registrar", () => {
        const html = render(<PaymentForm dados={financeiro} />);

        expect(html).toContain("Cobrar pelo Asaas");
        expect(html).toContain("Já recebi");
    });

    it("sem intermediário não mostra o seletor de modo e vai direto ao registro", () => {
        const html = render(<PaymentForm dados={{ ...financeiro, pixAutomatico: false, pixProvedor: "Static" }} />);

        expect(html).not.toContain("Cobrar pelo");
        expect(html).toContain("Registrar pagamento");
        // O comprovante opcional é do caminho de registro — é o "pagamento externo" do pedido.
        expect(html).toContain("Comprovante (opcional)");
    });

    it("reabre a cobrança que já está aberta em vez de oferecer outra", () => {
        const html = render(<PaymentForm dados={{ ...financeiro, cobranca }} />);

        expect(html).toContain("Esperando pagamento");
        expect(html).not.toContain("Cobrar R$");
    });
});
