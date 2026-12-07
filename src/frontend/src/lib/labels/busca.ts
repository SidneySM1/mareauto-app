// Rótulos em pt-BR da busca global (TELAS §2), espelho de `API/Common/Rotulos.Busca.cs`.
// Nomes com prefixo BUSCA_/sufixo DeBusca porque `lib/labels.ts` é um barril com `export *`: nome
// repetido em dois módulos não dá erro de compilação, só deixa o nome INDEFINIDO em quem importa.
import type { BuscaAcao, BuscaGrupo, BuscaTipoDetectado } from "@/lib/api/busca";

/** Mínimo de caracteres antes de chamar a API (API §22, TELAS §2). */
export const BUSCA_MIN_CARACTERES = 2;

/** Quantas buscas recentes ficam guardadas por usuário (TELAS §2). */
export const BUSCA_MAX_RECENTES = 5;

/** Dica mostrada enquanto não há o que buscar. */
export const BUSCA_DICA = "Digite placa, telefone, nome ou nº da OS";

export const BUSCA_TIPO_LABELS: Record<BuscaTipoDetectado, string> = {
    placa: "Parece uma placa",
    telefone: "Parece um telefone",
    numero: "Parece um número de OS",
    texto: "Busca por texto",
};

export const BUSCA_GRUPO_LABELS: Record<BuscaGrupo, string> = {
    acoes: "Ações",
    os: "Ordens de serviço",
    veiculos: "Veículos",
    clientes: "Clientes",
};

/**
 * Qual grupo vem primeiro, conforme o `tipoDetectado` (TELAS §2; BUS-01). Quem digita placa quer o
 * carro, quem digita telefone quer a pessoa, quem digita número quer a OS. `acoes` nunca entra aqui:
 * o atalho vai sempre no topo, acima de todos os grupos.
 */
export const BUSCA_ORDEM_DOS_GRUPOS: Record<BuscaTipoDetectado, Exclude<BuscaGrupo, "acoes">[]> = {
    placa: ["veiculos", "os", "clientes"],
    telefone: ["clientes", "os", "veiculos"],
    numero: ["os", "veiculos", "clientes"],
    texto: ["os", "veiculos", "clientes"],
};

export const buscaTipoLabel = (tipo: BuscaTipoDetectado) => BUSCA_TIPO_LABELS[tipo] ?? BUSCA_TIPO_LABELS.texto;

export const buscaGrupoLabel = (grupo: BuscaGrupo) => BUSCA_GRUPO_LABELS[grupo] ?? grupo;

export const ordemDosGruposDeBusca = (tipo: BuscaTipoDetectado) => BUSCA_ORDEM_DOS_GRUPOS[tipo] ?? BUSCA_ORDEM_DOS_GRUPOS.texto;

/** O rótulo vem pronto do backend; o fallback existe para ação nova que a tela ainda não conhece. */
export function acaoDeBuscaLabel(acao: BuscaAcao): string {
    if (acao.rotulo) return acao.rotulo;
    if (acao.tipo === "nova_entrada") return acao.placaFormatada ? `Nova entrada com a placa ${acao.placaFormatada}` : "Nova entrada";
    return acao.tipo;
}

/** Explica o atalho em uma linha, abaixo do rótulo. */
export const BUSCA_ACAO_DESCRICOES: Record<string, string> = {
    nova_entrada: "Esta placa ainda não está cadastrada. Abre o wizard com ela preenchida.",
};

/** Data curta `01/06/2026`; vazio vira "—" (mesma convenção dos outros módulos). */
export function dataDeBusca(iso: string | null | undefined): string {
    if (!iso) return "—";
    const d = new Date(iso);
    if (Number.isNaN(d.getTime())) return "—";
    return d.toLocaleDateString("pt-BR", { day: "2-digit", month: "2-digit", year: "numeric" });
}

/** "Última visita em 01/06/2026" ou "Nunca passou pela oficina". */
export function ultimaVisitaDeBusca(iso: string | null | undefined): string {
    return iso ? `Última visita em ${dataDeBusca(iso)}` : "Nunca passou pela oficina";
}

/** "Sem veículo" · "1 veículo" · "3 veículos". */
export function veiculosDeBuscaLabel(total: number): string {
    if (total <= 0) return "Sem veículo";
    return total === 1 ? "1 veículo" : `${total} veículos`;
}

/** Linha de apoio do veículo: "Civic 2008 · Sidney Mota". Sem ano e sem dono, só o que existir. */
export function veiculoDeBuscaDescricao(familia: string, anoModelo: number | null, cliente: string | null): string {
    const carro = [familia, anoModelo?.toString()].filter(Boolean).join(" ");
    return [carro, cliente].filter(Boolean).join(" · ");
}

/** Linha de apoio da OS: "Em execução · Sidney Mota". */
export function osDeBuscaDescricao(statusRotulo: string, cliente: string | null): string {
    return [statusRotulo, cliente].filter(Boolean).join(" · ");
}
