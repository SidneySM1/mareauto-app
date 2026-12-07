// /tecnico · Biblioteca técnica — a tela de GESTÃO do acervo (API.md §26).
//
// A gaveta "Manuais e diagramas" (components/features/tecnico/manuais-sheet.tsx) é onde o acervo é
// USADO, na OS e na ficha do veículo. Esta tela é onde ele é CURADO: ver tudo, achar, corrigir o
// recorte de um link que estava aparecendo no carro errado, arquivar o que morreu.
//
// Duas coisas que a tela precisa dizer com clareza, porque são o módulo:
//
//  1. NADA É HOSPEDADO. O aviso fica no cabeçalho, não num tooltip: esse conteúdo é licenciado
//     (Autodata, Alldata, Mitchell1, TecDoc, catálogo da montadora) e guardar cópia põe a OFICINA em
//     risco de direito autoral (APIS-EXTERNAS-VERIFICADAS §8). Quem abrir esta tela procurando "onde
//     subo o PDF" tem de encontrar a resposta antes de procurar o botão.
//  2. A ORDEM É PELO USO. A lista vem com os mais usados em cima, e a coluna de usos está visível
//     para a ordem não parecer aleatória. É a única curadoria que uma oficina de verdade mantém, e
//     explicá-la é o que evita alguém "arrumar" a lista por ordem alfabética.
//
// "Arquivados" existe porque o DELETE inativa em vez de apagar: o link pode estar citado numa OS
// antiga. De lá dá para devolver ao acervo.
import { useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { BookOpen01, LinkExternal01, Plus, SearchLg } from "@untitledui/icons";
import { Heading as AriaHeading } from "react-aria-components";
import { useSearchParams } from "react-router";
import { Dialog, Modal, ModalOverlay } from "@/components/application/modals/modal";
import { PaginationCardDefault } from "@/components/application/pagination/pagination";
import { MobileList } from "@/components/application/table/mobile-list";
import { Table, TableCard } from "@/components/application/table/table";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { EmptyState, NoResults } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { FilterBar } from "@/components/shared/filter-bar";
import { RowActions } from "@/components/shared/row-actions";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { ApiError, errorMessage } from "@/lib/api";
import type { AcervoFiltro, LinkDoAcervo, LinkPayload, TechnicalLinkKind } from "@/lib/api/tecnico";
import { tecnicoApi, tecnicoKeys } from "@/lib/api/tecnico";
import type { VehicleCategory } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import {
    ABAS_DO_ACERVO,
    AVISO_SO_LINK,
    type AbaDoAcervo,
    TECHNICAL_LINK_KIND_COLORS,
    TECHNICAL_LINK_KIND_LABELS,
    TECHNICAL_LINK_KIND_ORDER,
    VAZIO_ARQUIVADOS,
    VAZIO_DO_ACERVO,
    dominioDoLink,
    sistemaRotulo,
    tipoDeLinkItems,
    usadoEm,
    usosDoLink,
} from "@/lib/labels/tecnico";
// `categoriaItems` vem do módulo veículos de propósito: é a MESMA fonte que o cadastro do veículo
// usa, e um segundo mapa de categorias divergiria na primeira vez que alguém acrescentasse um tipo.
import { categoriaItems } from "@/lib/labels/veiculos";
import { notify } from "@/lib/notify";
import { keepWithin } from "@/lib/query";

const TAMANHO_PAGINA = 20;

const TODOS = "todos";

/** Valor do `Select` que quer dizer "sem recorte de categoria" (o `Select` não aceita chave nula). */
const QUALQUER_CATEGORIA = "__qualquer__";

export default function TecnicoPage() {
    const { tenant, can } = useAuth();
    const [params, setParams] = useSearchParams();
    const queryClient = useQueryClient();
    const podeEditar = can("tecnico.editar");

    const abaDaUrl = params.get("aba");
    const aba: AbaDoAcervo = ABAS_DO_ACERVO.some((a) => a.id === abaDaUrl) ? (abaDaUrl as AbaDoAcervo) : "todos";

    const [busca, setBusca] = useState(params.get("q") ?? "");
    const [tipo, setTipo] = useState<string>(TODOS);
    const [marca, setMarca] = useState<string>(TODOS);
    const [pagina, setPagina] = useState(1);
    const [emEdicao, setEmEdicao] = useState<LinkDoAcervo | null>(null);
    const [criando, setCriando] = useState(false);

    const filtro = useMemo<AcervoFiltro>(
        () => ({
            q: busca.trim() || null,
            tipo: aba === "da_casa" ? ["procedimento_proprio"] : tipo === TODOS ? undefined : [tipo as TechnicalLinkKind],
            marca: marca === TODOS ? null : marca,
            incluirInativos: aba === "arquivados",
        }),
        [aba, busca, tipo, marca],
    );

    // Trocar aba ou filtro volta para a primeira página (senão a página 3 de um recorte novo vem vazia).
    useEffect(() => setPagina(1), [filtro]);

    const lista = useQuery({
        queryKey: tecnicoKeys.links(tenant?.id, { ...filtro, page: pagina, pageSize: TAMANHO_PAGINA }),
        queryFn: () => tecnicoApi.listar({ ...filtro, page: pagina, pageSize: TAMANHO_PAGINA }),
        placeholderData: keepWithin(tenant?.id ?? null),
    });

    const remover = useMutation({
        mutationFn: (link: LinkDoAcervo) => tecnicoApi.remover(link.id),
        onSuccess: (link) => {
            queryClient.invalidateQueries({ queryKey: tecnicoKeys.todas(tenant?.id) });
            // "Arquivado", não "Apagado": a palavra tem de contar a verdade — a linha continua lá.
            notify.success("Link arquivado", `"${link.titulo}" saiu das listas. Ele continua em Arquivados.`);
        },
        onError: (erro) => notify.warning("Não deu para arquivar", errorMessage(erro)),
    });

    const restaurar = useMutation({
        mutationFn: (link: LinkDoAcervo) =>
            tecnicoApi.editar(link.id, {
                titulo: link.titulo,
                url: link.url,
                tipo: link.tipo,
                marca: link.marca,
                familia: link.familia,
                anoDe: link.anoDe,
                anoAte: link.anoAte,
                categoria: link.categoria,
                sistema: link.sistema,
                observacao: link.observacao,
                ativo: true,
            }),
        onSuccess: (link) => {
            queryClient.invalidateQueries({ queryKey: tecnicoKeys.todas(tenant?.id) });
            notify.success("Link de volta ao acervo", `"${link.titulo}" aparece de novo nas buscas.`);
        },
        onError: (erro) => notify.warning("Não deu para restaurar", errorMessage(erro)),
    });

    const itens = lista.data?.items ?? [];
    const total = lista.data?.total ?? 0;
    const totalPaginas = Math.max(1, Math.ceil(total / TAMANHO_PAGINA));
    const marcasDoAcervo = lista.data?.marcas ?? [];
    const temFiltro = busca.trim().length > 0 || tipo !== TODOS || marca !== TODOS;

    function trocarAba(id: string) {
        const proximo = new URLSearchParams(params);
        if (id === "todos") proximo.delete("aba");
        else proximo.set("aba", id);
        setParams(proximo, { replace: true });
    }

    const opcoesDeTipo = [{ id: TODOS, label: "Todos os tipos" }, ...TECHNICAL_LINK_KIND_ORDER.map((id) => ({ id, label: TECHNICAL_LINK_KIND_LABELS[id] }))];

    const opcoesDeMarca = [{ id: TODOS, label: "Todas as marcas" }, ...marcasDoAcervo.map((m) => ({ id: m, label: m }))];

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <h1 className="text-display-xs font-semibold text-primary">Biblioteca técnica</h1>
                <p className="text-md text-tertiary">
                    Manual, diagrama elétrico, vista explodida e tabela de torque que a oficina já achou — para achar de novo em um toque, na OS e na ficha do
                    veículo.
                </p>
            </header>

            {/* O aviso no cabeçalho, e não num tooltip: quem abrir esta tela procurando "onde subo o
                PDF" tem de encontrar a resposta antes de procurar o botão. */}
            <p className="rounded-xl bg-secondary p-3 text-sm text-tertiary">
                {AVISO_SO_LINK} A oficina continua indo à fonte; o sistema guarda o caminho e a ordem de quem mais serve.
            </p>

            <FilterBar aria-label="Recorte do acervo" options={[...ABAS_DO_ACERVO]} value={aba} onChange={trocarAba}>
                <div className="linha-de-filtros flex w-full flex-col gap-2 sm:w-auto sm:flex-row sm:items-center">
                    <Input
                        aria-label="Buscar no acervo"
                        icon={SearchLg}
                        size="md"
                        type="search"
                        placeholder="Título, marca ou observação"
                        value={busca}
                        onChange={setBusca}
                        className="w-full sm:w-64"
                    />
                    {aba !== "da_casa" && (
                        <Select hideLabel label="Tipo do link" size="sm" options={opcoesDeTipo} value={tipo} onChange={setTipo} className="w-full sm:w-48" />
                    )}
                    {marcasDoAcervo.length > 0 && (
                        <Select hideLabel label="Marca" size="sm" options={opcoesDeMarca} value={marca} onChange={setMarca} className="w-full sm:w-44" />
                    )}
                    {podeEditar && (
                        <Button color="primary" size="md" iconLeading={Plus} className="min-h-11" onClick={() => setCriando(true)}>
                            Novo link
                        </Button>
                    )}
                </div>
            </FilterBar>

            {aba === "arquivados" && (
                <p className="rounded-xl bg-warning-primary p-3 text-sm text-warning-primary">
                    Link removido não é apagado: ele sai das buscas e fica aqui, porque pode estar citado numa OS antiga. Dá para devolver ao acervo.
                </p>
            )}

            {lista.isError ? (
                <ErrorState error={lista.error} onRetry={() => lista.refetch()} isRetrying={lista.isFetching} />
            ) : lista.isPending ? (
                <SkeletonList count={5} variant="row" />
            ) : itens.length === 0 ? (
                temFiltro ? (
                    <NoResults
                        onClear={() => {
                            setBusca("");
                            setTipo(TODOS);
                            setMarca(TODOS);
                        }}
                        description="Nenhum link com este recorte."
                    />
                ) : (
                    <EmptyState
                        icon={BookOpen01}
                        title={aba === "arquivados" ? VAZIO_ARQUIVADOS.titulo : VAZIO_DO_ACERVO.titulo}
                        description={aba === "arquivados" ? VAZIO_ARQUIVADOS.descricao : VAZIO_DO_ACERVO.descricao}
                        action={
                            podeEditar && aba !== "arquivados" ? { label: "Salvar o primeiro link", onClick: () => setCriando(true), icon: Plus } : undefined
                        }
                    />
                )
            ) : (
                <TableCard.Root>
                    {/* Celular: cards. Desktop: tabela (CONTEXTO §5.3). */}
                    <MobileList items={itens} getKey={(l) => l.id} actions={(link) => acoesDaLinha(link)}>
                        {(link) => (
                            <div className="flex min-w-0 flex-col gap-1">
                                <a
                                    href={link.url}
                                    target="_blank"
                                    rel="noreferrer noopener"
                                    className="flex min-h-11 items-center gap-1.5 text-sm font-semibold text-primary underline-offset-2 hover:underline"
                                >
                                    <span className="truncate">{link.titulo}</span>
                                    <LinkExternal01 className="size-4 shrink-0 text-fg-quaternary" />
                                </a>
                                <span className="truncate text-xs text-tertiary">{link.alcance}</span>
                                <span className="truncate text-xs text-quaternary">{dominioDoLink(link.url)}</span>
                                <span className="flex flex-wrap items-center gap-1.5 pt-0.5">
                                    <Badge type="color" color={TECHNICAL_LINK_KIND_COLORS[link.tipo]} size="sm">
                                        {link.tipoRotulo}
                                    </Badge>
                                    <span className="text-xs text-quaternary tabular-nums">{usosDoLink(link.usos)}</span>
                                </span>
                            </div>
                        )}
                    </MobileList>

                    <div className="hidden md:block">
                        <Table aria-label="Links da biblioteca técnica">
                            <Table.Header>
                                <Table.Head id="titulo" label="Link" isRowHeader className="w-full" />
                                <Table.Head id="tipo" label="Tipo" />
                                <Table.Head id="serve" label="Serve para" />
                                <Table.Head id="usos" label="Usos" />
                                <Table.Head id="acoes" label="" />
                            </Table.Header>
                            <Table.Body items={itens}>
                                {(link: LinkDoAcervo) => (
                                    <Table.Row id={link.id}>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <a
                                                    href={link.url}
                                                    target="_blank"
                                                    rel="noreferrer noopener"
                                                    className="flex items-center gap-1.5 font-medium text-primary underline-offset-2 hover:underline"
                                                >
                                                    <span className="truncate">{link.titulo}</span>
                                                    <LinkExternal01 className="size-4 shrink-0 text-fg-quaternary" />
                                                </a>
                                                {/* O domínio é a única pista honesta de PARA ONDE o
                                                    toque leva: oito títulos escritos pela oficina não
                                                    dizem qual vai para o YouTube. */}
                                                <span className="truncate text-xs text-quaternary">{dominioDoLink(link.url)}</span>
                                                {link.observacao && <span className="truncate text-xs text-tertiary">{link.observacao}</span>}
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <Badge type="color" color={TECHNICAL_LINK_KIND_COLORS[link.tipo]} size="sm">
                                                {link.tipoRotulo}
                                            </Badge>
                                        </Table.Cell>
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="text-secondary">{link.alcance}</span>
                                                {link.sistema && <span className="text-xs text-quaternary">{sistemaRotulo(link.sistema)}</span>}
                                            </div>
                                        </Table.Cell>
                                        {/* Visível de propósito: é o que ordena a lista, e sem a
                                            coluna a ordem parece aleatória — e alguém "arruma" por
                                            ordem alfabética. */}
                                        <Table.Cell>
                                            <div className="flex flex-col">
                                                <span className="text-secondary tabular-nums">{link.usos.toLocaleString("pt-BR")}</span>
                                                {usadoEm(link.ultimoUsoEm) && <span className="text-xs text-quaternary">em {usadoEm(link.ultimoUsoEm)}</span>}
                                            </div>
                                        </Table.Cell>
                                        <Table.Cell>{acoesDaLinha(link)}</Table.Cell>
                                    </Table.Row>
                                )}
                            </Table.Body>
                        </Table>
                    </div>

                    {totalPaginas > 1 && <PaginationCardDefault page={pagina} total={totalPaginas} onPageChange={setPagina} />}
                </TableCard.Root>
            )}

            {itens.length > 0 && (
                <p className="text-sm text-tertiary" aria-live="polite">
                    {total === 1 ? "1 link" : `${total.toLocaleString("pt-BR")} links`} · mais usados primeiro
                    {lista.isFetching && " · atualizando…"}
                </p>
            )}

            <LinkFormModal
                link={emEdicao}
                isOpen={criando || !!emEdicao}
                onClose={() => {
                    setCriando(false);
                    setEmEdicao(null);
                }}
            />
            {/* Mesmo motivo do `acoesDaLinha`: o formulário mora neste arquivo porque é a única tela
                que o abre — a gaveta tem o seu, enxuto, com o recorte do veículo já preenchido. */}
        </div>
    );

    /**
     * Ações da linha, pelo padrão de CONTEXTO §5.4: no máximo duas na linha, a destrutiva SEMPRE no
     * menu. "Arquivar" tira o link das buscas de todo mundo — não pode estar a um toque errado de
     * distância de "Editar".
     */
    function acoesDaLinha(link: LinkDoAcervo) {
        return (
            <RowActions
                menuLabel={`Mais ações de ${link.titulo}`}
                acoes={[
                    ...(podeEditar && link.ativo ? [{ chave: "editar", rotulo: "Editar", onAction: () => setEmEdicao(link) }] : []),
                    ...(podeEditar && !link.ativo
                        ? [
                              {
                                  chave: "restaurar",
                                  rotulo: "Devolver ao acervo",
                                  isLoading: restaurar.isPending && restaurar.variables?.id === link.id,
                                  onAction: () => restaurar.mutate(link),
                              },
                          ]
                        : []),
                    {
                        chave: "abrir",
                        rotulo: "Abrir o link",
                        soNoMenu: true,
                        href: link.url,
                    },
                    ...(podeEditar && link.ativo
                        ? [
                              {
                                  chave: "arquivar",
                                  rotulo: "Arquivar link",
                                  destrutiva: true,
                                  onAction: () => remover.mutate(link),
                              },
                          ]
                        : []),
                ]}
            />
        );
    }
}

// ── Formulário do acervo ────────────────────────────────────────────────────

interface LinkFormModalProps {
    /** Link em edição; `null` com `isOpen` significa criar. */
    link: LinkDoAcervo | null;
    isOpen: boolean;
    onClose: () => void;
}

/** Estado do formulário. Tudo texto: o que vira número e o que vira nulo é decidido no envio. */
interface Formulario {
    titulo: string;
    url: string;
    tipo: TechnicalLinkKind;
    marca: string;
    familia: string;
    anoDe: string;
    anoAte: string;
    categoria: string;
    sistema: string;
    observacao: string;
}

const VAZIO: Formulario = {
    titulo: "",
    url: "",
    tipo: "diagrama",
    marca: "",
    familia: "",
    anoDe: "",
    anoAte: "",
    categoria: QUALQUER_CATEGORIA,
    sistema: "",
    observacao: "",
};

/**
 * Criar e editar link do acervo.
 *
 * O formulário é inteiro sobre uma ideia: **campo em branco quer dizer "serve para qualquer
 * veículo"**. Cada campo de recorte tem o placeholder dizendo isso, porque a alternativa é a oficina
 * preencher tudo "para garantir" e acabar com a tabela de torque de roda aparecendo só no Gol 2012 —
 * um acervo que não serve para o carro seguinte.
 *
 * A faixa de ano é DOIS campos e não um: o mecânico sabe "vale do G5 ao G6", que é 2008 a 2013, e
 * não uma lista de anos.
 */
function LinkFormModal({ link, isOpen, onClose }: LinkFormModalProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [form, setForm] = useState<Formulario>(VAZIO);
    const [erros, setErros] = useState<Record<string, string>>({});

    // O modal fica montado para animar a saída, então o estado é semeado quando ABRE — e não no
    // primeiro render, que aconteceria uma vez só na vida da tela.
    useEffect(() => {
        if (!isOpen) return;
        setErros({});
        setForm(
            link
                ? {
                      titulo: link.titulo,
                      url: link.url,
                      tipo: link.tipo,
                      marca: link.marca ?? "",
                      familia: link.familia ?? "",
                      anoDe: link.anoDe?.toString() ?? "",
                      anoAte: link.anoAte?.toString() ?? "",
                      categoria: link.categoria ?? QUALQUER_CATEGORIA,
                      sistema: link.sistema ?? "",
                      observacao: link.observacao ?? "",
                  }
                : VAZIO,
        );
    }, [isOpen, link]);

    const salvar = useMutation({
        mutationFn: (dados: LinkPayload) => (link ? tecnicoApi.editar(link.id, dados) : tecnicoApi.criar(dados)),
        onSuccess: (salvo) => {
            queryClient.invalidateQueries({ queryKey: tecnicoKeys.todas(tenant?.id) });
            notify.success(link ? "Link atualizado" : "Link salvo", `Aparece para ${salvo.alcance.toLowerCase()}.`);
            onClose();
        },
        onError: (erro) => {
            setErros(erro instanceof ApiError ? (erro.fields ?? {}) : {});
            notify.warning("Não deu para salvar", errorMessage(erro, "Confira os campos destacados."));
        },
    });

    function campo<K extends keyof Formulario>(chave: K, valor: Formulario[K]) {
        setForm((atual) => ({ ...atual, [chave]: valor }));
    }

    function enviar() {
        const marca = form.marca.trim();
        salvar.mutate({
            titulo: form.titulo.trim(),
            url: form.url.trim(),
            tipo: form.tipo,
            marca: marca || null,
            // Família sem marca o servidor recusa, e com razão: "Gol" existe em mais de uma marca e
            // o link apareceria no carro errado.
            familia: marca ? form.familia.trim() || null : null,
            anoDe: numeroOuNulo(form.anoDe),
            anoAte: numeroOuNulo(form.anoAte),
            categoria: form.categoria === QUALQUER_CATEGORIA ? null : (form.categoria as VehicleCategory),
            sistema: form.sistema.trim() || null,
            observacao: form.observacao.trim() || null,
            // Editar um link arquivado o devolve ao acervo: foi o que a pessoa pediu ao abrir o
            // formulário dele.
            ...(link ? { ativo: true } : {}),
        });
    }

    const podeSalvar = form.titulo.trim().length > 0 && form.url.trim().length > 0 && !salvar.isPending;

    return (
        <ModalOverlay isOpen={isOpen} isDismissable={!salvar.isPending} onOpenChange={(aberto) => !aberto && onClose()}>
            <Modal>
                <Dialog>
                    <div className="flex max-h-[90dvh] w-full max-w-[560px] flex-col overflow-hidden rounded-2xl bg-primary shadow-xl">
                        <div className="flex flex-col gap-1 px-4 pt-5 sm:px-6 sm:pt-6">
                            <AriaHeading slot="title" className="text-md font-semibold text-primary">
                                {link ? "Editar link" : "Novo link do acervo"}
                            </AriaHeading>
                            <p className="text-sm text-tertiary">{AVISO_SO_LINK}</p>
                        </div>

                        <div className="flex flex-col gap-4 overflow-y-auto px-4 py-5 sm:px-6">
                            <Input
                                label="Endereço"
                                placeholder="Cole aqui o link da página"
                                value={form.url}
                                onChange={(v) => campo("url", v)}
                                isInvalid={!!erros.url}
                                hint={erros.url ?? "Começa com http:// ou https://."}
                                isRequired
                            />

                            <Input
                                label="Título"
                                placeholder="Ex.: Diagrama elétrico Gol G5 2008–2013"
                                value={form.titulo}
                                onChange={(v) => campo("titulo", v)}
                                isInvalid={!!erros.titulo}
                                hint={erros.titulo ?? "Como a oficina vai reconhecer este link depois."}
                                isRequired
                            />

                            <Select label="Tipo" options={tipoDeLinkItems} value={form.tipo} onChange={(v) => campo("tipo", v as TechnicalLinkKind)} />

                            <fieldset className="flex flex-col gap-4 rounded-xl bg-secondary p-3">
                                <legend className="px-1 text-sm font-semibold text-secondary">Serve para</legend>
                                <p className="text-xs text-tertiary">
                                    Campo em branco quer dizer "qualquer um". Sem marca, o link aparece para todo veículo; com marca e sem família, para a marca
                                    inteira.
                                </p>

                                <div className="grid gap-4 sm:grid-cols-2">
                                    <Input
                                        label="Marca"
                                        placeholder="Qualquer marca"
                                        value={form.marca}
                                        onChange={(v) => campo("marca", v)}
                                        isInvalid={!!erros.marca}
                                        hint={erros.marca}
                                    />
                                    <Input
                                        label="Família"
                                        placeholder="Toda a marca"
                                        value={form.familia}
                                        onChange={(v) => campo("familia", v)}
                                        isDisabled={!form.marca.trim()}
                                        isInvalid={!!erros.familia}
                                        hint={erros.familia ?? (form.marca.trim() ? undefined : "Informe a marca para usar a família.")}
                                    />
                                </div>

                                <div className="grid gap-4 sm:grid-cols-2">
                                    <Input
                                        label="De (ano)"
                                        type="number"
                                        placeholder="Sem limite"
                                        value={form.anoDe}
                                        onChange={(v) => campo("anoDe", v)}
                                        isInvalid={!!erros.anoDe}
                                        hint={erros.anoDe}
                                    />
                                    <Input
                                        label="Até (ano)"
                                        type="number"
                                        placeholder="Sem limite"
                                        value={form.anoAte}
                                        onChange={(v) => campo("anoAte", v)}
                                        isInvalid={!!erros.anoAte}
                                        hint={erros.anoAte}
                                    />
                                </div>

                                <div className="grid gap-4 sm:grid-cols-2">
                                    <Select
                                        label="Categoria"
                                        options={[{ id: QUALQUER_CATEGORIA, label: "Qualquer categoria" }, ...categoriaItems]}
                                        value={form.categoria}
                                        onChange={(v) => campo("categoria", v)}
                                    />
                                    <Input
                                        label="Sistema"
                                        placeholder="Qualquer sistema"
                                        value={form.sistema}
                                        onChange={(v) => campo("sistema", v)}
                                        hint="Elétrica, freios, motor…"
                                    />
                                </div>
                            </fieldset>

                            <Input
                                label="Observação"
                                placeholder="Ex.: chicote do painel na página 143"
                                value={form.observacao}
                                onChange={(v) => campo("observacao", v)}
                                isInvalid={!!erros.observacao}
                                hint={erros.observacao ?? "O que a pessoa precisa saber antes de abrir."}
                            />
                        </div>

                        {/* Ações no rodapé, fora da rolagem: no celular o conteúdo rola e o botão não
                            pode rolar para fora da tela (CONTEXTO §5.3). */}
                        <div className="grid grid-cols-2 gap-3 border-t border-secondary p-4 sm:px-6">
                            <Button color="secondary" size="lg" className="min-h-11" isDisabled={salvar.isPending} onClick={onClose}>
                                Cancelar
                            </Button>
                            <Button
                                color="primary"
                                size="lg"
                                className="min-h-11"
                                isDisabled={!podeSalvar}
                                isLoading={salvar.isPending}
                                showTextWhileLoading
                                onClick={enviar}
                            >
                                Salvar
                            </Button>
                        </div>
                    </div>
                </Dialog>
            </Modal>
        </ModalOverlay>
    );
}

/** Em branco é "sem limite" e tem de virar `null` — `0` seria um ano, e um ano absurdo. */
function numeroOuNulo(texto: string): number | null {
    const limpo = texto.trim();
    if (!limpo) return null;
    const valor = Number.parseInt(limpo, 10);
    return Number.isFinite(valor) ? valor : null;
}
