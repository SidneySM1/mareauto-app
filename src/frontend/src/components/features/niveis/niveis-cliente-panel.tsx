// Aba "Cliente" da tela de Níveis: a escada (NIVEIS §1), a marca Cliente+ em bloco separado (§2) e
// a simulação antes de salvar (§5.7).
//
// Como a gravação funciona, e por quê: são DOIS `PUT` (`/cliente/degraus` e `/cliente/vip`, API
// §25.1) e um botão só de "Salvar". O botão manda apenas o lado que mudou — mexer no nome de um
// degrau não reescreve a marca, e vice-versa. Cada `PUT` devolve a configuração inteira, então o
// cache é atualizado com a resposta e o formulário segue o servidor.
//
// A simulação é limpa a cada mudança na régua: número de simulação velho ao lado de régua nova é
// pior do que nenhum número.
import { useCallback, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle } from "@untitledui/icons";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { ApiError, errorMessage } from "@/lib/api";
import {
    type ClienteConfig,
    type DegrausBody,
    type Simulacao,
    type SimularBody,
    type VipBody,
    beneficiosParaApi,
    moduloDesligado,
    niveisApi,
    niveisKeys,
    resolverBeneficios,
} from "@/lib/api/niveis";
import { useAuth } from "@/lib/auth";
import { NIV_BENEFICIO_ROTULOS, NIV_DESLIGADO_TEXTO, NIV_DESLIGADO_TITULO } from "@/lib/labels/niveis";
import { notify } from "@/lib/notify";
import { BeneficiosEfetivos } from "./beneficios-efetivos";
import { type DegrauEmEdicao, EscadaDoCliente } from "./escada-do-cliente";
import { MarcaVip, type VipEmEdicao } from "./marca-vip";
import { BarraDeSalvar, Secao } from "./secao";
import { BotaoDeSimular, ResultadoDaSimulacao } from "./simulacao";

interface Formulario {
    degraus: DegrauEmEdicao[];
    vip: VipEmEdicao;
}

function doServidor(config: ClienteConfig): Formulario {
    return {
        degraus: config.degraus.map((d, indice) => ({
            id: d.id || null,
            chave: d.id || `servidor-${indice}`,
            nome: d.nome,
            cor: d.cor,
            regras: d.regras,
            beneficios: d.beneficios,
            ativo: d.ativo,
            clientes: d.clientes,
            carenciaDias: d.carenciaDias,
        })),
        vip: {
            ligado: config.vip.ligado,
            nome: config.vip.nome,
            cor: config.vip.cor,
            automaticoLigado: config.vip.automaticoLigado,
            regras: config.vip.regras,
            beneficios: config.vip.beneficios,
            carenciaDias: config.vip.carenciaDias,
            avisarCliente: config.vip.avisarCliente,
        },
    };
}

/** A ORDEM É A POSIÇÃO NA LISTA: `ordem` é calculado aqui, nunca digitado. */
function corpoDosDegraus(degraus: DegrauEmEdicao[]): DegrausBody {
    return {
        degraus: degraus.map((d, indice) => ({
            id: d.id,
            nome: d.nome.trim(),
            ordem: indice + 1,
            cor: d.cor,
            // O degrau base não tem regra, e manda `null` mesmo que alguém tenha deixado algo lá.
            regras: indice === 0 ? null : d.regras,
            beneficios: beneficiosParaApi(d.beneficios),
            ativo: indice === 0 ? true : d.ativo,
            // A tela não edita a carência por degrau: devolve a que veio, para o PUT da escada
            // inteira não zerar o que já estava configurado.
            carenciaDias: d.carenciaDias,
        })),
    };
}

function corpoDoVip(vip: VipEmEdicao): VipBody {
    return {
        ligado: vip.ligado,
        nome: vip.nome.trim() || "Cliente+",
        cor: vip.cor,
        automaticoLigado: vip.automaticoLigado,
        // Automático desligado manda a condição como está: desligar não apaga o que a oficina
        // escreveu, senão religar obrigaria a escrever tudo de novo.
        regras: vip.regras,
        beneficios: beneficiosParaApi(vip.beneficios),
        carenciaDias: vip.carenciaDias,
        avisarCliente: vip.avisarCliente,
    };
}

export interface NiveisClientePanelProps {
    podeEditar: boolean;
    podeMarcarNaMao: boolean;
}

export function NiveisClientePanel({ podeEditar, podeMarcarNaMao }: NiveisClientePanelProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();

    const consulta = useQuery({
        queryKey: niveisKeys.clienteConfig(tenantId),
        queryFn: () => niveisApi.clienteConfig(),
        retry: false,
    });

    const [simulacao, setSimulacao] = useState<Simulacao | null>(null);
    const [erroDeSimulacao, setErroDeSimulacao] = useState<unknown>(null);
    const [erroDeGravacao, setErroDeGravacao] = useState<unknown>(null);

    const dados = consulta.data;

    // ── Estado do formulário SEM `useEffect` ─────────────────────────────
    //
    // O formulário nasce da resposta do servidor, e a edição local é guardada JUNTO com a resposta
    // de onde ela saiu (`origem`). Resposta nova — depois de salvar, de um refetch ou de outra aba
    // do navegador — descarta a edição velha sozinha, sem efeito e sem comparação de campo a campo.
    //
    // Por que não `useEffect(() => setForm(doServidor(dados)), [dados])`, que é o reflexo: efeito não
    // roda no primeiro render. O primeiro render seria SEMPRE o skeleton (um pisca na tela da
    // oficina), e num render de servidor — que é como o teste desta tela funciona, sem DOM nesta
    // base — o formulário NUNCA apareceria. O teste de render pegou exatamente isso.
    const base = useMemo(() => (dados ? doServidor(dados) : null), [dados]);
    const [editado, setEditado] = useState<{ origem: ClienteConfig; form: Formulario } | null>(null);
    const form = editado && editado.origem === dados ? editado.form : base;

    /** Toda mudança na régua invalida a simulação na tela. */
    const mudar = useCallback(
        (mudanca: Partial<Formulario>) => {
            if (!dados || !form) return;
            setEditado({ origem: dados, form: { ...form, ...mudanca } });
            setSimulacao(null);
            setErroDeSimulacao(null);
            setErroDeGravacao(null);
        },
        [dados, form],
    );

    const aplicarResposta = useCallback(
        (config: ClienteConfig) => {
            // `setQueryData` troca a `origem` da edição, e o formulário volta a seguir o servidor.
            queryClient.setQueryData(niveisKeys.clienteConfig(tenantId), config);
            setEditado(null);
        },
        [queryClient, tenantId],
    );

    const salvar = useMutation({
        mutationFn: async ({ degraus, vip }: { degraus: DegrausBody | null; vip: VipBody | null }) => {
            let ultima: ClienteConfig | null = null;
            // A escada primeiro: a marca pode depender de degrau novo existir (o backend valida o
            // conjunto), e a ordem inversa deixaria a resposta da marca com a escada antiga.
            if (degraus) ultima = await niveisApi.salvarDegraus(degraus);
            if (vip) ultima = await niveisApi.salvarVip(vip);
            return ultima;
        },
        onSuccess: (config) => {
            if (config) aplicarResposta(config);
            setErroDeGravacao(null);
            notify.success("Régua dos níveis salva", "O próximo cálculo já usa estas regras.");
        },
        onError: (erro) => {
            setErroDeGravacao(erro);
            notify.error("Não deu para salvar", errorMessage(erro, "Confira os nomes e as condições."));
        },
    });

    const simular = useMutation({
        // O corpo vem como variável da mutação (e não do fechamento): o que é simulado é o que
        // estava na tela no momento do clique, sem depender de qual render criou a função.
        mutationFn: (body: SimularBody) => niveisApi.simular(body),
        onSuccess: (resultado) => {
            setSimulacao(resultado);
            setErroDeSimulacao(null);
        },
        onError: (erro) => {
            setSimulacao(null);
            setErroDeSimulacao(erro);
        },
    });

    const recalcular = useMutation({
        mutationFn: () => niveisApi.recalcular(),
        onSuccess: async () => {
            notify.success("Recálculo pedido", "Os níveis são recalculados agora, sem esperar as 02:00.");
            await queryClient.invalidateQueries({ queryKey: niveisKeys.todos(tenantId) });
        },
        onError: (erro) => notify.warning("Não deu para recalcular agora", errorMessage(erro)),
    });

    // ── Estados de carga e de módulo desligado ───────────────────────────
    if (consulta.isPending) return <SkeletonList count={3} variant="row" />;

    if (consulta.isError) {
        // Módulo desligado não é erro de rede: não tem "tentar de novo", tem "ligue em Configurações".
        if (moduloDesligado(consulta.error)) return <ErrorState title={NIV_DESLIGADO_TITULO} description={NIV_DESLIGADO_TEXTO} />;
        return <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />;
    }

    if (!dados || !form || !base) return <SkeletonList count={3} variant="row" />;

    const degrausMudaram = JSON.stringify(corpoDosDegraus(form.degraus)) !== JSON.stringify(corpoDosDegraus(base.degraus));
    const vipMudou = JSON.stringify(corpoDoVip(form.vip)) !== JSON.stringify(corpoDoVip(base.vip));
    const sujo = degrausMudaram || vipMudou;

    // O que impede de salvar, dito ANTES de tentar (o PUT recusaria com 400 e a tela já sabe).
    const pendencias: string[] = [];
    if (form.degraus.some((d) => d.nome.trim() === "")) pendencias.push("todo degrau precisa de um nome");
    const nomesRepetidos = form.degraus.map((d) => d.nome.trim().toLowerCase()).filter((nome, indice, todos) => nome !== "" && todos.indexOf(nome) !== indice);
    if (nomesRepetidos.length > 0) pendencias.push("dois degraus com o mesmo nome confundem quem lê o selo");

    // Avisos que NÃO impedem de salvar, mas que a oficina precisa ver.
    const avisos: string[] = [];
    const semRegra = form.degraus.filter((d, indice) => indice > 0 && !d.regras).map((d) => d.nome.trim() || "sem nome");
    if (semRegra.length > 0) avisos.push(`Sem condição, o cálculo não coloca ninguém em: ${semRegra.join(", ")}.`);
    if (form.vip.ligado && form.vip.automaticoLigado && !form.vip.regras)
        avisos.push("O automático da marca está ligado mas sem condição — ninguém vai ser marcado pelo cálculo.");

    const erroDeCampo = erroDeGravacao instanceof ApiError ? Object.values(erroDeGravacao.fields ?? {})[0] : null;

    const topoAtivo = [...form.degraus].reverse().find((d) => d.ativo) ?? form.degraus[0];
    const previa = resolverBeneficios(topoAtivo?.beneficios, form.vip.ligado ? form.vip.beneficios : null, NIV_BENEFICIO_ROTULOS);
    const nomeVip = form.vip.nome.trim() || "Cliente+";
    const totalDeClientes = form.degraus.reduce((total, d) => total + d.clientes, 0);

    return (
        <div className="flex flex-col gap-6">
            {!dados.ligado && (
                <p role="alert" className="flex items-start gap-2 rounded-lg bg-warning-primary px-3 py-2.5 text-sm text-warning-primary">
                    <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                    <span>
                        O lado do cliente está desligado (<code>CustomerTiersEnabled</code>). Dá para configurar a régua aqui, mas nenhum selo, desconto ou
                        prioridade por nível é aplicado enquanto ele não for ligado em Configurações › Módulos.
                    </span>
                </p>
            )}

            <Secao
                titulo="A escada do cliente"
                descricao="Os degraus que o cálculo diário distribui, de baixo para cima. O cálculo olha os últimos 12 meses e a queda só acontece depois da carência."
                acao={
                    <p className="text-xs text-tertiary">
                        {dados.calculadoEm ? `Último cálculo: ${new Date(dados.calculadoEm).toLocaleString("pt-BR")}` : "Ainda não calculado"}
                    </p>
                }
            >
                <EscadaDoCliente
                    degraus={form.degraus}
                    metricas={dados.metricas}
                    podeEditar={podeEditar}
                    salvando={salvar.isPending}
                    onChange={(degraus) => mudar({ degraus })}
                />
            </Secao>

            {/* ── A marca, em bloco PRÓPRIO e visualmente separado (NIVEIS §2.5) ── */}
            <Secao
                destaque
                titulo={`${nomeVip} — marca à parte, não é degrau`}
                descricao="Vive fora da escada: tem condição própria, benefícios próprios e convive com qualquer degrau."
            >
                <MarcaVip
                    vip={form.vip}
                    clientes={dados.vip.clientes}
                    metricas={dados.metricas}
                    podeEditar={podeEditar}
                    podeMarcarNaMao={podeMarcarNaMao}
                    salvando={salvar.isPending}
                    onChange={(vip) => mudar({ vip })}
                />
            </Secao>

            {form.vip.ligado && topoAtivo && (
                <Secao
                    titulo="Prévia: quem tem as duas marcas"
                    descricao={`Como fica o benefício de um cliente ${topoAtivo.nome.trim() || "do topo da escada"} que também é ${nomeVip}. Vale o melhor dos dois, benefício por benefício.`}
                >
                    <BeneficiosEfetivos
                        beneficios={previa}
                        nomeVip={nomeVip}
                        textoVazio="Nenhum benefício ligado nos dois lados — o cliente é atendido pelas regras normais da oficina."
                    />
                </Secao>
            )}

            <Secao
                titulo="Simular antes de salvar"
                descricao="Roda a régua que está na tela contra os clientes de verdade, sem gravar nada."
                acao={
                    <BotaoDeSimular
                        onSimular={() => simular.mutate({ degraus: corpoDosDegraus(form.degraus).degraus, vip: corpoDoVip(form.vip) })}
                        simulando={simular.isPending}
                        isDisabled={!podeEditar || pendencias.length > 0}
                    />
                }
            >
                <ResultadoDaSimulacao simulacao={simulacao} erro={erroDeSimulacao} nomeVip={nomeVip} totalDeClientes={totalDeClientes} />
            </Secao>

            <BarraDeSalvar
                solta
                sujo={sujo}
                salvando={salvar.isPending}
                podeEditar={podeEditar}
                rotulo={degrausMudaram && vipMudou ? "Salvar escada e marca" : vipMudou ? `Salvar ${nomeVip}` : "Salvar escada"}
                onDescartar={() => {
                    setEditado(null);
                    setSimulacao(null);
                    setErroDeGravacao(null);
                }}
                onSalvar={() => {
                    if (pendencias.length > 0) {
                        notify.warning("Confira antes de salvar", `${pendencias.join("; ")}.`);
                        return;
                    }
                    salvar.mutate({
                        degraus: degrausMudaram ? corpoDosDegraus(form.degraus) : null,
                        vip: vipMudou ? corpoDoVip(form.vip) : null,
                    });
                }}
                extra={
                    podeEditar ? (
                        <button
                            type="button"
                            className="min-h-11 text-sm font-semibold text-brand-secondary underline-offset-2 outline-focus-ring hover:underline focus-visible:outline-2 disabled:opacity-50"
                            disabled={recalcular.isPending || sujo}
                            onClick={() => recalcular.mutate()}
                        >
                            {recalcular.isPending ? "Recalculando…" : "Recalcular agora"}
                        </button>
                    ) : undefined
                }
                aviso={
                    <AvisoDaBarra
                        pendencias={pendencias}
                        avisos={avisos}
                        erro={erroDeCampo ?? (erroDeGravacao ? errorMessage(erroDeGravacao) : null)}
                        sujo={sujo}
                    />
                }
            />
        </div>
    );
}

function AvisoDaBarra({ pendencias, avisos, erro, sujo }: { pendencias: string[]; avisos: string[]; erro: string | null; sujo: boolean }) {
    return (
        <>
            {erro && (
                <p role="alert" className="rounded-lg bg-error-primary px-3 py-2 text-sm text-error-primary">
                    {erro}
                </p>
            )}
            {pendencias.length > 0 && (
                <p role="alert" className="rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
                    Para salvar, {pendencias.join("; ")}.
                </p>
            )}
            {pendencias.length === 0 &&
                avisos.map((aviso) => (
                    <p key={aviso} className="rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
                        {aviso}
                    </p>
                ))}
            {sujo && pendencias.length === 0 && (
                <p className="text-xs text-tertiary">A régua nova só muda o nível de alguém no próximo cálculo — ou em “Recalcular agora”.</p>
            )}
        </>
    );
}

export default NiveisClientePanel;
