// Editor de regra dos níveis (NIVEIS §1.3). Serve ao degrau da escada, à condição da marca
// Cliente+ e ao requisito do nível da equipe — é o mesmo avaliador nos três, então é a mesma tela.
//
// O CATÁLOGO DE CAMPOS VEM DA API (`metricas`, API §25.1) e NÃO está escrito aqui. Se estivesse, uma
// métrica nova no backend (ou uma que só existe com o módulo financeiro ligado) exigiria deploy do
// front para aparecer — e pior: a oficina veria na tela um campo que o servidor recusaria.
//
// Formato produzido, igual ao do avaliador (`RegrasDeNivel.cs`):
//   { modo: "e" | "ou", condicoes: [ {campo, op, valor} | {modo, condicoes:[...]} ] }
// Dois níveis no máximo, 24 condições no máximo, e **lista vazia = regra que nunca bate** — por isso
// o editor devolve `null` quando a última condição sai, em vez de um grupo vazio que pareceria
// "todo mundo".
import { useMemo } from "react";
import { AlertTriangle, Plus, Trash01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { MoneyInput } from "@/components/shared/money-input";
import { PercentInput } from "@/components/shared/percent-input";
import { type MetricaDeNivel, type ModoDeRegra, type NoDeRegra, type OperadorDeRegra, REGRA_MAX_CONDICOES, contarCondicoes } from "@/lib/api/niveis";
import { NIV_BOOLEANO_OPCOES, NIV_MODO_LABELS, nivDescreverRegra, nivOperadorLabel, nivOperadoresDe } from "@/lib/labels/niveis";

export interface EditorDeRegraProps {
    /** Regra guardada; `null` = sem condição (nunca bate). */
    regra: NoDeRegra | null;
    /** Catálogo de campos da API. Vazio desabilita o editor com explicação. */
    metricas: MetricaDeNivel[];
    onChange: (regra: NoDeRegra | null) => void;
    isDisabled?: boolean;
    /** Usado nos `aria-label` para o leitor de tela saber de qual regra é cada campo. */
    contexto: string;
    /** O que dizer quando não há condição nenhuma. */
    textoVazio?: string;
}

/** Sempre trabalha com grupo no topo, mesmo quando o servidor mandou uma condição solta. */
function comoGrupo(regra: NoDeRegra | null): { modo: "e" | "ou"; condicoes: NoDeRegra[] } {
    if (!regra) return { modo: "e", condicoes: [] };
    if (regra.condicoes) return { modo: regra.modo === "ou" ? "ou" : "e", condicoes: regra.condicoes };
    return { modo: "e", condicoes: [regra] };
}

/** Grupo sem condição alguma volta como `null`: é o que significa "sem regra". */
function paraFora(modo: "e" | "ou", condicoes: NoDeRegra[]): NoDeRegra | null {
    const limpas = condicoes.filter((c) => (c.condicoes ? c.condicoes.length > 0 : !!c.campo));
    if (limpas.length === 0) return null;
    return { modo, condicoes: limpas };
}

function condicaoNova(metricas: MetricaDeNivel[]): NoDeRegra {
    const metrica = metricas[0];
    const op = nivOperadoresDe(metrica)[0] ?? "=";
    return { campo: metrica?.campo ?? "", op, valor: metrica?.tipo === "booleano" ? true : null };
}

export function EditorDeRegra({ regra, metricas, onChange, isDisabled, contexto, textoVazio }: EditorDeRegraProps) {
    const grupo = useMemo(() => comoGrupo(regra), [regra]);
    const total = contarCondicoes(regra);
    const cheio = total >= REGRA_MAX_CONDICOES;

    const opcoesDeCampo = useMemo(() => metricas.map((m) => ({ id: m.campo, label: m.rotulo, supportingText: m.unidade ?? undefined })), [metricas]);
    const rotulosPorCampo = useMemo(() => Object.fromEntries(metricas.map((m) => [m.campo, m.rotulo])), [metricas]);

    const trocar = (condicoes: NoDeRegra[], modo: ModoDeRegra = grupo.modo) => onChange(paraFora(modo, condicoes));

    const trocarFilho = (indice: number, filho: NoDeRegra | null) => {
        const condicoes = [...grupo.condicoes];
        if (filho === null) condicoes.splice(indice, 1);
        else condicoes[indice] = filho;
        trocar(condicoes);
    };

    if (metricas.length === 0) {
        return (
            <p role="alert" className="flex items-start gap-2 rounded-lg bg-warning-primary px-3 py-2.5 text-sm text-warning-primary">
                <AlertTriangle className="mt-0.5 size-4 shrink-0" aria-hidden="true" />
                <span>
                    O catálogo de métricas não veio na resposta do servidor, então não dá para montar a condição. Recarregue a página; se continuar, é o
                    servidor que precisa devolver <code>metricas</code>.
                </span>
            </p>
        );
    }

    return (
        <div className="flex flex-col gap-3">
            {grupo.condicoes.length > 1 && (
                <Select
                    label={`Como combinar as condições de ${contexto}`}
                    hideLabel
                    size="sm"
                    isDisabled={isDisabled}
                    value={grupo.modo}
                    onChange={(v) => trocar(grupo.condicoes, v === "ou" ? "ou" : "e")}
                    options={[
                        { id: "e", label: NIV_MODO_LABELS.e },
                        { id: "ou", label: NIV_MODO_LABELS.ou },
                    ]}
                    className="max-w-xs"
                />
            )}

            {grupo.condicoes.length === 0 && (
                <p className="text-sm text-tertiary">{textoVazio ?? "Sem condição: ninguém entra aqui pelo cálculo automático."}</p>
            )}

            <ul className="flex flex-col gap-3">
                {grupo.condicoes.map((filho, indice) => (
                    <li key={indice}>
                        {filho.condicoes ? (
                            <GrupoAninhado
                                grupo={filho}
                                metricas={metricas}
                                opcoesDeCampo={opcoesDeCampo}
                                isDisabled={isDisabled}
                                contexto={contexto}
                                cheio={cheio}
                                onChange={(novo) => trocarFilho(indice, novo)}
                            />
                        ) : (
                            <LinhaDeCondicao
                                condicao={filho}
                                metricas={metricas}
                                opcoesDeCampo={opcoesDeCampo}
                                isDisabled={isDisabled}
                                onChange={(novo) => trocarFilho(indice, novo)}
                            />
                        )}
                    </li>
                ))}
            </ul>

            <div className="flex flex-wrap gap-2">
                <Button
                    size="sm"
                    color="secondary"
                    className="min-h-11"
                    iconLeading={Plus}
                    isDisabled={isDisabled || cheio}
                    onClick={() => trocar([...grupo.condicoes, condicaoNova(metricas)])}
                >
                    Acrescentar condição
                </Button>
                <Button
                    size="sm"
                    color="tertiary"
                    className="min-h-11"
                    iconLeading={Plus}
                    isDisabled={isDisabled || cheio}
                    onClick={() => trocar([...grupo.condicoes, { modo: "ou", condicoes: [condicaoNova(metricas)] }])}
                >
                    Acrescentar grupo “qualquer uma”
                </Button>
            </div>

            {/* O resumo em português é o que o dono lê para conferir — e é o mesmo texto que vai
                para o histórico quando o cálculo mudar o nível de alguém. */}
            <p className="text-xs text-tertiary">
                <span className="font-medium text-secondary">Resumo:</span> {nivDescreverRegra(regra, rotulosPorCampo)}
                {cheio && <span className="ml-2 text-warning-primary">Limite de {REGRA_MAX_CONDICOES} condições.</span>}
            </p>
        </div>
    );
}

interface GrupoAninhadoProps {
    grupo: NoDeRegra;
    metricas: MetricaDeNivel[];
    opcoesDeCampo: { id: string; label: string; supportingText?: string }[];
    isDisabled?: boolean;
    contexto: string;
    cheio: boolean;
    onChange: (grupo: NoDeRegra | null) => void;
}

/** Um grupo dentro do grupo de cima — o suficiente para "A e (B ou C)", que é o caso do degrau Ouro. */
function GrupoAninhado({ grupo, metricas, opcoesDeCampo, isDisabled, contexto, cheio, onChange }: GrupoAninhadoProps) {
    const filhos = grupo.condicoes ?? [];
    const modo: ModoDeRegra = grupo.modo === "ou" ? "ou" : "e";

    const trocar = (novos: NoDeRegra[], novoModo: ModoDeRegra = modo) => {
        const limpos = novos.filter((c) => !!c.campo);
        onChange(limpos.length === 0 ? null : { modo: novoModo, condicoes: limpos });
    };

    return (
        <div className="flex flex-col gap-3 rounded-lg bg-secondary p-3 ring-1 ring-secondary ring-inset">
            <div className="flex flex-wrap items-center justify-between gap-2">
                <Select
                    label={`Como combinar o grupo de ${contexto}`}
                    hideLabel
                    size="sm"
                    isDisabled={isDisabled}
                    value={modo}
                    onChange={(v) => trocar(filhos, v === "ou" ? "ou" : "e")}
                    options={[
                        { id: "ou", label: NIV_MODO_LABELS.ou },
                        { id: "e", label: NIV_MODO_LABELS.e },
                    ]}
                    className="max-w-xs"
                />
                <Button
                    size="sm"
                    color="tertiary-destructive"
                    className="min-h-11"
                    iconLeading={Trash01}
                    isDisabled={isDisabled}
                    aria-label={`Remover o grupo de ${contexto}`}
                    onClick={() => onChange(null)}
                >
                    Remover grupo
                </Button>
            </div>

            <ul className="flex flex-col gap-3">
                {filhos.map((filho, indice) => (
                    <li key={indice}>
                        <LinhaDeCondicao
                            condicao={filho}
                            metricas={metricas}
                            opcoesDeCampo={opcoesDeCampo}
                            isDisabled={isDisabled}
                            onChange={(novo) => {
                                const copia = [...filhos];
                                if (novo === null) copia.splice(indice, 1);
                                else copia[indice] = novo;
                                trocar(copia);
                            }}
                        />
                    </li>
                ))}
            </ul>

            <Button
                size="sm"
                color="link-color"
                className="min-h-11 self-start"
                iconLeading={Plus}
                isDisabled={isDisabled || cheio}
                onClick={() => trocar([...filhos, condicaoNova(metricas)])}
            >
                Acrescentar condição ao grupo
            </Button>
        </div>
    );
}

interface LinhaDeCondicaoProps {
    condicao: NoDeRegra;
    metricas: MetricaDeNivel[];
    opcoesDeCampo: { id: string; label: string; supportingText?: string }[];
    isDisabled?: boolean;
    onChange: (condicao: NoDeRegra | null) => void;
}

function LinhaDeCondicao({ condicao, metricas, opcoesDeCampo, isDisabled, onChange }: LinhaDeCondicaoProps) {
    const metrica = metricas.find((m) => m.campo === condicao.campo) ?? null;
    const operadores = nivOperadoresDe(metrica);
    const op = (condicao.op ?? operadores[0] ?? "=") as OperadorDeRegra;
    const rotulo = metrica?.rotulo ?? condicao.campo ?? "campo";

    // Métrica que não está no catálogo (o módulo que a alimenta foi desligado, por exemplo): a
    // condição NÃO é apagada em silêncio — some do cálculo e a tela diz isso, porque apagar a regra
    // de alguém sem avisar é o pior resultado possível.
    const foraDoCatalogo = !!condicao.campo && !metrica;

    const trocarCampo = (campo: string) => {
        const nova = metricas.find((m) => m.campo === campo) ?? null;
        const permitidos = nivOperadoresDe(nova);
        onChange({
            campo,
            op: permitidos.includes(op) ? op : (permitidos[0] ?? "="),
            // Tipo diferente, valor zerado: "pelo menos verdadeiro" não quer dizer nada.
            valor: nova?.tipo === "booleano" ? true : nova?.tipo === metrica?.tipo ? (condicao.valor ?? null) : null,
        });
    };

    return (
        <div className="flex flex-col gap-2 rounded-lg bg-primary p-3 ring-1 ring-secondary ring-inset sm:flex-row sm:items-end sm:gap-3">
            <Select
                label="Métrica"
                size="sm"
                isDisabled={isDisabled}
                value={condicao.campo ?? null}
                onChange={trocarCampo}
                options={foraDoCatalogo ? [...opcoesDeCampo, { id: condicao.campo!, label: condicao.campo! }] : opcoesDeCampo}
                className="min-w-0 flex-1"
            />

            <Select
                label="Condição"
                size="sm"
                isDisabled={isDisabled}
                value={op}
                onChange={(v) => onChange({ ...condicao, op: v as OperadorDeRegra })}
                options={operadores.map((o) => ({ id: o, label: nivOperadorLabel(o) }))}
                className="min-w-0 sm:w-40"
            />

            <CampoDeValor
                metrica={metrica}
                valor={condicao.valor ?? null}
                rotulo={rotulo}
                isDisabled={isDisabled}
                onChange={(valor) => onChange({ ...condicao, valor })}
            />

            {/* Só o ícone, com o rótulo no `aria-label`: `children` aqui (mesmo escondido por CSS)
                tiraria o `data-icon-only` do botão e deixaria um buraco de padding no lugar do
                texto. O alvo continua com 44 px pelo `min-h-11`. */}
            <Button
                size="sm"
                color="tertiary-destructive"
                className="min-h-11 min-w-11 shrink-0 self-start sm:self-end"
                iconLeading={Trash01}
                isDisabled={isDisabled}
                aria-label={`Remover a condição de ${rotulo}`}
                onClick={() => onChange(null)}
            />

            {foraDoCatalogo && (
                <Badge size="sm" color="warning" className="self-start sm:self-end">
                    Fora do catálogo
                </Badge>
            )}
        </div>
    );
}

interface CampoDeValorProps {
    metrica: MetricaDeNivel | null;
    valor: string | number | boolean | null;
    rotulo: string;
    isDisabled?: boolean;
    onChange: (valor: string | number | boolean | null) => void;
}

/** O campo do valor muda com o TIPO da métrica: R$, %, Sim/Não, data ou número. */
function CampoDeValor({ metrica, valor, rotulo, isDisabled, onChange }: CampoDeValorProps) {
    const tipo = metrica?.tipo ?? "numero";
    const classe = "min-w-0 sm:w-40";

    if (tipo === "booleano") {
        return (
            <Select
                label="Valor"
                size="sm"
                isDisabled={isDisabled}
                value={valor === false ? "nao" : "sim"}
                onChange={(v) => onChange(v === "sim")}
                options={NIV_BOOLEANO_OPCOES.map((o) => ({ id: o.id, label: o.label }))}
                className={classe}
            />
        );
    }

    if (tipo === "dinheiro") {
        return (
            <MoneyInput
                label="Valor"
                aria-label={`Valor da condição de ${rotulo}`}
                size="sm"
                isDisabled={isDisabled}
                value={typeof valor === "number" ? valor : null}
                onChange={onChange}
                className={classe}
            />
        );
    }

    if (tipo === "percentual") {
        return (
            <PercentInput
                label="Valor"
                aria-label={`Valor da condição de ${rotulo}`}
                size="sm"
                isDisabled={isDisabled}
                value={typeof valor === "number" ? valor : null}
                onChange={onChange}
                className={classe}
            />
        );
    }

    if (tipo === "data") {
        return (
            <Input
                label="Valor"
                type="date"
                aria-label={`Valor da condição de ${rotulo}`}
                size="sm"
                isDisabled={isDisabled}
                value={typeof valor === "string" ? valor : ""}
                onChange={(v) => onChange(v || null)}
                className={classe}
            />
        );
    }

    if (tipo === "texto") {
        return (
            <Input
                label="Valor"
                aria-label={`Valor da condição de ${rotulo}`}
                size="sm"
                isDisabled={isDisabled}
                value={typeof valor === "string" ? valor : ""}
                onChange={(v) => onChange(v || null)}
                className={classe}
            />
        );
    }

    return (
        <Input
            label="Valor"
            aria-label={`Valor da condição de ${rotulo}`}
            size="sm"
            inputMode="decimal"
            placeholder="0"
            isDisabled={isDisabled}
            value={valor === null || typeof valor === "boolean" ? "" : String(valor).replace(".", ",")}
            onChange={(v) => {
                const limpo = v.replace(/[^\d,.-]/g, "").replace(",", ".");
                const numero = Number(limpo);
                onChange(limpo === "" || !Number.isFinite(numero) ? null : numero);
            }}
            className={classe}
        />
    );
}

export default EditorDeRegra;
