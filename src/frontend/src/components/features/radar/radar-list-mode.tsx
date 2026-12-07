// Modo lista (TELAS §5.7): a mesma fila, sem deck.
//
// Não é um "modo degradado": é a alternativa para três situações reais — leitor de tela, quem enjoa
// com movimento, e o dono querendo revisar dez sugestões de uma vez antes de passar para a equipe.
// As ações são as MESMAS do cartão; o que muda é a densidade.
//
// Card em grade segue a regra de CONTEXTO §5.4: `h-full` no card e `mt-auto` no rodapé (dentro do
// RadarCard), senão conteúdo de altura variável deixa os botões em alturas diferentes e a grade
// vira escada — justamente no elemento que o olho procura primeiro.
import { RadarCard } from "@/components/features/radar/radar-card";
import type { CartaoDoRadar } from "@/lib/api/radar";

export interface RadarListModeProps {
    cartoes: CartaoDoRadar[];
    enviandoId?: string | null;
    sucessoPorId?: Record<string, string>;
    onMatch: (cartao: CartaoDoRadar) => void;
    onPular: (cartao: CartaoDoRadar) => void;
    onAdiar: (cartao: CartaoDoRadar) => void;
    onNaoSeAplica: (cartao: CartaoDoRadar) => void;
    onVerVeiculo: (cartao: CartaoDoRadar) => void;
    onAbrirOs?: (osId: string) => void;
    /** Clique no cartão (fora dos botões) abre o foco — mesmo comportamento do deck. */
    onAbrirFoco?: (cartao: CartaoDoRadar) => void;
}

export function RadarListMode({
    cartoes,
    enviandoId,
    sucessoPorId,
    onMatch,
    onPular,
    onAdiar,
    onNaoSeAplica,
    onVerVeiculo,
    onAbrirOs,
    onAbrirFoco,
}: RadarListModeProps) {
    return (
        <ul className="grid grid-cols-1 gap-4 lg:grid-cols-2 xl:grid-cols-3">
            {cartoes.map((cartao) => (
                <li key={cartao.id} className="flex">
                    <RadarCard
                        cartao={cartao}
                        variante="lista"
                        enviando={enviandoId === cartao.id}
                        sucesso={sucessoPorId?.[cartao.id] ?? null}
                        onMatch={() => onMatch(cartao)}
                        onPular={() => onPular(cartao)}
                        onAdiar={() => onAdiar(cartao)}
                        onNaoSeAplica={() => onNaoSeAplica(cartao)}
                        onVerVeiculo={() => onVerVeiculo(cartao)}
                        onAbrirOs={onAbrirOs}
                        onAbrirFoco={onAbrirFoco ? () => onAbrirFoco(cartao) : undefined}
                        className="w-full"
                    />
                </li>
            ))}
        </ul>
    );
}
