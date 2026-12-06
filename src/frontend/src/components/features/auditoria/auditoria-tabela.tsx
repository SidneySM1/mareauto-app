// Trilha de auditoria: tabela no desktop (≥ md) e cards no mobile (TELAS §0, §3.30).
//
// A linha do desktop expande no lugar e mostra o diff resumido sem tirar o leitor da lista — auditoria
// se lê varrendo muitas linhas, e abrir um painel a cada uma atrapalha. "Ver tudo" dentro da expansão
// (e o toque no card, no mobile) leva ao slideout com o registro completo.
// Tabela semântica à mão (e não o Table do react-aria) porque a linha expansível precisa de uma <tr>
// extra por item, o que o modelo de coleção do react-aria não representa.
import { Fragment } from "react";
import { useQuery } from "@tanstack/react-query";
import { ChevronDown, Maximize01 } from "@untitledui/icons";
import { MobileList } from "@/components/application/table/mobile-list";
import { TableCard } from "@/components/application/table/table";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { AtorAvatar } from "@/components/features/auditoria/ator-avatar";
import { AuditoriaDiff } from "@/components/features/auditoria/auditoria-diff";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { type AuditoriaItem, auditoriaApi } from "@/lib/api/auditoria";
import { useAuth } from "@/lib/auth";
import { auditoriaDataFormatada, auditoriaHoraFormatada } from "@/lib/labels/auditoria";
import { cx } from "@/utils/cx";

export interface AuditoriaTabelaProps {
    itens: AuditoriaItem[];
    /** Fuso da oficina (`tenant.timezone`). */
    timezone?: string;
    /** Linha expandida no desktop (id do registro). */
    expandidoId: string | null;
    onExpandir: (id: string | null) => void;
    /** Abre o slideout com o registro completo. */
    onAbrir: (id: string) => void;
}

/** Selo de destaque: alteração sensível (preço após aprovação, exclusão, reabertura, reversão). */
function SeloDestaque() {
    return (
        <Badge type="pill-color" color="warning" size="sm">
            Destaque
        </Badge>
    );
}

/** "Ana Souza alterou Ordem de serviço" — a frase que resume a linha. */
function Frase({ item }: { item: AuditoriaItem }) {
    return (
        <span className="text-sm text-secondary">
            <span className="font-medium text-primary">{item.acaoRotulo}</span> {item.entidadeRotulo}
        </span>
    );
}

export function AuditoriaTabela({ itens, timezone, expandidoId, onExpandir, onAbrir }: AuditoriaTabelaProps) {
    return (
        <TableCard.Root>
            {/* ── Mobile: cards (TELAS §0) ── */}
            <MobileList
                items={itens}
                getKey={(item) => item.id}
                onOpen={(item) => onAbrir(item.id)}
                getLabel={(item) => `Ver detalhes: ${item.ator.nome} ${item.acaoRotulo} ${item.entidadeRotulo}`}
            >
                {(item) => (
                    <div className="flex min-w-0 flex-1 flex-col gap-1.5">
                        <div className="flex min-w-0 items-center gap-2">
                            <AtorAvatar ator={item.ator} size="xs" />
                            {item.destaque && <SeloDestaque />}
                        </div>
                        <Frase item={item} />
                        {item.resumo && <p className="line-clamp-2 text-xs text-tertiary">{item.resumo}</p>}
                        <p className="text-xs text-quaternary">{auditoriaDataFormatada(item.at, timezone)}</p>
                    </div>
                )}
            </MobileList>

            {/* ── Desktop: tabela com linha expansível ── */}
            <div className="hidden overflow-x-auto md:block">
                <table className="w-full">
                    <caption className="sr-only">Registros de auditoria, do mais recente para o mais antigo</caption>
                    <thead className="border-b border-secondary bg-secondary">
                        <tr>
                            <th scope="col" className="px-6 py-3 text-left text-xs font-semibold text-quaternary">
                                Quando
                            </th>
                            <th scope="col" className="px-6 py-3 text-left text-xs font-semibold text-quaternary">
                                Autor
                            </th>
                            <th scope="col" className="px-6 py-3 text-left text-xs font-semibold text-quaternary">
                                O que mudou
                            </th>
                            <th scope="col" className="px-6 py-3 text-left text-xs font-semibold text-quaternary">
                                Alterações
                            </th>
                            <th scope="col" className="px-6 py-3 text-right text-xs font-semibold text-quaternary">
                                <span className="sr-only">Detalhe</span>
                            </th>
                        </tr>
                    </thead>
                    <tbody className="divide-y divide-secondary">
                        {itens.map((item) => {
                            const aberta = expandidoId === item.id;
                            return (
                                <Fragment key={item.id}>
                                    <tr className={cx("align-top transition-colors", aberta ? "bg-secondary_alt" : "hover:bg-primary_hover")}>
                                        <td className="px-6 py-3.5 whitespace-nowrap">
                                            <span className="flex flex-col">
                                                <span className="text-sm font-medium text-primary">{auditoriaDataFormatada(item.at, timezone)}</span>
                                                <span className="text-xs text-quaternary">{auditoriaHoraFormatada(item.at, timezone)}</span>
                                            </span>
                                        </td>
                                        <td className="px-6 py-3.5">
                                            <AtorAvatar ator={item.ator} size="xs" />
                                        </td>
                                        <td className="px-6 py-3.5">
                                            <span className="flex flex-col gap-1">
                                                <span className="flex flex-wrap items-center gap-2">
                                                    <Frase item={item} />
                                                    {item.destaque && <SeloDestaque />}
                                                </span>
                                                {item.resumo && <span className="line-clamp-1 text-xs text-tertiary">{item.resumo}</span>}
                                            </span>
                                        </td>
                                        <td className="px-6 py-3.5 text-sm whitespace-nowrap text-tertiary tabular-nums">
                                            {item.alteracoes > 0 ? item.alteracoes : "—"}
                                        </td>
                                        <td className="px-6 py-3.5 text-right">
                                            <button
                                                type="button"
                                                onClick={() => onExpandir(aberta ? null : item.id)}
                                                aria-expanded={aberta}
                                                aria-label={aberta ? "Esconder alterações" : "Mostrar alterações"}
                                                className="inline-flex size-11 items-center justify-center rounded-lg text-fg-quaternary outline-focus-ring hover:bg-primary_hover hover:text-fg-quaternary_hover focus-visible:outline-2"
                                            >
                                                <ChevronDown className={cx("size-5 transition-transform", aberta && "rotate-180")} />
                                            </button>
                                        </td>
                                    </tr>
                                    {aberta && (
                                        <tr className="bg-secondary_alt">
                                            <td colSpan={5} className="px-6 pt-0 pb-4">
                                                <div className="flex flex-col gap-3 rounded-lg bg-primary p-4 ring-1 ring-secondary ring-inset">
                                                    <AuditoriaDiffDaLinha item={item} timezone={timezone} />
                                                    <Button
                                                        color="link-color"
                                                        size="sm"
                                                        iconLeading={Maximize01}
                                                        onClick={() => onAbrir(item.id)}
                                                        className="self-start"
                                                    >
                                                        Ver registro completo
                                                    </Button>
                                                </div>
                                            </td>
                                        </tr>
                                    )}
                                </Fragment>
                            );
                        })}
                    </tbody>
                </table>
            </div>
        </TableCard.Root>
    );
}

/**
 * A listagem só traz o resumo (API §21 guarda o `changesJson` para o detalhe), então a expansão busca o
 * registro. A chave de query é a MESMA do slideout, então abrir a linha e depois o painel não refaz a
 * chamada — e quem só expande não paga pelo que não abriu.
 */
function AuditoriaDiffDaLinha({ item, timezone }: { item: AuditoriaItem; timezone?: string }) {
    const { tenant } = useAuth();

    const consulta = useQuery({
        queryKey: ["auditoria", tenant?.id ?? null, "detalhe", item.id],
        queryFn: () => auditoriaApi.detalhe(item.id),
        enabled: item.alteracoes > 0,
    });

    if (item.alteracoes === 0) {
        return <p className="text-sm text-tertiary">Este registro não guarda alteração de campo.</p>;
    }
    if (consulta.isPending) return <SkeletonList count={Math.min(item.alteracoes, 3)} variant="line" />;
    if (consulta.isError) {
        // Falhar aqui não pode esconder a linha: mostra o resumo que a listagem já tem.
        return (
            <p className="text-sm text-tertiary">
                {item.resumo || "Não deu para carregar as alterações."} <span className="text-quaternary">(abra o registro completo)</span>
            </p>
        );
    }

    return <AuditoriaDiff alteracoes={consulta.data.alteracoes} timezone={timezone} limite={6} compact />;
}
