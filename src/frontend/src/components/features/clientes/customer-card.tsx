// Card de cliente: usado na lista do celular (< md) e em qualquer lugar que mostre um cliente
// resumido. Mostra só o que decide uma ação: nome, telefone com selo de WhatsApp, tipo, cidade,
// última visita e um aviso quando o cliente está fora das mensagens de marketing.
import type { ReactNode } from "react";
import { MessageChatCircle } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { SelosDoCliente } from "@/components/features/niveis/selo-de-nivel";
import { ContactActions } from "@/components/shared/contact-actions";
import { CustomerAvatar } from "@/components/shared/customer-avatar";
import type { ClienteLista } from "@/lib/api/clientes";
import { CUSTOMER_TYPE_SHORT_LABELS } from "@/lib/labels/clientes";
import { cx } from "@/utils/cx";
import { formatPhone } from "@/utils/phone";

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
    // Formatado: o completo vem em E.164 do backend, e "5585910032003" ninguém lê nem dita.
    // O mascarado já chega pronto, então passa direto.
    const telefone = cliente.telefone ? formatPhone(cliente.telefone) : cliente.telefoneMascarado;
    // Só oferece ligar/WhatsApp com o número completo: o mascarado não disca.
    const podeContatar = !hideActions && !!cliente.telefone;
    const ultimaVisita = formatarData(cliente.ultimaVisita);

    const conteudo = (
        <div className="flex min-w-0 flex-1 items-start gap-3 text-left">
            {/* Mesmo avatar da tabela do desktop: iniciais para pessoa, prédio para empresa. Era um
                ícone de pessoa igual em todo card, que numa lista vira ruído com cara de informação. */}
            <CustomerAvatar nome={cliente.nome} tipo={cliente.tipo} className="mt-0.5 shrink-0" />
            <div className="flex min-w-0 flex-col gap-1">
                <div className="flex min-w-0 flex-wrap items-center gap-2">
                    <span className="min-w-0 truncate font-semibold text-primary">{cliente.nomeFantasia || cliente.nome}</span>
                    {/* Selo de nível (API §25; NIVEIS §1.5). `size="sm"` e `flex-wrap` na linha: em
                        390 px o selo desce para a linha de baixo em vez de empurrar o nome para fora.
                        Sem degrau e sem marca o componente não renderiza nada. */}
                    <SelosDoCliente selo={cliente.selo} nomeVip={cliente.selo?.vipNome} corVip={cliente.selo?.vipCor} size="sm" />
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

            {/* Este card era a referência do padrão de contato; agora o padrão mora no componente,
                para o pátio e as próximas telas não reinventarem com outro peso visual. */}
            {podeContatar && <ContactActions nome={cliente.nome} telefone={cliente.telefone} temWhatsApp={cliente.temWhatsApp} />}
        </div>
    );
}
