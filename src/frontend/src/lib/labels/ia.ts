// Rótulos pt-BR dos três usos de IA da OS (IA.md §4, §5 e §6).
// O integrador re-exporta em `src/lib/labels.ts` (que é só barril).
//
// POR QUE OS NOMES SÃO TODOS PREFIXADOS COM `IA_`: o barril usa `export *`, e nome repetido em dois
// módulos não dá erro de compilação — deixa o nome INDEFINIDO em quem importa daqui. `URGENCY_*` já
// existe em `labels/orcamento`, `SISTEMA_*` poderia existir em qualquer módulo novo; com o prefixo,
// a colisão não acontece.
import type { ObjetivoDeMensagem, ProbabilidadeDeHipotese, SistemaDoVeiculo, UrgenciaDoDiagnostico } from "@/lib/api/ia";

/** Sistema do carro, como o mecânico chama (lista fechada de IA.md §4). */
export const IA_SISTEMA_LABELS: Record<SistemaDoVeiculo, string> = {
    motor: "Motor",
    freios: "Freios",
    suspensao: "Suspensão",
    eletrica: "Elétrica",
    arrefecimento: "Arrefecimento",
    transmissao: "Transmissão",
    direcao: "Direção",
    ar_condicionado: "Ar-condicionado",
    escapamento: "Escapamento",
    alimentacao: "Alimentação",
    outro: "Outro",
};

/** Sistema desconhecido (modelo novo, contrato mudado) não quebra a tela. */
export const iaSistemaLabel = (sistema: string) => IA_SISTEMA_LABELS[sistema as SistemaDoVeiculo] ?? "Outro";

export const IA_PROBABILIDADE_LABELS: Record<ProbabilidadeDeHipotese, string> = {
    alta: "Alta",
    media: "Média",
    baixa: "Baixa",
};

/** Cor do selo da hipótese: alta chama atenção, baixa é cinza. */
export const IA_PROBABILIDADE_COLORS: Record<ProbabilidadeDeHipotese, "error" | "warning" | "gray"> = {
    alta: "error",
    media: "warning",
    baixa: "gray",
};

export const IA_URGENCIA_LABELS: Record<UrgenciaDoDiagnostico, string> = {
    baixa: "Pode esperar",
    media: "Atenção",
    alta: "Urgente",
    nao_dirigir: "Não dirigir",
};

export const IA_URGENCIA_COLORS: Record<UrgenciaDoDiagnostico, "error" | "warning" | "gray"> = {
    baixa: "gray",
    media: "warning",
    alta: "error",
    nao_dirigir: "error",
};

export const iaUrgenciaLabel = (urgencia: string) => IA_URGENCIA_LABELS[urgencia as UrgenciaDoDiagnostico] ?? IA_URGENCIA_LABELS.media;

export const iaUrgenciaColor = (urgencia: string) => IA_URGENCIA_COLORS[urgencia as UrgenciaDoDiagnostico] ?? IA_URGENCIA_COLORS.media;

/** Objetivos da mensagem ao cliente (IA.md §6), na ordem em que aparecem como chips. */
export const IA_OBJETIVO_LABELS: Record<ObjetivoDeMensagem, string> = {
    confirmar_agendamento: "Confirmar horário",
    avisar_atraso: "Avisar atraso",
    explicar_orcamento: "Explicar orçamento",
    pedir_autorizacao_item: "Pedir autorização",
    cobrar_com_delicadeza: "Falar de pagamento",
    agradecer: "Agradecer",
    livre: "Outro (eu digo)",
};

/** Ordem dos chips: o que a recepção mais usa primeiro. */
export const IA_OBJETIVOS: ObjetivoDeMensagem[] = [
    "confirmar_agendamento",
    "avisar_atraso",
    "explicar_orcamento",
    "pedir_autorizacao_item",
    "cobrar_com_delicadeza",
    "agradecer",
    "livre",
];

/**
 * O aviso que acompanha TODA sugestão de IA na tela. Fica num lugar só porque é a frase que impede o
 * mal-entendido que importa: o texto da IA é apoio, não laudo, e nada dele vira item de orçamento,
 * diagnóstico salvo ou mensagem enviada sem alguém decidir.
 */
export const IA_AVISO_DE_APOIO = "Sugestão da IA para apoiar o seu diagnóstico. Não é laudo: confira no carro e nada daqui vira item de orçamento sozinho.";

/** O que a tela mostra quando o texto veio do caminho sem IA. */
export const IA_ROTULO_FALLBACK = "Sem IA (por regras)";

/** O que a tela mostra quando o texto veio da IA. */
export const IA_ROTULO_IA = "Escrito pela IA";
