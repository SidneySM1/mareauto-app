// Montar ou editar um pedido de compra (API §17; EST-03).
//
// Decisões que a tela carrega:
//
//   1. **Fornecedor pelo `SupplierComboBox`**, que é o componente do catálogo (CAT-06). Não há
//      cadastro de fornecedor aqui: a entidade é de lá, e duplicar o formulário daria duas
//      validações para divergir.
//   2. **Item com peça do catálogo OU texto livre.** No balcão se compra "o retentor do câmbio desse
//      Gol" sem que a peça exista cadastrada. Item sem peça é recebido normalmente, só não gera
//      movimento de estoque — não há saldo onde lançar —, e a tela avisa isso na linha.
//   3. **Edição só no rascunho.** Pedido já enviado ao fornecedor não muda de item sozinho: o
//      servidor recusa, e o botão nem aparece.
//   4. **A linha que veio da Reposição chega preenchida** (quantidade sugerida e custo médio), que é
//      o único jeito de o pedido sair em três toques depois de a lista dizer o que falta.
import { useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Plus, Trash01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { CatalogSearch } from "@/components/shared/catalog-search";
import { MoneyInput } from "@/components/shared/money-input";
import { QuantityStepper } from "@/components/shared/quantity-stepper";
import { SupplierComboBox } from "@/components/shared/supplier-combo-box";
import { errorMessage } from "@/lib/api";
import type { CompraItem, CompraPayload, ReposicaoItem } from "@/lib/api/estoque";
import { estoqueApi, estoqueKeys } from "@/lib/api/estoque";
import { MAX_ITENS_DE_COMPRA, dataDeEstoque } from "@/lib/labels/estoque";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

/** Linha em edição. `pecaId` nulo = texto livre (não gera movimento de estoque ao receber). */
interface LinhaEmEdicao {
    chave: string;
    pecaId: string | null;
    descricao: string;
    unidade: string | null;
    quantidade: number;
    custoUnitario: number | null;
    partRequestId: string | null;
}

export interface CompraSheetProps {
    open: boolean;
    onClose: () => void;
    /** Compra existente para editar (só rascunho); ausente = nova. */
    compra?: CompraItem | null;
    /** Itens vindos da aba Reposição, já com quantidade sugerida e custo médio. */
    sugestoes?: ReposicaoItem[];
    /** OS que motivou a compra, quando vem da fila de pedidos de peça. */
    osId?: string | null;
    onSalvo?: (compra: CompraItem) => void;
}

let sequencia = 0;
const novaChave = () => `linha-${++sequencia}`;

export function CompraSheet({ open, onClose, compra, sugestoes, osId, onSalvo }: CompraSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [fornecedorId, setFornecedorId] = useState<string | null>(null);
    const [previsao, setPrevisao] = useState<string>("");
    const [observacoes, setObservacoes] = useState("");
    const [linhas, setLinhas] = useState<LinhaEmEdicao[]>([]);

    useEffect(() => {
        if (!open) return;

        if (compra) {
            setFornecedorId(compra.fornecedorId);
            setPrevisao(compra.previsao ?? "");
            setObservacoes(compra.observacoes ?? "");
            setLinhas(
                compra.itens.map((i) => ({
                    chave: novaChave(),
                    pecaId: i.pecaId,
                    descricao: i.descricao,
                    unidade: i.unidade,
                    quantidade: i.quantidade,
                    custoUnitario: i.custoUnitario,
                    partRequestId: i.pedidoPecaId,
                })),
            );
            return;
        }

        // Nova: fornecedor preferido da primeira sugestão e previsão de amanhã (prazo típico do balcão).
        setFornecedorId(sugestoes?.find((s) => s.fornecedorPreferidoId)?.fornecedorPreferidoId ?? null);
        setPrevisao(dataDeEstoque(1));
        setObservacoes("");
        setLinhas(
            (sugestoes ?? []).map((s) => ({
                chave: novaChave(),
                pecaId: s.pecaId,
                descricao: s.nome,
                unidade: s.unidade,
                quantidade: s.sugerido > 0 ? s.sugerido : 1,
                custoUnitario: s.custoMedio,
                partRequestId: null,
            })),
        );
    }, [open, compra, sugestoes]);

    function alterar(chave: string, patch: Partial<LinhaEmEdicao>) {
        setLinhas((atual) => atual.map((l) => (l.chave === chave ? { ...l, ...patch } : l)));
    }

    function remover(chave: string) {
        setLinhas((atual) => atual.filter((l) => l.chave !== chave));
    }

    function acrescentarVazia() {
        if (linhas.length >= MAX_ITENS_DE_COMPRA) return;
        setLinhas((atual) => [
            ...atual,
            { chave: novaChave(), pecaId: null, descricao: "", unidade: null, quantidade: 1, custoUnitario: null, partRequestId: null },
        ]);
    }

    const total = linhas.reduce((soma, l) => soma + l.quantidade * (l.custoUnitario ?? 0), 0);
    const validas = linhas.filter((l) => l.quantidade > 0 && (l.pecaId !== null || l.descricao.trim().length > 0));
    const podeSalvar = !!fornecedorId && validas.length > 0 && validas.length === linhas.length;

    const salvar = useMutation({
        mutationFn: () => {
            const dados: CompraPayload = {
                fornecedorId: fornecedorId!,
                previsao: previsao || null,
                osId: compra?.osId ?? osId ?? null,
                observacoes: observacoes.trim() || null,
                itens: linhas.map((l) => ({
                    pecaId: l.pecaId,
                    descricao: l.pecaId ? null : l.descricao.trim(),
                    quantidade: l.quantidade,
                    custoUnitario: l.custoUnitario ?? 0,
                    partRequestId: l.partRequestId,
                })),
            };
            return compra ? estoqueApi.atualizarCompra(compra.id, dados) : estoqueApi.criarCompra(dados);
        },
        onSuccess: (salva) => {
            queryClient.invalidateQueries({ queryKey: estoqueKeys.todas(tenant?.id) });
            onClose();
            onSalvo?.(salva);
            notify.success(compra ? `Pedido #${salva.numero} atualizado` : `Pedido #${salva.numero} criado`, "Envie ao fornecedor quando estiver pronto.");
        },
        onError: (e) => notify.warning("Não deu para salvar o pedido", errorMessage(e)),
    });

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            size="tall"
            title={compra ? `Pedido de compra #${compra.numero}` : "Novo pedido de compra"}
            description="Itens, fornecedor e previsão. A chegada é conferida depois, item a item."
            footer={
                <div className="flex flex-col gap-2">
                    <p className="text-sm text-secondary">
                        {linhas.length} item(ns) · total <strong className="text-primary tabular-nums">{formatMoney(total)}</strong>
                    </p>
                    <div className="flex flex-col-reverse gap-2 sm:flex-row sm:justify-end">
                        <Button size="lg" color="secondary" className="min-h-11" onClick={onClose}>
                            Cancelar
                        </Button>
                        <Button
                            size="lg"
                            color="primary"
                            className="min-h-11"
                            isDisabled={!podeSalvar}
                            isLoading={salvar.isPending}
                            showTextWhileLoading
                            onClick={() => salvar.mutate()}
                        >
                            {compra ? "Salvar pedido" : "Criar pedido"}
                        </Button>
                    </div>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                <SupplierComboBox
                    label="Fornecedor"
                    value={fornecedorId}
                    onChange={setFornecedorId}
                    isRequired
                    hint="Fornecedor é do catálogo (Catálogo › Fornecedores)."
                />

                <Input
                    label="Previsão de entrega"
                    type="date"
                    value={previsao}
                    onChange={setPrevisao}
                    hint="Vira a previsão que o mecânico vê no pedido de peça."
                />

                <div className="flex flex-col gap-2">
                    <span className="text-sm font-medium text-secondary">Itens</span>

                    {/* Buscar no catálogo acrescenta a linha já com nome, unidade e custo. */}
                    <CatalogSearch
                        types={["peca"]}
                        label="Procurar peça no catálogo"
                        placeholder="Nome, código ou aplicação"
                        onPick={(item) =>
                            setLinhas((atual) =>
                                atual.length >= MAX_ITENS_DE_COMPRA
                                    ? atual
                                    : [
                                          ...atual,
                                          {
                                              chave: novaChave(),
                                              pecaId: item.id,
                                              descricao: item.nome,
                                              unidade: item.unidade,
                                              quantidade: 1,
                                              custoUnitario: item.custo,
                                              partRequestId: null,
                                          },
                                      ],
                            )
                        }
                    />

                    {linhas.length === 0 ? (
                        <p className="rounded-xl bg-secondary p-3 text-sm text-secondary">
                            Nenhum item ainda. Procure a peça no catálogo acima ou acrescente uma linha de texto livre.
                        </p>
                    ) : (
                        <ul className="flex flex-col gap-3">
                            {linhas.map((linha) => (
                                <li key={linha.chave} className="flex flex-col gap-3 rounded-xl p-3 ring-1 ring-secondary ring-inset">
                                    <div className="flex items-start justify-between gap-3">
                                        {linha.pecaId ? (
                                            <div className="flex min-w-0 flex-col">
                                                <span className="font-medium text-primary">{linha.descricao}</span>
                                                <span className="text-xs text-quaternary">Peça do catálogo · gera entrada no estoque</span>
                                            </div>
                                        ) : (
                                            <Input
                                                aria-label="Descrição do item"
                                                size="md"
                                                placeholder="Ex.: retentor do câmbio desse Gol"
                                                value={linha.descricao}
                                                onChange={(v) => alterar(linha.chave, { descricao: v })}
                                                hint="Fora do catálogo: a chegada é registrada, mas não há saldo onde lançar."
                                                className="min-w-0 flex-1"
                                            />
                                        )}
                                        <Button
                                            size="sm"
                                            color="tertiary-destructive"
                                            iconLeading={Trash01}
                                            aria-label={`Remover ${linha.descricao || "item"}`}
                                            className="min-h-11 min-w-11 shrink-0"
                                            onClick={() => remover(linha.chave)}
                                        />
                                    </div>

                                    <div className="flex flex-col gap-3 sm:flex-row">
                                        <QuantityStepper
                                            label={`Quantidade${linha.unidade ? ` (${linha.unidade})` : ""}`}
                                            value={linha.quantidade}
                                            onChange={(v) => alterar(linha.chave, { quantidade: v })}
                                            min={0}
                                            decimals={3}
                                            unit={linha.unidade}
                                            className="sm:w-48"
                                        />
                                        <MoneyInput
                                            label="Custo unitário"
                                            value={linha.custoUnitario}
                                            onChange={(v) => alterar(linha.chave, { custoUnitario: v })}
                                            className="sm:flex-1"
                                        />
                                    </div>

                                    <p className="text-sm text-tertiary">
                                        Subtotal{" "}
                                        <strong className="text-primary tabular-nums">
                                            {formatMoney(linha.quantidade * (linha.custoUnitario ?? 0))}
                                        </strong>
                                        {linha.partRequestId && " · atende um pedido do pátio (destrava a OS ao receber)"}
                                    </p>
                                </li>
                            ))}
                        </ul>
                    )}

                    <Button
                        size="md"
                        color="secondary"
                        iconLeading={Plus}
                        className="min-h-11 self-start"
                        isDisabled={linhas.length >= MAX_ITENS_DE_COMPRA}
                        onClick={acrescentarVazia}
                    >
                        Item fora do catálogo
                    </Button>
                </div>

                <div className="flex flex-col gap-1.5">
                    <label htmlFor="observacoes-da-compra" className="text-sm font-medium text-secondary">
                        Observações para o fornecedor
                    </label>
                    <textarea
                        id="observacoes-da-compra"
                        value={observacoes}
                        onChange={(e) => setObservacoes(e.target.value)}
                        rows={2}
                        maxLength={2000}
                        placeholder="Ex.: entregar pela manhã; falar com o Marcos"
                        className="w-full rounded-lg bg-primary px-3.5 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                    />
                </div>
            </div>
        </BottomSheet>
    );
}
