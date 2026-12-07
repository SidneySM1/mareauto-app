// Simular antes de salvar (NIVEIS §5.7; NIV-04; API §25.1).
//
// Isto é requisito, não enfeite. A régua dos níveis muda o atendimento de TODOS os clientes de uma
// vez: um "pelo menos 6 serviços" em vez de 3 esvazia o degrau Ouro e derruba o desconto de gente
// que recebia desconto na semana passada. `POST /api/niveis/cliente/simular` manda o que está na
// tela, **não grava nada** e devolve quantos clientes cairiam em cada degrau e quantos ganham ou
// perdem a marca — a oficina vê o efeito ANTES de aplicar.
//
// O resultado some assim que a régua é mexida de novo (quem chama cuida disso): número de simulação
// velho ao lado de régua nova é pior do que nenhum número.
import { AlertTriangle, Calculator, Star01, Users01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { errorMessage } from "@/lib/api";
import type { Simulacao } from "@/lib/api/niveis";
import { moduloDesligado } from "@/lib/api/niveis";

export interface BotaoDeSimularProps {
    onSimular: () => void;
    simulando?: boolean;
    isDisabled?: boolean;
}

export function BotaoDeSimular({ onSimular, simulando, isDisabled }: BotaoDeSimularProps) {
    return (
        <Button
            size="md"
            color="secondary"
            className="min-h-11"
            iconLeading={Calculator}
            isDisabled={isDisabled || simulando}
            isLoading={simulando}
            showTextWhileLoading
            onClick={onSimular}
        >
            Simular sem salvar
        </Button>
    );
}

export interface ResultadoDaSimulacaoProps {
    simulacao: Simulacao | null;
    erro?: unknown;
    /** Nome que a oficina deu à marca. */
    nomeVip?: string | null;
    /** Total de clientes hoje, para a conta fechar na cabeça de quem lê. */
    totalDeClientes?: number | null;
}

export function ResultadoDaSimulacao({ simulacao, erro, nomeVip, totalDeClientes }: ResultadoDaSimulacaoProps) {
    if (erro) {
        return (
            <p role="alert" className="flex items-start gap-2 rounded-lg bg-error-primary px-3 py-2.5 text-sm text-error-primary">
                <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                <span>
                    {moduloDesligado(erro)
                        ? "O módulo de níveis está desligado — não há o que simular."
                        : errorMessage(erro, "Não deu para simular. Confira as condições e tente de novo.")}
                </span>
            </p>
        );
    }

    if (!simulacao) {
        return (
            <p className="text-sm text-tertiary">
                Antes de salvar, simule: a tela mostra quantos clientes cairiam em cada degrau e quantos ganham ou perdem a marca. Nada é gravado.
            </p>
        );
    }

    const nome = nomeVip?.trim() || "Cliente+";
    const somaDosDegraus = simulacao.degraus.reduce((total, d) => total + d.clientes, 0);

    return (
        <div className="flex flex-col gap-3">
            <p className="text-sm text-tertiary">
                Resultado da régua que está na tela — <strong className="text-secondary">nada foi salvo</strong>.
                {totalDeClientes ? ` ${somaDosDegraus} de ${totalDeClientes} clientes classificados.` : ` ${somaDosDegraus} clientes classificados.`}
            </p>

            {simulacao.degraus.length === 0 ? (
                <p className="text-sm text-tertiary">A simulação não devolveu degrau algum.</p>
            ) : (
                <ul className="flex flex-col gap-2">
                    {simulacao.degraus.map((degrau) => (
                        <li key={`${degrau.ordem}-${degrau.nome}`} className="flex flex-col gap-1 rounded-lg bg-primary p-3 ring-1 ring-secondary">
                            <div className="flex flex-wrap items-center justify-between gap-2">
                                <span className="flex min-w-0 items-center gap-2">
                                    <span className="text-xs font-semibold text-quaternary tabular-nums">{degrau.ordem}</span>
                                    <span className="truncate text-sm font-medium text-primary">{degrau.nome}</span>
                                </span>
                                <span className="flex shrink-0 items-center gap-1.5 text-sm font-semibold text-primary">
                                    <Users01 className="size-4 text-fg-quaternary" aria-hidden="true" />
                                    {degrau.clientes}
                                </span>
                            </div>

                            {/* De onde vem cada um: é o que mostra quem SOBE e quem DESCE, e não só
                                o total — o total some com a migração dentro dele. */}
                            {degrau.de.length > 0 && (
                                <ul className="flex flex-wrap gap-1.5">
                                    {degrau.de.map((origem) => (
                                        <li key={origem.degrau}>
                                            <Badge size="sm" color="gray">
                                                {origem.quantos} de {origem.degrau}
                                            </Badge>
                                        </li>
                                    ))}
                                </ul>
                            )}
                        </li>
                    ))}
                </ul>
            )}

            {simulacao.vip && (
                <div className="flex flex-col gap-2 rounded-lg bg-brand-primary p-3 ring-1 ring-brand">
                    <span className="flex items-center gap-2 text-sm font-semibold text-primary">
                        <Star01 className="size-4 text-fg-brand-primary" aria-hidden="true" />
                        {nome}
                    </span>
                    <p className="text-sm text-secondary">
                        {simulacao.vip.quantos} {simulacao.vip.quantos === 1 ? "cliente ficaria com a marca" : "clientes ficariam com a marca"} —{" "}
                        <strong>{simulacao.vip.ganham}</strong> {simulacao.vip.ganham === 1 ? "ganha" : "ganham"} e <strong>{simulacao.vip.perdem}</strong>{" "}
                        {simulacao.vip.perdem === 1 ? "perde" : "perdem"}.
                    </p>
                    {simulacao.vip.perdem > 0 && (
                        <p className="text-xs text-tertiary">Quem foi marcado na mão não entra nessa conta de perda: marca posta na mão nenhum cálculo tira.</p>
                    )}
                </div>
            )}
        </div>
    );
}

export default ResultadoDaSimulacao;
