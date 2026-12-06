// Cache das respostas da API (TanStack Query). Voltar a uma tela mostra o que já veio na hora e atualiza
// em segundo plano. Os links assinados das imagens duram 1h; o cache fica bem abaixo disso.
import { QueryClient } from "@tanstack/react-query";

export const queryClient = new QueryClient({
    defaultOptions: {
        queries: {
            staleTime: 30_000,
            gcTime: 30 * 60_000,
            retry: 1,
            refetchOnWindowFocus: false,
        },
    },
});

/** placeholderData: ao trocar página/filtro, mantém a lista anterior até a nova chegar. Só dentro do mesmo
 *  escopo (2º item da chave, a empresa): ao trocar de empresa não mostra dados da outra. */
export const keepWithin =
    (scope: unknown) =>
    <T>(previous: T | undefined, previousQuery?: { queryKey: readonly unknown[] }) =>
        previousQuery?.queryKey[1] === scope ? previous : undefined;
