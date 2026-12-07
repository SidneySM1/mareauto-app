// PIX no balcão (INTEGRACOES §7; TELAS §3.9 passo 2): QR grande para o cliente apontar o celular e
// copia-e-cola para quando a câmera não ajuda (tela riscada, luz ruim, PIX feito pelo computador).
//
// Este componente resolve um momento físico: duas pessoas de pé, uma segurando o celular, lendo um
// código de 200 caracteres. Por isso o QR tem 260 px (o suficiente para ler a 30 cm), o valor aparece
// grande em cima dele, e o botão Copiar confirma por 2,5 s no PRÓPRIO botão — quem está olhando o
// celular não vê um toast no canto da tela.
//
// O `qrSvg` vem PRONTO do backend (`QrCodeSvg.Desenhar`, módulo integracoes): aqui ele entra como
// `data:` URI num <img>, e não como HTML injetado. SVG dentro de <img> não executa script — é o
// caminho seguro, e dispensa passar pelo sanitizador (que, com `USE_PROFILES: { html: true }`,
// apagaria o SVG inteiro).
import { useEffect, useRef, useState } from "react";
import { Check, Copy01, QrCode01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { notify } from "@/lib/notify";
import { copyText } from "@/utils/copy-text";
import { cx } from "@/utils/cx";
import { formatMoney } from "@/utils/money";

export interface PixCodeProps {
    /** BR Code copia-e-cola; `null` quando a oficina não tem PIX configurado. */
    copiaECola: string | null;
    /** SVG do QR desenhado pelo backend; `null` sem PIX configurado. */
    qrSvg: string | null;
    /**
     * PNG do QR em base64, quando o PROVEDOR manda imagem em vez de só o BR Code (Asaas). Usado só
     * se não houver SVG — o nosso desenho é vetorial e lê melhor impresso.
     */
    qrPngBase64?: string | null;
    /** Valor do PIX, mostrado acima do QR. Omitido, nada é mostrado (QR sem valor). */
    valor?: number | null;
    /** Título da seção; padrão "Pagar com PIX". */
    titulo?: string;
    /** Linha explicativa abaixo do título. */
    hint?: string;
    /** Compacto: QR menor, para dentro de cards e abas. */
    compact?: boolean;
    /**
     * Linha de rodapé. O padrão fala da conciliação MANUAL, que é a verdade do PIX estático; com
     * Asaas/Stripe a baixa é automática e quem chama passa outro texto. `null` esconde a linha.
     */
    rodape?: string | null;
    className?: string;
}

/** Quanto tempo o botão fica dizendo "Copiado!" antes de voltar. */
const CONFIRMACAO_MS = 2_500;

const RODAPE_PADRAO = "A oficina confere o recebimento no extrato: o pagamento só entra na OS quando alguém registra.";

export function PixCode({ copiaECola, qrSvg, qrPngBase64, valor, titulo = "Pagar com PIX", hint, compact, rodape = RODAPE_PADRAO, className }: PixCodeProps) {
    const [copiado, setCopiado] = useState(false);
    const timer = useRef<ReturnType<typeof setTimeout> | null>(null);

    useEffect(() => () => void (timer.current && clearTimeout(timer.current)), []);

    // Sem PIX configurado o componente não finge: quem chama esconde a forma PIX inteira, e este
    // texto é a rede de segurança para o caso de a tela mostrar a seção de qualquer jeito.
    if (!copiaECola && !qrSvg && !qrPngBase64) {
        return (
            <div className={cx("flex flex-col items-center gap-2 rounded-xl bg-secondary p-4 text-center", className)}>
                <QrCode01 className="size-5 text-quaternary" aria-hidden="true" />
                <p className="text-sm text-secondary">
                    Esta oficina ainda não configurou o PIX. Receba por outra forma e peça ao dono para configurar em Configurações › Integrações.
                </p>
            </div>
        );
    }

    async function copiar() {
        if (!copiaECola) return;
        try {
            await copyText(copiaECola);
            setCopiado(true);
            if (timer.current) clearTimeout(timer.current);
            timer.current = setTimeout(() => setCopiado(false), CONFIRMACAO_MS);
        } catch {
            // Sem área de transferência (http pelo IP da rede, permissão negada): o código fica à
            // mostra abaixo e a pessoa seleciona na mão. Melhor isso do que um botão que não faz nada.
            notify.warning("Não deu para copiar", "Selecione o código abaixo e copie na mão.");
        }
    }

    return (
        <section className={cx("flex flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset", className)}>
            <header className="flex flex-col gap-0.5">
                <h3 className="text-sm font-semibold text-primary">{titulo}</h3>
                {hint && <p className="text-xs text-tertiary">{hint}</p>}
            </header>

            {valor !== null && valor !== undefined && valor > 0 && (
                <p className="text-display-xs font-semibold text-primary tabular-nums" aria-live="polite">
                    {formatMoney(valor)}
                </p>
            )}

            {(qrSvg || qrPngBase64) && (
                <div className="flex justify-center">
                    {/* Fundo branco fixo e não token: o leitor de QR precisa do contraste do papel,
                        e no tema escuro um QR claro sobre fundo escuro não lê. */}
                    <div className={cx("rounded-xl bg-white p-3", compact ? "w-40" : "w-full max-w-[260px]")}>
                        <img
                            src={qrSvg ? `data:image/svg+xml;utf8,${encodeURIComponent(qrSvg)}` : `data:image/png;base64,${qrPngBase64}`}
                            alt="QR Code do PIX desta cobrança"
                            className="block aspect-square w-full max-w-full"
                        />
                    </div>
                </div>
            )}

            {copiaECola && (
                <div className="flex flex-col gap-2">
                    <Button
                        size="lg"
                        color={copiado ? "secondary" : "primary"}
                        className="min-h-11 w-full"
                        iconLeading={copiado ? Check : Copy01}
                        onClick={copiar}
                    >
                        {copiado ? "Copiado!" : "Copiar código PIX"}
                    </Button>

                    {/* O código à mostra, selecionável: é a saída quando a cópia falha e a prova de
                        que o que foi copiado é o que está ali. `break-all` porque são 200 caracteres
                        sem espaço e a 390 px qualquer outra quebra estoura a largura. */}
                    <p
                        className="max-h-20 overflow-y-auto rounded-lg bg-secondary px-3 py-2 font-mono text-xs break-all text-tertiary select-all"
                        aria-label="Código PIX copia e cola"
                    >
                        {copiaECola}
                    </p>

                    {rodape && <p className="text-xs text-quaternary">{rodape}</p>}
                </div>
            )}
        </section>
    );
}
