// Criar / remarcar agendamento (TELAS §3.12). Um formulário só, porque criar e remarcar pedem os
// mesmos campos; o que muda é o verbo do botão.
//
// Ordem dos campos = ordem da conversa no balcão: quem é (telefone → cliente), que carro, o que vai
// fazer (chips de serviço, que somam a duração), quando (chips de data + slots livres do dia) e
// onde/com quem (baia e mecânico). O toggle de confirmação por WhatsApp fica ligado.
//
// Conflito não bloqueia: o 409 `conflito_agenda` volta como aviso amarelo com "Agendar mesmo assim",
// que reenvia com `forcar: true` (API §10). Veículo com OS aberta volta como
// `os_aberta_para_veiculo` e oferece "Agendar nesta OS", que reenvia com `osId`.
import { type FormEvent, useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, ArrowRight, Calendar, CheckCircle } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { type ClienteSelecionado, CustomerLookup } from "@/components/features/clientes/customer-lookup";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { DateChips } from "@/components/shared/date-chips";
import { PlateBadge } from "@/components/shared/plate-badge";
import { ApiError, errorMessage } from "@/lib/api";
import { type AcaoDaAgenda, type Agendamento, type NovoAgendamentoBody, type OpcoesDaAgenda, agendaApi, agendaKeys } from "@/lib/api/agenda";
import type { VeiculoResumo } from "@/lib/api/types";
import { veiculosApi, veiculosKeys } from "@/lib/api/veiculos";
import { useAuth } from "@/lib/auth";
import { APPOINTMENT_SOURCE_LABELS, durationLabel } from "@/lib/labels/agenda";
import { SERVICE_ORDER_STATUS_LABELS } from "@/lib/labels/base";
import { notify } from "@/lib/notify";

export interface AppointmentSlideoutProps {
    open: boolean;
    onClose: () => void;
    opcoes?: OpcoesDaAgenda;
    /** Sem `agendamento` o formulário cria. */
    agendamento?: Agendamento | null;
    /** Pré-preenchimento vindo do clique num horário vago da grade. */
    inicial?: { data?: string; inicio?: string; baiaId?: string; mecanicoId?: string };
    onSalvo?: (resultado: AcaoDaAgenda) => void;
}

interface Form {
    clienteId: string | null;
    clienteNome: string;
    veiculoId: string | null;
    contatoNome: string;
    contatoTelefone: string | null;
    servicoIds: string[];
    data: string | null;
    inicio: string;
    minutos: number | null;
    baiaId: string | null;
    mecanicoId: string | null;
    origem: string;
    motivo: string;
    observacao: string;
    enviarConfirmacao: boolean;
}

const VAZIO: Form = {
    clienteId: null,
    clienteNome: "",
    veiculoId: null,
    contatoNome: "",
    contatoTelefone: null,
    servicoIds: [],
    data: null,
    inicio: "09:00",
    minutos: null,
    baiaId: null,
    mecanicoId: null,
    origem: "Phone",
    motivo: "",
    observacao: "",
    enviarConfirmacao: true,
};

const SEM_RECURSO = "__nenhum__";

export function AppointmentSlideout({ open, onClose, opcoes, agendamento, inicial, onSalvo }: AppointmentSlideoutProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const editando = !!agendamento;

    const [form, setForm] = useState<Form>(VAZIO);
    const [erros, setErros] = useState<Record<string, string>>({});
    const [avisos, setAvisos] = useState<string[]>([]);
    const [osAberta, setOsAberta] = useState<{ id: string; numero: number | null } | null>(null);

    const set = <K extends keyof Form>(campo: K, valor: Form[K]) => setForm((f) => ({ ...f, [campo]: valor }));

    useEffect(() => {
        if (!open) return;
        setErros({});
        setAvisos([]);
        setOsAberta(null);

        if (agendamento) {
            setForm({
                clienteId: agendamento.cliente.id,
                clienteNome: agendamento.cliente.nome,
                veiculoId: agendamento.veiculo?.id ?? null,
                contatoNome: agendamento.cliente.cadastrado ? "" : agendamento.cliente.nome,
                contatoTelefone: agendamento.cliente.telefone ?? null,
                servicoIds: agendamento.servicos.map((s) => s.id),
                data: agendamento.data,
                inicio: agendamento.inicio,
                minutos: agendamento.minutos,
                baiaId: agendamento.baia?.id ?? null,
                mecanicoId: agendamento.mecanico?.id ?? null,
                origem: agendamento.origem,
                motivo: agendamento.motivo,
                observacao: agendamento.observacao ?? "",
                enviarConfirmacao: true,
            });
            return;
        }

        setForm({
            ...VAZIO,
            data: inicial?.data ?? null,
            inicio: inicial?.inicio ?? VAZIO.inicio,
            baiaId: inicial?.baiaId ?? null,
            mecanicoId: inicial?.mecanicoId ?? null,
        });
    }, [open, agendamento, inicial]);

    // Veículos do cliente escolhido: o par cliente+veículo é o que dispara a OS Scheduled (T02).
    const veiculos = useQuery({
        queryKey: veiculosKeys.lista(tenant?.id ?? null, { clienteId: form.clienteId ?? "", pageSize: 50 }),
        queryFn: () => veiculosApi.listar({ clienteId: form.clienteId!, pageSize: 50 }),
        enabled: open && !!form.clienteId,
        staleTime: 30_000,
    });

    const duracaoDosServicos = useMemo(() => {
        const passo = opcoes?.passoMinutos ?? 30;
        const soma = (opcoes?.servicos ?? []).filter((s) => form.servicoIds.includes(s.id)).reduce((total, s) => total + s.minutos, 0);
        if (soma <= 0) return null;
        return Math.ceil(soma / passo) * passo;
    }, [form.servicoIds, opcoes]);

    const minutos = form.minutos ?? duracaoDosServicos ?? opcoes?.duracaoPadraoMinutos ?? 60;

    // Slots do dia para destacar o que está livre (TELAS §3.12).
    const disponibilidade = useQuery({
        queryKey: agendaKeys.disponibilidade(tenant?.id, {
            data: form.data,
            minutos,
            baiaId: form.baiaId,
            mecanicoId: form.mecanicoId,
        }),
        queryFn: () => agendaApi.disponibilidade({ data: form.data!, minutos, baiaId: form.baiaId, mecanicoId: form.mecanicoId }),
        enabled: open && !!form.data,
        staleTime: 15_000,
    });

    const salvar = useMutation({
        mutationFn: ({ forcar, osId }: { forcar?: boolean; osId?: string | null }) => {
            const comum = {
                data: form.data!,
                inicio: form.inicio,
                minutos,
                servicoIds: form.servicoIds,
                baiaId: form.baiaId,
                mecanicoId: form.mecanicoId,
                motivo: form.motivo.trim() || undefined,
                observacao: form.observacao.trim() || null,
                forcar,
            };

            if (editando) {
                return agendaApi.atualizar(agendamento!.id, {
                    ...comum,
                    limparBaia: form.baiaId === null,
                    limparMecanico: form.mecanicoId === null,
                    rowVersion: agendamento!.rowVersion,
                });
            }

            const body: NovoAgendamentoBody = {
                ...comum,
                osId: osId ?? undefined,
                clienteId: form.clienteId,
                veiculoId: form.veiculoId,
                contatoNome: form.clienteId ? null : form.contatoNome.trim() || null,
                contatoTelefone: form.clienteId ? null : form.contatoTelefone,
                origem: form.origem as NovoAgendamentoBody["origem"],
                enviarConfirmacao: form.enviarConfirmacao,
            };
            return agendaApi.criar(body);
        },
        onSuccess: (resultado) => {
            queryClient.invalidateQueries({ queryKey: agendaKeys.todos(tenant?.id) });
            if (resultado.avisos.length > 0) {
                notify.warning(editando ? "Agendamento remarcado com conflito" : "Agendamento criado com conflito", resultado.avisos.join(" "));
            } else {
                notify.success(
                    editando ? "Agendamento remarcado" : "Agendamento criado",
                    resultado.osNumero !== null ? `OS #${resultado.osNumero} aguardando o cliente.` : undefined,
                );
            }
            onSalvo?.(resultado);
            onClose();
        },
        onError: (erro) => {
            if (!(erro instanceof ApiError)) {
                notify.warning("Não deu para salvar", errorMessage(erro));
                return;
            }

            if (erro.fields) {
                setErros(erro.fields);
                notify.warning("Confira os campos destacados", erro.message);
                return;
            }

            if (erro.code === "conflito_agenda") {
                const lista = Array.isArray(erro.data?.avisos) ? (erro.data!.avisos as string[]) : [erro.message];
                setAvisos(lista);
                return;
            }

            if (erro.code === "os_aberta_para_veiculo") {
                setOsAberta({
                    id: String(erro.data?.osId ?? ""),
                    numero: typeof erro.data?.osNumero === "number" ? erro.data.osNumero : null,
                });
                return;
            }

            notify.warning("Não deu para salvar", erro.message);
        },
    });

    function enviar(e: FormEvent) {
        e.preventDefault();
        const novos: Record<string, string> = {};
        if (!form.data) novos.data = "Escolha o dia.";
        if (!/^\d{2}:\d{2}$/.test(form.inicio)) novos.inicio = "Informe a hora no formato HH:MM.";
        if (!editando && !form.clienteId && (!form.contatoNome.trim() || !form.contatoTelefone))
            novos.contatoNome = "Informe o cliente, ou um nome e um telefone.";
        if (!editando && form.clienteId && !form.veiculoId) novos.veiculoId = "Escolha o veículo do cliente.";
        if (!form.motivo.trim() && form.servicoIds.length === 0) novos.motivo = "Diga o motivo ou escolha um serviço.";

        setErros(novos);
        if (Object.keys(novos).length > 0) return;

        setAvisos([]);
        setOsAberta(null);
        salvar.mutate({});
    }

    const listaDeVeiculos: VeiculoResumo[] = (veiculos.data?.items ?? []).map((item) => item.veiculo);
    const veiculoEscolhido = listaDeVeiculos.find((v) => v.id === form.veiculoId) ?? null;
    const slotsLivres = (disponibilidade.data?.slots ?? []).filter((s) => s.livre);

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            size="tall"
            isDismissable={!salvar.isPending}
            title={editando ? "Remarcar agendamento" : "Agendar"}
            description={
                editando
                    ? "Mudar o horário avisa o cliente e derruba a confirmação anterior."
                    : "Com cliente e veículo, a OS já nasce agendada. Só com nome e telefone, ela nasce na entrada."
            }
            desktopWidthClassName="sm:max-w-[560px]"
            footer={
                <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                    <Button color="secondary" size="lg" isDisabled={salvar.isPending} onClick={onClose} className="sm:w-auto">
                        Cancelar
                    </Button>
                    <Button
                        type="submit"
                        form="form-agendamento"
                        size="lg"
                        iconLeading={Calendar}
                        isLoading={salvar.isPending}
                        isDisabled={salvar.isPending}
                        className="sm:w-auto"
                    >
                        {editando ? "Salvar horário" : "Agendar"}
                    </Button>
                </div>
            }
        >
            <form id="form-agendamento" onSubmit={enviar} className="flex flex-col gap-5">
                {/* ── A OS vinculada ───────────────────────────────────────
                    Dava para ver e remarcar o agendamento e NÃO dava para abrir o atendimento: o
                    `osId` existia na resposta, o número aparecia no card como texto, e nenhuma tela
                    levava até lá. O único caminho para a OS era o "Chegou", que cria/recebe — inútil
                    para quem só quer olhar o atendimento que já existe. */}
                {agendamento?.osId && (
                    <section className="flex flex-wrap items-center justify-between gap-2 rounded-lg bg-secondary px-3 py-2">
                        <div className="flex min-w-0 flex-col">
                            <p className="truncate text-sm font-medium text-primary">
                                OS #{agendamento.osNumero ?? "—"}
                                {agendamento.osStatus ? ` · ${SERVICE_ORDER_STATUS_LABELS[agendamento.osStatus]}` : ""}
                            </p>
                            <p className="text-xs text-tertiary">Este agendamento já tem atendimento aberto.</p>
                        </div>
                        <Button size="sm" color="secondary" iconLeading={ArrowRight} href={`/os/${agendamento.osId}`} className="min-h-11 shrink-0">
                            Abrir OS
                        </Button>
                    </section>
                )}

                {/* ── Quem ─────────────────────────────────────────────── */}
                {!editando && (
                    <section className="flex flex-col gap-3">
                        <h3 className="text-sm font-semibold text-primary">Cliente</h3>

                        {form.clienteId ? (
                            <div className="flex items-center justify-between gap-3 rounded-lg border border-secondary bg-secondary px-3 py-2">
                                <p className="truncate text-sm font-medium text-primary">{form.clienteNome}</p>
                                <Button
                                    size="sm"
                                    color="link-gray"
                                    onClick={() => {
                                        set("clienteId", null);
                                        set("clienteNome", "");
                                        set("veiculoId", null);
                                    }}
                                >
                                    Trocar
                                </Button>
                            </div>
                        ) : (
                            <>
                                <CustomerLookup
                                    onSelect={(c: ClienteSelecionado) => {
                                        set("clienteId", c.id);
                                        set("clienteNome", c.nome);
                                        set("contatoNome", c.nome);
                                        set("contatoTelefone", c.telefone);
                                    }}
                                    allowCreate={opcoes?.osDisponivel !== false}
                                />
                                <div className="flex flex-col gap-3 rounded-lg border border-dashed border-secondary p-3">
                                    <p className="text-xs text-tertiary">
                                        Sem cadastro agora? Marque só com nome e telefone: a OS nasce quando o cliente chegar.
                                    </p>
                                    <Input
                                        label="Nome de quem ligou"
                                        value={form.contatoNome}
                                        onChange={(v) => set("contatoNome", v)}
                                        isInvalid={!!erros.contatoNome}
                                        hint={erros.contatoNome}
                                        placeholder="Rita Albuquerque"
                                    />
                                    <Input
                                        label="Telefone"
                                        value={form.contatoTelefone ?? ""}
                                        onChange={(v) => set("contatoTelefone", v || null)}
                                        isInvalid={!!erros.contatoTelefone}
                                        hint={erros.contatoTelefone}
                                        placeholder="(85) 99999-0000"
                                    />
                                </div>
                            </>
                        )}

                        {form.clienteId && (
                            <div className="flex flex-col gap-2">
                                {listaDeVeiculos.length === 0 ? (
                                    <p className="text-sm text-tertiary">
                                        {veiculos.isFetching
                                            ? "Buscando os veículos do cliente…"
                                            : "Este cliente não tem veículo cadastrado. Cadastre o veículo ou marque só com nome e telefone."}
                                    </p>
                                ) : (
                                    <Select
                                        label="Veículo"
                                        placeholder="Escolha o veículo"
                                        isRequired
                                        isInvalid={!!erros.veiculoId}
                                        hint={erros.veiculoId}
                                        value={form.veiculoId}
                                        onChange={(v) => set("veiculoId", v)}
                                        options={listaDeVeiculos.map((v) => ({
                                            id: v.id,
                                            label: `${v.familia}${v.anoModelo ? ` ${v.anoModelo}` : ""}`,
                                            supportingText: v.placaFormatada ?? undefined,
                                        }))}
                                    />
                                )}
                                {veiculoEscolhido?.placa && <PlateBadge plate={veiculoEscolhido.placa} format={veiculoEscolhido.formatoPlaca} size="sm" />}
                            </div>
                        )}
                    </section>
                )}

                {/* ── O que ────────────────────────────────────────────── */}
                <section className="flex flex-col gap-3">
                    <div className="flex items-baseline justify-between gap-2">
                        <h3 className="text-sm font-semibold text-primary">Serviços</h3>
                        <p className="text-xs text-tertiary">Duração: {durationLabel(minutos)}</p>
                    </div>

                    {/* Quebra com expansor em vez de rolar: até 24 serviços numa fila rolável
                            deixam a maioria escondida atrás da borda, e aqui a escolha é MÚLTIPLA —
                            quem não vê a opção não marca o serviço, e a duração do agendamento sai
                            errada por causa disso. */}
                    {(opcoes?.servicos?.length ?? 0) > 0 && (
                        <ChipGroup
                            multiple
                            aria-label="Serviços do agendamento"
                            value={form.servicoIds}
                            onChange={(ids) => {
                                set("servicoIds", ids);
                                // Mexeu nos serviços: a duração volta a ser a soma deles.
                                set("minutos", null);
                            }}
                            options={(opcoes?.servicos ?? []).slice(0, 24).map((s) => ({ id: s.id, label: s.nome }))}
                            maxVisible={8}
                        />
                    )}

                    <Input
                        label="Motivo"
                        value={form.motivo}
                        onChange={(v) => set("motivo", v)}
                        isInvalid={!!erros.motivo}
                        hint={erros.motivo ?? "Em branco, usamos os serviços escolhidos."}
                        placeholder="Revisão de 10 mil km"
                    />
                </section>

                {/* ── Quando ───────────────────────────────────────────── */}
                <section className="flex flex-col gap-3">
                    <h3 className="text-sm font-semibold text-primary">Dia e hora</h3>

                    <DateChips
                        aria-label="Dia do agendamento"
                        value={form.data}
                        onChange={(v) => set("data", v)}
                        className={erros.data ? "ring-1 ring-error_subtle" : undefined}
                    />
                    {erros.data && <p className="text-sm text-error-primary">{erros.data}</p>}

                    <Input label="Hora" type="time" value={form.inicio} onChange={(v) => set("inicio", v)} isInvalid={!!erros.inicio} hint={erros.inicio} />

                    {form.data && (
                        <div className="flex flex-col gap-2">
                            <p className="text-xs text-tertiary">
                                {disponibilidade.isFetching
                                    ? "Procurando horários livres…"
                                    : slotsLivres.length > 0
                                      ? "Horários livres neste dia:"
                                      : "Nenhum horário livre neste dia — dá para marcar fora da grade."}
                            </p>
                            {slotsLivres.length > 0 && (
                                <ChipGroup
                                    aria-label="Horários livres"
                                    value={slotsLivres.some((s) => s.inicio === form.inicio) ? form.inicio : null}
                                    onChange={(v) => v && set("inicio", v)}
                                    options={slotsLivres.slice(0, 20).map((s) => ({ id: s.inicio, label: s.inicio }))}
                                    size="sm"
                                    scroll
                                />
                            )}
                        </div>
                    )}

                    <Input
                        label="Duração (minutos)"
                        type="number"
                        value={String(form.minutos ?? minutos)}
                        onChange={(v) => set("minutos", v ? Number(v) : null)}
                        hint="Em branco, soma os serviços escolhidos."
                    />
                </section>

                {/* ── Onde e com quem ─────────────────────────────────── */}
                <section className="flex flex-col gap-3">
                    <h3 className="text-sm font-semibold text-primary">Baia e mecânico</h3>

                    <Select
                        label="Baia"
                        placeholder="Sem baia definida"
                        value={form.baiaId ?? SEM_RECURSO}
                        onChange={(v) => set("baiaId", v === SEM_RECURSO ? null : v)}
                        isInvalid={!!erros.baiaId}
                        hint={erros.baiaId}
                        options={[
                            { id: SEM_RECURSO, label: "Sem baia definida" },
                            ...(opcoes?.baias ?? []).map((b) => ({
                                id: b.id,
                                label: b.nome,
                                supportingText: b.tipoRotulo ?? undefined,
                            })),
                        ]}
                    />

                    <Select
                        label="Mecânico"
                        placeholder="Sem mecânico definido"
                        value={form.mecanicoId ?? SEM_RECURSO}
                        onChange={(v) => set("mecanicoId", v === SEM_RECURSO ? null : v)}
                        isInvalid={!!erros.mecanicoId}
                        hint={erros.mecanicoId}
                        options={[
                            { id: SEM_RECURSO, label: "Sem mecânico definido" },
                            ...(opcoes?.mecanicos ?? []).map((m) => ({
                                id: m.id,
                                label: m.nome,
                                supportingText: m.tipoRotulo ?? undefined,
                            })),
                        ]}
                    />

                    {!editando && (
                        <Select
                            label="Como marcou"
                            value={form.origem}
                            onChange={(v) => set("origem", v)}
                            options={Object.entries(APPOINTMENT_SOURCE_LABELS).map(([id, label]) => ({ id, label }))}
                        />
                    )}

                    <Input label="Observação" value={form.observacao} onChange={(v) => set("observacao", v)} placeholder="Cliente pediu para ligar antes" />

                    {!editando && (
                        <Toggle
                            label="Avisar o cliente no WhatsApp"
                            hint="Manda a confirmação com dia, hora e endereço da oficina."
                            isSelected={form.enviarConfirmacao}
                            onChange={(v) => set("enviarConfirmacao", v)}
                        />
                    )}
                </section>

                {/* ── Conflito e OS aberta ────────────────────────────── */}
                {avisos.length > 0 && (
                    <div className="flex flex-col gap-3 rounded-lg border border-warning bg-warning-primary p-3">
                        <div className="flex items-start gap-2">
                            <AlertTriangle className="mt-0.5 size-4 shrink-0 text-fg-warning-primary" />
                            <div className="min-w-0">
                                <p className="text-sm font-medium text-primary">Esse horário tem conflito</p>
                                <ul className="mt-1 flex list-disc flex-col gap-0.5 pl-4 text-sm text-tertiary">
                                    {avisos.map((aviso) => (
                                        <li key={aviso}>{aviso}</li>
                                    ))}
                                </ul>
                            </div>
                        </div>
                        <Button size="sm" color="primary-warning" isLoading={salvar.isPending} onClick={() => salvar.mutate({ forcar: true })}>
                            Agendar mesmo assim
                        </Button>
                    </div>
                )}

                {osAberta && (
                    <div className="flex flex-col gap-3 rounded-lg border border-warning bg-warning-primary p-3">
                        <p className="text-sm text-primary">
                            Este veículo já tem a OS
                            {osAberta.numero !== null ? ` #${osAberta.numero}` : ""} aberta. Agende nela em vez de abrir outra.
                        </p>
                        <Button
                            size="sm"
                            color="secondary"
                            iconLeading={CheckCircle}
                            isLoading={salvar.isPending}
                            onClick={() => salvar.mutate({ osId: osAberta.id })}
                        >
                            Agendar nesta OS
                        </Button>
                    </div>
                )}
            </form>
        </BottomSheet>
    );
}
