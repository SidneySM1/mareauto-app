// /garantias · Garantias · Dono, Gerente, Recepção, Comercial, Mecânico (TELAS §3.21; API §12; GAR-01).
//
// A tela existe para uma pergunta de balcão: "isso ainda está na garantia?". Por isso a busca por
// PLACA fica no topo junto das abas, e a linha mostra, nesta ordem, o item garantido, até quando vale
// e de qual OS veio. A aba Expirando (15 dias) é a única que serve a outro propósito — é a lista de
// quem vale ligar antes de vencer, a mesma janela do lembrete `warranty.expiring`.
//
// A ação "Abrir retorno em garantia" chama `POST /api/os/{id}/garantia/abrir` (módulo `os`) e navega
// para o wizard de Nova entrada já com os itens cobertos; o registro do acionamento (e o
// `warranty.claimed`) acontece no backend quando a OS de retorno nasce.
import { useEffect, useMemo, useState } from "react";
import { useNavigate, useSearchParams } from "react-router";
import { useMutation, useQuery } from "@tanstack/react-query";
import { SearchLg, ShieldTick } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Input } from "@/components/base/input/input";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { GarantiaCard } from "@/components/features/garantia/garantia-card";
import { VoidModal } from "@/components/features/garantia/void-modal";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { PlateBadge } from "@/components/shared/plate-badge";
import { RowActions } from "@/components/shared/row-actions";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import type { GarantiaItem, GarantiasFiltro } from "@/lib/api/garantia";
import { garantiaApi, garantiaKeys } from "@/lib/api/garantia";
import { osApi } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import {
    ABAS_DE_GARANTIA,
    type AbaDeGarantia,
    DIAS_DE_AVISO_DE_GARANTIA,
    STATUS_DA_ABA,
    tomDoVencimento,
    WARRANTY_STATUS_COLORS,
} from "@/lib/labels/garantia";
import { notify } from "@/lib/notify";
import { keepWithin } from "@/lib/query";
import { cx } from "@/utils/cx";

const TAMANHO_PAGINA = 20;

const TOM_DO_VENCIMENTO = {
    default: "text-tertiary",
    warning: "font-medium text-warning-primary",
    muted: "text-quaternary",
} as const;

export default function GarantiasPage() {
    const { tenant, can } = useAuth();
    const navigate = useNavigate();
    const [params, setParams] = useSearchParams();

    const abaDaUrl = params.get("aba");
    const aba: AbaDeGarantia = ABAS_DE_GARANTIA.some((a) => a.id === abaDaUrl) ? (abaDaUrl as AbaDeGarantia) : "vigentes";

    const [busca, setBusca] = useState(params.get("placa") ?? "");
    const [pagina, setPagina] = useState(1);
    const [emAnulacao, setEmAnulacao] = useState<GarantiaItem | null>(null);

    const filtro = useMemo<GarantiasFiltro>(
        () => ({
            status: STATUS_DA_ABA[aba],
            placa: busca.trim() || null,
            expirandoEmDias: aba === "expirando" ? DIAS_DE_AVISO_DE_GARANTIA : null,
        }),
        [aba, busca],
    );

    // Trocar aba ou busca volta para a primeira página (senão a página 3 de um filtro novo vem vazia).
    useEffect(() => setPagina(1), [filtro]);

    const lista = useQuery({
        queryKey: garantiaKeys.lista(tenant?.id, { ...filtro, page: pagina, pageSize: TAMANHO_PAGINA }),
        queryFn: () => garantiaApi.listar({ ...filtro, page: pagina, pageSize: TAMANHO_PAGINA }),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const abrirRetorno = useMutation({
        mutationFn: (garantia: GarantiaItem) => osApi.abrirGarantia(garantia.osId, [garantia.id]),
        onSuccess: (resposta) => navigate(resposta.wizardUrl),
        onError: (e) => notify.warning("Não deu para abrir o retorno", errorMessage(e)),
    });

    const itens = lista.data?.items ?? [];
    const contadores = lista.data?.contadores;
    const total = lista.data?.total ?? 0;
    const totalPaginas = Math.max(1, Math.ceil(total / TAMANHO_PAGINA));

    function trocarAba(id: string) {
        const proximo = new URLSearchParams(params);
        if (id === "vigentes") proximo.delete("aba");
        else proximo.set("aba", id);
        setParams(proximo, { replace: true });
    }

    // As ids das abas são iguais aos campos de `contadores` (vigentes, expirando, acionadas…).
    const opcoesDasAbas = ABAS_DE_GARANTIA.map((a) => ({ id: a.id, label: a.label, count: contadores?.[a.id] }));

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <h1 className="text-display-xs font-semibold text-primary">Garantias</h1>
                <p className="text-md text-tertiary">O que a oficina garantiu em cada serviço entregue — e até quando.</p>
            </header>

            <FilterBar aria-label="Situação da garantia" options={opcoesDasAbas} value={aba} onChange={trocarAba}>
                <Input
                    aria-label="Buscar por placa ou item"
                    icon={SearchLg}
                    size="md"
                    type="search"
                    placeholder="Placa ou item garantido"
                    value={busca}
                    onChange={setBusca}
                    className="w-full sm:w-72"
                />
            </FilterBar>

            {aba === "expirando" && (
                <p className="rounded-xl bg-warning-primary p-3 text-sm text-warning-primary">
                    Vencem nos próximos {DIAS_DE_AVISO_DE_GARANTIA} dias. O cliente recebe o aviso por WhatsApp uma vez por garantia; aqui dá para
                    adiantar o telefonema e oferecer uma checagem.
                </p>
            )}

            {lista.isError ? (
                <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
            ) : lista.isPending ? (
                <SkeletonList count={5} variant="row" />
            ) : itens.length === 0 ? (
                busca.trim() ? (
                    <NoResults onClear={() => setBusca("")} description="Nenhuma garantia com esta placa ou item." />
                ) : (
                    <EmptyState
                        icon={ShieldTick}
                        title={TITULO_VAZIO[aba]}
                        description={DESCRICAO_VAZIA[aba]}
                        action={aba === "vigentes" ? { label: "Ver as ordens de serviço", href: "/os" } : undefined}
                    />
                )
            ) : (
                <TableCard.Root>
                    {/* Celular: cards. Desktop: tabela (TELAS §3.21). */}
                    <MobileList items={itens} getKey={(g) => g.id}>
                        {(garantia) => (
                            <GarantiaCard
                                garantia={garantia}
                                className="w-full ring-0"
                                onAcionar={(g) => abrirRetorno.mutate(g)}
                                onAnular={setEmAnulacao}
                                onAbrirOs={(g) => navigate(`/os/${g.osId}`)}
                            />
                        )}
                    </MobileList>

                    <div className="hidden md:block">
                        <Table aria-label="Garantias">
                            <Table.Header>
                                <Table.Head id="veiculo" label="Veículo" isRowHeader />
                                <Table.Head id="item" label="Item garantido" className="w-full" />
                                <Table.Head id="os" label="OS" />
                                <Table.Head id="validade" label="Validade" />
                                <Table.Head id="mecanico" label="Mecânico" />
                                <Table.Head id="situacao" label="Situação" />
                                <Table.Head id="acoes" label="" />
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(garantia: GarantiaItem) => (
                                    <Table.Row id={garantia.id}>
                                        <Table.Cell>
                                            <div className="flex flex-col gap-1">
                                                <PlateBadge plate={garantia.veiculo?.placa} format={garantia.veiculo?.formatoPlaca} size="sm" />
                                                <span className="truncate text-xs text-tertiary">
                                                    {garantia.veiculo
                                                        ? `${garantia.veiculo.marca} ${garantia.veiculo.familia || garantia.veiculo.modelo}`
                                                        : "—"}
                                                </span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="font-medium text-primary">{garantia.descricao}</span>
                                                <span className="text-xs text-quaternary">{garantia.cliente?.nome ?? "—"}</span>
                                            </div>
                                        </Table.Cell>
                                        {/* Só o número: abrir a OS virou item do menu de ações, no fim
                                            da linha. Um botão no meio da tabela competia com a ação
                                            principal e deixava a linha com dois pontos de clique
                                            concorrentes. */}
                                        <Table.Cell className="text-tertiary tabular-nums">
                                            {garantia.osNumero > 0 ? `#${garantia.osNumero}` : "—"}
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="text-secondary tabular-nums">{garantia.validadeRotulo}</span>
                                                <span className={cx("text-xs", TOM_DO_VENCIMENTO[tomDoVencimento(garantia.diasParaVencer)])}>
                                                    {garantia.vencimentoRotulo}
                                                </span>
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell className="text-tertiary">{garantia.mecanico?.nome ?? "—"}</Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col items-start gap-1">
                                                <Badge type="pill-color" color={WARRANTY_STATUS_COLORS[garantia.status]} size="sm">
                                                    {garantia.statusRotulo}
                                                </Badge>
                                                {garantia.retornoEmAberto && (
                                                    <Badge type="color" color="warning" size="sm">
                                                        Retorno aberto
                                                    </Badge>
                                                )}
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            {/* Antes esta linha tinha TRÊS estilos de botão ao mesmo
                                                tempo: a OS como link cinza numa célula, "Abrir
                                                retorno" como secundário e "Anular" como link
                                                vermelho. O padrão agora é um só, e a ação que tira
                                                o direito do cliente vai para o menu — destrutiva
                                                não fica a um toque errado da que só abre. */}
                                            <RowActions
                                                menuLabel={`Mais ações da garantia de ${garantia.descricao}`}
                                                acoes={[
                                                    ...(garantia.podeAcionar && can("garantia.acionar")
                                                        ? [
                                                              {
                                                                  chave: "retorno",
                                                                  rotulo: "Abrir retorno",
                                                                  isLoading: abrirRetorno.isPending && abrirRetorno.variables?.id === garantia.id,
                                                                  onAction: () => abrirRetorno.mutate(garantia),
                                                              },
                                                          ]
                                                        : []),
                                                    // No menu, e não na linha: o número da OS já está
                                                    // na coluna ao lado, e repetir "Abrir OS #11" em
                                                    // toda linha enchia a tabela de um botão que
                                                    // competia com a ação que importa.
                                                    ...(garantia.osNumero > 0
                                                        ? [
                                                              {
                                                                  chave: "os",
                                                                  rotulo: `Abrir OS #${garantia.osNumero}`,
                                                                  soNoMenu: true,
                                                                  onAction: () => navigate(`/os/${garantia.osId}`),
                                                              },
                                                          ]
                                                        : []),
                                                    ...(garantia.status === "Active" && can("garantia.editar")
                                                        ? [{ chave: "anular", rotulo: "Anular garantia", destrutiva: true, onAction: () => setEmAnulacao(garantia) }]
                                                        : []),
                                                ]}
                                            />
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
                    {total === 1 ? "1 garantia" : `${total.toLocaleString("pt-BR")} garantias`}
                    {lista.isFetching && " · atualizando…"}
                </p>
            )}

            <VoidModal garantia={emAnulacao} isOpen={!!emAnulacao} onClose={() => setEmAnulacao(null)} />
        </div>
    );
}

const TITULO_VAZIO: Record<AbaDeGarantia, string> = {
    vigentes: "Nenhuma garantia vigente",
    expirando: "Nenhuma garantia vencendo agora",
    acionadas: "Nenhum retorno em garantia",
    expiradas: "Nenhuma garantia vencida",
    anuladas: "Nenhuma garantia anulada",
};

const DESCRICAO_VAZIA: Record<AbaDeGarantia, string> = {
    vigentes: "A garantia nasce na entrega: cada serviço e cada peça executados ganham prazo e km próprios.",
    expirando: `Nada vence nos próximos ${DIAS_DE_AVISO_DE_GARANTIA} dias. Quando vencer, o cliente recebe um aviso e aparece aqui.`,
    acionadas: "Quando um cliente volta com o mesmo problema, o retorno é aberto sem custo e a garantia original fica marcada aqui.",
    expiradas: "Garantia vence por prazo ou por km, o que vier primeiro. As vencidas ficam no histórico do veículo.",
    anuladas: "Anular tira o direito do cliente e exige motivo. Nada foi anulado até agora.",
};
