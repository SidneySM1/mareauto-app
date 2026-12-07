// IA-03 — "Redigir com IA" (IA.md §6): um objetivo em uma linha e o contexto da OS viram a mensagem
// de WhatsApp ao cliente.
//
// O QUE ESTE COMPONENTE **NÃO** FAZ: enviar. Ele devolve o texto a quem o chamou, que o joga no
// `MessagePreview` — a prévia editável é o padrão da casa (PLANO §3.1), e é ela que garante o
// "nada sai sem clique" de IA.md §6. Enviar continua sendo a rota da OS.
//
// O servidor valida a mensagem como o Radar valida (sem link, sem preço, no máximo 2 emojis, com o
// primeiro nome do cliente); o que falha vira o texto determinístico do objetivo, com
// `fallback: true` e o motivo. Esta tela mostra o motivo em vez de esconder: "a IA colocou preço na
// mensagem, usamos o texto padrão" é informação útil para quem vai revisar antes de mandar.
import { useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { Stars02 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { ChipGroup } from "@/components/shared/chip-group";
import { errorMessage } from "@/lib/api";
import { type MensagemDaIa, type ObjetivoDeMensagem, iaApi } from "@/lib/api/ia";
import { IA_OBJETIVOS, IA_OBJETIVO_LABELS, IA_ROTULO_FALLBACK, IA_ROTULO_IA } from "@/lib/labels/ia";
import { notify } from "@/lib/notify";

export interface RedigirComIaProps {
    osId: string;
    /** Recebe o texto redigido; quem chama o joga na prévia editável. */
    onTexto: (texto: string) => void;
    /** Objetivo inicial (ex.: a tela de atraso abre já em "avisar_atraso"). */
    objetivoInicial?: ObjetivoDeMensagem;
    isDisabled?: boolean;
}

export function RedigirComIa({ osId, onTexto, objetivoInicial = "livre", isDisabled }: RedigirComIaProps) {
    const [objetivo, setObjetivo] = useState<ObjetivoDeMensagem>(objetivoInicial);
    const [instrucao, setInstrucao] = useState("");
    const [ultima, setUltima] = useState<MensagemDaIa | null>(null);

    const redigir = useMutation({
        mutationFn: () => iaApi.mensagem(osId, { objetivo, instrucao: instrucao.trim() || null }),
        onSuccess: (resposta) => {
            setUltima(resposta);
            onTexto(resposta.mensagem);
        },
        // 403/404/429 são erros de verdade; falha de IA não chega aqui (vem como `fallback`).
        onError: (e) => notify.error("Não deu para redigir", errorMessage(e)),
    });

    return (
        <div className="flex flex-col gap-3 rounded-xl bg-secondary p-3">
            <div className="flex flex-col gap-2">
                <span className="text-sm font-medium text-secondary">O que você quer dizer?</span>
                <ChipGroup
                    aria-label="Objetivo da mensagem"
                    options={IA_OBJETIVOS.map((id) => ({ id, label: IA_OBJETIVO_LABELS[id] }))}
                    value={objetivo}
                    onChange={(id) => {
                        if (id) setObjetivo(id as ObjetivoDeMensagem);
                    }}
                    allowEmpty={false}
                    size="md"
                />
            </div>

            <Input
                size="md"
                label="Em uma linha (opcional)"
                value={instrucao}
                onChange={setInstrucao}
                placeholder="Ex.: a peça atrasou no fornecedor, chega quinta"
                maxLength={200}
                isDisabled={isDisabled || redigir.isPending}
            />

            <div className="flex flex-wrap items-center gap-2">
                <Button
                    color="secondary"
                    size="md"
                    className="min-h-11"
                    iconLeading={Stars02}
                    isDisabled={isDisabled}
                    isLoading={redigir.isPending}
                    showTextWhileLoading
                    onClick={() => redigir.mutate()}
                >
                    {ultima ? "Redigir de novo" : "Redigir com IA"}
                </Button>

                {ultima && (
                    <Badge size="sm" color={ultima.fallback ? "gray" : "brand"} type="pill-color">
                        {ultima.fallback ? IA_ROTULO_FALLBACK : IA_ROTULO_IA}
                    </Badge>
                )}
            </div>

            <p className="text-xs text-tertiary">
                {ultima?.motivo ?? "O texto cai na prévia abaixo para você revisar e editar. Nada é enviado sem o seu clique."}
            </p>
        </div>
    );
}
