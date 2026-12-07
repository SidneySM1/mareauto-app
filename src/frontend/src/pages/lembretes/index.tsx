// /lembretes · Lembretes · Dono, Gerente, Recepção, Comercial (TELAS §3.22; API §13; LEM-01/LEM-02).
//
// É a fila de trabalho do dia: quem precisa de um contato, por quê, e o que fazer a respeito.
// Quatro decisões de tela que vêm do que a oficina faz de verdade:
//
//   1. "Hoje" INCLUI o atrasado. Uma fila que esconde o lembrete de ontem porque ninguém tratou é
//      uma fila que perde cliente. A aba "Atrasados" existe para priorizar, não para esconder.
//   2. Os chips por TIPO contam o recorte inteiro (vêm do back), não a página.
//   3. "Enviar em lote" mostra o resultado POR ITEM: quantos entraram na fila de envio e quantos
//      foram suprimidos, com o motivo. Dizer só "enviado" esconderia o cliente sem opt-in de quem
//      poderia resolver com um telefonema.
//   4. Lembrete suprimido continua na fila, com o aviso amarelo no card — ele ainda precisa de ação
//      humana, só não por WhatsApp.
import { useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Bell03, Calendar, CheckCircle, Plus, SearchLg, Send01, XClose } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { Input } from "@/components/base/input/input";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { LembreteCard } from "@/components/features/lembretes/lembrete-card";
import { NovoLembreteSheet } from "@/components/features/lembretes/novo-lembrete-sheet";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { PlateBadge } from "@/components/shared/plate-badge";
import { Can } from "@/components/shared/role-gate";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import type { ContadoresDeLembrete, LembreteItem, LembretesFiltro } from "@/lib/api/lembretes";
import { lembretesApi, lembretesKeys } from "@/lib/api/lembretes";
import type { ReminderStatus, ReminderType } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import {
    ABAS_DE_LEMBRETE,
    type AbaDeLembrete,
    DIAS_PARA_ADIAR,
    horaDeLembrete,
    MAX_LEMBRETES_POR_LOTE,
    REMINDER_STATUS_COLORS,
    REMINDER_TYPE_CHIPS,
    REMINDER_TYPE_ORDER,
    SITUACOES_DO_HISTORICO,
    tomDoVencimentoDeLembrete,
} from "@/lib/labels/lembretes";
import { notify } from "@/lib/notify";
import { keepWithin } from "@/lib/query";
import { cx } from "@/utils/cx";

const TAMANHO_PAGINA = 20;
const TODOS_OS_TIPOS = "todos";
const TODAS_AS_SITUACOES = "todas";

/**
 * Contador de cada chip de situação. `Pending` e `Snoozed` compartilham `naFila` porque é assim que
 * o back conta ("na fila" é o estado, adiado é um detalhe de quando volta).
 */
const CONTADOR_DA_SITUACAO: Partial<Record<ReminderStatus, (c?: ContadoresDeLembrete) => number | undefined>> = {
    Pending: (c) => c?.naFila,
    Sent: (c) => c?.enviados,
    Done: (c) => c?.concluidos,
    Cancelled: (c) => c?.cancelados,
};

const TOM_DO_VENCIMENTO = {
    default: "font-medium text-primary",
    warning: "font-medium text-warning-primary",
    muted: "text-tertiary",
} as const;

export default function LembretesPage() {
    const { tenant } = useAuth();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [params, setParams] = useSearchParams();

    const abaDaUrl = params.get("data");
    const aba: AbaDeLembrete = ABAS_DE_LEMBRETE.some((a) => a.id === abaDaUrl) ? (abaDaUrl as AbaDeLembrete) : "hoje";

    const tipoDaUrl = params.get("tipo");
    const tipo = tipoDaUrl && REMINDER_TYPE_ORDER.includes(tipoDaUrl as ReminderType) ? (tipoDaUrl as ReminderType) : null;

    // Situação só vale no histórico: nas abas de fila o estado é implícito (na fila = Pending/Snoozed).
    const statusDaUrl = params.get("status");
    const situacao =
        aba === "todos" && statusDaUrl && SITUACOES_DO_HISTORICO.some((s) => s.id === statusDaUrl)
            ? (statusDaUrl as ReminderStatus)
            : null;

    const [busca, setBusca] = useState("");
    const [pagina, setPagina] = useState(1);
    const [selecionados, setSelecionados] = useState<string[]>([]);
    const [criando, setCriando] = useState(false);
    const [adiando, setAdiando] = useState<LembreteItem | null>(null);

    const filtro = useMemo<LembretesFiltro>(
        () => ({
            data: aba,
            tipo: tipo ? [tipo] : null,
            status: situacao ? [situacao] : null,
            q: busca.trim() || undefined,
        }),
        [aba, tipo, situacao, busca],
    );

    // Trocar aba, tipo ou busca volta para a primeira página e limpa a seleção (senão o lote
    // enviaria itens que já saíram da tela).
    useEffect(() => {
        setPagina(1);
        setSelecionados([]);
    }, [filtro]);

    const lista = useQuery({
        queryKey: lembretesKeys.lista(tenant?.id, { ...filtro, page: pagina, pageSize: TAMANHO_PAGINA }),
        queryFn: () => lembretesApi.listar({ ...filtro, page: pagina, pageSize: TAMANHO_PAGINA }),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const itens = lista.data?.items ?? [];
    const contadores = lista.data?.contadores;
    const total = lista.data?.total ?? 0;
    const totalPaginas = Math.max(1, Math.ceil(total / TAMANHO_PAGINA));

    function recarregar() {
        queryClient.invalidateQueries({ queryKey: lembretesKeys.todas(tenant?.id) });
    }

    const enviar = useMutation({
        mutationFn: (lembrete: LembreteItem) => lembretesApi.enviar(lembrete.id),
        onSuccess: (envio) => {
            recarregar();
            if (envio.motivoSupressao) {
                notify.warning("Mensagem não enviada", `${envio.motivoSupressaoRotulo ?? envio.motivoSupressao}. Vale um telefonema.`);
            } else {
                notify.success("Mensagem na fila", `Sai às ${horaDeLembrete(envio.agendadaPara)}.`);
            }
        },
        onError: (e) => notify.warning("Não deu para enviar", errorMessage(e)),
    });

    const enviarLote = useMutation({
        mutationFn: (ids: string[]) => lembretesApi.enviarLote(ids),
        onSuccess: (resultado) => {
            recarregar();
            setSelecionados([]);
            const partes = [
                resultado.enviados > 0 ? `${resultado.enviados} na fila de envio` : null,
                resultado.suprimidos > 0 ? `${resultado.suprimidos} suprimido(s)` : null,
                resultado.falhas > 0 ? `${resultado.falhas} com erro` : null,
            ].filter(Boolean);
            const detalhe = partes.join(" · ") || "Nada a enviar.";
            if (resultado.suprimidos > 0 || resultado.falhas > 0) notify.warning("Lote enviado em parte", detalhe);
            else notify.success("Lote enviado", detalhe);
        },
        onError: (e) => notify.warning("Não deu para enviar o lote", errorMessage(e)),
    });

    const adiar = useMutation({
        mutationFn: ({ id, dias }: { id: string; dias: number }) => lembretesApi.adiar(id, dias),
        onSuccess: (atualizado) => {
            recarregar();
            setAdiando(null);
            notify.success("Lembrete adiado", `Volta à fila ${atualizado.vencimentoRotulo}.`);
        },
        onError: (e) => notify.warning("Não deu para adiar", errorMessage(e)),
    });

    const concluir = useMutation({
        mutationFn: (lembrete: LembreteItem) => lembretesApi.concluir(lembrete.id),
        onSuccess: () => {
            recarregar();
            notify.success("Lembrete concluído");
        },
        onError: (e) => notify.warning("Não deu para concluir", errorMessage(e)),
    });

    const cancelar = useMutation({
        mutationFn: (lembrete: LembreteItem) => lembretesApi.cancelar(lembrete.id),
        onSuccess: () => {
            recarregar();
            notify.success("Lembrete cancelado");
        },
        onError: (e) => notify.warning("Não deu para cancelar", errorMessage(e)),
    });

    function ocupado(id: string) {
        return (
            (enviar.isPending && enviar.variables?.id === id) ||
            (concluir.isPending && concluir.variables?.id === id) ||
            (cancelar.isPending && cancelar.variables?.id === id) ||
            (adiar.isPending && adiar.variables?.id === id) ||
            enviarLote.isPending
        );
    }

    function trocarAba(id: string) {
        const proximo = new URLSearchParams(params);
        if (id === "hoje") proximo.delete("data");
        else proximo.set("data", id);
        // Sair do histórico apaga o filtro de situação: "Hoje" + "Concluído" nunca tem nada.
        if (id !== "todos") proximo.delete("status");
        setParams(proximo, { replace: true });
    }

    function trocarTipo(id: string) {
        const proximo = new URLSearchParams(params);
        if (id === TODOS_OS_TIPOS) proximo.delete("tipo");
        else proximo.set("tipo", id);
        setParams(proximo, { replace: true });
    }

    function trocarSituacao(id: string) {
        const proximo = new URLSearchParams(params);
        if (id === TODAS_AS_SITUACOES) proximo.delete("status");
        else proximo.set("status", id);
        setParams(proximo, { replace: true });
    }

    function alternar(lembrete: LembreteItem, marcado: boolean) {
        setSelecionados((atual) =>
            marcado ? [...new Set([...atual, lembrete.id])].slice(0, MAX_LEMBRETES_POR_LOTE) : atual.filter((id) => id !== lembrete.id),
        );
    }

    const enviaveis = itens.filter((i) => i.podeEnviar);
    const todosMarcados = enviaveis.length > 0 && enviaveis.every((i) => selecionados.includes(i.id));

    function alternarTodos(marcado: boolean) {
        setSelecionados(marcado ? enviaveis.slice(0, MAX_LEMBRETES_POR_LOTE).map((i) => i.id) : []);
    }

    const abas = ABAS_DE_LEMBRETE.map((a) => ({
        id: a.id,
        label: a.label,
        count:
            a.id === "hoje"
                ? contadores?.naFila
                : a.id === "atrasados"
                  ? contadores?.atrasados
                  : undefined,
    }));

    // Chips por tipo: só os que existem na fila, mais "Todos". Chip de tipo vazio é ruído.
    const chipsDeTipo = [
        { id: TODOS_OS_TIPOS, label: "Todos", count: contadores?.naFila },
        ...REMINDER_TYPE_ORDER.filter((t) => (contadores?.porTipo?.[t] ?? 0) > 0 || t === tipo).map((t) => ({
            id: t,
            label: REMINDER_TYPE_CHIPS[t],
            count: contadores?.porTipo?.[t],
        })),
    ];

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
                <div className="flex flex-col gap-1">
                    <h1 className="text-display-xs font-semibold text-primary">Lembretes</h1>
                    <p className="text-md text-tertiary">Os contatos do dia: manutenção por vencer, garantia acabando, retorno pós-serviço.</p>
                </div>
                <Can permission="lembretes.editar">
                    <Button color="primary" size="md" iconLeading={Plus} className="min-h-11" onClick={() => setCriando(true)}>
                        Lembrete
                    </Button>
                </Can>
            </header>

            <FilterBar aria-label="Período da fila" options={abas} value={aba} onChange={trocarAba}>
                <Input
                    aria-label="Buscar no motivo do lembrete"
                    icon={SearchLg}
                    size="md"
                    type="search"
                    placeholder="Buscar no motivo"
                    value={busca}
                    onChange={setBusca}
                    className="w-full sm:w-72"
                />
            </FilterBar>

            {chipsDeTipo.length > 1 && (
                <FilterBar aria-label="Tipo de lembrete" options={chipsDeTipo} value={tipo ?? TODOS_OS_TIPOS} onChange={trocarTipo} />
            )}

            {aba === "todos" && (
                <FilterBar
                    aria-label="Situação do lembrete"
                    variant="tabs"
                    options={[
                        { id: TODAS_AS_SITUACOES, label: "Todas" },
                        ...SITUACOES_DO_HISTORICO.map((s) => ({
                            id: s.id,
                            label: s.label,
                            count: CONTADOR_DA_SITUACAO[s.id]?.(contadores),
                        })),
                    ]}
                    value={situacao ?? TODAS_AS_SITUACOES}
                    onChange={trocarSituacao}
                />
            )}

            {contadores && contadores.suprimidos > 0 && (
                <p className="rounded-xl bg-warning-primary p-3 text-sm text-warning-primary">
                    {contadores.suprimidos === 1 ? "1 lembrete ficou" : `${contadores.suprimidos} lembretes ficaram`} sem mensagem (cliente sem
                    autorização, opt-out ou limite semanal). Aparecem com aviso amarelo e rendem um telefonema.
                </p>
            )}

            {selecionados.length > 0 && (
                <div className="sticky top-14 z-20 flex flex-wrap items-center justify-between gap-3 rounded-xl bg-brand-primary p-3 lg:top-0">
                    <span className="text-sm font-medium text-brand-secondary">
                        {selecionados.length === 1 ? "1 lembrete selecionado" : `${selecionados.length} lembretes selecionados`}
                    </span>
                    <div className="flex items-center gap-2">
                        <Button size="sm" color="link-gray" className="min-h-11" onClick={() => setSelecionados([])}>
                            Limpar
                        </Button>
                        <Can permission="lembretes.editar">
                            <Button
                                size="sm"
                                color="primary"
                                iconLeading={Send01}
                                className="min-h-11"
                                isLoading={enviarLote.isPending}
                                showTextWhileLoading
                                onClick={() => enviarLote.mutate(selecionados)}
                            >
                                Enviar em lote
                            </Button>
                        </Can>
                    </div>
                </div>
            )}

            {lista.isError ? (
                <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
            ) : lista.isPending ? (
                <SkeletonList count={5} variant="row" />
            ) : itens.length === 0 ? (
                busca.trim() || tipo ? (
                    <NoResults
                        onClear={() => {
                            setBusca("");
                            trocarTipo(TODOS_OS_TIPOS);
                        }}
                        description="Nenhum lembrete com estes filtros."
                    />
                ) : (
                    <EmptyState
                        icon={Bell03}
                        title={TITULO_VAZIO[aba]}
                        description={DESCRICAO_VAZIA[aba]}
                        action={{ label: "Criar um lembrete", onClick: () => setCriando(true) }}
                        secondary={{ label: "Ver a agenda", href: "/agenda" }}
                    />
                )
            ) : (
                <TableCard.Root>
                    {/* Celular: cards. Desktop: tabela (TELAS §3.22). */}
                    <MobileList items={itens} getKey={(l) => l.id}>
                        {(lembrete) => (
                            <LembreteCard
                                lembrete={lembrete}
                                className="w-full ring-0"
                                selecionado={selecionados.includes(lembrete.id)}
                                onSelecionar={alternar}
                                ocupado={ocupado(lembrete.id)}
                                onEnviar={(l) => enviar.mutate(l)}
                                onAdiar={setAdiando}
                                onConcluir={(l) => concluir.mutate(l)}
                                onCancelar={(l) => cancelar.mutate(l)}
                            />
                        )}
                    </MobileList>

                    <div className="hidden md:block">
                        <Table aria-label="Lembretes">
                            <Table.Header>
                                {/* Cabeçalho da seleção: o Checkbox vai em `children` porque `label`
                                    do Table.Head é texto. `textValue` dá o nome acessível à coluna. */}
                                <Table.Head id="selecao" textValue="Seleção">
                                    <Checkbox
                                        // `slot={null}` É OBRIGATÓRIO aqui: Column e Cell do
                                        // react-aria publicam um CheckboxContext com o slot
                                        // "selection" (a seleção nativa da tabela), e um Checkbox
                                        // dentro deles sem slot declarado LANÇA "A slot prop is
                                        // required. Valid slot names are 'selection'" — a tela
                                        // inteira ficava em branco. A seleção daqui é do estado
                                        // desta página (envio em lote), não a da tabela, então o
                                        // certo é sair do contexto em vez de entrar no slot.
                                        slot={null}
                                        aria-label="Selecionar todos os lembretes enviáveis desta página"
                                        isSelected={todosMarcados}
                                        isIndeterminate={!todosMarcados && selecionados.length > 0}
                                        isDisabled={enviaveis.length === 0 || enviarLote.isPending}
                                        onChange={alternarTodos}
                                    />
                                </Table.Head>
                                <Table.Head id="motivo" label="Motivo" className="w-full" isRowHeader />
                                <Table.Head id="cliente" label="Cliente e veículo" />
                                <Table.Head id="tipo" label="Tipo" />
                                <Table.Head id="quando" label="Quando" />
                                <Table.Head id="mensagem" label="Mensagem" />
                                <Table.Head id="situacao" label="Situação" />
                                <Table.Head id="acoes" label="" />
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(lembrete: LembreteItem) => (
                                    <Table.Row id={lembrete.id}>
                                        <Table.Cell>
                                            {lembrete.podeEnviar && (
                                                <Checkbox
                                                    slot={null} // ver o comentário no cabeçalho
                                                    aria-label={`Selecionar lembrete de ${lembrete.cliente?.nome ?? "cliente"}`}
                                                    isSelected={selecionados.includes(lembrete.id)}
                                                    isDisabled={enviarLote.isPending}
                                                    onChange={(marcado) => alternar(lembrete, marcado)}
                                                />
                                            )}
                                        </Table.Cell>
                                        <Table.Cell>
                                            <span className="font-medium text-primary">{lembrete.motivo ?? lembrete.tipoRotulo}</span>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col gap-1">
                                                <span className="truncate text-secondary">{lembrete.cliente?.nome ?? "—"}</span>
                                                {lembrete.veiculo && (
                                                    <span className="flex items-center gap-2">
                                                        <PlateBadge
                                                            plate={lembrete.veiculo.placa}
                                                            format={lembrete.veiculo.formatoPlaca}
                                                            size="sm"
                                                        />
                                                        <span className="truncate text-xs text-tertiary">
                                                            {lembrete.veiculo.familia || lembrete.veiculo.modelo}
                                                        </span>
                                                    </span>
                                                )}
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <Badge type="color" color="gray" size="sm">
                                                {REMINDER_TYPE_CHIPS[lembrete.tipo] ?? lembrete.tipoRotulo}
                                            </Badge>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <span className={cx("text-sm", TOM_DO_VENCIMENTO[tomDoVencimentoDeLembrete(lembrete.diasAteVencer)])}>
                                                {lembrete.vencimentoRotulo}
                                            </span>
                                        </Table.Cell>
                                        <Table.Cell>
                                            {lembrete.motivoSupressao ? (
                                                <span className="text-xs font-medium text-warning-primary">
                                                    {lembrete.motivoSupressaoRotulo ?? lembrete.motivoSupressao}
                                                </span>
                                            ) : lembrete.agendadaPara ? (
                                                <span className="text-xs text-success-primary tabular-nums">
                                                    sai às {horaDeLembrete(lembrete.agendadaPara)}
                                                </span>
                                            ) : (
                                                <span className="text-xs text-quaternary">{lembrete.canalRotulo}</span>
                                            )}
                                        </Table.Cell>
                                        <Table.Cell>
                                            <Badge type="pill-color" color={REMINDER_STATUS_COLORS[lembrete.status]} size="sm">
                                                {lembrete.statusRotulo}
                                            </Badge>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex justify-end gap-1">
                                                {lembrete.osId && (
                                                    <Button
                                                        size="sm"
                                                        color="link-gray"
                                                        className="min-h-11"
                                                        onClick={() => navigate(`/os/${lembrete.osId}`)}
                                                    >
                                                        OS
                                                    </Button>
                                                )}
                                                <Can permission="lembretes.editar">
                                                    <>
                                                        {lembrete.podeEnviar && (
                                                            <Button
                                                                size="sm"
                                                                color="secondary"
                                                                iconLeading={Send01}
                                                                className="min-h-11"
                                                                isLoading={enviar.isPending && enviar.variables?.id === lembrete.id}
                                                                isDisabled={ocupado(lembrete.id)}
                                                                onClick={() => enviar.mutate(lembrete)}
                                                            >
                                                                Enviar
                                                            </Button>
                                                        )}
                                                        {(lembrete.status === "Pending" || lembrete.status === "Snoozed") && (
                                                            <>
                                                                <Button
                                                                    size="sm"
                                                                    color="tertiary"
                                                                    iconLeading={Calendar}
                                                                    className="min-h-11"
                                                                    isDisabled={ocupado(lembrete.id)}
                                                                    onClick={() => setAdiando(lembrete)}
                                                                >
                                                                    Adiar
                                                                </Button>
                                                                <Button
                                                                    size="sm"
                                                                    color="tertiary"
                                                                    iconLeading={CheckCircle}
                                                                    className="min-h-11"
                                                                    isLoading={concluir.isPending && concluir.variables?.id === lembrete.id}
                                                                    isDisabled={ocupado(lembrete.id)}
                                                                    onClick={() => concluir.mutate(lembrete)}
                                                                >
                                                                    Concluir
                                                                </Button>
                                                                <Button
                                                                    size="sm"
                                                                    color="link-destructive"
                                                                    iconLeading={XClose}
                                                                    className="min-h-11"
                                                                    isLoading={cancelar.isPending && cancelar.variables?.id === lembrete.id}
                                                                    isDisabled={ocupado(lembrete.id)}
                                                                    onClick={() => cancelar.mutate(lembrete)}
                                                                >
                                                                    Cancelar
                                                                </Button>
                                                            </>
                                                        )}
                                                    </>
                                                </Can>
                                            </div>
                                        </Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>

                    {totalPaginas > 1 && <PaginationCardDefault page={pagina} total={totalPaginas} onPageChange={setPagina} />}
                </TableCard.Root>
            )}

            {itens.length > 0 && (
                <p className="text-sm text-tertiary" aria-live="polite">
                    {total === 1 ? "1 lembrete" : `${total.toLocaleString("pt-BR")} lembretes`}
                    {lista.isFetching && " · atualizando…"}
                </p>
            )}

            <NovoLembreteSheet open={criando} onClose={() => setCriando(false)} />

            <BottomSheet
                open={!!adiando}
                onClose={() => setAdiando(null)}
                title="Adiar lembrete"
                description={adiando?.motivo ?? undefined}
                isDismissable={!adiar.isPending}
            >
                <div className="flex flex-col gap-2">
                    {DIAS_PARA_ADIAR.map((opcao) => (
                        <Button
                            key={opcao.id}
                            size="lg"
                            color="secondary"
                            className="min-h-11 justify-start"
                            isDisabled={adiar.isPending}
                            onClick={() => adiando && adiar.mutate({ id: adiando.id, dias: opcao.dias })}
                        >
                            {opcao.label}
                        </Button>
                    ))}
                </div>
            </BottomSheet>
        </div>
    );
}

const TITULO_VAZIO: Record<AbaDeLembrete, string> = {
    hoje: "Nenhum lembrete para hoje",
    atrasados: "Nada atrasado",
    semana: "Nada nos próximos 7 dias",
    todos: "Nenhum lembrete ainda",
};

const DESCRICAO_VAZIA: Record<AbaDeLembrete, string> = {
    hoje: "O sistema cria lembretes sozinho: manutenção por vencer, garantia acabando, retorno três dias depois da entrega e agendamento de amanhã.",
    atrasados: "Tudo que venceu já foi tratado. É o estado que se quer manter.",
    semana: "Nenhuma manutenção, garantia ou agendamento pede contato nesta semana.",
    todos: "Os lembretes aparecem conforme o histórico cresce — a primeira entrega já gera um retorno pós-serviço.",
};
