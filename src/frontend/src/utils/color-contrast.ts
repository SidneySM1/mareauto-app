// Cor clara demais (branco, creme, amarelo bem claro) some no fundo branco da página e deixa ilegível o texto
// branco dos botões. Usa a luminância relativa do WCAG: 1 = branco, 0 = preto.
export function luminance(hex: string) {
    const [r, g, b] = [1, 3, 5].map((i) => {
        const c = parseInt(hex.slice(i, i + 2), 16) / 255;
        return c <= 0.03928 ? c / 12.92 : ((c + 0.055) / 1.055) ** 2.4;
    });
    return 0.2126 * r + 0.7152 * g + 0.0722 * b;
}

/** Contraste abaixo de 2:1 contra o branco (ex.: #FFFFFF, #F5F5F5, #FFE680). */
export const isTooLight = (hex: string) => /^#[0-9a-f]{6}$/i.test(hex) && 1.05 / (luminance(hex) + 0.05) < 2;
