// "OS em Contato" do Comercial no Início (TELAS §3.2): a fila de quem ainda não foi chamado.
//
// A ação da linha é "Registrar contato" e ela mora na OS (`os.contato_registrar`), então o card não
// tenta fazer a mutação daqui — leva para a OS com a aba certa. Duas ações no máximo por linha e o
// resto no menu é a regra de `RowActions` (CONTEXTO §5.4), e aqui há exatamente duas.
import { Phone, Target04 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { EmptyState } from "@/components/shared/empty-state";
import { PlateBadge } from "@/components/shared/plate-badge";
import { RowActions } from "@/components/shared/row-actions";
import type { OsEmContato as OsEmContatoItem } from "@/lib/api/relatorios";
import { cx } from "@/utils/cx";

export interface OsEmContatoProps {
    itens: OsEmContatoItem[];
    aviso?: string | null;
    className?: string;
}

/** "há 2 dias" — quanto tempo a OS está esperando um telefonema. */
function esperando(iso: string): string {
    const criada = new Date(iso);
    if (Number.isNaN(criada.getTime())) return "";
    const dias = Math.floor((Date.now() - criada.getTime()) / 86_400_000);
    if (dias <= 0) return "hoje";
    return `há ${dias} ${dias === 1 ? "dia" : "dias"}`;
}

export function OsEmContato({ itens, aviso, className }: OsEmContatoProps) {
    return (
        <section
            aria-labelledby="em-contato-titulo"
            className={cx("flex h-full flex-col rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset", className)}
        >
            <header className="flex items-center justify-between gap-3 border-b border-secondary px-4 py-3">
                <h2 id="em-contato-titulo" className="text-md font-semibold text-primary">
                    Para ligar
                </h2>
                {itens.length > 0 && <span className="text-sm text-tertiary tabular-nums">{itens.length}</span>}
            </header>

            {aviso ? (
                <EmptyState compact title="Não deu para calcular" description={aviso} illustration={false} />
            ) : itens.length === 0 ? (
                <EmptyState
                    compact
                    icon={Target04}
                    title="Nenhum contato na sua fila"
                    description="Quando um match do Radar cair para o Comercial, ele aparece aqui."
                    secondary={{ label: "Abrir o Radar", href: "/radar" }}
                />
            ) : (
                <ul className="flex flex-1 flex-col divide-y divide-secondary">
                    {itens.map((item) => (
                        // `key` é o id da OS; a fila reordena conforme alguém atende.
                        <li key={item.id} className="flex items-center gap-3 px-4 py-2.5">
                            <div className="min-w-0 flex-1">
                                <div className="flex items-center gap-2">
                                    <span className="truncate text-sm font-medium text-primary">{item.cliente}</span>
                                    {item.origem === "Radar" && (
                                        <Badge size="sm" color="brand">
                                            Radar
                                        </Badge>
                                    )}
                                </div>
                                <div className="flex min-w-0 items-center gap-1.5 text-xs text-tertiary">
                                    {item.placa && <PlateBadge plate={item.placa} size="sm" />}
                                    <span className="truncate">
                                        {item.veiculo ?? `OS #${item.numero}`} · {esperando(item.criadaEm)}
                                        {item.tentativas > 0 ? ` · ${item.tentativas} tentativa${item.tentativas > 1 ? "s" : ""}` : ""}
                                    </span>
                                </div>
                            </div>
                            <RowActions
                                menuLabel={`Mais ações do contato de ${item.cliente}`}
                                acoes={[
                                    {
                                        chave: "contato",
                                        rotulo: "Registrar contato",
                                        icone: Phone,
                                        href: `/os/${item.id}?acao=contato`,
                                    },
                                    { chave: "abrir", rotulo: `Abrir OS #${item.numero}`, href: `/os/${item.id}`, soNoMenu: true },
                                ]}
                            />
                        </li>
                    ))}
                </ul>
            )}
        </section>
    );
}
