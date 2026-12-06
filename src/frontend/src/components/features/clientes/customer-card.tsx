// Card de cliente: usado na lista do celular (< md) e em qualquer lugar que mostre um cliente
// resumido. Mostra só o que decide uma ação: nome, telefone com selo de WhatsApp, tipo, cidade,
// última visita e um aviso quando o cliente está fora das mensagens de marketing.
import type { ReactNode } from "react";
import { Building02, MessageChatCircle, Phone, User01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import type { ClienteLista } from "@/lib/api/clientes";
import { CUSTOMER_TYPE_SHORT_LABELS } from "@/lib/labels/clientes";
import { telLink, whatsAppLink } from "@/utils/phone";
import { cx } from "@/utils/cx";

export interface CustomerCardProps {
    cliente: ClienteLista;
    /** Abre a ficha; sem isto o card é só leitura. */
    onOpen?: (cliente: ClienteLista) => void;
    /** Esconde Ligar/WhatsApp (ex.: dentro de um seletor). */
    hideActions?: boolean;
    /** Conteúdo extra no pé do card (ex.: veículos do cliente). */
    footer?: ReactNode;
    compact?: boolean;
    className?: string;
}

function formatarData(iso: string | null) {
    if (!iso) return null;
    return new Date(iso).toLocaleDateString("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric" });
}

export function CustomerCard({ cliente, onOpen, hideActions, footer, compact, className }: CustomerCardProps) {
    const telefone = cliente.telefone ?? cliente.telefoneMascarado;
    const Icone = cliente.tipo === "Company" ? Building02 : User01;
    // Só oferece ligar/WhatsApp com o número completo: o mascarado não disca.
    const podeContatar = !hideActions && !!cliente.telefone;
    const ultimaVisita = formatarData(cliente.ultimaVisita);

    const conteudo = (
        <div className="flex min-w-0 flex-1 items-start gap-3 text-left">
            <span className="mt-0.5 flex size-9 shrink-0 items-center justify-center rounded-full bg-brand-primary text-fg-brand-primary">
                <Icone className="size-4.5" />
            </span>
            <div className="flex min-w-0 flex-col gap-1">
                <div className="flex min-w-0 flex-wrap items-center gap-2">
                    <span className="truncate font-semibold text-primary">{cliente.nomeFantasia || cliente.nome}</span>
                    <Badge color="gray" size="sm" type="modern">
                        {CUSTOMER_TYPE_SHORT_LABELS[cliente.tipo]}
                    </Badge>
                    {!cliente.ativo && (
                        <Badge color="gray" size="sm" type="pill-color">
                            Inativo
                        </Badge>
                    )}
                </div>
                <span className="flex flex-wrap items-center gap-x-2 gap-y-1 text-sm text-tertiary">
                    <span className="tabular-nums">{telefone ?? "sem telefone"}</span>
                    {cliente.temWhatsApp && (
                        <span className="inline-flex items-center gap-1 text-success-primary">
                            <MessageChatCircle className="size-3.5" />
                            WhatsApp
                        </span>
                    )}
                </span>
                {!compact && (
                    <span className="flex flex-wrap gap-x-3 text-xs text-quaternary">
                        {cliente.cidade && <span>{cliente.cidade}</span>}
                        <span>{ultimaVisita ? `Última visita ${ultimaVisita}` : "Nunca visitou"}</span>
                        {!cliente.consentimentos.marketing && <span>Sem novidades por WhatsApp</span>}
                    </span>
                )}
                {footer}
            </div>
        </div>
    );

    return (
        <div className={cx("flex items-start gap-2 rounded-xl bg-primary p-3 ring-1 ring-secondary ring-inset", className)}>
            {onOpen ? (
                <button
                    type="button"
                    onClick={() => onOpen(cliente)}
                    aria-label={`Abrir ficha de ${cliente.nome}`}
                    className="flex min-h-11 min-w-0 flex-1 outline-focus-ring focus-visible:outline-2 focus-visible:outline-offset-2"
                >
                    {conteudo}
                </button>
            ) : (
                conteudo
            )}

            {podeContatar && (
                <div className="flex shrink-0 gap-1">
                    <Button
                        color="tertiary"
                        size="sm"
                        iconLeading={Phone}
                        href={telLink(cliente.telefone) ?? undefined}
                        aria-label={`Ligar para ${cliente.nome}`}
                        className="min-h-11 min-w-11"
                    />
                    {cliente.temWhatsApp && (
                        <Button
                            color="tertiary"
                            size="sm"
                            iconLeading={MessageChatCircle}
                            href={whatsAppLink(cliente.telefone) ?? undefined}
                            target="_blank"
                            rel="noreferrer"
                            aria-label={`Abrir WhatsApp de ${cliente.nome}`}
                            className="min-h-11 min-w-11"
                        />
                    )}
                </div>
            )}
        </div>
    );
}
