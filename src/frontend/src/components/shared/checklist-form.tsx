// Formulário de checklist (TELAS §4; EXE-05). Contrato PLANO §3.23:
// `ChecklistForm { template, results, onChange(itemId, state, extra) }` — aqui `template` já vem com
// os resultados embutidos, que é como a API §9 devolve (`GET /api/execucao/os/{id}/checklists`).
//
// Duas decisões de uso:
//   · SALVA POR ITEM, não no fim: o mecânico marca, a rede da oficina cai, e o que já foi marcado
//     continua gravado (EXE-05). Cada toque no TriStateControl é um PUT.
//   · A OBSERVAÇÃO SÓ APARECE QUANDO PRECISA: em "OK" o campo fica escondido; em Atenção/Trocar/
//     Ausente ele abre, porque é aí que alguém vai ler depois. Salva ao sair do campo, não a cada
//     tecla — digitar com a mão suja já é difícil, e um PUT por letra entupiria a fila.
import { type FormEvent, useState } from "react";
import { CurrencyDollarCircle } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { TriStateControl } from "@/components/shared/tri-state-control";
import type { ChecklistDaOs, ItemDeChecklist } from "@/lib/api/execucao";
import type { ChecklistState } from "@/lib/api/types";
import { TIRE_POSITION_LABELS } from "@/lib/labels/execucao";
import { cx } from "@/utils/cx";

/** Campos extras que acompanham a resposta (nota e, em pneus, TWI e pressão). */
export interface ChecklistExtra {
    nota?: string | null;
    twiOk?: boolean | null;
    pressaoPsi?: number | null;
}

export interface ChecklistFormProps {
    /** Modelo com itens e resultados (API §9). */
    template: ChecklistDaOs;
    onChange: (itemId: string, estado: ChecklistState, extra?: ChecklistExtra) => void;
    /** "Adicionar ao orçamento" do achado (RN-25); sem a permissão, não passe a função. */
    onAddToQuote?: (item: ItemDeChecklist) => void;
    /** Item que está salvando agora (mostra o spinner no lugar certo). */
    pendingItemId?: string | null;
    isDisabled?: boolean;
    className?: string;
}

export function ChecklistForm({ template, onChange, onAddToQuote, pendingItemId, isDisabled, className }: ChecklistFormProps) {
    // Agrupa mantendo a ordem de chegada (a API já ordena por `sortOrder`).
    const grupos: { nome: string | null; itens: ItemDeChecklist[] }[] = [];
    for (const item of template.itens) {
        const nome = item.grupo ?? null;
        const ultimo = grupos[grupos.length - 1];
        if (ultimo && ultimo.nome === nome) ultimo.itens.push(item);
        else grupos.push({ nome, itens: [item] });
    }

    return (
        <div className={cx("flex flex-col gap-5", className)}>
            {grupos.map((grupo, i) => (
                <section key={grupo.nome ?? `sem-grupo-${i}`} className="flex flex-col gap-3">
                    {grupo.nome && (
                        <h3 className="text-xs font-semibold tracking-wide text-tertiary uppercase">{grupo.nome}</h3>
                    )}
                    <ul className="flex flex-col gap-3">
                        {grupo.itens.map((item) => (
                            <li key={item.id}>
                                <ItemDoChecklist
                                    item={item}
                                    onChange={onChange}
                                    onAddToQuote={onAddToQuote}
                                    isSaving={pendingItemId === item.id}
                                    isDisabled={isDisabled}
                                />
                            </li>
                        ))}
                    </ul>
                </section>
            ))}
        </div>
    );
}

interface ItemProps {
    item: ItemDeChecklist;
    onChange: (itemId: string, estado: ChecklistState, extra?: ChecklistExtra) => void;
    onAddToQuote?: (item: ItemDeChecklist) => void;
    isSaving?: boolean;
    isDisabled?: boolean;
}

function ItemDoChecklist({ item, onChange, onAddToQuote, isSaving, isDisabled }: ItemProps) {
    const [nota, setNota] = useState(item.nota ?? "");
    const [psi, setPsi] = useState(item.pressaoPsi ? String(item.pressaoPsi) : "");
    const precisaDetalhe = item.estado !== "Ok" && item.estado !== "NotChecked";
    const ehPneu = !!item.posicaoPneu;

    function salvarExtra() {
        const pressao = psi.trim() ? Number(psi.replace(/\D/g, "")) : null;
        if ((nota.trim() || null) === (item.nota ?? null) && pressao === (item.pressaoPsi ?? null)) return;
        onChange(item.id, item.estado === "NotChecked" ? "Ok" : item.estado, {
            nota: nota.trim() || null,
            pressaoPsi: pressao,
            twiOk: item.twiOk,
        });
    }

    return (
        <div
            className={cx(
                "flex flex-col gap-3 rounded-xl bg-primary p-3 ring-1 ring-secondary ring-inset",
                item.estado === "Replace" && "ring-error",
                item.estado === "Attention" && "ring-warning",
            )}
        >
            <div className="flex items-start justify-between gap-2">
                <div className="min-w-0">
                    <p className="text-md font-medium text-primary">{item.rotulo}</p>
                    {ehPneu && (
                        <p className="text-xs text-tertiary">
                            {item.posicaoPneuRotulo ?? TIRE_POSITION_LABELS[item.posicaoPneu!] ?? item.posicaoPneu}
                        </p>
                    )}
                </div>
                {isSaving && <span className="shrink-0 text-xs text-tertiary">salvando…</span>}
            </div>

            <TriStateControl
                aria-label={item.rotulo}
                value={item.estado}
                isDisabled={isDisabled}
                onChange={(estado) => onChange(item.id, estado, { nota: nota.trim() || null })}
            />

            {ehPneu && item.estado !== "NotChecked" && (
                <div className="flex flex-wrap items-end gap-3">
                    <Input
                        label="Pressão (PSI)"
                        size="sm"
                        inputMode="numeric"
                        value={psi}
                        isDisabled={isDisabled}
                        onChange={(valor) => setPsi(String(valor).replace(/\D/g, "").slice(0, 3))}
                        onBlur={salvarExtra}
                        className="w-32"
                    />
                    <Button
                        size="md"
                        color={item.twiOk ? "primary" : "secondary"}
                        className="min-h-11"
                        isDisabled={isDisabled}
                        onClick={() => onChange(item.id, item.estado, { nota: nota.trim() || null, twiOk: !item.twiOk })}
                    >
                        {item.twiOk ? "Sulco OK (TWI)" : "Marcar sulco OK"}
                    </Button>
                </div>
            )}

            {precisaDetalhe && (
                <form
                    onSubmit={(e: FormEvent) => {
                        e.preventDefault();
                        salvarExtra();
                    }}
                >
                    <Input
                        label="Observação"
                        size="sm"
                        placeholder="O que você viu"
                        value={nota}
                        isDisabled={isDisabled}
                        onChange={(valor) => setNota(String(valor).slice(0, 300))}
                        onBlur={salvarExtra}
                    />
                </form>
            )}

            {item.quoteItemId ? (
                <p className="text-xs text-success-primary">Já está no orçamento.</p>
            ) : (
                item.podeAdicionarAoOrcamento &&
                onAddToQuote && (
                    <Button
                        size="md"
                        color="secondary"
                        className="min-h-11 self-start"
                        iconLeading={CurrencyDollarCircle}
                        isDisabled={isDisabled}
                        onClick={() => onAddToQuote(item)}
                    >
                        Adicionar ao orçamento
                    </Button>
                )
            )}
        </div>
    );
}
