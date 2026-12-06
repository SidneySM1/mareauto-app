// /p/os/:token/imprimir · Impressão pública da OS (TELAS §3.10/§3.32). Sem sessão: o cliente abre o
// mesmo link do acompanhamento e imprime o comprovante.
//
// `GET /api/public/os/{token}/imprimir` devolve HTML pronto (API §7.1). Esta página o monta em React a
// partir do próprio acompanhamento, para não injetar HTML de terceiro no app e para a impressão seguir
// o `PrintLayout` da fundação (A4, `@media print`, sempre claro).
import { useParams } from "react-router";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle } from "@untitledui/icons";
import { PlateBadge } from "@/components/shared/plate-badge";
import { PrintLayout, PrintSection } from "@/components/shared/print-layout";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { osApi, osKeys } from "@/lib/api/os";
import { kmLabel, moneyLabel, osStatusPublicoLabel } from "@/lib/labels/os";

export default function PublicOsImprimirPage() {
    const { token = "" } = useParams();

    const consulta = useQuery({
        queryKey: osKeys.publico(token),
        queryFn: () => osApi.publico.obter(token),
        enabled: !!token,
        retry: false,
    });

    if (consulta.isLoading)
        return (
            <div className="p-6">
                <SkeletonCard lines={6} />
            </div>
        );

    if (consulta.isError || !consulta.data)
        return (
            <div className="mx-auto flex max-w-md flex-col items-center gap-3 p-6 text-center">
                <AlertTriangle className="size-8 text-fg-warning-primary" />
                <p className="text-md text-tertiary">Não conseguimos abrir este comprovante. Fale com a oficina.</p>
            </div>
        );

    const { oficina, os, veiculo, itensAprovados, garantias, termo, entrega } = consulta.data;

    return (
        <PrintLayout
            title={`Ordem de serviço #${os.numero}`}
            subtitle={osStatusPublicoLabel(os.status)}
            oficina={{ nome: oficina.nome, logoUrl: oficina.logoUrl, telefone: oficina.telefone, endereco: oficina.endereco }}
        >
            <PrintSection title="Veículo">
                <dl className="grid grid-cols-2 gap-x-6 gap-y-2 text-sm sm:grid-cols-3">
                    <Campo rotulo="Veículo" valor={`${veiculo.marca} ${veiculo.familia}`} />
                    <Campo rotulo="Modelo" valor={veiculo.modelo} />
                    <Campo rotulo="Ano" valor={veiculo.anoModelo ? String(veiculo.anoModelo) : "—"} />
                    <Campo rotulo="Km de entrada" valor={kmLabel(os.kmEntrada)} />
                </dl>
                <div className="mt-2">
                    <PlateBadge plate={veiculo.placa} format={veiculo.formatoPlaca} size="md" />
                </div>
            </PrintSection>

            {os.queixa && (
                <PrintSection title="O que foi relatado">
                    <p className="text-sm whitespace-pre-wrap">{os.queixa}</p>
                </PrintSection>
            )}

            {itensAprovados.length > 0 && (
                <PrintSection title="Serviços autorizados">
                    <table className="w-full text-sm">
                        <thead>
                            <tr className="text-left">
                                <th className="py-1">Descrição</th>
                                <th className="py-1">Qtd</th>
                                <th className="py-1 text-right">Total</th>
                            </tr>
                        </thead>
                        <tbody>
                            {itensAprovados.map((item, i) => (
                                <tr key={`${item.descricao}-${i}`}>
                                    <td className="py-0.5">{item.descricao}</td>
                                    <td className="py-0.5 tabular-nums">{item.quantidade}</td>
                                    <td className="py-0.5 text-right tabular-nums">{item.valorTotal !== null ? moneyLabel(item.valorTotal) : "—"}</td>
                                </tr>
                            ))}
                        </tbody>
                    </table>
                </PrintSection>
            )}

            {garantias.length > 0 && (
                <PrintSection title="Garantias">
                    <ul className="list-disc pl-5 text-sm">
                        {garantias.map((g, i) => (
                            <li key={`${g.descricao}-${i}`}>
                                {g.descricao} · até {g.ate ? new Date(g.ate).toLocaleDateString("pt-BR") : "—"}
                                {g.ateKm ? ` ou ${kmLabel(g.ateKm)}` : ""}
                            </li>
                        ))}
                    </ul>
                </PrintSection>
            )}

            {(termo?.aceitoEm || entrega?.assinadoEm) && (
                <PrintSection title="Aceite">
                    <p className="text-sm">
                        Termo aceito em {new Date((entrega?.assinadoEm ?? termo?.aceitoEm)!).toLocaleString("pt-BR")}.
                    </p>
                </PrintSection>
            )}

            <PrintSection title="Contato da oficina">
                <p className="text-sm">
                    {oficina.nome}
                    {oficina.telefone ? ` · ${oficina.telefone}` : ""}
                    {oficina.endereco ? ` · ${oficina.endereco}` : ""}
                </p>
            </PrintSection>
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
