// Barra de filtro da auditoria (TELAS §3.30: entidade, ação, ator, período, só destaques).
//
// O período fica em chips (o padrão de data rápida da casa, DateChips) porque é o filtro que se troca
// mais — e aqui ele olha para TRÁS: "7 dias", "30 dias", "90 dias" e um intervalo escolhido. Autor,
// entidade e ação vêm de GET /api/auditoria/filtros, com a contagem do período, então a lista não
// oferece opção que não devolveria nada.
import { Calendar, SearchLg } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import { ChipGroup } from "@/components/shared/chip-group";
import { FilterBar } from "@/components/shared/filter-bar";
import type { AuditoriaOpcoes } from "@/lib/api/auditoria";

/** Períodos rápidos, todos olhando para trás a partir de hoje. */
export type PeriodoChave = "hoje" | "7d" | "30d" | "90d" | "tudo" | "personalizado";

export interface AuditoriaFiltrosValor {
    periodo: PeriodoChave;
    /** `YYYY-MM-DD`, só no período personalizado. */
    de: string | null;
    ate: string | null;
    atorId: string | null;
    entidade: string | null;
    acao: string | null;
    destaque: boolean;
    busca: string;
}

export const FILTROS_AUDITORIA_PADRAO: AuditoriaFiltrosValor = {
    periodo: "30d",
    de: null,
    ate: null,
    atorId: null,
    entidade: null,
    acao: null,
    destaque: false,
    busca: "",
};

const PERIODO_LABELS: Record<PeriodoChave, string> = {
    hoje: "Hoje",
    "7d": "7 dias",
    "30d": "30 dias",
    "90d": "90 dias",
    tudo: "Tudo",
    personalizado: "Escolher",
};

const PERIODO_DIAS: Partial<Record<PeriodoChave, number>> = { hoje: 0, "7d": 6, "30d": 29, "90d": 89 };

const pad = (n: number) => String(n).padStart(2, "0");

/** Date → "YYYY-MM-DD" no fuso de quem está olhando (a API resolve o dia no fuso da oficina). */
function diaLocal(data: Date): string {
    return `${data.getFullYear()}-${pad(data.getMonth() + 1)}-${pad(data.getDate())}`;
}

/** Converte o valor da barra nas datas que a API espera (`de`/`ate` como `YYYY-MM-DD`). */
export function periodoParaDatas(valor: AuditoriaFiltrosValor): { de: string | null; ate: string | null } {
    if (valor.periodo === "tudo") return { de: null, ate: null };
    if (valor.periodo === "personalizado") return { de: valor.de, ate: valor.ate };

    const dias = PERIODO_DIAS[valor.periodo] ?? 29;
    const hoje = new Date();
    const inicio = new Date(hoje);
    inicio.setDate(inicio.getDate() - dias);
    return { de: diaLocal(inicio), ate: diaLocal(hoje) };
}

/** Quantos filtros além do período estão ativos (para o botão "Limpar filtros"). */
export function filtrosAtivos(valor: AuditoriaFiltrosValor): number {
    return [valor.atorId, valor.entidade, valor.acao, valor.destaque || null, valor.busca.trim() || null].filter(Boolean).length;
}

export interface AuditoriaFiltrosProps {
    valor: AuditoriaFiltrosValor;
    onChange: (valor: AuditoriaFiltrosValor) => void;
    /** Opções vindas de GET /api/auditoria/filtros (ausentes enquanto carregam). */
    opcoes?: AuditoriaOpcoes;
    isLoading?: boolean;
}

/** `{ id, label }` com a contagem como texto de apoio (CONTEXTO §5.2). */
function paraItens(opcoes: { id: string; label: string; total: number }[] | undefined, rotuloTudo: string) {
    return [{ id: "", label: rotuloTudo }, ...(opcoes ?? []).map((o) => ({ id: o.id, label: o.label, supportingText: String(o.total) }))];
}

export function AuditoriaFiltros({ valor, onChange, opcoes, isLoading }: AuditoriaFiltrosProps) {
    const atualizar = (parcial: Partial<AuditoriaFiltrosValor>) => onChange({ ...valor, ...parcial });
    const hoje = diaLocal(new Date());

    return (
        <div className="flex flex-col gap-3">
            <FilterBar
                aria-label="Período"
                options={(Object.keys(PERIODO_LABELS) as PeriodoChave[]).map((id) => ({
                    id,
                    label: PERIODO_LABELS[id],
                    icon: id === "personalizado" ? Calendar : undefined,
                }))}
                value={valor.periodo}
                onChange={(id) => atualizar({ periodo: id as PeriodoChave })}
            >
                <Input
                    aria-label="Buscar na auditoria"
                    placeholder="Buscar por autor, ação ou valor"
                    value={valor.busca}
                    onChange={(texto) => atualizar({ busca: texto })}
                    icon={SearchLg}
                    size="sm"
                    wrapperClassName="w-full sm:w-72"
                />
            </FilterBar>

            {valor.periodo === "personalizado" && (
                <div className="flex flex-wrap items-end gap-3">
                    <label className="flex flex-col gap-1.5 text-sm font-medium text-secondary">
                        De
                        <input
                            type="date"
                            value={valor.de ?? ""}
                            max={valor.ate ?? hoje}
                            onChange={(evento) => atualizar({ de: evento.target.value || null })}
                            className="min-h-11 rounded-lg bg-primary px-3 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset focus-visible:ring-2 focus-visible:ring-brand"
                        />
                    </label>
                    <label className="flex flex-col gap-1.5 text-sm font-medium text-secondary">
                        Até
                        <input
                            type="date"
                            value={valor.ate ?? ""}
                            min={valor.de ?? undefined}
                            max={hoje}
                            onChange={(evento) => atualizar({ ate: evento.target.value || null })}
                            className="min-h-11 rounded-lg bg-primary px-3 text-md text-primary shadow-xs ring-1 ring-primary outline-hidden ring-inset focus-visible:ring-2 focus-visible:ring-brand"
                        />
                    </label>
                </div>
            )}

            <div className="grid gap-3 sm:grid-cols-2 lg:grid-cols-3">
                <Select
                    label="Autor"
                    size="sm"
                    isDisabled={isLoading}
                    options={paraItens(opcoes?.atores, "Todos os autores")}
                    value={valor.atorId ?? ""}
                    onChange={(id) => atualizar({ atorId: id || null })}
                />
                <Select
                    label="Tipo de registro"
                    size="sm"
                    isDisabled={isLoading}
                    options={paraItens(opcoes?.entidades, "Todos os tipos")}
                    value={valor.entidade ?? ""}
                    onChange={(id) => atualizar({ entidade: id || null })}
                />
                <Select
                    label="Ação"
                    size="sm"
                    isDisabled={isLoading}
                    options={paraItens(opcoes?.acoes, "Todas as ações")}
                    value={valor.acao ?? ""}
                    onChange={(id) => atualizar({ acao: id || null })}
                />
            </div>

            <div className="flex flex-wrap items-center justify-between gap-3">
                <Toggle
                    label="Só destaques"
                    hint="Preço alterado após aprovação, exclusão, reabertura e reversão"
                    size="sm"
                    isSelected={valor.destaque}
                    onChange={(ligado) => atualizar({ destaque: ligado })}
                />
                {filtrosAtivos(valor) > 0 && (
                    <Button
                        color="link-color"
                        size="sm"
                        onClick={() => onChange({ ...FILTROS_AUDITORIA_PADRAO, periodo: valor.periodo, de: valor.de, ate: valor.ate })}
                    >
                        Limpar filtros
                    </Button>
                )}
            </div>
        </div>
    );
}

/** Chips de período como grupo isolado (usado pelo cabeçalho compacto do mobile). */
export function AuditoriaPeriodoChips({ valor, onChange }: { valor: PeriodoChave; onChange: (valor: PeriodoChave) => void }) {
    return (
        <ChipGroup
            aria-label="Período"
            allowEmpty={false}
            size="sm"
            scroll
            value={valor}
            onChange={(id) => id && onChange(id as PeriodoChave)}
            options={(Object.keys(PERIODO_LABELS) as PeriodoChave[]).map((id) => ({ id, label: PERIODO_LABELS[id] }))}
        />
    );
}
