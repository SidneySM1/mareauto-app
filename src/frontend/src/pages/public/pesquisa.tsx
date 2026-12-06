// /p/pesquisa/:token · Pesquisa de satisfação (TELAS §3.32; API §19; SAT-01a).
//
// Esta é a tela que o cliente da oficina abre no celular, pelo link que chega no WhatsApp. Ela é
// pública (sem sessão), roda dentro do WebView do WhatsApp e é a única página do sistema que uma
// pessoa de fora vê — então ela manda nas decisões, e não o contrário:
//
//  · UMA pergunta, UMA ação. Nota 0–10 em botões de 56 px (ScorePicker), comentário opcional e
//    Enviar. Nada de login, nada de menu, nada de rolagem para achar o botão em 390 px.
//  · Enviar só habilita depois da nota: o comentário é enfeite, a nota é o dado.
//  · Depois de responder, a tela TROCA de conteúdo (não mostra toast): agradecimento com o texto que
//    o próprio backend escolheu pela faixa da nota, e o convite para avaliar no Google quando a nota
//    é ≥ 9 e a oficina configurou o link.
//  · Link inválido/expirado e pesquisa já respondida são estados de primeira classe, não erro técnico.
//  · `retry: false` de propósito: link ruim não melhora tentando de novo, e o cliente ficaria olhando
//    um spinner.
import { useEffect, useState } from "react";
import { useParams } from "react-router";
import { useMutation, useQuery } from "@tanstack/react-query";
import { AlertTriangle, CheckCircle, MessageSmileCircle, Star01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { ScorePicker } from "@/components/features/pesquisa/score-picker";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { ApiError, errorMessage } from "@/lib/api";
import { pesquisasApi, pesquisasKeys } from "@/lib/api/pesquisas";
import { NPS_CATEGORY_LABELS, npsCategoryDe, pesquisaDataFormatada } from "@/lib/labels/pesquisa";

const MAX_COMENTARIO = 500;

export default function PesquisaPublicaPage() {
    const { token = "" } = useParams();

    const consulta = useQuery({
        queryKey: pesquisasKeys.publica(token),
        queryFn: () => pesquisasApi.publica.obter(token),
        enabled: !!token,
        retry: false,
    });

    const [nota, setNota] = useState<number | null>(null);
    const [comentario, setComentario] = useState("");

    // Pesquisa já respondida (o cliente reabriu o link): a tela entra em modo leitura com a nota dele.
    useEffect(() => {
        if (consulta.data?.respondida && consulta.data.nota !== null) {
            setNota(consulta.data.nota);
            setComentario(consulta.data.comentario ?? "");
        }
    }, [consulta.data]);

    const enviar = useMutation({
        mutationFn: () => pesquisasApi.publica.responder(token, { nota: nota!, comentario: comentario.trim() || null }),
    });

    const pesquisa = consulta.data;
    const oficina = pesquisa?.oficina;
    const nomeOficina = oficina?.nome ?? "a oficina";

    // Já respondida: ou veio assim do servidor, ou acabou de ser enviada, ou o 409 chegou numa corrida.
    const jaRespondeu = enviar.isSuccess || !!pesquisa?.respondida || (enviar.error instanceof ApiError && enviar.error.status === 409);

    const obrigado = enviar.data?.obrigado ?? (pesquisa?.respondida ? `Obrigado! Sua resposta já está com a ${nomeOficina}.` : null);
    const linkAvaliacao = enviar.data?.linkAvaliacao ?? pesquisa?.linkAvaliacao ?? null;

    // py-6 e gap-4 (e não 8/6): com a pergunta, os 11 botões, o comentário e o Enviar, é o que faz a
    // tela caber em 390×640 sem rolagem — o botão não pode nascer abaixo da dobra.
    return (
        <main className="min-h-dvh bg-secondary px-4 py-6">
            <div className="mx-auto flex w-full max-w-md flex-col gap-4">
                <header className="flex flex-col items-center gap-2 text-center">
                    {oficina?.logoUrl ? (
                        <img src={oficina.logoUrl} alt={oficina.nome} className="h-10 w-auto object-contain" />
                    ) : (
                        <span className="text-lg font-semibold text-primary">{oficina?.nome ?? "Maré Auto"}</span>
                    )}
                    {pesquisa && (
                        <p className="text-sm text-tertiary">
                            {pesquisa.veiculo}
                            {pesquisa.placa ? ` · ${pesquisa.placa}` : ""}
                            {pesquisa.osNumero ? ` · OS #${pesquisa.osNumero}` : ""}
                        </p>
                    )}
                </header>

                {consulta.isLoading && <SkeletonCard lines={4} buttons={1} />}

                {consulta.isError && <LinkInvalido error={consulta.error} />}

                {/* ── Agradecimento (depois de responder, ou link reaberto) ── */}
                {pesquisa && jaRespondeu && (
                    <section className="flex flex-col items-center gap-4 rounded-2xl bg-primary p-6 text-center shadow-xs">
                        <CheckCircle className="size-10 text-fg-success-primary" />
                        <div className="flex flex-col gap-1">
                            <h1 className="text-xl font-semibold text-primary">Resposta recebida</h1>
                            <p className="text-sm text-tertiary">{obrigado}</p>
                        </div>

                        {nota !== null && (
                            <p className="text-sm text-secondary">
                                Sua nota: <strong className="text-primary tabular-nums">{nota}</strong> de 10 ·{" "}
                                {NPS_CATEGORY_LABELS[npsCategoryDe(nota)]}
                            </p>
                        )}

                        {pesquisa.respondida && pesquisa.respondidaEm && !enviar.isSuccess && (
                            <p className="text-xs text-quaternary">Respondida em {pesquisaDataFormatada(pesquisa.respondidaEm)}.</p>
                        )}

                        {/* Promotor com link configurado: o pedido de avaliação pública vem AQUI, não na mensagem. */}
                        {linkAvaliacao && (
                            <div className="flex w-full flex-col gap-2 border-t border-secondary pt-4">
                                <p className="text-sm text-tertiary">Ajuda a {nomeOficina} deixando essa nota no Google também?</p>
                                <Button size="lg" href={linkAvaliacao} target="_blank" rel="noreferrer" iconLeading={Star01} className="min-h-12 w-full">
                                    Avaliar no Google
                                </Button>
                            </div>
                        )}
                    </section>
                )}

                {/* ── Formulário (ainda não respondida) ── */}
                {pesquisa && !jaRespondeu && (
                    <section className="flex flex-col gap-4 rounded-2xl bg-primary p-5 shadow-xs">
                        <h1 className="text-lg font-semibold text-primary">{pesquisa.perguntaTexto}</h1>

                        <ScorePicker aria-label={pesquisa.perguntaTexto} value={nota} onChange={setNota} isDisabled={enviar.isPending} />

                        <div className="flex flex-col gap-1.5">
                            {/* Rótulo e contador na mesma linha: economiza uma linha de altura na dobra. */}
                            <div className="flex items-baseline justify-between gap-2">
                                <label htmlFor="comentario" className="text-sm font-medium text-secondary">
                                    Quer contar o motivo? <span className="font-normal text-tertiary">(opcional)</span>
                                </label>
                                {comentario.length > 0 && (
                                    <span className="text-xs text-quaternary tabular-nums">
                                        {comentario.length}/{MAX_COMENTARIO}
                                    </span>
                                )}
                            </div>
                            <textarea
                                id="comentario"
                                value={comentario}
                                onChange={(evento) => setComentario(evento.target.value.slice(0, MAX_COMENTARIO))}
                                rows={2}
                                maxLength={MAX_COMENTARIO}
                                placeholder="O que foi bom ou o que podia ser melhor"
                                disabled={enviar.isPending}
                                className="block field-sizing-content max-h-32 w-full resize-none rounded-lg bg-primary px-3 py-2.5 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset placeholder:text-placeholder focus:ring-2 focus:ring-brand disabled:bg-disabled_subtle"
                            />
                        </div>

                        <Button
                            size="lg"
                            className="min-h-12 w-full"
                            onClick={() => enviar.mutate()}
                            isDisabled={nota === null || enviar.isPending}
                            isLoading={enviar.isPending}
                            showTextWhileLoading
                        >
                            {nota === null ? "Escolha uma nota" : "Enviar resposta"}
                        </Button>

                        {enviar.isError && !jaRespondeu && (
                            <p role="alert" className="text-center text-sm text-error-primary">
                                {errorMessage(enviar.error, "Não deu para enviar. Tente de novo.")}
                            </p>
                        )}
                    </section>
                )}

                {oficina?.telefone && (
                    <footer className="text-center text-sm text-tertiary">
                        <a
                            href={`https://wa.me/${oficina.telefone}`}
                            target="_blank"
                            rel="noreferrer"
                            className="inline-flex min-h-11 items-center gap-2 font-semibold text-brand-secondary"
                        >
                            <MessageSmileCircle className="size-4" />
                            Falar com a {oficina.nome}
                        </a>
                    </footer>
                )}
            </div>
        </main>
    );
}

/** Link ruim: texto genérico (FUN-11 — não se confirma se a pesquisa existe) com saída útil. */
function LinkInvalido({ error }: { error: unknown }) {
    const apiError = error instanceof ApiError ? error : null;
    const expirado = apiError?.status === 410 || apiError?.code === "link_expirado";

    return (
        <section className="flex flex-col items-center gap-3 rounded-2xl bg-primary p-6 text-center shadow-xs">
            <AlertTriangle className="size-8 text-fg-warning-primary" />
            <h1 className="text-md font-semibold text-primary">{expirado ? "Este link expirou" : "Este link não funciona mais"}</h1>
            <p className="text-sm text-tertiary">
                {apiError?.status === 404 || expirado
                    ? "O link pode ter expirado ou sido substituído. Peça um novo para a oficina."
                    : errorMessage(error, "Tente de novo em instantes.")}
            </p>
        </section>
    );
}
