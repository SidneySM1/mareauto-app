// Ligar e WhatsApp, sempre com o MESMO peso visual.
//
// POR QUE ISTO VIROU COMPONENTE: o padrão já existia no card de cliente (os dois como botão só de
// ícone, mesma cor, mesmo tamanho, alvo de 44 px), mas cada tela refez o seu. No card do pátio o
// telefone saiu como ícone e o WhatsApp como texto, lado a lado — dois pesos diferentes para duas
// ações irmãs, e o olho lê isso como "o WhatsApp é mais importante", que não é verdade. Enquanto o
// padrão for só convenção, ele volta a divergir na próxima tela.
//
// Também centraliza a montagem dos links: `tel:` e `wa.me` exigem E.164, e havia tela montando a
// URL na mão com `replace(/\D/g, "")`, que erra em número sem o país.
import { MessageChatCircle, Phone } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { cx } from "@/utils/cx";
import { telLink, whatsAppLink } from "@/utils/phone";

export interface ContactActionsProps {
    /** Nome de quem está sendo contatado — vai no rótulo acessível de cada botão. */
    nome: string;
    /** Telefone COMPLETO. Mascarado não disca: passe `null` e os botões somem. */
    telefone: string | null | undefined;
    temWhatsApp?: boolean;
    /**
     * `icone` (padrão): dois botões quadrados, para card e linha de tabela, onde espaço é caro.
     * `rotulo`: com texto, para cabeçalho de página, onde sobra espaço e o rótulo ajuda.
     */
    variante?: "icone" | "rotulo";
    /** Texto já preenchido na conversa do WhatsApp. */
    mensagem?: string;
    className?: string;
}

export function ContactActions({ nome, telefone, temWhatsApp, variante = "icone", mensagem, className }: ContactActionsProps) {
    const tel = telLink(telefone);
    const zap = temWhatsApp ? whatsAppLink(telefone, mensagem) : null;
    if (!tel && !zap) return null;

    const comRotulo = variante === "rotulo";
    // `min-w-11` só na variante de ícone: com rótulo o botão já é largo, e forçar largura mínima
    // deixaria "Ligar" com um vão esquisito à direita.
    const base = cx("min-h-11", !comRotulo && "min-w-11");

    return (
        <div className={cx("flex shrink-0 items-center gap-1.5", className)}>
            {tel && (
                <Button
                    size="sm"
                    color="tertiary"
                    href={tel}
                    iconLeading={Phone}
                    aria-label={`Ligar para ${nome}`}
                    className={base}
                >
                    {comRotulo ? "Ligar" : undefined}
                </Button>
            )}
            {zap && (
                <Button
                    size="sm"
                    color="tertiary"
                    href={zap}
                    target="_blank"
                    rel="noreferrer"
                    iconLeading={MessageChatCircle}
                    aria-label={`Abrir WhatsApp de ${nome}`}
                    className={base}
                >
                    {comRotulo ? "WhatsApp" : undefined}
                </Button>
            )}
        </div>
    );
}
