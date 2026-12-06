// Diff legível do `changesJson` (AUD-01, TELAS §3.30): uma linha por campo, com rótulo em português e
// "valor antigo → valor novo" formatado (dinheiro, data, booleano). Três cuidados de leitura:
//   1. o campo que o log não tem "antes" (criação, registro de ação) não ganha seta — mostra só o valor;
//   2. valor removido aparece como "vazio", em itálico, para não parecer um buraco na tela;
//   3. no mobile a seta vira quebra de linha, senão o par não cabe em 390 px.
import { ArrowRight } from "@untitledui/icons";
import type { AuditoriaAlteracao } from "@/lib/api/auditoria";
import { AUDITORIA_VALOR_VAZIO, auditoriaCampoLabel, auditoriaValorFormatado } from "@/lib/labels/auditoria";
import { cx } from "@/utils/cx";

interface ValorProps {
    valor: string | null;
    tipo: AuditoriaAlteracao["tipo"];
    timezone?: string;
    /** Valor antigo: cinza e riscado, para o olho ir direto ao novo. */
    antigo?: boolean;
}

function Valor({ valor, tipo, timezone, antigo }: ValorProps) {
    const texto = auditoriaValorFormatado(valor, tipo, timezone);
    const vazio = texto === AUDITORIA_VALOR_VAZIO;

    if (tipo === "json" && !vazio) {
        return (
            <pre className={cx("max-w-full overflow-x-auto rounded-md bg-secondary px-2 py-1.5 font-mono text-xs", antigo ? "text-quaternary" : "text-secondary")}>
                {texto}
            </pre>
        );
    }

    return (
        <span
            className={cx(
                "break-words",
                vazio && "text-quaternary italic",
                antigo && !vazio && "text-quaternary line-through decoration-quaternary",
                !antigo && !vazio && "font-medium text-primary",
            )}
        >
            {texto}
        </span>
    );
}

export interface AuditoriaDiffProps {
    alteracoes: AuditoriaAlteracao[];
    /** Fuso da oficina (`tenant.timezone`). */
    timezone?: string;
    /** Mostra no máximo N linhas (resto fica como "+N campos"). */
    limite?: number;
    /** Versão enxuta para dentro da linha da tabela. */
    compact?: boolean;
    className?: string;
}

export function AuditoriaDiff({ alteracoes, timezone, limite, compact, className }: AuditoriaDiffProps) {
    if (alteracoes.length === 0) {
        return <p className={cx("text-sm text-tertiary", className)}>Este registro não guarda alteração de campo.</p>;
    }

    const visiveis = limite ? alteracoes.slice(0, limite) : alteracoes;
    const restantes = alteracoes.length - visiveis.length;

    return (
        <dl className={cx("flex flex-col", compact ? "gap-2" : "divide-y divide-secondary", className)}>
            {visiveis.map((alteracao) => (
                <div
                    key={alteracao.campo}
                    className={cx("flex flex-col gap-0.5 sm:flex-row sm:items-baseline sm:gap-4", compact ? "" : "py-2.5 first:pt-0 last:pb-0")}
                >
                    <dt className={cx("shrink-0 text-sm text-tertiary", compact ? "sm:w-36" : "sm:w-44")}>
                        {alteracao.rotulo || auditoriaCampoLabel(alteracao.campo)}
                    </dt>
                    <dd className="flex min-w-0 flex-1 flex-col gap-0.5 text-sm sm:flex-row sm:items-baseline sm:gap-2">
                        {alteracao.era ? (
                            <>
                                <Valor valor={alteracao.de} tipo={alteracao.tipo} timezone={timezone} antigo />
                                <ArrowRight aria-label="passou a ser" className="hidden size-3.5 shrink-0 self-center text-fg-quaternary sm:block" />
                                {/* No mobile a seta não cabe na mesma linha: o rótulo textual mantém o sentido. */}
                                <span className="text-xs text-quaternary sm:hidden">passou a ser</span>
                                <Valor valor={alteracao.para} tipo={alteracao.tipo} timezone={timezone} />
                            </>
                        ) : (
                            <Valor valor={alteracao.para} tipo={alteracao.tipo} timezone={timezone} />
                        )}
                    </dd>
                </div>
            ))}
            {restantes > 0 && (
                <p className={cx("text-xs text-quaternary", compact ? "" : "pt-2.5")}>
                    +{restantes} {restantes === 1 ? "campo" : "campos"}
                </p>
            )}
        </dl>
    );
}
