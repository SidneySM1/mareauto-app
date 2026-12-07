// "Manuais e diagramas" — a gaveta que abre do cabeçalho da OS e da ficha do veículo (API.md §26).
//
// O problema que ela resolve é concreto: o mecânico está na baia, com a mão suja, e precisa do
// diagrama elétrico daquele carro. Hoje ele digita a busca errada no celular. A gaveta monta a busca
// com o que o sistema JÁ SABE do veículo (marca, família, ano) e guarda o que ele achou, para a
// próxima vez ser um toque.
//
// O que ela NÃO faz, e é decisão, não falta: não hospeda nada. Manual de serviço, diagrama elétrico
// e vista explodida são conteúdo licenciado (Autodata, Alldata, Mitchell1, TecDoc, catálogo da
// montadora) e guardar cópia põe a OFICINA em risco de direito autoral
// (APIS-EXTERNAS-VERIFICADAS §8). Não há upload aqui, e o aviso de uma linha no topo existe para o
// dono não tentar subir o PDF achando que o lugar é este.
//
// Três escolhas de desenho que vale explicar:
//
//  1. A ORDEM da tela é a ordem da urgência: sistema → buscas prontas → o que já está salvo →
//     salvar um link. Quem abre a gaveta quer ACHAR, não cadastrar; o formulário fica fechado.
//  2. As buscas prontas são ÂNCORA (`<a target="_blank">`), não botão com `onClick`. Abrir em aba
//     nova sem passar por JavaScript é o que faz o toque funcionar quando a conexão da baia está
//     ruim — e mantém "abrir em nova aba" do menu longo do celular.
//  3. Tocar num link salvo conta o uso (`POST /links/{id}/usei`) e NAVEGA mesmo se a contagem
//     falhar. A contagem é o que ordena o acervo, mas não vale travar o acesso ao diagrama por
//     causa dela: a mutação é disparada e o navegador segue com a âncora.
//
// RENDER EM TESTE: o `Drawer` usa `ModalOverlay` do react-aria, que renderiza por portal e devolve
// `null` quando não há DOM (`useIsSSR`) — num `renderToStaticMarkup` o conteúdo não sairia. Por isso
// o corpo é o `ManuaisPanel`, exportado: é ele que o teste renderiza de verdade. A gaveta é a casca.
import { type FC, type ReactNode, useEffect, useMemo, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { Announcement02, BookOpen01, FilePlus02, Image03, Lightning01, LinkExternal01, PlayCircle, Tool01, Tool02 } from "@untitledui/icons";
import { Drawer } from "@/components/application/drawer/drawer";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { ChipGroup } from "@/components/shared/chip-group";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { ApiError, errorMessage } from "@/lib/api";
import type { BuscaPronta, LinkDoAcervo, LinkPayload, TechnicalLinkKind } from "@/lib/api/tecnico";
import { tecnicoApi, tecnicoKeys } from "@/lib/api/tecnico";
import type { VehicleCategory } from "@/lib/api/types";
import { useAuth } from "@/lib/auth";
import { AVISO_SO_LINK, TECHNICAL_LINK_KIND_COLORS, dominioDoLink, sistemaRotulo, tipoDeLinkItems, usosDoLink } from "@/lib/labels/tecnico";
import { notify } from "@/lib/notify";

/**
 * O veículo da tela, em dado PURO. De propósito não é a entidade de veículo de outro módulo: a
 * gaveta abre da OS, da ficha do veículo e (sem id nenhum) da entrada de um carro que ainda não foi
 * cadastrado — e nos três casos tudo que ela precisa é isto.
 */
export interface VeiculoDaGaveta {
    marca?: string | null;
    familia?: string | null;
    modelo?: string | null;
    ano?: number | null;
    categoria?: VehicleCategory | null;
    /** Só para o cabeçalho dizer de qual carro é a gaveta. */
    placaFormatada?: string | null;
}

export interface ManuaisSheetProps {
    isOpen: boolean;
    onClose: () => void;
    /** Quando presente, o servidor resolve marca/família/ano/categoria do cadastro. */
    veiculoId?: string | null;
    veiculo?: VeiculoDaGaveta;
    /** Sistema já escolhido (ex.: a OS é de freio). A pessoa pode trocar. */
    sistemaInicial?: string | null;
}

/** Ícone por tipo: o mesmo para a busca pronta e para o link salvo — para quem olha é a mesma coisa. */
const ICONE_DO_TIPO: Record<TechnicalLinkKind, FC<{ className?: string }>> = {
    manual: BookOpen01,
    diagrama: Lightning01,
    vista_explodida: Image03,
    torque: Tool02,
    boletim: Announcement02,
    procedimento_proprio: Tool01,
    video: PlayCircle,
    outro: LinkExternal01,
};

const SISTEMA_LIVRE = "__outro__";

/** Gaveta "Manuais e diagramas". A casca; o conteúdo é o <see cref="ManuaisPanel"/>. */
export function ManuaisSheet({ isOpen, onClose, veiculoId, veiculo, sistemaInicial }: ManuaisSheetProps) {
    const descricao = descreverVeiculo(veiculo);

    return (
        <Drawer
            isOpen={isOpen}
            onClose={onClose}
            title="Manuais e diagramas"
            subtitle={descricao ?? "Buscas prontas e os links que a oficina salvou"}
            footer={
                <Button color="secondary" size="lg" className="min-h-11 w-full sm:w-auto" onClick={onClose}>
                    Fechar
                </Button>
            }
        >
            <ManuaisPanel veiculoId={veiculoId} veiculo={veiculo} sistemaInicial={sistemaInicial} />
        </Drawer>
    );
}

export interface ManuaisPanelProps {
    veiculoId?: string | null;
    veiculo?: VeiculoDaGaveta;
    sistemaInicial?: string | null;
}

export function ManuaisPanel({ veiculoId, veiculo, sistemaInicial }: ManuaisPanelProps) {
    const { tenant, can } = useAuth();
    const queryClient = useQueryClient();
    const podeEditar = can("tecnico.editar");

    const [sistema, setSistema] = useState<string | null>(sistemaInicial?.trim() || null);
    const [sistemaLivre, setSistemaLivre] = useState("");
    const [formAberto, setFormAberto] = useState(false);

    const doVeiculo = useMemo(
        () => ({
            veiculoId: veiculoId ?? null,
            marca: veiculo?.marca ?? null,
            familia: veiculo?.familia ?? null,
            modelo: veiculo?.modelo ?? null,
            ano: veiculo?.ano ?? null,
            categoria: veiculo?.categoria ?? null,
        }),
        [veiculoId, veiculo?.marca, veiculo?.familia, veiculo?.modelo, veiculo?.ano, veiculo?.categoria],
    );

    const sistemaEscolhido = sistema === SISTEMA_LIVRE ? sistemaLivre.trim() || null : sistema;

    const buscas = useQuery({
        queryKey: tecnicoKeys.buscas(tenant?.id, { ...doVeiculo, sistema: sistemaEscolhido }),
        queryFn: () => tecnicoApi.buscas({ ...doVeiculo, sistema: sistemaEscolhido }),
    });

    const links = useQuery({
        queryKey: tecnicoKeys.links(tenant?.id, { ...doVeiculo, sistema: sistemaEscolhido, pageSize: 30 }),
        queryFn: () => tecnicoApi.listar({ ...doVeiculo, sistema: sistemaEscolhido, pageSize: 30 }),
    });

    const contarUso = useMutation({
        mutationFn: (id: string) => tecnicoApi.usei(id),
        // Sem `notify` de sucesso: a pessoa pediu um diagrama, não um recibo. A lista é invalidada
        // para a ordem "mais usados primeiro" já valer na próxima abertura.
        onSuccess: () => queryClient.invalidateQueries({ queryKey: tecnicoKeys.todas(tenant?.id) }),
    });

    const sistemas = buscas.data?.sistemas ?? [];
    const buscasProntas = buscas.data?.buscas ?? [];
    const salvos = links.data?.items ?? [];

    return (
        <div className="flex flex-col gap-6">
            {/* Uma linha, no topo, e discreta: é o aviso que evita o dono tentar subir o PDF. */}
            <p className="text-xs text-quaternary">{AVISO_SO_LINK}</p>

            {/* ── Sistema ───────────────────────────────────────────────── */}
            <section className="flex flex-col gap-3">
                <h3 className="text-sm font-semibold text-primary">Qual sistema?</h3>
                {/* Quebra com expansor: são 12 sistemas + "Outro", e numa fila rolável de 390 px
                        a mecânica via quatro — justamente na tela que ela abre com o celular na baia. */}
                {sistemas.length > 0 ? (
                    <ChipGroup
                        aria-label="Sistema do veículo"
                        maxVisible={8}
                        options={[...sistemas.map((s) => ({ id: s, label: sistemaRotulo(s) ?? s })), { id: SISTEMA_LIVRE, label: "Outro" }]}
                        value={sistema}
                        onChange={setSistema}
                    />
                ) : (
                    <SkeletonList count={1} variant="line" />
                )}
                {sistema === SISTEMA_LIVRE && (
                    <Input
                        aria-label="Qual sistema"
                        placeholder="Ex.: tabela de bico, comando de válvulas"
                        value={sistemaLivre}
                        onChange={setSistemaLivre}
                        className="w-full"
                    />
                )}
                <p className="text-xs text-tertiary">
                    O sistema estreita a busca. Sem escolher, o diagrama procurado é o elétrico — é o que a oficina procura mais.
                </p>
            </section>

            {/* ── Buscas prontas ────────────────────────────────────────── */}
            <section className="flex flex-col gap-3">
                <h3 className="text-sm font-semibold text-primary">Buscar agora</h3>

                {buscas.isError ? (
                    <ErrorState compact error={buscas.error} onRetry={() => buscas.refetch()} isRetrying={buscas.isFetching} />
                ) : buscas.isPending ? (
                    <SkeletonList count={3} variant="line" />
                ) : buscasProntas.length === 0 ? (
                    <p className="rounded-xl bg-warning-primary p-3 text-sm text-warning-primary">
                        Sem marca e modelo do veículo não há busca pronta: um botão "Diagrama elétrico" que não diz de qual carro devolve lixo. Complete a marca
                        na ficha do veículo e volte aqui.
                    </p>
                ) : (
                    <ul className="flex flex-col gap-2">
                        {buscasProntas.map((busca) => (
                            <li key={busca.tipo}>
                                <BuscaProntaLinha busca={busca} />
                            </li>
                        ))}
                    </ul>
                )}
            </section>

            {/* ── Links salvos ──────────────────────────────────────────── */}
            <section className="flex flex-col gap-3">
                <div className="flex items-center justify-between gap-2">
                    <h3 className="text-sm font-semibold text-primary">Salvos para este veículo</h3>
                    {salvos.length > 0 && (
                        <Badge type="pill-color" color="gray" size="sm">
                            {salvos.length}
                        </Badge>
                    )}
                </div>

                {links.isError ? (
                    <ErrorState compact error={links.error} onRetry={() => links.refetch()} isRetrying={links.isFetching} />
                ) : links.isPending ? (
                    <SkeletonList count={2} variant="line" />
                ) : salvos.length === 0 ? (
                    <EmptyState
                        compact
                        icon={FilePlus02}
                        title="Nada salvo para este veículo"
                        description="Quando uma das buscas acima achar o que serve, salve o link: na próxima vez ele aparece aqui, em primeiro lugar."
                    />
                ) : (
                    <ul className="flex flex-col gap-2">
                        {salvos.map((link) => (
                            <li key={link.id}>
                                <LinkSalvoLinha link={link} onUsar={() => contarUso.mutate(link.id)} />
                            </li>
                        ))}
                    </ul>
                )}
            </section>

            {/* ── Salvar link ───────────────────────────────────────────── */}
            {podeEditar && (
                <section className="flex flex-col gap-3 border-t border-secondary pt-5">
                    {formAberto ? (
                        <FormularioDeLink
                            veiculo={veiculo}
                            sistema={sistemaEscolhido}
                            onPronto={() => setFormAberto(false)}
                            onCancelar={() => setFormAberto(false)}
                        />
                    ) : (
                        <Button color="secondary" size="lg" iconLeading={FilePlus02} className="min-h-11" onClick={() => setFormAberto(true)}>
                            Salvar um link
                        </Button>
                    )}
                </section>
            )}
        </div>
    );
}

// ── Uma busca pronta ───────────────────────────────────────────────────────

function BuscaProntaLinha({ busca }: { busca: BuscaPronta }) {
    const Icone = ICONE_DO_TIPO[busca.tipo] ?? LinkExternal01;

    return (
        <a
            href={busca.url}
            target="_blank"
            rel="noreferrer noopener"
            className="flex min-h-11 items-center gap-3 rounded-xl bg-primary px-3 py-2.5 ring-1 ring-secondary outline-focus-ring ring-inset hover:bg-primary_hover focus-visible:outline-2"
        >
            <Icone className="size-5 shrink-0 text-fg-brand-primary" />
            <span className="flex min-w-0 flex-1 flex-col">
                <span className="truncate text-sm font-semibold text-primary">{busca.rotulo}</span>
                {/* O TERMO fica visível: é o que explica por que esta busca acha e a digitada à mão não. */}
                <span className="truncate text-xs text-tertiary">{busca.termo}</span>
            </span>
            <LinkExternal01 className="size-4 shrink-0 text-fg-quaternary" />
        </a>
    );
}

// ── Um link salvo ──────────────────────────────────────────────────────────

function LinkSalvoLinha({ link, onUsar }: { link: LinkDoAcervo; onUsar: () => void }) {
    const Icone = ICONE_DO_TIPO[link.tipo] ?? LinkExternal01;

    return (
        <a
            href={link.url}
            target="_blank"
            rel="noreferrer noopener"
            // A contagem é disparada e a navegação segue: não se trava o acesso ao diagrama por
            // causa de um contador.
            onClick={onUsar}
            className="flex min-h-11 items-start gap-3 rounded-xl bg-primary px-3 py-2.5 ring-1 ring-secondary outline-focus-ring ring-inset hover:bg-primary_hover focus-visible:outline-2"
        >
            <Icone className="mt-0.5 size-5 shrink-0 text-fg-quaternary" />
            <span className="flex min-w-0 flex-1 flex-col gap-0.5">
                <span className="truncate text-sm font-semibold text-primary">{link.titulo}</span>
                <span className="truncate text-xs text-tertiary">
                    {link.alcance} · {dominioDoLink(link.url)}
                </span>
                {link.observacao && <span className="truncate text-xs text-quaternary">{link.observacao}</span>}
                <span className="flex flex-wrap items-center gap-1.5 pt-0.5">
                    <Badge type="color" color={TECHNICAL_LINK_KIND_COLORS[link.tipo]} size="sm">
                        {link.tipoRotulo}
                    </Badge>
                    <span className="text-xs text-quaternary tabular-nums">{usosDoLink(link.usos)}</span>
                </span>
            </span>
            <LinkExternal01 className="mt-0.5 size-4 shrink-0 text-fg-quaternary" />
        </a>
    );
}

// ── Formulário de salvar ───────────────────────────────────────────────────

interface FormularioProps {
    veiculo?: VeiculoDaGaveta;
    sistema: string | null;
    onPronto: () => void;
    onCancelar: () => void;
}

/**
 * Salvar um link. Nasce PREENCHIDO com o recorte do veículo da tela (marca, família, ano como faixa
 * de um ano só, categoria) e com o sistema escolhido acima: quem está na baia acabou de achar a
 * página e não vai preencher sete campos. Os campos de recorte ficam visíveis e editáveis — o
 * mecânico costuma saber que o diagrama vale para mais anos do que o carro que está na frente dele.
 */
function FormularioDeLink({ veiculo, sistema, onPronto, onCancelar }: FormularioProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();

    const [url, setUrl] = useState("");
    const [titulo, setTitulo] = useState("");
    const [tipo, setTipo] = useState<TechnicalLinkKind>("diagrama");
    const [marca, setMarca] = useState(veiculo?.marca ?? "");
    const [familia, setFamilia] = useState(veiculo?.familia ?? "");
    const [erros, setErros] = useState<Record<string, string>>({});

    // O sistema escolhido lá em cima entra aqui sozinho; trocar o chip atualiza o formulário aberto.
    const [sistemaDoForm, setSistemaDoForm] = useState(sistema ?? "");
    useEffect(() => setSistemaDoForm(sistema ?? ""), [sistema]);

    const salvar = useMutation({
        mutationFn: (dados: LinkPayload) => tecnicoApi.criar(dados),
        onSuccess: (link) => {
            setErros({});
            queryClient.invalidateQueries({ queryKey: tecnicoKeys.todas(tenant?.id) });
            notify.success("Link salvo", `"${link.titulo}" já aparece para ${link.alcance.toLowerCase()}.`);
            onPronto();
        },
        onError: (erro) => {
            const corpo = erro instanceof ApiError ? erro : null;
            setErros(corpo?.fields ?? {});
            notify.warning("Não deu para salvar", errorMessage(erro, "Confira o endereço e o título."));
        },
    });

    const podeSalvar = url.trim().length > 0 && titulo.trim().length > 0 && !salvar.isPending;

    function enviar() {
        salvar.mutate({
            titulo: titulo.trim(),
            url: url.trim(),
            tipo,
            marca: marca.trim() || null,
            // Família sem marca o servidor recusa (e com razão: "Gol" existe em mais de uma marca).
            familia: marca.trim() ? familia.trim() || null : null,
            anoDe: veiculo?.ano ?? null,
            anoAte: veiculo?.ano ?? null,
            categoria: veiculo?.categoria ?? null,
            sistema: sistemaDoForm.trim() || null,
        });
    }

    return (
        <div className="flex flex-col gap-4">
            <h3 className="text-sm font-semibold text-primary">Salvar um link</h3>

            <Input
                label="Endereço"
                placeholder="Cole aqui o link da página"
                value={url}
                onChange={setUrl}
                isInvalid={!!erros.url}
                hint={erros.url ?? "Começa com http:// ou https://. O sistema guarda o endereço, nunca o arquivo."}
                isRequired
            />

            <Input
                label="Título"
                placeholder='Ex.: "Diagrama elétrico CG 160 Fan"'
                value={titulo}
                onChange={setTitulo}
                isInvalid={!!erros.titulo}
                hint={erros.titulo ?? "Como você vai reconhecer este link na próxima vez."}
                isRequired
            />

            <Select label="Tipo" options={tipoDeLinkItems} value={tipo} onChange={(valor) => setTipo(valor as TechnicalLinkKind)} />

            <div className="grid gap-4 sm:grid-cols-2">
                <Input
                    label="Marca"
                    placeholder="Em branco: serve para qualquer marca"
                    value={marca}
                    onChange={setMarca}
                    isInvalid={!!erros.marca}
                    hint={erros.marca}
                />
                <Input
                    label="Família"
                    placeholder="Em branco: serve para a marca inteira"
                    value={familia}
                    onChange={setFamilia}
                    isDisabled={!marca.trim()}
                    isInvalid={!!erros.familia}
                    hint={erros.familia}
                />
            </div>

            <Input
                label="Sistema"
                placeholder="Em branco: serve para qualquer sistema"
                value={sistemaDoForm}
                onChange={setSistemaDoForm}
                hint="Elétrica, freios, motor…"
            />

            {/* O recorte de ano em palavras, porque o campo não existe aqui: a gaveta grava o ano do
                carro da tela, e quem quiser faixa maior edita na tela de Biblioteca técnica. */}
            {veiculo?.ano ? (
                <p className="text-xs text-tertiary">
                    Vai valer para o ano {veiculo.ano}. Para uma faixa maior ({veiculo.ano - 4} a {veiculo.ano + 4}, por exemplo), edite depois em Biblioteca
                    técnica.
                </p>
            ) : null}

            <div className="grid grid-cols-2 gap-3">
                <Button color="secondary" size="lg" className="min-h-11" isDisabled={salvar.isPending} onClick={onCancelar}>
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
    );
}

// ── Apoio ──────────────────────────────────────────────────────────────────

/** "ABC-1D23 · Volkswagen Gol 2012" para o cabeçalho da gaveta. */
export function descreverVeiculo(veiculo?: VeiculoDaGaveta): ReactNode {
    if (!veiculo) return null;

    const corpo = [veiculo.marca, veiculo.familia || veiculo.modelo, veiculo.ano]
        .filter((p) => p !== null && p !== undefined && String(p).trim() !== "")
        .join(" ");

    const partes = [veiculo.placaFormatada?.trim(), corpo].filter((p): p is string => !!p && p.length > 0);
    return partes.length > 0 ? partes.join(" · ") : null;
}
