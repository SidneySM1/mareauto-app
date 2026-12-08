// /veiculos/:id · Veículo (TELAS §3.17). Prévia grande + placa + FIPE + km, e abas roláveis.
// A aba "Plano preventivo" é do módulo `manutencao`: aqui fica um SLOT comentado, não um texto
// provisório escondido — quando `manutencao` entregar `PlanTable`, troca-se o conteúdo do slot.
import { type ReactNode, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft, BookOpen01, Image01, RefreshCw01, Speedometer02, Target04 } from "@untitledui/icons";
import { Link, useParams } from "react-router";
import { Badge } from "@/components/base/badges/badges";
import { ButtonGroup, ButtonGroupItem } from "@/components/base/button-group/button-group";
import { Button } from "@/components/base/buttons/button";
import { ManuaisSheet } from "@/components/features/tecnico/manuais-sheet";
import { RegistrarKmSheet } from "@/components/features/veiculos/registrar-km-sheet";
import { EmptyState } from "@/components/shared/empty-state";
import { ErrorState } from "@/components/shared/error-state";
import { PlateBadge } from "@/components/shared/plate-badge";
import { SkeletonCard } from "@/components/shared/skeleton-card";
import { VehiclePreview } from "@/components/shared/vehicle-preview";
import { ApiError, errorMessage } from "@/lib/api";
import { type FotoDoCarro, type KmDoHistorico, type PreviaDoModelo, type VeiculoFicha, veiculosApi, veiculosKeys } from "@/lib/api/veiculos";
import { useAuth } from "@/lib/auth";
import { kmPorSemana } from "@/lib/labels/base";
import {
    FUEL_TYPE_LABELS,
    MILEAGE_SOURCE_LABELS,
    TRANSMISSION_LABELS,
    VEHICLE_CATEGORY_LABELS,
    VEHICLE_STATUS_COLORS,
    VEHICLE_STATUS_LABELS,
} from "@/lib/labels/veiculos";
import { notify } from "@/lib/notify";
import { cx } from "@/utils/cx";
import { formatKm } from "@/utils/km";

type Aba = "plano" | "historico" | "dados" | "radar";

const ABAS: { id: Aba; label: string }[] = [
    { id: "plano", label: "Plano preventivo" },
    { id: "historico", label: "Histórico de km" },
    { id: "dados", label: "Dados técnicos" },
    { id: "radar", label: "Radar" },
];

export default function VeiculoFichaPage() {
    const { id = "" } = useParams();
    const { tenant, can } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();

    const [aba, setAba] = useState<Aba>("plano");
    const [kmAberto, setKmAberto] = useState(false);
    const [manuaisAberto, setManuaisAberto] = useState(false);

    const ficha = useQuery({
        queryKey: veiculosKeys.ficha(tenantId, id),
        queryFn: () => veiculosApi.ficha(id),
        enabled: !!id,
    });

    const atualizarFipe = useMutation({
        mutationFn: () => veiculosApi.atualizarFipe(id),
        onSuccess: (r) => {
            queryClient.invalidateQueries({ queryKey: veiculosKeys.ficha(tenantId, id) });
            notify.success(r.valor ? `FIPE atualizada: ${moeda(r.valor)}` : "FIPE atualizada", r.mesReferencia ? `Referência ${r.mesReferencia}` : undefined);
        },
        onError: (e) => {
            if (e instanceof ApiError && e.code === "fipe_sem_codigos") {
                notify.warning("Sem códigos da FIPE", "Edite o veículo e escolha marca, modelo e ano pela FIPE.");
                return;
            }
            notify.warning("Não deu para atualizar a FIPE", errorMessage(e));
        },
    });

    const trocarImagem = useMutation({
        mutationFn: (arquivo: File) => veiculosApi.trocarImagem(id, arquivo),
        onSuccess: () => {
            queryClient.invalidateQueries({ queryKey: veiculosKeys.ficha(tenantId, id) });
            notify.success("Imagem do veículo atualizada");
        },
        onError: (e) => notify.warning("Não deu para trocar a imagem", errorMessage(e)),
    });

    const alterarRadar = useMutation({
        mutationFn: (excluido: boolean) => veiculosApi.alterarRadar(id, excluido, excluido ? "Pedido do cliente / decisão da oficina" : undefined),
        onSuccess: (r) => {
            queryClient.invalidateQueries({ queryKey: veiculosKeys.ficha(tenantId, id) });
            notify.success(r.radarExcluido ? "Veículo fora do Radar" : "Veículo volta a ser sugerido no Radar");
        },
        onError: (e) => notify.warning("Não deu para mudar o Radar", errorMessage(e)),
    });

    if (ficha.isLoading) {
        return (
            <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
                <SkeletonCard media="top" lines={3} chips={2} buttons={2} />
                <SkeletonCard lines={4} />
            </div>
        );
    }

    if (ficha.isError || !ficha.data) {
        return (
            <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
                <ErrorState error={ficha.error} onRetry={() => ficha.refetch()} isRetrying={ficha.isFetching} />
            </div>
        );
    }

    const { veiculo, cliente, tecnicos, fipe, km, mediaDiariaKm, osAberta, previa, status, imagemPropria, fotoUrl, fotos } = ficha.data;
    const podeEditar = can("veiculos.editar");

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-3">
                <Button size="sm" color="link-gray" iconLeading={ArrowLeft} href="/veiculos" className="self-start">
                    Veículos
                </Button>

                <div className="flex flex-col gap-4 lg:flex-row lg:items-start lg:justify-between">
                    <div className="flex flex-col gap-2">
                        <div className="flex flex-wrap items-center gap-2">
                            <PlateBadge plate={veiculo.placa} format={veiculo.formatoPlaca} size="lg" />
                            <Badge color={VEHICLE_STATUS_COLORS[status]} size="sm" type="pill-color">
                                {VEHICLE_STATUS_LABELS[status]}
                            </Badge>
                            {ficha.data.radarExcluido && (
                                <Badge color="gray" size="sm" type="pill-color">
                                    Fora do Radar
                                </Badge>
                            )}
                        </div>
                        <h1 className="text-display-xs font-semibold text-primary">
                            {veiculo.marca} {veiculo.familia || veiculo.modelo}
                            {veiculo.anoModelo ? ` ${veiculo.anoModelo}` : ""}
                        </h1>
                        <p className="text-md text-tertiary">
                            {[veiculo.modelo, cliente?.nome, VEHICLE_CATEGORY_LABELS[tecnicos.categoria]].filter(Boolean).join(" · ")}
                        </p>
                        {cliente?.id && (
                            <Link to={`/clientes/${cliente.id}`} className="min-h-11 content-center text-sm font-semibold text-brand-secondary">
                                Ver o cliente
                            </Link>
                        )}
                    </div>

                    <div className="flex flex-wrap gap-2">
                        {can("os.criar") && (
                            <Button size="md" className="min-h-11" href={`/os/nova?veiculoId=${veiculo.id}`}>
                                Nova entrada
                            </Button>
                        )}
                        {can("agenda.editar") && (
                            <Button size="md" color="secondary" className="min-h-11" href={`/agenda?veiculoId=${veiculo.id}`}>
                                Agendar
                            </Button>
                        )}
                        {podeEditar && (
                            <Button size="md" color="secondary" className="min-h-11" iconLeading={Speedometer02} onClick={() => setKmAberto(true)}>
                                Registrar km
                            </Button>
                        )}
                        {/* Biblioteca técnica (API §26): a gaveta abre com ESTE carro resolvido, sem
                            ninguém digitar marca, família e ano de novo. `tecnico.ver` é de toda a
                            oficina — o mecânico consulta; quem edita o acervo é outra permissão. */}
                        {can("tecnico.ver") && (
                            <Button size="md" color="secondary" className="min-h-11" iconLeading={BookOpen01} onClick={() => setManuaisAberto(true)}>
                                Manuais e diagramas
                            </Button>
                        )}
                    </div>
                </div>
            </header>

            {osAberta && (
                <Link
                    to={`/os/${osAberta.id}`}
                    className="flex min-h-11 items-center justify-between gap-3 rounded-xl bg-brand-primary px-4 py-3 text-sm font-medium text-brand-secondary"
                >
                    <span>
                        OS #{osAberta.numero} em aberto · {osAberta.statusRotulo}
                    </span>
                    <span aria-hidden="true">→</span>
                </Link>
            )}

            <div className="grid gap-6 lg:grid-cols-[320px_1fr]">
                {/* Coluna da esquerda: foto, FIPE e km. No celular vem primeiro, como pede TELAS §3.17. */}
                <aside className="flex flex-col gap-4">
                    <RetratoDoCarro
                        veiculo={veiculo}
                        fotoUrl={fotoUrl}
                        fotos={fotos}
                        previa={previa}
                        imagemPropria={imagemPropria}
                        podeEditar={podeEditar}
                        enviando={trocarImagem.isPending}
                        onTrocar={(arquivo) => trocarImagem.mutate(arquivo)}
                    />

                    <Cartao titulo="Quilometragem">
                        <p className="text-display-xs font-semibold text-primary tabular-nums">{formatKm(veiculo.kmAtual)}</p>
                        <p className="text-sm text-tertiary">
                            {mediaDiariaKm !== null
                                ? `Roda uns ${kmPorSemana(mediaDiariaKm)} km por semana`
                                : "Sem média ainda (precisa de dois registros com 30 dias de diferença)"}
                        </p>
                        <EvolucaoDeKm registros={km} />
                    </Cartao>

                    <Cartao titulo="Tabela FIPE">
                        {fipe?.valor ? (
                            <>
                                <p className="text-lg font-semibold text-primary">{moeda(fipe.valor)}</p>
                                <p className="text-sm text-tertiary">{[fipe.codigo, fipe.mesReferencia].filter(Boolean).join(" · ") || "Sem referência"}</p>
                            </>
                        ) : (
                            <p className="text-sm text-tertiary">Sem valor FIPE neste veículo.</p>
                        )}
                        {podeEditar && (
                            <Button
                                size="sm"
                                color="secondary"
                                className="min-h-11 self-start"
                                iconLeading={RefreshCw01}
                                isDisabled={!fipe?.marcaCodigo}
                                isLoading={atualizarFipe.isPending}
                                onClick={() => atualizarFipe.mutate()}
                                // Sem códigos salvos o backend responde 409 fipe_sem_codigos: o botão já nasce
                                // desabilitado, com o motivo em `title` (vale como tooltip nativo).
                                title={!fipe?.marcaCodigo ? "Escolha marca, modelo e ano pela FIPE para poder atualizar." : undefined}
                            >
                                Atualizar FIPE
                            </Button>
                        )}
                    </Cartao>

                    {podeEditar && (
                        <Cartao titulo="Radar">
                            <p className="text-sm text-tertiary">
                                {ficha.data.radarExcluido
                                    ? (ficha.data.radarExcluidoMotivo ?? "Este veículo não entra nas sugestões.")
                                    : "Este veículo entra nas sugestões do Radar."}
                            </p>
                            <Button
                                size="sm"
                                color="secondary"
                                className="min-h-11 self-start"
                                iconLeading={Target04}
                                isLoading={alterarRadar.isPending}
                                onClick={() => alterarRadar.mutate(!ficha.data.radarExcluido)}
                            >
                                {ficha.data.radarExcluido ? "Voltar a sugerir" : "Não sugerir no Radar"}
                            </Button>
                        </Cartao>
                    )}
                </aside>

                {/* Coluna da direita: abas. */}
                <section className="flex min-w-0 flex-col gap-4">
                    <div className="-mx-4 overflow-x-auto px-4 lg:mx-0 lg:px-0">
                        <ButtonGroup
                            selectionMode="single"
                            disallowEmptySelection
                            selectedKeys={[aba]}
                            onSelectionChange={(k) => {
                                const escolhida = [...k][0];
                                if (escolhida) setAba(String(escolhida) as Aba);
                            }}
                        >
                            {ABAS.map((a) => (
                                <ButtonGroupItem key={a.id} id={a.id}>
                                    {a.label}
                                </ButtonGroupItem>
                            ))}
                        </ButtonGroup>
                    </div>

                    {aba === "plano" && <SlotPlanoPreventivo />}

                    {aba === "historico" && <HistoricoDeKm registros={km} />}

                    {aba === "dados" && (
                        <Cartao titulo="Dados técnicos">
                            <dl className="grid gap-x-6 gap-y-3 sm:grid-cols-2">
                                <Dado rotulo="Modelo (completo)" valor={veiculo.modelo} />
                                <Dado rotulo="Nome curto" valor={veiculo.familia} />
                                <Dado rotulo="Versão" valor={tecnicos.versao} />
                                <Dado rotulo="Categoria" valor={VEHICLE_CATEGORY_LABELS[tecnicos.categoria]} />
                                <Dado rotulo="Ano modelo / fabricação" valor={[tecnicos.anoModelo, tecnicos.anoFabricacao].filter(Boolean).join(" / ")} />
                                <Dado rotulo="Cor" valor={veiculo.cor} />
                                <Dado rotulo="Combustível" valor={FUEL_TYPE_LABELS[tecnicos.combustivel]} />
                                <Dado rotulo="Câmbio" valor={tecnicos.cambio ? TRANSMISSION_LABELS[tecnicos.cambio] : null} />
                                <Dado rotulo="Motor" valor={tecnicos.motor} />
                                <Dado
                                    rotulo="Correia dentada"
                                    valor={tecnicos.temCorreiaDentada === null ? "Não informado" : tecnicos.temCorreiaDentada ? "Tem" : "Não tem"}
                                />
                                <Dado rotulo="Chassi (VIN)" valor={tecnicos.chassi} mono />
                                <Dado rotulo="RENAVAM" valor={tecnicos.renavam} mono />
                            </dl>
                            {ficha.data.observacoes && (
                                <div className="flex flex-col gap-1 border-t border-secondary pt-3">
                                    <span className="text-xs font-medium text-quaternary">Observações</span>
                                    <p className="text-sm text-secondary">{ficha.data.observacoes}</p>
                                </div>
                            )}
                        </Cartao>
                    )}

                    {aba === "radar" && (
                        <EmptyState
                            compact
                            icon={Target04}
                            title="Sugestões do Radar"
                            description="A lista de sugestões e matches deste veículo aparece aqui quando o módulo Radar estiver ligado."
                        />
                    )}
                </section>
            </div>

            <RegistrarKmSheet open={kmAberto} onClose={() => setKmAberto(false)} veiculoId={id} kmAtual={veiculo.kmAtual} placa={veiculo.placaFormatada} />

            {/* ATENÇÃO ao nome do campo: a prop é `ano`, e o `VeiculoResumo` traz `anoModelo`. A
                categoria vem de `tecnicos`, que é onde a ficha a guarda. */}
            <ManuaisSheet
                isOpen={manuaisAberto}
                onClose={() => setManuaisAberto(false)}
                veiculoId={veiculo.id}
                veiculo={{
                    marca: veiculo.marca,
                    familia: veiculo.familia,
                    modelo: veiculo.modelo,
                    ano: veiculo.anoModelo,
                    categoria: tecnicos.categoria,
                    placaFormatada: veiculo.placaFormatada,
                }}
            />
        </div>
    );
}

/**
 * SLOT do módulo `manutencao` (PLANO §3.10). A aba "Plano preventivo" é dele: tabela tipo × intervalo
 * × última × próxima × status, com "editar intervalo" e "Registrar feito fora".
 *
 * INTEGRAÇÃO: substituir o conteúdo deste componente por `<PlanTable vehicleId={id} />` de
 * `@/components/features/manutencao/plan-table` quando o módulo entregar. Não importar aqui antes
 * disso: `veiculos` não pode depender de `manutencao` para tipar (PLANO §3).
 */
function SlotPlanoPreventivo() {
    return (
        <EmptyState
            compact
            title="Plano preventivo"
            description="O plano de manutenção deste veículo (tipo, intervalo, última e próxima execução) é montado pelo módulo Manutenção preventiva."
        />
    );
}

function HistoricoDeKm({ registros }: { registros: KmDoHistorico[] }) {
    if (registros.length === 0) {
        return (
            <EmptyState
                compact
                icon={Speedometer02}
                title="Sem registros de quilometragem"
                description="O km entra no check-in, na entrega ou pelo botão “Registrar km”."
            />
        );
    }

    return (
        <Cartao titulo="Histórico de quilometragem">
            <ol className="flex flex-col gap-3">
                {registros.map((r) => (
                    <li key={r.id} className="flex items-start justify-between gap-3 border-b border-secondary pb-3 last:border-b-0 last:pb-0">
                        <div className="flex flex-col gap-0.5">
                            <span className="text-sm font-semibold text-primary tabular-nums">{formatKm(r.km)}</span>
                            <span className="text-xs text-tertiary">
                                {new Date(r.em).toLocaleString("pt-BR", { dateStyle: "short", timeStyle: "short" })} ·{" "}
                                {MILEAGE_SOURCE_LABELS[r.origem] ?? r.origemRotulo}
                            </span>
                            {r.correcao && r.motivoCorrecao && <span className="text-xs text-warning-primary">{r.motivoCorrecao}</span>}
                        </div>
                        {r.correcao && (
                            <Badge color="warning" size="sm" type="pill-color">
                                Correção
                            </Badge>
                        )}
                    </li>
                ))}
            </ol>
        </Cartao>
    );
}

/** Evolução do km em barras simples — sem biblioteca de gráfico, lê bem em 390px. */
function EvolucaoDeKm({ registros }: { registros: KmDoHistorico[] }) {
    const pontos = registros
        .filter((r) => !r.correcao)
        .slice(0, 8)
        .reverse();
    if (pontos.length < 2) return null;

    const maior = Math.max(...pontos.map((p) => p.km));
    const menor = Math.min(...pontos.map((p) => p.km));
    const faixa = Math.max(1, maior - menor);

    return (
        <div className="flex h-12 items-end gap-1" aria-hidden="true">
            {pontos.map((p) => (
                <div
                    key={p.id}
                    title={`${formatKm(p.km)} em ${new Date(p.em).toLocaleDateString("pt-BR")}`}
                    style={{ height: `${20 + ((p.km - menor) / faixa) * 80}%` }}
                    className="flex-1 rounded-sm bg-brand-solid/60"
                />
            ))}
        </div>
    );
}

/**
 * A coluna da foto: retrato grande + a faixa de fotos de entrada (VEI-09).
 *
 * Componente separado porque a faixa guarda ESTADO (qual foto está no retrato) e a página tem
 * saídas antecipadas antes da ficha carregar — hook depois de `return` é erro de render.
 *
 * O retrato segue a precedência do backend (trocada à mão > foto da última entrada > modelo), e a
 * legenda DIZ qual é: ver um carro de outra cor e não saber se é o carro ou o catálogo é
 * exatamente a confusão que esta tela existe para não ter.
 */
function RetratoDoCarro({
    veiculo,
    fotoUrl,
    fotos,
    previa,
    imagemPropria,
    podeEditar,
    enviando,
    onTrocar,
}: {
    veiculo: VeiculoFicha["veiculo"];
    fotoUrl: string | null;
    fotos: FotoDoCarro[];
    previa: PreviaDoModelo | null;
    imagemPropria: boolean;
    podeEditar: boolean;
    enviando: boolean;
    onTrocar: (arquivo: File) => void;
}) {
    const [escolhida, setEscolhida] = useState<FotoDoCarro | null>(null);
    const emFoco = escolhida?.url ?? fotoUrl ?? veiculo.imagemUrl;
    const daEntrada = escolhida ?? fotos.find((f) => f.url === fotoUrl) ?? null;

    const legenda = imagemPropria
        ? "Imagem enviada pela oficina"
        : daEntrada
          ? legendaDaFoto(daEntrada)
          : previa
            ? `Foto: ${previa.source === "wikipedia" ? "Wikipedia" : previa.source}${previa.title ? ` · ${previa.title}` : ""}`
            : "Sem foto do modelo — mostrando a silhueta";

    return (
        <div className="flex flex-col gap-2">
            <VehiclePreview
                brand={veiculo.marca}
                modelFamily={veiculo.familia}
                year={veiculo.anoModelo}
                imageUrl={emFoco}
                logoUrl={veiculo.logoUrl}
                category={veiculo.categoria}
                size="xl"
                caption={legenda}
            />

            {fotos.length > 0 && (
                <ul className="flex gap-1.5 overflow-x-auto pb-1">
                    {fotos.map((foto) => {
                        const ativa = foto.url === emFoco;
                        return (
                            <li key={foto.id}>
                                <button
                                    type="button"
                                    onClick={() => setEscolhida(ativa ? null : foto)}
                                    aria-pressed={ativa}
                                    title={legendaDaFoto(foto)}
                                    className={cx(
                                        "block size-14 shrink-0 overflow-hidden rounded-lg ring-1 ring-secondary outline-focus-ring ring-inset focus-visible:outline-2",
                                        ativa && "ring-2 ring-brand",
                                    )}
                                >
                                    <img
                                        src={foto.url}
                                        alt={foto.anguloRotulo ?? "Foto do veículo"}
                                        loading="lazy"
                                        decoding="async"
                                        className="size-full object-cover"
                                    />
                                </button>
                            </li>
                        );
                    })}
                </ul>
            )}

            {podeEditar && (
                <label className="inline-flex min-h-11 cursor-pointer items-center gap-2 self-start text-sm font-semibold text-brand-secondary">
                    <Image01 className="size-4" />
                    {enviando ? "Enviando…" : "Trocar imagem"}
                    <input
                        type="file"
                        accept="image/*"
                        className="sr-only"
                        onChange={(e) => {
                            const arquivo = e.target.files?.[0];
                            if (arquivo) onTrocar(arquivo);
                            e.target.value = "";
                        }}
                    />
                </label>
            )}
        </div>
    );
}

/** "Entrada #1180 · 12/11/2026 · dianteira direita" — de onde a foto veio, em uma linha. */
function legendaDaFoto(foto: FotoDoCarro) {
    const data = new Date(foto.tiradaEm).toLocaleDateString("pt-BR");
    return [foto.osNumero ? `Entrada #${foto.osNumero}` : "Foto da oficina", data, foto.anguloRotulo?.toLowerCase()].filter(Boolean).join(" · ");
}

function Cartao({ titulo, children }: { titulo: string; children: ReactNode }) {
    return (
        <div className="flex flex-col gap-2 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset">
            <h2 className="text-sm font-semibold text-primary">{titulo}</h2>
            {children}
        </div>
    );
}

function Dado({ rotulo, valor, mono }: { rotulo: string; valor?: string | number | null; mono?: boolean }) {
    return (
        <div className="flex flex-col gap-0.5">
            <dt className="text-xs font-medium text-quaternary">{rotulo}</dt>
            <dd className={mono ? "font-mono text-sm text-secondary" : "text-sm text-secondary"}>
                {valor === null || valor === undefined || valor === "" ? "—" : valor}
            </dd>
        </div>
    );
}

const moeda = (v: number) => v.toLocaleString("pt-BR", { style: "currency", currency: "BRL" });
