// Benefícios do degrau e da marca Cliente+ (NIVEIS §1.4) e efeitos do nível da equipe (§3.3).
//
// Os dois editores moram no mesmo arquivo porque são a MESMA tela por baixo — um conjunto de campos
// por chave, cada um com uma linha dizendo ONDE o benefício age. Essa linha não é enfeite: um campo
// "Peso no Radar: 3" sem explicação é um número que ninguém mexe, ou que alguém mexe sem saber o
// que muda.
//
// A lista de chaves vem de `labels/niveis.ts` (NIV_BENEFICIOS / NIV_EFEITOS) e não da API: benefício
// é comportamento programado no sistema (o orçamento aplica o desconto, a agenda ordena pela
// prioridade), não dado configurável. Métrica é dado; benefício é código.
import { Plus, X } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { KmInput } from "@/components/shared/km-input";
import { PercentInput } from "@/components/shared/percent-input";
import type { BeneficiosDeCliente, EfeitosDeNivel } from "@/lib/api/niveis";
import { NIV_BENEFICIOS, NIV_EFEITOS, NIV_MAX_CORTESIAS, NIV_MAX_TAMANHO_CORTESIA, type NivBeneficio } from "@/lib/labels/niveis";
import { notify } from "@/lib/notify";

export interface EditorDeBeneficiosProps {
    beneficios: BeneficiosDeCliente;
    onChange: (beneficios: BeneficiosDeCliente) => void;
    isDisabled?: boolean;
    /** Texto do campo novo de cortesia; identifica o bloco para o leitor de tela. */
    contexto: string;
}

export function EditorDeBeneficios({ beneficios, onChange, isDisabled, contexto }: EditorDeBeneficiosProps) {
    const mudar = <C extends keyof BeneficiosDeCliente>(chave: C, valor: BeneficiosDeCliente[C]) => onChange({ ...beneficios, [chave]: valor });

    return (
        <div className="flex flex-col gap-4">
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                {NIV_BENEFICIOS.filter((b) => b.campo !== "lista" && b.campo !== "booleano").map((b) => (
                    <CampoNumerico
                        key={b.chave}
                        beneficio={b}
                        valor={beneficios[b.chave as "descontoPercentual"] as number | null}
                        isDisabled={isDisabled}
                        onChange={(v) => mudar(b.chave as "descontoPercentual", v)}
                    />
                ))}
            </div>

            <ListaDeCortesias
                cortesias={beneficios.cortesias}
                isDisabled={isDisabled}
                contexto={contexto}
                onChange={(cortesias) => mudar("cortesias", cortesias)}
            />

            {NIV_BENEFICIOS.filter((b) => b.campo === "booleano").map((b) => (
                <Toggle
                    key={b.chave}
                    size="md"
                    label={b.rotulo}
                    hint={b.descricao}
                    isSelected={!!beneficios[b.chave as "avisarSubida"]}
                    isDisabled={isDisabled}
                    onChange={(v) => mudar(b.chave as "avisarSubida", v)}
                />
            ))}
        </div>
    );
}

function CampoNumerico({
    beneficio,
    valor,
    isDisabled,
    onChange,
}: {
    beneficio: NivBeneficio;
    valor: number | null;
    isDisabled?: boolean;
    onChange: (valor: number | null) => void;
}) {
    if (beneficio.campo === "percentual") {
        return <PercentInput label={beneficio.rotulo} hint={beneficio.descricao} value={valor} onChange={onChange} isDisabled={isDisabled} decimals={2} />;
    }

    if (beneficio.campo === "km") {
        return <KmInput label={beneficio.rotulo} hint={beneficio.descricao} value={valor} onChange={onChange} isDisabled={isDisabled} />;
    }

    return (
        <Input
            label={beneficio.rotulo}
            hint={beneficio.descricao}
            inputMode="numeric"
            placeholder="0"
            isDisabled={isDisabled}
            value={valor === null ? "" : String(valor)}
            onChange={(v) => {
                const limpo = v.replace(/\D/g, "");
                onChange(limpo === "" ? null : Number(limpo));
            }}
        />
    );
}

function ListaDeCortesias({
    cortesias,
    isDisabled,
    contexto,
    onChange,
}: {
    cortesias: string[];
    isDisabled?: boolean;
    contexto: string;
    onChange: (cortesias: string[]) => void;
}) {
    const beneficio = NIV_BENEFICIOS.find((b) => b.chave === "cortesias")!;

    // O campo novo não guarda estado próprio: o valor digitado vive no DOM até o "Acrescentar".
    // Um `useState` aqui obrigaria o componente pai a remontar a lista a cada tecla.
    return (
        <div className="flex flex-col gap-2">
            <p className="text-sm font-medium text-secondary">{beneficio.rotulo}</p>
            <p className="text-sm text-tertiary">{beneficio.descricao}</p>

            <form
                className="linha-de-filtros flex items-end gap-2"
                onSubmit={(evento) => {
                    evento.preventDefault();
                    const campo = evento.currentTarget.elements.namedItem("cortesia");
                    if (!(campo instanceof HTMLInputElement)) return;
                    const texto = campo.value.trim().slice(0, NIV_MAX_TAMANHO_CORTESIA);
                    if (!texto) return;
                    if (cortesias.some((c) => c.toLowerCase() === texto.toLowerCase())) {
                        notify.warning("Essa cortesia já está na lista", texto);
                        campo.value = "";
                        return;
                    }
                    if (cortesias.length >= NIV_MAX_CORTESIAS) {
                        notify.warning("Limite de cortesias", `São no máximo ${NIV_MAX_CORTESIAS} — apague uma para entrar outra.`);
                        return;
                    }
                    onChange([...cortesias, texto]);
                    campo.value = "";
                }}
            >
                <Input
                    name="cortesia"
                    label={`Nova cortesia de ${contexto}`}
                    placeholder="Leva-e-traz"
                    maxLength={NIV_MAX_TAMANHO_CORTESIA}
                    isDisabled={isDisabled || cortesias.length >= NIV_MAX_CORTESIAS}
                    className="flex-1"
                />
                <Button type="submit" size="md" color="secondary" className="shrink-0" iconLeading={Plus} isDisabled={isDisabled}>
                    Acrescentar
                </Button>
            </form>

            {cortesias.length === 0 ? (
                <p className="text-sm text-tertiary">Nenhuma cortesia — o check-in não vai sugerir nada.</p>
            ) : (
                <ul className="flex flex-wrap gap-2">
                    {cortesias.map((cortesia) => (
                        <li
                            key={cortesia}
                            className="flex min-h-11 items-center gap-1 rounded-full bg-secondary pr-1 pl-3 text-sm text-secondary ring-1 ring-secondary"
                        >
                            <span className="truncate">{cortesia}</span>
                            {!isDisabled && (
                                <button
                                    type="button"
                                    aria-label={`Remover a cortesia ${cortesia}`}
                                    onClick={() => onChange(cortesias.filter((c) => c !== cortesia))}
                                    className="flex size-9 items-center justify-center rounded-full text-fg-quaternary outline-focus-ring hover:text-fg-secondary focus-visible:outline-2"
                                >
                                    <X className="size-4" aria-hidden="true" />
                                </button>
                            )}
                        </li>
                    ))}
                </ul>
            )}
        </div>
    );
}

export interface EditorDeEfeitosProps {
    efeitos: EfeitosDeNivel;
    onChange: (efeitos: EfeitosDeNivel) => void;
    isDisabled?: boolean;
    /** Módulo financeiro ligado? A comissão por nível só vale com ele. */
    financeiroLigado?: boolean;
}

export function EditorDeEfeitos({ efeitos, onChange, isDisabled, financeiroLigado = true }: EditorDeEfeitosProps) {
    const mudar = <C extends keyof EfeitosDeNivel>(chave: C, valor: EfeitosDeNivel[C]) => onChange({ ...efeitos, [chave]: valor });

    return (
        <div className="flex flex-col gap-4">
            <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                {NIV_EFEITOS.filter((e) => e.campo !== "booleano").map((e) => (
                    <CampoNumerico
                        key={e.chave}
                        beneficio={{
                            chave: e.chave as unknown as NivBeneficio["chave"],
                            rotulo: e.rotulo,
                            // O aviso do financeiro entra na MESMA linha da descrição: a oficina
                            // precisa saber, onde decide, que o número não vai valer sozinho.
                            descricao: e.exigeFinanceiro && !financeiroLigado ? `${e.descricao} Precisa do módulo Financeiro ligado para valer.` : e.descricao,
                            campo: e.campo,
                        }}
                        valor={efeitos[e.chave as "comissaoPercentual"] as number | null}
                        isDisabled={isDisabled}
                        onChange={(v) => mudar(e.chave as "comissaoPercentual", v)}
                    />
                ))}
            </div>

            {NIV_EFEITOS.filter((e) => e.campo === "booleano").map((e) => (
                <Toggle
                    key={e.chave}
                    size="md"
                    label={e.rotulo}
                    hint={e.descricao}
                    isSelected={!!efeitos[e.chave as "podeMarcarProntoSemConferencia"]}
                    isDisabled={isDisabled}
                    onChange={(v) => mudar(e.chave as "podeMarcarProntoSemConferencia", v)}
                />
            ))}
        </div>
    );
}

export default EditorDeBeneficios;
