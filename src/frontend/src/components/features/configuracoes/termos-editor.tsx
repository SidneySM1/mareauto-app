// Aba Termos (TELAS §3.29): autorização de check-in e termo de entrega, com as variáveis aceitas e
// prévia. O termo de entrega é o que o cliente assina no celular em `/p/os/:token` — por isso a
// prévia substitui as variáveis por um exemplo, e não mostra `{{veiculo.placa}}` cru.
import { useEffect, useMemo, useRef, useState } from "react";
import { RefreshCw01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { ApiError } from "@/lib/api";
import type { ConfiguracoesCompletas, TermosBody } from "@/lib/api/configuracoes";
import { CFG_AVISO_TERMOS, CFG_MAX_TERMO, cfgContador } from "@/lib/labels/configuracoes";
import { cx } from "@/utils/cx";
import { Avisos, BarraDeSalvar, Secao } from "./secao";

export interface TermosEditorProps {
    dados: ConfiguracoesCompletas;
    podeEditar: boolean;
    salvando: boolean;
    avisos: readonly string[];
    erro?: unknown;
    onSalvar: (body: TermosBody) => void;
}

/** Exemplo usado só na prévia — nada aqui vai para o banco. */
const EXEMPLO: Record<string, string> = {
    "oficina.nome": "Maré Auto",
    "oficina.telefone": "(85) 99999-0000",
    "cliente.nome": "Sidney Mota",
    "cliente.primeiroNome": "Sidney",
    "veiculo.marca": "Honda",
    "veiculo.modelo": "Civic",
    "veiculo.versao": "Civic Sed. LXL 1.8 Flex",
    "veiculo.placa": "ABC-1D23",
    "veiculo.ano": "2008",
    "veiculo.km": "146.900",
    "os.numero": "1234",
    "os.total": "R$ 1.289,90",
};

/** Mesma regra do backend: `{{chave}}` conhecida vira valor, desconhecida vira vazio. */
function renderizar(texto: string) {
    return texto.replace(/\{\{([^}]{0,80})\}\}/g, (_, chave: string) => EXEMPLO[chave.trim()] ?? "");
}

export function TermosEditor({ dados, podeEditar, salvando, avisos, erro, onSalvar }: TermosEditorProps) {
    const [checkIn, setCheckIn] = useState(dados.termos.termoCheckIn ?? "");
    const [entrega, setEntrega] = useState(dados.termos.termoEntrega ?? "");
    const original = useRef({ checkIn, entrega });

    useEffect(() => {
        const novo = { checkIn: dados.termos.termoCheckIn ?? "", entrega: dados.termos.termoEntrega ?? "" };
        setCheckIn(novo.checkIn);
        setEntrega(novo.entrega);
        original.current = novo;
    }, [dados.termos]);

    const erros = erro instanceof ApiError ? (erro.fields ?? {}) : {};
    const sujo = checkIn !== original.current.checkIn || entrega !== original.current.entrega;

    return (
        <div className="flex flex-col gap-4">
            <Avisos itens={avisos} />
            <p className="rounded-lg bg-secondary px-4 py-3 text-sm text-secondary">{CFG_AVISO_TERMOS}</p>

            <Secao
                titulo="Variáveis que você pode usar"
                descricao="Escreva a variável no meio do texto; na hora de imprimir ou assinar, ela vira o dado da OS."
            >
                <ul className="flex flex-wrap gap-2">
                    {dados.variaveisDoTermo.map((variavel) => (
                        <li
                            key={variavel}
                            className="rounded-md bg-secondary px-2 py-1 font-mono text-xs text-secondary"
                            title={EXEMPLO[variavel.replace(/[{}]/g, "")] ?? undefined}
                        >
                            {variavel}
                        </li>
                    ))}
                </ul>
            </Secao>

            <CampoDeTermo
                titulo="Autorização de check-in"
                descricao="Assinada na entrada do veículo: teste em via pública, itens deixados e prazo de retirada."
                valor={checkIn}
                erro={erros.termoCheckIn}
                podeEditar={podeEditar}
                onChange={setCheckIn}
            />

            <CampoDeTermo
                titulo="Termo de entrega"
                descricao="Assinado na entrega, inclusive pelo celular do cliente no link público."
                valor={entrega}
                erro={erros.termoEntrega}
                podeEditar={podeEditar}
                onChange={setEntrega}
            />

            <Secao
                titulo="Salvar os termos"
                acao={
                    podeEditar ? (
                        <Button
                            size="md"
                            color="secondary"
                            className="min-h-11"
                            iconLeading={RefreshCw01}
                            isDisabled={salvando}
                            onClick={() => onSalvar({ restaurarPadrao: true })}
                        >
                            Restaurar padrão
                        </Button>
                    ) : undefined
                }
            >
                <BarraDeSalvar
                    sujo={sujo}
                    salvando={salvando}
                    podeEditar={podeEditar}
                    onSalvar={() => onSalvar({ termoCheckIn: checkIn, termoEntrega: entrega })}
                    onDescartar={() => {
                        setCheckIn(original.current.checkIn);
                        setEntrega(original.current.entrega);
                    }}
                />
            </Secao>
        </div>
    );
}

interface CampoDeTermoProps {
    titulo: string;
    descricao: string;
    valor: string;
    erro?: string;
    podeEditar: boolean;
    onChange: (valor: string) => void;
}

function CampoDeTermo({ titulo, descricao, valor, erro, podeEditar, onChange }: CampoDeTermoProps) {
    const [verPrevia, setVerPrevia] = useState(false);
    const previa = useMemo(() => renderizar(valor), [valor]);
    const excedeu = valor.length > CFG_MAX_TERMO;

    return (
        <Secao
            titulo={titulo}
            descricao={descricao}
            acao={
                <Button size="sm" color="link-color" className="min-h-11" onClick={() => setVerPrevia((v) => !v)}>
                    {verPrevia ? "Editar texto" : "Ver prévia"}
                </Button>
            }
        >
            {verPrevia ? (
                <p className="min-h-32 rounded-lg bg-secondary px-3 py-2 text-sm whitespace-pre-wrap text-secondary">
                    {previa || "Sem texto."}
                </p>
            ) : (
                <textarea
                    aria-label={titulo}
                    value={valor}
                    onChange={(e) => onChange(e.target.value)}
                    disabled={!podeEditar}
                    rows={8}
                    className={cx(
                        "w-full resize-y rounded-lg bg-primary px-3 py-2 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset",
                        "placeholder:text-placeholder focus-visible:ring-2 focus-visible:ring-brand disabled:cursor-not-allowed disabled:bg-disabled_subtle disabled:text-disabled",
                        (erro || excedeu) && "ring-error_subtle",
                    )}
                    placeholder="Escreva o termo que o cliente vai ler e assinar."
                />
            )}
            <p className={cx("text-xs", erro || excedeu ? "text-error-primary" : "text-tertiary")}>
                {erro ?? `${cfgContador(valor.length, CFG_MAX_TERMO)} caracteres`}
            </p>
        </Secao>
    );
}

export default TermosEditor;
