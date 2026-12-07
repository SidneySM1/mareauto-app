// Seletor de período dos Relatórios (TELAS §3.24): chips de período + agrupamento do eixo.
//
// A linha leva a classe `linha-de-filtros` (CONTEXTO §5.4), que impõe 44 px a todo controle direto
// — por isso NÃO há `min-h-11` aqui. Sem ela, o `size="sm"` do Select e o do chip rendem alturas
// diferentes e a linha fica em degrau, que é o defeito que a lista de OS já pagou.
import { Download01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Select } from "@/components/base/select/select";
import { FilterBar } from "@/components/shared/filter-bar";
import type { AgrupamentoDeRelatorio } from "@/lib/api/relatorios";
import { AGRUPAMENTOS_DE_RELATORIO, PERIODOS_DE_RELATORIO, type PeriodoDeRelatorio } from "@/lib/labels/relatorios";

export interface PeriodoFiltroProps {
    periodo: PeriodoDeRelatorio;
    onPeriodo: (periodo: PeriodoDeRelatorio) => void;
    agrupar: AgrupamentoDeRelatorio;
    onAgrupar: (agrupar: AgrupamentoDeRelatorio) => void;
    /** Rótulo do período já montado pelo servidor ("01/12/2026 a 07/12/2026"). */
    rotulo?: string | null;
    onExportar?: () => void;
    exportando?: boolean;
}

export function PeriodoFiltro({ periodo, onPeriodo, agrupar, onAgrupar, rotulo, onExportar, exportando }: PeriodoFiltroProps) {
    return (
        <div className="linha-de-filtros flex flex-col gap-3">
            <FilterBar
                aria-label="Período do relatório"
                options={PERIODOS_DE_RELATORIO.map((p) => ({ id: p.id, label: p.label }))}
                value={periodo}
                onChange={(id) => onPeriodo(id as PeriodoDeRelatorio)}
            >
                <div className="flex items-center gap-2">
                    <Select
                        label="Agrupar por"
                        hideLabel
                        size="sm"
                        className="w-40"
                        options={AGRUPAMENTOS_DE_RELATORIO.map((a) => ({ id: a.id, label: a.label }))}
                        value={agrupar}
                        onChange={(v) => onAgrupar(v as AgrupamentoDeRelatorio)}
                    />
                    {onExportar && (
                        <Button color="secondary" size="sm" iconLeading={Download01} onClick={onExportar} isLoading={exportando}>
                            Exportar CSV
                        </Button>
                    )}
                </div>
            </FilterBar>
            {rotulo && <p className="text-sm text-tertiary">Período: {rotulo}</p>}
        </div>
    );
}
