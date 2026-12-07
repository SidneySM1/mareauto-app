// Aba "Equipe" da tela de Níveis (NIVEIS §3): os níveis com requisitos e efeitos, o mural (opt-in)
// e as quedas que esperam confirmação de uma pessoa.
//
// Três coisas que esta tela existe para sustentar:
//
//  1. **A QUEDA É DECISÃO HUMANA** (§3.4; NIV-06). O worker SUGERE e a sugestão espera em
//     `GET /api/niveis/equipe/pendentes`; quem aplica é o dono ou o gerente, com motivo obrigatório,
//     e fica auditado. A tela não tem "aplicar todas": cair de nível é conversa com a pessoa, não
//     processamento em lote.
//  2. **O MURAL É OPT-IN E NASCE DESLIGADO** (§3.4), porque ranking exposto costuma render mais
//     atrito do que melhoria. O toggle diz o que muda para a equipe, não só "ligado/desligado".
//  3. **ADERÊNCIA AO TEMPO PADRÃO É FAIXA, NÃO CORRIDA** (§3.2). O catálogo de métricas é mostrado
//     com alvo e faixa saudável justamente para ninguém montar requisito de "quanto menor, melhor"
//     — premiar velocidade pura paga serviço mal feito.
import { useCallback, useMemo, useState } from "react";
import { useMutation, useQueries, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, ArrowDown, ArrowUp, ChevronDown, ChevronRight, Plus, Target01, Trash01, Users01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select, type SelectOption } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import {
    EFEITOS_VAZIOS,
    type EfeitosDeNivel,
    type EquipeConfig,
    type MetricaDeNivel,
    type NivelDaEquipeBody,
    type NoDeRegra,
    type QuedaPendente,
    efeitosParaApi,
    moduloDesligado,
    niveisApi,
    niveisKeys,
} from "@/lib/api/niveis";
import { useAuth } from "@/lib/auth";
import {
    NIV_CORES,
    NIV_DESLIGADO_TEXTO,
    NIV_DESLIGADO_TITULO,
    NIV_MAX_NIVEIS_DA_EQUIPE,
    NIV_MAX_TAMANHO_NOME,
    nivDescreverRegra,
    nivFormatarValor,
    nivOpcoesDeCor,
} from "@/lib/labels/niveis";
import { notify } from "@/lib/notify";
import { useSettings } from "@/lib/settings";
import { cx } from "@/utils/cx";
import { EditorDeEfeitos } from "./editor-de-beneficios";
import { EditorDeRegra } from "./editor-de-regra";
import { BarraDeSalvar, Secao } from "./secao";
import { SeloDeNivel } from "./selo-de-nivel";

interface NivelEmEdicao {
    id: string | null;
    chave: string;
    nome: string;
    cor: string | null;
    requisitos: NoDeRegra | null;
    efeitos: EfeitosDeNivel;
    ativo: boolean;
    pessoas: number;
}

function doServidor(config: EquipeConfig): NivelEmEdicao[] {
    return config.niveis.map((n, indice) => ({
        id: n.id || null,
        chave: n.id || `servidor-${indice}`,
        nome: n.nome,
        cor: n.cor,
        requisitos: n.requisitos,
        efeitos: n.efeitos,
        ativo: n.ativo,
        pessoas: n.pessoas,
    }));
}

/** `ordem` é a posição na lista, como na escada do cliente (API §25.1: "igual à escada"). */
function corpo(niveis: NivelEmEdicao[]): NivelDaEquipeBody[] {
    return niveis.map((n, indice) => ({
        id: n.id,
        nome: n.nome.trim(),
        ordem: indice + 1,
        cor: n.cor,
        // O primeiro nível é a entrada: é onde a pessoa nova começa, então não tem requisito.
        requisitos: indice === 0 ? null : n.requisitos,
        efeitos: efeitosParaApi(n.efeitos),
        ativo: indice === 0 ? true : n.ativo,
    }));
}

export interface NiveisEquipePanelProps {
    podeEditar: boolean;
}

export function NiveisEquipePanel({ podeEditar }: NiveisEquipePanelProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();
    const { isModuleEnabled } = useSettings();

    // Duas consultas numa chamada de hook: a régua e as quedas pendentes carregam juntas, e um erro
    // em pendentes (403 para quem não edita) não pode esconder a régua.
    const [consultaConfig, consultaPendentes] = useQueries({
        queries: [
            { queryKey: niveisKeys.equipeConfig(tenantId), queryFn: () => niveisApi.equipeConfig(), retry: false },
            { queryKey: niveisKeys.equipePendentes(tenantId), queryFn: () => niveisApi.equipePendentes(), retry: false, enabled: podeEditar },
        ],
    });

    const dados = consultaConfig.data;

    // Estado derivado sem `useEffect`, pelo mesmo motivo da aba Cliente: efeito não roda no primeiro
    // render, e o primeiro render seria sempre o skeleton — inclusive no render de servidor, que é
    // como esta tela é testada nesta base. A edição local é guardada junto com a resposta de onde
    // saiu, então resposta nova descarta a edição velha sozinha.
    const base = useMemo(() => (dados ? doServidor(dados) : null), [dados]);
    const [editado, setEditado] = useState<{ origem: EquipeConfig; niveis: NivelEmEdicao[] } | null>(null);
    const niveis = editado && editado.origem === dados ? editado.niveis : base;

    const trocarNiveis = useCallback(
        (lista: NivelEmEdicao[]) => {
            if (!dados) return;
            setEditado({ origem: dados, niveis: lista });
        },
        [dados],
    );

    const aplicarResposta = useCallback(
        (config: EquipeConfig) => {
            queryClient.setQueryData(niveisKeys.equipeConfig(tenantId), config);
            setEditado(null);
        },
        [queryClient, tenantId],
    );

    const salvar = useMutation({
        mutationFn: (lista: NivelDaEquipeBody[]) => niveisApi.salvarNiveisDaEquipe({ niveis: lista }),
        onSuccess: (config) => {
            aplicarResposta(config);
            notify.success("Níveis da equipe salvos", "O próximo cálculo já usa estes requisitos.");
        },
        onError: (erro) => notify.error("Não deu para salvar", errorMessage(erro, "Confira os nomes e os requisitos.")),
    });

    const mural = useMutation({
        mutationFn: (publico: boolean) => niveisApi.salvarRanking(publico),
        onSuccess: (config) => {
            aplicarResposta(config);
            notify.success(
                config.rankingPublico ? "Mural ligado" : "Mural desligado",
                config.rankingPublico ? "A equipe passa a ver o ranking." : "Cada um volta a ver só o próprio número.",
            );
        },
        onError: (erro) => notify.warning("Não deu para mudar o mural", errorMessage(erro)),
    });

    const aplicarNivel = useMutation({
        mutationFn: ({ userId, nivelId, motivo }: { userId: string; nivelId: string; motivo: string }) =>
            niveisApi.aplicarNivelDaEquipe(userId, { nivelId, motivo }),
        onSuccess: async () => {
            notify.success("Nível aplicado", "A mudança foi registrada na auditoria.");
            await queryClient.invalidateQueries({ queryKey: niveisKeys.equipePendentes(tenantId) });
            await queryClient.invalidateQueries({ queryKey: niveisKeys.equipe(tenantId) });
        },
        onError: (erro) => notify.error("Não deu para aplicar", errorMessage(erro)),
    });

    if (consultaConfig.isPending) return <SkeletonList count={3} variant="row" />;

    if (consultaConfig.isError) {
        if (moduloDesligado(consultaConfig.error)) return <ErrorState title={NIV_DESLIGADO_TITULO} description={NIV_DESLIGADO_TEXTO} />;
        return <ErrorState error={consultaConfig.error} onRetry={() => consultaConfig.refetch()} isRetrying={consultaConfig.isFetching} />;
    }

    if (!dados || !niveis || !base) return <SkeletonList count={3} variant="row" />;

    const travado = !podeEditar || salvar.isPending;
    const sujo = JSON.stringify(corpo(niveis)) !== JSON.stringify(corpo(base));
    const semNome = niveis.some((n) => n.nome.trim() === "");
    const pendentes = consultaPendentes.data ?? [];
    const opcoesDeNivel: SelectOption[] = dados.niveis.map((n) => ({ id: n.id, label: n.nome }));

    const trocar = (indice: number, mudanca: Partial<NivelEmEdicao>) => {
        const copia = [...niveis];
        copia[indice] = { ...copia[indice], ...mudanca };
        trocarNiveis(copia);
    };

    return (
        <div className="flex flex-col gap-6">
            {!dados.ligado && (
                <p role="alert" className="flex items-start gap-2 rounded-lg bg-warning-primary px-3 py-2.5 text-sm text-warning-primary">
                    <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                    <span>
                        O lado da equipe está desligado (<code>TeamLevelsEnabled</code>). A régua pode ser configurada aqui, mas nenhum selo, comissão por nível
                        ou autonomia por nível vale enquanto ele não for ligado.
                    </span>
                </p>
            )}

            {/* ── Quedas esperando uma pessoa ─────────────────────────── */}
            {podeEditar && (
                <Secao
                    titulo="Quedas esperando confirmação"
                    descricao="O cálculo sugere; quem aplica é você, com motivo. Subir pode ser automático — descer, não."
                >
                    {consultaPendentes.isPending ? (
                        <SkeletonList count={2} variant="line" />
                    ) : consultaPendentes.isError ? (
                        <p className="text-sm text-tertiary">
                            Não deu para carregar as quedas pendentes. {errorMessage(consultaPendentes.error, "Tente recarregar a página.")}
                        </p>
                    ) : pendentes.length === 0 ? (
                        <p className="text-sm text-tertiary">Nenhuma queda pendente. Quando o cálculo sugerir uma, ela aparece aqui.</p>
                    ) : (
                        <ul className="flex flex-col gap-3">
                            {pendentes.map((pendencia) => (
                                <LinhaDePendencia
                                    key={`${pendencia.userId}-${pendencia.sugeridaEm ?? ""}`}
                                    pendencia={pendencia}
                                    opcoesDeNivel={opcoesDeNivel}
                                    aplicando={aplicarNivel.isPending}
                                    onAplicar={(nivelId, motivo) => aplicarNivel.mutate({ userId: pendencia.userId, nivelId, motivo })}
                                />
                            ))}
                        </ul>
                    )}
                </Secao>
            )}

            {/* ── O mural ─────────────────────────────────────────────── */}
            <Secao titulo="Mural da equipe" descricao="Quem vê o número de quem.">
                <Toggle
                    size="md"
                    label={dados.rankingPublico ? "Mural ligado: todos veem o ranking" : "Mural desligado: cada um vê o próprio número"}
                    hint={
                        dados.rankingPublico
                            ? "Todo mundo da equipe vê o nível e os números dos colegas."
                            : "Cada pessoa vê o próprio número com a conta aberta de como ele saiu; o número do colega, só dono e gerente. É o padrão, porque ranking exposto costuma render mais atrito do que melhoria."
                    }
                    isSelected={dados.rankingPublico}
                    isDisabled={!podeEditar || mural.isPending}
                    onChange={(v) => mural.mutate(v)}
                />
            </Secao>

            {/* ── Os níveis ───────────────────────────────────────────── */}
            <Secao
                titulo="Níveis da equipe"
                descricao="Do primeiro ao último. O primeiro é a entrada — é onde a pessoa nova começa, e não tem requisito."
                acao={
                    <p className="text-xs text-tertiary">
                        {dados.calculadoEm ? `Último cálculo: ${new Date(dados.calculadoEm).toLocaleString("pt-BR")}` : "Ainda não calculado"}
                    </p>
                }
            >
                <ul className="flex flex-col gap-3">
                    {niveis.map((nivel, indice) => (
                        <LinhaDeNivel
                            key={nivel.chave}
                            nivel={nivel}
                            indice={indice}
                            total={niveis.length}
                            metricas={dados.metricas}
                            travado={travado}
                            financeiroLigado={isModuleEnabled("financeiro")}
                            onTrocar={(mudanca) => trocar(indice, mudanca)}
                            onMover={(direcao) => {
                                const destino = indice + direcao;
                                if (destino < 1 || destino >= niveis.length || indice < 1) return;
                                const copia = [...niveis];
                                [copia[indice], copia[destino]] = [copia[destino], copia[indice]];
                                trocarNiveis(copia);
                            }}
                            onRemover={() => indice > 0 && trocarNiveis(niveis.filter((_, i) => i !== indice))}
                        />
                    ))}
                </ul>

                <div className="flex flex-wrap items-center gap-3">
                    <Button
                        size="md"
                        color="secondary"
                        className="min-h-11"
                        iconLeading={Plus}
                        isDisabled={travado || niveis.length >= NIV_MAX_NIVEIS_DA_EQUIPE}
                        onClick={() =>
                            trocarNiveis([
                                ...niveis,
                                {
                                    id: null,
                                    chave: `novo-${niveis.length}-${Math.random().toString(36).slice(2, 8)}`,
                                    nome: "",
                                    cor: NIV_CORES[8].id,
                                    requisitos: null,
                                    efeitos: { ...EFEITOS_VAZIOS },
                                    ativo: true,
                                    pessoas: 0,
                                },
                            ])
                        }
                    >
                        Acrescentar nível
                    </Button>
                    <p className="text-xs text-tertiary">
                        {niveis.length} de {NIV_MAX_NIVEIS_DA_EQUIPE} níveis.
                    </p>
                </div>

                <BarraDeSalvar
                    sujo={sujo}
                    salvando={salvar.isPending}
                    podeEditar={podeEditar}
                    rotulo="Salvar níveis da equipe"
                    onDescartar={() => setEditado(null)}
                    onSalvar={() => {
                        if (semNome) {
                            notify.warning("Confira antes de salvar", "Todo nível precisa de um nome.");
                            return;
                        }
                        salvar.mutate(corpo(niveis));
                    }}
                    aviso={
                        semNome ? (
                            <p role="alert" className="rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
                                Todo nível precisa de um nome.
                            </p>
                        ) : undefined
                    }
                />
            </Secao>

            {/* ── O catálogo, com a faixa saudável ────────────────────── */}
            <Secao
                titulo="O que o sistema mede"
                descricao="Janela de 90 dias, e só o que a pessoa controla: peça que atrasou, cliente que sumiu e orçamento recusado ficam fora."
            >
                {dados.metricas.length === 0 ? (
                    <p className="text-sm text-tertiary">O catálogo de métricas não veio na resposta do servidor.</p>
                ) : (
                    <ul className="flex flex-col gap-2">
                        {dados.metricas.map((metrica) => (
                            <li key={metrica.campo} className="flex flex-wrap items-center justify-between gap-2 border-b border-secondary py-2 last:border-0">
                                <span className="min-w-0 text-sm text-secondary">{metrica.rotulo}</span>
                                <span className="flex shrink-0 flex-wrap items-center gap-2 text-xs">
                                    {metrica.alvo !== null && (
                                        <Badge size="sm" color="gray">
                                            Alvo {nivFormatarValor(metrica.alvo, metrica)}
                                        </Badge>
                                    )}
                                    {metrica.faixa && (
                                        // A FAIXA é o ponto: aderência ao tempo padrão tem faixa
                                        // saudável, e não "quanto menor, melhor".
                                        <Badge size="sm" color="success">
                                            Faixa saudável {nivFormatarValor(metrica.faixa.de, metrica)} a {nivFormatarValor(metrica.faixa.ate, metrica)}
                                        </Badge>
                                    )}
                                </span>
                            </li>
                        ))}
                    </ul>
                )}
                <p className="flex items-start gap-2 text-xs text-tertiary">
                    <Target01 className="mt-0.5 size-3.5 shrink-0" aria-hidden="true" />
                    <span>
                        Aderência ao tempo padrão é <strong>faixa</strong>, não corrida: premiar velocidade pura paga serviço mal feito. Retorno em garantia é
                        indicador invertido.
                    </span>
                </p>
            </Secao>
        </div>
    );
}

interface LinhaDeNivelProps {
    nivel: NivelEmEdicao;
    indice: number;
    total: number;
    metricas: MetricaDeNivel[];
    travado: boolean;
    financeiroLigado: boolean;
    onTrocar: (mudanca: Partial<NivelEmEdicao>) => void;
    onMover: (direcao: -1 | 1) => void;
    onRemover: () => void;
}

function LinhaDeNivel({ nivel, indice, total, metricas, travado, financeiroLigado, onTrocar, onMover, onRemover }: LinhaDeNivelProps) {
    const [aberto, setAberto] = useState(indice === 0);
    const ehEntrada = indice === 0;
    const nome = nivel.nome.trim() || `Nível ${indice + 1}`;

    return (
        <li className={cx("rounded-xl ring-1 ring-secondary", nivel.ativo ? "bg-primary" : "bg-secondary")}>
            <div className="flex flex-wrap items-center gap-2 p-3">
                <button
                    type="button"
                    aria-expanded={aberto}
                    onClick={() => setAberto(!aberto)}
                    className="flex min-h-11 min-w-0 flex-1 items-center gap-2 rounded-lg px-1 text-left outline-focus-ring hover:bg-primary_hover focus-visible:outline-2"
                >
                    {aberto ? (
                        <ChevronDown className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                    ) : (
                        <ChevronRight className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                    )}
                    <span className="text-xs font-semibold text-quaternary tabular-nums">{indice + 1}</span>
                    <SeloDeNivel degrau={{ nome, cor: nivel.cor, ordem: indice + 1 }} size="sm" />
                    {ehEntrada && (
                        <Badge size="sm" color="gray">
                            Entrada
                        </Badge>
                    )}
                    {!nivel.ativo && (
                        <Badge size="sm" color="warning">
                            Desligado
                        </Badge>
                    )}
                    <span className="ml-auto flex shrink-0 items-center gap-1 text-xs text-tertiary">
                        <Users01 className="size-3.5" aria-hidden="true" />
                        {nivel.pessoas}
                    </span>
                </button>

                <div className="flex shrink-0 items-center gap-1">
                    <Button
                        size="sm"
                        color="tertiary"
                        className="min-h-11"
                        iconLeading={ArrowUp}
                        aria-label={`Subir ${nome}`}
                        isDisabled={travado || indice <= 1}
                        onClick={() => onMover(-1)}
                    />
                    <Button
                        size="sm"
                        color="tertiary"
                        className="min-h-11"
                        iconLeading={ArrowDown}
                        aria-label={`Descer ${nome}`}
                        isDisabled={travado || ehEntrada || indice >= total - 1}
                        onClick={() => onMover(1)}
                    />
                    <Button
                        size="sm"
                        color="tertiary-destructive"
                        className="min-h-11"
                        iconLeading={Trash01}
                        aria-label={`Remover ${nome}`}
                        isDisabled={travado || ehEntrada}
                        onClick={onRemover}
                    />
                </div>
            </div>

            {aberto ? (
                <div className="flex flex-col gap-4 border-t border-secondary p-3 lg:p-4">
                    <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                        <Input
                            label="Nome do nível"
                            placeholder="Mecânico II"
                            maxLength={NIV_MAX_TAMANHO_NOME}
                            isDisabled={travado}
                            value={nivel.nome}
                            onChange={(v) => onTrocar({ nome: v })}
                        />
                        <Select
                            label="Cor do selo"
                            isDisabled={travado}
                            value={nivel.cor ?? NIV_CORES[0].id}
                            onChange={(v) => onTrocar({ cor: v })}
                            options={nivOpcoesDeCor(nivel.cor)}
                        />
                    </div>

                    <Toggle
                        size="md"
                        label={nivel.ativo ? "Nível em uso" : "Nível desligado"}
                        hint={nivel.ativo ? "O cálculo pode sugerir este nível." : "O cálculo deixa de usar este nível."}
                        isSelected={nivel.ativo}
                        isDisabled={travado || ehEntrada}
                        onChange={(v) => onTrocar({ ativo: v })}
                    />

                    <div className="flex flex-col gap-2">
                        <h3 className="text-sm font-semibold text-secondary">Requisitos para chegar aqui</h3>
                        {ehEntrada ? (
                            <p className="rounded-lg bg-secondary px-3 py-2.5 text-sm text-tertiary">
                                A entrada é onde a pessoa nova começa: não tem requisito e não sai da lista.
                            </p>
                        ) : (
                            <EditorDeRegra
                                regra={nivel.requisitos}
                                metricas={metricas}
                                isDisabled={travado}
                                contexto={nome}
                                textoVazio="Sem requisito, o cálculo nunca sugere este nível — só a aplicação na mão, com motivo."
                                onChange={(requisitos) => onTrocar({ requisitos })}
                            />
                        )}
                    </div>

                    <div className="flex flex-col gap-2 border-t border-secondary pt-4">
                        <h3 className="text-sm font-semibold text-secondary">O que muda para quem está neste nível</h3>
                        <EditorDeEfeitos
                            efeitos={nivel.efeitos}
                            isDisabled={travado}
                            financeiroLigado={financeiroLigado}
                            onChange={(efeitos) => onTrocar({ efeitos })}
                        />
                    </div>
                </div>
            ) : (
                !ehEntrada && <p className="truncate border-t border-secondary px-4 py-2 text-xs text-tertiary">{nivDescreverRegra(nivel.requisitos)}</p>
            )}
        </li>
    );
}

interface LinhaDePendenciaProps {
    pendencia: QuedaPendente;
    opcoesDeNivel: SelectOption[];
    aplicando: boolean;
    onAplicar: (nivelId: string, motivo: string) => void;
}

/**
 * Uma queda sugerida. O motivo é obrigatório e o botão fica travado sem ele — o motivo vai para a
 * auditoria e para o histórico da pessoa, e "queda automática" não é motivo que se dê a alguém.
 */
function LinhaDePendencia({ pendencia, opcoesDeNivel, aplicando, onAplicar }: LinhaDePendenciaProps) {
    const [nivelId, setNivelId] = useState(pendencia.para?.id ?? opcoesDeNivel[0]?.id ?? "");
    const [motivo, setMotivo] = useState("");

    return (
        <li className="flex flex-col gap-3 rounded-lg bg-primary p-3 ring-1 ring-secondary">
            <div className="flex flex-wrap items-center gap-2">
                <span className="text-sm font-semibold text-primary">{pendencia.nome}</span>
                <SeloDeNivel degrau={pendencia.de} size="sm" />
                <span className="text-xs text-quaternary" aria-hidden="true">
                    →
                </span>
                <SeloDeNivel degrau={pendencia.para} size="sm" />
                {pendencia.sugeridaEm && (
                    <span className="text-xs text-tertiary">sugerida em {new Date(pendencia.sugeridaEm).toLocaleDateString("pt-BR")}</span>
                )}
            </div>

            {pendencia.motivo && <p className="text-sm text-tertiary">{pendencia.motivo}</p>}

            <div className="flex flex-col gap-2 sm:flex-row sm:items-end">
                <Select
                    label="Nível a aplicar"
                    isDisabled={aplicando || opcoesDeNivel.length === 0}
                    value={nivelId || null}
                    onChange={setNivelId}
                    options={opcoesDeNivel}
                    className="sm:w-48"
                />
                <Input
                    label="Motivo (obrigatório)"
                    placeholder="Conversado com a pessoa em 05/12"
                    isDisabled={aplicando}
                    value={motivo}
                    onChange={setMotivo}
                    className="flex-1"
                />
                <Button
                    size="md"
                    color="secondary"
                    className="min-h-11 shrink-0"
                    isDisabled={aplicando || !nivelId || motivo.trim().length < 3}
                    isLoading={aplicando}
                    onClick={() => onAplicar(nivelId, motivo.trim())}
                >
                    Confirmar queda
                </Button>
            </div>
        </li>
    );
}

export default NiveisEquipePanel;
