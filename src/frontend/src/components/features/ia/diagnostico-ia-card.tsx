// IA-01 — diagnóstico preliminar da queixa (IA.md §4), no detalhe da OS, para o mecânico.
//
// A REGRA DE TELA QUE MANDA AQUI: isto é APOIO, NÃO LAUDO. Por isso o bloco
//   1. nunca se chama "diagnóstico", e sim "sugestão da IA";
//   2. carrega o aviso `IA_AVISO_DE_APOIO` EM CIMA do conteúdo, não escondido no rodapé;
//   3. não tem nenhum botão que grave diagnóstico, crie item de orçamento ou mude a prioridade da
//      OS. O que ele oferece é COPIAR o texto, para a pessoa colar no campo de diagnóstico e
//      editar. Um botão "aplicar" transformaria sugestão em laudo assinado por ninguém.
//
// Sem IA (desligada, sem chave, sem crédito, fora do ar ou respondendo fora do formato) o backend
// devolve `fallback: true` com o que inspecionar a partir das pistas da queixa: o bloco continua
// útil e diz de onde veio o texto.
import { useState } from "react";
import { useMutation } from "@tanstack/react-query";
import { AlertTriangle, Copy01, Stars02 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import { type DiagnosticoDaIa, iaApi } from "@/lib/api/ia";
import {
    IA_AVISO_DE_APOIO,
    IA_PROBABILIDADE_COLORS,
    IA_PROBABILIDADE_LABELS,
    IA_ROTULO_FALLBACK,
    IA_ROTULO_IA,
    iaSistemaLabel,
    iaUrgenciaColor,
    iaUrgenciaLabel,
} from "@/lib/labels/ia";
import { notify } from "@/lib/notify";
import { copyText } from "@/utils/copy-text";

export interface DiagnosticoIaCardProps {
    osId: string;
    /** Queixa do cliente: sem ela não há o que estruturar. */
    queixa: string;
    /** Relato ainda não salvo (ex.: campo em edição); vazio usa a queixa gravada na OS. */
    textoNaoSalvo?: string | null;
    /** Motivo de a IA estar indisponível, vindo de `GET /api/ia/estado` (opcional). */
    motivoDaIa?: string | null;
}

export function DiagnosticoIaCard({ osId, queixa, textoNaoSalvo, motivoDaIa }: DiagnosticoIaCardProps) {
    const [resultado, setResultado] = useState<DiagnosticoDaIa | null>(null);

    const estruturar = useMutation({
        mutationFn: () => iaApi.diagnostico(osId, { texto: textoNaoSalvo?.trim() || null }),
        onSuccess: setResultado,
        // 403/404/429 são erros de verdade; falha de IA não chega aqui (vem como `fallback`).
        onError: (e) => notify.error("Não deu para montar a sugestão", errorMessage(e)),
    });

    const temQueixa = (textoNaoSalvo?.trim() || queixa || "").trim().length > 2;

    async function copiar() {
        if (!resultado) return;
        try {
            await copyText(comoTexto(resultado));
            notify.success("Sugestão copiada", "Cole no campo de diagnóstico e ajuste o que precisar.");
        } catch {
            notify.warning("Não deu para copiar", "Selecione o texto e copie na mão.");
        }
    }

    return (
        <section className="flex flex-col gap-3 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset">
            <div className="flex flex-wrap items-start justify-between gap-2">
                <div className="flex flex-col gap-0.5">
                    <h3 className="text-md font-semibold text-primary">Sugestão da IA para o diagnóstico</h3>
                    <p className="text-xs text-tertiary">Hipóteses, o que inspecionar e o que perguntar ao cliente — a partir da queixa e do histórico.</p>
                </div>
                <Button
                    color="secondary"
                    size="sm"
                    className="min-h-11"
                    iconLeading={Stars02}
                    isDisabled={!temQueixa}
                    isLoading={estruturar.isPending}
                    showTextWhileLoading
                    onClick={() => estruturar.mutate()}
                >
                    {resultado ? "Gerar de novo" : "Sugerir hipóteses"}
                </Button>
            </div>

            {!temQueixa && <p className="text-sm text-tertiary">Escreva o relato do cliente na queixa para a IA poder sugerir por onde começar.</p>}

            {temQueixa && !resultado && !estruturar.isPending && (
                <p className="text-sm text-tertiary">{motivoDaIa ?? "A sugestão é apoio ao seu diagnóstico. Nada daqui é salvo sem você."}</p>
            )}

            {estruturar.isPending && <SkeletonList count={3} variant="line" />}

            {resultado && !estruturar.isPending && (
                <div className="flex flex-col gap-4">
                    {/* O aviso vem ANTES do conteúdo: quem lê rápido tem de ler isto primeiro. */}
                    <div className="flex items-start gap-2 rounded-lg bg-secondary p-3 text-sm text-secondary">
                        <AlertTriangle className="mt-0.5 size-4 shrink-0 text-warning-primary" />
                        <span>{IA_AVISO_DE_APOIO}</span>
                    </div>

                    <div className="flex flex-wrap items-center gap-2">
                        <Badge size="sm" color={resultado.fallback ? "gray" : "brand"} type="pill-color">
                            {resultado.fallback ? IA_ROTULO_FALLBACK : IA_ROTULO_IA}
                        </Badge>
                        <Badge size="sm" color={iaUrgenciaColor(resultado.urgencia)} type="pill-color">
                            {iaUrgenciaLabel(resultado.urgencia)}
                        </Badge>
                        {resultado.sistemasProvaveis.map((sistema) => (
                            <Badge key={sistema} size="sm" color="gray" type="modern">
                                {iaSistemaLabel(sistema)}
                            </Badge>
                        ))}
                    </div>

                    {resultado.motivo && <p className="text-sm text-tertiary">{resultado.motivo}</p>}

                    {resultado.prioridadeSugerida === "Urgent" && (
                        <p className="rounded-lg bg-error-primary px-3 py-2 text-sm font-medium text-error-primary">
                            A IA entendeu que o carro não deveria rodar assim. Avalie marcar a OS como urgente — a mudança de prioridade é sua, não dela.
                        </p>
                    )}

                    <Lista titulo="Sintomas que a IA entendeu" itens={resultado.sintomas} />

                    {resultado.hipoteses.length > 0 && (
                        <div className="flex flex-col gap-2">
                            <h4 className="text-sm font-semibold text-secondary">Hipóteses</h4>
                            <ul className="flex flex-col gap-2">
                                {resultado.hipoteses.map((hipotese, indice) => (
                                    <li key={`${hipotese.descricao}-${indice}`} className="flex flex-wrap items-center gap-2 rounded-lg bg-secondary px-3 py-2">
                                        <Badge size="sm" color={IA_PROBABILIDADE_COLORS[hipotese.probabilidade] ?? "gray"}>
                                            {IA_PROBABILIDADE_LABELS[hipotese.probabilidade] ?? "Média"}
                                        </Badge>
                                        <span className="text-sm text-primary">{hipotese.descricao}</span>
                                    </li>
                                ))}
                            </ul>
                        </div>
                    )}

                    <Lista titulo="O que inspecionar" itens={resultado.verificacoesRecomendadas} ordenada />
                    <Lista titulo="O que perguntar ao cliente" itens={resultado.perguntasAoCliente} />

                    <div className="mt-auto flex flex-wrap gap-2">
                        <Button color="secondary" size="md" className="min-h-11" iconLeading={Copy01} onClick={() => void copiar()}>
                            Copiar para o diagnóstico
                        </Button>
                    </div>
                </div>
            )}
        </section>
    );
}

function Lista({ titulo, itens, ordenada }: { titulo: string; itens: string[]; ordenada?: boolean }) {
    if (itens.length === 0) return null;

    const classe = "flex flex-col gap-1.5 text-sm text-primary";
    const linhas = itens.map((item, indice) => (
        <li key={`${item}-${indice}`} className="flex gap-2">
            <span aria-hidden="true" className="shrink-0 text-tertiary tabular-nums">
                {ordenada ? `${indice + 1}.` : "·"}
            </span>
            <span className="break-words">{item}</span>
        </li>
    ));

    return (
        <div className="flex flex-col gap-2">
            <h4 className="text-sm font-semibold text-secondary">{titulo}</h4>
            {ordenada ? <ol className={classe}>{linhas}</ol> : <ul className={classe}>{linhas}</ul>}
        </div>
    );
}

/** Versão em texto corrido, para colar no campo de diagnóstico e editar. */
export function comoTexto(d: DiagnosticoDaIa): string {
    const partes: string[] = [];

    if (d.sintomas.length) partes.push(`Sintomas: ${d.sintomas.join("; ")}.`);
    if (d.sistemasProvaveis.length) partes.push(`Sistemas prováveis: ${d.sistemasProvaveis.map(iaSistemaLabel).join(", ")}.`);
    if (d.hipoteses.length)
        partes.push(
            `Hipóteses: ${d.hipoteses.map((h) => `${h.descricao} (${(IA_PROBABILIDADE_LABELS[h.probabilidade] ?? "Média").toLowerCase()})`).join("; ")}.`,
        );
    if (d.verificacoesRecomendadas.length) partes.push(`Verificar: ${d.verificacoesRecomendadas.map((v, i) => `${i + 1}) ${v}`).join(" ")}`);
    if (d.perguntasAoCliente.length) partes.push(`Perguntar ao cliente: ${d.perguntasAoCliente.join(" ")}`);

    partes.push(`Urgência sugerida: ${iaUrgenciaLabel(d.urgencia)}.`);
    partes.push(d.fallback ? "(Sugestão automática por regras — revise.)" : "(Sugestão da IA — revise.)");

    return partes.join("\n");
}
