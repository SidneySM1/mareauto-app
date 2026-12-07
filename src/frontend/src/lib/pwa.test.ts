// Os arquivos de `public/` e o `index.html` entram aqui como TEXTO (`?raw`, do Vite) em vez de
// `node:fs`: `tsconfig.app.json` não liga os tipos do Node, e o importador do Vite é quem o
// próprio app usa. Importar também prova que o arquivo existe — um ícone renomeado derruba o
// teste na importação, antes de qualquer `expect`.
import { describe, expect, it } from "vitest";
import { MENSAGEM_ATUALIZAR, deveRegistrarServiceWorker } from "@/lib/pwa";
import indexHtml from "../../index.html?raw";
import manifestTexto from "../../public/manifest.webmanifest?raw";
import swTexto from "../../public/sw.js?raw";

/** O arquivo sem os comentários — para procurar CÓDIGO sem esbarrar no texto que fala dele. */
const swSemComentarios = swTexto.replace(/^\s*\/\/.*$/gm, "");

describe("deveRegistrarServiceWorker", () => {
    const base = { producao: true, temServiceWorker: true, contextoSeguro: true };

    it("registra quando é produção, o navegador tem suporte e a origem é segura", () => {
        expect(deveRegistrarServiceWorker(base)).toBe(true);
    });

    // Em `vite dev` os módulos vêm sem hash e o HMR recarrega sozinho. Um worker cacheando isso
    // devolve a versão anterior do arquivo que acabou de ser salvo, e a caçada ao bug vai para o
    // lugar errado.
    it("não registra em desenvolvimento", () => {
        expect(deveRegistrarServiceWorker({ ...base, producao: false })).toBe(false);
    });

    it("não registra sem suporte do navegador", () => {
        expect(deveRegistrarServiceWorker({ ...base, temServiceWorker: false })).toBe(false);
    });

    // É o caso do celular do pátio abrindo `http://192.168.0.10:8087`: o app funciona e
    // simplesmente não instala. Ver o relatório para como testar no aparelho.
    it("não registra fora de contexto seguro", () => {
        expect(deveRegistrarServiceWorker({ ...base, contextoSeguro: false })).toBe(false);
    });
});

describe("contrato com o public/sw.js", () => {
    // `tsc` não liga os dois lados: `lib/pwa.ts` é TypeScript e `public/sw.js` é um arquivo que o
    // bundler nem olha. Se as strings divergirem, o botão "Atualizar agora" fica mudo — sem erro,
    // sem log, sem nada. Este teste é a única amarração entre os dois.
    it("a mensagem de atualizar é a mesma dos dois lados", () => {
        const declarada = swTexto.match(/const MENSAGEM_ATUALIZAR = "([^"]+)"/)?.[1];

        expect(declarada).toBeDefined();
        expect(declarada).toBe(MENSAGEM_ATUALIZAR);
    });

    // Se o `install` passar a chamar `skipWaiting`, a versão nova assume no meio do check-in e a
    // página recarrega com as fotos ainda não enviadas. É a decisão central do worker.
    it("o install não assume o controle sozinho", () => {
        const instalacao = swSemComentarios.slice(
            swSemComentarios.indexOf('addEventListener("install"'),
            swSemComentarios.indexOf('addEventListener("activate"'),
        );

        expect(instalacao).not.toBe("");
        expect(instalacao).not.toContain("skipWaiting()");
        // Quem troca o worker é a mensagem da UI, e só ela.
        expect(swSemComentarios.match(/skipWaiting\(\)/g)).toHaveLength(1);
    });
});

describe("manifest", () => {
    const manifest = JSON.parse(manifestTexto);

    it("é instalável: nome, escopo, display e orientação", () => {
        expect(manifest.name).toBe("Maré Auto");
        expect(manifest.short_name).toBe("Maré");
        expect(manifest.lang).toBe("pt-BR");
        expect(manifest.display).toBe("standalone");
        expect(manifest.orientation).toBe("portrait-primary");
        // O escopo do manifest TEM de conter o escopo do worker (`/`), senão o app instalado abre
        // rotas fora do escopo no navegador comum, com barra de endereço e tudo.
        expect(manifest.scope).toBe("/");
        expect(manifest.start_url).toBe("/");
    });

    // A cor da barra do Android e do splash vem daqui, e o fundo é o `--color-bg-primary` do tema
    // claro. Ficam fixos no teste porque `styles/globals.css` NÃO pode ser lido: `?raw` em CSS
    // passa pelo @tailwindcss/vite e volta string vazia (conferido). Então o que dá para travar é
    // o valor e o acordo entre manifest e index.html — se um mudar sem o outro, cai aqui.
    it("a cor do tema é a Brand/600 do .theme-mare e bate com o index.html", () => {
        expect(manifest.theme_color).toBe("#0e7490");
        expect(manifest.background_color).toBe("#ffffff");
        expect(indexHtml).toContain(`<meta name="theme-color" content="${manifest.theme_color}" />`);
    });

    it("tem 192, 512 e um maskable PRÓPRIO", () => {
        const tamanhos = (proposito: string) =>
            manifest.icons.filter((i: { purpose: string }) => i.purpose === proposito).map((i: { sizes: string }) => i.sizes);

        expect(tamanhos("any")).toEqual(["192x192", "512x512"]);
        // Declarar o mesmo PNG como `any` e `maskable` dá ícone com a borda comida no Android: a
        // zona segura do maskable é só o círculo central de 80% do lado.
        expect(tamanhos("maskable")).toEqual(["192x192", "512x512"]);

        const arquivos = manifest.icons.map((i: { src: string }) => i.src);
        expect(new Set(arquivos).size).toBe(arquivos.length);
    });

    it("todo ícone declarado existe de verdade em public/icons", () => {
        // `import.meta.glob` é resolvido no build: as chaves são os arquivos que EXISTEM.
        const existentes = new Set(Object.keys(import.meta.glob("../../public/icons/*.png")).map((caminho) => caminho.replace("../../public", "")));

        for (const icone of manifest.icons) expect(existentes).toContain(icone.src);
        expect(existentes).toContain("/icons/apple-touch-icon.png");
    });
});

describe("index.html", () => {
    it("aponta para o manifest, para o ícone da Apple e para o modo tela cheia do iOS", () => {
        expect(indexHtml).toContain('<link rel="manifest" href="/manifest.webmanifest" />');
        expect(indexHtml).toContain('href="/icons/apple-touch-icon.png"');
        expect(indexHtml).toContain('name="apple-mobile-web-app-capable" content="yes"');
        expect(indexHtml).toContain('name="apple-mobile-web-app-title" content="Maré"');
    });

    // Sistema interno, e as páginas públicas carregam dado de cliente atrás de token: uma OS
    // indexada é uma OS vazada.
    it("pede para não ser indexado", () => {
        expect(indexHtml).toContain('name="robots" content="noindex, nofollow"');
    });

    // O cliente recebe `/p/...` por WhatsApp. Sem cartão chega uma URL pelada com um token enorme,
    // que parece golpe. O crawler não roda JavaScript, então o cartão é o da oficina, não o da OS.
    it("tem cartão de link com imagem que existe", () => {
        expect(indexHtml).toContain('property="og:type" content="website"');
        expect(indexHtml).toContain('property="og:site_name" content="Maré Auto"');
        expect(indexHtml).toContain('property="og:locale" content="pt_BR"');
        expect(indexHtml).toContain('property="og:image:width" content="512"');
        expect(indexHtml).toContain('name="twitter:card" content="summary"');

        const imagem = indexHtml.match(/property="og:image" content="%URL_PUBLICA%(\/icons\/[\w.-]+)"/)?.[1];
        const existentes = Object.keys(import.meta.glob("../../public/icons/*.png")).map((caminho) => caminho.replace("../../public", ""));
        expect(existentes).toContain(imagem);
    });
});
