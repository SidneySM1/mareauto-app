// Aviso de versão nova do PWA.
//
// Sem componente visível próprio: é um ouvinte montado na casca (main.tsx) que, quando o service
// worker termina de baixar uma versão nova, abre um toast no MESMO sistema do resto do app
// (sonner + `IconNotification`, igual ao `lib/notify.tsx`) oferecendo "Atualizar agora".
//
// NÃO RECARREGA SOZINHO, e esta é a regra: o mecânico pode estar no meio de um check-in com seis
// fotos tiradas e nada gravado ainda. Trocar a página por baixo dele perderia tudo. A versão nova
// fica parada (o `install` do worker não chama `skipWaiting`) até alguém tocar no botão.
//
// POR QUE `toast.custom` E NÃO `notify.*`: o `notify` de hoje expõe só título e descrição, e um
// toast sem BOTÃO não oferece nada — não dá para "oferecer Atualizar agora" com ele. Então o toast
// com ação usa o mesmo `IconNotification` que o `notify` usa por dentro, passando o `confirmLabel`
// que o helper ainda não repassa; o `notify` entra no aviso seguinte, que não tem ação. O caminho
// certo no futuro é um `notify.acao(titulo, descricao, { rotulo, aoConfirmar })` em `lib/notify.tsx`
// — arquivo que não é deste pacote de trabalho.
import { useEffect } from "react";
import { RefreshCcw01 } from "@untitledui/icons";
import { toast } from "sonner";
import { IconNotification } from "@/components/application/notifications/notifications";
import { notify } from "@/lib/notify";
import { aoDetectarNovaVersao } from "@/lib/pwa";

export const TITULO_NOVA_VERSAO = "Nova versão do Maré Auto";
export const DESCRICAO_NOVA_VERSAO = "Atualize quando terminar o que está fazendo. Nada do que está na tela se perde até você tocar.";
export const ROTULO_ATUALIZAR = "Atualizar agora";
export const ROTULO_ADIAR = "Agora não";

interface ConteudoProps {
    aoAtualizar: () => void;
    aoFechar: () => void;
}

/** O conteúdo do toast, separado para o teste de render conseguir montar sem service worker. */
export function AvisoDeNovaVersao({ aoAtualizar, aoFechar }: ConteudoProps) {
    return (
        <IconNotification
            color="brand"
            icon={RefreshCcw01}
            title={TITULO_NOVA_VERSAO}
            description={DESCRICAO_NOVA_VERSAO}
            dismissLabel={ROTULO_ADIAR}
            confirmLabel={ROTULO_ATUALIZAR}
            onClose={aoFechar}
            onConfirm={aoAtualizar}
        />
    );
}

export function PwaUpdateToast() {
    useEffect(
        () =>
            aoDetectarNovaVersao((aplicar) => {
                toast.custom(
                    (id) => (
                        <AvisoDeNovaVersao
                            aoAtualizar={() => {
                                toast.dismiss(id);
                                // No 4G do pátio o recarregamento demora: sem este aviso o toque
                                // parece não ter feito nada e o usuário toca de novo.
                                notify.success("Atualizando o Maré Auto", "A página vai recarregar em instantes.");
                                aplicar();
                            }}
                            aoFechar={() => toast.dismiss(id)}
                        />
                    ),
                    // Fica até alguém decidir: um toast de 4 segundos no bolso do mecânico some
                    // antes de ser lido, e a versão nova ficaria esperando sem ninguém saber.
                    { duration: Infinity },
                );
            }),
        [],
    );

    return null;
}
