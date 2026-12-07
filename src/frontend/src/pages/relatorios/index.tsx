// `/relatorios` · Relatórios · Dono, Gerente, Financeiro (financeiro) e Comercial (Radar)
// — TELAS §3.24; API §20; REL-02.
//
// Duas decisões estruturais:
//
//   1. UM `useQuery` POR CARTÃO. Nove cartões numa chamada só significaria que o relatório de
//      estoque derruba o de faturamento. Cada cartão carrega, falha e tenta de novo sozinho, com os
//      estados de TELAS §0 dentro da própria moldura.
//
//   2. QUAIS CARTÕES APARECEM VEM DO SERVIDOR (`GET /api/relatorios/disponiveis`). A matriz de
//      REQUISITOS §3 dá `relatorios.gerencial` ao Comercial só para o Radar e ao Financeiro só para
//      dinheiro; reimplementar esse recorte aqui daria uma tela com nove cartões e oito 403.
//
// Os gráficos ficam só nesta tela (e nos componentes de `features/relatorios`): o Início não
// importa recharts, para a primeira tela do sistema não carregar uma biblioteca de gráfico.
import { useMemo, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { useSearchParams } from "react-router";
import { CartaoDeRelatorio, FaixaDeIndicadores, IndicadorDeRelatorio } from "@/components/features/relatorios/cartao-de-relatorio";
import { BarrasHorizontais, FaturamentoChart, TabelaDeRelatorio } from "@/components/features/relatorios/graficos";
import { PeriodoFiltro } from "@/components/features/relatorios/periodo-filtro";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import type { AgrupamentoDeRelatorio, FiltroDeRelatorio } from "@/lib/api/relatorios";
import { relatoriosApi, relatoriosKeys } from "@/lib/api/relatorios";
import { useAuth } from "@/lib/auth";
import {
    CARTOES_DE_RELATORIO,
    PERIODO_PADRAO,
    type PeriodoDeRelatorio,
    agrupamentoSugerido,
    horasDeRelatorio,
    npsDeRelatorio,
    numeroDeRelatorio,
    percentualDeRelatorio,
    periodoDeRelatorioParaDatas,
} from "@/lib/labels/relatorios";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

/** Cor de cada status no gráfico de OS, pela identidade (nunca pelo ranking). */
const COR_POR_STATUS: Record<string, string> = {
    Contact: "var(--color-utility-pink-400)",
    Scheduled: "var(--color-utility-blue-400)",
    CheckedIn: "var(--color-utility-blue-400)",
    Diagnosing: "var(--color-utility-indigo-400)",
    QuoteSent: "var(--color-utility-orange-400)",
    Approved: "var(--color-utility-indigo-400)",
    InProgress: "var(--color-utility-blue-400)",
    WaitingParts: "var(--color-utility-orange-400)",
    Ready: "var(--color-utility-blue-400)",
    Delivered: "var(--color-utility-pink-400)",
    Cancelled: "var(--color-utility-pink-400)",
};

export default function RelatoriosPage() {
    const { tenant } = useAuth();
    const [params, setParams] = useSearchParams();

    const periodoDaUrl = params.get("periodo");
    const periodo: PeriodoDeRelatorio =
        periodoDaUrl === "7" || periodoDaUrl === "30" || periodoDaUrl === "90" || periodoDaUrl === "365"
            ? periodoDaUrl
            : PERIODO_PADRAO;

    const [agrupar, setAgrupar] = useState<AgrupamentoDeRelatorio>(() => agrupamentoSugerido(periodo));
    const [exportando, setExportando] = useState<string | null>(null);

    const filtro = useMemo<FiltroDeRelatorio>(() => {
        const { de, ate } = periodoDeRelatorioParaDatas(periodo);
        return { de, ate, agrupar };
    }, [periodo, agrupar]);

    const disponiveis = useQuery({
        queryKey: relatoriosKeys.disponiveis(tenant?.id),
        queryFn: () => relatoriosApi.disponiveis(),
        staleTime: 5 * 60_000,
    });

    const permitidos = useMemo(
        () => new Set((disponiveis.data?.relatorios ?? []).map((r) => r.chave)),
        [disponiveis.data],
    );

    const cartoes = useMemo(
        () => CARTOES_DE_RELATORIO.filter((c) => permitidos.has(c.chave)),
        [permitidos],
    );

    const trocarPeriodo = (novo: PeriodoDeRelatorio) => {
        const proximo = new URLSearchParams(params);
        proximo.set("periodo", novo);
        setParams(proximo, { replace: true });
        setAgrupar(agrupamentoSugerido(novo));
    };

    /** Baixa o CSV do cartão com os MESMOS filtros da tela (API §20). */
    const exportar = async (chave: string) => {
        setExportando(chave);
        try {
            const { blob, filename } = await relatoriosApi.csv(chave, filtro);
            const url = URL.createObjectURL(blob);
            const link = document.createElement("a");
            link.href = url;
            link.download = filename ?? `relatorio-${chave}.csv`;
            link.click();
            URL.revokeObjectURL(url);
            notify.success("CSV baixado", filename ?? undefined);
        } catch {
            notify.warning("Não deu para exportar", "Tente de novo em instantes.");
        } finally {
            setExportando(null);
        }
    };

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header>
                <h1 className="text-display-xs font-semibold text-primary">Relatórios</h1>
                <p className="text-md text-tertiary">O que a oficina fez no período, com exportação para CSV.</p>
            </header>

            <PeriodoFiltro periodo={periodo} onPeriodo={trocarPeriodo} agrupar={agrupar} onAgrupar={setAgrupar} />

            {disponiveis.isError && (
                <ErrorState error={disponiveis.error} onRetry={() => disponiveis.refetch()} />
            )}

            {disponiveis.isPending && (
                <div className="grid gap-4 lg:grid-cols-2">
                    <SkeletonCard lines={4} />
                    <SkeletonCard lines={4} />
                </div>
            )}

            {disponiveis.data && cartoes.length === 0 && (
                <EmptyState
                    title="Nenhum relatório no seu acesso"
                    description="Fale com o dono ou o gerente se precisar de outro relatório."
                />
            )}

            <div className="grid gap-4 lg:grid-cols-2">
                {cartoes.map((cartao) => (
                    // `key` é a chave do relatório (identidade), nunca o índice.
                    <Cartao
                        key={cartao.chave}
                        cartao={cartao}
                        filtro={filtro}
                        tenantId={tenant?.id}
                        onExportar={() => exportar(cartao.chave)}
                        exportando={exportando === cartao.chave}
                        // Faturamento e OS ocupam a largura inteira: os gráficos deles têm eixo de tempo.
                        largo={cartao.chave === "faturamento" || cartao.chave === "mecanicos"}
                    />
                ))}
            </div>
        </div>
    );
}

interface CartaoProps {
    cartao: (typeof CARTOES_DE_RELATORIO)[number];
    filtro: FiltroDeRelatorio;
    tenantId: string | null | undefined;
    onExportar: () => void;
    exportando: boolean;
    largo?: boolean;
}

/** Cada cartão busca o SEU dado: um que falha não derruba os outros oito. */
function Cartao({ cartao, filtro, tenantId, onExportar, exportando, largo }: CartaoProps) {
    const comum = {
        titulo: cartao.nome,
        descricao: cartao.descricao,
        icone: cartao.icone,
        onExportar,
        exportando,
        className: largo ? "lg:col-span-2" : undefined,
    };

    switch (cartao.chave) {
        case "faturamento":
            return <CartaoFaturamento {...comum} filtro={filtro} tenantId={tenantId} />;
        case "os":
            return <CartaoOs {...comum} filtro={filtro} tenantId={tenantId} />;
        case "mecanicos":
            return <CartaoMecanicos {...comum} filtro={filtro} tenantId={tenantId} />;
        case "clientes":
            return <CartaoClientes {...comum} filtro={filtro} tenantId={tenantId} />;
        case "catalogo":
            return <CartaoCatalogo {...comum} filtro={filtro} tenantId={tenantId} />;
        case "radar":
            return <CartaoRadar {...comum} filtro={filtro} tenantId={tenantId} />;
        case "financeiro":
            return <CartaoFinanceiro {...comum} filtro={filtro} tenantId={tenantId} />;
        case "estoque":
            return <CartaoEstoque {...comum} filtro={filtro} tenantId={tenantId} />;
        default:
            return <CartaoResumos {...comum} tenantId={tenantId} />;
    }
}

type CascaProps = {
    titulo: string;
    descricao?: string;
    icone?: (typeof CARTOES_DE_RELATORIO)[number]["icone"];
    onExportar: () => void;
    exportando: boolean;
    className?: string;
};

type DadosProps = CascaProps & { filtro: FiltroDeRelatorio; tenantId: string | null | undefined };

function CartaoFaturamento({ filtro, tenantId, ...casca }: DadosProps) {
    const q = useQuery({
        queryKey: relatoriosKeys.cartao(tenantId, "faturamento", filtro),
        queryFn: () => relatoriosApi.faturamento(filtro),
    });
    const r = q.data;

    return (
        <CartaoDeRelatorio
            {...casca}
            isLoading={q.isPending}
            error={q.error}
            onRetry={() => q.refetch()}
            vazio={!!r && r.totais.osEntregues === 0}
            vazioDescricao="Nenhuma OS entregue no período."
            indicadores={
                r && (
                    <FaixaDeIndicadores>
                        <IndicadorDeRelatorio rotulo="Total" valor={formatMoney(r.totais.total)} />
                        <IndicadorDeRelatorio rotulo="Ticket médio" valor={formatMoney(r.ticketMedio)} />
                        <IndicadorDeRelatorio rotulo="OS entregues" valor={numeroDeRelatorio(r.totais.osEntregues)} />
                        <IndicadorDeRelatorio rotulo="Descontos" valor={formatMoney(r.totais.descontos)} tom="warning" />
                    </FaixaDeIndicadores>
                )
            }
        >
            {r && <FaturamentoChart baldes={r.baldes} />}
        </CartaoDeRelatorio>
    );
}

function CartaoOs({ filtro, tenantId, ...casca }: DadosProps) {
    const q = useQuery({
        queryKey: relatoriosKeys.cartao(tenantId, "os", filtro),
        queryFn: () => relatoriosApi.os(filtro),
    });
    const r = q.data;

    return (
        <CartaoDeRelatorio
            {...casca}
            isLoading={q.isPending}
            error={q.error}
            onRetry={() => q.refetch()}
            vazio={!!r && r.criadas === 0 && r.entregues === 0}
            indicadores={
                r && (
                    <FaixaDeIndicadores>
                        <IndicadorDeRelatorio rotulo="Criadas" valor={numeroDeRelatorio(r.criadas)} />
                        <IndicadorDeRelatorio rotulo="Entregues" valor={numeroDeRelatorio(r.entregues)} />
                        <IndicadorDeRelatorio rotulo="Aprovação" valor={percentualDeRelatorio(r.aprovacao.taxaPorOrcamento)} />
                        <IndicadorDeRelatorio rotulo="Porta a porta" valor={horasDeRelatorio(r.horasDePortaAPorta)} />
                    </FaixaDeIndicadores>
                )
            }
        >
            {r && (
                <div className="flex flex-col gap-5">
                    <section>
                        <h3 className="mb-1 text-xs font-medium text-tertiary">OS por status</h3>
                        <BarrasHorizontais
                            dados={r.porStatus.map((s) => ({ chave: s.status, rotulo: s.rotulo, valor: s.quantidade }))}
                            cores={COR_POR_STATUS}
                            larguraDoRotulo={132}
                        />
                    </section>
                    {r.tempoPorEtapa.length > 0 && (
                        <section>
                            <h3 className="mb-1 text-xs font-medium text-tertiary">Tempo médio por etapa</h3>
                            <BarrasHorizontais
                                dados={r.tempoPorEtapa.map((t) => ({ chave: t.status, rotulo: t.rotulo, valor: t.horasMedias }))}
                                formatar={(v) => horasDeRelatorio(v)}
                                larguraDoRotulo={132}
                            />
                        </section>
                    )}
                    <section>
                        <h3 className="mb-1 text-xs font-medium text-tertiary">Origem das OS</h3>
                        <TabelaDeRelatorio
                            colunas={[
                                { chave: "origem", rotulo: "Origem" },
                                { chave: "qtd", rotulo: "OS", alinharADireita: true },
                            ]}
                            linhas={r.porOrigem.map((o) => ({
                                chave: o.origem,
                                celulas: [o.rotulo, numeroDeRelatorio(o.quantidade)],
                            }))}
                        />
                    </section>
                </div>
            )}
        </CartaoDeRelatorio>
    );
}

function CartaoMecanicos({ filtro, tenantId, ...casca }: DadosProps) {
    const q = useQuery({
        queryKey: relatoriosKeys.cartao(tenantId, "mecanicos", filtro),
        queryFn: () => relatoriosApi.mecanicos(filtro),
    });
    const r = q.data;

    return (
        <CartaoDeRelatorio
            {...casca}
            isLoading={q.isPending}
            error={q.error}
            onRetry={() => q.refetch()}
            vazio={!!r && r.itens.length === 0}
            vazioDescricao="Nenhum mecânico cadastrado."
        >
            {r && (
                <TabelaDeRelatorio
                    colunas={[
                        { chave: "nome", rotulo: "Mecânico" },
                        { chave: "apontadas", rotulo: "Apontadas", alinharADireita: true },
                        { chave: "vendidas", rotulo: "Vendidas", alinharADireita: true },
                        { chave: "eficiencia", rotulo: "Eficiência", alinharADireita: true },
                        { chave: "os", rotulo: "OS", alinharADireita: true },
                        { chave: "retrabalho", rotulo: "Retrabalho", alinharADireita: true },
                        { chave: "ticket", rotulo: "Ticket", alinharADireita: true },
                        { chave: "nps", rotulo: "NPS", alinharADireita: true },
                    ]}
                    linhas={r.itens.map((m) => ({
                        chave: m.usuarioId,
                        celulas: [
                            <span key="n" className="font-medium text-primary">
                                {m.nome}
                            </span>,
                            horasDeRelatorio(m.horasApontadas),
                            horasDeRelatorio(m.horasVendidas),
                            percentualDeRelatorio(m.eficiencia),
                            numeroDeRelatorio(m.osConcluidas),
                            horasDeRelatorio(m.horasDeRetrabalho),
                            formatMoney(m.ticketMedio),
                            npsDeRelatorio(m.nps),
                        ],
                    }))}
                />
            )}
        </CartaoDeRelatorio>
    );
}

function CartaoClientes({ filtro, tenantId, ...casca }: DadosProps) {
    const q = useQuery({
        queryKey: relatoriosKeys.cartao(tenantId, "clientes", filtro),
        queryFn: () => relatoriosApi.clientes(filtro),
    });
    const r = q.data;

    return (
        <CartaoDeRelatorio {...casca} isLoading={q.isPending} error={q.error} onRetry={() => q.refetch()}>
            {r && (
                <FaixaDeIndicadores>
                    <IndicadorDeRelatorio rotulo="Ticket médio" valor={formatMoney(r.ticketMedio)} />
                    <IndicadorDeRelatorio rotulo="Atendidos" valor={numeroDeRelatorio(r.clientesAtendidos)} />
                    <IndicadorDeRelatorio rotulo="Novos" valor={numeroDeRelatorio(r.novos)} />
                    <IndicadorDeRelatorio rotulo="Recorrentes" valor={numeroDeRelatorio(r.recorrentes)} />
                    <IndicadorDeRelatorio rotulo="Visitas / 12 meses" valor={numeroDeRelatorio(r.recorrenciaMedia12m)} />
                    <IndicadorDeRelatorio rotulo="Sem retorno 6 m+" valor={numeroDeRelatorio(r.semRetorno6Meses)} tom="warning" />
                    <IndicadorDeRelatorio rotulo="Clientes ativos" valor={numeroDeRelatorio(r.ativos)} />
                </FaixaDeIndicadores>
            )}
        </CartaoDeRelatorio>
    );
}

function CartaoCatalogo({ filtro, tenantId, ...casca }: DadosProps) {
    const q = useQuery({
        queryKey: relatoriosKeys.cartao(tenantId, "catalogo", filtro),
        queryFn: () => relatoriosApi.catalogo(filtro),
    });
    const r = q.data;
    const vazio = !!r && r.topServicos.length === 0 && r.topPecas.length === 0 && r.maisRecusados.length === 0;

    return (
        <CartaoDeRelatorio {...casca} isLoading={q.isPending} error={q.error} onRetry={() => q.refetch()} vazio={vazio}>
            {r && (
                <div className="flex flex-col gap-5">
                    {[
                        { titulo: "Top serviços", itens: r.topServicos },
                        { titulo: "Top peças", itens: r.topPecas },
                        { titulo: "Mais recusados", itens: r.maisRecusados },
                    ]
                        .filter((bloco) => bloco.itens.length > 0)
                        .map((bloco) => (
                            <section key={bloco.titulo}>
                                <h3 className="mb-1 text-xs font-medium text-tertiary">{bloco.titulo}</h3>
                                <TabelaDeRelatorio
                                    colunas={[
                                        { chave: "item", rotulo: "Item" },
                                        { chave: "vezes", rotulo: "Vezes", alinharADireita: true },
                                        { chave: "total", rotulo: "Total", alinharADireita: true },
                                    ]}
                                    linhas={bloco.itens.map((i, idx) => ({
                                        chave: i.id ?? `${bloco.titulo}-${i.descricao}-${idx}`,
                                        celulas: [i.descricao, numeroDeRelatorio(i.vezes), formatMoney(i.total)],
                                    }))}
                                />
                            </section>
                        ))}
                </div>
            )}
        </CartaoDeRelatorio>
    );
}

function CartaoRadar({ filtro, tenantId, ...casca }: DadosProps) {
    const q = useQuery({
        queryKey: relatoriosKeys.cartao(tenantId, "radar", filtro),
        queryFn: () => relatoriosApi.radar(filtro),
    });
    const funil = q.data?.funil;

    return (
        <CartaoDeRelatorio
            {...casca}
            isLoading={q.isPending}
            error={q.error}
            onRetry={() => q.refetch()}
            vazio={!!funil && !funil.disponivel}
            vazioTitulo="Radar sem dados"
            vazioDescricao="Ligue o Radar e volte depois do primeiro lote para ver o funil."
            indicadores={
                funil?.disponivel && (
                    <FaixaDeIndicadores>
                        <IndicadorDeRelatorio rotulo="Taxa de match" valor={percentualDeRelatorio(funil.taxaDeMatch)} />
                        <IndicadorDeRelatorio rotulo="Conversão" valor={percentualDeRelatorio(funil.taxaDeConversao)} />
                        <IndicadorDeRelatorio rotulo="Receita" valor={formatMoney(funil.receita)} tom="success" />
                        <IndicadorDeRelatorio rotulo="Entregues" valor={numeroDeRelatorio(funil.entregues)} />
                    </FaixaDeIndicadores>
                )
            }
        >
            {funil?.disponivel && (
                <div className="flex flex-col gap-5">
                    <BarrasHorizontais
                        dados={funil.etapas.map((e) => ({ chave: e.chave, rotulo: e.rotulo, valor: e.quantidade }))}
                        formatar={(v) => numeroDeRelatorio(v)}
                        larguraDoRotulo={96}
                    />
                    {funil.porUsuario.length > 0 && (
                        <section>
                            <h3 className="mb-1 text-xs font-medium text-tertiary">Por usuário</h3>
                            <TabelaDeRelatorio
                                colunas={[
                                    { chave: "nome", rotulo: "Usuário" },
                                    { chave: "matches", rotulo: "Matches", alinharADireita: true },
                                    { chave: "entregues", rotulo: "Entregues", alinharADireita: true },
                                    { chave: "receita", rotulo: "Receita", alinharADireita: true },
                                ]}
                                linhas={funil.porUsuario.map((u) => ({
                                    chave: u.usuarioId,
                                    celulas: [u.nome, numeroDeRelatorio(u.matches), numeroDeRelatorio(u.entregues), formatMoney(u.receita)],
                                }))}
                            />
                        </section>
                    )}
                </div>
            )}
        </CartaoDeRelatorio>
    );
}

function CartaoFinanceiro({ filtro, tenantId, ...casca }: DadosProps) {
    const q = useQuery({
        queryKey: relatoriosKeys.cartao(tenantId, "financeiro", filtro),
        queryFn: () => relatoriosApi.financeiro(filtro),
    });
    const r = q.data;

    return (
        <CartaoDeRelatorio
            {...casca}
            isLoading={q.isPending}
            error={q.error}
            onRetry={() => q.refetch()}
            indicadores={
                r && (
                    <FaixaDeIndicadores>
                        <IndicadorDeRelatorio rotulo="Recebido" valor={formatMoney(r.recebido)} tom="success" />
                        <IndicadorDeRelatorio rotulo="A receber" valor={formatMoney(r.aReceber)} />
                        <IndicadorDeRelatorio rotulo="Vencido" valor={formatMoney(r.vencido)} tom="error" />
                        <IndicadorDeRelatorio rotulo="Comissões a pagar" valor={formatMoney(r.comissoesPendentes)} />
                    </FaixaDeIndicadores>
                )
            }
        >
            {r && r.porForma.length > 0 && (
                <BarrasHorizontais
                    dados={r.porForma.map((f) => ({ chave: f.forma, rotulo: f.rotulo, valor: f.total }))}
                    formatar={(v) => formatMoney(v)}
                    larguraDoRotulo={110}
                />
            )}
            {r && r.porForma.length === 0 && (
                <EmptyState compact title="Nada recebido no período" illustration={false} />
            )}
        </CartaoDeRelatorio>
    );
}

function CartaoEstoque({ filtro, tenantId, ...casca }: DadosProps) {
    const q = useQuery({
        queryKey: relatoriosKeys.cartao(tenantId, "estoque", filtro),
        queryFn: () => relatoriosApi.estoque(filtro),
    });
    const r = q.data;

    return (
        <CartaoDeRelatorio
            {...casca}
            isLoading={q.isPending}
            error={q.error}
            onRetry={() => q.refetch()}
            indicadores={
                r && (
                    <FaixaDeIndicadores>
                        <IndicadorDeRelatorio rotulo="Valor em estoque" valor={formatMoney(r.valorTotalEmEstoque)} />
                        <IndicadorDeRelatorio rotulo="Peças ativas" valor={numeroDeRelatorio(r.totalDePecas)} />
                        <IndicadorDeRelatorio rotulo="Abaixo do mínimo" valor={numeroDeRelatorio(r.abaixoDoMinimo.length)} tom="warning" />
                        <IndicadorDeRelatorio
                            rotulo="Parado 180 d+"
                            valor={r.movimentosDisponiveis ? numeroDeRelatorio(r.parados.length) : "—"}
                        />
                    </FaixaDeIndicadores>
                )
            }
        >
            {r && (
                <div className="flex flex-col gap-5">
                    {r.abaixoDoMinimo.length > 0 && (
                        <section>
                            <h3 className="mb-1 text-xs font-medium text-tertiary">Abaixo do mínimo</h3>
                            <TabelaDeRelatorio
                                colunas={[
                                    { chave: "peca", rotulo: "Peça" },
                                    { chave: "saldo", rotulo: "Saldo", alinharADireita: true },
                                    { chave: "minimo", rotulo: "Mínimo", alinharADireita: true },
                                ]}
                                linhas={r.abaixoDoMinimo.map((p) => ({
                                    chave: p.id,
                                    celulas: [`${p.sku} · ${p.nome}`, numeroDeRelatorio(p.saldo), numeroDeRelatorio(p.minimo)],
                                }))}
                            />
                        </section>
                    )}
                    {!r.movimentosDisponiveis && (
                        <p className="text-sm text-tertiary">
                            Giro e "parado há N dias" só aparecem com o módulo de Estoque ligado.
                        </p>
                    )}
                    {r.movimentosDisponiveis && r.parados.length > 0 && (
                        <section>
                            <h3 className="mb-1 text-xs font-medium text-tertiary">Parado há mais de 180 dias</h3>
                            <TabelaDeRelatorio
                                colunas={[
                                    { chave: "peca", rotulo: "Peça" },
                                    { chave: "dias", rotulo: "Dias", alinharADireita: true },
                                    { chave: "valor", rotulo: "Valor", alinharADireita: true },
                                ]}
                                linhas={r.parados.map((p) => ({
                                    chave: p.id,
                                    celulas: [`${p.sku} · ${p.nome}`, numeroDeRelatorio(p.diasParado), formatMoney(p.valorEmEstoque)],
                                }))}
                            />
                        </section>
                    )}
                </div>
            )}
        </CartaoDeRelatorio>
    );
}

function CartaoResumos({ tenantId, ...casca }: CascaProps & { tenantId: string | null | undefined }) {
    const q = useQuery({
        queryKey: relatoriosKeys.resumos(tenantId),
        queryFn: () => relatoriosApi.resumos(),
        staleTime: 60_000,
    });
    const itens = q.data?.itens ?? [];

    return (
        <CartaoDeRelatorio
            {...casca}
            isLoading={q.isPending}
            error={q.error}
            onRetry={() => q.refetch()}
            vazio={!!q.data && itens.length === 0}
            vazioTitulo="Nenhum resumo enviado ainda"
            vazioDescricao="O resumo do dia sai no horário configurado em Configurações."
        >
            <TabelaDeRelatorio
                colunas={[
                    { chave: "resumo", rotulo: "Resumo" },
                    { chave: "dia", rotulo: "Dia" },
                    { chave: "destino", rotulo: "Destino" },
                ]}
                linhas={itens.map((r) => ({
                    chave: r.id,
                    celulas: [r.rotulo, r.dia.split("-").reverse().join("/"), r.destino],
                }))}
            />
        </CartaoDeRelatorio>
    );
}
