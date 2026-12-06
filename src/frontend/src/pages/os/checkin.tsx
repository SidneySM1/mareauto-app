// /os/:id/checkin · Completar check-in (TELAS §3.8, OS-04).
//
// Passos: Avarias (DamageMap de 18 zonas) → Pertences e termo → Assinatura. "Cliente não presente"
// pula a assinatura e registra o motivo. Concluir manda `concluir:true`, que zera `CheckInIncomplete`.
//
// O CHECKLIST DE ENTRADA aparece aqui em leitura: `PUT /api/os/{id}/checkin` (API §7) não recebe
// resultados de checklist — quem grava é o módulo `execucao` (API §9, dono do `ChecklistForm`).
// Enquanto esse módulo não existir, a tela mostra o que o backend já trouxe e segue sem travar.
import { useEffect, useMemo, useState } from "react";
import { useNavigate, useParams } from "react-router";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { AlertTriangle, Check } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { ChipGroup } from "@/components/shared/chip-group";
import { DamageMap, type DamageMapItem } from "@/components/shared/damage-map";
import { ErrorState } from "@/components/shared/error-state";
import { FullscreenWizard, type WizardStep } from "@/components/shared/fullscreen-wizard";
import { KmInput } from "@/components/shared/km-input";
import { SignaturePad } from "@/components/shared/signature-pad";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { errorMessage } from "@/lib/api";
import { type AvariaPayload, osApi, osKeys } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import { FUEL_LEVEL_CHIPS, fuelLevelLabel } from "@/lib/labels/os";
import { notify } from "@/lib/notify";
import { useSettings } from "@/lib/settings";

const PASSOS: WizardStep[] = [
    { key: "avarias", label: "Avarias" },
    { key: "pertences", label: "Pertences e termo" },
    { key: "assinatura", label: "Assinatura" },
];

/** Chips de pertences: os quatro que a oficina pergunta sempre. */
const PERTENCES = ["Documento", "Estepe", "Som", "Macaco", "Triângulo", "Chave de roda"];

export default function OsCheckinPage() {
    const { id = "" } = useParams();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const { tenant } = useAuth();
    const { termos } = useSettings();

    const [passo, setPasso] = useState(0);
    const [km, setKm] = useState<number | null>(null);
    const [combustivel, setCombustivel] = useState<number | null>(null);
    const [pertences, setPertences] = useState("");
    const [observacoes, setObservacoes] = useState("");
    const [avarias, setAvarias] = useState<DamageMapItem[]>([]);
    const [clientePresente, setClientePresente] = useState(true);
    const [nomeAssinante, setNomeAssinante] = useState("");
    const [assinatura, setAssinatura] = useState<string | null>(null);
    const [consentimento, setConsentimento] = useState(true);
    const [erro, setErro] = useState<string | null>(null);

    const detalhe = useQuery({
        queryKey: osKeys.detalhe(tenant?.id, id),
        queryFn: () => osApi.obter(id),
        enabled: !!id,
    });

    // Preenche com o que a entrada já gravou: o check-in completa, não recomeça.
    useEffect(() => {
        const dados = detalhe.data;
        if (!dados) return;
        setKm((atual) => atual ?? dados.checkin?.km ?? dados.os.kmEntrada ?? dados.os.veiculo.kmAtual ?? null);
        setCombustivel((atual) => atual ?? dados.checkin?.combustivel ?? dados.os.combustivelEntrada ?? null);
        setPertences((atual) => atual || dados.checkin?.itensDeixados || dados.os.itensDeixados || "");
        setObservacoes((atual) => atual || dados.checkin?.observacoes || "");
        setNomeAssinante((atual) => atual || dados.os.cliente.nome);
        setAvarias((atuais) =>
            atuais.length
                ? atuais
                : (dados.checkin?.avarias ?? []).map((a) => ({
                      key: a.id,
                      zona: a.zona,
                      tipo: a.tipo,
                      severidade: a.severidade,
                      descricao: a.descricao,
                      preExistente: a.preExistente,
                      fotoUrl: a.anexoUrl,
                      anexoId: a.anexoId,
                  })),
        );
    }, [detalhe.data]);

    const checklist = detalhe.data?.checkin?.checklist ?? [];

    /** Sobe a foto da avaria antes de salvar o check-in (o payload referencia `anexoId`). */
    async function subirFotosDasAvarias(): Promise<AvariaPayload[]> {
        const prontas: AvariaPayload[] = [];
        for (const avaria of avarias) {
            let anexoId = avaria.anexoId ?? null;
            if (!anexoId && avaria.file) {
                try {
                    const anexo = await osApi.enviarAnexo(id, { arquivo: avaria.file, stage: "CheckIn", slot: "Damage", legenda: avaria.descricao ?? null });
                    anexoId = anexo.id;
                } catch {
                    // Foto é prova útil, não requisito: a avaria entra sem ela em vez de o check-in falhar.
                    anexoId = null;
                }
            }
            prontas.push({
                zona: avaria.zona,
                tipo: avaria.tipo,
                severidade: avaria.severidade,
                descricao: avaria.descricao ?? null,
                preExistente: avaria.preExistente,
                anexoId,
            });
        }
        return prontas;
    }

    const concluir = useMutation({
        mutationFn: async () => {
            const avariasPayload = await subirFotosDasAvarias();
            await osApi.salvarCheckin(id, {
                km,
                combustivel,
                itensDeixados: pertences.trim() || null,
                observacoes: observacoes.trim() || null,
                clientePresente,
                avarias: avariasPayload,
                concluir: true,
                ...(detalhe.data?.os.rowVersion !== undefined ? { rowVersion: detalhe.data.os.rowVersion } : {}),
            });
            // O aceite é um registro separado (AcceptanceRecord CheckIn) e só existe com cliente presente.
            if (clientePresente) {
                await osApi.aceiteCheckin(id, {
                    nomeAssinante: nomeAssinante.trim(),
                    assinaturaBase64: assinatura,
                    consentimentoMarketing: consentimento,
                });
            }
        },
        onSuccess: () => {
            queryClient.invalidateQueries({ queryKey: osKeys.todas(tenant?.id) });
            notify.success("Check-in concluído", "Pode orçar quando quiser.");
            navigate(`/os/${id}`);
        },
        onError: (e) => setErro(errorMessage(e, "Não deu para concluir o check-in agora.")),
    });

    const valido = useMemo(() => {
        if (passo === 2 && clientePresente) return nomeAssinante.trim().length >= 2;
        return true;
    }, [passo, clientePresente, nomeAssinante]);

    if (detalhe.isError)
        return (
            <div className="px-4 py-6 lg:px-8">
                <ErrorState error={detalhe.error} onRetry={() => detalhe.refetch()} isRetrying={detalhe.isFetching} />
            </div>
        );

    if (detalhe.isLoading || !detalhe.data)
        return (
            <div className="flex flex-col gap-4 px-4 py-6 lg:px-8">
                <SkeletonCard lines={4} media="top" />
            </div>
        );

    const os = detalhe.data.os;

    return (
        <FullscreenWizard
            steps={PASSOS}
            current={passo}
            title={`Check-in da OS #${os.numero}`}
            onNext={() => {
                if (passo === PASSOS.length - 1) {
                    setErro(null);
                    concluir.mutate();
                    return;
                }
                setPasso((p) => p + 1);
            }}
            onBack={() => setPasso((p) => Math.max(0, p - 1))}
            onClose={() => navigate(`/os/${id}`)}
            canNext={valido && !concluir.isPending}
            nextLabel="Continuar"
            finishLabel="Concluir check-in"
            isLoading={concluir.isPending}
            footer={
                erro ? (
                    <p role="alert" className="flex items-start gap-2 rounded-lg bg-error-primary px-3 py-2 text-sm text-error-primary">
                        <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                        {erro}
                    </p>
                ) : undefined
            }
        >
            {passo === 0 && (
                <div className="flex flex-col gap-5">
                    {checklist.length > 0 && (
                        <section className="flex flex-col gap-2 rounded-xl bg-secondary p-3">
                            <h3 className="text-sm font-semibold text-primary">Checklist de entrada</h3>
                            <ul className="flex flex-col gap-1">
                                {checklist.map((item) => (
                                    <li key={item.id} className="flex items-center justify-between gap-2 text-sm">
                                        <span className="truncate text-secondary">
                                            {item.rotulo}
                                            {item.posicaoPneu ? ` (${item.posicaoPneu})` : ""}
                                        </span>
                                        <Badge size="sm" color="gray" type="modern">
                                            {item.estado}
                                        </Badge>
                                    </li>
                                ))}
                            </ul>
                            <p className="text-xs text-quaternary">O checklist é preenchido na aba Execução.</p>
                        </section>
                    )}

                    <KmInput value={km} onChange={setKm} label="Km confirmado" lastKm={os.veiculo.kmAtual} size="lg" />

                    <div className="flex flex-col gap-2">
                        <span className="text-sm font-medium text-secondary">Combustível</span>
                        <ChipGroup
                            aria-label="Nível de combustível"
                            options={FUEL_LEVEL_CHIPS.map((c) => ({ id: String(c.value), label: c.label }))}
                            value={combustivel === null ? null : String(combustivel)}
                            onChange={(valor) => setCombustivel(valor === null ? null : Number(valor))}
                            size="md"
                        />
                    </div>

                    <div className="flex flex-col gap-2">
                        <h3 className="text-md font-semibold text-primary">Avarias</h3>
                        <p className="text-sm text-tertiary">Toque na parte do carro. Marcar o que já existia protege os dois lados.</p>
                        <DamageMap
                            items={avarias}
                            onAdd={(nova) => setAvarias((lista) => [...lista, { ...nova, key: `local-${Date.now()}-${lista.length}` }])}
                            onRemove={(key) => setAvarias((lista) => lista.filter((a) => a.key !== key))}
                        />
                    </div>
                </div>
            )}

            {passo === 1 && (
                <div className="flex flex-col gap-5">
                    <div className="flex flex-col gap-2">
                        <span className="text-sm font-medium text-secondary">O que ficou no carro</span>
                        <ChipGroup
                            aria-label="Pertences deixados no veículo"
                            options={PERTENCES.map((p) => ({ id: p, label: p }))}
                            value={null}
                            onChange={(item) => {
                                if (!item) return;
                                setPertences((atual) => (atual.includes(item) ? atual : atual ? `${atual}, ${item}` : item));
                            }}
                            scroll
                        />
                        <Input
                            label="Itens deixados"
                            size="md"
                            value={pertences}
                            maxLength={500}
                            placeholder="Ex.: documento no porta-luvas, estepe, macaco"
                            onChange={(v: string) => setPertences(v)}
                        />
                    </div>

                    <div className="flex flex-col gap-1.5">
                        <label htmlFor="obs-checkin" className="text-sm font-medium text-secondary">
                            Observações do check-in
                        </label>
                        <textarea
                            id="obs-checkin"
                            rows={3}
                            maxLength={1000}
                            value={observacoes}
                            onChange={(e) => setObservacoes(e.target.value)}
                            className="w-full rounded-lg bg-primary px-3.5 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                        />
                    </div>

                    <section className="flex flex-col gap-2 rounded-xl bg-secondary p-3">
                        <h3 className="text-sm font-semibold text-primary">Termo de entrada</h3>
                        <div className="max-h-56 overflow-y-auto rounded-lg bg-primary p-3 text-sm whitespace-pre-wrap text-secondary">
                            {termos?.termoCheckIn || "A oficina recebe o veículo para avaliação e autorização do cliente antes de qualquer serviço."}
                        </div>
                    </section>
                </div>
            )}

            {passo === 2 && (
                <div className="flex flex-col gap-5">
                    <Toggle
                        size="md"
                        label="Cliente presente para assinar"
                        hint="Sem o cliente, o check-in é registrado sem assinatura."
                        isSelected={clientePresente}
                        onChange={setClientePresente}
                    />

                    {clientePresente ? (
                        <>
                            <Input
                                label="Quem está assinando"
                                size="lg"
                                isRequired
                                value={nomeAssinante}
                                maxLength={120}
                                onChange={(v: string) => setNomeAssinante(v)}
                            />
                            <SignaturePad
                                fullscreen
                                onChange={setAssinatura}
                                hint="Assinar é opcional: sem traço, fica registrado o aceite com o nome informado."
                            />
                            <Toggle
                                size="md"
                                label="Autorizo receber lembretes de manutenção pelo WhatsApp"
                                hint="Opt-in de marketing; os avisos do serviço continuam valendo de qualquer forma."
                                isSelected={consentimento}
                                onChange={setConsentimento}
                            />
                        </>
                    ) : (
                        <p className="flex items-start gap-2 rounded-lg bg-secondary p-3 text-sm text-tertiary">
                            <Check className="mt-0.5 size-4 shrink-0 text-fg-success-primary" />
                            O check-in será concluído sem assinatura e isso fica registrado no histórico.
                        </p>
                    )}

                    <section className="flex flex-col gap-1 rounded-xl bg-secondary p-3 text-sm text-tertiary">
                        <span className="font-semibold text-primary">Resumo</span>
                        <span>Km: {km ? km.toLocaleString("pt-BR") : "não informado"}</span>
                        <span>Combustível: {fuelLevelLabel(combustivel)}</span>
                        <span>
                            {avarias.length} {avarias.length === 1 ? "avaria" : "avarias"} registrada{avarias.length === 1 ? "" : "s"}
                        </span>
                        {pertences && <span>No carro: {pertences}</span>}
                    </section>
                </div>
            )}
        </FullscreenWizard>
    );
}
