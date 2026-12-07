/// <reference types="vitest/config" />
import tailwindcss from "@tailwindcss/vite";
import react from "@vitejs/plugin-react";
import path from "path";
import { defineConfig, loadEnv } from "vite";

// O front chama a API em /api (mesma origem, como em produção atrás do nginx). Em dev quem
// resolve isso é o proxy abaixo, e o destino vem do .env (VITE_API_URL). O padrão é a porta
// http do MareAuto.Host (Properties/launchSettings.json).
export default defineConfig(({ mode }) => {
    const env = loadEnv(mode, process.cwd(), "");
    // Padrão passou a ser a API DO DOCKER (porta 5187) e não mais o `dotnet run` local (5135): o
    // Controle Inteligente de Aplicativos do Windows 11 recusa executar o MareAuto.Host.exe
    // recém-compilado ("Uma política de Controle de Aplicativo bloqueou este arquivo"), então nesta
    // máquina não existe API local para o proxy alcançar. Quem tiver `dotnet run` funcionando põe
    // VITE_API_URL=http://localhost:5135 no .env e volta ao comportamento antigo.
    const apiTarget = env.VITE_API_URL || "http://localhost:5187";

    return {
        plugins: [react(), tailwindcss()],
        resolve: {
            alias: {
                "@": path.resolve(import.meta.dirname, "./src"),
            },
        },
        test: {
            // Fuso fixo em America/Sao_Paulo (ver vitest.global-setup.ts)
            globalSetup: ["./vitest.global-setup.ts"],
        },
        server: {
            port: 3000,
            // Escuta em todas as interfaces: abre pelo IP da máquina na rede (celular do mecânico, outro PC)
            host: true,
            proxy: {
                "/api": { target: apiTarget, changeOrigin: true, secure: false },
            },
        },
    };
});
