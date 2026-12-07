// Aba Chips de queixa (TELAS §3.29): os botões que a recepção toca no passo "Queixa" da Nova
// entrada. Até 20, porque é o que cabe na tela do celular sem virar rolagem infinita — e a lista
// enviada é a FINAL (o que sair daqui sai da tela de entrada).
import { useEffect, useRef, useState } from "react";
import { Plus, RefreshCw01, X } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { ApiError } from "@/lib/api";
import type { ChipsBody, ConfiguracoesCompletas } from "@/lib/api/configuracoes";
import { CFG_MAX_CHIPS, CFG_MAX_TAMANHO_CHIP } from "@/lib/labels/configuracoes";
import { notify } from "@/lib/notify";
import { Avisos, BarraDeSalvar, Secao } from "./secao";

export interface ChipsQueixaEditorProps {
    dados: ConfiguracoesCompletas;
    podeEditar: boolean;
    salvando: boolean;
    avisos: readonly string[];
    erro?: unknown;
    onSalvar: (body: ChipsBody) => void;
}

export function ChipsQueixaEditor({ dados, podeEditar, salvando, avisos, erro, onSalvar }: ChipsQueixaEditorProps) {
    const [chips, setChips] = useState<string[]>(dados.chipsQueixa ?? []);
    const [novo, setNovo] = useState("");
    const original = useRef(chips);

    useEffect(() => {
        const lista = dados.chipsQueixa ?? [];
        setChips(lista);
        original.current = lista;
    }, [dados.chipsQueixa]);

    const mensagemDeErro = erro instanceof ApiError ? (erro.fields?.chipsQueixa ?? null) : null;
    const sujo = chips.length !== original.current.length || chips.some((c, i) => c !== original.current[i]);

    const acrescentar = () => {
        const chip = novo.trim();
        if (!chip) return;
        if (chip.length > CFG_MAX_TAMANHO_CHIP) {
            notify.warning("Chip comprido demais", `Use até ${CFG_MAX_TAMANHO_CHIP} caracteres.`);
            return;
        }
        if (chips.some((c) => c.toLowerCase() === chip.toLowerCase())) {
            notify.warning("Esse chip já existe", chip);
            setNovo("");
            return;
        }
        if (chips.length >= CFG_MAX_CHIPS) {
            notify.warning("Limite de chips", `São no máximo ${CFG_MAX_CHIPS} — apague um para entrar outro.`);
            return;
        }
        setChips([...chips, chip]);
        setNovo("");
    };

    return (
        <div className="flex flex-col gap-4">
            <Avisos itens={avisos} />

            <Secao
                titulo="Chips de queixa"
                descricao="A recepção toca nestes botões no passo “Queixa” da Nova entrada, em vez de digitar."
                acao={
                    podeEditar ? (
                        <Button
                            size="md"
                            color="secondary"
                            className="min-h-11"
                            iconLeading={RefreshCw01}
                            isDisabled={salvando}
                            onClick={() => onSalvar({ restaurarPadrao: true })}
                        >
                            Restaurar padrão
                        </Button>
                    ) : undefined
                }
            >
                {podeEditar && (
                    // `linha-de-filtros` (CONTEXTO §5.4): campo e botão com a MESMA altura de 44 px.
                    <div className="linha-de-filtros flex items-end gap-2">
                        <Input
                            label="Novo chip"
                            value={novo}
                            onChange={setNovo}
                            onKeyDown={(e) => {
                                if (e.key === "Enter") {
                                    e.preventDefault();
                                    acrescentar();
                                }
                            }}
                            placeholder="Barulho na suspensão"
                            isDisabled={salvando || chips.length >= CFG_MAX_CHIPS}
                            className="flex-1"
                        />
                        <Button
                            size="md"
                            color="secondary"
                            className="shrink-0"
                            iconLeading={Plus}
                            isDisabled={salvando || !novo.trim() || chips.length >= CFG_MAX_CHIPS}
                            onClick={acrescentar}
                        >
                            Acrescentar
                        </Button>
                    </div>
                )}

                {chips.length === 0 ? (
                    <p className="text-sm text-tertiary">
                        Sem chips: o passo “Queixa” vai aceitar só texto livre. Use “Restaurar padrão” para voltar aos 16 do sistema.
                    </p>
                ) : (
                    <ul className="flex flex-wrap gap-2">
                        {chips.map((chip, indice) => (
                            <li
                                key={`${chip}-${indice}`}
                                className="flex min-h-11 items-center gap-1 rounded-full bg-secondary pr-1 pl-3 text-sm text-secondary ring-1 ring-secondary"
                            >
                                <span className="truncate">{chip}</span>
                                {podeEditar && (
                                    <button
                                        type="button"
                                        aria-label={`Remover ${chip}`}
                                        disabled={salvando}
                                        onClick={() => setChips(chips.filter((_, i) => i !== indice))}
                                        className="flex size-9 items-center justify-center rounded-full text-fg-quaternary outline-focus-ring hover:text-fg-secondary focus-visible:outline-2 disabled:cursor-not-allowed"
                                    >
                                        <X className="size-4" aria-hidden="true" />
                                    </button>
                                )}
                            </li>
                        ))}
                    </ul>
                )}

                <p className="text-xs text-tertiary">
                    {chips.length} de {CFG_MAX_CHIPS} chips. A ordem aqui é a ordem na tela de entrada.
                </p>

                <BarraDeSalvar
                    sujo={sujo}
                    salvando={salvando}
                    podeEditar={podeEditar}
                    onSalvar={() => onSalvar({ chips })}
                    onDescartar={() => setChips(original.current)}
                    aviso={
                        mensagemDeErro ? (
                            <p className="rounded-lg bg-error-primary px-3 py-2 text-sm text-error-primary">{mensagemDeErro}</p>
                        ) : undefined
                    }
                />
            </Secao>
        </div>
    );
}

export default ChipsQueixaEditor;
