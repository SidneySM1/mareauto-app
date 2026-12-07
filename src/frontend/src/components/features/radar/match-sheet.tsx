// O MATCH: a única ação do Radar que fala com o cliente (TELAS §5.4; RAD-04).
//
// A tela existe para que NINGUÉM mande mensagem sem ler. Por isso:
//   · a prévia é editável, com contador, e o rodapé de opt-out aparece FIXO embaixo — a pessoa vê
//     exatamente o que o cliente vai ler, mas não pode apagar a saída (marketing sem opt-out é o
//     caminho curto para o número da oficina ser bloqueado);
//   · "Regenerar" e "Usar modelo" ficam ao lado do campo, porque reescrever é mais comum que digitar;
//   · os itens sugeridos vêm marcados com preço: eles entram como rascunho de orçamento na OS;
//   · o botão de enviar é STICKY no rodapé — no celular, a lista de itens empurraria o botão para
//     fora da tela;
//   · sem WhatsApp/consentimento o sheet troca de assunto: "Registrar contato", com Ligar, Copiar e
//     "Abrir OS sem enviar". Não existe caminho escondido para mandar mensagem a quem disse não.
import { useEffect, useMemo, useState } from "react";
import { AlertTriangle, Calendar, Copy01, FileCheck02, Heart, RefreshCw01, Send01 } from "@untitledui/icons";
import { Avatar } from "@/components/base/avatar/avatar";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ContactActions } from "@/components/shared/contact-actions";
import { MessagePreview } from "@/components/shared/message-preview";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import type { CartaoDoRadar, MatchRequest, PreviaDoRadar } from "@/lib/api/radar";
import type { UserRole } from "@/lib/api/types";
import { roleLabel } from "@/lib/labels/base";
import { RADAR_TEXTS, RADAR_TONES, type RadarTone } from "@/lib/labels/radar";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";

export interface MatchSheetProps {
    open: boolean;
    cartao: CartaoDoRadar;
    previa: PreviaDoRadar | null;
    carregando: boolean;
    enviando: boolean;
    regenerando: boolean;
    whatsappConectado: boolean;
    onClose: () => void;
    onEnviar: (corpo: MatchRequest) => void;
    onRegenerar: (tom: RadarTone, mensagemAtual: string) => Promise<string | null>;
    onAbrirOs?: (osId: string) => void;
}

/** Hora padrão do "Agendar já": primeiro horário cheio da manhã seguinte. */
const HORA_PADRAO = "09:00";

function amanha() {
    const d = new Date();
    d.setDate(d.getDate() + 1);
    return d.toISOString().slice(0, 10);
}

function horaBr(iso: string | null) {
    if (!iso) return null;
    const d = new Date(iso);
    return Number.isNaN(d.getTime()) ? null : d.toLocaleTimeString("pt-BR", { hour: "2-digit", minute: "2-digit" });
}

export function MatchSheet({
    open,
    cartao,
    previa,
    carregando,
    enviando,
    regenerando,
    whatsappConectado,
    onClose,
    onEnviar,
    onRegenerar,
    onAbrirOs,
}: MatchSheetProps) {
    const [mensagem, setMensagem] = useState(cartao.messagePreview);
    const [servicos, setServicos] = useState<string[]>(cartao.servicosSugeridos.map((s) => s.id));
    const [fila, setFila] = useState<UserRole | null>(null);
    const [responsavel, setResponsavel] = useState<string | null>(null);
    const [agendar, setAgendar] = useState(false);
    const [data, setData] = useState(amanha);
    const [hora, setHora] = useState(HORA_PADRAO);
    const [modelosAbertos, setModelosAbertos] = useState(false);

    // A prévia chega depois do sheet abrir: quando chegar, ela manda no texto e na fila padrão.
    useEffect(() => {
        if (!previa) return;
        setMensagem(previa.mensagem);
        setServicos(previa.itensSugeridos.map((s) => s.id));
        setFila((atual) => atual ?? previa.filaPadrao);
    }, [previa]);

    const enviavel = previa?.enviavel ?? cartao.enviavel;
    const limite = previa?.limiteDeCaracteres ?? 1000;
    const bloqueado = (previa?.bloqueios?.length ?? 0) > 0;
    const osAberta = previa?.osAbertaNumero;
    const saiAs = horaBr(previa?.agendadaPara ?? null);

    const total = useMemo(
        () => (previa?.itensSugeridos ?? cartao.servicosSugeridos).filter((s) => servicos.includes(s.id)).reduce((soma, s) => soma + s.preco, 0),
        [previa?.itensSugeridos, cartao.servicosSugeridos, servicos],
    );

    const itens = previa?.itensSugeridos ?? cartao.servicosSugeridos;

    const enviar = () =>
        onEnviar({
            mensagem,
            servicoIds: servicos,
            filaPapel: fila,
            responsavelId: responsavel,
            enviarMensagem: enviavel,
            agendamento: agendar ? { data, hora, minutos: 60 } : null,
        });

    const copiar = async () => {
        try {
            await navigator.clipboard.writeText(mensagem);
            notify.success("Mensagem copiada");
        } catch {
            notify.warning("Não deu para copiar", "Selecione o texto e copie na mão.");
        }
    };

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            size="tall"
            isDismissable={!enviando}
            desktopWidthClassName="sm:max-w-[560px]"
            title={enviavel ? "Enviar sugestão" : "Registrar contato"}
            description={
                enviavel
                    ? "Confira o texto antes de enviar. A OS abre em Contato na fila escolhida."
                    : "Este cliente não autorizou mensagens. Ligue e registre o contato."
            }
            footer={
                <div className="flex flex-col gap-2">
                    {bloqueado && osAberta && (
                        <Button color="secondary" size="lg" className="min-h-11" onClick={() => previa?.osAbertaId && onAbrirOs?.(previa.osAbertaId)}>
                            Abrir OS #{osAberta}
                        </Button>
                    )}
                    <Button
                        size="xl"
                        className={cx("min-h-14 w-full text-white", enviavel ? "bg-radar glow-radar" : "bg-brand-solid")}
                        iconLeading={enviavel ? Send01 : FileCheck02}
                        isLoading={enviando}
                        isDisabled={carregando || bloqueado || (enviavel && (mensagem.trim().length === 0 || mensagem.length > limite))}
                        onClick={enviar}
                    >
                        {enviavel ? "Enviar e abrir OS" : "Abrir OS em Contato sem enviar"}
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4 pb-2">
                {carregando && !previa ? (
                    <SkeletonCard lines={4} chips={2} buttons={1} />
                ) : (
                    <>
                        {/* ── Avisos que não bloqueiam ───────────────────── */}
                        {!whatsappConectado && enviavel && <Aviso texto={RADAR_TEXTS.semWhatsapp} />}
                        {bloqueado && (
                            <Aviso
                                tom="erro"
                                texto={
                                    osAberta
                                        ? `Este veículo já tem a OS #${osAberta} aberta. Abra a OS existente em vez de criar outra.`
                                        : "Esta sugestão não vale mais. Atualize o Radar."
                                }
                            />
                        )}
                        {saiAs && enviavel && <Aviso texto={`Fora da janela de envio: a mensagem sai às ${saiAs}.`} />}

                        {/* ── Destinatário ───────────────────────────────── */}
                        {previa?.destinatario && (
                            <div className="flex items-center gap-3 rounded-xl bg-secondary p-3">
                                <Avatar size="md" initials={previa.destinatario.primeiroNome.slice(0, 2).toUpperCase()} alt={previa.destinatario.nome} />
                                <div className="min-w-0 flex-1">
                                    <p className="truncate text-md font-medium text-primary">{previa.destinatario.nome}</p>
                                    <p className="truncate text-sm text-tertiary">
                                        {previa.destinatario.telefone ?? previa.destinatario.telefoneMascarado}
                                    </p>
                                </div>
                                <Badge size="sm" color={previa.destinatario.temWhatsApp ? "success" : "gray"}>
                                    {previa.destinatario.temWhatsApp ? "WhatsApp" : "Sem WhatsApp"}
                                </Badge>
                            </div>
                        )}

                        {/* ── A mensagem ─────────────────────────────────── */}
                        <div className="flex flex-col gap-2">
                            <MessagePreview
                                label="Mensagem para o cliente"
                                value={mensagem}
                                onChange={setMensagem}
                                maxLength={limite}
                                recipient={previa?.destinatario?.primeiroNome}
                                footer={previa?.rodapeOptOut}
                                hint="O rodapé de saída é anexado pelo sistema e não pode ser editado."
                                autoFocus={false}
                            />

                            <div className="flex flex-wrap gap-2">
                                <Button
                                    size="sm"
                                    color="secondary"
                                    className="min-h-11"
                                    iconLeading={RefreshCw01}
                                    isLoading={regenerando}
                                    isDisabled={!enviavel}
                                    onClick={async () => {
                                        const nova = await onRegenerar("curto", mensagem);
                                        if (nova) setMensagem(nova);
                                    }}
                                >
                                    Regenerar
                                </Button>

                                {(previa?.modelos?.length ?? 0) > 0 && (
                                    <Button
                                        size="sm"
                                        color="secondary"
                                        className="min-h-11"
                                        iconLeading={FileCheck02}
                                        onClick={() => setModelosAbertos((v) => !v)}
                                    >
                                        Usar modelo
                                    </Button>
                                )}

                                <Button size="sm" color="tertiary" className="min-h-11" iconLeading={Copy01} onClick={copiar}>
                                    Copiar
                                </Button>
                            </div>

                            {modelosAbertos && (
                                <ul className="flex flex-col gap-2 rounded-xl bg-secondary p-2">
                                    {previa?.modelos.map((modelo) => (
                                        <li key={modelo.id}>
                                            <button
                                                type="button"
                                                onClick={() => {
                                                    setMensagem(modelo.corpo);
                                                    setModelosAbertos(false);
                                                }}
                                                className="w-full rounded-lg bg-primary p-3 text-left outline-focus-ring ring-1 ring-secondary transition ring-inset hover:bg-primary_hover focus-visible:outline-2"
                                            >
                                                <span className="block text-sm font-medium text-primary">{modelo.nome}</span>
                                                <span className="mt-0.5 block line-clamp-2 text-sm text-tertiary">{modelo.corpo}</span>
                                            </button>
                                        </li>
                                    ))}
                                </ul>
                            )}

                            {/* Tons do Regenerar: só aparecem quando há IA e cliente que recebe mensagem. */}
                            {enviavel && (
                                <div className="flex flex-wrap gap-1.5">
                                    {RADAR_TONES.map((tom) => (
                                        <button
                                            key={tom.id}
                                            type="button"
                                            disabled={regenerando}
                                            onClick={async () => {
                                                const nova = await onRegenerar(tom.id, mensagem);
                                                if (nova) setMensagem(nova);
                                            }}
                                            className="inline-flex min-h-9 items-center rounded-full bg-primary px-3 text-xs font-medium text-secondary ring-1 ring-primary outline-focus-ring transition ring-inset hover:bg-primary_hover focus-visible:outline-2 disabled:opacity-50"
                                        >
                                            {tom.label}
                                        </button>
                                    ))}
                                </div>
                            )}
                        </div>

                        {/* ── Sem WhatsApp: ligar e copiar ───────────────── */}
                        {!enviavel && previa?.destinatario && (
                            <div className="flex flex-col gap-2 rounded-xl bg-secondary p-3">
                                <p className="text-sm text-secondary">
                                    Ligue para {previa.destinatario.primeiroNome} e depois abra a OS em Contato. A OS nasce com a
                                    nota “ligar para o cliente”.
                                </p>
                                <ContactActions
                                    nome={previa.destinatario.nome}
                                    telefone={previa.destinatario.telefone}
                                    temWhatsApp={false}
                                    variante="rotulo"
                                />
                            </div>
                        )}

                        {/* ── Itens sugeridos ───────────────────────────── */}
                        {itens.length > 0 && (
                            <fieldset className="flex flex-col gap-2">
                                <legend className="text-sm font-medium text-secondary">Itens para o orçamento</legend>
                                {itens.map((item) => (
                                    <label
                                        key={item.id}
                                        className="flex min-h-11 items-center justify-between gap-3 rounded-lg bg-secondary px-3 py-2"
                                    >
                                        <span className="flex min-w-0 items-center gap-2.5">
                                            {/* slot={null}: fora de Table/GridList, o Checkbox do react-aria
                                                procuraria o contexto de seleção e quebraria a tela. */}
                                            <Checkbox
                                                slot={null}
                                                isSelected={servicos.includes(item.id)}
                                                onChange={(marcado) =>
                                                    setServicos((atual) => (marcado ? [...atual, item.id] : atual.filter((id) => id !== item.id)))
                                                }
                                                aria-label={item.nome}
                                            />
                                            <span className="truncate text-sm text-primary">{item.nome}</span>
                                        </span>
                                        <span className="shrink-0 text-sm font-medium text-secondary">
                                            {item.preco.toLocaleString("pt-BR", { style: "currency", currency: "BRL" })}
                                        </span>
                                    </label>
                                ))}
                                {total > 0 && (
                                    <p className="text-right text-sm text-tertiary">
                                        Estimativa: {total.toLocaleString("pt-BR", { style: "currency", currency: "BRL" })}
                                    </p>
                                )}
                            </fieldset>
                        )}

                        {/* ── Fila e responsável ────────────────────────── */}
                        <div className="flex flex-col gap-3">
                            <Select
                                label="Abrir OS em Contato para"
                                options={(previa?.filas ?? ["Receptionist", "Sales"]).map((f) => ({
                                    id: f,
                                    label: roleLabel(f as UserRole),
                                }))}
                                value={fila}
                                onChange={(valor) => setFila(valor as UserRole)}
                            />

                            {(previa?.responsaveis?.length ?? 0) > 0 && (
                                <Select
                                    label="Responsável (opcional)"
                                    placeholder="Sem responsável"
                                    options={(previa?.responsaveis ?? []).map((r) => ({
                                        id: r.id,
                                        label: r.nome,
                                        supportingText: r.papelRotulo,
                                    }))}
                                    value={responsavel}
                                    onChange={setResponsavel}
                                />
                            )}
                        </div>

                        {/* ── Agendar já ────────────────────────────────── */}
                        <div className="flex flex-col gap-3 rounded-xl bg-secondary p-3">
                            <Toggle
                                label="Agendar já"
                                hint="Cria o horário e a OS nasce como Agendado."
                                isSelected={agendar}
                                onChange={setAgendar}
                            />
                            {agendar && (
                                <div className="flex gap-2">
                                    <label className="flex-1 text-xs font-medium text-secondary">
                                        Data
                                        {/* Campo nativo de propósito: no celular do pátio abre o seletor do
                                            sistema, que é mais rápido e acessível que qualquer calendário nosso. */}
                                        <input
                                            type="date"
                                            value={data}
                                            min={new Date().toISOString().slice(0, 10)}
                                            onChange={(e) => setData(e.target.value)}
                                            className="mt-1 block min-h-11 w-full rounded-lg bg-primary px-3 text-md text-primary ring-1 ring-primary outline-focus-ring ring-inset focus-visible:outline-2"
                                        />
                                    </label>
                                    <label className="flex-1 text-xs font-medium text-secondary">
                                        Hora
                                        <input
                                            type="time"
                                            value={hora}
                                            onChange={(e) => setHora(e.target.value)}
                                            className="mt-1 block min-h-11 w-full rounded-lg bg-primary px-3 text-md text-primary ring-1 ring-primary outline-focus-ring ring-inset focus-visible:outline-2"
                                        />
                                    </label>
                                </div>
                            )}
                        </div>

                        <p className="flex items-start gap-2 text-xs text-tertiary">
                            <Heart className="mt-0.5 size-3.5 shrink-0" />
                            O texto enviado fica registrado na OS e na auditoria, exatamente como o cliente recebeu.
                        </p>
                    </>
                )}
            </div>
        </BottomSheet>
    );
}

function Aviso({ texto, tom = "aviso" }: { texto: string; tom?: "aviso" | "erro" }) {
    return (
        <p
            className={cx(
                "flex items-start gap-2 rounded-lg p-3 text-sm ring-1 ring-inset",
                tom === "erro"
                    ? "bg-error-primary text-error-primary ring-error_subtle"
                    : "bg-warning-primary text-warning-primary ring-warning_subtle",
            )}
        >
            {tom === "erro" ? <AlertTriangle className="mt-0.5 size-4 shrink-0" /> : <Calendar className="mt-0.5 size-4 shrink-0" />}
            {texto}
        </p>
    );
}
