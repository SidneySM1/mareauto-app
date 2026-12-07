// Aba Atendimento (TELAS §3.29; CFG-01): os ~40 parâmetros de DOMINIO §2.2 em sete grupos.
//
// A tela é DECLARATIVA (a lista `CAMPOS` abaixo) e não 40 blocos de JSX repetidos: o parâmetro novo
// entra como uma linha na lista, com o grupo e o tipo, e já aparece com rótulo, dica e faixa. Foi o
// que evitou a tentação de dividir isto em mais quatro abas — a aba Radar e a aba Mensagens de
// TELAS §3.29 são GRUPOS daqui, porque tudo o que elas mostrariam é parâmetro do mesmo registro e
// um único `PUT /api/configuracoes/parametros` grava os sete grupos.
import { useEffect, useRef, useState } from "react";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { MoneyInput } from "@/components/shared/money-input";
import { PercentInput } from "@/components/shared/percent-input";
import { ApiError } from "@/lib/api";
import type { ConfiguracoesCompletas, ParametrosBody } from "@/lib/api/configuracoes";
import type { TenantParametros } from "@/lib/api/types";
import {
    CFG_FAIXAS,
    CFG_GRUPOS_DE_PARAMETRO,
    CFG_PAPEIS_DA_FILA,
    CFG_PARAMETRO_DICAS,
    CFG_PARAMETRO_LABELS,
    type GrupoDeParametro,
} from "@/lib/labels/configuracoes";
import { Avisos, BarraDeSalvar, Campos, Secao } from "./secao";

type Chave = keyof TenantParametros;
type Tipo = "inteiro" | "dinheiro" | "percentual" | "booleano" | "hora" | "texto" | "papelDaFila";

interface CampoSpec {
    chave: Chave;
    grupo: GrupoDeParametro;
    tipo: Tipo;
    /** Só aparece quando a condição é verdadeira (ex.: mínimo de fotos só com a exigência ligada). */
    visivelSe?: (p: TenantParametros) => boolean;
}

/** Ordem dos campos dentro de cada grupo é a ordem desta lista. */
const CAMPOS: CampoSpec[] = [
    { chave: "quoteValidityDays", grupo: "orcamento", tipo: "inteiro" },
    { chave: "quoteReminderHours", grupo: "orcamento", tipo: "inteiro" },
    { chave: "defaultWarrantyDays", grupo: "orcamento", tipo: "inteiro" },
    { chave: "defaultWarrantyKm", grupo: "orcamento", tipo: "inteiro" },

    { chave: "requireCheckInPhotos", grupo: "checkin", tipo: "booleano" },
    { chave: "minCheckInPhotos", grupo: "checkin", tipo: "inteiro", visivelSe: (p) => p.requireCheckInPhotos },
    { chave: "requireFullCheckIn", grupo: "checkin", tipo: "booleano" },
    { chave: "requireChecklistOnReady", grupo: "checkin", tipo: "booleano" },
    { chave: "requireAfterPhotoOnReady", grupo: "checkin", tipo: "booleano" },
    { chave: "mechanicCanSendQuote", grupo: "checkin", tipo: "booleano" },
    { chave: "mechanicCanDeliver", grupo: "checkin", tipo: "booleano" },
    { chave: "mechanicSeesCustomerPhone", grupo: "checkin", tipo: "booleano" },

    { chave: "defaultHourlyRate", grupo: "comercial", tipo: "dinheiro" },
    { chave: "maxDiscountPercentWithoutApproval", grupo: "comercial", tipo: "percentual" },
    { chave: "depositPercentForParts", grupo: "comercial", tipo: "percentual" },

    { chave: "defaultDailyKm", grupo: "manutencao", tipo: "inteiro" },
    { chave: "maintenanceDueSoonDays", grupo: "manutencao", tipo: "inteiro" },
    { chave: "maintenanceDueSoonKm", grupo: "manutencao", tipo: "inteiro" },
    { chave: "maintenanceReminderDaysBefore", grupo: "manutencao", tipo: "inteiro" },

    { chave: "sendWindowStart", grupo: "mensagens", tipo: "hora" },
    { chave: "sendWindowEnd", grupo: "mensagens", tipo: "hora" },
    { chave: "reactiveWindowEnd", grupo: "mensagens", tipo: "hora" },
    { chave: "teamWindowStart", grupo: "mensagens", tipo: "hora" },
    { chave: "teamWindowEnd", grupo: "mensagens", tipo: "hora" },
    { chave: "marketingMaxPerCustomerPerWeek", grupo: "mensagens", tipo: "inteiro" },

    { chave: "radarDailyLimit", grupo: "radar", tipo: "inteiro" },
    { chave: "radarBatchHour", grupo: "radar", tipo: "hora" },
    { chave: "radarDefaultQueueRole", grupo: "radar", tipo: "papelDaFila" },
    { chave: "radarSuggestionTtlDays", grupo: "radar", tipo: "inteiro" },
    { chave: "radarVehicleCooldownDays", grupo: "radar", tipo: "inteiro" },
    { chave: "radarCustomerCooldownDays", grupo: "radar", tipo: "inteiro" },
    { chave: "radarReentryAfterExpireDays", grupo: "radar", tipo: "inteiro" },
    { chave: "radarContactNoReplyHours", grupo: "radar", tipo: "inteiro" },
    { chave: "radarContactAutoCancelDays", grupo: "radar", tipo: "inteiro" },

    { chave: "staleOsHours", grupo: "operacao", tipo: "inteiro" },
    { chave: "promisedAtOverdueGraceMinutes", grupo: "operacao", tipo: "inteiro" },
    { chave: "readyNotCollectedWhatsAppHours", grupo: "operacao", tipo: "inteiro" },
    { chave: "surveyDelayHours", grupo: "operacao", tipo: "inteiro" },
    { chave: "followUpDelayDays", grupo: "operacao", tipo: "inteiro" },
    { chave: "dailySummaryEnabled", grupo: "operacao", tipo: "booleano" },
    { chave: "dailySummaryHour", grupo: "operacao", tipo: "inteiro", visivelSe: (p) => p.dailySummaryEnabled },
    { chave: "weeklySummaryEnabled", grupo: "operacao", tipo: "booleano" },
    { chave: "googleReviewUrl", grupo: "operacao", tipo: "texto" },
];

export interface ParametrosFormProps {
    dados: ConfiguracoesCompletas;
    podeEditar: boolean;
    salvando: boolean;
    avisos: readonly string[];
    /** Último erro, para o `fields` do 400 virar mensagem campo a campo. */
    erro?: unknown;
    onSalvar: (body: ParametrosBody) => void;
}

/** Erros por campo do `400 validacao` (API §0). */
function camposComErro(erro: unknown): Record<string, string> {
    return erro instanceof ApiError ? (erro.fields ?? {}) : {};
}

export function ParametrosForm({ dados, podeEditar, salvando, avisos, erro, onSalvar }: ParametrosFormProps) {
    const [form, setForm] = useState<TenantParametros>(dados.parametros);
    const original = useRef(dados.parametros);

    useEffect(() => {
        setForm(dados.parametros);
        original.current = dados.parametros;
    }, [dados.parametros]);

    const erros = camposComErro(erro);
    const sujo = CAMPOS.some(({ chave }) => form[chave] !== original.current[chave]);

    const set = <K extends Chave>(chave: K, valor: TenantParametros[K]) => setForm((f) => ({ ...f, [chave]: valor }));

    // Manda só o que mudou: menos chance de um campo que a tela não mostra ser sobrescrito, e o
    // diff da auditoria fica com as linhas que a pessoa realmente tocou.
    const salvar = () => {
        const body: ParametrosBody = {};
        for (const { chave } of CAMPOS) {
            if (form[chave] !== original.current[chave]) (body as Record<string, unknown>)[chave] = form[chave];
        }
        onSalvar(body);
    };

    return (
        <div className="flex flex-col gap-4">
            <Avisos itens={avisos} />

            {CFG_GRUPOS_DE_PARAMETRO.map((grupo) => {
                const campos = CAMPOS.filter((c) => c.grupo === grupo.id && (!c.visivelSe || c.visivelSe(form)));
                if (campos.length === 0) return null;

                const booleanos = campos.filter((c) => c.tipo === "booleano");
                const outros = campos.filter((c) => c.tipo !== "booleano");

                return (
                    <Secao key={grupo.id} titulo={grupo.label} descricao={grupo.descricao}>
                        {booleanos.length > 0 && (
                            <ul className="flex flex-col divide-y divide-secondary">
                                {booleanos.map(({ chave }) => (
                                    <li key={chave} className="flex items-start justify-between gap-4 py-3 first:pt-0 last:pb-0">
                                        <div className="min-w-0">
                                            <p className="text-sm font-medium text-secondary">{CFG_PARAMETRO_LABELS[chave]}</p>
                                            {CFG_PARAMETRO_DICAS[chave] && (
                                                <p className="mt-0.5 text-xs text-tertiary">{CFG_PARAMETRO_DICAS[chave]}</p>
                                            )}
                                        </div>
                                        <Toggle
                                            size="md"
                                            aria-label={CFG_PARAMETRO_LABELS[chave]}
                                            isSelected={!!form[chave]}
                                            isDisabled={!podeEditar || salvando}
                                            onChange={(v) => set(chave, v as TenantParametros[typeof chave])}
                                            className="shrink-0 pt-0.5"
                                        />
                                    </li>
                                ))}
                            </ul>
                        )}

                        {outros.length > 0 && (
                            <Campos>
                                {outros.map((campo) => (
                                    <CampoDeParametro
                                        key={campo.chave}
                                        campo={campo}
                                        valores={form}
                                        erro={erros[campo.chave]}
                                        isDisabled={!podeEditar || salvando}
                                        onChange={set}
                                    />
                                ))}
                            </Campos>
                        )}
                    </Secao>
                );
            })}

            <Secao titulo="Salvar alterações" descricao="Vale para as próximas OS; nada do que já aconteceu muda.">
                <BarraDeSalvar
                    sujo={sujo}
                    salvando={salvando}
                    podeEditar={podeEditar}
                    onSalvar={salvar}
                    onDescartar={() => setForm(original.current)}
                />
            </Secao>
        </div>
    );
}

interface CampoDeParametroProps {
    campo: CampoSpec;
    valores: TenantParametros;
    erro?: string;
    isDisabled: boolean;
    onChange: <K extends Chave>(chave: K, valor: TenantParametros[K]) => void;
}

function CampoDeParametro({ campo, valores, erro, isDisabled, onChange }: CampoDeParametroProps) {
    const { chave, tipo } = campo;
    const label = CFG_PARAMETRO_LABELS[chave] ?? chave;
    const faixa = CFG_FAIXAS[chave];
    const dica = erro ?? CFG_PARAMETRO_DICAS[chave] ?? (faixa ? `De ${faixa.min} a ${faixa.max}.` : undefined);
    const valor = valores[chave];

    if (tipo === "dinheiro") {
        return (
            <MoneyInput
                label={label}
                value={typeof valor === "number" ? valor : null}
                onChange={(v) => onChange(chave, (v ?? 0) as TenantParametros[typeof chave])}
                isDisabled={isDisabled}
                isInvalid={!!erro}
                hint={dica}
                suffix="/ hora"
            />
        );
    }

    if (tipo === "percentual") {
        return (
            <PercentInput
                label={label}
                value={typeof valor === "number" ? valor : null}
                onChange={(v) => onChange(chave, (v ?? 0) as TenantParametros[typeof chave])}
                isDisabled={isDisabled}
                isInvalid={!!erro}
                hint={dica}
            />
        );
    }

    if (tipo === "hora") {
        return (
            <Input
                label={label}
                type="time"
                value={typeof valor === "string" ? valor : ""}
                onChange={(v) => onChange(chave, v as TenantParametros[typeof chave])}
                isDisabled={isDisabled}
                isInvalid={!!erro}
                hint={dica}
            />
        );
    }

    if (tipo === "papelDaFila") {
        return (
            <Select
                label={label}
                options={CFG_PAPEIS_DA_FILA.map((p) => ({ id: p.id, label: p.label }))}
                value={typeof valor === "string" ? valor : null}
                onChange={(v) => onChange(chave, v as TenantParametros[typeof chave])}
                isDisabled={isDisabled}
                isInvalid={!!erro}
                hint={dica}
            />
        );
    }

    if (tipo === "texto") {
        return (
            <Input
                label={label}
                value={typeof valor === "string" ? valor : ""}
                onChange={(v) => onChange(chave, (v.trim() === "" ? "" : v) as TenantParametros[typeof chave])}
                isDisabled={isDisabled}
                isInvalid={!!erro}
                hint={dica}
                placeholder="https://g.page/r/.../review"
                className="sm:col-span-2"
            />
        );
    }

    // Inteiro. Texto com `inputMode="numeric"`: o teclado do celular abre numérico e a máscara
    // não deixa entrar letra, sem o comportamento imprevisível de `type="number"` no toque.
    return (
        <Input
            label={label}
            inputMode="numeric"
            value={valor === null || valor === undefined ? "" : String(valor)}
            onChange={(v) => {
                const digitos = v.replace(/\D/g, "");
                onChange(chave, (digitos === "" ? 0 : Number(digitos)) as TenantParametros[typeof chave]);
            }}
            isDisabled={isDisabled}
            isInvalid={!!erro}
            hint={dica}
        />
    );
}

export default ParametrosForm;
