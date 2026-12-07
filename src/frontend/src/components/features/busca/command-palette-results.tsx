// Resultados da busca global dentro da paleta de comandos (TELAS §2; BUS-01; API §22).
//
// COMO SE PLUGA NA FUNDAÇÃO (sem editar `components/shared/command-palette.tsx`): a paleta expõe
// `registerCommandSource({ key, search, hint })` e renderiza o ReactNode que `search` devolver, já
// cuidando do debounce de 200 ms, do mínimo de 2 chars, do ↑/↓/Enter/Esc, do skeleton e das buscas
// recentes. Este módulo só registra a fonte — quem dispara o registro é o import de
// `pages/busca/routes.tsx` (ver o comentário lá).
//
// Ordem na tela: ações primeiro (o atalho "Nova entrada com a placa X"), depois os três grupos na
// ordem que o `tipoDetectado` manda (`BUSCA_ORDEM_DOS_GRUPOS`). Grupo vazio não aparece.
import { type ReactNode, useEffect } from "react";
import { Car01, ClipboardCheck, Plus, User01 } from "@untitledui/icons";
import { guardarBuscaRecente } from "@/components/features/busca/buscas-recentes";
import { escopoDaSessao } from "@/components/features/busca/escopo-da-sessao";
import { SelosDoCliente } from "@/components/features/niveis/selo-de-nivel";
import { CommandGroup, CommandItem, type CommandSource, registerCommandSource } from "@/components/shared/command-palette";
import { PlateBadge } from "@/components/shared/plate-badge";
import { StatusBadge } from "@/components/shared/status-badge";
import { type BuscaAcao, type BuscaCliente, type BuscaResultado, type BuscaVeiculo, buscaApi, buscaKeys } from "@/lib/api/busca";
import { osNumero } from "@/lib/labels/base";
import {
    BUSCA_ACAO_DESCRICOES,
    BUSCA_DICA,
    acaoDeBuscaLabel,
    buscaGrupoLabel,
    buscaTipoLabel,
    ordemDosGruposDeBusca,
    osDeBuscaDescricao,
    ultimaVisitaDeBusca,
    veiculoDeBuscaDescricao,
    veiculosDeBuscaLabel,
} from "@/lib/labels/busca";
import { queryClient } from "@/lib/query";

export interface CommandPaletteResultsProps {
    resultado: BuscaResultado;
    /** Chamado quando a pessoa escolhe um resultado — é o gancho das buscas recentes. */
    onEscolher?: () => void;
}

/**
 * Os grupos de resultado. Devolve `null` quando não há nada: aí a paleta da fundação mostra o
 * "Nada encontrado para …" dela, que é o texto certo e já existe.
 */
export function CommandPaletteResults({ resultado, onEscolher }: CommandPaletteResultsProps): ReactNode {
    const { acoes, os, veiculos, clientes } = resultado;
    const total = acoes.length + os.length + veiculos.length + clientes.length;
    if (total === 0) return null;

    const grupos: Record<"os" | "veiculos" | "clientes", ReactNode> = {
        os: os.length > 0 && (
            <CommandGroup key="os" title={buscaGrupoLabel("os")}>
                {os.map((item) => (
                    <CommandItem
                        key={item.id}
                        icon={ClipboardCheck}
                        title={`${osNumero(item.numero)} · ${item.veiculo?.familia ?? "Veículo"}`}
                        description={osDeBuscaDescricao(item.statusRotulo, item.cliente?.nome ?? null)}
                        trailing={
                            <span className="flex shrink-0 items-center gap-2">
                                <PlateBadge plate={item.veiculo?.placa} format={item.veiculo?.formatoPlaca} size="sm" />
                                <StatusBadge status={item.status} size="sm" />
                            </span>
                        }
                        href={`/os/${item.id}`}
                        onSelect={onEscolher}
                    />
                ))}
            </CommandGroup>
        ),
        veiculos: veiculos.length > 0 && (
            <CommandGroup key="veiculos" title={buscaGrupoLabel("veiculos")}>
                {veiculos.map((item) => (
                    <LinhaDeVeiculo key={item.veiculo.id} item={item} onEscolher={onEscolher} />
                ))}
            </CommandGroup>
        ),
        clientes: clientes.length > 0 && (
            <CommandGroup key="clientes" title={buscaGrupoLabel("clientes")}>
                {clientes.map((item) => (
                    <LinhaDeCliente key={item.cliente.id} item={item} onEscolher={onEscolher} />
                ))}
            </CommandGroup>
        ),
    };

    return (
        <>
            {/* Leitor de tela: a paleta anuncia o item ativo pelo aria-selected, mas não diz quantos
                resultados vieram nem qual grupo é o mais provável. Esta linha diz, sem ocupar pixel. */}
            <p role="status" aria-live="polite" className="sr-only">
                {`${total} ${total === 1 ? "resultado" : "resultados"} para ${resultado.q}. ${buscaTipoLabel(resultado.tipoDetectado)}.`}
            </p>

            {acoes.length > 0 && (
                <CommandGroup title={buscaGrupoLabel("acoes")}>
                    {acoes.map((acao) => (
                        <LinhaDeAcao key={`${acao.tipo}-${acao.placa ?? ""}`} acao={acao} onEscolher={onEscolher} />
                    ))}
                </CommandGroup>
            )}

            {ordemDosGruposDeBusca(resultado.tipoDetectado).map((grupo) => grupos[grupo] || null)}
        </>
    );
}

/**
 * "Nova entrada com a placa ABC-1D23" → `/os/nova?placa=ABC1D23`. A placa vai NORMALIZADA no link
 * (sem hífen), que é como o wizard e o backend a esperam; o hífen é só para a pessoa ler.
 */
function LinhaDeAcao({ acao, onEscolher }: { acao: BuscaAcao; onEscolher?: () => void }) {
    const href = acao.tipo === "nova_entrada" && acao.placa ? `/os/nova?placa=${encodeURIComponent(acao.placa)}` : "/os/nova";

    return <CommandItem icon={Plus} title={acaoDeBuscaLabel(acao)} description={BUSCA_ACAO_DESCRICOES[acao.tipo]} href={href} onSelect={onEscolher} />;
}

function LinhaDeVeiculo({ item, onEscolher }: { item: BuscaVeiculo; onEscolher?: () => void }) {
    const { veiculo, cliente, ultimaVisita } = item;

    return (
        <CommandItem
            icon={Car01}
            title={veiculoDeBuscaDescricao(veiculo.familia || veiculo.modelo, veiculo.anoModelo, cliente?.nome ?? null)}
            description={ultimaVisitaDeBusca(ultimaVisita)}
            trailing={<PlateBadge plate={veiculo.placa} format={veiculo.formatoPlaca} size="sm" />}
            href={`/veiculos/${veiculo.id}`}
            onSelect={onEscolher}
        />
    );
}

/**
 * Telefone: o backend manda `telefone` só para quem tem `clientes.telefone_completo` resolvido e o
 * `telefoneMascarado` SEMPRE. A tela mostra o que vier — nunca tenta remontar o número completo.
 */
function LinhaDeCliente({ item, onEscolher }: { item: BuscaCliente; onEscolher?: () => void }) {
    const { cliente, veiculos } = item;
    const telefone = cliente.telefone ?? cliente.telefoneMascarado ?? null;

    return (
        <CommandItem
            icon={User01}
            title={cliente.nome}
            description={[telefone, veiculosDeBuscaLabel(veiculos)].filter(Boolean).join(" · ")}
            // Selo de nível do resultado de cliente (API §25; NIVEIS §1.5), embutido no DTO da
            // busca: a paleta devolve 15 resultados e não faz uma chamada de nível por linha.
            // No `trailing` para não competir com o nome, que é o que a pessoa está lendo.
            trailing={<SelosDoCliente selo={cliente.selo} nomeVip={cliente.selo?.vipNome} corVip={cliente.selo?.vipCor} size="sm" />}
            href={`/clientes/${cliente.id}`}
            onSelect={onEscolher}
        />
    );
}

// ── Fonte de resultados da paleta ──────────────────────────────────────────

/**
 * A fonte que a paleta consulta. Fora de React de propósito: `search` é chamada pelo efeito da
 * paleta, que já cuida do debounce e do AbortController.
 *
 * `queryClient.fetchQuery` em vez de `useQuery` pelo mesmo motivo — e ainda dá de graça o que
 * interessa aqui: duas teclas que levam ao mesmo termo compartilham UMA requisição, e voltar ao
 * termo anterior responde do cache. A chave é `["busca", tenantId, "global", termo]`: o tenant no 2º
 * item é a convenção de `lib/query.ts`, para trocar de oficina nunca mostrar o cache da anterior.
 */
export const buscaCommandSource: CommandSource = {
    key: "busca",
    hint: BUSCA_DICA,
    search: async ({ query, signal }) => {
        const { tenantId, userId } = escopoDaSessao();

        const resultado = await queryClient.fetchQuery({
            queryKey: buscaKeys.global(tenantId, query),
            // O signal é o do TanStack (cancela sozinho quando a query é descartada).
            queryFn: ({ signal: interno }) => buscaApi.global(query, interno),
            staleTime: 30_000,
        });

        // A paleta aborta a busca anterior a cada tecla; o resultado velho não deve virar tela.
        if (signal.aborted) return null;

        return <CommandPaletteResults resultado={resultado} onEscolher={() => guardarBuscaRecente(userId, query)} />;
    },
};

/**
 * Registra a fonte na paleta da fundação e devolve a função que cancela o registro. Chamada no
 * import de `pages/busca/routes.tsx` — registrar a mesma `key` de novo substitui em vez de duplicar
 * (HMR, import duplo), então chamar duas vezes é seguro.
 */
export function registrarBuscaNaPaleta(): () => void {
    return registerCommandSource(buscaCommandSource);
}

/**
 * Alternativa declarativa: `<BuscaCommandSource />` registra ao montar e desregistra ao desmontar.
 * Não é usada pela integração atual (o registro é no import do routes.tsx, que não exige mexer na
 * fundação); fica aqui para quem preferir montá-la ao lado de `<CommandPalette />` no AppLayout.
 */
export function BuscaCommandSource() {
    useEffect(() => registrarBuscaNaPaleta(), []);
    return null;
}
