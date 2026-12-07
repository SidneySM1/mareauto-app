// ── Rótulos em pt-BR ──────────────────────────────────────────────────────
// Barril: `base.ts` tem os rótulos da fundação (status da OS, papéis, módulos) e cada módulo tem o
// seu `labels/<modulo>.ts`. Só o INTEGRADOR acrescenta linhas aqui (PLANO §3).
//
// POR QUE A FUNDAÇÃO FICA EM base.ts, E NÃO AQUI: um módulo que precise de `roleLabel` teria de
// importar deste arquivo, que re-exporta o próprio módulo — o ciclo deixa a função indefinida em
// tempo de avaliação, e o sintoma é "roleLabel is not a function" num teste sem relação aparente.
// Com a fundação num arquivo próprio, o módulo importa `@/lib/labels/base` e não há ciclo.
export * from "./labels/base";

export * from "./labels/auditoria";
export * from "./labels/catalogo";
export * from "./labels/clientes";
export * from "./labels/equipe";
export * from "./labels/integracoes";
export * from "./labels/manutencao";
export * from "./labels/mensagens";
export * from "./labels/os";
export * from "./labels/agenda";
export * from "./labels/pesquisa";
export * from "./labels/veiculos";

// Onda 2b. `orcamento` e `execucao` foram escritos ao mesmo tempo e os dois queriam
// EXECUTION_STATUS_LABELS, EXECUTION_STATUS_COLORS e BLOCK_REASON_LABELS. O orçamento renomeou os
// seus para ITEM_EXECUCAO_*/ITEM_BLOQUEIO_* para este barril poder reexportar os dois arquivos: com
// `export *`, nome repetido em dois módulos não dá erro de compilação, apenas deixa o nome
// INDEFINIDO em quem importa daqui. Conferido na integração: nenhum nome exportado se repete.
export * from "./labels/orcamento";
export * from "./labels/execucao";
export * from "./labels/garantia";
export * from "./labels/financeiro";
export * from "./labels/lembretes";
export * from "./labels/busca";
export * from "./labels/configuracoes";
export * from "./labels/relatorios";
export * from "./labels/estoque";
export * from "./labels/radar";
export * from "./labels/niveis";
export * from "./labels/tecnico";
// Os três usos de IA da OS (IA-01/02/03). Todos os nomes têm prefixo `IA_`/`ia` justamente para não
// colidir com `URGENCY_*` de `labels/orcamento` — nome repetido aqui não dá erro, deixa o nome
// INDEFINIDO em quem importa do barril.
export * from "./labels/ia";
