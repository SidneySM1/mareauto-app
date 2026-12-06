// Tokens da sessão guardados no navegador: access token (JWT, 8 h) e refresh token opaco (30 dias).
// Quem lê é o lib/api/client.ts (Authorization e renovação no 401); quem limpa é o AuthProvider.
const TOKEN_KEY = "mare_token";
const REFRESH_KEY = "mare_refresh";

function read(key: string) {
    try {
        return localStorage.getItem(key);
    } catch {
        return null;
    }
}

function write(key: string, value: string | null) {
    try {
        if (value) localStorage.setItem(key, value);
        else localStorage.removeItem(key);
    } catch {
        // Armazenamento bloqueado (modo privado etc.): a sessão não sobrevive ao recarregar
    }
}

export const session = {
    getToken: () => read(TOKEN_KEY),
    getRefreshToken: () => read(REFRESH_KEY),
    setTokens: (accessToken: string, refreshToken?: string | null) => {
        write(TOKEN_KEY, accessToken);
        if (refreshToken !== undefined) write(REFRESH_KEY, refreshToken);
    },
    clear: () => {
        write(TOKEN_KEY, null);
        write(REFRESH_KEY, null);
    },
    hasSession: () => !!read(TOKEN_KEY),
};
