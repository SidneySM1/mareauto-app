// Aba Módulos (TELAS §3.29; REQUISITOS §1). A aba mais sensível da tela: é aqui que o dono liga e
// desliga partes inteiras do sistema.
//
// Três regras que a tela PRECISA deixar claras, porque o backend as cumpre e ninguém adivinha:
//  1. cada toggle diz, em uma linha, o que passa a existir quando liga (`CFG_MODULO_DESCRICOES`);
//  2. desligar NÃO apaga dado — as telas somem, as linhas ficam (`CFG_AVISO_MODULOS`);
//  3. só o Dono pode mexer; Gerente vê tudo em leitura (`configuracoes.modulos`, REQUISITOS §3).
//
// Desligar o Estoque com peça reservada volta 409 `estoque_com_reservas` com a lista das peças: o
// erro é mostrado dentro da aba, com os nomes, e não só como toast que desaparece.
import { useState } from "react";
import { AlertTriangle, Lock01 } from "@untitledui/icons";
import { Toggle } from "@/components/base/toggle/toggle";
import { ConfirmModal } from "@/components/application/modals/confirm-modal";
import { ApiError } from "@/lib/api";
import type { ConfiguracoesCompletas, ModulosBody } from "@/lib/api/configuracoes";
import type { ModulosFlags } from "@/lib/api/types";
import {
    CFG_AVISO_MODULOS,
    CFG_AVISO_SO_DONO,
    CFG_MODULOS,
    CFG_MODULO_AO_DESLIGAR,
    CFG_MODULO_DESCRICOES,
} from "@/lib/labels/configuracoes";
import { MODULE_LABELS } from "@/lib/labels/base";
import { cx } from "@/utils/cx";
import { Avisos, Secao } from "./secao";

export interface ModulosPanelProps {
    dados: ConfiguracoesCompletas;
    /** `configuracoes.modulos` — só Dono. */
    podeEditar: boolean;
    salvando: boolean;
    avisos: readonly string[];
    /** Erro da última tentativa (para o 409 `estoque_com_reservas` virar lista na tela). */
    erro?: unknown;
    onSalvar: (body: ModulosBody) => void;
}

/** Peças com reserva aberta que o 409 devolve em `itens`. */
function itensDoConflito(erro: unknown): string[] {
    if (!(erro instanceof ApiError) || erro.code !== "estoque_com_reservas") return [];
    const itens = erro.data?.itens;
    return Array.isArray(itens) ? itens.map(String) : [];
}

export function ModulosPanel({ dados, podeEditar, salvando, avisos, erro, onSalvar }: ModulosPanelProps) {
    const flags = dados.modulos;
    const [confirmar, setConfirmar] = useState<keyof ModulosFlags | null>(null);

    const conflito = itensDoConflito(erro);
    const erroGeral = erro instanceof ApiError && conflito.length === 0 ? erro.message : null;

    const alternar = (modulo: keyof ModulosFlags, ligado: boolean) => {
        // Desligar é a direção perigosa: pede confirmação dizendo o que sai da tela.
        if (!ligado) {
            setConfirmar(modulo);
            return;
        }
        onSalvar({ [modulo]: true } as ModulosBody);
    };

    const confirmarDesligar = () => {
        if (!confirmar) return;
        onSalvar({ [confirmar]: false } as ModulosBody);
        setConfirmar(null);
    };

    return (
        <div className="flex flex-col gap-4">
            {!podeEditar && (
                <p className="flex items-start gap-2 rounded-lg bg-secondary px-4 py-3 text-sm text-secondary">
                    <Lock01 className="mt-0.5 size-4 shrink-0 text-fg-quaternary" aria-hidden="true" />
                    {CFG_AVISO_SO_DONO}
                </p>
            )}

            <p className="rounded-lg bg-brand-primary px-4 py-3 text-sm text-brand-secondary">{CFG_AVISO_MODULOS}</p>

            {conflito.length > 0 && (
                <section className="flex flex-col gap-2 rounded-lg bg-error-primary px-4 py-3 text-sm text-error-primary" aria-live="polite">
                    <strong className="flex items-center gap-2 font-semibold">
                        <AlertTriangle className="size-4 shrink-0" aria-hidden="true" />
                        Há peças com quantidade reservada
                    </strong>
                    <p>Entregue ou cancele os pedidos de peça abertos antes de desligar o Estoque.</p>
                    <ul className="list-inside list-disc">
                        {conflito.map((item) => (
                            <li key={item}>{item}</li>
                        ))}
                    </ul>
                </section>
            )}

            {erroGeral && (
                <p className="rounded-lg bg-error-primary px-4 py-3 text-sm text-error-primary" aria-live="polite">
                    {erroGeral}
                </p>
            )}

            <Avisos itens={avisos} />

            <Secao titulo="Módulos opcionais" descricao="O sistema funciona sem nenhum deles; ligue o que a sua oficina usa.">
                <ul className="flex flex-col divide-y divide-secondary">
                    {CFG_MODULOS.map((modulo) => {
                        const ligado = !!flags[modulo];
                        // Comissão depende do Financeiro (DOMINIO §2.2): sem ele, o toggle fica travado
                        // com a explicação, em vez de deixar o dono tentar e levar um 400.
                        const travado = modulo === "comissao" && !flags.financeiro;

                        return (
                            <li key={modulo} className="flex items-start justify-between gap-4 py-4 first:pt-0 last:pb-0">
                                <div className="min-w-0">
                                    <p className={cx("text-sm font-semibold text-primary", travado && "text-tertiary")}>
                                        {MODULE_LABELS[modulo]}
                                    </p>
                                    <p className="mt-0.5 text-sm text-tertiary">{CFG_MODULO_DESCRICOES[modulo]}</p>
                                    {travado && <p className="mt-1 text-xs text-warning-primary">Ligue o Financeiro para poder usar a comissão.</p>}
                                    {modulo === "filiais" && (
                                        <p className="mt-1 text-xs text-tertiary">Previsto para depois: hoje as telas seguem com uma filial só.</p>
                                    )}
                                </div>
                                <Toggle
                                    size="md"
                                    aria-label={`${MODULE_LABELS[modulo]}: ${ligado ? "ligado" : "desligado"}`}
                                    isSelected={ligado}
                                    isDisabled={!podeEditar || salvando || travado}
                                    onChange={(valor) => alternar(modulo, valor)}
                                    className="shrink-0 pt-0.5"
                                />
                            </li>
                        );
                    })}
                </ul>
            </Secao>

            <ConfirmModal
                isOpen={confirmar !== null}
                icon={AlertTriangle}
                title={confirmar ? `Desligar ${MODULE_LABELS[confirmar]}?` : ""}
                confirmLabel="Desligar"
                busy={salvando}
                onConfirm={confirmarDesligar}
                onClose={() => setConfirmar(null)}
            >
                <span className="flex flex-col gap-2">
                    <span>{confirmar ? CFG_MODULO_AO_DESLIGAR[confirmar] : ""}</span>
                    <span className="font-medium text-secondary">{CFG_AVISO_MODULOS}</span>
                </span>
            </ConfirmModal>
        </div>
    );
}

export default ModulosPanel;
