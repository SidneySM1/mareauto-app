// Metadados por tela: título da aba, descrição e indexação.
//
// POR QUE ISSO EXISTE: até aqui toda tela do sistema mostrava "Maré Auto" na aba. Quem trabalha na
// recepção fica com cinco abas abertas (OS, pátio, agenda, cliente, orçamento) e não consegue
// distinguir nenhuma — numa aba estreita o título é o único rótulo visível. O `print-layout` já
// fazia isso por conta própria; aqui a mesma ideia vira uma coisa só.
//
// NÃO É SEO. O sistema é interno e as páginas públicas (`/p/*`) mostram a OS de um cliente atrás de
// um token: `index.html` declara `noindex` para o app inteiro e o nginx manda `X-Robots-Tag`. A
// declaração na tela é defesa em profundidade, para o caso de a página ser servida por outro proxy
// (um túnel de teste, o proxy de uma rede) — não substitui nenhuma das duas.
//
// A DECISÃO é separada da ESCRITA (`planoDeMetadados` × `aplicarMetadados`) porque a suíte de
// testes deste projeto roda em Node, sem DOM — e eu não vou acrescentar `jsdom` ao build só para
// testar seis linhas de atribuição. Assim o que decide fica coberto por teste e o que escreve fica
// pequeno demais para errar.

/** Sufixo fixo: a aba precisa dizer de qual sistema é quando há dez abas abertas. */
export const SUFIXO_DA_ABA = "Maré Auto";

export interface Metadados {
    /** Título da tela, sem o sufixo ("Nova entrada", "OS #93"). Vazio deixa só o sufixo. */
    titulo?: string | null;
    /** Descrição da tela; omitida, mantém a do `index.html`. */
    descricao?: string | null;
    /**
     * Página pública (aberta pelo cliente com token). Declara `noindex, nofollow` no documento.
     * Não é capricho: uma OS indexada no Google é dado de cliente exposto para sempre, e o token no
     * resultado de busca é o acesso junto.
     */
    publica?: boolean;
}

/** O que escrever no documento — decidido sem tocar no DOM, para ser testável. */
export interface PlanoDeMetadados {
    titulo: string;
    metas: { nome: string; valor: string }[];
}

export function planoDeMetadados({ titulo, descricao, publica }: Metadados): PlanoDeMetadados {
    const metas: { nome: string; valor: string }[] = [];
    if (descricao) metas.push({ nome: "description", valor: descricao });
    if (publica) metas.push({ nome: "robots", valor: "noindex, nofollow" });

    return {
        titulo: titulo ? `${titulo} · ${SUFIXO_DA_ABA}` : SUFIXO_DA_ABA,
        metas,
    };
}

/**
 * Aplica os metadados e devolve a função que desfaz — é o que o `useEffect` precisa para a tela
 * seguinte não herdar o título da anterior.
 */
export function aplicarMetadados(metadados: Metadados): () => void {
    if (typeof document === "undefined") return () => {};

    const plano = planoDeMetadados(metadados);
    const tituloAnterior = document.title;
    document.title = plano.titulo;

    const desfazer: (() => void)[] = [() => void (document.title = tituloAnterior)];
    for (const meta of plano.metas) desfazer.push(definirMeta(meta.nome, meta.valor));

    return () => desfazer.forEach((f) => f());
}

/**
 * Escreve uma `<meta name>` e devolve como voltar ao estado anterior. Cria a tag quando não existe
 * (o `index.html` não declara todas), e nesse caso desfazer é remover a tag.
 */
function definirMeta(nome: string, valor: string): () => void {
    const existente = document.querySelector<HTMLMetaElement>(`meta[name="${nome}"]`);

    if (existente) {
        const anterior = existente.content;
        existente.content = valor;
        return () => void (existente.content = anterior);
    }

    const criada = document.createElement("meta");
    criada.name = nome;
    criada.content = valor;
    document.head.appendChild(criada);
    return () => criada.remove();
}
