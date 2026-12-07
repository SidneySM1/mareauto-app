// Passo 4 da Nova entrada: fotos (TELAS §3.5). As fotos sobem em SEGUNDO PLANO para
// `POST /api/arquivos` (API §23) enquanto o recepcionista segue para o passo 5 — a OS não espera
// upload. As que terminaram vão em `arquivos[]`; as que não, em `fotosPendentes`.
// "Pular" é permitido; só avisa quando a oficina exige fotos no check-in.
import { AlertTriangle, Check } from "@untitledui/icons";
import { PhotoGrid, type PhotoGridItem } from "@/components/shared/photo-grid";
import type { PhotoSlot } from "@/lib/api/types";
import { CHECKIN_PHOTO_SLOTS } from "@/lib/labels/os";
import { useSettings } from "@/lib/settings";
import type { FotoDaEntrada } from "./estado";

export interface PassoFotosProps {
    fotos: FotoDaEntrada[];
    onAdicionar: (files: File[], slot: PhotoSlot | null) => void;
    onRemover: (key: string) => void;
    onTentarDeNovo: (key: string) => void;
}

export function PassoFotos({ fotos, onAdicionar, onRemover, onTentarDeNovo }: PassoFotosProps) {
    const { parametros } = useSettings();
    const minimo = parametros.minCheckInPhotos;
    const exige = parametros.requireCheckInPhotos;

    const itens: PhotoGridItem[] = fotos.map((f) => ({
        id: f.key,
        url: f.previewUrl,
        slot: f.slot,
        stage: "CheckIn",
        uploadStatus: f.status === "enviada" ? "Uploaded" : f.status === "falhou" ? "Failed" : "Pending",
    }));

    const enviadas = fotos.filter((f) => f.status === "enviada").length;
    const subindo = fotos.filter((f) => f.status === "enviando").length;

    return (
        <div className="flex flex-col gap-4">
            {/* A instrução vem ANTES da grade porque é o que faz as fotos saírem no mesmo padrão em
                toda entrada — e diz, na primeira linha, que é sugestão. Foto de entrada é o que
                resolve "esse risco já estava aqui?" semanas depois; obrigar agora atrasaria o carro
                na porta, então a oficina decide em Configurações (`RequireCheckInPhotos`). */}
            <div className="flex flex-col gap-1 rounded-xl bg-secondary p-3">
                <p className="text-sm font-medium text-primary">Sugestão: dê uma volta no carro, 4 fotos</p>
                <p className="text-sm text-tertiary">
                    Os quatro cantos em diagonal — dianteira esquerda, dianteira direita, traseira direita, traseira esquerda — pegam os quatro lados e as duas
                    pontas. Depois o painel, para registrar o km. Nenhuma é obrigatória: dá para pular e completar no check-in.
                </p>
            </div>

            <PhotoGrid
                attachments={itens}
                slots={CHECKIN_PHOTO_SLOTS}
                stage="CheckIn"
                onUpload={onAdicionar}
                onDelete={(item) => onRemover(item.id)}
                onRetry={(item) => onTentarDeNovo(item.id)}
            />

            <div className="flex flex-col gap-1 text-sm">
                {fotos.length > 0 && (
                    <p className="flex items-center gap-2 text-tertiary">
                        {subindo > 0 ? (
                            <>
                                <span className="size-2 animate-pulse rounded-full bg-brand-solid motion-reduce:animate-none" />
                                {enviadas} de {fotos.length} enviadas · as que faltarem terminam depois de criar a OS
                            </>
                        ) : (
                            <>
                                <Check className="size-4 text-fg-success-primary" />
                                {fotos.length} {fotos.length === 1 ? "foto pronta" : "fotos prontas"}
                            </>
                        )}
                    </p>
                )}

                {exige && fotos.length < minimo && (
                    <p className="flex items-start gap-2 text-warning-primary">
                        <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                        Esta oficina pede {minimo} fotos antes de enviar o orçamento. Pode pular agora e completar no check-in.
                    </p>
                )}
            </div>
        </div>
    );
}
