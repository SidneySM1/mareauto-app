// O FOCO de uma sugestão do Radar: o mesmo cartão, com a descrição inteira e o resto nas laterais.
//
// Por que existe: no deck o cartão precisa caber numa tela de celular com foto, headline, linha do
// veículo, cliente, descrição, chips de evidência, tarjas e dois botões grandes. A descrição perdia
// essa disputa — sobravam duas ou três linhas cortadas. Agora no deck ela mostra UMA linha com
// "Ver mais", e o texto inteiro ganha esta tela.
//
// Três decisões:
//
// 1. É O MESMO CARTÃO, não outra tela. `RadarCard expandido` mantém foto, headline, cliente e o
//    rodapé de ações iguais — quem abriu reconhece na hora onde está, e pode dar Match daqui sem
//    voltar. Uma tela de detalhe "própria" significaria dois lugares para manter o mesmo cartão.
//
// 2. CHIPS E TARJAS VÃO PARA AS LATERAIS. É o que devolve a altura para a descrição. Em telas
//    largas eles ficam em duas colunas flanqueando o cartão (evidências à esquerda, situação e
//    serviços sugeridos à direita). Em 390 px não existe lateral: viram uma faixa abaixo do
//    cartão, que é o único lugar honesto.
//
// 3. O MATCH FECHA O FOCO ANTES DE ABRIR A PRÉVIA. Duas camadas de modal empilhadas no celular
//    deixam o usuário sem saber o que o "voltar" fecha.
import type { ReactNode } from "react";
import { Clock, XClose } from "@untitledui/icons";
import { Dialog as AriaDialog } from "react-aria-components";
import { Modal, ModalOverlay } from "@/components/application/modals/modal";
import { EvidenceChip } from "@/components/features/radar/evidence-chip";
import { RadarCard, Selo, SeloDeContato } from "@/components/features/radar/radar-card";
import type { CartaoDoRadar } from "@/lib/api/radar";
import { RADAR_TEXTS } from "@/lib/labels/radar";
import { formatMoney } from "@/utils/money";

export interface RadarFocusModalProps {
    /** `null` = fechado. O cartão vem inteiro para o modal não precisar buscar nada. */
    cartao: CartaoDoRadar | null;
    enviando?: boolean;
    onClose: () => void;
    onMatch?: () => void;
    onPular?: () => void;
    onAdiar?: () => void;
    onNaoSeAplica?: () => void;
    onVerVeiculo?: () => void;
    onAbrirOs?: (osId: string) => void;
}

export function RadarFocusModal({
    cartao,
    enviando = false,
    onClose,
    onMatch,
    onPular,
    onAdiar,
    onNaoSeAplica,
    onVerVeiculo,
    onAbrirOs,
}: RadarFocusModalProps) {
    if (!cartao) return null;

    // Ação que troca de cartão (ou abre outra camada) fecha o foco primeiro — ver decisão 3.
    const fechandoAntes = (acao?: () => void) => () => {
        onClose();
        acao?.();
    };

    const evidencias = cartao.sinais;
    const servicos = cartao.servicosSugeridos;
    // Fundo mais escuro que o padrão (`bg-overlay/70`): aqui o cartão é o assunto inteiro da tela, e
    // o deck atrás dele é foto grande e colorida — a 70% ele competia. O `!` em `bg-overlay/92!` é
    // necessário: duas utilidades de `background-color` na mesma classe não têm ordem garantida.
    //
    // Lateral vazia com título é pior que lateral nenhuma: só aparece quando tem o que dizer.
    const temSituacao = servicos.length > 0 || cartao.iaFallback || (!cartao.enviavel && cartao.motivoNaoEnviavel !== null);

    return (
        <ModalOverlay isOpen isDismissable onOpenChange={(aberto) => !aberto && onClose()} className="bg-overlay/92!">
            <Modal className="sm:max-w-6xl">
                <AriaDialog aria-label={`Sugestão do Radar: ${cartao.headline}`} className="outline-hidden">
                    <div className="flex flex-col items-stretch gap-4 lg:flex-row lg:items-start lg:justify-center lg:gap-7">
                        {/* ── Lateral esquerda: a evidência (por que esta sugestão existe) ── */}
                        <Rail titulo="Por que apareceu" vazio={evidencias.length === 0}>
                            {evidencias.map((sinal) => (
                                <EvidenceChip
                                    key={`${sinal.code}-${sinal.sourceEntityId ?? ""}`}
                                    sinal={sinal}
                                    onAbrirOs={onAbrirOs ? (osId) => fechandoAntes(() => onAbrirOs(osId))() : undefined}
                                    // Na lateral o chip QUEBRA em vez de esticar: ele nasce
                                    // `whitespace-nowrap` para a faixa horizontal do deck, e aqui
                                    // isso fazia um rótulo longo ("Pastilhas de freio vencidas pelo
                                    // plano") passar da largura da coluna e entrar por cima do
                                    // cartão. O `!` vence o `nowrap` da classe base. Na faixa de
                                    // baixo (celular) continua nowrap, que é o certo lá.
                                    className="lg:h-auto lg:max-w-full lg:py-1.5 lg:text-left lg:whitespace-normal!"
                                />
                            ))}
                        </Rail>

                        {/* ── O cartão, no mesmo formato do deck ── */}
                        <div className="relative w-full shrink-0 lg:w-120">
                            <RadarCard
                                cartao={cartao}
                                variante="deck"
                                expandido
                                enviando={enviando}
                                onMatch={fechandoAntes(onMatch)}
                                onPular={fechandoAntes(onPular)}
                                onAdiar={fechandoAntes(onAdiar)}
                                onNaoSeAplica={fechandoAntes(onNaoSeAplica)}
                                onVerVeiculo={fechandoAntes(onVerVeiculo)}
                                onAbrirOs={onAbrirOs ? (osId) => fechandoAntes(() => onAbrirOs(osId))() : undefined}
                            />

                            {/* Fechar fica SOBRE a foto, no canto oposto à placa: não rouba linha do miolo. */}
                            <button
                                type="button"
                                onClick={onClose}
                                aria-label="Fechar"
                                className="absolute top-3 right-3 z-10 inline-flex size-9 items-center justify-center rounded-full bg-overlay/60 text-white outline-focus-ring backdrop-blur-sm transition hover:bg-overlay/80 focus-visible:outline-2"
                            >
                                <XClose className="size-5" />
                            </button>
                        </div>

                        {/* ── Lateral direita: situação e o que oferecer ── */}
                        <Rail titulo="Situação" vazio={!temSituacao}>
                            <SeloDeContato cartao={cartao} />
                            {cartao.iaFallback && <Selo icone={Clock} texto={RADAR_TEXTS.chipAutomatico} />}

                            {servicos.length > 0 && (
                                <div className="mt-1 flex w-full flex-col gap-1.5">
                                    <p className="text-xs font-semibold tracking-wide text-white/90 uppercase">
                                        {servicos.length === 1 ? "Serviço sugerido" : "Serviços sugeridos"}
                                    </p>
                                    {servicos.map((servico) => (
                                        <div key={servico.id} className="rounded-lg bg-secondary px-2.5 py-2">
                                            <p className="text-sm font-medium text-primary">{servico.nome}</p>
                                            {servico.preco > 0 && <p className="text-xs text-tertiary">{formatMoney(servico.preco)}</p>}
                                        </div>
                                    ))}
                                </div>
                            )}
                        </Rail>
                    </div>
                </AriaDialog>
            </Modal>
        </ModalOverlay>
    );
}

/**
 * Uma lateral. Em telas largas é coluna fixa ao lado do cartão; abaixo de `lg` vira faixa
 * horizontal rolável embaixo dele — em 390 px não existe "ao lado", e empilhar na vertical
 * empurraria o cartão para fora da tela.
 */
function Rail({ titulo, vazio, children }: { titulo: string; vazio: boolean; children: ReactNode }) {
    if (vazio) return null;

    return (
        <aside className="flex min-w-0 flex-col gap-2 lg:w-56 lg:shrink-0 lg:pt-2">
            {/* Claro em TODA largura. Tinha `lg:text-tertiary` aqui, que é token de fundo CLARO — e
                a lateral fica sobre o overlay escuro do modal, então no desktop o título virava cinza
                sobre quase-preto. Texto fora de superfície preenchida, neste modal, é sempre claro. */}
            <p className="text-xs font-semibold tracking-wide text-white uppercase">{titulo}</p>
            <div className="scrollbar-hide! flex gap-2 overflow-x-auto pb-1 lg:flex-col lg:flex-wrap lg:items-start lg:overflow-visible">{children}</div>
        </aside>
    );
}
