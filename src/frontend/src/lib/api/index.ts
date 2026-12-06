// ── API pública ───────────────────────────────────────────────────────────
// Compõe o objeto `api` a partir dos módulos: `import { api } from "@/lib/api"` → `api.auth.login(...)`.
// Cada módulo cria `lib/api/<modulo>.ts` com `export const <modulo>Api = {...}`; só o INTEGRADOR
// registra aqui (PLANO §3). Convenção: chave em pt-BR igual à pasta de páginas (clientes, veiculos, os…).
import { authApi } from "./auth";

export { ApiError, API_BASE, UNAUTHORIZED_EVENT, buildQuery, errorMessage, request, requestBlob, streamRequest } from "./client";
export type { ApiErrorBody, ApiOptions, PageParams, Paged, QueryValue, TokenPair } from "./client";
export * from "./types";

// MÓDULOS: o integrador acrescenta os imports e as chaves abaixo (ex.: `clientes: clientesApi`).
export const api = {
    auth: authApi,
};

export type Api = typeof api;
