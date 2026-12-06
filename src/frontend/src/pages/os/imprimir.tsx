// /os/:id/imprimir · Impressão da OS (TELAS §3.10, OS-14). Sem layout de app: `PrintLayout` já cuida
// de `@media print`, A4 e do botão "Imprimir / Salvar PDF" (`window.print()`).
// Conteúdo: oficina, OS, cliente, veículo, km, queixa, check-in (checklist, avarias, pertences, fotos
// em miniatura), orçamento, termo e aceites com hash curto, garantias, pagamentos e nota fiscal.
import { useParams } from "react-router";
import { useQuery } from "@tanstack/react-query";
import { AcceptanceSummary } from "@/components/shared/acceptance-summary";
import { DamageMap } from "@/components/shared/damage-map";
import { ErrorState } from "@/components/shared/error-state";
import { PlateBadge } from "@/components/shared/plate-badge";
import { PrintLayout, PrintSection } from "@/components/shared/print-layout";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { osApi, osKeys } from "@/lib/api/os";
import { useAuth } from "@/lib/auth";
import { SERVICE_ORDER_ORIGIN_LABELS, SERVICE_ORDER_STATUS_LABELS } from "@/lib/labels/base";
import { URGENCY_LABELS } from "@/lib/labels/base";
import {
    FISCAL_DOCUMENT_TYPE_LABELS,
    dataCurta,
    dataHora,
    fuelLevelLabel,
    kmLabel,
    moneyLabel,
} from "@/lib/labels/os";
import { useSettings } from "@/lib/settings";

export default function OsImprimirPage() {
    const { id = "" } = useParams();
    const { tenant } = useAuth();
    const { oficina } = useSettings();

    const consulta = useQuery({
        queryKey: osKeys.detalhe(tenant?.id, id),
        queryFn: () => osApi.obter(id),
        enabled: !!id,
    });

    if (consulta.isError)
        return (
            <div className="p-6">
                <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />
            </div>
        );

    if (consulta.isLoading || !consulta.data)
        return (
            <div className="p-6">
                <SkeletonCard lines={6} />
            </div>
        );

    const { os, checkin, anexos, aceites, itens, garantias, pagamentos } = consulta.data;
    const fotos = anexos.filter((a) => a.kind === "Photo" && (a.url || a.thumbnailUrl));
    const aprovados = itens.filter((i) => i.aprovacao === "Approved");
    const recusados = itens.filter((i) => i.aprovacao === "Rejected" || i.aprovacao === "Deferred");

    return (
        <PrintLayout
            title={`Ordem de serviço #${os.numero}`}
            subtitle={`${SERVICE_ORDER_STATUS_LABELS[os.status]} · aberta em ${dataCurta(os.criadaEm)}`}
            oficina={
                oficina
                    ? {
                          nome: oficina.nomeFantasia || oficina.nome,
                          logoUrl: oficina.logoUrl,
                          telefone: oficina.telefone,
                          cnpj: oficina.cnpj,
                          endereco: [oficina.endereco?.logradouro, oficina.endereco?.numero, oficina.endereco?.bairro, oficina.endereco?.cidade]
                              .filter(Boolean)
                              .join(", "),
                      }
                    : (tenant && { nome: tenant.nome, logoUrl: tenant.logoUrl, telefone: tenant.telefone }) || null
            }
        >
            <PrintSection title="Cliente e veículo">
                <dl className="grid grid-cols-2 gap-x-6 gap-y-2 text-sm sm:grid-cols-3">
                    <Campo rotulo="Cliente" valor={os.cliente.nome} />
                    <Campo rotulo="Telefone" valor={os.cliente.telefone ?? os.cliente.telefoneMascarado ?? "—"} />
                    <Campo rotulo="Origem" valor={SERVICE_ORDER_ORIGIN_LABELS[os.origem]} />
                    <Campo
                        rotulo="Veículo"
                        valor={`${os.veiculo.marca} ${os.veiculo.modelo}${os.veiculo.anoModelo ? ` ${os.veiculo.anoModelo}` : ""}`}
                    />
                    <Campo rotulo="Cor" valor={os.veiculo.cor ?? "—"} />
                    <Campo rotulo="Km entrada" valor={kmLabel(os.kmEntrada ?? checkin?.km ?? null)} />
                    <Campo rotulo="Km saída" valor={kmLabel(os.kmSaida)} />
                    <Campo rotulo="Combustível" valor={fuelLevelLabel(os.combustivelEntrada ?? checkin?.combustivel ?? null)} />
                    <Campo rotulo="Responsável" valor={os.mecanico?.nome ?? "—"} />
                </dl>
                <div className="mt-2">
                    <PlateBadge plate={os.veiculo.placa} format={os.veiculo.formatoPlaca} size="md" />
                </div>
            </PrintSection>

            <PrintSection title="O que o cliente relatou">
                <p className="text-sm whitespace-pre-wrap">{os.queixa || "—"}</p>
                {os.diagnostico && (
                    <>
                        <p className="mt-2 text-xs font-semibold uppercase">Diagnóstico</p>
                        <p className="text-sm whitespace-pre-wrap">{os.diagnostico}</p>
                    </>
                )}
            </PrintSection>

            {checkin && (
                <PrintSection title="Check-in">
                    <dl className="grid grid-cols-2 gap-x-6 gap-y-2 text-sm sm:grid-cols-3">
                        <Campo rotulo="Realizado em" valor={dataHora(checkin.realizadoEm)} />
                        <Campo rotulo="Por" valor={checkin.realizadoPor?.nome ?? "—"} />
                        <Campo rotulo="Cliente presente" valor={checkin.clientePresente ? "Sim" : "Não"} />
                        <Campo rotulo="Deixado no carro" valor={checkin.itensDeixados ?? os.itensDeixados ?? "—"} />
                    </dl>

                    {checkin.checklist.length > 0 && (
                        <table className="mt-3 w-full text-sm">
                            <thead>
                                <tr className="text-left">
                                    <th className="py-1">Item</th>
                                    <th className="py-1">Estado</th>
                                    <th className="py-1">Observação</th>
                                </tr>
                            </thead>
                            <tbody>
                                {checkin.checklist.map((item) => (
                                    <tr key={item.id}>
                                        <td className="py-0.5">
                                            {item.rotulo}
                                            {item.posicaoPneu ? ` (${item.posicaoPneu})` : ""}
                                        </td>
                                        <td className="py-0.5">{item.estado}</td>
                                        <td className="py-0.5">{item.observacao ?? "—"}</td>
                                    </tr>
                                ))}
                            </tbody>
                        </table>
                    )}

                    {checkin.avarias.length > 0 && (
                        <div className="mt-3">
                            <p className="mb-2 text-xs font-semibold uppercase">Avarias registradas</p>
                            <DamageMap
                                readOnly
                                items={checkin.avarias.map((a) => ({
                                    key: a.id,
                                    zona: a.zona,
                                    tipo: a.tipo,
                                    severidade: a.severidade,
                                    descricao: a.descricao,
                                    preExistente: a.preExistente,
                                    fotoUrl: a.anexoUrl,
                                }))}
                            />
                        </div>
                    )}

                    {fotos.length > 0 && (
                        <div className="mt-3 grid grid-cols-4 gap-2">
                            {fotos.slice(0, 8).map((foto) => (
                                <img
                                    key={foto.id}
                                    src={foto.thumbnailUrl ?? foto.url ?? ""}
                                    alt={foto.legenda ?? ""}
                                    className="aspect-4/3 w-full rounded object-cover"
                                />
                            ))}
                        </div>
                    )}
                </PrintSection>
            )}

            {(aprovados.length > 0 || recusados.length > 0) && (
                <PrintSection title="Orçamento">
                    <table className="w-full text-sm">
                        <thead>
                            <tr className="text-left">
                                <th className="py-1">Descrição</th>
                                <th className="py-1">Qtd</th>
                                <th className="py-1">Urgência</th>
                                <th className="py-1 text-right">Total</th>
                            </tr>
                        </thead>
                        <tbody>
                            {aprovados.map((item) => (
                                <tr key={item.id}>
                                    <td className="py-0.5">{item.descricao}</td>
                                    <td className="py-0.5 tabular-nums">{item.quantidade}</td>
                                    <td className="py-0.5">{URGENCY_LABELS[item.urgencia]}</td>
                                    <td className="py-0.5 text-right tabular-nums">{moneyLabel(item.valorTotal)}</td>
                                </tr>
                            ))}
                        </tbody>
                    </table>

                    {recusados.length > 0 && (
                        <>
                            <p className="mt-3 text-xs font-semibold uppercase">Itens não autorizados pelo cliente</p>
                            <ul className="list-disc pl-5 text-sm">
                                {recusados.map((item) => (
                                    <li key={item.id}>
                                        {item.descricao} · {URGENCY_LABELS[item.urgencia]}
                                    </li>
                                ))}
                            </ul>
                        </>
                    )}

                    <dl className="mt-3 grid grid-cols-2 gap-x-6 gap-y-1 text-sm sm:grid-cols-4">
                        <Campo rotulo="Mão de obra" valor={moneyLabel(os.totalMaoDeObra)} />
                        <Campo rotulo="Peças" valor={moneyLabel(os.totalPecas)} />
                        <Campo rotulo="Desconto" valor={moneyLabel(os.totalDesconto)} />
                        <Campo rotulo="Total" valor={moneyLabel(os.total)} />
                    </dl>
                </PrintSection>
            )}

            {garantias.length > 0 && (
                <PrintSection title="Garantias">
                    <ul className="list-disc pl-5 text-sm">
                        {garantias.map((g) => (
                            <li key={g.id}>
                                {g.descricao} · até {dataCurta(g.ate)}
                                {g.ateKm ? ` ou ${kmLabel(g.ateKm)}` : ""}
                            </li>
                        ))}
                    </ul>
                </PrintSection>
            )}

            <PrintSection title="Termo e aceites">
                {os.fiscal?.tipo && os.fiscal.tipo !== "None" && (
                    <p className="mb-2 text-sm">
                        Nota fiscal: {FISCAL_DOCUMENT_TYPE_LABELS[os.fiscal.tipo]} {os.fiscal.numero ?? ""} · {dataCurta(os.fiscal.emitidaEm)}
                    </p>
                )}
                <AcceptanceSummary items={aceites} showSignature />
                {os.termoEntrega && <p className="mt-3 text-xs whitespace-pre-wrap">{os.termoEntrega}</p>}
            </PrintSection>

            {pagamentos && pagamentos.length > 0 && (
                <PrintSection title="Recibo">
                    <table className="w-full text-sm">
                        <tbody>
                            {pagamentos.map((p) => (
                                <tr key={p.id}>
                                    <td className="py-0.5">{p.metodoRotulo}</td>
                                    <td className="py-0.5">{dataCurta(p.em)}</td>
                                    <td className="py-0.5">{p.referencia ?? "—"}</td>
                                    <td className="py-0.5 text-right tabular-nums">{moneyLabel(p.valor)}</td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                    <p className="mt-2 text-sm">
                        Pago: {moneyLabel(os.totalPago)} de {moneyLabel(os.total)}
                    </p>
                </PrintSection>
            )}
        </PrintLayout>
    );
}

function Campo({ rotulo, valor }: { rotulo: string; valor: string }) {
    return (
        <div className="flex flex-col">
            <dt className="text-xs uppercase opacity-70">{rotulo}</dt>
            <dd className="font-medium">{valor}</dd>
        </div>
    );
}
