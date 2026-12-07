// Tenant e usuário da sessão SEM React.
//
// A fonte de resultados da paleta (`registerCommandSource`) é uma função assíncrona comum, chamada
// de dentro do componente da fundação — não há contexto de React para pedir `useAuth()`. E as duas
// coisas que o módulo precisa já estão no próprio access token (API §0: claims `sub` e `tenant_id`):
// o tenant para a chave do TanStack Query (trocar de oficina não pode mostrar o cache da anterior) e
// o usuário para a chave das buscas recentes.
//
// Nada aqui valida o token: quem valida é o backend. É leitura de dois campos para montar chaves de
// cache locais — token ilegível devolve nulos e a busca segue funcionando.
import { session } from "@/lib/auth/session";

export interface EscopoDaSessao {
    tenantId: string | null;
    userId: string | null;
}

const VAZIO: EscopoDaSessao = { tenantId: null, userId: null };

/** Decodifica o payload (base64url) do JWT. Qualquer problema → null. */
function payloadDoToken(token: string | null): Record<string, unknown> | null {
    if (!token) return null;
    try {
        const parte = token.split(".")[1];
        if (!parte) return null;
        const base64 = parte.replace(/-/g, "+").replace(/_/g, "/");
        const preenchido = base64 + "=".repeat((4 - (base64.length % 4)) % 4);
        const json = decodeURIComponent(
            atob(preenchido)
                .split("")
                .map((c) => `%${c.charCodeAt(0).toString(16).padStart(2, "0")}`)
                .join(""),
        );
        const dados: unknown = JSON.parse(json);
        return dados && typeof dados === "object" ? (dados as Record<string, unknown>) : null;
    } catch {
        return null;
    }
}

const texto = (valor: unknown) => (typeof valor === "string" && valor.length > 0 ? valor : null);

export function escopoDaSessao(token: string | null = session.getToken()): EscopoDaSessao {
    const payload = payloadDoToken(token);
    if (!payload) return VAZIO;
    return { tenantId: texto(payload["tenant_id"]), userId: texto(payload["sub"]) };
}
