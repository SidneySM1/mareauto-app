// Aba Mensagens do detalhe (TELAS §3.6): fila da outbox filtrada por esta OS, com o estado de cada
// envio. "Tentar de novo" e "Cancelar" vivem na tela de Mensagens (módulo `mensagens`) — aqui é
// leitura mais o atalho para enviar uma mensagem avulsa, que é rota da própria OS
// (`POST /api/os/{id}/mensagem`).
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { MessageChatCircle, Send01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { RedigirComIa } from "@/components/features/ia/redigir-com-ia";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { MessagePreview } from "@/components/shared/message-preview";
import { Can } from "@/components/shared/role-gate";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import { type OsDetalhe, osApi, osKeys } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import { dataHora } from "@/lib/labels/os";
import { notify } from "@/lib/notify";

/** Cor do selo por estado da outbox — `Failed`/`Suppressed` precisam saltar aos olhos. */
const CORES: Record<string, "gray" | "brand" | "success" | "warning" | "error"> = {
    Pending: "warning",
    Sending: "brand",
    Sent: "success",
    Retry: "warning",
    Failed: "error",
    Cancelled: "gray",
    Suppressed: "gray",
};

export function AbaMensagens({ detalhe }: { detalhe: OsDetalhe }) {
    const { tenant } = useAuth();
    const osId = detalhe.os.id;
    const [enviarAberto, setEnviarAberto] = useState(false);

    const consulta = useQuery({
        queryKey: osKeys.mensagens(tenant?.id, osId),
        queryFn: () => osApi.mensagens(osId),
    });

    const itens = consulta.data?.items ?? [];

    return (
        <div className="flex flex-col gap-4">
            <div className="flex items-center justify-between gap-2">
                <h3 className="text-md font-semibold text-primary">Mensagens desta OS</h3>
                <Can permission="mensagens.enviar_avulsa">
                    <Button size="sm" color="secondary" className="min-h-11" iconLeading={Send01} onClick={() => setEnviarAberto(true)}>
                        Enviar mensagem
                    </Button>
                </Can>
            </div>

            {consulta.isError ? (
                <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />
            ) : consulta.isLoading ? (
                <SkeletonList count={3} variant="line" />
            ) : itens.length === 0 ? (
                <EmptyState
                    compact
                    icon={MessageChatCircle}
                    title="Nenhuma mensagem enviada"
                    description="As mensagens automáticas e as avulsas desta OS aparecem aqui."
                />
            ) : (
                <ul className="flex flex-col gap-2">
                    {itens.map((m) => (
                        <li key={m.id} className="flex flex-col gap-1 rounded-lg bg-secondary p-3">
                            <div className="flex flex-wrap items-center gap-2">
                                <Badge size="sm" color={CORES[m.status] ?? "gray"} type="pill-color">
                                    {m.statusRotulo}
                                </Badge>
                                <span className="text-sm font-medium text-primary">{m.eventRotulo || m.eventKey}</span>
                                <span className="text-xs text-quaternary tabular-nums">{dataHora(m.enviadaEm ?? m.agendadaPara ?? m.criadaEm)}</span>
                            </div>
                            <span className="text-xs text-tertiary tabular-nums">{m.destino}</span>
                            {m.ultimoErro && <span className="text-xs text-error-primary">{m.ultimoErro}</span>}
                            {m.tentativas > 1 && <span className="text-xs text-quaternary">{m.tentativas} tentativas</span>}
                        </li>
                    ))}
                </ul>
            )}

            <EnviarMensagemSheet open={enviarAberto} onClose={() => setEnviarAberto(false)} detalhe={detalhe} />
        </div>
    );
}

function EnviarMensagemSheet({ open, onClose, detalhe }: { open: boolean; onClose: () => void; detalhe: OsDetalhe }) {
    const queryClient = useQueryClient();
    const { tenant } = useAuth();
    const [texto, setTexto] = useState("");

    const enviar = useMutation({
        mutationFn: () => osApi.enviarMensagem(detalhe.os.id, { texto: texto.trim(), destinatario: "cliente" }),
        onSuccess: (resposta) => {
            queryClient.invalidateQueries({ queryKey: osKeys.mensagens(tenant?.id, detalhe.os.id) });
            queryClient.invalidateQueries({ queryKey: osKeys.timeline(tenant?.id, detalhe.os.id) });
            notify.success("Mensagem na fila", resposta.status === "Pending" ? "Sai na próxima janela de envio." : "Enviada.");
            setTexto("");
            onClose();
        },
        onError: (e) => notify.error("Não deu para enviar", errorMessage(e)),
    });

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Enviar mensagem ao cliente"
            description={detalhe.os.cliente.nome}
            footer={
                <div className="flex flex-col gap-2 sm:flex-row-reverse">
                    <Button
                        size="lg"
                        className="min-h-12 sm:w-40"
                        isDisabled={texto.trim().length < 2}
                        isLoading={enviar.isPending}
                        onClick={() => enviar.mutate()}
                    >
                        Enviar
                    </Button>
                    <Button size="lg" color="secondary" className="min-h-12 sm:w-32" onClick={onClose}>
                        Cancelar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                {/* IA-03 (IA.md §6): escolhe o objetivo, a IA redige e o texto CAI NA PRÉVIA abaixo
                    para a pessoa revisar. Nada sai sem o clique em Enviar. */}
                <RedigirComIa osId={detalhe.os.id} onTexto={setTexto} isDisabled={enviar.isPending} />

                <MessagePreview
                    value={texto}
                    onChange={setTexto}
                    maxLength={1000}
                    recipient={detalhe.os.cliente.nome}
                    placeholder="Escreva como você falaria no balcão."
                    footer="Vai pelo WhatsApp da oficina, respeitando a janela de envio."
                />
            </div>
        </BottomSheet>
    );
}
