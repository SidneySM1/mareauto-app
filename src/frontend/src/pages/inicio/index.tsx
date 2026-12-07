// `/` · Início · todos, com conteúdo POR PAPEL (TELAS §3.2; API §20; REL-01).
//
// É a primeira tela do sistema. Três coisas moldam este arquivo:
//
//   1. NÃO PODE FICAR EM BRANCO. Cada bloco vem do servidor já recortado pelo papel, e cada bloco
//      que o servidor não conseguiu calcular vem com um AVISO em português (`avisos[]`). A tela
//      mostra o cartão com o motivo em vez de sumir com ele. Se a chamada inteira falhar, há
//      `ErrorState` com "Tentar de novo" — e nunca uma página vazia, que faz o sistema parecer morto.
//
//   2. O QUE IMPORTA CABE ACIMA DA DOBRA NO CELULAR. A ordem no 390 px é: CTA "Nova entrada" →
//      KPIs em trilho horizontal → Precisa de atenção → Agenda → Radar. O dono abre isto no sinal
//      vermelho; o que ele precisa decidir em três segundos vem primeiro. No 1280 px a mesma
//      informação vira grade de 12 colunas (atenção 7, agenda+radar 5).
//
//   3. O MECÂNICO NÃO VÊ O QUE O DONO VÊ. Quem decide é o servidor (`PerfilDoInicio`), e a tela só
//      renderiza o que vier: `kpis.escopo === "proprio"` muda o título para "Meu dia", `meuDia`
//      traz os cards dele, `funilRadar` só chega para o Comercial, dinheiro chega como `null` para
//      quem não vê dinheiro — e `null` escreve "—", nunca "R$ 0,00".
import { useMemo } from "react";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, Car01, CheckCircle, Clock, Package, Plus, Wallet01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { AgendaToday } from "@/components/features/inicio/agenda-today";
import { AttentionList } from "@/components/features/inicio/attention-list";
import { IntegrationBanner } from "@/components/features/inicio/integration-banner";
import { MeuDia } from "@/components/features/inicio/meu-dia";
import { OnboardingChecklist } from "@/components/features/inicio/onboarding-checklist";
import { OsEmContato } from "@/components/features/inicio/os-em-contato";
import { FunilMini, RadarTeaser } from "@/components/features/inicio/radar-teaser";
import { ErrorState } from "@/components/shared/error-state";
import { type KpiItem, KpiStrip } from "@/components/shared/kpi-strip";
import { Can } from "@/components/shared/role-gate";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import type { Inicio } from "@/lib/api/relatorios";
import { relatoriosApi, relatoriosKeys } from "@/lib/api/relatorios";
import { useAuth } from "@/lib/auth";
import { formatMoney } from "@/utils/money";

/** Minuto em que o painel se atualiza sozinho: o pátio muda enquanto a tela está aberta. */
const ATUALIZA_A_CADA = 60_000;

export default function InicioPage() {
    const { tenant, user } = useAuth();

    const painel = useQuery({
        queryKey: relatoriosKeys.inicio(tenant?.id),
        queryFn: () => relatoriosApi.inicio(),
        refetchInterval: ATUALIZA_A_CADA,
        // 20 s: o pátio muda, mas voltar de outra tela não precisa recarregar tudo na hora.
        staleTime: 20_000,
    });

    const dados = painel.data;
    const avisos = useMemo(() => montarAvisos(dados), [dados]);
    const kpis = useMemo(() => montarKpis(dados), [dados]);

    const doMecanico = dados?.kpis?.escopo === "proprio";
    const titulo = doMecanico ? "Meu dia" : "Início";

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-3 sm:flex-row sm:items-end sm:justify-between">
                <div>
                    <h1 className="text-display-xs font-semibold text-primary">{titulo}</h1>
                    <p className="text-md text-tertiary">
                        {dados ? `${dados.saudacao}, ${primeiroNome(user?.nome)}. ${resumoDoDia(dados)}` : "Carregando o painel da oficina…"}
                    </p>
                </div>
                {/* CTA grande, primeiro no celular: é a ação mais frequente da oficina (TELAS §3.2).
                    Atalho `N` é da casca (AppLayout), não daqui. */}
                <Can permission="os.criar">
                    <Button color="primary" size="lg" href="/os/nova" iconLeading={Plus} className="min-h-11 max-sm:w-full">
                        Nova entrada
                    </Button>
                </Can>
            </header>

            {painel.isError && (
                <ErrorState
                    error={painel.error}
                    title="Não deu para carregar o painel."
                    onRetry={() => painel.refetch()}
                    isRetrying={painel.isFetching}
                />
            )}

            {painel.isPending && !dados && (
                <div className="flex flex-col gap-4">
                    <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-4">
                        {[0, 1, 2, 3].map((i) => (
                            <SkeletonCard key={i} lines={1} />
                        ))}
                    </div>
                    <div className="grid gap-4 lg:grid-cols-12">
                        <SkeletonCard lines={5} className="lg:col-span-7" />
                        <SkeletonCard lines={4} className="lg:col-span-5" />
                    </div>
                </div>
            )}

            {dados && (
                <>
                    {dados.integracoesComErro && dados.integracoesComErro.length > 0 && (
                        <IntegrationBanner integracoes={dados.integracoesComErro} />
                    )}

                    {dados.firstRun && <OnboardingChecklist boasVindas={dados.firstRun} usuarioId={user?.id} />}

                    {kpis.length > 0 && <KpiStrip items={kpis} isLoading={painel.isFetching && !painel.data} />}

                    {/* Mecânico e auxiliar: o dia deles no lugar da grade de gestão. */}
                    {doMecanico && dados.meuDia && (
                        <section aria-label="Meus carros no pátio" className="flex flex-col gap-4">
                            <MeuDia cards={dados.meuDia} aviso={avisos.meuDia} />
                            {dados.radar && <RadarTeaser radar={dados.radar} aviso={avisos.radar} className="lg:max-w-md" />}
                            {dados.agendaHoje && (
                                <AgendaToday
                                    itens={dados.agendaHoje}
                                    total={dados.totalDaAgendaHoje}
                                    titulo="Meus agendamentos de hoje"
                                    aviso={avisos.agendaHoje}
                                    className="lg:max-w-md"
                                />
                            )}
                        </section>
                    )}

                    {/* Comercial: funil da semana + fila de contatos dele (TELAS §3.2). */}
                    {!doMecanico && dados.funilRadar?.disponivel && dados.osEmContato && (
                        <div className="grid gap-4 lg:grid-cols-12">
                            <FunilMini etapas={dados.funilRadar.etapas} className="lg:col-span-5" />
                            <OsEmContato itens={dados.osEmContato} aviso={avisos.osEmContato} className="lg:col-span-7" />
                        </div>
                    )}

                    {/* Painel: atenção (7 col) + agenda e Radar (5 col) — TELAS §3.2 em 1280 px. */}
                    {!doMecanico && (
                        <div className="grid gap-4 lg:grid-cols-12">
                            <AttentionList itens={dados.atencao} aviso={avisos.atencao} className="lg:col-span-7" />
                            <div className="flex flex-col gap-4 lg:col-span-5">
                                {dados.agendaHoje && (
                                    <AgendaToday itens={dados.agendaHoje} total={dados.totalDaAgendaHoje} aviso={avisos.agendaHoje} />
                                )}
                                {dados.radar && <RadarTeaser radar={dados.radar} aviso={avisos.radar} />}
                            </div>
                        </div>
                    )}

                    {/* Avisos de blocos que o papel nem recebeu (ex.: a lista de atenção falhou para
                        o mecânico): aparecem no fim para nada ficar invisível. */}
                    {dados.avisos.length > 0 && !avisosJaMostrados(dados) && (
                        <p className="text-sm text-tertiary" role="status">
                            Alguns números não puderam ser calculados agora. Atualize em instantes.
                        </p>
                    )}
                </>
            )}
        </div>
    );
}

/** Primeiro nome de quem está logado — o painel fala com uma pessoa, não com um cargo. */
function primeiroNome(nome: string | null | undefined): string {
    const limpo = nome?.trim();
    if (!limpo) return "tudo bem";
    const espaco = limpo.indexOf(" ");
    return espaco > 0 ? limpo.slice(0, espaco) : limpo;
}

/** "3 carros no pátio · 1 atrasada" — a linha que resume o dia sob o título. */
function resumoDoDia(dados: Inicio): string {
    const kpis = dados.kpis;
    if (!kpis) return "Veja o que precisa de atenção hoje.";

    const partes: string[] = [];
    partes.push(`${kpis.noPatio} ${kpis.noPatio === 1 ? "carro" : "carros"} no pátio`);
    if (kpis.atrasadas > 0) partes.push(`${kpis.atrasadas} atrasada${kpis.atrasadas > 1 ? "s" : ""}`);
    if (kpis.prontos > 0) partes.push(`${kpis.prontos} pronto${kpis.prontos > 1 ? "s" : ""}`);
    return partes.join(" · ") + ".";
}

/** Mapa bloco → motivo, para cada cartão poder explicar o próprio buraco. */
function montarAvisos(dados: Inicio | undefined) {
    const mapa = new Map((dados?.avisos ?? []).map((a) => [a.bloco, a.motivo]));
    return {
        kpis: mapa.get("kpis") ?? null,
        atencao: mapa.get("atencao") ?? null,
        agendaHoje: mapa.get("agendaHoje") ?? null,
        radar: mapa.get("radar") ?? null,
        meuDia: mapa.get("meuDia") ?? null,
        osEmContato: mapa.get("osEmContato") ?? null,
        funilRadar: mapa.get("funilRadar") ?? null,
    };
}

/** Todo aviso recebido tem um cartão que o mostra? Se não, a tela avisa em texto no rodapé. */
function avisosJaMostrados(dados: Inicio): boolean {
    const comCartao = new Set(["atencao", "agendaHoje", "radar", "meuDia", "osEmContato"]);
    return dados.avisos.every((a) => comCartao.has(a.bloco));
}

/**
 * A faixa de KPIs (TELAS §3.2). Dinheiro só entra quando o servidor mandou valor: `null` significa
 * "módulo financeiro desligado ou papel sem acesso", e um cartão "R$ 0,00" nesse caso seria um fato
 * falso na tela mais vista do sistema.
 */
function montarKpis(dados: Inicio | undefined): KpiItem[] {
    const kpis = dados?.kpis;
    if (!kpis) return [];

    const proprio = kpis.escopo === "proprio";
    const itens: KpiItem[] = [
        {
            key: "patio",
            label: proprio ? "Meus carros" : "Carros no pátio",
            value: kpis.noPatio,
            icon: Car01,
            href: proprio ? "/patio" : "/os?aba=patio",
        },
        {
            key: "aguardando",
            label: "Aguardando cliente",
            value: kpis.aguardandoCliente,
            icon: Clock,
            tone: kpis.aguardandoCliente > 0 ? "warning" : "default",
            href: "/os?filtro=aguardando_cliente",
        },
        {
            key: "prontos",
            label: "Prontos para entrega",
            value: kpis.prontos,
            icon: CheckCircle,
            tone: kpis.prontos > 0 ? "success" : "default",
            href: "/os?status=Ready",
        },
        {
            key: "atrasadas",
            label: "Atrasadas",
            value: kpis.atrasadas,
            icon: AlertTriangle,
            tone: kpis.atrasadas > 0 ? "error" : "default",
            href: "/os?prazo=vencidas",
        },
    ];

    if (kpis.aguardandoPecas > 0) {
        itens.push({
            key: "pecas",
            label: "Aguardando peças",
            value: kpis.aguardandoPecas,
            icon: Package,
            tone: "warning",
            href: "/os?status=WaitingParts",
        });
    }

    if (kpis.faturamentoDia !== null) {
        itens.push({
            key: "faturamento",
            label: "Faturamento do dia",
            value: formatMoney(kpis.faturamentoDia),
            hint: kpis.aReceber !== null ? `a receber ${formatMoney(kpis.aReceber)}` : undefined,
            icon: Wallet01,
            tone: "brand",
            href: "/financeiro",
        });
    }

    return itens;
}
