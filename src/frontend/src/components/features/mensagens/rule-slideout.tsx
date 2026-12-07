// Slideout de edição da regra de um evento (TELAS §3.26, aba Regras; MSG-02): ligado, canais,
// papéis, papéis de fallback, janela, dedupe, coalescência, marketing e severidade.
// Tudo aqui é escolha da OFICINA: o catálogo semeado é só o ponto de partida.
import { useEffect, useState } from "react";
import { Drawer, DrawerSection } from "@/components/application/drawer/drawer";
import { Button } from "@/components/base/buttons/button";
import { Checkbox } from "@/components/base/checkbox/checkbox";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { errorMessage } from "@/lib/api";
import type { EventoMensagem, SalvarRegraPayload } from "@/lib/api/mensagens";
import type { NotificationChannel, NotificationSeverity, UserRole, WindowKind } from "@/lib/api/types";
import { USER_ROLE_LABELS } from "@/lib/labels";
import { NOTIFICATION_CHANNEL_LABELS, NOTIFICATION_SEVERITY_LABELS, WINDOW_KIND_LABELS } from "@/lib/labels/mensagens";

const CANAIS: NotificationChannel[] = ["InApp", "WhatsAppCustomer", "WhatsAppTeam", "WhatsAppGroup", "Email"];
const PAPEIS: UserRole[] = ["Owner", "Manager", "Receptionist", "Sales", "Mechanic", "MechanicAssistant", "Finance", "Stock"];

const JANELAS: { id: WindowKind; label: string }[] = (["Customer", "Team", "None"] as WindowKind[]).map((id) => ({
    id,
    label: WINDOW_KIND_LABELS[id],
}));

const SEVERIDADES: { id: NotificationSeverity; label: string }[] = (["Info", "Warning", "Critical"] as NotificationSeverity[]).map((id) => ({
    id,
    label: NOTIFICATION_SEVERITY_LABELS[id],
}));

/** Opções de dedupe em linguagem de oficina (o backend guarda minutos, ou `null`). */
const DEDUPE_OPCOES: { id: string; label: string; minutos: number | null }[] = [
    { id: "uma-vez", label: "1× por item (nunca repete)", minutos: null },
    { id: "0", label: "Sem dedupe (pode repetir)", minutos: 0 },
    { id: "5", label: "5 minutos", minutos: 5 },
    { id: "30", label: "30 minutos", minutos: 30 },
    { id: "60", label: "1 hora", minutos: 60 },
    { id: "360", label: "6 horas", minutos: 360 },
    { id: "1440", label: "1 dia", minutos: 1440 },
    { id: "4320", label: "3 dias", minutos: 4320 },
    { id: "43200", label: "30 dias", minutos: 43200 },
    { id: "525600", label: "1 ano", minutos: 525600 },
];

function dedupeId(minutos: number | null): string {
    if (minutos === null) return "uma-vez";
    const achado = DEDUPE_OPCOES.find((o) => o.minutos === minutos);
    return achado?.id ?? "uma-vez";
}

export interface RuleSlideoutProps {
    evento: EventoMensagem | null;
    onClose: () => void;
    onSalvar: (eventKey: string, payload: SalvarRegraPayload) => Promise<void>;
    isSalvando?: boolean;
    /** Sem `mensagens.regras` o slideout abre em leitura (a tela ainda explica o roteamento). */
    somenteLeitura?: boolean;
}

export function RuleSlideout({ evento, onClose, onSalvar, isSalvando, somenteLeitura }: RuleSlideoutProps) {
    const [enabled, setEnabled] = useState(false);
    const [canais, setCanais] = useState<NotificationChannel[]>([]);
    const [papeis, setPapeis] = useState<UserRole[]>([]);
    const [fallback, setFallback] = useState<UserRole[]>([]);
    const [janela, setJanela] = useState<WindowKind>("None");
    const [dedupe, setDedupe] = useState("uma-vez");
    const [coalesce, setCoalesce] = useState(0);
    const [marketing, setMarketing] = useState(false);
    const [severidade, setSeveridade] = useState<NotificationSeverity>("Info");
    const [grupoJid, setGrupoJid] = useState("");
    const [erro, setErro] = useState<string | null>(null);

    useEffect(() => {
        if (!evento) return;
        const r = evento.regra;
        setEnabled(r.enabled);
        setCanais(r.canais);
        setPapeis(r.papeis);
        setFallback(r.papeisFallback);
        setJanela(r.janela);
        setDedupe(dedupeId(r.dedupeMin));
        setCoalesce(r.coalesceMin);
        setMarketing(r.marketing);
        setSeveridade(r.severidade);
        setGrupoJid(r.grupoJid ?? "");
        setErro(null);
    }, [evento]);

    const alternar = <T,>(lista: T[], item: T, set: (v: T[]) => void) => set(lista.includes(item) ? lista.filter((x) => x !== item) : [...lista, item]);

    const salvar = async () => {
        if (!evento) return;
        setErro(null);
        const opcao = DEDUPE_OPCOES.find((o) => o.id === dedupe);
        try {
            await onSalvar(evento.eventKey, {
                enabled,
                canais,
                papeis,
                papeisFallback: fallback,
                grupoJid: grupoJid.trim() || null,
                janela,
                dedupeUmaVezPorEntidade: opcao?.minutos === null,
                dedupeMin: opcao?.minutos ?? undefined,
                coalesceMin: coalesce,
                marketing,
                severidade,
            });
        } catch (e) {
            setErro(errorMessage(e));
        }
    };

    const mostraGrupo = canais.includes("WhatsAppGroup");

    return (
        <Drawer
            isOpen={!!evento}
            onClose={onClose}
            isDismissable={!isSalvando}
            title={evento?.rotulo ?? ""}
            subtitle={evento?.descricao}
            footer={
                somenteLeitura ? (
                    <Button color="secondary" size="lg" onClick={onClose} className="w-full">
                        Fechar
                    </Button>
                ) : (
                    <div className="flex gap-3">
                        <Button color="secondary" size="lg" onClick={onClose} className="flex-1">
                            Cancelar
                        </Button>
                        <Button size="lg" onClick={salvar} isLoading={isSalvando} className="flex-1">
                            Salvar regra
                        </Button>
                    </div>
                )
            }
        >
            {evento && (
                <div className="flex flex-col gap-5 py-1">
                    <Toggle
                        label="Evento ligado"
                        hint={enabled ? "A oficina está avisando neste evento." : "Nada é enviado nem aparece no sino."}
                        isSelected={enabled}
                        onChange={setEnabled}
                        isDisabled={somenteLeitura}
                    />

                    <DrawerSection title="Canais">
                        <div className="flex flex-col gap-2">
                            {CANAIS.map((canal) => (
                                <Checkbox
                                    key={canal}
                                    label={NOTIFICATION_CHANNEL_LABELS[canal]}
                                    isSelected={canais.includes(canal)}
                                    onChange={() => alternar(canais, canal, setCanais)}
                                    isDisabled={somenteLeitura}
                                />
                            ))}
                        </div>
                    </DrawerSection>

                    {mostraGrupo && (
                        <label className="flex flex-col gap-1.5">
                            <span className="text-sm font-medium text-secondary">Grupo do WhatsApp (JID)</span>
                            <input
                                value={grupoJid}
                                onChange={(e) => setGrupoJid(e.target.value)}
                                placeholder="Em branco = grupo da oficina"
                                disabled={somenteLeitura}
                                className="h-11 rounded-lg bg-primary px-3 text-md text-primary ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus-visible:outline-2"
                            />
                            {/* O grupo é configurado em UM lugar (Integrações › WhatsApp, com a lista
                                de grupos do número). Este campo é a exceção: um evento que vai para
                                outro grupo, como o dos mecânicos. */}
                            <span className="text-xs text-tertiary">
                                Vazio usa o grupo escolhido em Configurações › Integrações › WhatsApp. Preencha só para mandar este evento a outro grupo.
                            </span>
                        </label>
                    )}

                    <DrawerSection title="Quem recebe (papéis)">
                        <div className="grid grid-cols-2 gap-2">
                            {PAPEIS.map((papel) => (
                                <Checkbox
                                    key={papel}
                                    label={USER_ROLE_LABELS[papel]}
                                    isSelected={papeis.includes(papel)}
                                    onChange={() => alternar(papeis, papel, setPapeis)}
                                    isDisabled={somenteLeitura}
                                />
                            ))}
                        </div>
                        <p className="mt-2 text-xs text-tertiary">
                            O mecânico atribuído, o agente e a fila da OS entram automaticamente, mesmo fora destes papéis.
                        </p>
                    </DrawerSection>

                    <DrawerSection title="Se ninguém desses papéis existir">
                        <div className="grid grid-cols-2 gap-2">
                            {PAPEIS.map((papel) => (
                                <Checkbox
                                    key={papel}
                                    label={USER_ROLE_LABELS[papel]}
                                    isSelected={fallback.includes(papel)}
                                    onChange={() => alternar(fallback, papel, setFallback)}
                                    isDisabled={somenteLeitura}
                                />
                            ))}
                        </div>
                        <p className="mt-2 text-xs text-tertiary">Ex.: oficina sem estoquista — o pedido de peça cai na Recepção em vez de sumir.</p>
                    </DrawerSection>

                    <Select
                        label="Janela de envio"
                        options={JANELAS}
                        value={janela}
                        onChange={(v) => setJanela(v as WindowKind)}
                        isDisabled={somenteLeitura}
                        hint="Fora da janela a mensagem é agendada para a próxima abertura — nunca descartada."
                    />

                    <Select
                        label="Não repetir (dedupe)"
                        options={DEDUPE_OPCOES.map(({ id, label }) => ({ id, label }))}
                        value={dedupe}
                        onChange={setDedupe}
                        isDisabled={somenteLeitura}
                    />

                    <Select
                        label="Juntar mensagens da mesma OS"
                        options={[
                            { id: "0", label: "Não juntar" },
                            { id: "30", label: "Juntar em 30 minutos" },
                        ]}
                        value={String(coalesce)}
                        onChange={(v) => setCoalesce(Number(v))}
                        isDisabled={somenteLeitura}
                        hint="Orçamento enviado, veículo pronto e pagamento recebido saem sempre, mesmo juntando."
                    />

                    <Select
                        label="Severidade no sino"
                        options={SEVERIDADES}
                        value={severidade}
                        onChange={(v) => setSeveridade(v as NotificationSeverity)}
                        isDisabled={somenteLeitura}
                    />

                    <Toggle
                        label="É marketing"
                        hint="Exige opt-in do cliente, conta no teto semanal e leva o link de opt-out."
                        isSelected={marketing}
                        onChange={setMarketing}
                        isDisabled={somenteLeitura}
                    />

                    {erro && (
                        <p role="alert" className="text-sm text-error-primary">
                            {erro}
                        </p>
                    )}
                </div>
            )}
        </Drawer>
    );
}
