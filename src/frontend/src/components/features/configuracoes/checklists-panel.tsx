// Aba Checklists (TELAS §3.29; API §3). Os modelos e os itens pertencem ao módulo `execucao`: a
// rota é de Configurações, a regra é de lá. Três coisas que a tela precisa dizer:
//
//  1. a lista de itens salva é a lista FINAL — item apagado aqui sai do modelo;
//  2. item já respondido em alguma OS não é apagado, e o backend devolve isso em `avisos`: a tela
//     MOSTRA esse aviso (foi para isso que o serviço o criou);
//  3. modelo em uso é ARQUIVADO, não excluído — por isso o botão diz "Arquivar".
import { useState } from "react";
import { AlertTriangle, ArrowDown, ArrowUp, Plus, RefreshCw01, Trash01 } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { ConfirmModal } from "@/components/application/modals/confirm-modal";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { RowActions } from "@/components/shared/row-actions";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import {
    type ChecklistTemplateBody,
    type ChecklistTemplateConfig,
    type ChecklistTemplateItemBody,
    configuracoesApi,
    configuracoesKeys,
} from "@/lib/api/configuracoes";
import type { ChecklistKind } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { CHECKLIST_KIND_LABELS, TIRE_POSITION_LABELS } from "@/lib/labels/execucao";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";
import { Avisos, BarraDeSalvar, Secao } from "./secao";

const TIPOS: { id: ChecklistKind; label: string }[] = [
    { id: "CheckIn", label: CHECKLIST_KIND_LABELS.CheckIn },
    { id: "Inspection", label: CHECKLIST_KIND_LABELS.Inspection },
];

const POSICOES_DE_PNEU = ["", "FL", "FR", "RL", "RR", "SPARE"];

export interface ChecklistsPanelProps {
    podeEditar: boolean;
}

export function ChecklistsPanel({ podeEditar }: ChecklistsPanelProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();

    const [editando, setEditando] = useState<ChecklistTemplateConfig | "novo" | null>(null);
    const [arquivando, setArquivando] = useState<ChecklistTemplateConfig | null>(null);
    const [avisos, setAvisos] = useState<string[]>([]);

    const modelos = useQuery({
        queryKey: configuracoesKeys.checklists(tenantId),
        queryFn: () => configuracoesApi.checklists.listar(),
    });

    const invalidar = () => queryClient.invalidateQueries({ queryKey: configuracoesKeys.checklists(tenantId) });

    const salvar = useMutation({
        mutationFn: ({ id, body }: { id: string | null; body: ChecklistTemplateBody }) =>
            id ? configuracoesApi.checklists.atualizar(id, body) : configuracoesApi.checklists.criar(body),
        onSuccess: async (r) => {
            notify.success("Modelo salvo", r.template?.nome);
            setAvisos(r.avisos);
            setEditando(null);
            await invalidar();
        },
        onError: (erro) => notify.warning("Não deu para salvar o modelo", errorMessage(erro)),
    });

    const arquivar = useMutation({
        mutationFn: (id: string) => configuracoesApi.checklists.arquivar(id),
        onSuccess: async (r) => {
            notify.success(r.template ? "Modelo arquivado" : "Modelo excluído", r.template?.nome);
            setAvisos(r.avisos);
            setArquivando(null);
            await invalidar();
        },
        onError: (erro) => notify.warning("Não deu para arquivar", errorMessage(erro)),
    });

    const restaurar = useMutation({
        mutationFn: () => configuracoesApi.checklists.restaurarPadrao(),
        onSuccess: async (r) => {
            notify.success(
                r.itensCriados === 0 ? "Nada a restaurar" : `${r.itensCriados} item(ns) recriado(s)`,
                r.itensCriados === 0 ? "Os modelos padrão já existem." : "O que você editou foi mantido.",
            );
            await invalidar();
        },
        onError: (erro) => notify.warning("Não deu para restaurar", errorMessage(erro)),
    });

    if (modelos.isLoading) return <SkeletonList count={3} variant="row" />;
    if (modelos.isError) {
        return <ErrorState error={modelos.error} onRetry={() => modelos.refetch()} isRetrying={modelos.isFetching} />;
    }

    const lista = modelos.data ?? [];

    if (editando) {
        return (
            <EditorDeModelo
                modelo={editando === "novo" ? null : editando}
                salvando={salvar.isPending}
                onCancelar={() => setEditando(null)}
                onSalvar={(body) => salvar.mutate({ id: editando === "novo" ? null : editando.id, body })}
            />
        );
    }

    return (
        <div className="flex flex-col gap-4">
            <Avisos itens={avisos} />

            <Secao
                titulo="Modelos de checklist"
                descricao="O mecânico responde estes itens na OS. O de entrada roda no check-in; os de inspeção, durante o serviço."
                acao={
                    podeEditar ? (
                        <div className="flex flex-wrap gap-2">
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
                            <Button size="md" className="min-h-11" iconLeading={Plus} onClick={() => setEditando("novo")}>
                                Novo modelo
                            </Button>
                        </div>
                    ) : undefined
                }
            >
                {lista.length === 0 ? (
                    <EmptyState
                        compact
                        title="Nenhum modelo de checklist"
                        description="Use “Restaurar padrão” para criar os quatro do sistema (Entrada, Revisão geral, Freios e Suspensão)."
                        action={podeEditar ? { label: "Restaurar padrão", onClick: () => restaurar.mutate(), icon: RefreshCw01 } : undefined}
                    />
                ) : (
                    <ul className="flex flex-col gap-3">
                        {lista.map((modelo) => (
                            <li
                                key={modelo.id}
                                className={cx("flex flex-col gap-3 rounded-xl bg-secondary p-3", !modelo.ativo && "opacity-60")}
                            >
                                <div className="flex flex-wrap items-start justify-between gap-2">
                                    <div className="min-w-0">
                                        <p className="text-sm font-semibold text-primary">{modelo.nome}</p>
                                        <p className="text-xs text-tertiary">
                                            {modelo.itens.length} {modelo.itens.length === 1 ? "item" : "itens"} · {modelo.tipoRotulo}
                                        </p>
                                    </div>
                                    <div className="flex flex-wrap items-center gap-2">
                                        {!modelo.ativo && (
                                            <Badge size="sm" color="gray">
                                                Arquivado
                                            </Badge>
                                        )}
                                        {modelo.padrao && (
                                            <Badge size="sm" color="brand">
                                                Sugerido na OS
                                            </Badge>
                                        )}
                                        {modelo.exigidoNoPronto && (
                                            <Badge size="sm" color="warning">
                                                Exigido no pronto
                                            </Badge>
                                        )}
                                        {modelo.padraoDoSistema && (
                                            <Badge size="sm" color="gray">
                                                Do sistema
                                            </Badge>
                                        )}
                                    </div>
                                </div>

                                {/* RowActions (CONTEXTO §5.4): "Editar itens" fica na linha e
                                    "Arquivar" vai para o menu em vermelho — arquivar um modelo tira
                                    os itens das próximas OS e não pode ficar colado em editar. */}
                                {podeEditar && (
                                    <RowActions
                                        menuLabel={`Mais ações do modelo ${modelo.nome}`}
                                        className="justify-start"
                                        acoes={[
                                            { chave: "editar", rotulo: "Editar itens", onAction: () => setEditando(modelo) },
                                            ...(modelo.ativo
                                                ? [
                                                      {
                                                          chave: "arquivar",
                                                          rotulo: "Arquivar modelo",
                                                          icone: Trash01,
                                                          destrutiva: true,
                                                          onAction: () => setArquivando(modelo),
                                                      },
                                                  ]
                                                : []),
                                        ]}
                                    />
                                )}
                            </li>
                        ))}
                    </ul>
                )}
            </Secao>

            <ConfirmModal
                isOpen={arquivando !== null}
                icon={AlertTriangle}
                title={arquivando ? `Arquivar “${arquivando.nome}”?` : ""}
                confirmLabel="Arquivar"
                busy={arquivar.isPending}
                onConfirm={() => arquivando && arquivar.mutate(arquivando.id)}
                onClose={() => setArquivando(null)}
            >
                O modelo sai da lista das próximas OS. As respostas já dadas continuam no histórico — modelo nunca usado é excluído de vez.
            </ConfirmModal>
        </div>
    );
}

// ───────────────────────── Editor de um modelo ─────────────────────────

interface ItemRascunho extends ChecklistTemplateItemBody {
    /** Chave estável da lista: o `id` do servidor ou um temporário do item recém-criado. */
    chave: string;
}

interface EditorDeModeloProps {
    modelo: ChecklistTemplateConfig | null;
    salvando: boolean;
    onCancelar: () => void;
    onSalvar: (body: ChecklistTemplateBody) => void;
}

function EditorDeModelo({ modelo, salvando, onCancelar, onSalvar }: EditorDeModeloProps) {
    const [nome, setNome] = useState(modelo?.nome ?? "");
    const [tipo, setTipo] = useState<ChecklistKind>(modelo?.tipo ?? "Inspection");
    const [padrao, setPadrao] = useState(modelo?.padrao ?? false);
    const [exigidoNoPronto, setExigidoNoPronto] = useState(modelo?.exigidoNoPronto ?? false);
    const [ativo, setAtivo] = useState(modelo?.ativo ?? true);
    const [itens, setItens] = useState<ItemRascunho[]>(
        () =>
            modelo?.itens.map((i) => ({
                chave: i.id,
                id: i.id,
                rotulo: i.rotulo,
                grupo: i.grupo,
                ordem: i.ordem,
                maintenanceTypeId: i.maintenanceTypeId,
                servicoSugeridoId: i.servicoSugeridoId,
                posicaoPneu: i.posicaoPneu,
            })) ?? [],
    );

    const acrescentar = () =>
        setItens((lista) => [
            ...lista,
            { chave: `novo-${Date.now()}-${lista.length}`, rotulo: "", grupo: null, ordem: (lista.length + 1) * 10 },
        ]);

    const mover = (indice: number, direcao: -1 | 1) =>
        setItens((lista) => {
            const destino = indice + direcao;
            if (destino < 0 || destino >= lista.length) return lista;
            const copia = [...lista];
            [copia[indice], copia[destino]] = [copia[destino], copia[indice]];
            return copia;
        });

    const set = (chave: string, mudanca: Partial<ItemRascunho>) =>
        setItens((lista) => lista.map((i) => (i.chave === chave ? { ...i, ...mudanca } : i)));

    const validos = itens.filter((i) => i.rotulo.trim().length > 0);
    const podeSalvar = nome.trim().length > 0 && validos.length > 0;

    const salvar = () =>
        onSalvar({
            nome: nome.trim(),
            tipo,
            padrao,
            exigidoNoPronto,
            ativo,
            ordem: modelo?.ordem ?? 0,
            // A ORDEM DA TELA É A ORDEM GRAVADA: o índice vira `ordem`, e o que foi apagado na tela
            // simplesmente não vai no corpo — é o que o serviço entende como remoção.
            itens: validos.map((i, indice) => ({
                id: i.id ?? null,
                rotulo: i.rotulo.trim(),
                grupo: i.grupo?.trim() || null,
                ordem: (indice + 1) * 10,
                maintenanceTypeId: i.maintenanceTypeId ?? null,
                servicoSugeridoId: i.servicoSugeridoId ?? null,
                posicaoPneu: i.posicaoPneu || null,
            })),
        });

    return (
        <div className="flex flex-col gap-4">
            <Secao
                titulo={modelo ? `Editar “${modelo.nome}”` : "Novo modelo de checklist"}
                descricao="Os itens aparecem na OS na ordem desta lista. Item apagado aqui sai do modelo."
                acao={
                    <Button size="md" color="secondary" className="min-h-11" onClick={onCancelar} isDisabled={salvando}>
                        Voltar
                    </Button>
                }
            >
                <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                    <Input label="Nome do modelo" isRequired value={nome} onChange={setNome} placeholder="Revisão de 10 mil km" />
                    <Select label="Quando usar" options={TIPOS} value={tipo} onChange={(v) => setTipo(v as ChecklistKind)} />
                </div>

                <div className="flex flex-col gap-3 sm:flex-row sm:flex-wrap sm:gap-6">
                    <Toggle size="sm" label="Sugerir na OS" hint="Já vem marcado para o mecânico." isSelected={padrao} onChange={setPadrao} />
                    <Toggle
                        size="sm"
                        label="Exigir para marcar pronto"
                        hint="Vale quando a exigência de checklist está ligada em Atendimento."
                        isSelected={exigidoNoPronto}
                        onChange={setExigidoNoPronto}
                    />
                    <Toggle size="sm" label="Ativo" isSelected={ativo} onChange={setAtivo} />
                </div>
            </Secao>

            <Secao
                titulo="Itens"
                descricao="Cada linha é uma pergunta que o mecânico responde com Ok, Atenção, Trocar ou Faltando."
                acao={
                    <Button size="md" color="secondary" className="min-h-11" iconLeading={Plus} onClick={acrescentar}>
                        Novo item
                    </Button>
                }
            >
                {itens.length === 0 ? (
                    <p className="text-sm text-tertiary">Um modelo precisa de pelo menos um item.</p>
                ) : (
                    <ul className="flex flex-col gap-3">
                        {itens.map((item, indice) => (
                            <li key={item.chave} className="flex flex-col gap-3 rounded-xl bg-secondary p-3">
                                <div className="grid grid-cols-1 gap-3 sm:grid-cols-3">
                                    <Input
                                        label="Item"
                                        size="sm"
                                        value={item.rotulo}
                                        onChange={(v) => set(item.chave, { rotulo: v })}
                                        placeholder="Pastilha de freio dianteira"
                                        className="sm:col-span-2"
                                    />
                                    <Input
                                        label="Grupo"
                                        size="sm"
                                        value={item.grupo ?? ""}
                                        onChange={(v) => set(item.chave, { grupo: v })}
                                        placeholder="Freios"
                                    />
                                </div>
                                <div className="flex flex-wrap items-end justify-between gap-3">
                                    <Select
                                        label="Posição do pneu"
                                        size="sm"
                                        options={POSICOES_DE_PNEU.map((p) => ({
                                            id: p || "nenhuma",
                                            label: p ? TIRE_POSITION_LABELS[p] : "Não é pneu",
                                        }))}
                                        value={item.posicaoPneu || "nenhuma"}
                                        onChange={(v) => set(item.chave, { posicaoPneu: v === "nenhuma" ? null : v })}
                                        className="max-w-56"
                                    />
                                    <div className="flex items-center gap-1">
                                        <Button
                                            size="sm"
                                            color="link-gray"
                                            className="min-h-11"
                                            iconLeading={ArrowUp}
                                            aria-label={`Subir ${item.rotulo || "item"}`}
                                            isDisabled={indice === 0}
                                            onClick={() => mover(indice, -1)}
                                        />
                                        <Button
                                            size="sm"
                                            color="link-gray"
                                            className="min-h-11"
                                            iconLeading={ArrowDown}
                                            aria-label={`Descer ${item.rotulo || "item"}`}
                                            isDisabled={indice === itens.length - 1}
                                            onClick={() => mover(indice, 1)}
                                        />
                                        <Button
                                            size="sm"
                                            color="link-gray"
                                            className="min-h-11"
                                            iconLeading={Trash01}
                                            aria-label={`Apagar ${item.rotulo || "item"}`}
                                            onClick={() => setItens((lista) => lista.filter((i) => i.chave !== item.chave))}
                                        />
                                    </div>
                                </div>
                            </li>
                        ))}
                    </ul>
                )}

                <BarraDeSalvar
                    sujo={podeSalvar}
                    salvando={salvando}
                    podeEditar
                    onSalvar={salvar}
                    onDescartar={onCancelar}
                    rotulo="Salvar modelo"
                    aviso={
                        !podeSalvar ? (
                            <p className="text-xs text-tertiary">Dê um nome ao modelo e escreva pelo menos um item para salvar.</p>
                        ) : undefined
                    }
                />
            </Secao>
        </div>
    );
}

export default ChecklistsPanel;
