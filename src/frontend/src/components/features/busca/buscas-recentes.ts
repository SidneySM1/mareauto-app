// Últimas 5 buscas por usuário (TELAS §2; BUS-01), em localStorage.
//
// MESMA CHAVE da fundação (`command-palette.tsx` usa `mare_recent_searches:<userId>`) de propósito:
// a paleta já grava o termo quando a busca responde e já desenha a lista com as recentes. Se este
// módulo usasse outra chave, existiriam DUAS listas divergentes — a que a paleta mostra e a que o
// módulo grava. Aqui a gravação é a do RESULTADO ESCOLHIDO (a busca que terminou em clique, que é a
// que vale a pena repetir) e o formato é o mesmo: array de string, no máximo 5, mais recente antes.
//
// TUDO EM try/catch: em janela anônima, com dados de site bloqueados ou com a cota cheia, qualquer
// acesso ao localStorage LANÇA. A busca tem de continuar funcionando sem histórico nenhum.
import { BUSCA_MAX_RECENTES } from "@/lib/labels/busca";

const PREFIXO = "mare_recent_searches";

export const chaveDeBuscasRecentes = (userId: string | null | undefined) => `${PREFIXO}:${userId ?? "anon"}`;

/** Lista guardada, mais recente primeiro. Storage indisponível ou conteúdo estranho → lista vazia. */
export function lerBuscasRecentes(userId: string | null | undefined): string[] {
    try {
        const cru = localStorage.getItem(chaveDeBuscasRecentes(userId));
        if (!cru) return [];
        const lista: unknown = JSON.parse(cru);
        if (!Array.isArray(lista)) return [];
        return lista.filter((item): item is string => typeof item === "string" && item.trim().length > 0).slice(0, BUSCA_MAX_RECENTES);
    } catch {
        // Sem armazenamento (ou JSON corrompido), sem histórico — e nada quebra.
        return [];
    }
}

/**
 * Põe o termo no topo, sem repetir (comparação sem caixa) e cortando em 5. Devolve a lista nova,
 * mesmo quando a gravação falha — assim a tela continua coerente numa janela anônima.
 */
export function guardarBuscaRecente(userId: string | null | undefined, termo: string): string[] {
    const q = termo.trim();
    if (q.length < 2) return lerBuscasRecentes(userId);

    const lista = [q, ...lerBuscasRecentes(userId).filter((item) => item.toLowerCase() !== q.toLowerCase())].slice(0, BUSCA_MAX_RECENTES);

    try {
        localStorage.setItem(chaveDeBuscasRecentes(userId), JSON.stringify(lista));
    } catch {
        // Cota cheia ou storage bloqueado: segue sem gravar.
    }
    return lista;
}

export function limparBuscasRecentes(userId: string | null | undefined): void {
    try {
        localStorage.removeItem(chaveDeBuscasRecentes(userId));
    } catch {
        // Nada a limpar se nem dá para ler.
    }
}
