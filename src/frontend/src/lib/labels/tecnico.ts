// Rótulos pt-BR do módulo tecnico (biblioteca técnica, API.md §26).
// O integrador re-exporta em `src/lib/labels.ts` (que é só barril).
//
// A API já devolve `tipoRotulo`, `categoriaRotulo` e `alcance` prontos, e a tela USA esses campos —
// nada aqui os substitui. Os mapas existem para o que a tela monta sem ter uma linha da API em mãos:
// o seletor de tipo do formulário (que escolhe um tipo antes de o link existir), os chips de filtro,
// as cores dos selos e os textos de estado vazio.
//
// Nada aqui se chama VEHICLE_CATEGORY_LABELS: esse mapa é de `labels/veiculos` e serve. Importar o
// de lá seria dependência cruzada entre módulos; a tela usa `categoriaRotulo`, que vem pronto, e o
// formulário usa `categoriaItems` do módulo veículos, que é a mesma fonte do cadastro.
import type { TechnicalLinkKind } from "@/lib/api/tecnico";

/** Rótulo de cada tipo, espelhando `TiposDeLink.Rotulo` no backend. */
export const TECHNICAL_LINK_KIND_LABELS: Record<TechnicalLinkKind, string> = {
    manual: "Manual de serviço",
    diagrama: "Diagrama elétrico",
    vista_explodida: "Vista explodida",
    torque: "Tabela de torque",
    boletim: "Boletim técnico",
    procedimento_proprio: "Procedimento da oficina",
    video: "Vídeo",
    outro: "Outro",
};

/** Rótulo curto para o chip de filtro: a barra não cabe "Procedimento da oficina" oito vezes. */
export const TECHNICAL_LINK_KIND_CHIPS: Record<TechnicalLinkKind, string> = {
    manual: "Manual",
    diagrama: "Diagrama",
    vista_explodida: "Explodida",
    torque: "Torque",
    boletim: "Boletim",
    procedimento_proprio: "Da casa",
    video: "Vídeo",
    outro: "Outro",
};

/** Ordem do seletor e dos chips — a mesma de API.md §26. */
export const TECHNICAL_LINK_KIND_ORDER: TechnicalLinkKind[] = [
    "manual",
    "diagrama",
    "vista_explodida",
    "torque",
    "boletim",
    "procedimento_proprio",
    "video",
    "outro",
];

/** Items do `Select` do formulário (`{ id, label }`, CONTEXTO §5.2). */
export const tipoDeLinkItems = TECHNICAL_LINK_KIND_ORDER.map((id) => ({
    id,
    label: TECHNICAL_LINK_KIND_LABELS[id],
}));

/**
 * Cor do selo por tipo. Só três tons de propósito: o que a oficina PRODUZ (procedimento próprio) em
 * brand, porque é o acervo da casa e é o que ela deve querer aumentar; o resto em cinza. Pintar oito
 * tipos de oito cores faria a lista parecer um alerta permanente.
 */
export const TECHNICAL_LINK_KIND_COLORS: Record<TechnicalLinkKind, "gray" | "brand" | "blue"> = {
    manual: "gray",
    diagrama: "blue",
    vista_explodida: "blue",
    torque: "gray",
    boletim: "gray",
    procedimento_proprio: "brand",
    video: "gray",
    outro: "gray",
};

/** Abas da tela de gestão. "Arquivados" lê `incluirInativos` — o DELETE inativa, não apaga. */
export const ABAS_DO_ACERVO = [
    { id: "todos", label: "Todos" },
    { id: "da_casa", label: "Da oficina" },
    { id: "arquivados", label: "Arquivados" },
] as const;

export type AbaDoAcervo = (typeof ABAS_DO_ACERVO)[number]["id"];

/**
 * O que o módulo é, em uma frase, para a tela e a gaveta dizerem a MESMA coisa. Não é texto
 * decorativo: é o aviso de que o sistema não guarda o arquivo, e é o que evita o dono subir um PDF
 * de manual licenciado achando que o lugar é aqui (APIS-EXTERNAS-VERIFICADAS §8).
 */
export const AVISO_SO_LINK = "A oficina guarda o endereço, não o arquivo: manual, diagrama e vista explodida são conteúdo licenciado.";

export const VAZIO_DO_ACERVO = {
    titulo: "Nenhum link salvo ainda",
    descricao: "Use as buscas prontas na OS ou na ficha do veículo e, quando achar o que serve, salve o link aqui. Na próxima vez ele já está na gaveta.",
};

export const VAZIO_ARQUIVADOS = {
    titulo: "Nada arquivado",
    descricao: "Link removido não é apagado: ele sai das listas e continua aqui, porque pode estar citado numa OS antiga.",
};

/** Texto do contador de usos, que é o que ordena o acervo. */
export function usosDoLink(usos: number): string {
    if (usos <= 0) return "Nunca usado";
    return usos === 1 ? "Usado 1 vez" : `Usado ${usos.toLocaleString("pt-BR")} vezes`;
}

/**
 * "em 07/12/2026" a partir de um instante ISO-8601 UTC. Sem hora de propósito: na lista do acervo a
 * hora não decide nada e só rouba largura no celular.
 */
export function usadoEm(iso: string | null): string | null {
    if (!iso) return null;
    const data = new Date(iso);
    if (Number.isNaN(data.getTime())) return null;
    return data.toLocaleDateString("pt-BR");
}

/**
 * O domínio do link, que é a única pista honesta de PARA ONDE o toque leva. Sem isso a lista mostra
 * oito títulos escritos pela própria oficina e nenhum sinal de que um deles vai para o YouTube e
 * outro para um fórum — e quem está na baia merece saber antes de tocar.
 */
export function dominioDoLink(url: string): string {
    try {
        return new URL(url).hostname.replace(/^www\./, "");
    } catch {
        // URL inválida não deveria existir (o servidor confere), mas a lista não pode quebrar por isso.
        return url.slice(0, 40);
    }
}

/**
 * Rótulo do sistema para chip/selo: o servidor grava em minúsculas (para a comparação não depender
 * de quem digitou) e a tela mostra com a primeira letra maiúscula.
 */
export function sistemaRotulo(sistema: string | null | undefined): string | null {
    if (!sistema) return null;
    const texto = sistema.trim();
    if (!texto) return null;
    return texto.charAt(0).toUpperCase() + texto.slice(1);
}
