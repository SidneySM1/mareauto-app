// ── API pública ───────────────────────────────────────────────────────────
// Compõe o objeto `api` a partir dos módulos: `import { api } from "@/lib/api"` → `api.auth.login(...)`.
// Cada módulo cria `lib/api/<modulo>.ts` com `export const <modulo>Api = {...}`; só o INTEGRADOR
// registra aqui (PLANO §3). Convenção: chave em pt-BR igual à pasta de páginas (clientes, veiculos, os…).
import { agendaApi } from "./agenda";
import { auditoriaApi } from "./auditoria";
import { authApi } from "./auth";
import { buscaApi } from "./busca";
import { catalogoApi } from "./catalogo";
import { clientesApi } from "./clientes";
import { configuracoesApi } from "./configuracoes";
import { equipeApi } from "./equipe";
import { estoqueApi } from "./estoque";
import { execucaoApi } from "./execucao";
import { financeiroApi } from "./financeiro";
import { garantiaApi } from "./garantia";
import { iaApi } from "./ia";
import { integracoesApi } from "./integracoes";
import { lembretesApi } from "./lembretes";
import { manutencaoApi } from "./manutencao";
import { mensagensApi } from "./mensagens";
import { orcamentoApi } from "./orcamento";
import { osApi } from "./os";
import { pesquisasApi } from "./pesquisas";
import { niveisApi } from "./niveis";
import { radarApi } from "./radar";
import { tecnicoApi } from "./tecnico";
import { relatoriosApi } from "./relatorios";
import { veiculosApi } from "./veiculos";

export { ApiError, API_BASE, UNAUTHORIZED_EVENT, buildQuery, errorMessage, request, requestBlob, streamRequest } from "./client";
export type { ApiErrorBody, ApiOptions, PageParams, Paged, QueryValue, TokenPair } from "./client";
export * from "./types";

// MÓDULOS: o integrador acrescenta os imports e as chaves abaixo (ex.: `clientes: clientesApi`).
export const api = {
    auth: authApi,
    auditoria: auditoriaApi,
    catalogo: catalogoApi,
    clientes: clientesApi,
    equipe: equipeApi,
    integracoes: integracoesApi,
    manutencao: manutencaoApi,
    mensagens: mensagensApi,
    veiculos: veiculosApi,
    os: osApi,
    agenda: agendaApi,
    pesquisas: pesquisasApi,
    orcamento: orcamentoApi,
    execucao: execucaoApi,
    garantia: garantiaApi,
    financeiro: financeiroApi,
    lembretes: lembretesApi,
    busca: buscaApi,
    configuracoes: configuracoesApi,
    relatorios: relatoriosApi,
    estoque: estoqueApi,
    radar: radarApi,
    niveis: niveisApi,
    tecnico: tecnicoApi,
    ia: iaApi,
};

export type Api = typeof api;
