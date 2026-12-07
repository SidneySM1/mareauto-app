// Gera os ícones PNG do PWA a partir da marca do Maré Auto (a mesma onda de `public/favicon.svg`).
//
// POR QUE UM SCRIPT À MÃO: o manifest precisa de PNG (Android ignora SVG em `icons` para o atalho
// da tela inicial e para o ícone maskable), e nenhuma dependência de rasterização existe no projeto
// (sem sharp, sem canvas, sem resvg). Instalar uma só para gerar cinco arquivos estáticos não se
// paga, então aqui o desenho é descrito por matemática e rasterizado com antialiasing próprio.
// Só `node:zlib` e `node:fs` — nada novo no package.json.
//
// Rodar:  node scripts/gerar-icones-pwa.mjs
// Saída:  public/icons/*.png  (idempotente: mesma entrada, mesmos bytes)
import { mkdirSync, writeFileSync } from "node:fs";
import { dirname, join } from "node:path";
import { fileURLToPath } from "node:url";
import { deflateSync } from "node:zlib";

const AQUI = dirname(fileURLToPath(import.meta.url));
const DESTINO = join(AQUI, "..", "public", "icons");

// Cor da marca: Brand/600 do tema `.theme-mare` (#0e7490). Valor literal aqui porque isto é um
// gerador de pixels, não CSS — não existe token semântico dentro de um PNG.
const MARCA = [0x0e, 0x74, 0x90];
const BRANCO = [0xff, 0xff, 0xff];

// Geometria da onda, em coordenadas normalizadas (0..1 do lado do ícone).
// Três barrigas (sobe, desce, sobe), igual ao `path` do favicon.svg.
const MEIO_PERIODO = 0.24;
const ONDA_X0 = 0.14;
const ONDA_X1 = ONDA_X0 + 3 * MEIO_PERIODO; // 0.86
const AMPLITUDE = 0.082;
const TRACO = 0.078; // espessura total do traço
const DESLOCAMENTO_ENTRE_ONDAS = 0.086; // metade da distância entre as duas ondas

/** Altura da onda em `x` e a inclinação ali, para medir a distância perpendicular ao traço. */
function onda(x, centro) {
    const fase = (Math.PI * (x - ONDA_X0)) / MEIO_PERIODO;
    return {
        y: centro - AMPLITUDE * Math.sin(fase),
        inclinacao: (-AMPLITUDE * Math.PI * Math.cos(fase)) / MEIO_PERIODO,
    };
}

// A curva amostrada uma vez por execução. Medir a distância contra a POLILINHA (e não pela
// aproximação `|dy| / sqrt(1 + y'^2)`) é o que dá a ponta REDONDA correta: perto da extremidade a
// inclinação é máxima e a aproximação alarga o traço, deixando um degrau quadrado colado na ponta.
const AMOSTRAS = 4096;
const PASSO = (ONDA_X1 - ONDA_X0) / AMOSTRAS;
const CURVA = Array.from({ length: AMOSTRAS + 1 }, (_, i) => {
    const x = ONDA_X0 + i * PASSO;
    return { x, y: -AMPLITUDE * Math.sin((Math.PI * (x - ONDA_X0)) / MEIO_PERIODO) };
});

/** Distância de um ponto ao traço da onda (centro da onda em `centro`). */
function distanciaDaOnda(x, y, centro, tolerancia) {
    // Filtro barato: o ponto mais próximo da curva nunca está a mais de `distancia` em x, então
    // quem já está longe pela aproximação está longe mesmo e nem entra na busca.
    const dentro = Math.min(Math.max(x, ONDA_X0), ONDA_X1);
    const { y: yOnda, inclinacao } = onda(dentro, centro);
    const aproximada = Math.hypot(x - dentro, 0) + Math.abs(y - yOnda) / Math.sqrt(1 + inclinacao * inclinacao);
    if (aproximada > tolerancia) return aproximada;

    const primeiro = Math.max(0, Math.ceil((x - tolerancia - ONDA_X0) / PASSO));
    const ultimo = Math.min(AMOSTRAS, Math.floor((x + tolerancia - ONDA_X0) / PASSO));
    let menor = Math.min(Math.hypot(x - ONDA_X0, y - centro), Math.hypot(x - ONDA_X1, y - centro));
    for (let i = primeiro; i <= ultimo; i++) {
        const ponto = CURVA[i];
        const d = Math.hypot(x - ponto.x, y - (centro + ponto.y));
        if (d < menor) menor = d;
    }
    return menor;
}

/** Distância assinada a um retângulo arredondado de lado 1 centrado em (0.5, 0.5). */
function distanciaDoFundo(x, y, raio) {
    const dx = Math.abs(x - 0.5) - (0.5 - raio);
    const dy = Math.abs(y - 0.5) - (0.5 - raio);
    const fora = Math.hypot(Math.max(dx, 0), Math.max(dy, 0));
    return fora + Math.min(Math.max(dx, dy), 0) - raio;
}

/** Cobertura antialiasada: meio pixel de transição em volta da borda. */
function cobertura(distancia, tamanho) {
    return Math.min(1, Math.max(0, 0.5 - distancia * tamanho));
}

/** `source over` com alfa não pré-multiplicado (o formato que o PNG RGBA guarda). */
function sobrepor(destino, cor, alfa) {
    if (alfa <= 0) return;
    const alfaFinal = alfa + destino[3] * (1 - alfa);
    if (alfaFinal <= 0) {
        destino[0] = destino[1] = destino[2] = destino[3] = 0;
        return;
    }
    for (let c = 0; c < 3; c++) {
        destino[c] = (cor[c] * alfa + destino[c] * destino[3] * (1 - alfa)) / alfaFinal;
    }
    destino[3] = alfaFinal;
}

/**
 * Desenha o ícone.
 * @param {number} tamanho lado em pixels
 * @param {{ raio: number, escala: number }} opcoes
 *   `raio`: canto arredondado em fração do lado (0 = quadrado inteiro, para `maskable`).
 *   `escala`: quanto do quadrado o desenho ocupa (o `maskable` encolhe para caber na zona segura).
 */
function desenhar(tamanho, { raio, escala }) {
    const pixels = Buffer.alloc(tamanho * tamanho * 4);
    const centroA = 0.5 - DESLOCAMENTO_ENTRE_ONDAS;
    const centroB = 0.5 + DESLOCAMENTO_ENTRE_ONDAS;
    const meioTraco = TRACO / 2;

    for (let py = 0; py < tamanho; py++) {
        for (let px = 0; px < tamanho; px++) {
            const x = (px + 0.5) / tamanho;
            const y = (py + 0.5) / tamanho;
            const cor = [0, 0, 0, 0];

            sobrepor(cor, MARCA, cobertura(distanciaDoFundo(x, y, raio), tamanho));

            // Desenho (as ondas) em coordenadas do conteúdo: desfaz a escala em volta do centro.
            const cx = (x - 0.5) / escala + 0.5;
            const cy = (y - 0.5) / escala + 0.5;
            const tamanhoDoTraco = tamanho * escala;

            // Além de `meioTraco` + 1 pixel a cobertura já é zero: é a tolerância da busca exata.
            const tolerancia = meioTraco + 1 / tamanhoDoTraco;

            // A onda de cima é a fantasma (45%), igual ao SVG; a de baixo é a sólida.
            sobrepor(cor, BRANCO, cobertura(distanciaDaOnda(cx, cy, centroA, tolerancia) - meioTraco, tamanhoDoTraco) * 0.45);
            sobrepor(cor, BRANCO, cobertura(distanciaDaOnda(cx, cy, centroB, tolerancia) - meioTraco, tamanhoDoTraco));

            const i = (py * tamanho + px) * 4;
            pixels[i] = Math.round(cor[0]);
            pixels[i + 1] = Math.round(cor[1]);
            pixels[i + 2] = Math.round(cor[2]);
            pixels[i + 3] = Math.round(cor[3] * 255);
        }
    }
    return pixels;
}

// ── PNG ────────────────────────────────────────────────────────────────────────────────────────
const TABELA_CRC = (() => {
    const tabela = new Int32Array(256);
    for (let n = 0; n < 256; n++) {
        let c = n;
        for (let k = 0; k < 8; k++) c = c & 1 ? 0xedb88320 ^ (c >>> 1) : c >>> 1;
        tabela[n] = c;
    }
    return tabela;
})();

function crc32(buffer) {
    let c = -1;
    for (const byte of buffer) c = TABELA_CRC[(c ^ byte) & 0xff] ^ (c >>> 8);
    return (c ^ -1) >>> 0;
}

function pedaco(tipo, dados) {
    const tamanho = Buffer.alloc(4);
    tamanho.writeUInt32BE(dados.length);
    const corpo = Buffer.concat([Buffer.from(tipo, "ascii"), dados]);
    const crc = Buffer.alloc(4);
    crc.writeUInt32BE(crc32(corpo));
    return Buffer.concat([tamanho, corpo, crc]);
}

function png(tamanho, pixels) {
    const ihdr = Buffer.alloc(13);
    ihdr.writeUInt32BE(tamanho, 0);
    ihdr.writeUInt32BE(tamanho, 4);
    ihdr[8] = 8; // 8 bits por canal
    ihdr[9] = 6; // RGBA
    ihdr[10] = 0; // deflate
    ihdr[11] = 0; // filtro adaptativo
    ihdr[12] = 0; // sem entrelaçamento

    // Uma linha = 1 byte de filtro (0 = nenhum) + os pixels.
    const linhas = Buffer.alloc(tamanho * (1 + tamanho * 4));
    for (let y = 0; y < tamanho; y++) {
        const inicio = y * (1 + tamanho * 4);
        linhas[inicio] = 0;
        pixels.copy(linhas, inicio + 1, y * tamanho * 4, (y + 1) * tamanho * 4);
    }

    return Buffer.concat([
        Buffer.from([0x89, 0x50, 0x4e, 0x47, 0x0d, 0x0a, 0x1a, 0x0a]),
        pedaco("IHDR", ihdr),
        pedaco("IDAT", deflateSync(linhas, { level: 9 })),
        pedaco("IEND", Buffer.alloc(0)),
    ]);
}

// ── Saída ──────────────────────────────────────────────────────────────────────────────────────
// `raio` 0.21875 = 28/128, o mesmo do favicon.svg.
// O `maskable` é quadrado inteiro e com o desenho a 82% do lado: o Android recorta o ícone na
// forma que o aparelho usar (círculo, squircle, gota), e só o círculo central de 80% do lado é
// zona segura. Ícone comum e maskable TÊM de ser arquivos diferentes — declarar o mesmo PNG nos
// dois `purpose` dá um ícone com a borda comida no Android ou com moldura dupla.
const ARQUIVOS = [
    { nome: "icone-192.png", tamanho: 192, raio: 0.21875, escala: 1 },
    { nome: "icone-512.png", tamanho: 512, raio: 0.21875, escala: 1 },
    { nome: "icone-maskable-192.png", tamanho: 192, raio: 0, escala: 0.82 },
    { nome: "icone-maskable-512.png", tamanho: 512, raio: 0, escala: 0.82 },
    // iOS não arredonda nem respeita transparência: aplica a máscara dele sobre o quadrado cheio.
    { nome: "apple-touch-icon.png", tamanho: 180, raio: 0, escala: 0.86 },
];

mkdirSync(DESTINO, { recursive: true });
for (const { nome, tamanho, raio, escala } of ARQUIVOS) {
    const arquivo = join(DESTINO, nome);
    writeFileSync(arquivo, png(tamanho, desenhar(tamanho, { raio, escala })));
    process.stdout.write(`${nome} (${tamanho}x${tamanho})\n`);
}
