// Cliente HTTP. Toda chamada passa por /api (mesma origem; em dev o proxy do Vite repassa ao MareAuto.Host).
// Qualquer resposta fora de 2xx vira ApiError { status, message, code, data }. O access token vai em
// Authorization; num 401 o cliente tenta UMA renovação (POST /api/auth/refresh, promise compartilhada
// entre chamadas simultâneas) e repete a requisição. Se a renovação falhar, dispara o evento
// UNAUTHORIZED_EVENT ("mare-unauthorized"), que o AuthProvider ouve para encerrar a sessão.
import { session } from "@/lib/auth/session";

export const API_BASE = "/api";
export const UNAUTHORIZED_EVENT = "mare-unauthorized";

/** Corpo padrão de erro da API (API.md §0): `{ error, code, fields?, retryAfter? }`. */
export interface ApiErrorBody {
    error?: string;
    message?: string;
    code?: string;
    fields?: Record<string, string>;
    retryAfter?: number;
    [extra: string]: unknown;
}

export class ApiError extends Error {
    readonly status: number;
    /** `code` snake_case da API (ex.: "credenciais_invalidas", "sem_permissao", "modulo_desligado"). */
    readonly code: string | undefined;
    /** Corpo completo da resposta de erro (inclui campos extras como `fields`, `motivos`, `osId`). */
    readonly data: ApiErrorBody | undefined;
    /** Erros por campo (`400 validacao`). */
    readonly fields: Record<string, string> | undefined;

    constructor(status: number, message: string, data?: ApiErrorBody) {
        super(message);
        this.name = "ApiError";
        this.status = status;
        this.data = data;
        this.code = typeof data?.code === "string" ? data.code : undefined;
        this.fields = data?.fields;
    }

    static async fromResponse(res: Response): Promise<ApiError> {
        const data: ApiErrorBody = await res.json().catch(() => ({}));
        const fallback =
            res.status === 401
                ? "Sua sessão expirou. Entre de novo."
                : res.status >= 500
                  ? "O servidor não respondeu. Tente de novo em instantes."
                  : "Erro na requisição.";
        return new ApiError(res.status, data?.error ?? data?.message ?? fallback, data);
    }
}

/** Lista paginada padrão (API.md §0). */
export interface Paged<T> {
    items: T[];
    total: number;
    page: number;
    pageSize: number;
}

export interface PageParams {
    page?: number;
    pageSize?: number;
    /** `campo` ou `-campo`. */
    sort?: string;
    q?: string;
}

export type QueryValue = string | number | boolean | null | undefined | (string | number)[];

export interface ApiOptions {
    method?: string;
    body?: unknown;
    /** Token explícito (ex.: logo após o login, antes de a sessão ser gravada). */
    token?: string;
    signal?: AbortSignal;
    headers?: Record<string, string>;
    /** Query string montada a partir de um objeto; `undefined`/`null`/"" são omitidos, arrays repetem a chave. */
    query?: Record<string, QueryValue>;
    /** Não tenta renovar o token num 401 (usado pelas próprias rotas de auth). */
    noRefresh?: boolean;
}

/** Monta a query string: `{ page: 1, status: ["a","b"], q: undefined }` → `?page=1&status=a&status=b`. */
export function buildQuery(params?: Record<string, QueryValue>): string {
    if (!params) return "";
    const search = new URLSearchParams();
    for (const [key, value] of Object.entries(params)) {
        if (value === undefined || value === null || value === "") continue;
        if (Array.isArray(value)) value.forEach((v) => search.append(key, String(v)));
        else search.append(key, String(value));
    }
    const text = search.toString();
    return text ? `?${text}` : "";
}

function isAuthPath(path: string) {
    return (
        path.startsWith("/auth/login") ||
        path.startsWith("/auth/refresh") ||
        path.startsWith("/auth/recuperar-senha") ||
        path.startsWith("/auth/redefinir-senha") ||
        path.startsWith("/auth/convite")
    );
}

function endSession() {
    session.clear();
    window.dispatchEvent(new CustomEvent(UNAUTHORIZED_EVENT));
}

// ── Renovação única ─────────────────────────────────────────────────────────
// Várias chamadas podem receber 401 ao mesmo tempo (token expirou enquanto a tela carregava):
// todas esperam a MESMA promise e repetem com o token novo. O refresh antigo é revogado pela API.
let refreshing: Promise<string | null> | null = null;

export interface TokenPair {
    accessToken: string;
    refreshToken: string;
    expiresIn?: number;
}

function refreshOnce(): Promise<string | null> {
    refreshing ??= (async () => {
        const refreshToken = session.getRefreshToken();
        if (!refreshToken) return null;
        try {
            const res = await fetch(`${API_BASE}/auth/refresh`, {
                method: "POST",
                headers: { "Content-Type": "application/json" },
                body: JSON.stringify({ refreshToken }),
            });
            if (!res.ok) return null;
            const data = (await res.json()) as TokenPair;
            if (!data?.accessToken) return null;
            session.setTokens(data.accessToken, data.refreshToken ?? refreshToken);
            return data.accessToken;
        } catch {
            return null;
        } finally {
            refreshing = null;
        }
    })();
    return refreshing;
}

function authHeaders(base: Record<string, string>, token: string | null) {
    return token ? { ...base, Authorization: `Bearer ${token}` } : base;
}

/**
 * fetch autenticado com a regra do 401: renova uma vez e repete. Devolve a Response (ok ou não) para quem
 * chama decidir como ler o corpo (JSON, stream, blob).
 */
async function authorizedFetch(
    path: string,
    init: RequestInit,
    headers: Record<string, string>,
    opts: Pick<ApiOptions, "token" | "noRefresh">,
): Promise<Response> {
    const url = `${API_BASE}${path}`;
    const token = opts.token ?? session.getToken();
    let res = await fetch(url, { ...init, headers: authHeaders(headers, token) });

    const canRefresh = res.status === 401 && !!token && !opts.token && !opts.noRefresh && !isAuthPath(path);
    if (canRefresh) {
        const fresh = await refreshOnce();
        if (fresh) res = await fetch(url, { ...init, headers: authHeaders(headers, fresh) });
    }
    // Continua 401 com sessão: token inválido/revogado e sem renovação possível → derruba a sessão
    if (res.status === 401 && token && !opts.token && !isAuthPath(path)) endSession();
    return res;
}

export async function request<T>(path: string, opts: ApiOptions = {}): Promise<T> {
    const isForm = opts.body instanceof FormData;
    const headers: Record<string, string> = {
        ...(!isForm && opts.body !== undefined ? { "Content-Type": "application/json" } : {}),
        ...opts.headers,
    };

    const res = await authorizedFetch(
        `${path}${buildQuery(opts.query)}`,
        {
            method: opts.method ?? "GET",
            body: isForm ? (opts.body as FormData) : opts.body !== undefined ? JSON.stringify(opts.body) : undefined,
            signal: opts.signal,
        },
        headers,
        opts,
    );

    if (!res.ok) throw await ApiError.fromResponse(res);
    if (res.status === 204) return undefined as T;

    const text = await res.text();
    return (text ? JSON.parse(text) : undefined) as T;
}

/**
 * POST com resposta em SSE (text/event-stream): chama `onEvent` a cada evento, com o nome e o `data` já convertido de
 * JSON, até o servidor fechar. Mesmo token e mesma regra de 401 do `request`; erro antes do stream vira ApiError.
 * fetch e não EventSource: o EventSource não manda o header Authorization nem faz POST.
 */
export async function streamRequest(path: string, body: unknown, onEvent: (event: string, data: unknown) => void, signal?: AbortSignal) {
    const res = await authorizedFetch(
        path,
        { method: "POST", body: JSON.stringify(body), signal },
        { "Content-Type": "application/json", Accept: "text/event-stream" },
        {},
    );
    if (!res.ok || !res.body) throw await ApiError.fromResponse(res);

    const reader = res.body.pipeThrough(new TextDecoderStream()).getReader();
    let buffer = "";
    for (;;) {
        const { value, done } = await reader.read();
        if (done) break;
        buffer += value;
        // Cada evento termina numa linha em branco: "event: nome\ndata: {...}\n\n"
        for (let end = buffer.indexOf("\n\n"); end >= 0; end = buffer.indexOf("\n\n")) {
            const block = buffer.slice(0, end);
            buffer = buffer.slice(end + 2);
            let event = "message";
            const data: string[] = [];
            for (const line of block.split("\n")) {
                if (line.startsWith("event:")) event = line.slice(6).trim();
                else if (line.startsWith("data:")) data.push(line.slice(5).trimStart());
            }
            if (data.length) onEvent(event, JSON.parse(data.join("\n")));
        }
    }
}

/** Baixa um arquivo (CSV, HTML de impressão etc.) com o token da sessão. O nome vem do Content-Disposition. */
export async function requestBlob(path: string, query?: Record<string, QueryValue>): Promise<{ blob: Blob; filename: string | null }> {
    const res = await authorizedFetch(`${path}${buildQuery(query)}`, { method: "GET" }, {}, {});
    if (!res.ok) throw await ApiError.fromResponse(res);
    const match = /filename\*?=(?:UTF-8'')?"?([^";]+)"?/i.exec(res.headers.get("Content-Disposition") ?? "");
    return { blob: await res.blob(), filename: match ? decodeURIComponent(match[1]) : null };
}

/** Mensagem amigável para qualquer erro (ApiError ou não) — usada em toasts e ErrorState. */
export function errorMessage(error: unknown, fallback = "Algo deu errado. Tente de novo."): string {
    if (error instanceof ApiError) return error.message || fallback;
    if (error instanceof Error && error.name === "AbortError") return fallback;
    if (error instanceof TypeError) return "Sem conexão com o servidor. Verifique sua internet e tente de novo.";
    if (error instanceof Error && error.message) return error.message;
    return fallback;
}
