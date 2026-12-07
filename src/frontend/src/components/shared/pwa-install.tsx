// Convite para instalar o Maré Auto na tela inicial do celular.
//
// Quem decide QUANDO o convite pode aparecer é o navegador: ele dispara `beforeinstallprompt`
// depois de achar que o app vale (manifest válido, service worker registrado, contexto seguro,
// alguma interação). O convite próprio existe porque a faixa nativa do Chrome é fácil de ignorar
// e some; esta fica discreta no rodapé, com o ícone e o nome do app.
//
// REGRAS, nesta ordem:
//  1. já instalado (`display-mode: standalone`) → nunca aparece;
//  2. já dispensado → nunca mais aparece (localStorage, por aparelho);
//  3. em tela de cliente ou em tela cheia → não aparece (ver `podeConvidar`).
import { useEffect, useState } from "react";
import { Download01 } from "@untitledui/icons";
import { useLocation } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { CloseButton } from "@/components/base/buttons/close-button";

/** Por aparelho e por navegador: dispensar no celular não dispensa no computador. */
export const CHAVE_DISPENSADO = "mare-pwa-instalar-dispensado";

export const TITULO_CONVITE = "Instalar o Maré Auto";
export const DESCRICAO_CONVITE = "Fica na tela inicial, abre em tela cheia e carrega mais rápido no pátio.";
export const ROTULO_INSTALAR = "Instalar";
export const ROTULO_DISPENSAR = "Dispensar o convite de instalação";

/** O evento do Chrome/Edge; o TypeScript não tem o tipo porque ele não é padrão. */
interface EventoDeInstalacao extends Event {
    prompt: () => Promise<void>;
    userChoice: Promise<{ outcome: "accepted" | "dismissed" }>;
}

// Telas onde o convite estorva ou não faz sentido.
const PREFIXOS_SEM_CONVITE = [
    // `/p/*` é o link público do CLIENTE (acompanhamento da OS, aprovação de orçamento, pesquisa).
    // Convidar o dono do carro a instalar o sistema da oficina é convite para a pessoa errada.
    "/p/",
    // Antes de entrar não dá para saber quem é, e a tela de login já tem uma ação primária só.
    "/login",
    "/convite/",
    "/recuperar-senha",
    "/redefinir-senha/",
    // Tela cheia: o Radar é um cartão por tela e os assistentes ocupam tudo. Uma faixa flutuante
    // por cima cobriria justamente a ação que a tela existe para oferecer.
    "/radar",
    "/os/nova",
];

/** Sufixos de assistente em tela cheia (`/os/:id/checkin`, `/os/:id/entrega`). */
const SUFIXOS_SEM_CONVITE = ["/checkin", "/entrega"];

/** Pura, para o teste cobrir rota por rota. */
export function podeConvidar(caminho: string): boolean {
    if (PREFIXOS_SEM_CONVITE.some((prefixo) => caminho === prefixo || caminho.startsWith(prefixo))) return false;
    return !SUFIXOS_SEM_CONVITE.some((sufixo) => caminho.endsWith(sufixo));
}

/** `true` quando o app já está rodando instalado (Android/desktop) ou na tela inicial do iOS. */
function jaInstalado(): boolean {
    if (typeof window === "undefined") return false;
    const comoApp = window.matchMedia?.("(display-mode: standalone)").matches ?? false;
    const noIos = (window.navigator as Navigator & { standalone?: boolean }).standalone === true;
    return comoApp || noIos;
}

function foiDispensado(): boolean {
    try {
        return localStorage.getItem(CHAVE_DISPENSADO) === "1";
    } catch {
        // Aba anônima ou armazenamento bloqueado: sem memória, mas o convite continua dispensável
        // dentro da sessão.
        return false;
    }
}

function marcarDispensado() {
    try {
        localStorage.setItem(CHAVE_DISPENSADO, "1");
    } catch {
        // Idem: não ter onde gravar não pode derrubar a tela.
    }
}

interface ConviteProps {
    aoInstalar: () => void;
    aoDispensar: () => void;
}

/** A faixa em si, sem nenhuma dependência do navegador — é o que o teste de render monta. */
export function ConviteDeInstalacao({ aoInstalar, aoDispensar }: ConviteProps) {
    return (
        <div
            role="region"
            aria-label={TITULO_CONVITE}
            // Acima da barra inferior (64 px) e da área segura do aparelho no celular; canto
            // inferior direito no desktop.
            className="fixed inset-x-4 bottom-[calc(5rem+env(safe-area-inset-bottom,0px))] z-30 flex items-start gap-3 rounded-xl bg-primary_alt p-4 shadow-lg ring-1 ring-secondary lg:inset-x-auto lg:right-6 lg:bottom-6 lg:w-96"
        >
            <img src="/icons/icone-192.png" alt="" aria-hidden="true" width={40} height={40} className="size-10 shrink-0 rounded-lg" />

            <div className="flex min-w-0 flex-1 flex-col gap-3">
                <div className="flex flex-col gap-0.5">
                    <p className="text-sm font-semibold text-primary">{TITULO_CONVITE}</p>
                    <p className="text-sm text-tertiary">{DESCRICAO_CONVITE}</p>
                </div>
                <Button size="sm" color="primary" iconLeading={Download01} className="min-h-11 self-start" onClick={aoInstalar}>
                    {ROTULO_INSTALAR}
                </Button>
            </div>

            <CloseButton size="sm" label={ROTULO_DISPENSAR} onPress={aoDispensar} />
        </div>
    );
}

export function PwaInstall() {
    const { pathname } = useLocation();
    const [evento, setEvento] = useState<EventoDeInstalacao | null>(null);

    useEffect(() => {
        if (jaInstalado() || foiDispensado()) return;

        const aoPoderInstalar = (e: Event) => {
            // Sem isto o Chrome mostra a faixa dele por cima da nossa.
            e.preventDefault();
            setEvento(e as EventoDeInstalacao);
        };
        const aoInstalar = () => setEvento(null);

        window.addEventListener("beforeinstallprompt", aoPoderInstalar);
        window.addEventListener("appinstalled", aoInstalar);
        return () => {
            window.removeEventListener("beforeinstallprompt", aoPoderInstalar);
            window.removeEventListener("appinstalled", aoInstalar);
        };
    }, []);

    if (!evento || !podeConvidar(pathname)) return null;

    return (
        <ConviteDeInstalacao
            aoInstalar={() => {
                // O evento só pode ser usado UMA vez: some da tela antes de abrir o diálogo nativo.
                setEvento(null);
                void evento.prompt();
                // Quem fecha o diálogo nativo sem instalar não é marcado como "dispensado": o
                // navegador segura o próximo `beforeinstallprompt` por bastante tempo sozinho, e
                // gravar aqui tiraria para sempre a chance de quem só fechou sem querer.
            }}
            aoDispensar={() => {
                setEvento(null);
                marcarDispensado();
            }}
        />
    );
}
