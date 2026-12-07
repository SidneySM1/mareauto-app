// /p/agendar/:token · Agendamento pelo link público (AGE-06; TELAS §3.32; API §10.1).
//
// Esta é a página que uma pessoa de FORA abre no celular, pelo link que a oficina colou no
// Instagram ou no status do WhatsApp. Ela não tem sessão, não tem menu e roda dentro do WebView do
// WhatsApp — então ela manda nas decisões:
//
//  · QUATRO passos, um por tela, na ordem em que a pessoa pensa: o que precisa → qual é o carro →
//    quando → quem é você. Um formulário único de 10 campos em 390 px faz desistir.
//  · O botão de avançar é FIXO no rodapé (`sticky bottom-0`) e tem 48 px. Nunca nasce abaixo da dobra.
//  · Só horários LIVRES aparecem. Nenhum "ocupado", nenhuma contagem, nenhum nome de ninguém — a
//    resposta da API também não traz isso.
//  · Toda hora é hora DA OFICINA (`oficina.fuso`): o servidor já manda "09:00" pronto e a página
//    NUNCA usa `new Date()` para montar horário — fuso do celular não entra nesta conta.
//  · Estados de primeira classe: link inválido, agendamento desligado (com o WhatsApp da oficina),
//    horário que acabou de ser preenchido e teto de pedidos. Nenhum deles é "erro técnico".
//  · `retry: false`: link ruim não melhora tentando de novo.
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQuery } from "@tanstack/react-query";
import { AlertTriangle, ArrowLeft, Calendar, CheckCircle, ClockFastForward, MarkerPin01, MessageSmileCircle } from "@untitledui/icons";
import { useParams } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { ChipGroup } from "@/components/shared/chip-group";
import { PhoneInput } from "@/components/shared/phone-input";
import { PlateInput } from "@/components/shared/plate-input";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { ApiError, errorMessage } from "@/lib/api";
import { type DiaPublico, type OficinaPublica, agendaApi, agendaKeys } from "@/lib/api/agenda";
import type { VehicleCategory } from "@/lib/api/types";
import { dateLabel, durationLabel, publicHoursLabel } from "@/lib/labels/agenda";

type Passo = "servico" | "veiculo" | "horario" | "contato";

const PASSOS: { id: Passo; titulo: string }[] = [
    { id: "servico", titulo: "O que você precisa?" },
    { id: "veiculo", titulo: "Qual é o veículo?" },
    { id: "horario", titulo: "Quando fica bom?" },
    { id: "contato", titulo: "Quem é você?" },
];

const MAX_OBSERVACAO = 300;

export default function AgendarPublicoPage() {
    const { token = "" } = useParams();

    const [passo, setPasso] = useState<Passo>("servico");
    const [servicoIds, setServicoIds] = useState<string[]>([]);
    const [categoria, setCategoria] = useState<VehicleCategory | null>(null);
    const [placa, setPlaca] = useState("");
    const [veiculoDescricao, setVeiculoDescricao] = useState("");
    const [data, setData] = useState<string | null>(null);
    const [hora, setHora] = useState<string | null>(null);
    const [nome, setNome] = useState("");
    const [telefone, setTelefone] = useState<string | null>(null);
    const [observacao, setObservacao] = useState("");
    // Campo-armadilha: só robô preenche. Fica fora da ordem de tabulação e escondido do leitor de tela.
    const [armadilha, setArmadilha] = useState("");

    // A duração do encaixe depende dos serviços escolhidos, então a consulta tem os ids na chave:
    // escolher mais um serviço refaz a grade de horários (2 h de serviço não cabe num encaixe de 1 h).
    const consulta = useQuery({
        queryKey: agendaKeys.publica(token, servicoIds),
        queryFn: () => agendaApi.publica.obter(token, servicoIds),
        enabled: !!token,
        retry: false,
    });

    const dados = consulta.data;
    const dias = useMemo(() => (dados?.dias ?? []).filter((d) => !d.fechado && d.horarios.length > 0), [dados]);

    // O dia escolhido pode sumir da lista (alguém pegou o último horário, ou mudou de serviço).
    useEffect(() => {
        if (!data) return;
        const atual = dias.find((d) => d.data === data);
        if (!atual) {
            setData(null);
            setHora(null);
            return;
        }
        if (hora && !atual.horarios.includes(hora)) setHora(null);
    }, [dias, data, hora]);

    const enviar = useMutation({
        mutationFn: () =>
            agendaApi.publica.solicitar(token, {
                servicoIds,
                categoriaDeVeiculo: categoria,
                nome: nome.trim(),
                telefone: telefone ?? "",
                data: data ?? "",
                inicio: hora ?? "",
                placa: placa || null,
                veiculoDescricao: veiculoDescricao.trim() || null,
                observacao: observacao.trim() || null,
                site: armadilha,
            }),
        onError: (erro) => {
            // "Esse horário acabou de ser preenchido": volta para a escolha de horário com a grade
            // nova, em vez de deixar a pessoa batendo no mesmo botão.
            if (erro instanceof ApiError && erro.data && (erro.data as { code?: string }).code === "horario_ocupado") {
                setHora(null);
                setPasso("horario");
                void consulta.refetch();
            }
        },
    });

    if (consulta.isPending) {
        return (
            <Casca>
                <SkeletonCard lines={5} buttons={1} />
            </Casca>
        );
    }

    // Agendamento desligado: a API devolve 409 com a oficina no corpo, para a página oferecer o WhatsApp.
    const desligado =
        consulta.error instanceof ApiError && (consulta.error.data as { code?: string })?.code === "agendamento_desligado"
            ? ((consulta.error.data as { oficina?: OficinaPublica }).oficina ?? null)
            : null;

    if (desligado) {
        return (
            <Casca oficina={desligado}>
                <Aviso
                    titulo="Agendamento pelo link indisponível"
                    texto={`A ${desligado.nome} não está recebendo agendamentos por aqui agora. Fale com a oficina pelo WhatsApp — o atendimento continua normal.`}
                />
            </Casca>
        );
    }

    if (consulta.isError || !dados) {
        return (
            <Casca>
                <LinkInvalido error={consulta.error} />
            </Casca>
        );
    }

    // Enviado: a tela TROCA de conteúdo (não é toast). É a única confirmação que o cliente tem
    // quando o telefone dele ainda não é um cadastro na oficina.
    if (enviar.isSuccess) {
        const r = enviar.data;
        return (
            <Casca oficina={r.oficina}>
                <section className="flex flex-col items-center gap-4 rounded-2xl bg-primary p-6 text-center shadow-xs">
                    <CheckCircle className="size-10 text-fg-success-primary" />
                    <div className="flex flex-col gap-1">
                        <h1 className="text-xl font-semibold text-primary">{r.status === "Confirmed" ? "Horário confirmado" : "Pedido recebido"}</h1>
                        <p className="text-sm text-tertiary">{r.mensagem}</p>
                    </div>
                    <p className="text-md font-semibold text-primary">
                        {dateLabel(r.data, true)} às {r.inicio}
                    </p>
                    <p className="text-xs text-quaternary">
                        Protocolo <span className="font-mono text-tertiary">{r.protocolo}</span> — guarde para falar com a oficina.
                    </p>
                    {r.oficina.endereco && <Endereco oficina={r.oficina} />}
                </section>
            </Casca>
        );
    }

    const indice = PASSOS.findIndex((p) => p.id === passo);
    const servicosEscolhidos = dados.servicos.filter((s) => servicoIds.includes(s.id));
    const duracao = dados.minutos;

    const podeAvancar =
        (passo === "servico" && servicoIds.length > 0) ||
        (passo === "veiculo" && !!categoria && (!dados.exigirPlaca || placa.length === 7)) ||
        (passo === "horario" && !!data && !!hora) ||
        (passo === "contato" && nome.trim().length >= 2 && !!telefone);

    function avancar() {
        if (passo === "contato") {
            enviar.mutate();
            return;
        }
        setPasso(PASSOS[indice + 1]!.id);
    }

    return (
        <Casca oficina={dados.oficina} recado={dados.recado}>
            {/* Passo a passo: um número, não uma barra — em 390 px a barra come altura sem dizer nada. */}
            <div className="flex items-center gap-3">
                {indice > 0 && (
                    <Button size="sm" color="tertiary" iconLeading={ArrowLeft} aria-label="Voltar" onClick={() => setPasso(PASSOS[indice - 1]!.id)} />
                )}
                <div className="flex min-w-0 flex-col">
                    <span className="text-xs font-semibold text-brand-secondary">
                        Passo {indice + 1} de {PASSOS.length}
                    </span>
                    <h1 className="truncate text-lg font-semibold text-primary">{PASSOS[indice]!.titulo}</h1>
                </div>
            </div>

            <section className="flex flex-col gap-4 rounded-2xl bg-primary p-4 shadow-xs">
                {/* ── 1. Serviço ───────────────────────────────────────── */}
                {passo === "servico" && (
                    <>
                        {dados.servicos.length === 0 ? (
                            <p className="text-sm text-tertiary">
                                A oficina ainda não liberou serviços para agendamento pelo link. Fale com ela pelo WhatsApp.
                            </p>
                        ) : (
                            <ChipGroup
                                aria-label="Serviços"
                                multiple
                                value={servicoIds}
                                onChange={(v) => setServicoIds(v.slice(0, dados.maximoDeServicos))}
                                options={dados.servicos.map((s) => ({
                                    id: s.id,
                                    label: s.nome,
                                    isDisabled: !servicoIds.includes(s.id) && servicoIds.length >= dados.maximoDeServicos,
                                }))}
                            />
                        )}
                        {/* "Escreva no final" mandava procurar um campo que não está nesta tela: o
                            espaço para o detalhe fica no ÚLTIMO passo, junto do nome e do telefone, e
                            quem lê isso aqui olha em volta e não acha nada. Dizer QUANDO resolve. */}
                        <p className="text-xs text-quaternary">
                            Pode escolher até {dados.maximoDeServicos}. Falta algo na lista? Você conta o detalhe no último passo, junto com o seu nome — ou
                            fala direto com a oficina.
                        </p>
                        {servicoIds.length > 0 && (
                            <p className="flex items-center gap-2 text-sm text-tertiary">
                                <ClockFastForward className="size-4 shrink-0" />
                                Reserva de {durationLabel(duracao)} na oficina.
                            </p>
                        )}
                    </>
                )}

                {/* ── 2. Veículo ───────────────────────────────────────── */}
                {passo === "veiculo" && (
                    <>
                        <div className="flex flex-col gap-1.5">
                            <p className="text-sm font-medium text-secondary">Tipo do veículo</p>
                            <ChipGroup
                                aria-label="Tipo do veículo"
                                value={categoria}
                                onChange={(v) => setCategoria(v as VehicleCategory | null)}
                                options={dados.tiposDeVeiculo.map((t) => ({ id: t.id, label: t.rotulo }))}
                            />
                        </div>

                        <PlateInput
                            label={dados.exigirPlaca ? "Placa" : "Placa (opcional)"}
                            isRequired={dados.exigirPlaca}
                            value={placa}
                            onChange={(normalizada) => setPlaca(normalizada)}
                        />

                        <label className="flex flex-col gap-1.5">
                            <span className="text-sm font-medium text-secondary">
                                Marca, modelo e ano <span className="font-normal text-tertiary">(opcional)</span>
                            </span>
                            <input
                                type="text"
                                value={veiculoDescricao}
                                maxLength={80}
                                placeholder="Ex.: Honda Civic 2008"
                                onChange={(evento) => setVeiculoDescricao(evento.target.value)}
                                className="block w-full rounded-lg bg-primary px-3 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                            />
                        </label>
                    </>
                )}

                {/* ── 3. Dia e horário ─────────────────────────────────── */}
                {passo === "horario" && (
                    <>
                        {dias.length === 0 ? (
                            <p className="text-sm text-tertiary">
                                Não há horário livre nos próximos {dados.janelaMaximaDias} dias para o que você escolheu. Fale com a oficina pelo WhatsApp — às
                                vezes dá para encaixar.
                            </p>
                        ) : (
                            <>
                                <div className="flex flex-col gap-1.5">
                                    <p className="text-sm font-medium text-secondary">Dia</p>
                                    <ChipGroup
                                        aria-label="Dia"
                                        scroll
                                        value={data}
                                        onChange={(v) => {
                                            setData(v);
                                            setHora(null);
                                        }}
                                        options={dias.map((d) => ({ id: d.data, label: rotuloDoDia(d) }))}
                                    />
                                </div>

                                {data && (
                                    <div className="flex flex-col gap-1.5">
                                        <p className="text-sm font-medium text-secondary">Horário</p>
                                        <ChipGroup
                                            aria-label="Horário"
                                            value={hora}
                                            onChange={setHora}
                                            options={(dias.find((d) => d.data === data)?.horarios ?? []).map((h) => ({ id: h, label: h }))}
                                        />
                                        <p className="text-xs text-quaternary">Horários no fuso da oficina.</p>
                                    </div>
                                )}
                            </>
                        )}
                    </>
                )}

                {/* ── 4. Contato ───────────────────────────────────────── */}
                {passo === "contato" && (
                    <>
                        <label className="flex flex-col gap-1.5">
                            <span className="text-sm font-medium text-secondary">Seu nome</span>
                            <input
                                type="text"
                                value={nome}
                                maxLength={120}
                                autoComplete="name"
                                placeholder="Como a oficina deve te chamar"
                                onChange={(evento) => setNome(evento.target.value)}
                                className="block w-full rounded-lg bg-primary px-3 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                            />
                        </label>

                        <PhoneInput
                            label="Seu WhatsApp"
                            isRequired
                            validateOnBlur
                            value={telefone}
                            onChange={(e164) => setTelefone(e164)}
                            hint="É por aqui que a oficina confirma com você."
                            error={campoDoErro(enviar.error, "telefone")}
                        />

                        <label className="flex flex-col gap-1.5">
                            <span className="text-sm font-medium text-secondary">
                                Quer contar mais algum detalhe? <span className="font-normal text-tertiary">(opcional)</span>
                            </span>
                            <textarea
                                value={observacao}
                                rows={2}
                                maxLength={MAX_OBSERVACAO}
                                placeholder="Ex.: barulho na roda dianteira quando freio"
                                onChange={(evento) => setObservacao(evento.target.value.slice(0, MAX_OBSERVACAO))}
                                className="block field-sizing-content max-h-32 w-full resize-none rounded-lg bg-primary px-3 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                            />
                        </label>

                        {/* Armadilha: fora da tabulação, escondida de leitor de tela, sem rótulo visível. */}
                        <input
                            type="text"
                            name="site"
                            value={armadilha}
                            onChange={(evento) => setArmadilha(evento.target.value)}
                            tabIndex={-1}
                            autoComplete="off"
                            aria-hidden="true"
                            className="pointer-events-none absolute size-0 opacity-0"
                        />

                        {/* Resumo antes de enviar: a pessoa confere o que marcou sem voltar três telas. */}
                        <div className="flex flex-col gap-1 rounded-lg bg-secondary px-3 py-2.5 text-sm text-secondary">
                            <span className="font-semibold text-primary">
                                {data ? dateLabel(data, true) : ""} às {hora}
                            </span>
                            <span>{servicosEscolhidos.map((s) => s.nome).join(", ")}</span>
                            <span className="text-tertiary">
                                {dados.tiposDeVeiculo.find((t) => t.id === categoria)?.rotulo}
                                {placa ? ` · ${placa}` : ""}
                                {veiculoDescricao ? ` · ${veiculoDescricao}` : ""}
                            </span>
                            {!dados.confirmacaoAutomatica && <span className="text-tertiary">A oficina confirma com você pelo WhatsApp.</span>}
                        </div>
                    </>
                )}

                {enviar.isError && (
                    <p role="alert" className="text-sm text-error-primary">
                        {errorMessage(enviar.error, "Não deu para enviar. Tente de novo.")}
                    </p>
                )}
            </section>

            {/* Botão fixo no rodapé: 48 px, sempre visível, nunca abaixo da dobra. */}
            <div className="sticky bottom-0 -mx-4 bg-secondary px-4 pt-2 pb-4">
                <Button
                    size="lg"
                    className="min-h-12 w-full"
                    isDisabled={!podeAvancar || enviar.isPending}
                    isLoading={enviar.isPending}
                    showTextWhileLoading
                    onClick={avancar}
                >
                    {passo === "contato" ? (dados.confirmacaoAutomatica ? "Confirmar horário" : "Enviar pedido") : "Continuar"}
                </Button>
            </div>
        </Casca>
    );
}

/** "Ter, 09/12" — o dia como o cliente lê no chip. */
function rotuloDoDia(dia: DiaPublico) {
    return `${dia.diaSemanaRotulo.slice(0, 3)}, ${dateLabel(dia.data)}`;
}

/** Erro de campo da API (`fields.telefone`), quando vier. */
function campoDoErro(erro: unknown, campo: string): string | null {
    if (!(erro instanceof ApiError)) return null;
    const fields = (erro.data as { fields?: Record<string, string> })?.fields;
    return fields?.[campo] ?? null;
}

/** Casca da página: nome e logo da oficina no topo, endereço e horário no pé. */
function Casca({ oficina, recado, children }: { oficina?: OficinaPublica; recado?: string | null; children: React.ReactNode }) {
    return (
        <main className="min-h-dvh bg-secondary px-4 py-6">
            <div className="mx-auto flex w-full max-w-md flex-col gap-4">
                <header className="flex flex-col items-center gap-2 text-center">
                    {oficina?.logoUrl ? (
                        <img src={oficina.logoUrl} alt={oficina.nome} className="h-10 w-auto object-contain" />
                    ) : (
                        <span className="text-lg font-semibold text-primary">{oficina?.nome ?? "Maré Auto"}</span>
                    )}
                    {oficina?.logoUrl && <span className="text-sm font-semibold text-primary">{oficina.nome}</span>}
                    {recado && <p className="text-sm text-tertiary">{recado}</p>}
                </header>

                {children}

                {oficina && (
                    <footer className="flex flex-col gap-3 pb-2 text-center">
                        {oficina.endereco && <Endereco oficina={oficina} />}
                        <HorarioDaOficina oficina={oficina} />
                        {oficina.telefone && (
                            <a
                                href={`https://wa.me/${oficina.telefone}`}
                                target="_blank"
                                rel="noreferrer"
                                className="inline-flex min-h-11 items-center justify-center gap-2 text-sm font-semibold text-brand-secondary"
                            >
                                <MessageSmileCircle className="size-4" />
                                Falar com a {oficina.nome}
                            </a>
                        )}
                    </footer>
                )}
            </div>
        </main>
    );
}

function Endereco({ oficina }: { oficina: OficinaPublica }) {
    return (
        <p className="flex items-center justify-center gap-2 text-sm text-tertiary">
            <MarkerPin01 className="size-4 shrink-0" />
            {oficina.endereco}
        </p>
    );
}

/** Horário de funcionamento agrupado: o cliente precisa saber se vale a pena aparecer no sábado. */
function HorarioDaOficina({ oficina }: { oficina: OficinaPublica }) {
    const abertos = oficina.horarios.filter((h) => !h.fechado);
    if (abertos.length === 0) return null;

    return (
        <div className="flex flex-col gap-0.5 text-xs text-quaternary">
            <span className="flex items-center justify-center gap-2 font-semibold text-tertiary">
                <Calendar className="size-4 shrink-0" />
                Horário de funcionamento
            </span>
            {abertos.map((h) => (
                <span key={h.diaSemana}>
                    {h.diaSemanaRotulo}: {publicHoursLabel(h)}
                </span>
            ))}
        </div>
    );
}

function Aviso({ titulo, texto }: { titulo: string; texto: string }) {
    return (
        <section className="flex flex-col items-center gap-3 rounded-2xl bg-primary p-6 text-center shadow-xs">
            <AlertTriangle className="size-8 text-fg-warning-primary" />
            <h1 className="text-md font-semibold text-primary">{titulo}</h1>
            <p className="text-sm text-tertiary">{texto}</p>
        </section>
    );
}

/** Link ruim: texto genérico (FUN-11 — não se confirma se a oficina existe) com saída útil. */
function LinkInvalido({ error }: { error: unknown }) {
    const apiError = error instanceof ApiError ? error : null;

    return (
        <Aviso
            titulo="Este link não funciona mais"
            texto={
                apiError?.status === 404 ? "O link pode ter sido trocado. Peça o link novo para a oficina." : errorMessage(error, "Tente de novo em instantes.")
            }
        />
    );
}
