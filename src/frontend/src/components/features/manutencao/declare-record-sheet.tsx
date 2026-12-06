// "Registrar feito fora" (MAN-03): o cliente diz que trocou o óleo em outra oficina e a oficina
// grava o registro (`Source=Declared`) com data e km aproximados. O plano preventivo é recalculado
// na hora — e é isso que tira o item da fila do Radar.
//
// Usado pela aba "Plano preventivo" da ficha do veículo (TELAS §3.17) e pelo "Não se aplica · já fiz
// fora" do Radar (DOMINIO §5.5).
import { type FormEvent, useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { ApiError, errorMessage } from "@/lib/api";
import { type RecalculoResultado, type TipoManutencao, manutencaoApi, manutencaoKeys } from "@/lib/api/manutencao";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";

export interface DeclareRecordSheetProps {
    open: boolean;
    onClose: () => void;
    veiculoId: string;
    /** Tipos já marcados ao abrir (ex.: os tipos dos sinais do card do Radar). */
    tipoIdsIniciais?: string[];
    /** Km atual do veículo, para pré-preencher o campo. */
    kmAtual?: number | null;
    /** Chamado depois de gravar, com o plano recalculado. */
    onSaved?: (resultado: RecalculoResultado) => void;
}

const HOJE = () => new Date().toISOString().slice(0, 10);

export function DeclareRecordSheet({ open, onClose, veiculoId, tipoIdsIniciais, kmAtual, onSaved }: DeclareRecordSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [tipoIds, setTipoIds] = useState<string[]>(tipoIdsIniciais ?? []);
    const [data, setData] = useState(HOJE);
    const [km, setKm] = useState(kmAtual ? String(kmAtual) : "");
    const [realizadoPor, setRealizadoPor] = useState("");
    const [observacao, setObservacao] = useState("");
    const [erro, setErro] = useState<string | null>(null);
    const [erroCampos, setErroCampos] = useState<Record<string, string>>({});

    // Reabrir a folha começa limpo (menos o que o chamador pré-selecionou).
    useEffect(() => {
        if (!open) return;
        setTipoIds(tipoIdsIniciais ?? []);
        setData(HOJE());
        setKm(kmAtual ? String(kmAtual) : "");
        setRealizadoPor("");
        setObservacao("");
        setErro(null);
        setErroCampos({});
    }, [open, tipoIdsIniciais, kmAtual]);

    const tiposQuery = useQuery<TipoManutencao[]>({
        queryKey: manutencaoKeys.tipos(tenant?.id, true),
        queryFn: () => manutencaoApi.tipos(true),
        enabled: open,
    });

    const opcoes = useMemo(
        () => (tiposQuery.data ?? []).map((t) => ({ id: t.id, label: t.nome })),
        [tiposQuery.data],
    );

    const salvar = useMutation({
        mutationFn: () =>
            manutencaoApi.registrarDeclarado(veiculoId, {
                tipoIds,
                data,
                km: km.trim() ? Number(km.replace(/\D/g, "")) : null,
                realizadoPor: realizadoPor.trim() || null,
                observacao: observacao.trim() || null,
            }),
        onSuccess: async (resultado) => {
            notify.success(
                resultado.registrosCriados === 1 ? "Manutenção registrada" : `${resultado.registrosCriados} manutenções registradas`,
                "O plano preventivo já foi recalculado.",
            );
            await queryClient.invalidateQueries({ queryKey: ["manutencao", tenant?.id ?? null] });
            onSaved?.(resultado);
            onClose();
        },
        onError: (error) => {
            if (error instanceof ApiError && error.fields) setErroCampos(error.fields);
            setErro(errorMessage(error, "Não deu para registrar agora. Tente de novo."));
        },
    });

    function handleSubmit(event: FormEvent) {
        event.preventDefault();
        setErro(null);
        setErroCampos({});
        if (tipoIds.length === 0) {
            setErro("Escolha o que foi feito.");
            return;
        }
        if (data > HOJE()) {
            setErroCampos({ data: "A data não pode ser no futuro." });
            return;
        }
        salvar.mutate();
    }

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Registrar manutenção feita fora"
            description="Use quando o cliente diz que já fez este serviço em outro lugar. Data e km podem ser aproximados."
            isDismissable={!salvar.isPending}
            size="tall"
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" className="min-h-11 sm:order-1" onClick={onClose} isDisabled={salvar.isPending}>
                        Cancelar
                    </Button>
                    <Button
                        type="submit"
                        form="declarar-manutencao"
                        size="lg"
                        className="min-h-11 sm:order-2"
                        isLoading={salvar.isPending}
                        showTextWhileLoading
                    >
                        Registrar
                    </Button>
                </div>
            }
        >
            <form id="declarar-manutencao" onSubmit={handleSubmit} noValidate className="flex flex-col gap-5 px-4 pb-4 sm:px-6">
                <fieldset className="flex flex-col gap-2">
                    <legend className="text-sm font-medium text-secondary">O que foi feito</legend>
                    {tiposQuery.isLoading && <p className="text-sm text-tertiary">Carregando os itens…</p>}
                    {tiposQuery.isError && (
                        <p className="text-sm text-error-primary">
                            Não deu para carregar os itens de manutenção.{" "}
                            <button type="button" className="font-semibold underline" onClick={() => tiposQuery.refetch()}>
                                Tentar de novo
                            </button>
                        </p>
                    )}
                    {opcoes.length > 0 && (
                        <ChipGroup multiple aria-label="Itens de manutenção" options={opcoes} value={tipoIds} onChange={setTipoIds} />
                    )}
                    {tipoIds.length > 1 && (
                        <p className="text-xs text-tertiary">Será criado um registro para cada item, com a mesma data e km.</p>
                    )}
                </fieldset>

                <div className="grid gap-4 sm:grid-cols-2">
                    <Input
                        label="Quando foi"
                        type="date"
                        size="md"
                        value={data}
                        onChange={setData}
                        isRequired
                        isInvalid={!!erroCampos.data}
                        hint={erroCampos.data}
                    />
                    <Input
                        label="Km na época (se souber)"
                        inputMode="numeric"
                        size="md"
                        placeholder="Ex.: 96.000"
                        value={km}
                        onChange={(valor) => setKm(valor.replace(/\D/g, ""))}
                        isInvalid={!!erroCampos.km}
                        hint={erroCampos.km ?? "Sem o km, o item passa a vencer só por tempo."}
                    />
                </div>

                <Input
                    label="Onde foi feito"
                    size="md"
                    placeholder="Ex.: Oficina do bairro"
                    value={realizadoPor}
                    onChange={setRealizadoPor}
                />

                <Input
                    label="Observação"
                    size="md"
                    placeholder="Ex.: cliente trouxe a nota"
                    value={observacao}
                    onChange={setObservacao}
                />

                {erro && (
                    <p role="alert" className="text-sm font-medium text-error-primary">
                        {erro}
                    </p>
                )}
            </form>
        </BottomSheet>
    );
}

export default DeclareRecordSheet;
