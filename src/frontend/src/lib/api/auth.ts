// Autenticação e sessão (API.md §1): e-mail + senha, refresh, logout, /me, recuperação de senha e convite.
// Também expõe a leitura de GET /api/configuracoes para o `useSettings` (fundação) e a troca de senha do
// próprio usuário (PUT /api/equipe/perfil/senha, API §2) usada pela tela de Perfil. As escritas de
// configurações e de equipe são dos módulos `configuracoes` e `equipe` (lib/api/configuracoes.ts, equipe.ts).
import { request } from "./client";
import type { ArquivoUpload, ConfiguracoesResponse, ConviteInfo, LoginResponse, MeResponse } from "./types";

export const authApi = {
    /** 401 `credenciais_invalidas` · 403 `usuario_inativo` · 429 `muitas_requisicoes`. */
    login: (email: string, senha: string) => request<LoginResponse>("/auth/login", { method: "POST", body: { email, senha }, noRefresh: true }),

    /** Troca o refresh por um novo par (o antigo é revogado). O client.ts faz isso sozinho no 401. */
    refresh: (refreshToken: string) => request<LoginResponse>("/auth/refresh", { method: "POST", body: { refreshToken }, noRefresh: true }),

    /** Revoga o refresh informado. */
    logout: (refreshToken: string | null) => request<void>("/auth/logout", { method: "POST", body: { refreshToken }, noRefresh: true }),

    /** Usuário, papel, tenant, flags de módulo e permissões efetivas. */
    me: () => request<MeResponse>("/auth/me"),

    /** Sempre 204 (não revela se o e-mail existe). */
    recuperarSenha: (email: string) => request<void>("/auth/recuperar-senha", { method: "POST", body: { email }, noRefresh: true }),

    redefinirSenha: (token: string, novaSenha: string) =>
        request<void>("/auth/redefinir-senha", { method: "POST", body: { token, novaSenha }, noRefresh: true }),

    /** 404 `convite_invalido` · 410 `convite_expirado`. */
    convite: (token: string) => request<ConviteInfo>(`/auth/convite/${encodeURIComponent(token)}`, { noRefresh: true }),

    /** Ativa o usuário e devolve tokens (já entra logado). */
    aceitarConvite: (token: string, dados: { nome: string; senha: string }) =>
        request<LoginResponse>(`/auth/convite/${encodeURIComponent(token)}/aceitar`, { method: "POST", body: dados, noRefresh: true }),

    /** Próprio usuário (API §2). */
    trocarSenha: (dados: { senhaAtual: string; novaSenha: string }) => request<void>("/equipe/perfil/senha", { method: "PUT", body: dados }),

    /** Leitura liberada a todos; alimenta o useSettings. */
    configuracoes: () => request<ConfiguracoesResponse>("/configuracoes"),

    /** Upload genérico (API §23): logo, avatar, fotos do wizard antes de a OS existir. */
    upload: (arquivo: File | Blob, nome?: string) => {
        const form = new FormData();
        form.append("arquivo", arquivo, nome ?? (arquivo instanceof File ? arquivo.name : "arquivo"));
        return request<ArquivoUpload>("/arquivos", { method: "POST", body: form });
    },
};
