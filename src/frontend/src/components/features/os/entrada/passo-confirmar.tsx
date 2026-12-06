// Passo 5 da Nova entrada: confirmar (TELAS §3.5). Resumo do que vai ser criado, prazo em chips,
// responsável, prioridade e a prévia EDITÁVEL da mensagem de recebimento (MessagePreview).
// O texto da prévia é montado aqui como rascunho; o template oficial é resolvido pelo backend quando
// `mensagemWhatsApp` vem vazio — por isso o campo é opcional no contrato.
import { useEffect } from "react";
import { useQuery } from "@tanstack/react-query";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { ChipGroup } from "@/components/shared/chip-group";
import { DateChips } from "@/components/shared/date-chips";
import { MessagePreview } from "@/components/shared/message-preview";
import { PlateBadge } from "@/components/shared/plate-badge";
import { VehiclePreview } from "@/components/shared/vehicle-preview";
import { osApi, osKeys } from "@/lib/api/os";
import type { ServiceOrderPriority } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { SERVICE_ORDER_PRIORITY_LABELS } from "@/lib/labels/base";
import { fuelLevelLabel, kmLabel } from "@/lib/labels/os";
import { useSettings } from "@/lib/settings";
import { marcaModelo, type EntradaEstado, type FotoDaEntrada } from "./estado";

const PRIORIDADES: ServiceOrderPriority[] = ["Normal", "High", "Urgent"];

export interface PassoConfirmarProps {
    estado: EntradaEstado;
    aplicar: (patch: Partial<EntradaEstado>) => void;
    fotos: FotoDaEntrada[];
}

/** Rascunho da mensagem de recebimento — primeiro nome, modelo e placa, sem preço (NOTIFICACOES). */
function rascunhoDaMensagem(estado: EntradaEstado, oficina: string | null) {
    const primeiroNome = (estado.clienteNome || "").trim().split(/\s+/)[0] || "tudo bem";
    const { familia, marca } = marcaModelo(estado);
    const carro = estado.veiculoResumo?.familia || familia || marca || "seu veículo";
    const placa = estado.veiculoResumo?.placaFormatada ?? (estado.placa ? estado.placa : null);
    const naOficina = oficina ? ` na ${oficina}` : "";
    return `Olá ${primeiroNome}! Recebemos seu ${carro}${placa ? ` (${placa})` : ""}${naOficina}. Vamos avaliar e já te avisamos por aqui. Qualquer dúvida, responda esta mensagem.`;
}

export function PassoConfirmar({ estado, aplicar, fotos }: PassoConfirmarProps) {
    const { tenant } = useAuth();
    const { oficina } = useSettings();
    const { marca, modelo, familia } = marcaModelo(estado);

    const mecanicos = useQuery({
        queryKey: osKeys.mecanicos(tenant?.id),
        queryFn: () => osApi.mecanicos(),
        staleTime: 5 * 60_000,
    });

    // Primeira vez no passo 5: monta o rascunho. Depois disso o texto é do usuário.
    useEffect(() => {
        if (!estado.mensagemWhatsApp) aplicar({ mensagemWhatsApp: rascunhoDaMensagem(estado, oficina?.nome ?? tenant?.nome ?? null) });
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, []);

    const temTelefone = !!estado.clienteTelefone && estado.clienteTemWhatsApp;

    return (
        <div className="flex flex-col gap-5">
            {/* Resumo: o recepcionista confere em 3 segundos. */}
            <section className="flex gap-3 rounded-xl bg-secondary p-3">
                <VehiclePreview
                    brand={marca || estado.veiculoResumo?.marca}
                    modelFamily={familia || estado.veiculoResumo?.familia}
                    year={estado.fipe?.modelYear ?? estado.veiculoResumo?.anoModelo ?? null}
                    imageUrl={estado.fipe?.imagemUrl ?? estado.veiculoResumo?.imagemUrl ?? null}
                    logoUrl={estado.fipe?.logoUrl ?? estado.veiculoResumo?.logoUrl ?? null}
                    category={estado.categoria}
                    size="sm"
                    className="w-28 shrink-0"
                />
                <div className="flex min-w-0 flex-col gap-1">
                    <div className="flex flex-wrap items-center gap-2">
                        <PlateBadge
                            plate={estado.veiculoResumo?.placa ?? (estado.semPlaca ? null : estado.placa)}
                            format={estado.veiculoResumo?.formatoPlaca ?? (estado.semPlaca ? "None" : undefined)}
                            size="sm"
                        />
                        <span className="truncate text-sm font-semibold text-primary">
                            {[marca || estado.veiculoResumo?.marca, familia || estado.veiculoResumo?.familia].filter(Boolean).join(" ")}
                        </span>
                    </div>
                    <p className="truncate text-sm text-tertiary">{modelo || estado.veiculoResumo?.modelo}</p>
                    <p className="truncate text-sm text-secondary">{estado.clienteNome || "Cliente do veículo"}</p>
                    <p className="text-xs text-tertiary">
                        {kmLabel(estado.km)} · {fuelLevelLabel(estado.combustivel)} ·{" "}
                        {fotos.length ? `${fotos.length} ${fotos.length === 1 ? "foto" : "fotos"}` : "sem fotos"}
                    </p>
                    <p className="line-clamp-2 text-sm text-tertiary italic">“{estado.queixa}”</p>
                </div>
            </section>

            <div className="flex flex-col gap-2">
                <span className="text-sm font-medium text-secondary">Prazo prometido</span>
                <DateChips value={estado.prazo} onChange={(prazo) => aplicar({ prazo })} withTime defaultTime="18:00" allowClear />
            </div>

            <Select
                label="Responsável"
                placeholder="Definir depois"
                options={[
                    { id: "", label: "Definir depois" },
                    ...(mecanicos.data?.items ?? []).map((m) => ({ id: m.id, label: m.nome })),
                ]}
                value={estado.mecanicoId ?? ""}
                onChange={(id) => aplicar({ mecanicoId: id || null })}
            />

            <div className="flex flex-col gap-2">
                <span className="text-sm font-medium text-secondary">Prioridade</span>
                <ChipGroup
                    aria-label="Prioridade da OS"
                    options={PRIORIDADES.map((p) => ({ id: p, label: SERVICE_ORDER_PRIORITY_LABELS[p] }))}
                    value={estado.prioridade}
                    onChange={(id) => {
                        if (id) aplicar({ prioridade: id as ServiceOrderPriority });
                    }}
                    size="md"
                />
            </div>

            <div className="flex flex-col gap-3 rounded-xl bg-secondary p-3">
                <Toggle
                    size="md"
                    label="Enviar WhatsApp de recebimento"
                    hint={temTelefone ? "O cliente recebe o link para acompanhar o serviço." : "Este cliente não tem WhatsApp cadastrado."}
                    isSelected={estado.enviarWhatsApp && temTelefone}
                    isDisabled={!temTelefone}
                    onChange={(enviarWhatsApp) => aplicar({ enviarWhatsApp })}
                />
                {estado.enviarWhatsApp && temTelefone && (
                    <MessagePreview
                        value={estado.mensagemWhatsApp}
                        onChange={(mensagemWhatsApp) => aplicar({ mensagemWhatsApp })}
                        maxLength={400}
                        recipient={estado.clienteNome || undefined}
                        footer="O link de acompanhamento é anexado pelo sistema."
                    />
                )}
            </div>
        </div>
    );
}
