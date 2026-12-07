// Aba que depende de módulo vizinho que não está no ar. O `GET /api/configuracoes` já responde
// `disponibilidade: { baias, checklists, manutencao }`, então a tela sabe disso ANTES de chamar a
// rota da aba: mostra a explicação em vez de deixar a aba abrir em branco ou com erro de rede.
import { Tool02 } from "@untitledui/icons";
import { EmptyState } from "@/components/shared/empty-state";
import { CFG_ABA_INDISPONIVEL, cfgAbaLabel } from "@/lib/labels/configuracoes";

export interface AbaIndisponivelProps {
    /** Chave da aba (`checklists`, `manutencao`, `agenda`). */
    aba: string;
}

export function AbaIndisponivel({ aba }: AbaIndisponivelProps) {
    return (
        <EmptyState
            compact
            icon={Tool02}
            illustration={false}
            title={`${cfgAbaLabel(aba)} não está disponível`}
            description={CFG_ABA_INDISPONIVEL[aba] ?? "Esta parte das Configurações depende de um módulo que não está no ar nesta instalação."}
        >
            <p className="text-xs text-tertiary">O resto das Configurações continua funcionando normalmente.</p>
        </EmptyState>
    );
}

export default AbaIndisponivel;
