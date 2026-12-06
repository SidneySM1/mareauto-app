// Aba Fotos do detalhe (TELAS §3.6): `PhotoGrid` por etapa, com o olho "visível ao cliente".
// Upload vai direto para `POST /api/os/{id}/anexos` (a OS já existe aqui — diferente do wizard).
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { type AnexoOs, type OsDetalhe, osApi, osKeys } from "@/lib/api/os";
import type { AttachmentStage, PhotoSlot } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { ATTACHMENT_STAGE_LABELS, ATTACHMENT_STAGE_ORDER, CHECKIN_PHOTO_SLOTS } from "@/lib/labels/os";
import { PhotoGrid } from "@/components/shared/photo-grid";
import { errorMessage } from "@/lib/api";
import { notify } from "@/lib/notify";

export function AbaFotos({ detalhe, podeEditar }: { detalhe: OsDetalhe; podeEditar: boolean }) {
    const queryClient = useQueryClient();
    const { tenant } = useAuth();
    const osId = detalhe.os.id;

    const invalidar = () => queryClient.invalidateQueries({ queryKey: osKeys.detalhe(tenant?.id, osId) });

    const enviar = useMutation({
        mutationFn: ({ files, slot, stage }: { files: File[]; slot: PhotoSlot | null; stage: AttachmentStage }) =>
            Promise.all(files.map((arquivo) => osApi.enviarAnexo(osId, { arquivo, stage, slot }))),
        onSuccess: (anexos) => {
            invalidar();
            notify.success(anexos.length === 1 ? "Foto adicionada" : `${anexos.length} fotos adicionadas`);
        },
        onError: (e) => notify.error("Não deu para enviar a foto", errorMessage(e)),
    });

    const remover = useMutation({
        mutationFn: (anexoId: string) => osApi.removerAnexo(osId, anexoId),
        onSuccess: () => {
            invalidar();
            notify.success("Foto removida");
        },
        onError: (e) => notify.error("Não deu para remover", errorMessage(e)),
    });

    const atualizar = useMutation({
        mutationFn: ({ anexoId, body }: { anexoId: string; body: { legenda?: string | null; visivelCliente?: boolean } }) =>
            osApi.atualizarAnexo(osId, anexoId, body),
        onSuccess: () => invalidar(),
        onError: (e) => notify.error("Não deu para salvar", errorMessage(e)),
    });

    // Agrupa por etapa; etapa sem foto só aparece quando dá para adicionar.
    const porEtapa = new Map<AttachmentStage, AnexoOs[]>();
    for (const anexo of detalhe.anexos) {
        if (anexo.kind !== "Photo" && anexo.kind !== "Video") continue;
        const etapa = anexo.stage ?? "Other";
        porEtapa.set(etapa, [...(porEtapa.get(etapa) ?? []), anexo]);
    }

    return (
        <div className="flex flex-col gap-6">
            {ATTACHMENT_STAGE_ORDER.map((etapa) => {
                const anexos = porEtapa.get(etapa) ?? [];
                if (anexos.length === 0 && !podeEditar) return null;
                return (
                    <section key={etapa} className="flex flex-col gap-3">
                        <h3 className="text-md font-semibold text-primary">{ATTACHMENT_STAGE_LABELS[etapa]}</h3>
                        <PhotoGrid
                            attachments={anexos}
                            slots={etapa === "CheckIn" ? CHECKIN_PHOTO_SLOTS : []}
                            stage={etapa}
                            readOnly={!podeEditar}
                            onUpload={(files, slot) => enviar.mutate({ files, slot, stage: etapa })}
                            onDelete={(item) => remover.mutate(item.id)}
                            onCaptionChange={(item, legenda) => atualizar.mutate({ anexoId: item.id, body: { legenda } })}
                            onVisibilityChange={(item, visivel) => atualizar.mutate({ anexoId: item.id, body: { visivelCliente: visivel } })}
                            emptyLabel={`Sem fotos de ${ATTACHMENT_STAGE_LABELS[etapa].toLowerCase()}.`}
                        />
                    </section>
                );
            })}
            <p className="text-xs text-quaternary">O olho em cada foto decide se o cliente vê a imagem no link de acompanhamento.</p>
        </div>
    );
}
