// Bloquear agenda (AGE-03): rampa em manutenção, férias do mecânico, feriado da oficina.
// A repetição é escolhida em chips ("Todo sábado", "A cada 15 dias"…) e vira a RRULE simples que o
// backend entende — ninguém digita `FREQ=WEEKLY;BYDAY=SA` no balcão. Quem quiser a regra na mão
// escolhe "Outra" e digita; o servidor valida e explica em português o que não entendeu.
import { type FormEvent, useEffect, useState } from "react";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { SlashCircle01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { ApiError, errorMessage } from "@/lib/api";
import { type BloqueioDaAgenda, type OpcoesDaAgenda, agendaApi, agendaKeys } from "@/lib/api/agenda";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";

export interface BlockSheetProps {
    open: boolean;
    onClose: () => void;
    opcoes?: OpcoesDaAgenda;
    /** Dia pré-selecionado (o que estava aberto na agenda). */
    dataInicial?: string;
    /** Sem `bloqueio` o formulário cria. */
    bloqueio?: BloqueioDaAgenda | null;
}

/** Repetições que a oficina usa de verdade; "" = não repete, "outra" = digita a RRULE. */
const REPETICOES = [
    { id: "", label: "Não repete" },
    { id: "FREQ=WEEKLY", label: "Toda semana" },
    { id: "FREQ=WEEKLY;BYDAY=SA", label: "Todo sábado" },
    { id: "FREQ=WEEKLY;INTERVAL=2", label: "A cada 15 dias" },
    { id: "FREQ=DAILY", label: "Todo dia" },
    { id: "FREQ=MONTHLY", label: "Todo mês" },
    { id: "outra", label: "Outra (RRULE)" },
] as const;

const ALVO_OFICINA = "__oficina__";

interface Form {
    alvo: string;
    data: string;
    inicio: string;
    fim: string;
    motivo: string;
    repeticao: string;
    rruleManual: string;
}

export function BlockSheet({ open, onClose, opcoes, dataInicial, bloqueio }: BlockSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const editando = !!bloqueio;

    const hoje = new Date();
    const padrao: Form = {
        alvo: ALVO_OFICINA,
        data: dataInicial ?? `${hoje.getFullYear()}-${String(hoje.getMonth() + 1).padStart(2, "0")}-${String(hoje.getDate()).padStart(2, "0")}`,
        inicio: "08:00",
        fim: "12:00",
        motivo: "",
        repeticao: "",
        rruleManual: "",
    };

    const [form, setForm] = useState<Form>(padrao);
    const [erros, setErros] = useState<Record<string, string>>({});

    const set = <K extends keyof Form>(campo: K, valor: Form[K]) => setForm((f) => ({ ...f, [campo]: valor }));

    useEffect(() => {
        if (!open) return;
        setErros({});
        if (!bloqueio) {
            setForm({ ...padrao, data: dataInicial ?? padrao.data });
            return;
        }
        const conhecida = REPETICOES.some((r) => r.id === (bloqueio.rrule ?? ""));
        setForm({
            alvo: bloqueio.baiaId ?? bloqueio.mecanicoId ?? ALVO_OFICINA,
            data: bloqueio.data,
            inicio: bloqueio.inicio,
            fim: bloqueio.fim,
            motivo: bloqueio.motivo,
            repeticao: conhecida ? (bloqueio.rrule ?? "") : bloqueio.rrule ? "outra" : "",
            rruleManual: conhecida ? "" : (bloqueio.rrule ?? ""),
        });
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [open, bloqueio, dataInicial]);

    const baiaEscolhida = (opcoes?.baias ?? []).some((b) => b.id === form.alvo);
    const mecanicoEscolhido = (opcoes?.mecanicos ?? []).some((m) => m.id === form.alvo);

    const salvar = useMutation({
        mutationFn: () => {
            const rrule = form.repeticao === "outra" ? form.rruleManual.trim() || null : form.repeticao || null;
            const body = {
                baiaId: baiaEscolhida ? form.alvo : null,
                mecanicoId: mecanicoEscolhido ? form.alvo : null,
                inicio: `${form.data}T${form.inicio}`,
                fim: `${form.data}T${form.fim}`,
                motivo: form.motivo.trim(),
                rrule,
            };
            return editando ? agendaApi.bloqueios.atualizar(bloqueio!.id, body) : agendaApi.bloqueios.criar(body);
        },
        onSuccess: () => {
            queryClient.invalidateQueries({ queryKey: agendaKeys.todos(tenant?.id) });
            notify.success(editando ? "Bloqueio atualizado" : "Bloqueio criado", form.motivo.trim());
            onClose();
        },
        onError: (erro) => {
            if (erro instanceof ApiError && erro.fields) {
                setErros(erro.fields);
                notify.warning("Confira os campos destacados", erro.message);
                return;
            }
            notify.warning("Não deu para salvar", errorMessage(erro));
        },
    });

    const apagar = useMutation({
        mutationFn: () => agendaApi.bloqueios.apagar(bloqueio!.id),
        onSuccess: () => {
            queryClient.invalidateQueries({ queryKey: agendaKeys.todos(tenant?.id) });
            notify.success("Bloqueio removido");
            onClose();
        },
        onError: (erro) => notify.warning("Não deu para remover", errorMessage(erro)),
    });

    function enviar(e: FormEvent) {
        e.preventDefault();
        const novos: Record<string, string> = {};
        if (!form.motivo.trim()) novos.motivo = "Diga o motivo (ex.: rampa em manutenção).";
        if (form.fim <= form.inicio) novos.fim = "O fim deve ser depois do início.";
        setErros(novos);
        if (Object.keys(novos).length > 0) return;
        salvar.mutate();
    }

    const salvando = salvar.isPending || apagar.isPending;

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!salvando}
            title={editando ? "Editar bloqueio" : "Bloquear agenda"}
            description="Bloqueio aparece hachurado na grade e avisa quem tentar marcar nele."
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    {editando && (
                        <Button
                            color="link-destructive"
                            size="lg"
                            isDisabled={salvando}
                            onClick={() => apagar.mutate()}
                            className="sm:mr-auto sm:w-auto"
                        >
                            Remover
                        </Button>
                    )}
                    <Button color="secondary" size="lg" isDisabled={salvando} onClick={onClose} className="sm:w-auto">
                        Cancelar
                    </Button>
                    <Button
                        type="submit"
                        form="form-bloqueio"
                        size="lg"
                        iconLeading={SlashCircle01}
                        isLoading={salvar.isPending}
                        isDisabled={salvando}
                        className="sm:w-auto"
                    >
                        {editando ? "Salvar" : "Bloquear"}
                    </Button>
                </div>
            }
        >
            <form id="form-bloqueio" onSubmit={enviar} className="flex flex-col gap-4">
                <Select
                    label="O que bloquear"
                    value={form.alvo}
                    onChange={(v) => set("alvo", v)}
                    isInvalid={!!erros.baiaId || !!erros.mecanicoId}
                    hint={erros.baiaId ?? erros.mecanicoId}
                    options={[
                        { id: ALVO_OFICINA, label: "Oficina toda" },
                        ...(opcoes?.baias ?? []).map((b) => ({ id: b.id, label: b.nome, supportingText: b.tipoRotulo ?? undefined })),
                        ...(opcoes?.mecanicos ?? []).map((m) => ({ id: m.id, label: m.nome, supportingText: m.tipoRotulo ?? undefined })),
                    ]}
                />

                <Input
                    label="Dia"
                    type="date"
                    value={form.data}
                    onChange={(v) => set("data", v)}
                    isInvalid={!!erros.inicio}
                    hint={erros.inicio}
                    isRequired
                />

                <div className="flex gap-3">
                    <Input label="Das" type="time" value={form.inicio} onChange={(v) => set("inicio", v)} className="flex-1" />
                    <Input
                        label="Até"
                        type="time"
                        value={form.fim}
                        onChange={(v) => set("fim", v)}
                        isInvalid={!!erros.fim}
                        hint={erros.fim}
                        className="flex-1"
                    />
                </div>

                <Input
                    label="Motivo"
                    value={form.motivo}
                    onChange={(v) => set("motivo", v)}
                    isInvalid={!!erros.motivo}
                    hint={erros.motivo}
                    placeholder="Rampa em manutenção"
                    isRequired
                />

                <div className="flex flex-col gap-2">
                    <p className="text-sm font-medium text-secondary">Repetir</p>
                    <ChipGroup
                        aria-label="Repetição do bloqueio"
                        allowEmpty={false}
                        value={form.repeticao}
                        onChange={(v) => set("repeticao", v ?? "")}
                        options={REPETICOES.map((r) => ({ id: r.id, label: r.label }))}
                        size="sm"
                        scroll
                    />
                </div>

                {form.repeticao === "outra" && (
                    <Input
                        label="Regra de repetição (RRULE)"
                        value={form.rruleManual}
                        onChange={(v) => set("rruleManual", v)}
                        isInvalid={!!erros.rrule}
                        hint={erros.rrule ?? "Aceita FREQ, INTERVAL, BYDAY, BYMONTHDAY, COUNT e UNTIL."}
                        placeholder="FREQ=WEEKLY;BYDAY=SA"
                    />
                )}
            </form>
        </BottomSheet>
    );
}
