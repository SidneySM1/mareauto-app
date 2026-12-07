// Rótulos pt-BR do módulo estoque, espelhando `MareAuto.API.Common.Rotulos.Estoque`
// (que por sua vez delega para `EstoqueTextos` na Infrastructure). O integrador re-exporta em
// `src/lib/labels.ts`.
//
// A API já devolve `tipoRotulo`, `statusRotulo`, `quantidadeRotulo` e `previsaoRotulo` prontos.
// Estes rótulos existem porque a tela também monta coisas que NÃO vêm de uma linha da API: as opções
// do seletor de tipo de movimento, os chips das abas, os textos de estado vazio e a prévia do
// inventário antes de salvar.
//
// Prefixos MOVIMENTO_/COMPRA_/ESTOQUE_ de propósito: `STATUS_LABELS` já é nome de meia dúzia de
// constantes no barril de rótulos, e `PART_REQUEST_*` é do módulo `execucao`, que é o dono do pedido
// de peça — aqui só se reaproveita.
import type { PurchaseOrderStatus, StockMovementType } from "@/lib/api/types";

/** Tipos de movimento (EST-01). "Baixa" e não "Saída": é a palavra do balcão. */
export const MOVIMENTO_TIPO_LABELS: Record<StockMovementType, string> = {
    In: "Entrada",
    Out: "Baixa",
    Adjustment: "Ajuste",
    Reservation: "Reserva",
    ReservationRelease: "Liberação de reserva",
    Return: "Devolução",
};

/** Cor do selo por tipo (tokens do Badge; nunca cor literal). */
export const MOVIMENTO_TIPO_COLORS: Record<StockMovementType, "success" | "error" | "warning" | "blue" | "gray"> = {
    In: "success",
    Out: "error",
    Adjustment: "warning",
    Reservation: "blue",
    ReservationRelease: "gray",
    Return: "success",
};

/** Sinal exibido antes da quantidade no extrato ("+3 un.", "−1 L"). */
export const MOVIMENTO_TIPO_SINAL: Record<StockMovementType, "+" | "−" | "±"> = {
    In: "+",
    Out: "−",
    Adjustment: "±",
    Reservation: "+",
    ReservationRelease: "−",
    Return: "+",
};

/**
 * Tipos que o lançamento manual aceita (API §17). Reserva e liberação ficam de fora: nascem de
 * pedido de peça do pátio, nunca de digitação — e o servidor recusa se forem enviados.
 */
export const MOVIMENTO_TIPOS_MANUAIS: StockMovementType[] = ["In", "Out", "Adjustment", "Return"];

export const MOVIMENTO_TIPO_HINTS: Record<string, string> = {
    In: "Peça chegou: informe o custo da nota para o custo médio ficar certo.",
    Out: "Peça saiu sem passar por pedido do pátio (uso interno, perda).",
    Adjustment: "Diferença de contagem: use quantidade negativa para sobrar menos do que o sistema diz.",
    Return: "Peça voltou para a prateleira. Volta pelo custo médio com que saiu.",
};

/** Situação do pedido de compra (EST-03). */
export const COMPRA_STATUS_LABELS: Record<PurchaseOrderStatus, string> = {
    Draft: "Rascunho",
    Sent: "Enviado",
    PartiallyReceived: "Recebido em parte",
    Received: "Recebido",
    Cancelled: "Cancelado",
};

export const COMPRA_STATUS_COLORS: Record<PurchaseOrderStatus, "gray" | "blue" | "warning" | "success" | "error"> = {
    Draft: "gray",
    Sent: "blue",
    PartiallyReceived: "warning",
    Received: "success",
    Cancelled: "error",
};

/** Chips do filtro da lista de compras, na ordem do fluxo. */
export const COMPRA_STATUS_DO_FILTRO: { id: PurchaseOrderStatus; label: string }[] = [
    { id: "Draft", label: COMPRA_STATUS_LABELS.Draft },
    { id: "Sent", label: COMPRA_STATUS_LABELS.Sent },
    { id: "PartiallyReceived", label: COMPRA_STATUS_LABELS.PartiallyReceived },
    { id: "Received", label: COMPRA_STATUS_LABELS.Received },
    { id: "Cancelled", label: COMPRA_STATUS_LABELS.Cancelled },
];

/**
 * Abas de `/estoque` (TELAS §3.19), na ordem em que o estoquista precisa delas.
 *
 * **Pedidos de peça vem PRIMEIRO**, e não Saldos: quem abre esta tela no celular está andando pelo
 * pátio com um carro esperando peça. Saldo é consulta; pedido é trabalho.
 *
 * **Fornecedores é ATALHO**, não aba: a tela completa é a do catálogo (`/catalogo?aba=fornecedores`),
 * porque a entidade `Supplier` é de lá (CAT-06). Duplicar o cadastro aqui daria duas telas para a
 * mesma coisa, com duas validações para divergir.
 */
export const ABAS_DO_ESTOQUE = [
    { id: "pedidos", label: "Pedidos de peça" },
    { id: "saldos", label: "Saldos" },
    { id: "movimentos", label: "Movimentos" },
    { id: "reposicao", label: "Reposição" },
] as const;

export type AbaDoEstoque = (typeof ABAS_DO_ESTOQUE)[number]["id"];

/** Atalho da aba Fornecedores (TELAS §3.19): navegação, não tela nova. */
export const ESTOQUE_FORNECEDORES_HREF = "/catalogo?aba=fornecedores";

/** Textos de estado vazio por aba — cada um diz o que fazer, não só que está vazio. */
export const ESTOQUE_VAZIO: Record<AbaDoEstoque, { title: string; description: string }> = {
    pedidos: {
        title: "Nenhum pedido de peça na fila",
        description: "Quando um mecânico pedir peça no pátio, ela aparece aqui para separar e entregar.",
    },
    saldos: {
        title: "Nenhuma peça no catálogo",
        description: "Cadastre as peças que você guarda na prateleira para o sistema controlar saldo, mínimo e custo médio.",
    },
    movimentos: {
        title: "Nenhum movimento ainda",
        description: "Entradas, baixas, ajustes e reservas aparecem aqui em ordem, com o saldo de cada momento.",
    },
    reposicao: {
        title: "Nada para repor",
        description: "Nenhuma peça abaixo do mínimo e nenhum pedido do pátio sem saldo. Bom sinal.",
    },
};

export const COMPRAS_VAZIO = {
    title: "Nenhum pedido de compra",
    description: "Monte um pedido com os itens que faltam e mande para o fornecedor. A chegada vira entrada no estoque.",
};

/** Máximo do campo Motivo do movimento (coluna `stock_movements.reason`). */
export const MAX_MOTIVO_DE_MOVIMENTO = 200;

/** Máximo de itens por pedido de compra (`PurchaseService.MaxItens`). */
export const MAX_ITENS_DE_COMPRA = 100;

export const tipoDeMovimento = (tipo: StockMovementType) => MOVIMENTO_TIPO_LABELS[tipo] ?? tipo;
export const statusDeCompra = (status: PurchaseOrderStatus) => COMPRA_STATUS_LABELS[status] ?? status;

/**
 * Quantidade com a unidade da peça, sem zeros à direita inúteis: `3 UN`, `1,5 L`, `0,25 KG`.
 * Espelha `EstoqueTextos.Quantidade` do backend — o mesmo número tem de ler igual nos dois lados.
 */
export function quantidadeDePeca(quantidade: number | null | undefined, unidade?: string | null): string {
    if (quantidade === null || quantidade === undefined || Number.isNaN(quantidade)) return "—";
    const arredondada = Math.round(quantidade * 1000) / 1000;
    const texto = arredondada.toLocaleString("pt-BR", { maximumFractionDigits: 3 });
    return unidade ? `${texto} ${unidade}` : texto;
}

/** Quantidade com sinal explícito, para o extrato de movimentos. */
export function quantidadeComSinal(tipo: StockMovementType, quantidade: number, unidade?: string | null): string {
    const sinal = tipo === "Adjustment" ? (quantidade < 0 ? "−" : "+") : MOVIMENTO_TIPO_SINAL[tipo];
    return `${sinal}${quantidadeDePeca(Math.abs(quantidade), unidade)}`;
}

/**
 * Tom do saldo na tabela: vermelho quando falta, amarelo quando está no limite, neutro quando está
 * de boa. O "no limite" existe porque chegar exatamente no mínimo já é hora de comprar — esperar
 * ficar abaixo é esperar o carro parar.
 */
export function tomDoSaldo(disponivel: number, minimo: number | null | undefined): "error" | "warning" | "default" {
    if (minimo === null || minimo === undefined || minimo <= 0) return "default";
    if (disponivel < minimo) return "error";
    if (disponivel === minimo) return "warning";
    return "default";
}

/** Cor do Badge por tom do saldo. */
export const TOM_DO_SALDO_COLORS: Record<"error" | "warning" | "default", "error" | "warning" | "gray"> = {
    error: "error",
    warning: "warning",
    default: "gray",
};

/** Classe de texto por tom do saldo (tokens semânticos). */
export const TOM_DO_SALDO_CLASSES: Record<"error" | "warning" | "default", string> = {
    error: "font-semibold text-error-primary",
    warning: "font-medium text-warning-primary",
    default: "font-medium text-primary",
};

/** `YYYY-MM-DD` de hoje mais `dias`, para os filtros de período e previsões. */
export function dataDeEstoque(dias = 0): string {
    const d = new Date();
    d.setDate(d.getDate() + dias);
    return d.toISOString().slice(0, 10);
}

/** `2026-12-07` → `07/12/2026`; vazio → "sem previsão". */
export function dataDePrevisao(valor: string | null | undefined): string {
    if (!valor) return "sem previsão";
    const [ano, mes, dia] = valor.slice(0, 10).split("-");
    return dia && mes && ano ? `${dia}/${mes}/${ano}` : valor;
}

/**
 * Data e hora do extrato: `"06/12 14:03"`. Vazio ou inválido → "—".
 *
 * Nome próprio e não `dataHora` (que existe em `labels/os.ts`): com `export *` no barril de rótulos,
 * o mesmo nome em dois módulos não dá erro de compilação — só deixa o valor INDEFINIDO em quem
 * importa daqui, e o sintoma é "dataHora is not a function" num render que não tem relação aparente.
 * Também não se importa a do módulo `os`: formatar data não é regra de ordem de serviço.
 */
export function dataHoraDeMovimento(iso: string | null | undefined): string {
    if (!iso) return "—";
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return "—";
    return d.toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", hour: "2-digit", minute: "2-digit" });
}
