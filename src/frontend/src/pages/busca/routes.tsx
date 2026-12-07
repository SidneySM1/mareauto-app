// Integração do módulo `busca` (PLANO §3.22). A busca global NÃO tem tela própria: ela vive dentro
// da paleta de comandos da fundação (TELAS §2), aberta por Ctrl/⌘ K, pela lupa do header ou pelo
// campo da sidebar. Por isso as duas listas abaixo são vazias — e existem mesmo assim, para o
// integrador tratar este módulo exatamente como os outros.
//
// O QUE O IMPORT DESTE ARQUIVO FAZ: registra a fonte de resultados na paleta
// (`registerCommandSource`), do mesmo jeito que `pages/financeiro/routes.tsx` registra a aba e o
// passo da entrega no import. É só isto que o integrador precisa fazer em `main.tsx`:
//
//     import { buscaRoutes } from "@/pages/busca/routes";
//     const MODULE_ROUTES: RouteObject[] = [ …, ...buscaRoutes ];
//
// Sem o import, a paleta continua abrindo (é da fundação) mas responde "A busca global ainda não
// está disponível nesta versão". NENHUM arquivo da fundação precisa mudar.
import type { RouteObject } from "react-router";
import { registrarBuscaNaPaleta } from "@/components/features/busca/command-palette-results";
import type { NavItem } from "@/components/features/navigation/nav-items";

// Efeito de import, não de render: a paleta é um componente da fundação e não conhece este módulo.
// Registrar a mesma `key` de novo SUBSTITUI (não duplica), então HMR e import duplo são seguros.
registrarBuscaNaPaleta();

/** Vazio de propósito: a busca não tem rota. Exportado para a integração ser uniforme. */
export const buscaRoutes: RouteObject[] = [];

/** Vazio de propósito: a busca já está no header, na sidebar e no Ctrl K — não é item de menu. */
export const buscaNavItems: NavItem[] = [];
