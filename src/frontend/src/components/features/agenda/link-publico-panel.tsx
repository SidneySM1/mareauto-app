// Configurações › Link de agendamento (AGE-06). A oficina divulga um link; o cliente marca sozinho.
//
// A tela foi desenhada em volta de uma pergunta: o dono vai colar esse link no Instagram e não vai
// voltar aqui. Então:
//
//  · o LINK fica no topo, grande, com "Copiar" e "Abrir" — é o que ele vem buscar;
//  · ligar exige escolher serviço, tipo de veículo e para onde avisar. A API recusa e a tela
//    explica ANTES, com o botão desabilitado e o motivo escrito, em vez de deixar salvar e falhar;
//  · "avisar no grupo" avisa que o grupo não está configurado em Integrações — marcar uma caixa que
//    não entrega nada é pior que não ter a caixa;
//  · nada salva sozinho: um `PUT` por "Salvar", com o estado inteiro de volta.
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, Calendar, Link01, LinkExternal01, RefreshCw01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { ChipGroup } from "@/components/shared/chip-group";
import { CopyButton } from "@/components/shared/copy-button";
import { ErrorState } from "@/components/shared/error-state";
import { PhoneInput } from "@/components/shared/phone-input";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { ApiError, errorMessage } from "@/lib/api";
import { type LinkPublico, type LinkPublicoBody, agendaApi, agendaKeys } from "@/lib/api/agenda";
import type { UserRole, VehicleCategory } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { BOOKING_LEAD_HOURS, BOOKING_SLOT_MINUTES, BOOKING_WINDOW_DAYS } from "@/lib/labels/agenda";
import { notify } from "@/lib/notify";

const MAX_RECADO = 280;

/** Estado do formulário: o que o `PUT` manda. Espelha `LinkPublico`, sem o apoio nem o link. */
interface Formulario {
    ligado: boolean;
    servicoIds: string[];
    categoriasDeVeiculo: VehicleCategory[];
    antecedenciaMinimaHoras: number;
    janelaMaximaDias: number;
    minutosPorEncaixe: number;
    porFaixaDeHorario: number;
    confirmacaoAutomatica: boolean;
    avisarGrupo: boolean;
    avisarNumero: string | null;
    avisarPapeis: UserRole[];
    exigirPlaca: boolean;
    recado: string;
}

function doServidor(dados: LinkPublico): Formulario {
    return {
        ligado: dados.ligado,
        servicoIds: dados.servicoIds,
        categoriasDeVeiculo: dados.categoriasDeVeiculo,
        antecedenciaMinimaHoras: dados.antecedenciaMinimaHoras,
        janelaMaximaDias: dados.janelaMaximaDias,
        minutosPorEncaixe: dados.minutosPorEncaixe,
        porFaixaDeHorario: dados.porFaixaDeHorario,
        confirmacaoAutomatica: dados.confirmacaoAutomatica,
        avisarGrupo: dados.avisarGrupo,
        avisarNumero: dados.avisarNumero,
        avisarPapeis: dados.avisarPapeis,
        exigirPlaca: dados.exigirPlaca,
        recado: dados.recado ?? "",
    };
}

export interface LinkPublicoPanelProps {
    /** Dono e Gerente editam; os outros veem (a rota já exige `configuracoes.editar`). */
    podeEditar?: boolean;
}

export function LinkPublicoPanel({ podeEditar = true }: LinkPublicoPanelProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const consulta = useQuery({
        queryKey: agendaKeys.linkPublico(tenant?.id),
        queryFn: () => agendaApi.linkPublico.obter(),
    });

    const [form, setForm] = useState<Formulario | null>(null);
    const [erros, setErros] = useState<Record<string, string>>({});

    // O servidor manda o estado inteiro de volta em todo PUT; o formulário segue esse estado.
    useEffect(() => {
        if (consulta.data) setForm(doServidor(consulta.data));
    }, [consulta.data]);

    const salvar = useMutation({
        mutationFn: (body: LinkPublicoBody) => agendaApi.linkPublico.salvar(body),
        onSuccess: (dados) => {
            setErros({});
            queryClient.setQueryData(agendaKeys.linkPublico(tenant?.id), dados);
            notify.success(dados.ligado ? "Link de agendamento ligado" : "Configuração salva");
        },
        onError: (erro) => {
            const campos = erro instanceof ApiError ? ((erro.data as { fields?: Record<string, string> })?.fields ?? {}) : {};
            setErros(campos);
            notify.error("Não deu para salvar", errorMessage(erro, "Confira os campos destacados."));
        },
    });

    const novoLink = useMutation({
        mutationFn: () => agendaApi.linkPublico.novoLink(),
        onSuccess: (dados) => {
            queryClient.setQueryData(agendaKeys.linkPublico(tenant?.id), dados);
            notify.success("Link novo gerado", "O link antigo parou de funcionar. Troque onde você o divulgou.");
        },
        onError: (erro) => notify.error("Não deu para gerar outro link", errorMessage(erro)),
    });

    const dados = consulta.data;
    const apoio = dados?.apoio;

    /** O que falta para o link poder ser ligado — dito ANTES de tentar salvar. */
    const pendencias = useMemo(() => {
        if (!form) return [];
        const faltas: string[] = [];
        if (form.servicoIds.length === 0) faltas.push("escolha pelo menos um serviço");
        if (form.categoriasDeVeiculo.length === 0) faltas.push("escolha pelo menos um tipo de veículo");
        if (!form.avisarGrupo && !form.avisarNumero && form.avisarPapeis.length === 0) faltas.push("escolha para onde avisar");
        return faltas;
    }, [form]);

    if (consulta.isPending) return <SkeletonList count={3} />;
    if (consulta.isError || !dados || !form) return <ErrorState onRetry={() => consulta.refetch()} />;

    const mudar = <C extends keyof Formulario>(campo: C, valor: Formulario[C]) => setForm((atual) => (atual ? { ...atual, [campo]: valor } : atual));

    function enviar(extra?: Partial<LinkPublicoBody>) {
        salvar.mutate({
            ligado: form!.ligado,
            servicoIds: form!.servicoIds,
            categoriasDeVeiculo: form!.categoriasDeVeiculo,
            antecedenciaMinimaHoras: form!.antecedenciaMinimaHoras,
            janelaMaximaDias: form!.janelaMaximaDias,
            minutosPorEncaixe: form!.minutosPorEncaixe,
            porFaixaDeHorario: form!.porFaixaDeHorario,
            confirmacaoAutomatica: form!.confirmacaoAutomatica,
            avisarGrupo: form!.avisarGrupo,
            avisarNumero: form!.avisarNumero,
            limparAvisarNumero: !form!.avisarNumero,
            avisarPapeis: form!.avisarPapeis,
            exigirPlaca: form!.exigirPlaca,
            recado: form!.recado.trim() || null,
            ...extra,
        });
    }

    const travado = !podeEditar || salvar.isPending;
    const naoPodeLigar = pendencias.length > 0;

    return (
        <div className="flex flex-col gap-6">
            {/* ── O link, que é o que o dono vem buscar ───────────────── */}
            <section className="flex flex-col gap-4 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary lg:p-5">
                <div className="flex flex-wrap items-start justify-between gap-3">
                    <div className="flex min-w-0 flex-col gap-1">
                        <div className="flex items-center gap-2">
                            <h3 className="text-md font-semibold text-primary">Link de agendamento</h3>
                            <Badge size="sm" color={dados.ligado ? "success" : "gray"}>
                                {dados.ligado ? "No ar" : "Desligado"}
                            </Badge>
                        </div>
                        <p className="text-sm text-tertiary">
                            Cole no Instagram, no status do WhatsApp ou no Google. O cliente escolhe serviço, veículo e horário sozinho.
                        </p>
                    </div>

                    <Toggle
                        size="md"
                        label={form.ligado ? "Ligado" : "Desligado"}
                        isSelected={form.ligado}
                        isDisabled={travado || (naoPodeLigar && !form.ligado)}
                        onChange={(v) => {
                            mudar("ligado", v);
                            // Ligar/desligar é a ação que o dono faz com pressa: salva na hora.
                            if (!naoPodeLigar || !v) enviar({ ligado: v });
                        }}
                    />
                </div>

                <div className="flex flex-col gap-2">
                    <div className="flex items-center gap-2 rounded-lg bg-secondary px-3 py-2.5">
                        <Link01 className="size-4 shrink-0 text-fg-quaternary" />
                        <span className="min-w-0 flex-1 truncate font-mono text-sm text-secondary">{dados.link}</span>
                    </div>
                    <div className="flex flex-wrap gap-2">
                        <CopyButton texto={dados.link} rotulo="Copiar link" size="md" />
                        <Button size="md" color="secondary" iconLeading={LinkExternal01} href={dados.link} target="_blank" rel="noreferrer">
                            Abrir
                        </Button>
                        <Button
                            size="md"
                            color="tertiary"
                            iconLeading={RefreshCw01}
                            isDisabled={travado || novoLink.isPending}
                            isLoading={novoLink.isPending}
                            onClick={() => novoLink.mutate()}
                        >
                            Gerar outro link
                        </Button>
                    </div>
                    <p className="text-xs text-quaternary">Gerar outro link derruba o atual na hora — use se ele foi para o lugar errado.</p>

                    {/* Multi-unidade: a configuração é UMA por oficina e a disponibilidade sai da
                        filial padrão, então o link serve só a unidade principal. Com duas unidades
                        ativas isso tem de ser dito ANTES de divulgar — senão a oficina descobre pelo
                        cliente que apareceu na unidade errada. */}
                    {apoio!.unidadesAtivas > 1 && (
                        <p className="flex items-start gap-2 rounded-lg bg-warning-primary px-3 py-2 text-xs text-warning-primary">
                            <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                            Sua oficina tem {apoio!.unidadesAtivas} unidades ativas, e este link atende só a principal: o horário oferecido e o agendamento
                            criado são dela. Link por unidade entra junto com o módulo de filiais.
                        </p>
                    )}
                </div>

                {naoPodeLigar && (
                    <p role="alert" className="bg-warning_primary flex items-start gap-2 rounded-lg px-3 py-2.5 text-sm text-warning-primary">
                        <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                        <span>Para ligar o link, {pendencias.join(", ")}.</span>
                    </p>
                )}
            </section>

            {/* ── O que pode ser agendado ──────────────────────────────── */}
            <Secao
                titulo="O que pode ser agendado"
                descricao="Escolha item por item. Nada entra no link sem você marcar — o catálogo tem serviço que ninguém marca sozinho."
                erro={erros.servicoIds}
            >
                {apoio!.servicos.length === 0 ? (
                    <p className="text-sm text-tertiary">Nenhum serviço ativo no catálogo. Cadastre os serviços primeiro em Catálogo.</p>
                ) : (
                    <ChipGroup
                        aria-label="Serviços que podem ser agendados pelo link"
                        multiple
                        size="sm"
                        value={form.servicoIds}
                        onChange={(v) => mudar("servicoIds", v)}
                        options={apoio!.servicos.map((s) => ({
                            id: s.id,
                            label: `${s.nome} · ${s.minutos} min`,
                            isDisabled: travado,
                        }))}
                    />
                )}
                <p className="text-xs text-quaternary">
                    {form.servicoIds.length} de {apoio!.servicos.length} serviços liberados.
                </p>
            </Secao>

            <Secao
                titulo="Tipos de veículo que a oficina aceita"
                descricao="O cliente só vê os tipos marcados — e quem tem moto não marca horário numa oficina que não pega moto."
                erro={erros.categoriasDeVeiculo}
            >
                <ChipGroup
                    aria-label="Tipos de veículo aceitos pelo link"
                    multiple
                    size="sm"
                    value={form.categoriasDeVeiculo}
                    onChange={(v) => mudar("categoriasDeVeiculo", v as VehicleCategory[])}
                    options={apoio!.tiposDeVeiculo.map((t) => ({ id: t.id, label: t.rotulo, isDisabled: travado }))}
                />
            </Secao>

            {/* ── Janela e encaixe ─────────────────────────────────────── */}
            <Secao
                titulo="Quando o cliente pode marcar"
                descricao="Os horários do link saem do horário de funcionamento e dos bloqueios que você já cadastrou na aba Baias e horários."
            >
                <div className="grid gap-4 sm:grid-cols-2">
                    <Select
                        label="Antecedência mínima"
                        hint="Ninguém marca para daqui a dez minutos."
                        isDisabled={travado}
                        value={String(form.antecedenciaMinimaHoras)}
                        onChange={(v) => mudar("antecedenciaMinimaHoras", Number(v))}
                        options={BOOKING_LEAD_HOURS.map((o) => ({ id: o.id, label: o.label }))}
                        isInvalid={!!erros.antecedenciaMinimaHoras}
                    />
                    <Select
                        label="Até quantos dias à frente"
                        isDisabled={travado}
                        value={String(form.janelaMaximaDias)}
                        onChange={(v) => mudar("janelaMaximaDias", Number(v))}
                        options={BOOKING_WINDOW_DAYS.map((o) => ({ id: o.id, label: o.label }))}
                        isInvalid={!!erros.janelaMaximaDias}
                    />
                    <Select
                        label="Duração do encaixe"
                        hint="É também o passo dos horários oferecidos."
                        isDisabled={travado}
                        value={String(form.minutosPorEncaixe)}
                        onChange={(v) => mudar("minutosPorEncaixe", Number(v))}
                        options={BOOKING_SLOT_MINUTES.map((o) => ({ id: o.id, label: o.label }))}
                        isInvalid={!!erros.minutosPorEncaixe}
                    />
                    <Select
                        label="Quantos por faixa de horário"
                        hint={`A oficina tem ${apoio!.baiasAtivas} ${apoio!.baiasAtivas === 1 ? "baia ativa" : "baias ativas"}.`}
                        isDisabled={travado}
                        value={String(form.porFaixaDeHorario)}
                        onChange={(v) => mudar("porFaixaDeHorario", Number(v))}
                        options={Array.from({ length: apoio!.maximoPorFaixa }, (_, i) => ({
                            id: String(i + 1),
                            label: i === 0 ? "1 por horário" : `${i + 1} por horário`,
                        }))}
                        isInvalid={!!erros.porFaixaDeHorario}
                    />
                </div>
            </Secao>

            {/* ── Confirmação ──────────────────────────────────────────── */}
            <Secao titulo="Confirmação">
                <Toggle
                    size="md"
                    label="Confirmar automaticamente"
                    hint={
                        form.confirmacaoAutomatica
                            ? "O horário já nasce confirmado e o cliente recebe o aviso na hora."
                            : "O pedido nasce como “a confirmar” na Agenda, e o cliente só recebe a confirmação quando a recepção confirmar."
                    }
                    isSelected={form.confirmacaoAutomatica}
                    isDisabled={travado}
                    onChange={(v) => mudar("confirmacaoAutomatica", v)}
                />
                <Toggle
                    size="md"
                    label="Exigir a placa"
                    hint="Ajuda a achar o veículo no cadastro; também é um campo a mais para quem está no celular."
                    isSelected={form.exigirPlaca}
                    isDisabled={travado}
                    onChange={(v) => mudar("exigirPlaca", v)}
                />
            </Secao>

            {/* ── Para onde avisar (o coração do pedido) ───────────────── */}
            <Secao
                titulo="Para onde avisar"
                descricao="Pode marcar mais de um. Sem nenhum, o pedido entra na agenda em silêncio e ninguém atende o cliente."
                erro={erros.avisarPapeis}
            >
                <Toggle
                    size="md"
                    label="No grupo da oficina"
                    hint={
                        apoio!.grupoConfigurado
                            ? "Usa o grupo escolhido em Integrações › WhatsApp."
                            : "Nenhum grupo escolhido em Integrações › WhatsApp — escolha lá, senão este aviso não chega a ninguém."
                    }
                    isSelected={form.avisarGrupo}
                    isDisabled={travado}
                    onChange={(v) => mudar("avisarGrupo", v)}
                />

                <PhoneInput
                    label="Num número específico"
                    hint="O celular do dono, por exemplo. Recebe uma mensagem por pedido."
                    placeholder="(85) 99999-0000"
                    isDisabled={travado}
                    value={form.avisarNumero}
                    onChange={(e164, raw) => mudar("avisarNumero", raw.trim() === "" ? null : e164)}
                    error={erros.avisarNumero}
                    validateOnBlur
                    className="max-w-sm"
                />

                <div className="flex flex-col gap-1.5">
                    <p className="text-sm font-medium text-secondary">Para os funcionários destes papéis</p>
                    <p className="text-sm text-tertiary">Recebem no sino do sistema e no WhatsApp de cada um.</p>
                    <ChipGroup
                        aria-label="Papéis avisados dos pedidos do link"
                        multiple
                        size="sm"
                        className="mt-1"
                        value={form.avisarPapeis}
                        onChange={(v) => mudar("avisarPapeis", v as UserRole[])}
                        options={apoio!.papeis.map((p) => ({ id: p.id, label: p.rotulo, isDisabled: travado }))}
                    />
                </div>
            </Secao>

            {/* ── Recado ───────────────────────────────────────────────── */}
            <Secao titulo="Recado na página (opcional)" descricao="Aparece no topo, antes dos serviços.">
                <textarea
                    aria-label="Recado na página do link"
                    rows={2}
                    maxLength={MAX_RECADO}
                    disabled={travado}
                    placeholder="Ex.: Atendemos só com agendamento. Chegue 10 minutos antes."
                    value={form.recado}
                    onChange={(evento) => mudar("recado", evento.target.value.slice(0, MAX_RECADO))}
                    className="disabled:bg-disabled_subtle block field-sizing-content max-h-32 w-full resize-none rounded-lg bg-primary px-3 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                />
                <p className="text-xs text-quaternary">
                    {form.recado.length}/{MAX_RECADO}
                </p>
            </Secao>

            {/* No celular o botão fica preso no rodapé: a tela é longa e salvar não pode ficar lá embaixo. */}
            <div className="sticky bottom-0 -mx-4 flex items-center justify-end gap-3 border-t border-secondary bg-primary px-4 py-3 lg:static lg:mx-0 lg:border-0 lg:bg-transparent lg:px-0">
                <Button size="lg" isDisabled={travado} isLoading={salvar.isPending} showTextWhileLoading onClick={() => enviar()}>
                    Salvar
                </Button>
            </div>
        </div>
    );
}

function Secao({ titulo, descricao, erro, children }: { titulo: string; descricao?: string; erro?: string; children: React.ReactNode }) {
    return (
        <section className="flex flex-col gap-3 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary lg:p-5">
            <div className="flex flex-col gap-1">
                <h3 className="text-md font-semibold text-primary">{titulo}</h3>
                {descricao && <p className="text-sm text-tertiary">{descricao}</p>}
            </div>
            {children}
            {erro && (
                <p role="alert" className="text-sm text-error-primary">
                    {erro}
                </p>
            )}
        </section>
    );
}

/** Cartão de atalho para a seção, usado no cabeçalho da Agenda. */
export function LinkPublicoAtalho({ href = "/configuracoes/link-agendamento" }: { href?: string }) {
    return (
        <Button size="md" color="secondary" iconLeading={Calendar} href={href}>
            Link de agendamento
        </Button>
    );
}

export default LinkPublicoPanel;
