// Registro do service worker e aviso de versão nova (PWA — PLANO §2, Onda 2).
//
// O arquivo do worker é `public/sw.js`: fica fora do `src` de propósito, porque o Vite copia
// `public/` para `dist/` sem passar pelo bundler. Aqui mora só o lado do APP: quando registrar,
// como descobrir que existe versão nova e como aplicá-la — sempre a pedido do usuário.

/** Mesma string de `public/sw.js`. Se mudar lá, muda aqui. */
export const MENSAGEM_ATUALIZAR = "mare-pwa-atualizar";

/** Recebe a função que aplica a atualização; chamar é o que recarrega a página. */
export type OuvinteDeNovaVersao = (aplicar: () => void) => void;

interface AmbienteDoRegistro {
    /** `import.meta.env.PROD` */
    producao: boolean;
    /** `"serviceWorker" in navigator` */
    temServiceWorker: boolean;
    /** `window.isSecureContext` — https, localhost ou 127.0.0.1 */
    contextoSeguro: boolean;
}

/**
 * Decide se vale registrar o worker. Função PURA, separada para o teste cobrir os quatro casos
 * sem navegador.
 *
 * - **Só em produção**: em `vite dev` os módulos são servidos sem hash e recarregados pelo HMR.
 *   Um worker cacheando isso devolve a versão anterior do arquivo que você acabou de salvar — e o
 *   tempo perdido procurando o bug é sempre no código, nunca no cache.
 * - **Só com `navigator.serviceWorker`**: navegador antigo, ou aba anônima do Firefox.
 * - **Só em contexto seguro**: https, `localhost` ou `127.0.0.1`. Abrir o front pelo IP da rede
 *   (`http://192.168.0.10:8087`, que é como o celular do pátio alcança o Docker) NÃO é contexto
 *   seguro, e aí não existe service worker nem convite de instalação. Ver o relatório.
 */
export function deveRegistrarServiceWorker(ambiente: AmbienteDoRegistro): boolean {
    return ambiente.producao && ambiente.temServiceWorker && ambiente.contextoSeguro;
}

/** De hora em hora a aba aberta pergunta ao servidor se saiu versão nova. */
const INTERVALO_DE_CONFERENCIA_MS = 60 * 60 * 1000;

/** Se a troca de worker não acontecer, recarrega assim mesmo: botão que não faz nada é pior. */
const ESPERA_ATE_RECARREGAR_MS = 3000;

const ouvintes = new Set<OuvinteDeNovaVersao>();
let esperando: ServiceWorker | null = null;
let jaRegistrou = false;
let recarregando = false;

/** Troca o worker parado pelo novo e recarrega. Só é chamada a partir do toast. */
function aplicarAtualizacao() {
    const alvo = esperando;
    if (!alvo || recarregando) return;

    const recarregar = () => {
        if (recarregando) return;
        recarregando = true;
        window.location.reload();
    };

    // O `activate` do worker novo chama `clients.claim()`, e é isso que dispara `controllerchange`.
    navigator.serviceWorker.addEventListener("controllerchange", recarregar, { once: true });
    alvo.postMessage({ tipo: MENSAGEM_ATUALIZAR });
    window.setTimeout(recarregar, ESPERA_ATE_RECARREGAR_MS);
}

function anunciarNovaVersao(worker: ServiceWorker) {
    esperando = worker;
    for (const ouvinte of ouvintes) ouvinte(aplicarAtualizacao);
}

/**
 * Avisa quando existe uma versão nova baixada e esperando. Devolve a função que cancela a
 * inscrição. Quem se inscreve depois de a versão já ter sido detectada é avisado na hora — a
 * ordem entre o registro (em `main.tsx`) e a montagem do componente não importa.
 */
export function aoDetectarNovaVersao(ouvinte: OuvinteDeNovaVersao): () => void {
    ouvintes.add(ouvinte);
    if (esperando) ouvinte(aplicarAtualizacao);
    return () => {
        ouvintes.delete(ouvinte);
    };
}

function observarRegistro(registro: ServiceWorkerRegistration) {
    // Já havia uma versão nova baixada antes desta aba abrir.
    if (registro.waiting && navigator.serviceWorker.controller) anunciarNovaVersao(registro.waiting);

    registro.addEventListener("updatefound", () => {
        const novo = registro.installing;
        if (!novo) return;
        novo.addEventListener("statechange", () => {
            // Sem `controller` esta é a PRIMEIRA instalação: não há o que atualizar, e um toast de
            // "versão nova" na primeira visita assusta sem motivo.
            if (novo.state === "installed" && navigator.serviceWorker.controller) anunciarNovaVersao(novo);
        });
    });

    const conferir = () => void registro.update().catch(() => undefined);
    window.setInterval(conferir, INTERVALO_DE_CONFERENCIA_MS);
    // O tablet da recepção fica aberto o dia inteiro; o celular do mecânico volta do bolso. Nos
    // dois casos é ao voltar para a tela que vale perguntar se saiu versão nova.
    document.addEventListener("visibilitychange", () => {
        if (document.visibilityState === "visible") conferir();
    });
}

/**
 * Registra `/sw.js`. Idempotente: chamar duas vezes não registra duas vezes. É chamada uma única
 * vez, em `main.tsx`.
 */
export function registrarServiceWorker(): void {
    if (jaRegistrou) return;

    const ambiente: AmbienteDoRegistro = {
        producao: import.meta.env.PROD,
        temServiceWorker: typeof navigator !== "undefined" && "serviceWorker" in navigator,
        contextoSeguro: typeof window !== "undefined" && window.isSecureContext,
    };

    if (!deveRegistrarServiceWorker(ambiente)) {
        if (ambiente.producao && ambiente.temServiceWorker && !ambiente.contextoSeguro) {
            // Caso real e confuso: pelo IP da rede o app abre, funciona e simplesmente não instala,
            // sem nenhum erro. Melhor dizer o motivo no console do que deixar procurar.
            console.info("[PWA] Sem service worker: a origem não é segura. Use https, localhost ou 127.0.0.1.");
        }
        return;
    }

    jaRegistrou = true;
    window.addEventListener("load", () => {
        navigator.serviceWorker
            // `updateViaCache: "none"` obriga o navegador a buscar o `/sw.js` na rede em vez de
            // servir o do cache HTTP. Sem isso um `Cache-Control` longo no servidor pode segurar
            // uma versão antiga do worker por até 24 h.
            .register("/sw.js", { scope: "/", updateViaCache: "none" })
            .then(observarRegistro)
            .catch((erro) => console.warn("[PWA] Não deu para registrar o service worker:", erro));
    });
}
