// Passo 3 da Nova entrada: queixa, km e combustível (TELAS §3.5).
// Os chips de queixa vêm de Configurações (`chipsQueixa`) e INSEREM texto no campo em vez de
// substituir: o relato do cliente é a fonte da verdade e a recepção só ganha velocidade.
// Km menor que o último é aviso, nunca bloqueio (PLANO §6.33).
import { useRef } from "react";
import { Clock } from "@untitledui/icons";
import { Toggle } from "@/components/base/toggle/toggle";
import { ChipGroup } from "@/components/shared/chip-group";
import { KmInput } from "@/components/shared/km-input";
import { FUEL_LEVEL_CHIPS } from "@/lib/labels/os";
import { useSettings } from "@/lib/settings";
import type { EntradaEstado } from "./estado";

export interface PassoQueixaProps {
    estado: EntradaEstado;
    aplicar: (patch: Partial<EntradaEstado>) => void;
    /** Último km conhecido do veículo, para o aviso de correção. */
    ultimoKm?: number | null;
}

export function PassoQueixa({ estado, aplicar, ultimoKm }: PassoQueixaProps) {
    const { chipsQueixa } = useSettings();
    const textarea = useRef<HTMLTextAreaElement>(null);

    function inserirChip(texto: string) {
        const atual = estado.queixa.trim();
        const novo = atual ? `${atual}; ${texto}` : texto;
        aplicar({ queixa: novo });
        textarea.current?.focus();
    }

    return (
        <div className="flex flex-col gap-5">
            {chipsQueixa.length > 0 && (
                <div className="flex flex-col gap-2">
                    <span className="text-sm font-medium text-secondary">Queixas comuns</span>
                    {/* QUEBRA em linhas, com expansor. Era uma fila rolável e os 16 chips padrão (até
                        20 configuráveis) ficavam escondidos atrás da borda em 390 px: a recepção via
                        quatro e achava que eram quatro. Quebrar os 16 inteiros daria umas seis linhas
                        e empurraria o campo obrigatório para fora da tela, então mostra 8 e o resto
                        vem num toque. Encolher o chip não serve: abaixo de 44 px o alvo fica pequeno
                        para quem está com a mão suja. */}
                    <ChipGroup
                        aria-label="Queixas comuns"
                        options={chipsQueixa.map((c) => ({ id: c, label: c }))}
                        value={null}
                        onChange={(id) => {
                            if (id) inserirChip(id);
                        }}
                        allowEmpty
                        maxVisible={8}
                    />
                </div>
            )}

            <div className="flex flex-col gap-1.5">
                <label htmlFor="queixa" className="text-sm font-medium text-secondary">
                    O que o cliente relatou? <span className="text-brand-tertiary">*</span>
                </label>
                <textarea
                    id="queixa"
                    ref={textarea}
                    value={estado.queixa}
                    onChange={(e) => aplicar({ queixa: e.target.value })}
                    rows={4}
                    maxLength={2000}
                    autoFocus
                    placeholder="Ex.: barulho na frente ao frear e luz do óleo acendendo"
                    className="w-full rounded-lg bg-primary px-3.5 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                />
                <p className="text-xs text-tertiary">Nas palavras dele. O diagnóstico técnico vem depois.</p>
            </div>

            <KmInput
                value={estado.km}
                onChange={(km) => aplicar({ km })}
                label="Km de entrada"
                lastKm={ultimoKm ?? null}
                size="lg"
                hint="Opcional, mas é o que alimenta o plano de manutenção."
            />

            <div className="flex flex-col gap-2">
                <span className="text-sm font-medium text-secondary">Combustível</span>
                <ChipGroup
                    aria-label="Nível de combustível"
                    options={FUEL_LEVEL_CHIPS.map((c) => ({ id: String(c.value), label: c.label }))}
                    value={estado.combustivel === null ? null : String(estado.combustivel)}
                    onChange={(id) => aplicar({ combustivel: id === null ? null : Number(id) })}
                    allowEmpty
                    size="md"
                />
            </div>

            <Toggle
                size="md"
                label="Cliente aguardando"
                hint="Ordena o pátio e antecipa o alerta de prazo."
                isSelected={estado.clienteAguardando}
                onChange={(clienteAguardando) => aplicar({ clienteAguardando })}
            />

            {estado.clienteAguardando && (
                <p className="flex items-center gap-2 rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
                    <Clock className="size-4 shrink-0" />O prazo passa a valer em horas. Combine no passo 5.
                </p>
            )}
        </div>
    );
}
