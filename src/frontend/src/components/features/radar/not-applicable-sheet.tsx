// "Não se aplica" com motivo OBRIGATÓRIO (TELAS §5.5; DOMINIO §5.5).
//
// O motivo não é burocracia: cada um CORRIGE o dado que gerou a sugestão. Já fez fora → registro
// declarado e plano recalculado; vendeu → veículo sai do Radar; dado errado → ficha aberta e sinais
// descartados por 180 dias; cliente pediu para não receber → opt-out de marketing. A tela DIZ o que
// vai acontecer antes de confirmar, porque três dessas consequências mudam dados de verdade — e a
// pessoa que clica precisa saber disso sem abrir a documentação.
import { useState } from "react";
import { Input } from "@/components/base/input/input";
import { RadioButton, RadioGroup } from "@/components/base/radio-buttons/radio-buttons";
import { Button } from "@/components/base/buttons/button";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import type { CartaoDoRadar, NaoSeAplicaRequest } from "@/lib/api/radar";
import type { NotApplicableReason } from "@/lib/api/types";
import {
    NOT_APPLICABLE_REASONS,
    NOT_APPLICABLE_REASON_EFFECTS,
    NOT_APPLICABLE_REASON_LABELS,
} from "@/lib/labels/radar";

export interface NotApplicableSheetProps {
    open: boolean;
    cartao: CartaoDoRadar;
    salvando: boolean;
    onClose: () => void;
    onConfirmar: (corpo: NaoSeAplicaRequest) => void;
}

interface RegistroEditado {
    tipoId: string;
    nome: string;
    data: string;
    km: string;
}

export function NotApplicableSheet({ open, cartao, salvando, onClose, onConfirmar }: NotApplicableSheetProps) {
    const [motivo, setMotivo] = useState<NotApplicableReason | null>(null);
    const [detalhe, setDetalhe] = useState("");
    const [registros, setRegistros] = useState<RegistroEditado[]>([]);

    // Mini-form por sinal do "já fez em outro lugar": data aproximada e km, que viram
    // MaintenanceRecord declarado no servidor.
    const prepararRegistros = () =>
        setRegistros(
            cartao.sinais
                .filter((s) => s.maintenanceTypeId)
                .map((s) => ({
                    tipoId: s.maintenanceTypeId!,
                    nome: s.sourceLabel ?? s.sinalRotulo,
                    data: "",
                    km: "",
                })),
        );

    const confirmar = () => {
        if (!motivo) return;
        onConfirmar({
            motivo,
            detalhe: detalhe.trim() || null,
            registros:
                motivo === "DoneElsewhere" && registros.length > 0
                    ? registros.map((r) => ({
                          tipoId: r.tipoId,
                          data: r.data || null,
                          km: r.km ? Number(r.km.replace(/\D/g, "")) : null,
                      }))
                    : null,
        });
    };

    const faltaDetalhe = motivo === "Other" && detalhe.trim().length === 0;

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            size="auto"
            isDismissable={!salvando}
            title="Não se aplica"
            description="O motivo corrige o dado para o Radar não sugerir isso de novo."
            footer={
                <Button
                    size="xl"
                    color="primary"
                    className="min-h-14 w-full"
                    isLoading={salvando}
                    isDisabled={!motivo || faltaDetalhe}
                    onClick={confirmar}
                >
                    Confirmar
                </Button>
            }
        >
            <div className="flex flex-col gap-4 pb-2">
                <RadioGroup
                    aria-label="Motivo"
                    value={motivo ?? ""}
                    onChange={(valor) => {
                        const escolhido = valor as NotApplicableReason;
                        setMotivo(escolhido);
                        if (escolhido === "DoneElsewhere") prepararRegistros();
                    }}
                >
                    {/* O alvo é a linha inteira (min-h-14): no celular, acertar o círculo do rádio
                        com o dedo sujo é frustrante — e a consequência de cada motivo está no hint. */}
                    <div className="flex flex-col gap-2">
                        {NOT_APPLICABLE_REASONS.map((opcao) => (
                            <RadioButton
                                key={opcao}
                                value={opcao}
                                size="md"
                                label={NOT_APPLICABLE_REASON_LABELS[opcao]}
                                hint={NOT_APPLICABLE_REASON_EFFECTS[opcao]}
                                className="min-h-14 rounded-xl px-3 py-2.5 transition hover:bg-primary_hover"
                            />
                        ))}
                    </div>
                </RadioGroup>

                {motivo === "DoneElsewhere" && registros.length > 0 && (
                    <fieldset className="flex flex-col gap-3 rounded-xl bg-secondary p-3">
                        <legend className="text-sm font-medium text-secondary">Quando foi feito (opcional)</legend>
                        <p className="text-sm text-tertiary">
                            Sem data, registramos como hoje. O km ajuda o plano preventivo a acertar o próximo
                            vencimento.
                        </p>
                        {registros.map((registro, indice) => (
                            <div key={registro.tipoId} className="flex flex-col gap-2">
                                <span className="text-sm font-medium text-primary">{registro.nome}</span>
                                <div className="flex gap-2">
                                    <label className="flex-1 text-xs font-medium text-secondary">
                                        Data aproximada
                                        <input
                                            type="date"
                                            value={registro.data}
                                            max={new Date().toISOString().slice(0, 10)}
                                            onChange={(e) =>
                                                setRegistros((atual) =>
                                                    atual.map((r, i) => (i === indice ? { ...r, data: e.target.value } : r)),
                                                )
                                            }
                                            className="mt-1 block min-h-11 w-full rounded-lg bg-primary px-3 text-md text-primary ring-1 ring-primary outline-focus-ring ring-inset focus-visible:outline-2"
                                        />
                                    </label>
                                    <label className="flex-1 text-xs font-medium text-secondary">
                                        Km aproximado
                                        <input
                                            type="text"
                                            inputMode="numeric"
                                            value={registro.km}
                                            placeholder={cartao.kmEstimado ? String(cartao.kmEstimado) : "km"}
                                            onChange={(e) =>
                                                setRegistros((atual) =>
                                                    atual.map((r, i) => (i === indice ? { ...r, km: e.target.value } : r)),
                                                )
                                            }
                                            className="mt-1 block min-h-11 w-full rounded-lg bg-primary px-3 text-md text-primary ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus-visible:outline-2"
                                        />
                                    </label>
                                </div>
                            </div>
                        ))}
                    </fieldset>
                )}

                {(motivo === "Other" || motivo === "WrongData" || motivo === "CustomerDeclined") && (
                    <Input
                        label={motivo === "Other" ? "Qual o motivo?" : "Observação (opcional)"}
                        isRequired={motivo === "Other"}
                        value={detalhe}
                        onChange={setDetalhe}
                        placeholder={motivo === "WrongData" ? "Ex.: o km do cadastro está errado" : "Em poucas palavras"}
                    />
                )}
            </div>
        </BottomSheet>
    );
}
