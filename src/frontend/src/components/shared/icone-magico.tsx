// Varinha mágica com o traço em degradê — o selo do Radar no menu.
//
// COMO UM ÍCONE DE TRAÇO GANHA DEGRADÊ: os ícones do Untitled UI são SVG de contorno (`stroke`), e
// `background-clip: text` não vale para traço. O caminho que funciona é declarar um
// `<linearGradient>` no documento e apontar o `stroke` do ícone para ele por CSS — regra de CSS
// vence atributo de apresentação, então o `stroke="currentColor"` do componente cede sem precisar
// reescrever o ícone.
//
// O degradê é `--gradient-varinha`, uma variação do degradê do Radar que vai até o violeta. O do
// Radar é frio e sóbrio porque cobre áreas grandes (botão, borda, cabeçalho); este aqui tem 16
// pixels e pode ser mais vivo — é o que faz ele parecer mágica e não mais um ícone cinza.
//
// `gradientUnits="userSpaceOnUse"` com a caixa 0 0 24 24: sem isso cada traço do desenho recebe o
// degradê inteiro na sua própria caixa, e a varinha sai em pedaços de cores desencontradas em vez
// de uma transição só atravessando o ícone.
import { MagicWand02 } from "@untitledui/icons";
import { cx } from "@/utils/cx";

/** Id único no documento; todas as instâncias apontam para o mesmo degradê. */
const ID = "gradiente-varinha-magica";

/**
 * Definição do degradê. Precisa estar no documento UMA vez para o `stroke: url(#…)` resolver.
 * Fica junto do ícone de propósito: quem usa o ícone não tem de lembrar de montar nada antes.
 */
function DefinicaoDoDegrade() {
    return (
        <svg width="0" height="0" aria-hidden="true" focusable="false" className="absolute">
            <defs>
                <linearGradient id={ID} x1="0" y1="24" x2="24" y2="0" gradientUnits="userSpaceOnUse">
                    <stop offset="0%" stopColor="var(--color-radar-via)" />
                    <stop offset="50%" stopColor="var(--color-radar-to)" />
                    <stop offset="100%" stopColor="var(--color-varinha-fim)" />
                </linearGradient>
            </defs>
        </svg>
    );
}

export function IconeMagico({ className }: { className?: string }) {
    return (
        <>
            <DefinicaoDoDegrade />
            <MagicWand02 className={cx("icone-magico", className)} aria-hidden="true" />
        </>
    );
}
