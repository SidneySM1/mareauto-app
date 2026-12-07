// A escada do cliente (NIVEIS §1): criar, renomear, reordenar, cor, ativar/desativar, a regra e os
// benefícios de cada degrau.
//
// Duas regras do documento que a tela PRECISA sustentar sozinha, porque o `PUT` manda a escada
// inteira de uma vez (API §25.1) e um erro aqui vira perda de configuração:
//
//  1. O DEGRAU DE ORDEM 1 É A BASE: "todo mundo", sem regra e **não pode sair**. Por isso ele não
//     tem botão de remover, não tem editor de regra (tem a explicação no lugar) e não sobe nem
//     desce — o primeiro lugar da lista é dele.
//  2. A ORDEM É A POSIÇÃO NA LISTA. O `ordem` enviado é o índice + 1, calculado na gravação. Guardar
//     `ordem` como campo editável abriria a porta para dois degraus com ordem 3 e um buraco no 2.
//
// A escada NÃO tem o Cliente+ (NIVEIS §2.1): a marca é outra coisa e vive em `marca-vip.tsx`.
import { useState } from "react";
import { ArrowDown, ArrowUp, ChevronDown, ChevronRight, Plus, Trash01, Users01 } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { BENEFICIOS_VAZIOS, type BeneficiosDeCliente, type MetricaDeNivel, type NoDeRegra } from "@/lib/api/niveis";
import { NIV_CORES, NIV_MAX_DEGRAUS, NIV_MAX_TAMANHO_NOME, nivDescreverRegra, nivOpcoesDeCor } from "@/lib/labels/niveis";
import { cx } from "@/utils/cx";
import { EditorDeBeneficios } from "./editor-de-beneficios";
import { EditorDeRegra } from "./editor-de-regra";
import { SeloDeNivel } from "./selo-de-nivel";

/** Degrau no formulário. `id: null` = degrau novo; `chave` é só para o React e para o acordeão. */
export interface DegrauEmEdicao {
    id: string | null;
    chave: string;
    nome: string;
    cor: string | null;
    regras: NoDeRegra | null;
    beneficios: BeneficiosDeCliente;
    ativo: boolean;
    clientes: number;
    /** A tela não edita: vem do servidor e volta igual na gravação. */
    carenciaDias: number | null;
}

export function degrauNovo(indice: number): DegrauEmEdicao {
    return {
        id: null,
        chave: `novo-${indice}-${Math.random().toString(36).slice(2, 8)}`,
        nome: "",
        cor: NIV_CORES[3].id,
        regras: null,
        beneficios: { ...BENEFICIOS_VAZIOS },
        ativo: true,
        clientes: 0,
        carenciaDias: null,
    };
}

export interface EscadaDoClienteProps {
    degraus: DegrauEmEdicao[];
    metricas: MetricaDeNivel[];
    onChange: (degraus: DegrauEmEdicao[]) => void;
    podeEditar: boolean;
    salvando?: boolean;
}

export function EscadaDoCliente({ degraus, metricas, onChange, podeEditar, salvando }: EscadaDoClienteProps) {
    // Acordeão: um degrau aberto por vez. A régua tem regra e sete benefícios por degrau — tudo
    // aberto de uma vez são oito telas de rolagem antes do primeiro campo que a pessoa procura.
    const [aberto, setAberto] = useState<string | null>(degraus[0]?.chave ?? null);
    const travado = !podeEditar || !!salvando;

    const trocar = (indice: number, mudanca: Partial<DegrauEmEdicao>) => {
        const copia = [...degraus];
        copia[indice] = { ...copia[indice], ...mudanca };
        onChange(copia);
    };

    const mover = (indice: number, direcao: -1 | 1) => {
        const destino = indice + direcao;
        // A base (índice 0) não sai do lugar, e ninguém passa por cima dela.
        if (destino < 1 || destino >= degraus.length || indice < 1) return;
        const copia = [...degraus];
        [copia[indice], copia[destino]] = [copia[destino], copia[indice]];
        onChange(copia);
    };

    const remover = (indice: number) => {
        if (indice === 0) return;
        onChange(degraus.filter((_, i) => i !== indice));
    };

    const rotulosPorCampo = Object.fromEntries(metricas.map((m) => [m.campo, m.rotulo]));

    return (
        <div className="flex flex-col gap-3">
            <ul className="flex flex-col gap-3">
                {degraus.map((degrau, indice) => {
                    const ehBase = indice === 0;
                    const estaAberto = aberto === degrau.chave;
                    const nome = degrau.nome.trim() || `Degrau ${indice + 1}`;

                    return (
                        <li key={degrau.chave} className={cx("rounded-xl ring-1 ring-secondary", degrau.ativo ? "bg-primary" : "bg-secondary")}>
                            <div className="flex flex-wrap items-center gap-2 p-3">
                                <button
                                    type="button"
                                    aria-expanded={estaAberto}
                                    onClick={() => setAberto(estaAberto ? null : degrau.chave)}
                                    className="flex min-h-11 min-w-0 flex-1 items-center gap-2 rounded-lg px-1 text-left outline-focus-ring hover:bg-primary_hover focus-visible:outline-2"
                                >
                                    {estaAberto ? (
                                        <ChevronDown className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                                    ) : (
                                        <ChevronRight className="size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                                    )}
                                    <span className="text-xs font-semibold text-quaternary tabular-nums">{indice + 1}</span>
                                    <SeloDeNivel degrau={{ nome, cor: degrau.cor, ordem: indice + 1 }} size="sm" />
                                    {ehBase && (
                                        <Badge size="sm" color="gray">
                                            Base
                                        </Badge>
                                    )}
                                    {!degrau.ativo && (
                                        <Badge size="sm" color="warning">
                                            Desligado
                                        </Badge>
                                    )}
                                    <span className="ml-auto flex shrink-0 items-center gap-1 text-xs text-tertiary">
                                        <Users01 className="size-3.5" aria-hidden="true" />
                                        {degrau.clientes}
                                    </span>
                                </button>

                                <div className="flex shrink-0 items-center gap-1">
                                    <Button
                                        size="sm"
                                        color="tertiary"
                                        className="min-h-11"
                                        iconLeading={ArrowUp}
                                        aria-label={`Subir ${nome}`}
                                        isDisabled={travado || indice <= 1}
                                        onClick={() => mover(indice, -1)}
                                    />
                                    <Button
                                        size="sm"
                                        color="tertiary"
                                        className="min-h-11"
                                        iconLeading={ArrowDown}
                                        aria-label={`Descer ${nome}`}
                                        isDisabled={travado || ehBase || indice >= degraus.length - 1}
                                        onClick={() => mover(indice, 1)}
                                    />
                                    <Button
                                        size="sm"
                                        color="tertiary-destructive"
                                        className="min-h-11"
                                        iconLeading={Trash01}
                                        aria-label={`Remover ${nome}`}
                                        isDisabled={travado || ehBase}
                                        onClick={() => remover(indice)}
                                    />
                                </div>
                            </div>

                            {estaAberto && (
                                <div className="flex flex-col gap-4 border-t border-secondary p-3 lg:p-4">
                                    <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                                        <Input
                                            label="Nome do degrau"
                                            placeholder="Cliente Prata"
                                            maxLength={NIV_MAX_TAMANHO_NOME}
                                            isDisabled={travado}
                                            value={degrau.nome}
                                            onChange={(v) => trocar(indice, { nome: v })}
                                        />
                                        <Select
                                            label="Cor do selo"
                                            isDisabled={travado}
                                            value={degrau.cor ?? NIV_CORES[0].id}
                                            onChange={(v) => trocar(indice, { cor: v })}
                                            options={nivOpcoesDeCor(degrau.cor)}
                                        />
                                    </div>

                                    <Toggle
                                        size="md"
                                        label={degrau.ativo ? "Degrau em uso" : "Degrau desligado"}
                                        hint={
                                            degrau.ativo
                                                ? "O cálculo pode colocar clientes neste degrau."
                                                : "O cálculo deixa de usar este degrau; quem está nele cai para o degrau abaixo no próximo cálculo."
                                        }
                                        isSelected={degrau.ativo}
                                        isDisabled={travado || ehBase}
                                        onChange={(v) => trocar(indice, { ativo: v })}
                                    />

                                    <div className="flex flex-col gap-2">
                                        <h3 className="text-sm font-semibold text-secondary">Quem entra neste degrau</h3>
                                        {ehBase ? (
                                            <p className="rounded-lg bg-secondary px-3 py-2.5 text-sm text-tertiary">
                                                A base é <strong className="text-secondary">todo mundo</strong>: não tem condição e não pode sair da escada. É o
                                                degrau de quem acabou de chegar e de quem não bate em nenhuma outra regra.
                                            </p>
                                        ) : (
                                            <EditorDeRegra
                                                regra={degrau.regras}
                                                metricas={metricas}
                                                isDisabled={travado}
                                                contexto={nome}
                                                textoVazio="Sem condição, o cálculo nunca coloca ninguém aqui. Só o override manual, na ficha do cliente."
                                                onChange={(regra) => trocar(indice, { regras: regra })}
                                            />
                                        )}
                                    </div>

                                    <div className="flex flex-col gap-2 border-t border-secondary pt-4">
                                        <h3 className="text-sm font-semibold text-secondary">O que o cliente ganha neste degrau</h3>
                                        <EditorDeBeneficios
                                            beneficios={degrau.beneficios}
                                            isDisabled={travado}
                                            contexto={nome}
                                            onChange={(beneficios) => trocar(indice, { beneficios })}
                                        />
                                    </div>
                                </div>
                            )}

                            {!estaAberto && !ehBase && (
                                <p className="truncate border-t border-secondary px-4 py-2 text-xs text-tertiary">
                                    {nivDescreverRegra(degrau.regras, rotulosPorCampo)}
                                </p>
                            )}
                        </li>
                    );
                })}
            </ul>

            <div className="flex flex-wrap items-center gap-3">
                <Button
                    size="md"
                    color="secondary"
                    className="min-h-11"
                    iconLeading={Plus}
                    isDisabled={travado || degraus.length >= NIV_MAX_DEGRAUS}
                    onClick={() => {
                        const novo = degrauNovo(degraus.length);
                        onChange([...degraus, novo]);
                        setAberto(novo.chave);
                    }}
                >
                    Acrescentar degrau
                </Button>
                <p className="text-xs text-tertiary">
                    {degraus.length} de {NIV_MAX_DEGRAUS} degraus. A ordem aqui é a ordem da escada, de baixo para cima.
                </p>
            </div>
        </div>
    );
}

export default EscadaDoCliente;
