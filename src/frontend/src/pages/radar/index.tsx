// /radar · Radar · Dono, Gerente, Recepção, Comercial, Mecânico, Auxiliar (TELAS §3.11 e §5; API §14).
//
// É A TELA DESTAQUE DO SISTEMA. O que ela precisa entregar, em ordem de importância:
//
//   1. UMA SUGESTÃO POR TELA, no gesto que todo mundo conhece. No celular ela é tela cheia (a barra
//      inferior do app já se esconde em `/radar`, pela lista de rotas de tela cheia da fundação).
//   2. DECIDIR EM UM TOQUE. Pular e Match são alvos grandes e distantes um do outro; adiar, "não se
//      aplica" e "ver veículo" ficam numa linha menor, porque são menos frequentes.
//   3. NUNCA MANDAR MENSAGEM SEM ALGUÉM LER. O Match abre a prévia editável; o envio é o último passo.
//   4. NUNCA FICAR EM BRANCO. Carregando, primeira vez, fila esgotada, erro, IA fora do ar, WhatsApp
//      desconectado e offline têm cada um o seu estado — nenhum deles é uma tela vazia.
//
// O degradê do Radar entra como ACENTO: cabeçalho do deck, headline do cartão, botão de Match e
// borda do cartão em foco. O corpo fica em tokens semânticos, porque isto é lido no sol do pátio.
import { useCallback, useEffect, useMemo, useRef, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ChevronUp, Eye, HelpCircle, List, MagicWand01, RefreshCw01, Rows01, XClose } from "@untitledui/icons";
import { useNavigate, useSearchParams } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { MatchSheet } from "@/components/features/radar/match-sheet";
import { NotApplicableSheet } from "@/components/features/radar/not-applicable-sheet";
import { RadarCard } from "@/components/features/radar/radar-card";
import { RadarFocusModal } from "@/components/features/radar/radar-focus-modal";
import { RadarListMode } from "@/components/features/radar/radar-list-mode";
import { RadarSidePanel } from "@/components/features/radar/radar-side-panel";
import { ReelsDeck, usePrefersReducedMotion } from "@/components/features/radar/reels-deck";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { errorMessage } from "@/lib/api";
import { ApiError } from "@/lib/api/client";
import type { CartaoDoRadar, MatchRequest, NaoSeAplicaRequest, RadarFiltro } from "@/lib/api/radar";
import { radarApi, radarKeys } from "@/lib/api/radar";
import type { RadarPriority } from "@/lib/api/types";
import { RADAR_PRIORITIES } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { radarPriorityLabel } from "@/lib/labels/base";
import { RADAR_SHORTCUTS, RADAR_SIGNAL_CODES, RADAR_SNOOZE_DAYS, RADAR_TEXTS, type RadarTone, radarSignalLabel, radarSnoozeLabel } from "@/lib/labels/radar";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

/** Preferência de modo lista: por usuário, no navegador (TELAS §5.7). */
const CHAVE_DO_MODO = "mare_radar_modo";

/** Espera antes de mandar as exibições em lote (um POST por cartão rolado gastaria 4G do pátio). */
const INTERVALO_DO_LOTE_MS = 4000;

/** Quanto tempo o cartão mostra "Enviado · OS #1234" antes de o deck avançar (TELAS §5.4 passo 3). */
const PAUSA_DO_SUCESSO_MS = 600;

export default function RadarPage() {
    const { tenant, can } = useAuth();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const [params, setParams] = useSearchParams();
    const reduzirMovimento = usePrefersReducedMotion();

    const [modoLista, setModoLista] = useState(() => {
        try {
            return localStorage.getItem(CHAVE_DO_MODO) === "lista";
        } catch {
            return false;
        }
    });

    const prioridade = (RADAR_PRIORITIES as readonly string[]).includes(params.get("prioridade") ?? "") ? (params.get("prioridade") as RadarPriority) : null;
    const sinal = RADAR_SIGNAL_CODES.includes(params.get("sinal") ?? "") ? params.get("sinal") : null;
    const incluirPuladas = params.get("puladas") === "true";

    const filtro = useMemo<RadarFiltro>(() => ({ prioridade, sinal, incluirPuladas, limite: 10 }), [prioridade, sinal, incluirPuladas]);

    const [ativo, setAtivo] = useState(0);
    const [matchDe, setMatchDe] = useState<CartaoDoRadar | null>(null);
    const [naoSeAplicaDe, setNaoSeAplicaDe] = useState<CartaoDoRadar | null>(null);
    const [adiarDe, setAdiarDe] = useState<CartaoDoRadar | null>(null);
    // Cartão em FOCO (clique no cartão ou no "Ver mais"): o mesmo cartão, com a descrição inteira
    // e os chips/tarjas nas laterais. Ver `radar-focus-modal.tsx`.
    const [focoDe, setFocoDe] = useState<CartaoDoRadar | null>(null);
    const [atalhosAbertos, setAtalhosAbertos] = useState(false);
    const [sucessoPorId, setSucessoPorId] = useState<Record<string, string>>({});

    const fila = useQuery({
        queryKey: radarKeys.fila(tenant?.id, filtro),
        queryFn: () => radarApi.fila(filtro),
        enabled: !!tenant?.id,
        // A fila muda por lote (03:00) e por refil; 60 s evita recarregar a cada troca de aba.
        staleTime: 60_000,
    });

    const cartoes = fila.data?.items ?? [];
    const cartaoAtivo = cartoes[Math.min(ativo, Math.max(cartoes.length - 1, 0))] ?? null;

    // Mantém o índice dentro da lista quando ela encolhe (depois de pular ou dar match).
    useEffect(() => {
        if (ativo > cartoes.length - 1) setAtivo(Math.max(cartoes.length - 1, 0));
    }, [cartoes.length, ativo]);

    // ── Exibições em lote ───────────────────────────────────────────────────
    const pendentes = useRef(new Map<string, number>());

    const registrarExibicao = useCallback((id: string) => {
        pendentes.current.set(id, (pendentes.current.get(id) ?? 0) + 1);
    }, []);

    useEffect(() => {
        const timer = setInterval(() => {
            if (pendentes.current.size === 0) return;
            const lote = [...pendentes.current.entries()];
            pendentes.current.clear();
            // Falha de contador não merece toast: é estatística, não trabalho de ninguém.
            for (const [id, vezes] of lote) void radarApi.exibida(id, vezes).catch(() => {});
        }, INTERVALO_DO_LOTE_MS);
        return () => clearInterval(timer);
    }, []);

    // ── Prévia e Match ─────────────────────────────────────────────────────
    const previa = useQuery({
        queryKey: radarKeys.previa(tenant?.id, matchDe?.id ?? ""),
        queryFn: () => radarApi.previa(matchDe!.id),
        enabled: !!matchDe?.id,
        staleTime: 30_000,
    });

    const detalhe = useQuery({
        queryKey: radarKeys.detalhe(tenant?.id, cartaoAtivo?.id ?? ""),
        queryFn: () => radarApi.detalhe(cartaoAtivo!.id),
        // Só o desktop tem painel lateral: no celular não se gasta requisição com ele.
        enabled: !!cartaoAtivo?.id && !modoLista,
        staleTime: 60_000,
    });

    const invalidarFila = () => queryClient.invalidateQueries({ queryKey: radarKeys.todas(tenant?.id) });

    const match = useMutation({
        mutationFn: ({ id, corpo }: { id: string; corpo: MatchRequest }) => radarApi.match(id, corpo),
        onSuccess: (resposta, { id }) => {
            const cartao = cartoes.find((c) => c.id === id);
            const nome = cartao?.cliente?.primeiroNome ?? "o cliente";
            const texto = resposta.outbox ? `Enviado para ${nome} · OS #${resposta.os.numero} em Contato` : `OS #${resposta.os.numero} aberta em Contato`;

            setSucessoPorId((atual) => ({ ...atual, [id]: texto }));
            setMatchDe(null);

            notify.success(texto, "Abrir OS");
            if (resposta.avisos.includes("sem_consentimento")) notify.warning("Mensagem não enviada", "O cliente não autorizou mensagens de marketing.");

            // Deixa o cartão mostrar o sucesso antes de a fila se refazer sem ele.
            window.setTimeout(() => {
                setSucessoPorId((atual) => {
                    const copia = { ...atual };
                    delete copia[id];
                    return copia;
                });
                void invalidarFila();
            }, PAUSA_DO_SUCESSO_MS);
        },
        onError: (erro) => {
            const api = erro instanceof ApiError ? erro : null;
            const osNumero = api?.data?.osNumero;
            notify.warning(errorMessage(erro), osNumero ? `Abra a OS #${osNumero}.` : "Tente de novo.");
            if (api?.code === "sugestao_invalida") void invalidarFila();
        },
    });

    const regenerar = useMutation({
        mutationFn: ({ id, tom, mensagemAtual }: { id: string; tom: RadarTone; mensagemAtual: string }) => radarApi.regenerar(id, tom, mensagemAtual),
    });

    const pular = useMutation({
        mutationFn: (id: string) => radarApi.pular(id),
        onSuccess: (_resposta, id) => {
            notify.success("Sugestão pulada", "Desfazer");
            desfazer.current = id;
            void invalidarFila();
        },
        onError: (erro) => notify.warning(errorMessage(erro)),
    });

    const adiar = useMutation({
        mutationFn: ({ id, dias }: { id: string; dias: number }) => radarApi.adiar(id, dias),
        onSuccess: (_r, { id, dias }) => {
            setAdiarDe(null);
            notify.success(`Adiada por ${radarSnoozeLabel(dias)}`, "Desfazer");
            desfazer.current = id;
            void invalidarFila();
        },
        onError: (erro) => notify.warning(errorMessage(erro)),
    });

    const naoSeAplica = useMutation({
        mutationFn: ({ id, corpo }: { id: string; corpo: NaoSeAplicaRequest }) => radarApi.naoSeAplica(id, corpo),
        onSuccess: (resposta, { id, corpo }) => {
            setNaoSeAplicaDe(null);
            notify.success("Marcada como não se aplica", "Desfazer");
            desfazer.current = id;

            if (resposta.sinaisParaRevisar?.length)
                notify.warning("Regra do Radar para revisar", `${radarSignalLabel(resposta.sinaisParaRevisar[0])} foi marcada três vezes seguidas.`);

            if (corpo.motivo === "WrongData") {
                const cartao = cartoes.find((c) => c.id === id);
                if (cartao?.veiculo) navigate(`/veiculos/${cartao.veiculo.id}`);
            }

            void invalidarFila();
        },
        onError: (erro) => notify.warning(errorMessage(erro)),
    });

    /** Última decisão desfazível (o toast do sistema não carrega ação; o botão fica no cabeçalho). */
    const desfazer = useRef<string | null>(null);

    const desfazerUltima = useMutation({
        mutationFn: (id: string) => radarApi.desfazer(id),
        onSuccess: () => {
            desfazer.current = null;
            notify.success("Decisão desfeita");
            void invalidarFila();
        },
        onError: (erro) => notify.warning(errorMessage(erro), "O prazo para desfazer pode ter passado."),
    });

    const gerar = useMutation({
        mutationFn: () => radarApi.gerar(),
        onSuccess: (resposta) => {
            notify.success(
                resposta.geradas > 0 ? `${resposta.geradas} sugestões novas` : "Nada novo para sugerir agora",
                `Restam ${resposta.limiteRestanteHoje} gerações hoje.`,
            );
            void invalidarFila();
        },
        onError: (erro) => notify.warning(errorMessage(erro)),
    });

    // ── Atalhos de teclado (desktop) ───────────────────────────────────────
    useEffect(() => {
        const digitando = (alvo: EventTarget | null) => {
            const el = alvo as HTMLElement | null;
            if (!el) return false;
            return el.tagName === "INPUT" || el.tagName === "TEXTAREA" || el.tagName === "SELECT" || el.isContentEditable;
        };

        const ouvir = (evento: KeyboardEvent) => {
            if (evento.ctrlKey || evento.metaKey || evento.altKey || digitando(evento.target)) return;
            if (matchDe || naoSeAplicaDe || adiarDe) return;

            const atual = cartoes[ativo];
            switch (evento.key) {
                case "ArrowDown":
                case "j":
                case "J":
                    evento.preventDefault();
                    setAtivo((i) => Math.min(i + 1, cartoes.length - 1));
                    break;
                case "ArrowUp":
                case "k":
                case "K":
                    evento.preventDefault();
                    setAtivo((i) => Math.max(i - 1, 0));
                    break;
                case "Enter":
                case "m":
                case "M":
                    if (atual && can("radar.match")) setMatchDe(atual);
                    break;
                case "s":
                case "S":
                    if (atual) pular.mutate(atual.id);
                    break;
                case "a":
                case "A":
                    if (atual) setAdiarDe(atual);
                    break;
                case "x":
                case "X":
                    if (atual) setNaoSeAplicaDe(atual);
                    break;
                case "?":
                    setAtalhosAbertos(true);
                    break;
                case "Escape":
                    navigate(-1);
                    break;
                default:
                    break;
            }
        };

        window.addEventListener("keydown", ouvir);
        return () => window.removeEventListener("keydown", ouvir);
    }, [ativo, cartoes, matchDe, naoSeAplicaDe, adiarDe, can, navigate, pular]);

    const trocarModo = (lista: boolean) => {
        setModoLista(lista);
        try {
            localStorage.setItem(CHAVE_DO_MODO, lista ? "lista" : "deck");
        } catch {
            // Armazenamento bloqueado: a preferência vale só nesta sessão.
        }
    };

    const trocarFiltro = (chave: string, valor: string | null) => {
        const novos = new URLSearchParams(params);
        if (valor) novos.set(chave, valor);
        else novos.delete(chave);
        setParams(novos, { replace: true });
        setAtivo(0);
    };

    const abrirOs = (osId: string) => navigate(`/os/${osId}`);
    const verVeiculo = (cartao: CartaoDoRadar) => cartao.veiculo && navigate(`/veiculos/${cartao.veiculo.id}`);

    // ── Estados ────────────────────────────────────────────────────────────
    if (fila.isError) {
        return (
            <div className="flex h-dvh items-center justify-center p-6">
                <ErrorState title={RADAR_TEXTS.erroTitulo} description={errorMessage(fila.error)} onRetry={() => fila.refetch()} />
            </div>
        );
    }

    // `!fila.data` e não só `isLoading`: com a consulta DESLIGADA (sessão ainda carregando, sem
    // tenant) o TanStack não está "carregando" e `data` é undefined. Ler `dados.totalHoje` ali
    // derrubaria a tela inteira — é exatamente a classe de defeito que faz uma página subir em branco.
    if (fila.isLoading || !fila.data) {
        return (
            <div className="flex h-dvh flex-col gap-4 bg-primary p-4">
                <SkeletonCard media="top" lines={3} chips={2} buttons={2} className="flex-1" />
            </div>
        );
    }

    const dados = fila.data;
    const temFiltro = !!prioridade || !!sinal || incluirPuladas;

    const cabecalho = (
        <header className="relative z-10 flex items-center gap-2 px-3 pt-[max(0.5rem,env(safe-area-inset-top))] pb-2">
            {/* O cabeçalho do deck é uma das superfícies que usam o degradê (como acento, translúcido). */}
            <div className="absolute inset-0 -z-10 bg-radar-soft" aria-hidden="true" />

            <Button color="tertiary" size="lg" className="min-h-11 min-w-11" iconLeading={XClose} aria-label="Sair do Radar" onClick={() => navigate("/")} />

            <div className="min-w-0 flex-1 text-center">
                <p className="text-sm font-semibold text-primary">
                    {cartoes.length > 0 ? `${Math.min(ativo + 1, cartoes.length)} de ${dados.totalHoje}` : `${dados.totalHoje} na fila`}
                    {dados.matchesHoje > 0 && <span className="font-normal text-tertiary"> · {dados.matchesHoje} matches hoje</span>}
                </p>
                {incluirPuladas && <p className="text-xs text-tertiary">Mostrando as que você pulou</p>}
            </div>

            {desfazer.current && (
                <Button
                    color="tertiary"
                    size="sm"
                    className="min-h-11"
                    iconLeading={RefreshCw01}
                    isLoading={desfazerUltima.isPending}
                    onClick={() => desfazer.current && desfazerUltima.mutate(desfazer.current)}
                >
                    Desfazer
                </Button>
            )}

            <Button color="tertiary" size="sm" className="min-h-11" iconLeading={modoLista ? Rows01 : List} onClick={() => trocarModo(!modoLista)}>
                {modoLista ? "Deck" : "Lista"}
            </Button>

            {/* ── Marca de "dá para deslizar", só no celular ──────────────────────────────
                O deck ocupa a tela inteira e não tem borda nem barra de rolagem (o encaixe esconde),
                então nada na tela diz que existe um próximo cartão. Quem nunca viu fica olhando o
                primeiro e vai embora achando que a fila tem um item.

                A alça é permanente e discreta: é a mesma marca que toda gaveta de celular usa para
                dizer "esta superfície se arrasta", então não precisa ser explicada. A seta e a
                palavra só aparecem no PRIMEIRO cartão: depois que a pessoa deslizou uma vez, ela já
                sabe, e dica que continua pedindo atenção depois de cumprida vira estorvo.

                `pointer-events-none` porque isto fica POR CIMA da área de rolagem: sem isso o dedo
                que começasse o gesto em cima da alça não arrastaria nada. */}
            {!modoLista && cartoes.length > 1 && (
                <div aria-hidden="true" className="pointer-events-none absolute inset-x-0 -bottom-6 flex flex-col items-center gap-0.5 lg:hidden">
                    <span className="h-1 w-10 rounded-full bg-radar opacity-70" />
                    {ativo === 0 && (
                        <span className="flex flex-col items-center gap-0.5 text-quaternary">
                            <ChevronUp className={cx("size-3.5", !reduzirMovimento && "animate-bounce")} />
                            <span className="text-[10px] font-medium tracking-wide uppercase">deslize</span>
                        </span>
                    )}
                </div>
            )}
        </header>
    );

    const banners = (
        <div className="flex flex-col gap-1 px-3">
            {!dados.whatsappConectado && <Banner texto={RADAR_TEXTS.semWhatsapp} />}
            {!dados.iaDisponivel && <Banner texto={RADAR_TEXTS.semIa} />}
        </div>
    );

    const vazio = (
        <EmptyState
            icon={MagicWand01}
            title={dados.totalHoje === 0 && !temFiltro ? RADAR_TEXTS.vazioTitulo : "Nada com estes filtros"}
            description={dados.totalHoje === 0 && !temFiltro ? RADAR_TEXTS.vazioDescricao : "Limpe os filtros para ver a fila inteira."}
            action={
                temFiltro
                    ? { label: "Limpar filtros", onClick: () => setParams(new URLSearchParams(), { replace: true }) }
                    : can("radar.gerar_mais")
                      ? { label: "Gerar mais sugestões agora", onClick: () => gerar.mutate(), icon: MagicWand01 }
                      : undefined
            }
            secondary={
                dados.puladasHoje > 0 && !incluirPuladas
                    ? { label: `Ver as ${dados.puladasHoje} que pulei`, onClick: () => trocarFiltro("puladas", "true") }
                    : incluirPuladas
                      ? { label: "Voltar para a fila", onClick: () => trocarFiltro("puladas", null) }
                      : undefined
            }
        />
    );

    const sheets = (
        <>
            <RadarFocusModal
                cartao={focoDe}
                enviando={match.isPending && matchDe?.id === focoDe?.id}
                onClose={() => setFocoDe(null)}
                onMatch={() => focoDe && setMatchDe(focoDe)}
                onPular={() => focoDe && pular.mutate(focoDe.id)}
                onAdiar={() => focoDe && setAdiarDe(focoDe)}
                onNaoSeAplica={() => focoDe && setNaoSeAplicaDe(focoDe)}
                onVerVeiculo={() => focoDe && verVeiculo(focoDe)}
                onAbrirOs={abrirOs}
            />
            {matchDe && (
                <MatchSheet
                    open
                    cartao={matchDe}
                    previa={previa.data ?? null}
                    carregando={previa.isLoading}
                    enviando={match.isPending}
                    regenerando={regenerar.isPending}
                    whatsappConectado={dados.whatsappConectado}
                    onClose={() => setMatchDe(null)}
                    onEnviar={(corpo) => match.mutate({ id: matchDe.id, corpo })}
                    onRegenerar={async (tom, mensagemAtual) => {
                        const resposta = await regenerar.mutateAsync({ id: matchDe.id, tom, mensagemAtual }).catch(() => null);
                        if (!resposta?.ok) {
                            notify.warning(resposta?.aviso ?? "Não deu para regenerar agora");
                            return null;
                        }
                        return resposta.messagePreview;
                    }}
                    onAbrirOs={abrirOs}
                />
            )}

            {naoSeAplicaDe && (
                <NotApplicableSheet
                    open
                    cartao={naoSeAplicaDe}
                    salvando={naoSeAplica.isPending}
                    onClose={() => setNaoSeAplicaDe(null)}
                    onConfirmar={(corpo) => naoSeAplica.mutate({ id: naoSeAplicaDe.id, corpo })}
                />
            )}

            {adiarDe && (
                <BottomSheet
                    open
                    onClose={() => setAdiarDe(null)}
                    title="Adiar sugestão"
                    description="Ela sai do Radar de todos e volta quando o prazo vencer, se ainda fizer sentido."
                >
                    <div className="flex flex-col gap-2 pb-4">
                        {RADAR_SNOOZE_DAYS.map((dias) => (
                            <Button
                                key={dias}
                                color="secondary"
                                size="xl"
                                className="min-h-14 justify-start"
                                isLoading={adiar.isPending}
                                onClick={() => adiar.mutate({ id: adiarDe.id, dias })}
                            >
                                {radarSnoozeLabel(dias)} ({dias} dias)
                            </Button>
                        ))}
                    </div>
                </BottomSheet>
            )}

            <BottomSheet open={atalhosAbertos} onClose={() => setAtalhosAbertos(false)} title="Atalhos do Radar">
                <dl className="flex flex-col gap-2 pb-4">
                    {RADAR_SHORTCUTS.map((atalho) => (
                        <div key={atalho.keys} className="flex items-center justify-between gap-4">
                            <dt className="text-sm text-secondary">{atalho.label}</dt>
                            <dd>
                                <kbd className="rounded-md bg-secondary px-2 py-1 font-mono text-xs text-tertiary ring-1 ring-secondary ring-inset">
                                    {atalho.keys}
                                </kbd>
                            </dd>
                        </div>
                    ))}
                </dl>
            </BottomSheet>
        </>
    );

    // ── Modo lista ─────────────────────────────────────────────────────────
    if (modoLista) {
        return (
            <div className="flex min-h-dvh flex-col gap-4 bg-page pb-8">
                {cabecalho}
                {banners}

                <div className="flex flex-col gap-4 px-4 lg:px-8">
                    <header className="flex flex-col gap-1">
                        <h1 className="text-display-xs font-semibold text-primary">
                            <span className="text-radar">Radar</span>
                        </h1>
                        <p className="text-md text-tertiary">{RADAR_TEXTS.subtitulo}</p>
                    </header>

                    <Filtros prioridade={prioridade} sinal={sinal} onTrocar={trocarFiltro} />

                    {cartoes.length === 0 ? (
                        vazio
                    ) : (
                        <RadarListMode
                            cartoes={cartoes}
                            enviandoId={match.isPending ? (matchDe?.id ?? null) : null}
                            sucessoPorId={sucessoPorId}
                            onMatch={setMatchDe}
                            onPular={(c) => pular.mutate(c.id)}
                            onAdiar={setAdiarDe}
                            onNaoSeAplica={setNaoSeAplicaDe}
                            onVerVeiculo={verVeiculo}
                            onAbrirOs={abrirOs}
                            onAbrirFoco={setFocoDe}
                        />
                    )}
                </div>

                {sheets}
            </div>
        );
    }

    // ── Deck ───────────────────────────────────────────────────────────────
    return (
        <div className="flex h-dvh overflow-hidden bg-primary">
            {/* Painel de filtros (só desktop, TELAS §5.1) */}
            <aside className="hidden w-60 shrink-0 flex-col gap-4 border-r border-secondary p-4 lg:flex">
                <h1 className="text-lg font-semibold">
                    <span className="text-radar">Radar</span>
                </h1>

                <Filtros prioridade={prioridade} sinal={sinal} onTrocar={trocarFiltro} empilhado />

                <dl className="flex flex-col gap-1.5 rounded-xl bg-secondary p-3 text-sm">
                    <Contador rotulo="Na fila" valor={dados.totalHoje} />
                    <Contador rotulo="Vistas hoje" valor={dados.vistosHoje} />
                    <Contador rotulo="Matches hoje" valor={dados.matchesHoje} />
                    <Contador rotulo="Que eu pulei" valor={dados.puladasHoje} />
                </dl>

                {dados.puladasHoje > 0 && (
                    <Button
                        color="secondary"
                        size="sm"
                        className="min-h-11"
                        iconLeading={Eye}
                        onClick={() => trocarFiltro("puladas", incluirPuladas ? null : "true")}
                    >
                        {incluirPuladas ? "Voltar para a fila" : "Ver as que pulei"}
                    </Button>
                )}

                {can("radar.gerar_mais") && (
                    <Button
                        color="secondary"
                        size="sm"
                        className="min-h-11"
                        iconLeading={MagicWand01}
                        isLoading={gerar.isPending}
                        onClick={() => gerar.mutate()}
                    >
                        Gerar mais agora
                    </Button>
                )}

                <div className="mt-auto flex flex-col gap-2">
                    <Button color="link-gray" size="sm" iconLeading={HelpCircle} onClick={() => setAtalhosAbertos(true)}>
                        Atalhos do teclado
                    </Button>
                    <Button color="link-gray" size="sm" iconLeading={List} onClick={() => trocarModo(true)}>
                        Ver como lista
                    </Button>
                </div>
            </aside>

            {/* Palco do deck */}
            <div className="flex min-w-0 flex-1 flex-col">
                {cabecalho}
                {banners}

                {cartoes.length === 0 ? (
                    <div className="flex flex-1 items-center justify-center p-6">{vazio}</div>
                ) : (
                    <div className="min-h-0 flex-1">
                        <ReelsDeck
                            cartoes={cartoes}
                            ativo={ativo}
                            onAtivoChange={setAtivo}
                            onExibido={registrarExibicao}
                            rodape={<div className="w-full max-w-100">{vazio}</div>}
                        >
                            {(cartao, indice) => (
                                <div className={cx("flex h-dvh items-center justify-center lg:h-full lg:px-6 lg:py-4", reduzirMovimento && "h-auto")}>
                                    <div className="w-full lg:max-w-120">
                                        <RadarCard
                                            cartao={cartao}
                                            ativo={indice === ativo}
                                            enviando={match.isPending && matchDe?.id === cartao.id}
                                            sucesso={sucessoPorId[cartao.id] ?? null}
                                            onMatch={() => setMatchDe(cartao)}
                                            onPular={() => pular.mutate(cartao.id)}
                                            onAdiar={() => setAdiarDe(cartao)}
                                            onNaoSeAplica={() => setNaoSeAplicaDe(cartao)}
                                            onVerVeiculo={() => verVeiculo(cartao)}
                                            onAbrirOs={abrirOs}
                                            onAbrirFoco={() => setFocoDe(cartao)}
                                        />
                                    </div>
                                </div>
                            )}
                        </ReelsDeck>
                    </div>
                )}
            </div>

            {/* Painel lateral do veículo (só desktop) */}
            {cartaoAtivo && (
                <RadarSidePanel
                    cartao={cartaoAtivo}
                    detalhe={detalhe.data ?? null}
                    carregando={detalhe.isLoading}
                    onAbrirOs={abrirOs}
                    onVerVeiculo={() => verVeiculo(cartaoAtivo)}
                    className="hidden xl:flex"
                />
            )}

            {sheets}
        </div>
    );
}

/** Filtros de prioridade e tipo de sinal (API §14: `?prioridade=` e `?sinal=`). */
function Filtros({
    prioridade,
    sinal,
    onTrocar,
    empilhado,
}: {
    prioridade: RadarPriority | null;
    sinal: string | null;
    onTrocar: (chave: string, valor: string | null) => void;
    empilhado?: boolean;
}) {
    return (
        // `linha-de-filtros` dá 44 px a todo controle da linha (CONTEXTO §5.4) — sem min-h solto.
        <div className={cx("linha-de-filtros flex gap-2", empilhado ? "flex-col" : "flex-wrap items-end")}>
            <Select
                label="Prioridade"
                placeholder="Todas"
                size="sm"
                className={empilhado ? "w-full" : "w-40"}
                options={[{ id: "", label: "Todas" }, ...RADAR_PRIORITIES.map((p) => ({ id: p, label: radarPriorityLabel(p) }))]}
                value={prioridade ?? ""}
                onChange={(valor) => onTrocar("prioridade", valor || null)}
            />

            <Select
                label="Tipo de sinal"
                placeholder="Todos"
                size="sm"
                className={empilhado ? "w-full" : "w-56"}
                options={[{ id: "", label: "Todos" }, ...RADAR_SIGNAL_CODES.map((codigo) => ({ id: codigo, label: radarSignalLabel(codigo) }))]}
                value={sinal ?? ""}
                onChange={(valor) => onTrocar("sinal", valor || null)}
            />
        </div>
    );
}

function Contador({ rotulo, valor }: { rotulo: string; valor: number }) {
    return (
        <div className="flex items-center justify-between gap-2">
            <dt className="text-tertiary">{rotulo}</dt>
            <dd className="font-semibold text-primary">{valor}</dd>
        </div>
    );
}

function Banner({ texto }: { texto: string }) {
    return <p className="ring-warning_subtle rounded-lg bg-warning-primary px-3 py-2 text-xs text-warning-primary ring-1 ring-inset">{texto}</p>;
}
