// /auditoria · Auditoria · Dono e Gerente (TELAS §3.30; API §21; AUD-01).
//
// Quem abre esta tela está procurando uma coisa específica ("quem mexeu no preço dessa OS?"), por isso
// a página inteira gira em volta do filtro: período em chips, autor/tipo/ação em Select, só destaques,
// busca livre. A tabela mostra a frase pronta ("Ana alterou Ordem de serviço") e o diff fica a um
// clique — expandindo a linha no desktop, no slideout no mobile.
//
// Nada aqui escreve: não há mutação, não há otimismo a desfazer. O que existe de ação é a exportação
// em CSV, que baixa exatamente o recorte na tela.
import { useEffect, useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { Download01, FileSearch02 } from "@untitledui/icons";
import { PaginationCardAdvanced } from "@/components/application/pagination/pagination";
import { Button } from "@/components/base/buttons/button";
import {
    AuditoriaFiltros,
    type AuditoriaFiltrosValor,
    FILTROS_AUDITORIA_PADRAO,
    filtrosAtivos,
    periodoParaDatas,
} from "@/components/features/auditoria/auditoria-filtros";
import { AuditoriaDetalheSlideout } from "@/components/features/auditoria/auditoria-detalhe-slideout";
import { AuditoriaTabela } from "@/components/features/auditoria/auditoria-tabela";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import { auditoriaApi } from "@/lib/api/auditoria";
import { useAuth } from "@/lib/auth";
import { notify } from "@/lib/notify";
import { keepWithin } from "@/lib/query";

const TAMANHO_PAGINA = 20;

export default function AuditoriaPage() {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const timezone = tenant?.timezone;

    const [filtros, setFiltros] = useState<AuditoriaFiltrosValor>(FILTROS_AUDITORIA_PADRAO);
    const [pagina, setPagina] = useState(1);
    const [expandidoId, setExpandidoId] = useState<string | null>(null);
    const [detalheId, setDetalheId] = useState<string | null>(null);
    const [slideoutAberto, setSlideoutAberto] = useState(false);
    const [exportando, setExportando] = useState(false);

    const periodo = useMemo(() => periodoParaDatas(filtros), [filtros]);
    const busca = filtros.busca.trim() || null;

    // Query da API: o que a listagem e o CSV compartilham.
    const parametros = useMemo(
        () => ({
            de: periodo.de,
            ate: periodo.ate,
            atorId: filtros.atorId,
            entidade: filtros.entidade,
            acao: filtros.acao,
            // `false` não vira filtro: "só destaques" desligado significa "tanto faz".
            destaque: filtros.destaque ? true : null,
            q: busca,
        }),
        [periodo.de, periodo.ate, filtros.atorId, filtros.entidade, filtros.acao, filtros.destaque, busca],
    );

    // Trocar filtro volta para a primeira página (senão a página 4 de um filtro novo vem vazia).
    useEffect(() => {
        setPagina(1);
        setExpandidoId(null);
    }, [parametros]);

    const lista = useQuery({
        queryKey: ["auditoria", tenantId, "lista", parametros, pagina],
        queryFn: () => auditoriaApi.listar({ ...parametros, page: pagina, pageSize: TAMANHO_PAGINA }),
        placeholderData: keepWithin(tenantId),
    });

    // As opções dependem só do período e da busca, então mudar de autor não recarrega a lista de autores.
    const opcoes = useQuery({
        queryKey: ["auditoria", tenantId, "opcoes", periodo.de, periodo.ate, busca],
        queryFn: () => auditoriaApi.opcoes({ de: periodo.de, ate: periodo.ate, q: busca }),
        staleTime: 60_000,
    });

    const itens = lista.data?.items ?? [];
    const total = lista.data?.total ?? 0;
    const totalPaginas = Math.max(1, Math.ceil(total / TAMANHO_PAGINA));
    const temFiltro = filtrosAtivos(filtros) > 0 || filtros.periodo !== "tudo";

    function abrirDetalhe(id: string) {
        setDetalheId(id);
        setSlideoutAberto(true);
    }

    async function exportar() {
        setExportando(true);
        try {
            const { blob, filename } = await auditoriaApi.csv(parametros);
            // O navegador não deixa salvar sem um clique em link; o objeto é revogado logo depois.
            const url = URL.createObjectURL(blob);
            const link = document.createElement("a");
            link.href = url;
            link.download = filename ?? "auditoria.csv";
            document.body.append(link);
            link.click();
            link.remove();
            URL.revokeObjectURL(url);
            notify.success("CSV gerado.", "Procure o arquivo na pasta de downloads.");
        } catch (erro) {
            notify.warning("Não deu para exportar.", errorMessage(erro));
        } finally {
            setExportando(false);
        }
    }

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-4 sm:flex-row sm:items-start sm:justify-between">
                <div className="flex flex-col gap-1">
                    <h1 className="text-display-xs font-semibold text-primary">Auditoria</h1>
                    <p className="text-md text-tertiary">Quem fez o quê na oficina, com o antes e o depois de cada alteração.</p>
                </div>
                <Button
                    color="secondary"
                    size="md"
                    iconLeading={Download01}
                    onClick={exportar}
                    isLoading={exportando}
                    showTextWhileLoading
                    isDisabled={total === 0}
                    className="min-h-11 shrink-0"
                >
                    Exportar CSV
                </Button>
            </header>

            <AuditoriaFiltros valor={filtros} onChange={setFiltros} opcoes={opcoes.data} isLoading={opcoes.isPending} />

            {lista.isPending && <SkeletonList count={6} variant="row" />}

            {lista.isError && <ErrorState error={lista.error} onRetry={() => lista.refetch()} />}

            {lista.isSuccess && itens.length === 0 && temFiltro && (
                <NoResults
                    description="Nenhum registro no período com estes filtros."
                    onClear={() => setFiltros({ ...FILTROS_AUDITORIA_PADRAO, periodo: "tudo" })}
                />
            )}

            {lista.isSuccess && itens.length === 0 && !temFiltro && (
                <EmptyState
                    icon={FileSearch02}
                    title="Nada registrado ainda"
                    description="A auditoria registra sozinha cada criação, alteração e exclusão feita no sistema. Volte depois das primeiras movimentações."
                />
            )}

            {itens.length > 0 && (
                <div className="flex flex-col gap-4">
                    <p className="text-sm text-tertiary" aria-live="polite">
                        {total === 1 ? "1 registro" : `${total.toLocaleString("pt-BR")} registros`}
                        {lista.isFetching && " · atualizando…"}
                    </p>

                    <AuditoriaTabela
                        itens={itens}
                        timezone={timezone}
                        expandidoId={expandidoId}
                        onExpandir={setExpandidoId}
                        onAbrir={abrirDetalhe}
                    />

                    {totalPaginas > 1 && <PaginationCardAdvanced page={pagina} total={totalPaginas} onPageChange={setPagina} />}
                </div>
            )}

            <AuditoriaDetalheSlideout registroId={detalheId} isOpen={slideoutAberto} onClose={() => setSlideoutAberto(false)} />
        </div>
    );
}
