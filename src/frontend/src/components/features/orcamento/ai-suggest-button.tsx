// "Sugerir itens" (IA-02; ORC-08; IA.md §5). Pede as sugestões a `POST /api/ia/os/{id}/itens-de-orcamento`
// (que chama o KyLLM), abre a lista para o usuário MARCAR o que fica e só então insere no orçamento
// com `origem: "Ai"`.
//
// Nada entra no orçamento do cliente sem alguém ter olhado — é o que mantém o `Source=Ai` dos itens
// verdadeiro e evita que a IA "venda" serviço que o mecânico não conferiu.
//
// Duas garantias vêm do SERVIDOR, e por isso esta tela não precisa se defender delas:
//   · `catalogoId` sempre existe no catálogo do tenant (id inventado pela IA é descartado lá);
//   · `precoUnitario` sai do catálogo, nunca da resposta da IA.
//
// Sem IA configurada, com o uso desligado no card ou com a IA fora do ar, o backend devolve
// `fallback: true` com os itens que a busca do catálogo achou pelas palavras da queixa: o botão
// continua útil e a tela diz de onde veio.
import { useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { AlertCircle, Stars02 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import { type ItemSugeridoPelaIa, iaApi } from "@/lib/api/ia";
import type { NovoItemInput } from "@/lib/api/orcamento";
import { URGENCY_COLORS } from "@/lib/labels/orcamento";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

export interface AiSuggestButtonProps {
    osId: string;
    isDisabled?: boolean;
    /** Chamado com as linhas escolhidas, prontas para o `POST …/itens`. */
    onInsert: (itens: NovoItemInput[]) => Promise<void> | void;
}

export function AiSuggestButton({ osId, isDisabled, onInsert }: AiSuggestButtonProps) {
    const [aberto, setAberto] = useState(false);
    const [marcados, setMarcados] = useState<Set<number>>(new Set());
    const [inserindo, setInserindo] = useState(false);

    const sugerir = useMutation({
        mutationFn: () => iaApi.itensDeOrcamento(osId),
        onSuccess: (resposta) => {
            // Tudo marcado por padrão: o caminho comum é aceitar e tirar o que não serve.
            setMarcados(new Set(resposta.itens.map((_, i) => i)));
            setAberto(true);
        },
        onError: (e) => notify.error("Não deu para sugerir itens", errorMessage(e)),
    });

    const sugestao = sugerir.data;

    function alternar(indice: number) {
        setMarcados((atual) => {
            const proximo = new Set(atual);
            if (proximo.has(indice)) proximo.delete(indice);
            else proximo.add(indice);
            return proximo;
        });
    }

    async function inserir() {
        if (!sugestao) return;
        const escolhidos = sugestao.itens.filter((_, i) => marcados.has(i)).map(paraEntrada);
        if (escolhidos.length === 0) return;

        setInserindo(true);
        try {
            await onInsert(escolhidos);
            setAberto(false);
        } finally {
            setInserindo(false);
        }
    }

    return (
        <>
            <Button
                color="secondary"
                size="md"
                iconLeading={Stars02}
                isDisabled={isDisabled}
                isLoading={sugerir.isPending}
                showTextWhileLoading
                onClick={() => sugerir.mutate()}
            >
                Sugerir itens
            </Button>

            <BottomSheet
                open={aberto}
                onClose={() => setAberto(false)}
                isDismissable={!inserindo}
                size="tall"
                title="Itens sugeridos"
                description="Marque o que entra no orçamento. O preço vem do catálogo; a IA não define valor."
                footer={
                    <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                        <Button color="secondary" size="lg" isDisabled={inserindo} onClick={() => setAberto(false)} className="sm:order-1">
                            Fechar
                        </Button>
                        <Button size="lg" isDisabled={marcados.size === 0} isLoading={inserindo} showTextWhileLoading onClick={inserir} className="sm:order-2">
                            Adicionar {marcados.size} item(ns)
                        </Button>
                    </div>
                }
            >
                {sugerir.isPending && <SkeletonList count={4} variant="line" />}

                {sugestao && (
                    <div className="flex flex-col gap-4">
                        {sugestao.fallback && (
                            <div className="flex items-start gap-2 rounded-lg bg-warning-primary p-3 text-sm text-warning-primary">
                                <AlertCircle className="mt-0.5 size-4 shrink-0" />
                                <span>{sugestao.motivo ?? "Estas sugestões vieram da busca no catálogo, não da IA."}</span>
                            </div>
                        )}

                        {sugestao.itens.length === 0 && (
                            <p className="text-md text-tertiary">Nenhuma sugestão agora. Escreva a queixa e o diagnóstico com mais detalhe e tente de novo.</p>
                        )}

                        <ul className="flex flex-col gap-2">
                            {sugestao.itens.map((item, indice) => (
                                <li key={`${item.descricao}-${indice}`} className="rounded-xl bg-primary p-3 ring-1 ring-secondary ring-inset">
                                    <Checkbox
                                        isSelected={marcados.has(indice)}
                                        onChange={() => alternar(indice)}
                                        size="md"
                                        label={
                                            <span className="flex flex-col gap-1">
                                                <span className="flex flex-wrap items-center gap-2">
                                                    <span className="text-sm font-medium text-primary">{item.descricao}</span>
                                                    <Badge size="sm" color={URGENCY_COLORS[item.urgencia]}>
                                                        {item.urgenciaRotulo}
                                                    </Badge>
                                                    <Badge size="sm" color="gray">
                                                        {item.tipo === "peca" ? "Peça" : "Serviço"}
                                                    </Badge>
                                                </span>
                                                <span className="text-xs text-tertiary">
                                                    {item.precoUnitario !== null
                                                        ? `${formatMoney(item.precoUnitario)} · do catálogo`
                                                        : "Sem preço no catálogo: defina o valor depois de inserir"}
                                                </span>
                                            </span>
                                        }
                                        hint={item.justificativa ?? undefined}
                                    />
                                </li>
                            ))}
                        </ul>

                        {sugestao.observacoes && <p className="text-sm text-tertiary">{sugestao.observacoes}</p>}
                    </div>
                )}
            </BottomSheet>
        </>
    );
}

/** Sugestão → corpo do `POST …/itens`. Item de catálogo vai pelo id; item livre, pela descrição. */
function paraEntrada(item: ItemSugeridoPelaIa): NovoItemInput {
    const base: NovoItemInput = {
        quantidade: item.quantidade,
        urgencia: item.urgencia,
        explicacao: item.justificativa,
        origem: "Ai",
    };

    if (item.catalogoId && item.tipo === "servico") return { ...base, servicoId: item.catalogoId };
    if (item.catalogoId && item.tipo === "peca") return { ...base, pecaId: item.catalogoId, tipo: "Part" };

    return {
        ...base,
        tipo: item.tipo === "peca" ? "Part" : "Labor",
        descricao: item.descricao,
        precoUnitario: item.precoUnitario,
        minutos: item.minutos,
    };
}
