// /equipe · Equipe (TELAS §3.25) · Owner e Manager (`equipe.ver`).
// Tabela no desktop e cards no celular; papel editável por Select na própria linha; status em Badge
// (Ativo, Inativo, Convite pendente, Convite vencido); reenviar/cancelar convite e ativar/desativar
// com ConfirmModal. Convite em slideout; "Reatribuir OS do dia" em modal (EQP-04).
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Copy01, RefreshCcw01, Shuffle01, SlashCircle01, UserPlus01, UserX01, Users01 } from "@untitledui/icons";
import { ConfirmModal } from "@/components/application/modals/confirm-modal";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { Avatar } from "@/components/base/avatar/avatar";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Dropdown } from "@/components/base/dropdown/dropdown";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { InviteSlideout } from "@/components/features/equipe/invite-slideout";
import { ReassignModal } from "@/components/features/equipe/reassign-modal";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { RoleBadge } from "@/components/shared/role-badge";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import type { Membro, MembroStatus } from "@/lib/api/equipe";
import { equipeApi, equipeKeys } from "@/lib/api/equipe";
import type { UserRole } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { MEMBRO_STATUS_COLORS, PAPEL_ITEMS, STATUS_FILTER_ITEMS, papeisAtribuiveis, ultimoAcessoLabel } from "@/lib/labels/equipe";
import { notify } from "@/lib/notify";
import { keepWithin } from "@/lib/query";
import { copyText } from "@/utils/copy-text";

const TAMANHO_PAGINA = 20;

type AcaoPendente =
    { tipo: "reenviar"; membro: Membro } | { tipo: "cancelar"; membro: Membro } | { tipo: "ativar"; membro: Membro } | { tipo: "desativar"; membro: Membro };

/** Texto do ConfirmModal por ação (verbo + objeto, dizendo o que acontece). */
const TEXTOS: Record<AcaoPendente["tipo"], { titulo: string; confirmar: string; icone: typeof RefreshCcw01 }> = {
    reenviar: { titulo: "Reenviar convite?", confirmar: "Reenviar convite", icone: RefreshCcw01 },
    cancelar: { titulo: "Cancelar convite?", confirmar: "Cancelar convite", icone: UserX01 },
    ativar: { titulo: "Ativar acesso?", confirmar: "Ativar acesso", icone: RefreshCcw01 },
    desativar: { titulo: "Desativar acesso?", confirmar: "Desativar acesso", icone: SlashCircle01 },
};

export default function EquipeListaPage() {
    const { tenant, user, role, can } = useAuth();
    const queryClient = useQueryClient();

    const [busca, setBusca] = useState("");
    const [buscaAtiva, setBuscaAtiva] = useState("");
    const [status, setStatus] = useState<MembroStatus | "todos">("todos");
    const [papel, setPapel] = useState<string | null>(null);
    const [pagina, setPagina] = useState(1);
    const [convidando, setConvidando] = useState(false);
    const [reatribuindo, setReatribuindo] = useState(false);
    const [acao, setAcao] = useState<AcaoPendente | null>(null);

    // Busca com respiro: digitar não dispara uma consulta por tecla.
    useEffect(() => {
        const t = window.setTimeout(() => {
            setBuscaAtiva(busca.trim());
            setPagina(1);
        }, 350);
        return () => window.clearTimeout(t);
    }, [busca]);

    const params = useMemo(
        () => ({
            page: pagina,
            pageSize: TAMANHO_PAGINA,
            q: buscaAtiva || undefined,
            papel: (papel as UserRole | null) ?? undefined,
            status: status === "todos" ? undefined : status,
        }),
        [pagina, buscaAtiva, papel, status],
    );

    const lista = useQuery({
        queryKey: equipeKeys.lista(tenant?.id, params),
        queryFn: () => equipeApi.listar(params),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const membros = lista.data?.items ?? [];
    const totalPaginas = Math.max(1, Math.ceil((lista.data?.total ?? 0) / TAMANHO_PAGINA));
    const temFiltro = !!buscaAtiva || status !== "todos" || !!papel;
    const podeEditar = can("equipe.editar");

    function invalidar() {
        queryClient.invalidateQueries({ queryKey: ["equipe", tenant?.id ?? null] });
    }

    const trocarPapel = useMutation({
        mutationFn: ({ id, papel: novo }: { id: string; papel: UserRole }) => equipeApi.atualizar(id, { papel: novo }),
        onSuccess: (resultado) => {
            invalidar();
            notify.success(
                `${resultado.membro.nome} agora é ${resultado.membro.papelRotulo}`,
                resultado.papelVigenteNoProximoAcesso ? "Vale no próximo acesso dessa pessoa." : undefined,
            );
        },
        onError: (error) => notify.warning("Não deu para trocar o papel", errorMessage(error)),
    });

    const mudarAtivo = useMutation({
        mutationFn: ({ id, ativo }: { id: string; ativo: boolean }) => equipeApi.mudarAtivo(id, ativo),
        onSuccess: (membro) => {
            invalidar();
            setAcao(null);
            notify.success(membro.ativo ? `${membro.nome} voltou para a equipe` : `${membro.nome} não tem mais acesso`, "O histórico foi preservado.");
        },
        onError: (error) => notify.warning("Não deu para mudar o acesso", errorMessage(error)),
    });

    const reenviar = useMutation({
        mutationFn: (id: string) => equipeApi.reenviarConvite(id),
        onSuccess: async (resultado) => {
            invalidar();
            setAcao(null);
            try {
                await copyText(resultado.conviteUrl);
                notify.success("Convite reenviado", "O link novo já está copiado: cole no WhatsApp da pessoa.");
            } catch {
                notify.success("Convite reenviado", `Link: ${resultado.conviteUrl}`);
            }
        },
        onError: (error) => notify.warning("Não deu para reenviar o convite", errorMessage(error)),
    });

    const cancelar = useMutation({
        mutationFn: (id: string) => equipeApi.cancelarConvite(id),
        onSuccess: (_dados, id) => {
            const nome = membros.find((m) => m.id === id)?.nome ?? "O convite";
            invalidar();
            setAcao(null);
            notify.error("Convite cancelado", `${nome} não poderá mais usar o link.`);
        },
        onError: (error) => notify.warning("Não deu para cancelar o convite", errorMessage(error)),
    });

    const confirmando = reenviar.isPending || cancelar.isPending || mudarAtivo.isPending;

    function confirmar() {
        if (!acao) return;
        const id = acao.membro.id;
        if (acao.tipo === "reenviar") reenviar.mutate(id);
        else if (acao.tipo === "cancelar") cancelar.mutate(id);
        else mudarAtivo.mutate({ id, ativo: acao.tipo === "ativar" });
    }

    /** Papel do próprio usuário e papel de um dono (para quem não é dono) ficam travados. */
    function papelTravado(m: Membro) {
        return !podeEditar || m.id === user?.id || (m.papel === "Owner" && role !== "Owner");
    }

    function acoesDoMembro(m: Membro) {
        const pendente = m.status === "ConvitePendente" || m.status === "ConviteVencido";
        return (
            <Dropdown.Root>
                <Dropdown.DotsButton className="size-11 shrink-0" />
                <Dropdown.Popover>
                    <Dropdown.Menu>
                        {pendente && <Dropdown.Item icon={RefreshCcw01} label="Reenviar convite" onAction={() => setAcao({ tipo: "reenviar", membro: m })} />}
                        {pendente && <Dropdown.Item icon={UserX01} label="Cancelar convite" onAction={() => setAcao({ tipo: "cancelar", membro: m })} />}
                        {!pendente && m.ativo && (
                            <Dropdown.Item
                                icon={SlashCircle01}
                                label="Desativar acesso"
                                isDisabled={papelTravado(m)}
                                onAction={() => setAcao({ tipo: "desativar", membro: m })}
                            />
                        )}
                        {!pendente && !m.ativo && (
                            <Dropdown.Item
                                icon={RefreshCcw01}
                                label="Ativar acesso"
                                isDisabled={papelTravado(m)}
                                onAction={() => setAcao({ tipo: "ativar", membro: m })}
                            />
                        )}
                        {m.telefone && <Dropdown.Item icon={Copy01} label="Copiar telefone" onAction={() => copyText(m.telefone!)} />}
                    </Dropdown.Menu>
                </Dropdown.Popover>
            </Dropdown.Root>
        );
    }

    function selectDePapel(m: Membro, tamanho: "sm" | "md") {
        return (
            <Select
                label={`Papel de ${m.nome}`}
                hideLabel
                size={tamanho}
                options={papeisAtribuiveis(role)}
                value={m.papel}
                isDisabled={papelTravado(m) || trocarPapel.isPending}
                onChange={(novo) => novo !== m.papel && trocarPapel.mutate({ id: m.id, papel: novo as UserRole })}
                className="min-w-40"
            />
        );
    }

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-4 lg:flex-row lg:items-start lg:justify-between">
                <div className="flex flex-col gap-1">
                    <h1 className="text-display-xs font-semibold text-primary">Equipe</h1>
                    <p className="text-md text-tertiary">Quem trabalha na oficina, com que papel e quem ainda não aceitou o convite.</p>
                </div>
                <div className="flex flex-col gap-3 sm:flex-row">
                    {can("execucao.reatribuir_lote") && (
                        <Button color="secondary" size="lg" className="min-h-11" iconLeading={Shuffle01} onClick={() => setReatribuindo(true)}>
                            Reatribuir OS do dia
                        </Button>
                    )}
                    {can("equipe.convidar") && (
                        <Button size="lg" className="min-h-11" iconLeading={UserPlus01} onClick={() => setConvidando(true)}>
                            Convidar
                        </Button>
                    )}
                </div>
            </header>

            <FilterBar
                aria-label="Filtrar equipe por situação"
                options={STATUS_FILTER_ITEMS.map((s) => ({ id: s.id, label: s.label }))}
                value={status}
                onChange={(id) => {
                    setStatus(id as MembroStatus | "todos");
                    setPagina(1);
                }}
            >
                <div className="flex flex-col gap-3 sm:flex-row sm:items-center">
                    <Input
                        aria-label="Buscar na equipe"
                        size="sm"
                        type="search"
                        placeholder="Nome ou e-mail"
                        value={busca}
                        onChange={setBusca}
                        className="sm:w-64"
                    />
                    <Select
                        label="Papel"
                        hideLabel
                        size="sm"
                        placeholder="Todos os papéis"
                        options={[{ id: "", label: "Todos os papéis" }, ...PAPEL_ITEMS]}
                        value={papel ?? ""}
                        onChange={(valor) => {
                            setPapel(valor || null);
                            setPagina(1);
                        }}
                        className="sm:w-48"
                    />
                </div>
            </FilterBar>

            {lista.isError ? (
                <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
            ) : lista.isPending ? (
                <SkeletonList count={5} variant="row" />
            ) : membros.length === 0 ? (
                temFiltro ? (
                    <NoResults
                        onClear={() => {
                            setBusca("");
                            setStatus("todos");
                            setPapel(null);
                        }}
                    />
                ) : (
                    <EmptyState
                        icon={Users01}
                        title="Sua equipe começa aqui"
                        description="Convide quem atende, quem conserta e quem cuida do caixa. Cada pessoa cria a própria senha pelo link."
                        action={can("equipe.convidar") ? { label: "Convidar alguém", onClick: () => setConvidando(true), icon: UserPlus01 } : undefined}
                    />
                )
            ) : (
                <TableCard.Root>
                    {/* Desktop */}
                    <div className="hidden md:block">
                        <Table aria-label="Equipe da oficina">
                            <Table.Header>
                                <Table.Head id="membro" label="Membro" isRowHeader className="w-full" />
                                <Table.Head id="papel" label="Papel" />
                                <Table.Head id="status" label="Situação" />
                                <Table.Head id="contato" label="WhatsApp" />
                                <Table.Head id="acesso" label="Último acesso" />
                                <Table.Head id="acoes" label="" className="w-16" />
                            </Table.Header>
                            <Table.Body items={membros}>
                                {(m: Membro) => (
                                    <Table.Row id={m.id}>
                                        <Table.Cell>
                                            <div className="flex items-center gap-3">
                                                <Avatar size="md" src={m.avatarUrl} alt={m.nome} initials={iniciais(m.nome)} />
                                                <div className="flex min-w-0 flex-col">
                                                    <span className="truncate text-sm font-medium text-primary">{m.nome}</span>
                                                    <span className="truncate text-sm text-tertiary">{m.email}</span>
                                                    {m.especialidades.length > 0 && (
                                                        <span className="truncate text-xs text-quaternary">{m.especialidades.join(" · ")}</span>
                                                    )}
                                                </div>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>{selectDePapel(m, "sm")}</Table.Cell>
                                        <Table.Cell>
                                            <Badge size="sm" color={MEMBRO_STATUS_COLORS[m.status]}>
                                                {m.statusRotulo}
                                            </Badge>
                                        </Table.Cell>
                                        <Table.Cell>{m.telefoneFormatado ?? "—"}</Table.Cell>
                                        <Table.Cell>{ultimoAcessoLabel(m.ultimoAcesso)}</Table.Cell>
                                        <Table.Cell>{acoesDoMembro(m)}</Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>

                    {/* Celular: um card por pessoa, com o papel editável embaixo */}
                    <MobileList items={membros} getKey={(m) => m.id} actions={(m) => acoesDoMembro(m)}>
                        {(m) => (
                            <div className="flex min-w-0 flex-1 flex-col gap-2">
                                <div className="flex items-start justify-between gap-3">
                                    <div className="flex min-w-0 items-center gap-3">
                                        <Avatar size="md" src={m.avatarUrl} alt={m.nome} initials={iniciais(m.nome)} />
                                        <div className="flex min-w-0 flex-col">
                                            <span className="truncate text-sm font-medium text-primary">{m.nome}</span>
                                            <span className="truncate text-xs text-tertiary">{m.telefoneFormatado ?? m.email}</span>
                                        </div>
                                    </div>
                                    <Badge size="sm" color={MEMBRO_STATUS_COLORS[m.status]}>
                                        {m.statusRotulo}
                                    </Badge>
                                </div>
                                {papelTravado(m) ? (
                                    // Papel travado é LEITURA (o Dono não troca o próprio papel, e
                                    // convite pendente ainda não tem papel para trocar): vira tarja,
                                    // que lê melhor que texto cinza. Editável continua Select — tarja
                                    // bonita que não deixa editar seria pior que o texto.
                                    <p className="flex flex-wrap items-center gap-1.5 text-xs text-quaternary">
                                        <RoleBadge papel={m.papel} rotulo={m.papelRotulo} />
                                        {ultimoAcessoLabel(m.ultimoAcesso)}
                                    </p>
                                ) : (
                                    selectDePapel(m, "sm")
                                )}
                            </div>
                        )}
                    </MobileList>

                    {totalPaginas > 1 && <PaginationCardDefault page={pagina} total={totalPaginas} onPageChange={setPagina} />}
                </TableCard.Root>
            )}

            <InviteSlideout isOpen={convidando} onClose={() => setConvidando(false)} />
            <ReassignModal isOpen={reatribuindo} onClose={() => setReatribuindo(false)} membros={membros} />

            <ConfirmModal
                isOpen={!!acao}
                icon={acao ? TEXTOS[acao.tipo].icone : RefreshCcw01}
                title={acao ? TEXTOS[acao.tipo].titulo : ""}
                confirmLabel={acao ? TEXTOS[acao.tipo].confirmar : ""}
                busy={confirmando}
                onConfirm={confirmar}
                onClose={() => !confirmando && setAcao(null)}
            >
                {acao ? textoDaAcao(acao) : ""}
            </ConfirmModal>
        </div>
    );
}

function textoDaAcao(acao: AcaoPendente) {
    const nome = acao.membro.nome;
    switch (acao.tipo) {
        case "reenviar":
            return `${nome} recebe um link novo, válido por 7 dias. O link anterior deixa de funcionar.`;
        case "cancelar":
            return `O convite de ${nome} é apagado e o link para de funcionar. Para trazer essa pessoa depois, convide de novo.`;
        case "ativar":
            return `${nome} volta a entrar no sistema com o papel de ${acao.membro.papelRotulo}.`;
        default:
            return `${nome} perde o acesso agora (as sessões abertas caem), mas o histórico de OS e apontamentos continua no sistema.`;
    }
}

/** Iniciais para o avatar sem foto: "Maria Souza" → "MS". */
function iniciais(nome: string) {
    const partes = nome.trim().split(/\s+/);
    const primeira = partes[0]?.[0] ?? "";
    const ultima = partes.length > 1 ? (partes[partes.length - 1][0] ?? "") : "";
    return (primeira + ultima).toUpperCase();
}
