// "Precisa de atenção" (TELAS §3.2): a fila de trabalho do dia, com deep link em cada linha.
//
// Três decisões de tela que vêm da operação:
//   1. toda linha LEVA a algum lugar. Lista que só informa é relatório; esta é para agir.
//   2. crítico em vermelho no topo (a ordem vem do servidor) — é a ordem em que se resolve.
//   3. no celular mostra 5 e tem "Ver todas"; a dobra do celular é o espaço mais caro do sistema,
//      e o dono abre isto no sinal vermelho.
//
// O card leva `h-full` e o rodapé `mt-auto` (CONTEXTO §5.4): no desktop ele divide a grade com a
// Agenda e o Radar, e sem isso o "Ver todas" ficaria em altura diferente do botão do vizinho.
import { useState } from "react";
import { ArrowRight, CheckCircle } from "@untitledui/icons";
import { Link } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { EmptyState } from "@/components/shared/empty-state";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import type { ItemDeAtencao } from "@/lib/api/relatorios";
import { COR_DA_SEVERIDADE, TEXTO_DA_SEVERIDADE, iconeDeAtencao } from "@/lib/labels/relatorios";
import { cx } from "@/utils/cx";

export interface AttentionListProps {
    itens: ItemDeAtencao[];
    /** Quantas linhas aparecem antes do "Ver todas". */
    maximo?: number;
    /** Mensagem quando o bloco não pôde ser calculado (vem de `avisos` da API). */
    aviso?: string | null;
    className?: string;
}

export const MAXIMO_DE_ATENCAO = 5;

export function AttentionList({ itens, maximo = MAXIMO_DE_ATENCAO, aviso, className }: AttentionListProps) {
    const [mostrarTodas, setMostrarTodas] = useState(false);
    const visiveis = mostrarTodas ? itens : itens.slice(0, maximo);
    const restantes = itens.length - visiveis.length;

    return (
        <section
            aria-labelledby="atencao-titulo"
            className={cx("flex h-full flex-col rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset", className)}
        >
            <header className="flex items-center justify-between gap-3 border-b border-secondary px-4 py-3">
                <h2 id="atencao-titulo" className="text-md font-semibold text-primary">
                    Precisa de atenção
                </h2>
                {itens.length > 0 && <span className="text-sm text-tertiary tabular-nums">{itens.length}</span>}
            </header>

            {aviso ? (
                <EmptyState compact title="Não deu para calcular" description={aviso} illustration={false} />
            ) : itens.length === 0 ? (
                <EmptyState
                    compact
                    icon={CheckCircle}
                    title="Nada pendente agora"
                    description="Nenhum prazo vencido, orçamento sem resposta ou carro esquecido no pátio."
                />
            ) : (
                <ul className="flex flex-1 flex-col divide-y divide-secondary">
                    {visiveis.map((item) => {
                        const Icone = iconeDeAtencao(item.tipo);
                        return (
                            // `key` é o TIPO (identidade estável do item), nunca o índice: a lista
                            // reordena por severidade a cada atualização.
                            <li key={item.tipo}>
                                <Link
                                    to={item.link}
                                    className="flex min-h-14 items-center gap-3 px-4 py-2.5 outline-focus-ring transition hover:bg-primary_hover focus-visible:outline-2 focus-visible:-outline-offset-2"
                                >
                                    <FeaturedIcon
                                        icon={Icone}
                                        theme="modern"
                                        color={COR_DA_SEVERIDADE[item.severidade]}
                                        size="sm"
                                        className="shrink-0"
                                    />
                                    <span className="min-w-0 flex-1">
                                        <span className={cx("block truncate text-sm font-medium", TEXTO_DA_SEVERIDADE[item.severidade])}>
                                            {item.rotulo}
                                        </span>
                                        <span className="block truncate text-xs text-tertiary">{item.tipoRotulo}</span>
                                    </span>
                                    <ArrowRight className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                                </Link>
                            </li>
                        );
                    })}
                </ul>
            )}

            {restantes > 0 && (
                <footer className="mt-auto border-t border-secondary px-4 py-3">
                    <Button color="link-color" size="md" onClick={() => setMostrarTodas(true)} className="min-h-11">
                        Ver todas ({itens.length})
                    </Button>
                </footer>
            )}
        </section>
    );
}
