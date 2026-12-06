// Aba Kits de /catalogo (TELAS §3.18; CAT-03): conjuntos prontos ("Troca de óleo completa",
// "Revisão 10 mil") com os itens que o orçamento vai inserir de uma vez.
import { useMemo, useState } from "react";
import { ChevronDown, Edit01 } from "@untitledui/icons";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { MobileList } from "@/components/application/table/mobile-list";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { KitSheet } from "@/components/features/catalogo/kit-sheet";
import { ListaShell } from "@/components/features/catalogo/lista-shell";
import { errorMessage } from "@/lib/api";
import { type CatalogoOpcoes, type Kit, catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";
import { CATALOG_KIND_COLORS, CATALOG_KIND_LABELS, tempoLabel } from "@/lib/labels/catalogo";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";
import { formatMoney } from "@/utils/money";

const PAGE_SIZE = 20;

export function KitsTab({ opcoes }: { opcoes: CatalogoOpcoes | undefined }) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [busca, setBusca] = useState("");
    const [situacao, setSituacao] = useState("ativos");
    const [page, setPage] = useState(1);
    const [editando, setEditando] = useState<Kit | null>(null);
    const [abrirSheet, setAbrirSheet] = useState(false);
    const [aberto, setAberto] = useState<string | null>(null);

    const podeEditar = opcoes?.podeEditarServicos ?? false;

    const params = useMemo(
        () => ({
            q: busca.trim() || undefined,
            ativo: situacao === "todos" ? undefined : situacao === "ativos",
            page,
            pageSize: PAGE_SIZE,
        }),
        [busca, situacao, page],
    );

    const { data, isLoading, isError, refetch } = useQuery({
        queryKey: catalogoKeys.kits(tenant?.id, params),
        queryFn: () => catalogoApi.kits.listar(params),
        enabled: !!tenant?.id,
    });

    const alternarAtivo = useMutation({
        mutationFn: ({ id, ativo }: { id: string; ativo: boolean }) => catalogoApi.kits.ativo(id, ativo),
        onSuccess: (kit) => {
            queryClient.invalidateQueries({ queryKey: catalogoKeys.todos(tenant?.id) });
            notify.success(kit.ativo ? "Kit ativado" : "Kit desativado", kit.nome);
        },
        onError: (erro) => notify.warning("Não deu para mudar a situação", errorMessage(erro)),
    });

    const kits = data?.items ?? [];
    const temFiltro = busca.trim() !== "" || situacao !== "ativos";
    const totalPaginas = Math.max(1, Math.ceil((data?.total ?? 0) / PAGE_SIZE));

    const abrirNovo = podeEditar
        ? () => {
              setEditando(null);
              setAbrirSheet(true);
          }
        : undefined;

    const abrirEdicao = (kit: Kit) => {
        if (!podeEditar) return;
        setEditando(kit);
        setAbrirSheet(true);
    };

    return (
        <>
            <ListaShell
                buscaLabel="Buscar kit"
                buscaPlaceholder="Nome ou código do kit"
                busca={busca}
                onBusca={(v) => {
                    setBusca(v);
                    setPage(1);
                }}
                filtros={
                    <Select
                        label="Situação"
                        hideLabel
                        size="sm"
                        className="w-36"
                        value={situacao}
                        onChange={(v) => {
                            setSituacao(v);
                            setPage(1);
                        }}
                        options={[
                            { id: "ativos", label: "Ativos" },
                            { id: "inativos", label: "Inativos" },
                            { id: "todos", label: "Todos" },
                        ]}
                    />
                }
                criarLabel="Novo kit"
                onCriar={abrirNovo}
                isLoading={isLoading}
                isError={isError}
                onTentarDeNovo={refetch}
                vazio={kits.length === 0 && !temFiltro}
                vazioTitulo="Nenhum kit no catálogo"
                vazioDescricao='Kits juntam serviços e peças que sempre andam juntos, como "Troca de óleo completa".'
                semResultado={kits.length === 0 && temFiltro}
                onLimparFiltros={() => {
                    setBusca("");
                    setSituacao("ativos");
                    setPage(1);
                }}
                page={page}
                totalPaginas={totalPaginas}
                onPage={setPage}
            >
                {/* Kits são poucos e têm itens dentro: cartão expansível em vez de tabela. */}
                <ul className="hidden flex-col gap-3 md:flex">
                    {kits.map((kit) => {
                        const expandido = aberto === kit.id;
                        return (
                            <li key={kit.id} className="overflow-hidden rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset">
                                <div className="flex flex-wrap items-center gap-3 p-4">
                                    <button
                                        type="button"
                                        aria-expanded={expandido}
                                        onClick={() => setAberto(expandido ? null : kit.id)}
                                        className="flex min-h-11 min-w-0 flex-1 items-center gap-2 text-left outline-focus-ring focus-visible:outline-2"
                                    >
                                        <ChevronDown className={cx("size-4 shrink-0 text-fg-quaternary transition", expandido && "rotate-180")} />
                                        <span className="min-w-0">
                                            <span className="flex items-center gap-2">
                                                <span className="truncate font-medium text-primary">{kit.nome}</span>
                                                {!kit.ativo && (
                                                    <Badge size="sm" color="gray" type="pill-color">
                                                        Inativo
                                                    </Badge>
                                                )}
                                            </span>
                                            <span className="text-xs text-tertiary">
                                                <span className="font-mono">{kit.codigo}</span> · {kit.itens.length}{" "}
                                                {kit.itens.length === 1 ? "item" : "itens"}
                                                {kit.minutosTotais > 0 && ` · ${tempoLabel(kit.minutosTotais)}`}
                                            </span>
                                        </span>
                                    </button>
                                    <span className="shrink-0 font-semibold text-primary tabular-nums">{formatMoney(kit.total)}</span>
                                    {podeEditar && (
                                        <div className="flex shrink-0 gap-1">
                                            <Button color="tertiary" size="sm" iconLeading={Edit01} onClick={() => abrirEdicao(kit)} className="min-h-11">
                                                Editar
                                            </Button>
                                            <Button
                                                color="link-gray"
                                                size="sm"
                                                onClick={() => alternarAtivo.mutate({ id: kit.id, ativo: !kit.ativo })}
                                                className="min-h-11"
                                            >
                                                {kit.ativo ? "Desativar" : "Ativar"}
                                            </Button>
                                        </div>
                                    )}
                                </div>

                                {expandido && (
                                    <ul className="divide-y divide-secondary border-t border-secondary">
                                        {kit.itens.map((item, i) => (
                                            <li key={item.kitItemId ?? `${item.codigo}-${i}`} className="flex items-center gap-3 px-4 py-2.5">
                                                <Badge size="sm" color={CATALOG_KIND_COLORS[item.tipo]} type="pill-color">
                                                    {CATALOG_KIND_LABELS[item.tipo]}
                                                </Badge>
                                                <span className="min-w-0 flex-1 truncate text-sm text-primary">{item.nome}</span>
                                                <span className="shrink-0 text-sm text-tertiary tabular-nums">
                                                    {item.quantidade}
                                                    {item.unidade ? ` ${item.unidade}` : "×"} · {formatMoney(item.precoUnitario)}
                                                </span>
                                                <span className="w-24 shrink-0 text-right text-sm font-medium text-primary tabular-nums">
                                                    {formatMoney(item.total)}
                                                </span>
                                            </li>
                                        ))}
                                    </ul>
                                )}
                            </li>
                        );
                    })}
                </ul>

                <div className="overflow-hidden rounded-xl bg-primary shadow-xs ring-1 ring-secondary ring-inset md:hidden">
                    <MobileList items={kits} getKey={(kit) => kit.id} onOpen={podeEditar ? abrirEdicao : undefined} getLabel={(kit) => `Editar ${kit.nome}`}>
                        {(kit) => (
                            <>
                                <div className="min-w-0">
                                    <p className="truncate font-medium text-primary">{kit.nome}</p>
                                    <p className="text-xs text-tertiary">
                                        <span className="font-mono">{kit.codigo}</span> · {kit.itens.length} {kit.itens.length === 1 ? "item" : "itens"}
                                    </p>
                                </div>
                                <div className="shrink-0 text-right">
                                    <p className="font-semibold text-primary tabular-nums">{formatMoney(kit.total)}</p>
                                    {!kit.ativo && <span className="text-xs text-tertiary">Inativo</span>}
                                </div>
                            </>
                        )}
                    </MobileList>
                </div>
            </ListaShell>

            <KitSheet open={abrirSheet} onClose={() => setAbrirSheet(false)} kit={editando} />
        </>
    );
}
