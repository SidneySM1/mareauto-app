// Aba Resumo do detalhe da OS (TELAS §3.6): queixa, km, prazo, responsável/baia, origem, link público
// com copiar/rotacionar, nota fiscal e tentativas de contato com "Registrar contato".
import type { ReactNode } from "react";
import { useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Copy01, Phone, RefreshCw02 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { DiagnosticoIaCard } from "@/components/features/ia/diagnostico-ia-card";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { ChipGroup } from "@/components/shared/chip-group";
import { Can } from "@/components/shared/role-gate";
import { errorMessage } from "@/lib/api";
import { iaApi, iaKeys } from "@/lib/api/ia";
import { type OsDetalhe, osApi, osKeys } from "@/lib/api/os";
import type { ContactChannel, ContactResult } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { SERVICE_ORDER_ORIGIN_LABELS, SERVICE_ORDER_PRIORITY_LABELS } from "@/lib/labels/base";
import { CONTACT_CHANNEL_LABELS, CONTACT_RESULT_LABELS, FISCAL_DOCUMENT_TYPE_LABELS, dataHora, fuelLevelLabel, kmLabel, prazoRelativo } from "@/lib/labels/os";
import { notify } from "@/lib/notify";

const CANAIS: ContactChannel[] = ["Phone", "WhatsApp", "InPerson"];
const RESULTADOS: ContactResult[] = ["NoAnswer", "WillThink", "WantsSchedule", "NotInterested", "Other"];

export function AbaResumo({ detalhe }: { detalhe: OsDetalhe }) {
    const { os, checkin, contatos, linkPublico } = detalhe;
    const queryClient = useQueryClient();
    const { tenant } = useAuth();
    const [contatoAberto, setContatoAberto] = useState(false);

    // Estado da IA (IA.md §0) buscado UMA vez por detalhe de OS: é ele que diz à sugestão de
    // diagnóstico por que a IA pode não responder (sem chave, sem crédito, uso desligado no card).
    // `retry: false` porque isto é informativo: se não vier, o bloco mostra o texto neutro.
    const estadoDaIa = useQuery({
        queryKey: iaKeys.estado(tenant?.id),
        queryFn: ({ signal }) => iaApi.estado(signal),
        retry: false,
    });

    const rotacionar = useMutation({
        mutationFn: () => osApi.rotacionarLink(os.id),
        onSuccess: () => {
            queryClient.invalidateQueries({ queryKey: osKeys.detalhe(tenant?.id, os.id) });
            notify.success("Link novo gerado", "Os links antigos pararam de funcionar.");
        },
        onError: (e) => notify.error("Não deu para gerar o link", errorMessage(e)),
    });

    async function copiar() {
        if (!linkPublico) return;
        try {
            await navigator.clipboard.writeText(linkPublico);
            notify.success("Link copiado", "Cole no WhatsApp do cliente.");
        } catch {
            notify.warning("Não deu para copiar", linkPublico);
        }
    }

    return (
        <div className="flex flex-col gap-5">
            <Bloco titulo="O que o cliente relatou">
                <p className="text-md break-words whitespace-pre-wrap text-primary">{os.queixa || "—"}</p>
            </Bloco>

            {os.diagnostico && (
                <Bloco titulo="Diagnóstico">
                    <p className="text-md break-words whitespace-pre-wrap text-primary">{os.diagnostico}</p>
                    {os.dtc?.length ? (
                        <div className="flex flex-wrap gap-1.5">
                            {os.dtc.map((codigo) => (
                                <Badge key={codigo} size="sm" color="gray" type="modern">
                                    {codigo}
                                </Badge>
                            ))}
                        </div>
                    ) : null}
                </Bloco>
            )}

            {/* IA-01 (IA.md §4): apoio ao diagnóstico, logo depois da queixa e do diagnóstico, que é
                onde o mecânico está olhando. Só para quem diagnostica. */}
            <Can permission="os.diagnosticar">
                <DiagnosticoIaCard osId={os.id} queixa={os.queixa} motivoDaIa={estadoDaIa.data?.motivo ?? null} />
            </Can>

            <Bloco titulo="Dados da entrada">
                <dl className="grid grid-cols-2 gap-x-4 gap-y-3 sm:grid-cols-3">
                    <Dado rotulo="Km de entrada" valor={kmLabel(os.kmEntrada ?? checkin?.km ?? null)} />
                    <Dado rotulo="Combustível" valor={fuelLevelLabel(os.combustivelEntrada ?? checkin?.combustivel ?? null)} />
                    <Dado rotulo="Prazo" valor={prazoRelativo(os.prazo)} tom={os.atrasada ? "erro" : undefined} />
                    <Dado rotulo="Responsável" valor={os.mecanico?.nome ?? "A definir"} />
                    <Dado rotulo="Baia" valor={os.baiaNome ?? "—"} />
                    <Dado rotulo="Origem" valor={SERVICE_ORDER_ORIGIN_LABELS[os.origem]} />
                    <Dado rotulo="Prioridade" valor={SERVICE_ORDER_PRIORITY_LABELS[os.prioridade]} />
                    <Dado rotulo="Recebida em" valor={dataHora(os.recebidaEm ?? os.criadaEm)} />
                    {os.itensDeixados && <Dado rotulo="Deixado no carro" valor={os.itensDeixados} />}
                </dl>
                {os.garantiaDeOsNumero && (
                    <p className="rounded-lg bg-brand-primary px-3 py-2 text-sm text-primary">Retorno em garantia da OS #{os.garantiaDeOsNumero}.</p>
                )}
            </Bloco>

            {os.notasInternas && (
                <Bloco titulo="Notas internas">
                    <p className="text-sm break-words whitespace-pre-wrap text-secondary">{os.notasInternas}</p>
                </Bloco>
            )}

            <Bloco titulo="Link de acompanhamento do cliente">
                {linkPublico ? (
                    <>
                        <p className="rounded-lg bg-secondary px-3 py-2 text-xs break-all text-tertiary">{linkPublico}</p>
                        <div className="flex flex-wrap gap-2">
                            <Button size="md" color="secondary" className="min-h-11" iconLeading={Copy01} onClick={() => void copiar()}>
                                Copiar link
                            </Button>
                            <Can permission="os.ver">
                                <Button
                                    size="md"
                                    color="link-gray"
                                    className="min-h-11"
                                    iconLeading={RefreshCw02}
                                    isLoading={rotacionar.isPending}
                                    onClick={() => rotacionar.mutate()}
                                >
                                    Gerar link novo
                                </Button>
                            </Can>
                        </div>
                    </>
                ) : (
                    <p className="text-sm text-tertiary">Sem link público para esta OS.</p>
                )}
            </Bloco>

            <Bloco titulo="Nota fiscal">
                <dl className="grid grid-cols-2 gap-x-4 gap-y-3 sm:grid-cols-3">
                    <Dado rotulo="Tipo" valor={FISCAL_DOCUMENT_TYPE_LABELS[os.fiscal?.tipo ?? "None"]} />
                    <Dado rotulo="Número" valor={os.fiscal?.numero ?? "—"} />
                    <Dado rotulo="Emitida em" valor={dataHora(os.fiscal?.emitidaEm)} />
                </dl>
                {os.fiscal?.url && (
                    <a href={os.fiscal.url} target="_blank" rel="noreferrer" className="text-sm font-semibold text-brand-secondary underline">
                        Abrir documento
                    </a>
                )}
            </Bloco>

            <Bloco
                titulo="Tentativas de contato"
                acao={
                    <Can permission="os.contato_registrar">
                        <Button size="sm" color="secondary" className="min-h-11" iconLeading={Phone} onClick={() => setContatoAberto(true)}>
                            Registrar contato
                        </Button>
                    </Can>
                }
            >
                {contatos.length === 0 ? (
                    <p className="text-sm text-tertiary">Nenhuma tentativa registrada.</p>
                ) : (
                    <ul className="flex flex-col gap-2">
                        {contatos.map((c) => (
                            <li key={c.id} className="flex flex-wrap items-center gap-2 rounded-lg bg-secondary px-3 py-2 text-sm">
                                <Badge size="sm" color="gray" type="modern">
                                    {CONTACT_CHANNEL_LABELS[c.canal]}
                                </Badge>
                                <span className="font-medium text-primary">{CONTACT_RESULT_LABELS[c.resultado]}</span>
                                <span className="text-xs text-quaternary tabular-nums">{dataHora(c.em)}</span>
                                {c.nota && <span className="w-full text-xs text-tertiary">{c.nota}</span>}
                                {c.proximaTentativa && <span className="w-full text-xs text-tertiary">Voltar a tentar: {dataHora(c.proximaTentativa)}</span>}
                            </li>
                        ))}
                    </ul>
                )}
            </Bloco>

            <RegistrarContatoSheet open={contatoAberto} onClose={() => setContatoAberto(false)} osId={os.id} />
        </div>
    );
}

function RegistrarContatoSheet({ open, onClose, osId }: { open: boolean; onClose: () => void; osId: string }) {
    const queryClient = useQueryClient();
    const { tenant } = useAuth();
    const [canal, setCanal] = useState<ContactChannel>("WhatsApp");
    const [resultado, setResultado] = useState<ContactResult | null>(null);
    const [nota, setNota] = useState("");

    const registrar = useMutation({
        mutationFn: () => osApi.registrarContato(osId, { canal, resultado: resultado!, nota: nota.trim() || null }),
        onSuccess: (resposta) => {
            queryClient.invalidateQueries({ queryKey: osKeys.detalhe(tenant?.id, osId) });
            queryClient.invalidateQueries({ queryKey: osKeys.timeline(tenant?.id, osId) });
            notify.success("Contato registrado", resposta.sugestao === "agendar" ? "O cliente quer agendar — abra a Agenda." : "Fica no histórico da OS.");
            setResultado(null);
            setNota("");
            onClose();
        },
        onError: (e) => notify.error("Não deu para registrar", errorMessage(e)),
    });

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Registrar contato"
            description="O que aconteceu na conversa com o cliente?"
            footer={
                <div className="flex flex-col gap-2 sm:flex-row-reverse">
                    <Button size="lg" className="min-h-12 sm:w-44" isDisabled={!resultado} isLoading={registrar.isPending} onClick={() => registrar.mutate()}>
                        Registrar
                    </Button>
                    <Button size="lg" color="secondary" className="min-h-12 sm:w-32" onClick={onClose}>
                        Cancelar
                    </Button>
                </div>
            }
        >
            <div className="flex flex-col gap-4">
                <div className="flex flex-col gap-2">
                    <span className="text-sm font-medium text-secondary">Canal</span>
                    <ChipGroup
                        aria-label="Canal do contato"
                        options={CANAIS.map((c) => ({ id: c, label: CONTACT_CHANNEL_LABELS[c] }))}
                        value={canal}
                        onChange={(id) => {
                            if (id) setCanal(id as ContactChannel);
                        }}
                        allowEmpty={false}
                        size="md"
                    />
                </div>
                <div className="flex flex-col gap-2">
                    <span className="text-sm font-medium text-secondary">
                        Resultado <span className="text-brand-tertiary">*</span>
                    </span>
                    <ChipGroup
                        aria-label="Resultado do contato"
                        options={RESULTADOS.map((r) => ({ id: r, label: CONTACT_RESULT_LABELS[r] }))}
                        value={resultado}
                        onChange={(id) => setResultado(id as ContactResult | null)}
                        size="md"
                    />
                </div>
                <div className="flex flex-col gap-1.5">
                    <label htmlFor="nota-contato" className="text-sm font-medium text-secondary">
                        Nota
                    </label>
                    <textarea
                        id="nota-contato"
                        rows={3}
                        maxLength={300}
                        value={nota}
                        onChange={(e) => setNota(e.target.value)}
                        className="w-full rounded-lg bg-primary px-3.5 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand"
                        placeholder="Ex.: pediu para ligar depois das 18h"
                    />
                </div>
            </div>
        </BottomSheet>
    );
}

function Bloco({ titulo, acao, children }: { titulo: string; acao?: ReactNode; children: ReactNode }) {
    return (
        <section className="flex flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset">
            <div className="flex items-start justify-between gap-2">
                <h3 className="text-md font-semibold text-primary">{titulo}</h3>
                {acao}
            </div>
            {children}
        </section>
    );
}

function Dado({ rotulo, valor, tom }: { rotulo: string; valor: string; tom?: "erro" }) {
    return (
        <div className="flex flex-col">
            <dt className="text-xs text-quaternary">{rotulo}</dt>
            <dd className={tom === "erro" ? "text-sm font-medium text-error-primary" : "text-sm font-medium text-primary"}>{valor}</dd>
        </div>
    );
}
