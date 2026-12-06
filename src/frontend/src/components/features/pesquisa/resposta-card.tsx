// Uma resposta na tela de Satisfação (TELAS §3.23). Card em vez de tabela de propósito: o comentário
// é o conteúdo mais útil da linha e numa célula de tabela ele virava reticências. Em 390 px e em
// 1280 px é o mesmo card — muda só a largura e a posição do botão de retorno.
//
// A nota fica num quadrado colorido à esquerda (promotor/neutro/detrator), que é o que a pessoa
// varre com o olho; a nota baixa sem retorno ganha anel vermelho e o botão "Registrar retorno".
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { PhoneCall01 } from "@untitledui/icons";
import type { PesquisaItem } from "@/lib/api/pesquisas";
import { NPS_CATEGORY_COLORS, npsCategoryDe, pesquisaDataFormatada } from "@/lib/labels/pesquisa";
import { cx } from "@/utils/cx";
import { formatPhone } from "@/utils/phone";

/** Fundo do quadrado da nota por faixa — tokens semânticos, nunca cor literal. */
const NOTA_FUNDO: Record<"Promoter" | "Passive" | "Detractor", string> = {
    Promoter: "bg-success-solid",
    Passive: "bg-warning-solid",
    Detractor: "bg-error-solid",
};

export interface RespostaCardProps {
    item: PesquisaItem;
    /** Fuso da oficina (`tenant.timezone`). */
    timezone?: string;
    /** Abre o modal de retorno; ausente esconde o botão (sem permissão de escrita). */
    onRegistrarRetorno?: (item: PesquisaItem) => void;
}

export function RespostaCard({ item, timezone, onRegistrarRetorno }: RespostaCardProps) {
    const respondida = item.nota !== null;
    const faixa = respondida ? npsCategoryDe(item.nota!) : null;
    const telefone = item.cliente.telefone ?? item.cliente.telefoneMascarado;

    return (
        <article
            className={cx(
                "flex flex-col gap-3 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary ring-inset",
                // Nota baixa sem retorno é a única coisa nesta tela que pede ação hoje.
                item.retornoNecessario && "ring-2 ring-error_subtle",
            )}
        >
            <div className="flex items-start gap-3">
                {/* Nota */}
                {respondida ? (
                    <div
                        className={cx(
                            "flex size-12 shrink-0 items-center justify-center rounded-lg text-lg font-semibold text-white tabular-nums",
                            NOTA_FUNDO[faixa!],
                        )}
                        aria-label={`Nota ${item.nota} de 10`}
                    >
                        {item.nota}
                    </div>
                ) : (
                    <div className="flex size-12 shrink-0 items-center justify-center rounded-lg bg-secondary text-sm text-tertiary">
                        —
                    </div>
                )}

                {/* Identificação */}
                <div className="flex min-w-0 flex-1 flex-col gap-0.5">
                    <p className="truncate text-sm font-semibold text-primary">{item.cliente.nome}</p>
                    <p className="truncate text-xs text-tertiary">
                        {item.veiculo}
                        {item.placa ? ` · ${item.placa}` : ""}
                        {item.osNumero > 0 ? ` · OS #${item.osNumero}` : ""}
                    </p>
                    <p className="text-xs text-quaternary">
                        {respondida
                            ? pesquisaDataFormatada(item.respondidaEm, timezone)
                            : `Convite enviado em ${pesquisaDataFormatada(item.enviadaEm, timezone)}`}
                        {item.mecanico ? ` · ${item.mecanico.nome}` : ""}
                    </p>
                </div>

                {/* Situação */}
                <div className="flex shrink-0 flex-col items-end gap-1">
                    {faixa && (
                        <Badge size="sm" color={NPS_CATEGORY_COLORS[faixa]}>
                            {item.categoriaRotulo ?? ""}
                        </Badge>
                    )}
                    {!respondida && (
                        <Badge size="sm" color="gray">
                            Sem resposta
                        </Badge>
                    )}
                    {item.retornoFeito && (
                        <Badge size="sm" color="success">
                            Retorno feito
                        </Badge>
                    )}
                </div>
            </div>

            {item.comentario && <p className="text-sm text-secondary italic">“{item.comentario}”</p>}

            {item.retornoNotas && (
                <p className="rounded-lg bg-secondary p-3 text-xs text-tertiary">
                    <span className="font-medium text-secondary">Retorno</span>
                    {item.retornoFeitoPorNome ? ` · ${item.retornoFeitoPorNome}` : ""}: {item.retornoNotas}
                </p>
            )}

            {item.retornoNecessario && onRegistrarRetorno && (
                <div className="flex flex-col gap-2 border-t border-secondary pt-3 sm:flex-row sm:items-center sm:justify-between">
                    <p className="text-xs text-error-primary">
                        Nota baixa sem retorno. Ligue hoje{telefone ? ` para ${formatPhone(telefone)}` : ""}.
                    </p>
                    <Button
                        size="sm"
                        color="secondary"
                        iconLeading={PhoneCall01}
                        className="min-h-11 shrink-0 sm:min-h-9"
                        onClick={() => onRegistrarRetorno(item)}
                    >
                        Registrar retorno
                    </Button>
                </div>
            )}
        </article>
    );
}
