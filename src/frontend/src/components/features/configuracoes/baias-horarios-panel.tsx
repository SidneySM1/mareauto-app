// Aba Baias e horários (TELAS §3.29; API §3). As entidades são do módulo `agenda`: esta tela é a
// única que as EDITA, e é ela que faz `osApi.baias()` parar de voltar lista vazia.
//
// Duas regras do backend que a tela mostra em vez de esconder:
//  - baia com agendamento no histórico é DESATIVADA, não excluída (o aviso vem na resposta);
//  - "Restaurar padrão" recria só o que falta, usando a mesma lista do provisionamento.
import { useEffect, useRef, useState } from "react";
import { Plus, RefreshCw01, Trash01 } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { ErrorState } from "@/components/shared/error-state";
import { RowActions } from "@/components/shared/row-actions";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import {
    type BaiaBody,
    type BaiaConfig,
    type HorarioBody,
    type HorarioConfig,
    configuracoesApi,
    configuracoesKeys,
} from "@/lib/api/configuracoes";
import type { BayType } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { BAY_TYPE_LABELS } from "@/lib/labels/agenda";
import { CFG_TIPOS_DE_BAIA } from "@/lib/labels/configuracoes";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";
import { Avisos, BarraDeSalvar, Secao } from "./secao";

export interface BaiasEHorariosPanelProps {
    podeEditar: boolean;
}

export function BaiasEHorariosPanel({ podeEditar }: BaiasEHorariosPanelProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();

    const [avisos, setAvisos] = useState<string[]>([]);
    const [novaBaia, setNovaBaia] = useState("");
    const [novoTipo, setNovoTipo] = useState<BayType>("Lift");

    const baias = useQuery({
        queryKey: configuracoesKeys.baias(tenantId),
        queryFn: () => configuracoesApi.baias.listar(),
    });

    const horarios = useQuery({
        queryKey: configuracoesKeys.horarios(tenantId),
        queryFn: () => configuracoesApi.horarios.listar(),
    });

    const invalidar = () =>
        Promise.all([
            queryClient.invalidateQueries({ queryKey: configuracoesKeys.baias(tenantId) }),
            queryClient.invalidateQueries({ queryKey: configuracoesKeys.horarios(tenantId) }),
        ]);

    const criar = useMutation({
        mutationFn: (body: BaiaBody) => configuracoesApi.baias.criar(body),
        onSuccess: async (r) => {
            notify.success("Baia criada", r.baia?.nome);
            setNovaBaia("");
            setAvisos(r.avisos);
            await invalidar();
        },
        onError: (erro) => notify.warning("Não deu para criar a baia", errorMessage(erro)),
    });

    const atualizar = useMutation({
        mutationFn: ({ id, body }: { id: string; body: BaiaBody }) => configuracoesApi.baias.atualizar(id, body),
        onSuccess: async (r) => {
            notify.success("Baia salva", r.baia?.nome);
            setAvisos(r.avisos);
            await invalidar();
        },
        onError: (erro) => notify.warning("Não deu para salvar a baia", errorMessage(erro)),
    });

    const remover = useMutation({
        mutationFn: (id: string) => configuracoesApi.baias.remover(id),
        onSuccess: async (r) => {
            if (r.removida) notify.success("Baia excluída");
            else notify.warning("Baia desativada", r.avisos[0]);
            setAvisos(r.avisos);
            await invalidar();
        },
        onError: (erro) => notify.warning("Não deu para remover a baia", errorMessage(erro)),
    });

    const restaurar = useMutation({
        mutationFn: () => configuracoesApi.baias.restaurarPadrao(),
        onSuccess: async (r) => {
            const total = r.baiasCriadas + r.diasCriados;
            notify.success(
                total === 0 ? "Nada a restaurar" : `${total} item(ns) recriado(s)`,
                total === 0 ? "As baias e os horários padrão já existem." : "O que você ajustou foi mantido.",
            );
            await invalidar();
        },
        onError: (erro) => notify.warning("Não deu para restaurar", errorMessage(erro)),
    });

    const salvarHorarios = useMutation({
        mutationFn: (dias: HorarioBody[]) => configuracoesApi.horarios.salvar(dias),
        onSuccess: async (r) => {
            notify.success("Horário de funcionamento salvo");
            setAvisos(r.avisos);
            await invalidar();
        },
        onError: (erro) => notify.warning("Não deu para salvar o horário", errorMessage(erro)),
    });

    const carregando = baias.isLoading || horarios.isLoading;
    const erro = baias.error ?? horarios.error;

    if (carregando) return <SkeletonList count={4} variant="row" />;
    if (erro) {
        return (
            <ErrorState
                error={erro}
                onRetry={() => {
                    baias.refetch();
                    horarios.refetch();
                }}
                isRetrying={baias.isFetching || horarios.isFetching}
            />
        );
    }

    return (
        <div className="flex flex-col gap-4">
            <Avisos itens={avisos} />

            <Secao
                titulo="Baias"
                descricao="São as posições de trabalho: a agenda usa cada uma como coluna e avisa quando duas OS caem na mesma."
                acao={
                    podeEditar ? (
                        <Button
                            size="md"
                            color="secondary"
                            className="min-h-11"
                            iconLeading={RefreshCw01}
                            isLoading={restaurar.isPending}
                            onClick={() => restaurar.mutate()}
                        >
                            Restaurar padrão
                        </Button>
                    ) : undefined
                }
            >
                {podeEditar && (
                    // `linha-de-filtros` (CONTEXTO §5.4) iguala a altura dos três controles em 44 px:
                    // `size` sozinho rende alturas diferentes em Input, Select e Button.
                    <div className="linha-de-filtros flex flex-col gap-2 sm:flex-row sm:items-end">
                        <Input label="Nova baia" value={novaBaia} onChange={setNovaBaia} placeholder="Rampa 3" className="flex-1" />
                        <Select
                            label="Tipo"
                            options={CFG_TIPOS_DE_BAIA.map((t) => ({ id: t, label: BAY_TYPE_LABELS[t] }))}
                            value={novoTipo}
                            onChange={(v) => setNovoTipo(v as BayType)}
                            className="sm:max-w-48"
                        />
                        <Button
                            size="md"
                            color="secondary"
                            className="shrink-0"
                            iconLeading={Plus}
                            isDisabled={!novaBaia.trim()}
                            isLoading={criar.isPending}
                            onClick={() => criar.mutate({ nome: novaBaia.trim(), tipo: novoTipo })}
                        >
                            Acrescentar
                        </Button>
                    </div>
                )}

                <ul className="flex flex-col gap-3">
                    {(baias.data ?? []).map((baia) => (
                        <LinhaDeBaia
                            key={baia.id}
                            baia={baia}
                            podeEditar={podeEditar}
                            salvando={atualizar.isPending && atualizar.variables?.id === baia.id}
                            removendo={remover.isPending && remover.variables === baia.id}
                            onSalvar={(body) => atualizar.mutate({ id: baia.id, body })}
                            onRemover={() => remover.mutate(baia.id)}
                        />
                    ))}
                </ul>

                {(baias.data ?? []).length === 0 && (
                    <p className="text-sm text-tertiary">
                        Nenhuma baia cadastrada: a agenda vai marcar sem baia. Use “Restaurar padrão” para criar as quatro do sistema.
                    </p>
                )}
            </Secao>

            <HorariosDaSemana
                dias={horarios.data ?? []}
                podeEditar={podeEditar}
                salvando={salvarHorarios.isPending}
                onSalvar={(dias) => salvarHorarios.mutate(dias)}
            />
        </div>
    );
}

// ───────────────────────── Baia ─────────────────────────

interface LinhaDeBaiaProps {
    baia: BaiaConfig;
    podeEditar: boolean;
    salvando: boolean;
    removendo: boolean;
    onSalvar: (body: BaiaBody) => void;
    onRemover: () => void;
}

function LinhaDeBaia({ baia, podeEditar, salvando, removendo, onSalvar, onRemover }: LinhaDeBaiaProps) {
    const [nome, setNome] = useState(baia.nome);
    const [tipo, setTipo] = useState<BayType>(baia.tipo);

    useEffect(() => {
        setNome(baia.nome);
        setTipo(baia.tipo);
    }, [baia.nome, baia.tipo]);

    const mudou = nome.trim() !== baia.nome || tipo !== baia.tipo;

    return (
        <li className={cx("flex flex-col gap-3 rounded-xl bg-secondary p-3", !baia.ativa && "opacity-60")}>
            <div className="flex flex-wrap items-center justify-between gap-2">
                <p className="text-sm font-semibold text-primary">{baia.nome}</p>
                <div className="flex items-center gap-2">
                    <Badge size="sm" color={baia.ativa ? "success" : "gray"}>
                        {baia.ativa ? "Na agenda" : "Fora da agenda"}
                    </Badge>
                    <Badge size="sm" color="gray">
                        {baia.tipoRotulo}
                    </Badge>
                </div>
            </div>

            {podeEditar && (
                <div className="linha-de-filtros flex flex-col gap-3 sm:flex-row sm:items-end">
                    <Input label="Nome" size="sm" value={nome} onChange={setNome} className="flex-1" />
                    <Select
                        label="Tipo"
                        size="sm"
                        options={CFG_TIPOS_DE_BAIA.map((t) => ({ id: t, label: BAY_TYPE_LABELS[t] }))}
                        value={tipo}
                        onChange={(v) => setTipo(v as BayType)}
                        className="sm:max-w-44"
                    />
                    <div className="flex flex-1 flex-wrap items-center justify-between gap-3">
                        <Toggle
                            size="sm"
                            label="Na agenda"
                            isSelected={baia.ativa}
                            isDisabled={salvando || removendo}
                            onChange={(ativa) => onSalvar({ ativa })}
                        />
                        {/* RowActions (CONTEXTO §5.4): Salvar fica na linha, Remover vai para o menu
                            em vermelho — apagar uma baia não pode ficar a um toque de salvar. */}
                        <RowActions
                            menuLabel={`Mais ações da baia ${baia.nome}`}
                            acoes={[
                                // Só entra na lista quando há o que salvar: o RowActions esconde
                                // ação desabilitada, então "sem mudança" é ausência, não botão morto.
                                ...(mudou
                                    ? [
                                          {
                                              chave: "salvar",
                                              rotulo: "Salvar",
                                              isLoading: salvando,
                                              onAction: () => onSalvar({ nome: nome.trim(), tipo }),
                                          },
                                      ]
                                    : []),
                                {
                                    chave: "remover",
                                    rotulo: "Remover baia",
                                    icone: Trash01,
                                    destrutiva: true,
                                    onAction: onRemover,
                                },
                            ]}
                        />
                    </div>
                </div>
            )}
        </li>
    );
}

// ───────────────────────── Horários ─────────────────────────

interface HorariosDaSemanaProps {
    dias: HorarioConfig[];
    podeEditar: boolean;
    salvando: boolean;
    onSalvar: (dias: HorarioBody[]) => void;
}

function HorariosDaSemana({ dias, podeEditar, salvando, onSalvar }: HorariosDaSemanaProps) {
    const [form, setForm] = useState<HorarioConfig[]>(dias);
    const original = useRef(dias);

    useEffect(() => {
        setForm(dias);
        original.current = dias;
    }, [dias]);

    const sujo = form.some((d, i) => {
        const antes = original.current[i];
        return (
            !antes ||
            d.fechado !== antes.fechado ||
            d.abre !== antes.abre ||
            d.fecha !== antes.fecha ||
            d.almocoInicio !== antes.almocoInicio ||
            d.almocoFim !== antes.almocoFim
        );
    });

    const set = (diaSemana: number, mudanca: Partial<HorarioConfig>) =>
        setForm((f) => f.map((d) => (d.diaSemana === diaSemana ? { ...d, ...mudanca } : d)));

    return (
        <Secao titulo="Horário de funcionamento" descricao="A agenda sombreia o que está fora e avisa quando o horário escolhido cai no almoço.">
            <ul className="flex flex-col gap-3">
                {form.map((dia) => (
                    <li key={dia.diaSemana} className="flex flex-col gap-3 rounded-xl bg-secondary p-3">
                        <div className="flex items-center justify-between gap-3">
                            <p className="text-sm font-semibold text-primary">{dia.diaRotulo}</p>
                            <Toggle
                                size="sm"
                                label={dia.fechado ? "Fechado" : "Aberto"}
                                isSelected={!dia.fechado}
                                isDisabled={!podeEditar || salvando}
                                onChange={(aberto) =>
                                    set(dia.diaSemana, {
                                        fechado: !aberto,
                                        // Reabrir um dia fechado sem horário não salvaria: entra o padrão.
                                        abre: aberto ? (dia.abre ?? "08:00") : null,
                                        fecha: aberto ? (dia.fecha ?? "18:00") : null,
                                    })
                                }
                            />
                        </div>

                        {!dia.fechado && (
                            <div className="grid grid-cols-2 gap-3 lg:grid-cols-4">
                                <Input
                                    label="Abre"
                                    type="time"
                                    size="sm"
                                    value={dia.abre ?? ""}
                                    onChange={(v) => set(dia.diaSemana, { abre: v || null })}
                                    isDisabled={!podeEditar || salvando}
                                />
                                <Input
                                    label="Fecha"
                                    type="time"
                                    size="sm"
                                    value={dia.fecha ?? ""}
                                    onChange={(v) => set(dia.diaSemana, { fecha: v || null })}
                                    isDisabled={!podeEditar || salvando}
                                />
                                <Input
                                    label="Almoço de"
                                    type="time"
                                    size="sm"
                                    value={dia.almocoInicio ?? ""}
                                    onChange={(v) => set(dia.diaSemana, { almocoInicio: v || null })}
                                    isDisabled={!podeEditar || salvando}
                                />
                                <Input
                                    label="Almoço até"
                                    type="time"
                                    size="sm"
                                    value={dia.almocoFim ?? ""}
                                    onChange={(v) => set(dia.diaSemana, { almocoFim: v || null })}
                                    isDisabled={!podeEditar || salvando}
                                />
                            </div>
                        )}
                    </li>
                ))}
            </ul>

            <BarraDeSalvar
                sujo={sujo}
                salvando={salvando}
                podeEditar={podeEditar}
                onSalvar={() =>
                    onSalvar(
                        form.map((d) => ({
                            diaSemana: d.diaSemana,
                            fechado: d.fechado,
                            abre: d.abre,
                            fecha: d.fecha,
                            almocoInicio: d.almocoInicio,
                            almocoFim: d.almocoFim,
                        })),
                    )
                }
                onDescartar={() => setForm(original.current)}
                rotulo="Salvar horário"
            />
        </Secao>
    );
}

export default BaiasEHorariosPanel;
