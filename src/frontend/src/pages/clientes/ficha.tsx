// /clientes/:id · Ficha do cliente (TELAS §3.14): dados, contatos (PJ), consentimentos com toggle e
// histórico, veículos e histórico de OS (slots dos módulos `veiculos`/`os`), mensagens, lembretes e
// ações de LGPD. No celular as seções viram acordeão e as ações ficam no topo, ao alcance do polegar.
import { type ReactNode, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Building02, Calendar, ChevronDown, Copy01, Download01, Edit03, MessageChatCircle, Phone, Plus, Trash01, User01, UserX01 } from "@untitledui/icons";
import { useNavigate, useParams } from "react-router";
import { ConfirmModal } from "@/components/application/modals/confirm-modal";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { ConsentToggle } from "@/components/features/clientes/consent-toggle";
import { ContatoFormSheet } from "@/components/features/clientes/contato-form-sheet";
import { CustomerFormSheet } from "@/components/features/clientes/customer-form-sheet";
import { SelosDoCliente } from "@/components/features/niveis/selo-de-nivel";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { Can } from "@/components/shared/role-gate";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { errorMessage } from "@/lib/api";
import { type ContatoCliente, clientesApi, clientesKeys } from "@/lib/api/clientes";
import type { ConsentPurpose } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { CONSENT_SOURCE_LABELS } from "@/lib/labels/clientes";
import { notify } from "@/lib/notify";
import { useSettings } from "@/lib/settings";
import { copyText } from "@/utils/copy-text";
import { cx } from "@/utils/cx";
import { telLink, whatsAppLink } from "@/utils/phone";

function formatarData(iso: string | null | undefined, comHora = false) {
    if (!iso) return "—";
    const d = new Date(iso);
    return comHora
        ? d.toLocaleString("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric", hour: "2-digit", minute: "2-digit" })
        : d.toLocaleDateString("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric" });
}

/** Seção da ficha: sempre aberta no desktop, acordeão no celular (TELAS §3.14). */
function Secao({
    titulo,
    descricao,
    acao,
    children,
    aberta = true,
}: {
    titulo: string;
    descricao?: string;
    acao?: ReactNode;
    children: ReactNode;
    aberta?: boolean;
}) {
    const [expandida, setExpandida] = useState(aberta);

    return (
        <section className="rounded-xl bg-primary ring-1 ring-secondary ring-inset">
            <header className="flex items-start justify-between gap-3 px-4 py-4 lg:px-5">
                <button
                    type="button"
                    onClick={() => setExpandida((v) => !v)}
                    aria-expanded={expandida}
                    className="flex min-h-11 flex-1 items-center gap-2 text-left outline-focus-ring focus-visible:outline-2 lg:cursor-default"
                >
                    <div className="flex flex-col">
                        <h2 className="text-md font-semibold text-primary">{titulo}</h2>
                        {descricao && <p className="text-sm text-tertiary">{descricao}</p>}
                    </div>
                    <ChevronDown className={cx("ml-auto size-4 text-fg-quaternary transition lg:hidden", expandida && "rotate-180")} />
                </button>
                {acao}
            </header>
            {expandida && <div className="flex flex-col gap-4 px-4 pb-5 lg:px-5">{children}</div>}
        </section>
    );
}

function Dado({ rotulo, valor }: { rotulo: string; valor: ReactNode }) {
    return (
        <div className="flex flex-col gap-0.5">
            <dt className="text-xs text-quaternary">{rotulo}</dt>
            <dd className="text-sm text-primary">{valor || "—"}</dd>
        </div>
    );
}

export default function ClienteFichaPage() {
    const { id = "" } = useParams();
    const navigate = useNavigate();
    const queryClient = useQueryClient();
    const { tenant, can } = useAuth();
    const { isModuleEnabled } = useSettings();

    const [editarAberto, setEditarAberto] = useState(false);
    const [contatoEmEdicao, setContatoEmEdicao] = useState<ContatoCliente | null | "novo">(null);
    const [confirmacao, setConfirmacao] = useState<"anonimizar" | "desativar" | null>(null);
    const [contatoParaRemover, setContatoParaRemover] = useState<ContatoCliente | null>(null);

    const consulta = useQuery({
        queryKey: clientesKeys.ficha(tenant?.id, id),
        queryFn: () => clientesApi.obter(id),
        enabled: !!id,
    });

    const cliente = consulta.data;
    const invalidar = () => queryClient.invalidateQueries({ queryKey: ["clientes", tenant?.id ?? null] });

    const consentimento = useMutation({
        mutationFn: ({ finalidade, concedido, evidencia }: { finalidade: ConsentPurpose; concedido: boolean; evidencia: string }) =>
            clientesApi.registrarConsentimento(id, { finalidade, concedido, evidencia }),
        onSuccess: (_r, variaveis) => {
            notify.success(variaveis.concedido ? "Autorização registrada" : "Saída registrada");
            invalidar();
        },
        onError: (e) => notify.error("Não deu para salvar o consentimento", errorMessage(e)),
    });

    const anonimizar = useMutation({
        mutationFn: () => clientesApi.anonimizar(id),
        onSuccess: () => {
            notify.success("Dados pessoais anonimizados", "O histórico de serviços foi preservado.");
            invalidar();
            setConfirmacao(null);
        },
        onError: (e) => notify.error("Não deu para anonimizar", errorMessage(e)),
    });

    const alterarAtivo = useMutation({
        mutationFn: (ativo: boolean) => clientesApi.alterarAtivo(id, ativo),
        onSuccess: (_r, ativo) => {
            notify.success(ativo ? "Cliente reativado" : "Cliente desativado");
            invalidar();
            setConfirmacao(null);
        },
        onError: (e) => notify.error("Não deu para mudar a situação", errorMessage(e)),
    });

    const removerContato = useMutation({
        mutationFn: (contatoId: string) => clientesApi.removerContato(id, contatoId),
        onSuccess: () => {
            notify.success("Contato removido");
            invalidar();
            setContatoParaRemover(null);
        },
        onError: (e) => notify.error("Não deu para remover", errorMessage(e)),
    });

    async function exportar() {
        try {
            const dados = await clientesApi.exportarLgpd(id);
            const url = URL.createObjectURL(new Blob([JSON.stringify(dados, null, 2)], { type: "application/json" }));
            const link = document.createElement("a");
            link.href = url;
            link.download = `cliente-${id}.json`;
            link.click();
            URL.revokeObjectURL(url);
            notify.success("Dados exportados", "A exportação fica registrada na auditoria.");
        } catch (erro) {
            notify.error("Não deu para exportar", errorMessage(erro));
        }
    }

    if (consulta.isLoading) {
        return (
            <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
                <SkeletonCard lines={3} chips={2} buttons={2} />
                <SkeletonCard lines={4} />
            </div>
        );
    }

    if (consulta.isError || !cliente) {
        return (
            <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
                <ErrorState error={consulta.error} title="Não deu para abrir o cliente." onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />
                <Button color="secondary" size="lg" className="min-h-11 self-start" onClick={() => navigate("/clientes")}>
                    Voltar para Clientes
                </Button>
            </div>
        );
    }

    const telefone = cliente.telefone ?? cliente.telefoneMascarado;
    const Icone = cliente.tipo === "Company" ? Building02 : User01;
    const podeEditar = can("clientes.editar");

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-4">
                <div className="flex items-start gap-3">
                    <span className="flex size-11 shrink-0 items-center justify-center rounded-full bg-brand-primary text-fg-brand-primary">
                        <Icone className="size-5" />
                    </span>
                    <div className="flex min-w-0 flex-col gap-1">
                        <div className="flex flex-wrap items-center gap-2">
                            <h1 className="text-display-xs font-semibold text-primary">{cliente.nomeFantasia || cliente.nome}</h1>
                            {/* Selo de nível na ficha (NIVEIS §1.5; API §25): `md` porque aqui é
                                cabeçalho, não linha de lista. O nome e a cor da marca Cliente+ vêm
                                no próprio selo — a oficina pode tê-la chamado de "Parceiro". */}
                            <SelosDoCliente selo={cliente.selo} nomeVip={cliente.selo?.vipNome} corVip={cliente.selo?.vipCor} size="md" />
                            <Badge color="gray" size="sm" type="modern">
                                {cliente.tipoRotulo}
                            </Badge>
                            {!cliente.ativo && (
                                <Badge color="gray" size="sm" type="pill-color">
                                    Inativo
                                </Badge>
                            )}
                        </div>
                        <p className="text-md text-tertiary">
                            {cliente.nomeFantasia ? `${cliente.nome} · ` : ""}
                            <span className="tabular-nums">{telefone ?? "sem telefone"}</span>
                            {cliente.temWhatsApp && " · recebe WhatsApp"}
                        </p>
                    </div>
                </div>

                {/* Ações no topo: no celular ficam logo abaixo do nome, roláveis na horizontal. */}
                <div className="-mx-4 flex gap-2 overflow-x-auto px-4 pb-1 sm:mx-0 sm:flex-wrap sm:px-0">
                    {cliente.telefone && (
                        <Button color="secondary" size="md" iconLeading={Phone} href={telLink(cliente.telefone) ?? undefined} className="min-h-11 shrink-0">
                            Ligar
                        </Button>
                    )}
                    {cliente.telefone && cliente.temWhatsApp && (
                        <Button
                            color="secondary"
                            size="md"
                            iconLeading={MessageChatCircle}
                            href={whatsAppLink(cliente.telefone) ?? undefined}
                            target="_blank"
                            rel="noreferrer"
                            className="min-h-11 shrink-0"
                        >
                            WhatsApp
                        </Button>
                    )}
                    <Can permission="os.criar">
                        <Button size="md" iconLeading={Plus} href={`/os/nova?clienteId=${cliente.id}`} className="min-h-11 shrink-0">
                            Nova entrada
                        </Button>
                    </Can>
                    <Can permission="agenda.editar">
                        <Button color="secondary" size="md" iconLeading={Calendar} href={`/agenda?clienteId=${cliente.id}`} className="min-h-11 shrink-0">
                            Agendar
                        </Button>
                    </Can>
                    {podeEditar && (
                        <Button color="secondary" size="md" iconLeading={Edit03} className="min-h-11 shrink-0" onClick={() => setEditarAberto(true)}>
                            Editar
                        </Button>
                    )}
                </div>
            </header>

            <div className="flex flex-col gap-4 lg:grid lg:grid-cols-3 lg:items-start">
                <div className="flex flex-col gap-4 lg:col-span-2">
                    <Secao titulo="Dados do cliente">
                        <dl className="grid grid-cols-2 gap-4 sm:grid-cols-3">
                            <Dado rotulo={cliente.tipo === "Company" ? "CNPJ" : "CPF"} valor={cliente.documentoFormatado} />
                            <Dado rotulo="E-mail" valor={cliente.email} />
                            {cliente.tipo === "Individual" && <Dado rotulo="Nascimento" valor={formatarData(cliente.nascimento)} />}
                            <Dado rotulo="Segundo telefone" valor={cliente.telefone2} />
                            <Dado rotulo="Canal preferido" valor={cliente.canalPreferidoRotulo} />
                            <Dado rotulo="Como chegou" valor={cliente.origem} />
                            <Dado
                                rotulo="Endereço"
                                valor={
                                    [cliente.endereco.logradouro, cliente.endereco.numero, cliente.endereco.bairro, cliente.endereco.cidade]
                                        .filter(Boolean)
                                        .join(", ") || null
                                }
                            />
                            <Dado rotulo="Desconto contratual" valor={cliente.descontoPadrao != null ? `${cliente.descontoPadrao}%` : null} />
                            <Dado rotulo="Última visita" valor={formatarData(cliente.resumo.ultimaVisita)} />
                        </dl>
                        {cliente.observacoes && <p className="rounded-lg bg-secondary p-3 text-sm whitespace-pre-line text-secondary">{cliente.observacoes}</p>}
                        {cliente.tags && cliente.tags.length > 0 && (
                            <div className="flex flex-wrap gap-2">
                                {cliente.tags.map((tag) => (
                                    <Badge key={tag} color="brand" size="sm" type="pill-color">
                                        {tag}
                                    </Badge>
                                ))}
                            </div>
                        )}
                    </Secao>

                    {cliente.tipo === "Company" && (
                        <Secao
                            titulo="Contatos"
                            descricao="Quem fala pela empresa e quem recebe as mensagens."
                            acao={
                                podeEditar ? (
                                    <Button color="secondary" size="sm" iconLeading={Plus} className="min-h-11" onClick={() => setContatoEmEdicao("novo")}>
                                        Contato
                                    </Button>
                                ) : undefined
                            }
                        >
                            {cliente.contatos.length === 0 ? (
                                <EmptyState
                                    compact
                                    illustration={false}
                                    title="Nenhum contato"
                                    description="Cadastre quem responde pela frota para as mensagens chegarem à pessoa certa."
                                />
                            ) : (
                                <ul className="flex flex-col divide-y divide-secondary">
                                    {cliente.contatos.map((contato) => (
                                        <li key={contato.id} className="flex items-start justify-between gap-3 py-3">
                                            <div className="flex min-w-0 flex-col">
                                                <span className="flex flex-wrap items-center gap-2 font-medium text-primary">
                                                    {contato.nome}
                                                    {contato.principal && (
                                                        <Badge color="brand" size="sm" type="pill-color">
                                                            Principal
                                                        </Badge>
                                                    )}
                                                </span>
                                                <span className="text-sm text-tertiary">
                                                    {[contato.relacao, contato.telefone ?? contato.telefoneMascarado].filter(Boolean).join(" · ")}
                                                </span>
                                                {!contato.recebeMensagens && <span className="text-xs text-quaternary">Não recebe mensagens</span>}
                                            </div>
                                            {podeEditar && (
                                                <div className="flex shrink-0 gap-1">
                                                    <Button
                                                        color="tertiary"
                                                        size="sm"
                                                        iconLeading={Edit03}
                                                        aria-label={`Editar ${contato.nome}`}
                                                        className="min-h-11 min-w-11"
                                                        onClick={() => setContatoEmEdicao(contato)}
                                                    />
                                                    <Button
                                                        color="tertiary-destructive"
                                                        size="sm"
                                                        iconLeading={Trash01}
                                                        aria-label={`Remover ${contato.nome}`}
                                                        className="min-h-11 min-w-11"
                                                        onClick={() => setContatoParaRemover(contato)}
                                                    />
                                                </div>
                                            )}
                                        </li>
                                    ))}
                                </ul>
                            )}
                        </Secao>
                    )}

                    {/* Slots de outros módulos: a ficha mostra o lugar, quem preenche é `veiculos` / `os`. */}
                    <Secao titulo="Veículos" descricao="Os carros deste cliente.">
                        <EmptyState
                            compact
                            illustration={false}
                            title={cliente.resumo.veiculos > 0 ? `${cliente.resumo.veiculos} veículo(s)` : "Nenhum veículo cadastrado"}
                            description="A lista de veículos vem do módulo Veículos."
                            action={can("veiculos.editar") ? { label: "Novo veículo", href: `/veiculos/novo?clienteId=${cliente.id}`, icon: Plus } : undefined}
                        />
                    </Secao>

                    <Secao titulo="Histórico de serviços" descricao="Ordens de serviço abertas e passadas.">
                        <EmptyState
                            compact
                            illustration={false}
                            title={cliente.resumo.osTotal > 0 ? `${cliente.resumo.osTotal} ordem(ns) de serviço` : "Nenhuma OS ainda"}
                            description="O histórico de OS vem do módulo Ordens de serviço."
                            action={can("os.ver") ? { label: "Ver no módulo OS", href: `/os?clienteId=${cliente.id}` } : undefined}
                        />
                    </Secao>
                </div>

                <div className="flex flex-col gap-4">
                    <Secao titulo="Consentimentos" descricao="O que a oficina pode enviar para este cliente.">
                        <ConsentToggle
                            finalidade="Transactional"
                            concedido={cliente.consentimentos.transacional}
                            isDisabled={!podeEditar}
                            isSaving={consentimento.isPending}
                            onChange={(concedido, evidencia) => consentimento.mutateAsync({ finalidade: "Transactional", concedido, evidencia })}
                        />
                        <ConsentToggle
                            finalidade="Marketing"
                            concedido={cliente.consentimentos.marketing}
                            isDisabled={!podeEditar}
                            isSaving={consentimento.isPending}
                            onChange={(concedido, evidencia) => consentimento.mutateAsync({ finalidade: "Marketing", concedido, evidencia })}
                        />

                        <Button
                            color="link-color"
                            size="sm"
                            iconLeading={Copy01}
                            className="self-start"
                            onClick={() =>
                                copyText(cliente.linkOptOut)
                                    .then(() => notify.success("Link copiado", "Cole numa mensagem para o cliente escolher o que recebe."))
                                    .catch(() => notify.warning("Não deu para copiar", cliente.linkOptOut))
                            }
                        >
                            Copiar link de preferências
                        </Button>

                        {cliente.historico.length > 0 && (
                            <div className="flex flex-col gap-2 border-t border-secondary pt-3">
                                <h3 className="text-xs font-semibold text-quaternary uppercase">Histórico</h3>
                                <ul className="flex flex-col gap-2">
                                    {cliente.historico.slice(0, 8).map((registro) => (
                                        <li key={registro.id} className="flex flex-col text-xs">
                                            <span className="text-secondary">
                                                {registro.concedido ? "Autorizou" : "Saiu de"} {registro.finalidadeRotulo.toLowerCase()}
                                            </span>
                                            <span className="text-quaternary">
                                                {formatarData(registro.em, true)} · {CONSENT_SOURCE_LABELS[registro.origem]}
                                                {registro.evidencia ? ` · ${registro.evidencia}` : ""}
                                            </span>
                                        </li>
                                    ))}
                                </ul>
                            </div>
                        )}
                    </Secao>

                    <Secao titulo="Resumo" aberta={false}>
                        <dl className="grid grid-cols-2 gap-4">
                            <Dado rotulo="OS abertas" valor={cliente.resumo.osAbertas} />
                            <Dado rotulo="OS no total" valor={cliente.resumo.osTotal} />
                            <Dado
                                rotulo="Ticket médio"
                                valor={
                                    cliente.resumo.ticketMedio != null
                                        ? cliente.resumo.ticketMedio.toLocaleString("pt-BR", { style: "currency", currency: "BRL" })
                                        : null
                                }
                            />
                            <Dado rotulo="NPS médio" valor={cliente.resumo.npsMedio != null ? cliente.resumo.npsMedio.toFixed(1) : null} />
                            {isModuleEnabled("financeiro") && (
                                <Dado
                                    rotulo="Saldo em aberto"
                                    valor={
                                        cliente.resumo.saldoEmAberto != null
                                            ? cliente.resumo.saldoEmAberto.toLocaleString("pt-BR", { style: "currency", currency: "BRL" })
                                            : null
                                    }
                                />
                            )}
                        </dl>
                        <p className="text-xs text-quaternary">Cadastrado em {formatarData(cliente.criadoEm)}.</p>
                    </Secao>

                    <Can permission={["clientes.exportar", "clientes.anonimizar"]}>
                        <Secao titulo="Dados pessoais (LGPD)" descricao="Ações registradas na auditoria." aberta={false}>
                            <Can permission="clientes.exportar">
                                <Button color="secondary" size="md" iconLeading={Download01} className="min-h-11" onClick={exportar}>
                                    Exportar dados do cliente
                                </Button>
                            </Can>
                            {podeEditar && cliente.ativo && (
                                <Button color="secondary" size="md" iconLeading={UserX01} className="min-h-11" onClick={() => setConfirmacao("desativar")}>
                                    Desativar cliente
                                </Button>
                            )}
                            {podeEditar && !cliente.ativo && (
                                <Button
                                    color="secondary"
                                    size="md"
                                    className="min-h-11"
                                    isLoading={alterarAtivo.isPending}
                                    showTextWhileLoading
                                    onClick={() => alterarAtivo.mutate(true)}
                                >
                                    Reativar cliente
                                </Button>
                            )}
                            <Can permission="clientes.anonimizar">
                                <Button
                                    color="secondary-destructive"
                                    size="md"
                                    iconLeading={Trash01}
                                    className="min-h-11"
                                    onClick={() => setConfirmacao("anonimizar")}
                                >
                                    Anonimizar dados pessoais
                                </Button>
                            </Can>
                        </Secao>
                    </Can>
                </div>
            </div>

            <CustomerFormSheet open={editarAberto} onClose={() => setEditarAberto(false)} cliente={cliente} />

            <ContatoFormSheet
                open={contatoEmEdicao !== null}
                onClose={() => setContatoEmEdicao(null)}
                clienteId={cliente.id}
                contato={contatoEmEdicao === "novo" ? null : contatoEmEdicao}
            />

            <ConfirmModal
                isOpen={confirmacao === "anonimizar"}
                icon={Trash01}
                title="Anonimizar os dados deste cliente?"
                confirmLabel="Anonimizar"
                busy={anonimizar.isPending}
                onConfirm={() => anonimizar.mutate()}
                onClose={() => setConfirmacao(null)}
            >
                Nome, telefone, documento, e-mail e endereço são apagados e os links já enviados param de funcionar. As ordens de serviço e o financeiro
                continuam. Não dá para desfazer.
            </ConfirmModal>

            <ConfirmModal
                isOpen={confirmacao === "desativar"}
                icon={UserX01}
                title="Desativar este cliente?"
                confirmLabel="Desativar"
                busy={alterarAtivo.isPending}
                onConfirm={() => alterarAtivo.mutate(false)}
                onClose={() => setConfirmacao(null)}
            >
                Ele sai das buscas e do Radar, mas o histórico continua. Dá para reativar depois.
            </ConfirmModal>

            <ConfirmModal
                isOpen={!!contatoParaRemover}
                icon={Trash01}
                title={`Remover ${contatoParaRemover?.nome ?? "contato"}?`}
                confirmLabel="Remover"
                busy={removerContato.isPending}
                onConfirm={() => contatoParaRemover && removerContato.mutate(contatoParaRemover.id)}
                onClose={() => setContatoParaRemover(null)}
            >
                O contato deixa de receber mensagens da oficina.
            </ConfirmModal>
        </div>
    );
}
