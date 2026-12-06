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
