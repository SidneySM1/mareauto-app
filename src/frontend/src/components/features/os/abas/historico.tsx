// Aba Histórico do detalhe (TELAS §3.6, OS-08): `Timeline` de tudo que aconteceu + "Adicionar nota"
// (interna ou visível ao cliente). A nota visível ao cliente aparece no link de acompanhamento, então
// a escolha fica explícita em dois chips, não num checkbox escondido.
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Plus } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { Timeline } from "@/components/shared/timeline";
import { Can } from "@/components/shared/role-gate";
import { errorMessage } from "@/lib/api";
import { osApi, osKeys } from "@/lib/api/os";
import type { NoteVisibility } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { NOTE_VISIBILITY_LABELS } from "@/lib/labels/os";
import { notify } from "@/lib/notify";

export function AbaHistorico({ osId }: { osId: string }) {
    const { tenant } = useAuth();
    const [notaAberta, setNotaAberta] = useState(false);

    const consulta = useQuery({
        queryKey: osKeys.timeline(tenant?.id, osId),
        queryFn: () => osApi.timeline(osId),
    });

    return (
        <div className="flex flex-col gap-4">
            <div className="flex items-center justify-between gap-2">
                <h3 className="text-md font-semibold text-primary">Linha do tempo</h3>
                <Can permission="os.notas">
                    <Button size="sm" color="secondary" className="min-h-11" iconLeading={Plus} onClick={() => setNotaAberta(true)}>
                        Adicionar nota
                    </Button>
                </Can>
            </div>

            {consulta.isError ? (
                <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />
            ) : consulta.isLoading ? (
                <SkeletonList count={4} variant="line" />
            ) : (
                <Timeline items={consulta.data ?? []} emptyLabel="Nada aconteceu nesta OS ainda." />
            )}

            <NotaSheet open={notaAberta} onClose={() => setNotaAberta(false)} osId={osId} />
        </div>
    );
}

function NotaSheet({ open, onClose, osId }: { open: boolean; onClose: () => void; osId: string }) {
    const queryClient = useQueryClient();
    const { tenant } = useAuth();
    const [texto, setTexto] = useState("");
    const [visibilidade, setVisibilidade] = useState<NoteVisibility>("Internal");

    const criar = useMutation({
        mutationFn: () => osApi.criarNota(osId, { texto: texto.trim(), visibilidade }),
        onSuccess: () => {
            queryClient.invalidateQueries({ queryKey: osKeys.timeline(tenant?.id, osId) });
            queryClient.invalidateQueries({ queryKey: osKeys.detalhe(tenant?.id, osId) });
            notify.success("Nota adicionada", visibilidade === "Customer" ? "O cliente vê no link de acompanhamento." : "Só a equipe vê.");
            setTexto("");
            onClose();
        },
        onError: (e) => notify.error("Não deu para salvar a nota", errorMessage(e)),
    });

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Adicionar nota"
            footer={
                <div className="flex flex-col gap-2 sm:flex-row-reverse">
                    <Button
                        size="lg"
                        className="min-h-12 sm:w-40"
                        isDisabled={texto.trim().length < 2}
                        isLoading={criar.isPending}
                        onClick={() => criar.mutate()}
                    >
                        Salvar nota
                    </Button>
                    <Button size="lg" color="secondary" className="min-h-12 sm:w-32" onClick={onClose}>
                        Cancelar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                <div className="flex flex-col gap-1.5">
                    <label htmlFor="nota-os" className="text-sm font-medium text-secondary">
                        Nota
                    </label>
                    <textarea
                        id="nota-os"
                        rows={4}
                        maxLength={2000}
                        autoFocus
                        value={texto}
                        onChange={(e) => setTexto(e.target.value)}
                        placeholder="Ex.: cliente pediu para guardar a peça trocada"
                        className="w-full rounded-lg bg-primary px-3.5 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                    />
                </div>
                <div className="flex flex-col gap-2">
                    <span className="text-sm font-medium text-secondary">Quem vê esta nota</span>
                    <ChipGroup
                        aria-label="Visibilidade da nota"
                        options={(["Internal", "Customer"] as NoteVisibility[]).map((v) => ({ id: v, label: NOTE_VISIBILITY_LABELS[v] }))}
                        value={visibilidade}
                        onChange={(id) => {
                            if (id) setVisibilidade(id as NoteVisibility);
                        }}
                        allowEmpty={false}
                        size="md"
                    />
                </div>
            </div>
        </BottomSheet>
    );
}
