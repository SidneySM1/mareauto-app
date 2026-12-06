// Editor de modelo de mensagem (TELAS §3.26, MSG-03): variáveis clicáveis, prévia em balão
// (MessagePreview da fundação), aviso de variável desconhecida, "Restaurar padrão" e
// "Enviar teste para mim". O limite de 1000 caracteres é do contador do próprio MessagePreview.
import { useEffect, useMemo, useRef, useState } from "react";
import { AlertTriangle, RefreshCw01, Send01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { MessagePreview } from "@/components/shared/message-preview";
import { errorMessage } from "@/lib/api";
import type { EventoMensagem, ModeloMensagem, VariavelMensagem } from "@/lib/api/mensagens";
import { AUDIENCE_LABELS, TEMPLATE_CHANNEL_LABELS } from "@/lib/labels/mensagens";
import { cx } from "@/utils/cx";

const MAX = 1000;

export interface TemplateEditorProps {
    evento: EventoMensagem;
    modelo: ModeloMensagem;
    variaveis: VariavelMensagem[];
    onSalvar: (corpo: string, assunto: string | null) => Promise<void>;
    onRestaurar: () => Promise<void>;
    onEnviarTeste?: () => Promise<void>;
    isSalvando?: boolean;
    isRestaurando?: boolean;
    isTestando?: boolean;
}

/** Variáveis citadas no corpo e no assunto (inclusive as de bloco `{{#a.b}}`). */
function citadas(texto: string): string[] {
    const encontradas = new Set<string>();
    for (const m of texto.matchAll(/\{\{#?\s*([A-Za-z0-9_][A-Za-z0-9_.]*)\s*\}\}/g)) encontradas.add(m[1]);
    for (const m of texto.matchAll(/\{\{\/\s*([A-Za-z0-9_][A-Za-z0-9_.]*)\s*\}\}/g)) encontradas.add(m[1]);
    return [...encontradas];
}

export function TemplateEditor({
    evento,
    modelo,
    variaveis,
    onSalvar,
    onRestaurar,
    onEnviarTeste,
    isSalvando,
    isRestaurando,
    isTestando,
}: TemplateEditorProps) {
    const [corpo, setCorpo] = useState(modelo.corpo);
    const [assunto, setAssunto] = useState(modelo.assunto ?? "");
    const [erro, setErro] = useState<string | null>(null);
    const campoRef = useRef<HTMLDivElement>(null);

    // Trocar de canal/evento recarrega o editor com o texto daquele modelo.
    useEffect(() => {
        setCorpo(modelo.corpo);
        setAssunto(modelo.assunto ?? "");
        setErro(null);
    }, [modelo.id, modelo.corpo, modelo.assunto]);

    const conhecidas = useMemo(() => new Set(variaveis.map((v) => v.nome)), [variaveis]);
    const desconhecidas = useMemo(
        () => citadas(`${corpo} ${assunto}`).filter((nome) => !conhecidas.has(nome)),
        [corpo, assunto, conhecidas],
    );

    const alterado = corpo !== modelo.corpo || (assunto || null) !== modelo.assunto;
    const excedeu = corpo.length > MAX;
    const temAssunto = modelo.canal !== "WhatsApp";

    // Insere a variável onde o cursor está (ou no fim), em vez de o usuário digitar as chaves na mão.
    const inserir = (nome: string) => {
        const textarea = campoRef.current?.querySelector("textarea");
        const trecho = `{{${nome}}}`;
        if (!textarea) {
            setCorpo((atual) => atual + trecho);
            return;
        }
        const inicio = textarea.selectionStart ?? corpo.length;
        const fim = textarea.selectionEnd ?? corpo.length;
        const novo = corpo.slice(0, inicio) + trecho + corpo.slice(fim);
        setCorpo(novo);
        requestAnimationFrame(() => {
            textarea.focus();
            textarea.setSelectionRange(inicio + trecho.length, inicio + trecho.length);
        });
    };

    const salvar = async () => {
        setErro(null);
        try {
            await onSalvar(corpo.trim(), temAssunto ? assunto.trim() || null : null);
        } catch (e) {
            setErro(errorMessage(e));
        }
    };

    const porGrupo = useMemo(() => {
        const mapa = new Map<string, VariavelMensagem[]>();
        for (const v of variaveis) {
            const lista = mapa.get(v.grupo) ?? [];
            lista.push(v);
            mapa.set(v.grupo, lista);
        }
        return [...mapa.entries()];
    }, [variaveis]);

    return (
        <div className="flex flex-col gap-4">
            <div className="flex flex-wrap items-center gap-2">
                <span className="rounded-md bg-secondary px-2 py-1 text-xs font-medium text-secondary">
                    {TEMPLATE_CHANNEL_LABELS[modelo.canal]} · {AUDIENCE_LABELS[modelo.audiencia]}
                </span>
                {modelo.padrao ? (
                    <span className="text-xs text-tertiary">Texto padrão do sistema</span>
                ) : (
                    <span className="text-xs text-brand-secondary">Editado pela oficina</span>
                )}
            </div>

            {temAssunto && (
                <label className="flex flex-col gap-1.5">
                    <span className="text-sm font-medium text-secondary">Título</span>
                    <input
                        value={assunto}
                        onChange={(e) => setAssunto(e.target.value)}
                        maxLength={160}
                        placeholder="Título curto que aparece no sino"
                        className="h-11 rounded-lg bg-primary px-3 text-md text-primary ring-1 ring-primary outline-focus-ring ring-inset placeholder:text-placeholder focus-visible:outline-2"
                    />
                </label>
            )}

            <div ref={campoRef}>
                <MessagePreview
                    label="Mensagem"
                    value={corpo}
                    onChange={setCorpo}
                    maxLength={MAX}
                    recipient={modelo.audiencia === "Customer" ? "o cliente" : "a equipe"}
                    isInvalid={excedeu}
                    hint={
                        excedeu
                            ? `Passou de ${MAX} caracteres. Encurte a mensagem.`
                            : "Use as variáveis abaixo. Bloco condicional: {{#peca.bloqueante}}texto{{/peca.bloqueante}}."
                    }
                />
            </div>

            {desconhecidas.length > 0 && (
                <div role="alert" className="flex items-start gap-2 rounded-lg bg-warning-primary p-3 text-sm text-warning-primary">
                    <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                    <p>
                        {desconhecidas.length === 1 ? "Variável desconhecida" : "Variáveis desconhecidas"}:{" "}
                        <strong className="font-semibold">{desconhecidas.map((n) => `{{${n}}}`).join(", ")}</strong>. Ela vai sair vazia na mensagem.
                    </p>
                </div>
            )}

            <section className="flex flex-col gap-2">
                <h3 className="text-sm font-medium text-secondary">Variáveis</h3>
                <p className="text-xs text-tertiary">Toque para inserir no texto.</p>
                <div className="flex max-h-56 flex-col gap-3 overflow-y-auto pr-1">
                    {porGrupo.map(([grupo, itens]) => (
                        <div key={grupo} className="flex flex-col gap-1.5">
                            <span className="text-xs font-medium text-tertiary uppercase">{grupo}</span>
                            <div className="flex flex-wrap gap-1.5">
                                {itens.map((v) => (
                                    <button
                                        key={v.nome}
                                        type="button"
                                        onClick={() => inserir(v.nome)}
                                        title={`${v.descricao} (ex.: ${v.exemplo})`}
                                        className={cx(
                                            "min-h-9 rounded-md bg-secondary px-2 py-1 font-mono text-xs text-secondary outline-focus-ring transition",
                                            "hover:bg-secondary_hover focus-visible:outline-2",
                                            evento.variaveis.includes(v.nome) && "ring-1 ring-brand ring-inset",
                                        )}
                                    >
                                        {v.nome}
                                        {v.soEmBloco && <span className="ml-1 text-[10px] text-tertiary">(bloco)</span>}
                                    </button>
                                ))}
                            </div>
                        </div>
                    ))}
                </div>
            </section>

            {erro && (
                <p role="alert" className="text-sm text-error-primary">
                    {erro}
                </p>
            )}

            <div className="sticky bottom-0 flex flex-col gap-2 border-t border-secondary bg-primary pt-3 sm:flex-row sm:items-center sm:justify-between">
                <div className="flex gap-2">
                    <Button color="tertiary" size="md" iconLeading={RefreshCw01} onClick={onRestaurar} isLoading={isRestaurando} isDisabled={modelo.padrao}>
                        Restaurar padrão
                    </Button>
                    {onEnviarTeste && (
                        <Button color="tertiary" size="md" iconLeading={Send01} onClick={onEnviarTeste} isLoading={isTestando}>
                            Enviar teste para mim
                        </Button>
                    )}
                </div>
                <Button size="md" onClick={salvar} isLoading={isSalvando} isDisabled={!alterado || excedeu || corpo.trim().length === 0}>
                    Salvar modelo
                </Button>
            </div>
        </div>
    );
}
