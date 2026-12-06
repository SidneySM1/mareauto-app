// Detalhe de um registro de auditoria em painel lateral (TELAS §3.30: "detalhe em slideout com diff
// antes/depois"). Busca o `changesJson` completo só quando abre — a listagem já traz o resumo, e o
// detalhe é um clique deliberado. A linha da tabela também expande inline; este painel é o caminho do
// mobile e do "ver tudo".
import { Copy01, FileSearch02 } from "@untitledui/icons";
import { useQuery } from "@tanstack/react-query";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { DetailRow, Drawer, DrawerDivider, DrawerSection } from "@/components/application/drawer/drawer";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { AuditoriaDiff } from "@/components/features/auditoria/auditoria-diff";
import { AtorAvatar } from "@/components/features/auditoria/ator-avatar";
import { auditoriaApi } from "@/lib/api/auditoria";
import { useAuth } from "@/lib/auth";
import { auditoriaDataFormatada } from "@/lib/labels/auditoria";
import { notify } from "@/lib/notify";

export interface AuditoriaDetalheSlideoutProps {
    /** Registro aberto; `null` fecha o painel (mantendo a animação de saída). */
    registroId: string | null;
    isOpen: boolean;
    onClose: () => void;
}

export function AuditoriaDetalheSlideout({ registroId, isOpen, onClose }: AuditoriaDetalheSlideoutProps) {
    const { tenant } = useAuth();
    const timezone = tenant?.timezone;

    const consulta = useQuery({
        queryKey: ["auditoria", tenant?.id ?? null, "detalhe", registroId],
        queryFn: () => auditoriaApi.detalhe(registroId!),
        enabled: isOpen && !!registroId,
    });

    const registro = consulta.data;

    async function copiarJson() {
        if (!registro?.changesJson) return;
        try {
            await navigator.clipboard.writeText(registro.changesJson);
            notify.success("JSON copiado.");
        } catch {
            notify.warning("Não deu para copiar.", "Selecione o texto e copie à mão.");
        }
    }

    return (
        <Drawer
            isOpen={isOpen}
            onClose={onClose}
            title={registro ? `${registro.ator.nome} ${registro.acaoRotulo}` : "Registro de auditoria"}
            subtitle={registro ? auditoriaDataFormatada(registro.at, timezone, { comSegundos: true }) : undefined}
        >
            {consulta.isPending && <SkeletonList count={4} variant="line" />}
            {consulta.isError && <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} compact />}

            {registro && (
                <>
                    <DrawerSection title="O que aconteceu">
                        <DetailRow label="Autor">
                            <AtorAvatar ator={registro.ator} />
                        </DetailRow>
                        <DetailRow label="Quando">{auditoriaDataFormatada(registro.at, timezone, { comSegundos: true })}</DetailRow>
                        <DetailRow label="Ação">
                            <span className="flex flex-wrap items-center gap-2">
                                {registro.acaoRotulo}
                                {registro.destaque && (
                                    <Badge type="pill-color" color="warning" size="sm">
                                        Destaque
                                    </Badge>
                                )}
                            </span>
                        </DetailRow>
                        <DetailRow label="Registro">
                            <span className="flex flex-col gap-0.5">
                                <span>{registro.entidadeRotulo}</span>
                                {/* O id é a identificação da entidade: o que permite achar a OS/cliente citado. */}
                                <span className="font-mono text-xs break-all text-quaternary">{registro.entidadeId}</span>
                            </span>
                        </DetailRow>
                        {registro.ip && <DetailRow label="IP de origem">{registro.ip}</DetailRow>}
                    </DrawerSection>

                    <DrawerDivider />

                    <DrawerSection title="Alterações">
                        <AuditoriaDiff alteracoes={registro.alteracoes} timezone={timezone} />
                    </DrawerSection>

                    {registro.changesJson && (
                        <>
                            <DrawerDivider />
                            <DrawerSection title="Registro técnico">
                                {/* Escape do diff: objeto aninhado, lista ou campo que a tradução não cobre. */}
                                <pre className="max-h-64 overflow-auto rounded-lg bg-secondary p-3 font-mono text-xs text-secondary">
                                    {formatarJson(registro.changesJson)}
                                </pre>
                                <Button color="link-gray" size="sm" iconLeading={Copy01} onClick={copiarJson} className="self-start">
                                    Copiar JSON
                                </Button>
                            </DrawerSection>
                        </>
                    )}

                    <p className="flex items-start gap-2 text-xs text-quaternary">
                        <FileSearch02 className="mt-0.5 size-4 shrink-0" />
                        A trilha de auditoria não pode ser editada nem apagada: cada registro fica como foi gravado.
                    </p>
                </>
            )}
        </Drawer>
    );
}

function formatarJson(json: string): string {
    try {
        return JSON.stringify(JSON.parse(json), null, 2);
    } catch {
        return json;
    }
}
