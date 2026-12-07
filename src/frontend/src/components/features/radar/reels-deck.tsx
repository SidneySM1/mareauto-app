// O DECK: um cartão por tela, rolagem com encaixe (TELAS §5.1 e §5.3).
//
// É a parte mais "aplicativo" do sistema, e também a mais fácil de errar. O que este componente
// resolve, e por que cada coisa está aqui:
//
// · `snap-y snap-mandatory` + `h-dvh` por cartão = um por tela, no gesto que todo mundo já conhece.
//   `overscroll-contain` evita que o deck arraste a página atrás dele.
// · SEM SWIPE HORIZONTAL (TELAS §5.3). Deslizar para o lado mandaria mensagem a um cliente por
//   engano, com a mão suja de graxa. Pular é explícito, num botão.
// · ROLAR NÃO PULA: só registra exibição, em lote. Um POST por cartão rolado gastaria o 4G do
//   mecânico sem precisar.
// · `prefers-reduced-motion`: o encaixe sai e aparecem botões Anterior/Próximo. Quem enjoa com
//   movimento não deveria ter de escolher entre usar o Radar e passar mal.
// · PRÉ-CARREGA as 3 imagens seguintes (`<link rel="preload">`): no 4G do pátio a foto é o que
//   demora, e ela é metade do cartão.
import { type ReactNode, useCallback, useEffect, useMemo, useRef, useState } from "react";
import { ChevronDown, ChevronUp } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import type { CartaoDoRadar } from "@/lib/api/radar";

export interface ReelsDeckProps {
    cartoes: CartaoDoRadar[];
    /** Índice do cartão em foco (controlado pela página, que também ouve o teclado). */
    ativo: number;
    onAtivoChange: (indice: number) => void;
    /** Chamado quando um cartão aparece pela primeira vez (a página junta e manda em lote). */
    onExibido?: (id: string) => void;
    /** Rodapé do deck quando a fila acaba (botões de gerar mais / ver as que pulei). */
    rodape?: ReactNode;
    children: (cartao: CartaoDoRadar, indice: number) => ReactNode;
}

/** Quantas imagens à frente são pré-carregadas (TELAS §5.3). */
export const IMAGENS_PRE_CARREGADAS = 3;

/** `prefers-reduced-motion` como hook: inicia em `false` e lê no efeito (seguro fora do navegador). */
export function usePrefersReducedMotion() {
    const [reduzir, setReduzir] = useState(false);

    useEffect(() => {
        if (typeof window === "undefined" || !window.matchMedia) return;
        const query = window.matchMedia("(prefers-reduced-motion: reduce)");
        setReduzir(query.matches);
        const ouvir = (e: MediaQueryListEvent) => setReduzir(e.matches);
        query.addEventListener("change", ouvir);
        return () => query.removeEventListener("change", ouvir);
    }, []);

    return reduzir;
}

export function ReelsDeck({ cartoes, ativo, onAtivoChange, onExibido, rodape, children }: ReelsDeckProps) {
    const container = useRef<HTMLDivElement>(null);
    const reduzirMovimento = usePrefersReducedMotion();
    const jaExibidos = useRef(new Set<string>());

    // Quem decide o cartão ativo é o SCROLL, não o clique: o observador avisa qual está na tela, e a
    // página usa isso para o painel lateral e para os atalhos de teclado.
    useEffect(() => {
        const raiz = container.current;
        if (!raiz || typeof IntersectionObserver === "undefined") return;

        const observador = new IntersectionObserver(
            (entradas) => {
                for (const entrada of entradas) {
                    if (!entrada.isIntersecting || entrada.intersectionRatio < 0.6) continue;

                    const indice = Number((entrada.target as HTMLElement).dataset.indice);
                    if (Number.isNaN(indice)) continue;

                    onAtivoChange(indice);

                    const id = (entrada.target as HTMLElement).dataset.sugestaoId;
                    if (id && !jaExibidos.current.has(id)) {
                        jaExibidos.current.add(id);
                        onExibido?.(id);
                    }
                }
            },
            { root: raiz, threshold: [0.6] },
        );

        for (const filho of Array.from(raiz.querySelectorAll<HTMLElement>("[data-indice]"))) observador.observe(filho);
        return () => observador.disconnect();
    }, [cartoes, onAtivoChange, onExibido]);

    // Mudança de índice vinda do TECLADO (↑/↓, J/K) rola o deck até o cartão.
    const irPara = useCallback(
        (indice: number) => {
            const raiz = container.current;
            if (!raiz) return;
            const alvo = raiz.querySelector<HTMLElement>(`[data-indice="${indice}"]`);
            alvo?.scrollIntoView({ behavior: reduzirMovimento ? "auto" : "smooth", block: "start" });
        },
        [reduzirMovimento],
    );

    useEffect(() => {
        irPara(ativo);
        // Só quando o índice muda por fora (teclado/avanço após Match); o scroll do dedo não entra aqui.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [ativo]);

    const paraPreCarregar = useMemo(
        () =>
            cartoes
                .slice(ativo + 1, ativo + 1 + IMAGENS_PRE_CARREGADAS)
                .map((c) => c.veiculo?.imagemUrl)
                .filter((url): url is string => !!url),
        [cartoes, ativo],
    );

    return (
        <>
            {/* Pré-carga das próximas fotos: fora da árvore visível, sem custo de layout. */}
            {paraPreCarregar.map((url) => (
                <link key={url} rel="preload" as="image" href={url} />
            ))}

            <div
                ref={container}
                data-testid="radar-deck"
                className={
                    reduzirMovimento
                        ? "h-dvh overflow-y-auto overscroll-contain"
                        : "h-dvh snap-y snap-mandatory overflow-y-scroll overscroll-contain scrollbar-hide!"
                }
            >
                {cartoes.map((cartao, indice) => (
                    <div
                        key={cartao.id}
                        data-indice={indice}
                        data-sugestao-id={cartao.id}
                        className={reduzirMovimento ? "min-h-dvh" : "snap-start snap-always"}
                    >
                        {children(cartao, indice)}

                        {/* Com movimento reduzido o encaixe sai; estes botões são a navegação. */}
                        {reduzirMovimento && (
                            <div className="flex items-center justify-between gap-3 px-4 pb-6">
                                <Button
                                    color="secondary"
                                    size="lg"
                                    className="min-h-11 flex-1"
                                    iconLeading={ChevronUp}
                                    isDisabled={indice === 0}
                                    onClick={() => onAtivoChange(Math.max(indice - 1, 0))}
                                >
                                    Anterior
                                </Button>
                                <Button
                                    color="secondary"
                                    size="lg"
                                    className="min-h-11 flex-1"
                                    iconTrailing={ChevronDown}
                                    isDisabled={indice >= cartoes.length - 1}
                                    onClick={() => onAtivoChange(Math.min(indice + 1, cartoes.length - 1))}
                                >
                                    Próxima
                                </Button>
                            </div>
                        )}
                    </div>
                ))}

                {rodape && <div className="flex min-h-dvh snap-start items-center justify-center p-6">{rodape}</div>}
            </div>
        </>
    );
}
