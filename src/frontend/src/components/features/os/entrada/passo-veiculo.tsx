// Passo 1 da Nova entrada: placa e veículo (TELAS §3.5).
// Caminho rápido: digita a placa → se o veículo já existe, "É este" pula direto para a queixa com o
// cliente dele. Caminho novo: consulta de placa (atalho silencioso) → cascata FIPE com prévia e
// bandeira → cor. Nada aqui pode travar a entrada: FIPE fora do ar → marca e modelo em texto livre.
import { useEffect, useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, CheckCircle } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { ChipGroup } from "@/components/shared/chip-group";
import { PlateInput } from "@/components/shared/plate-input";
import { VehicleCard } from "@/components/shared/vehicle-card";
import { VehicleComboBox } from "@/components/shared/vehicle-combo-box";
import { VehiclePreview } from "@/components/shared/vehicle-preview";
import { ApiError } from "@/lib/api";
import { type LookupDePlaca, type PorPlacaResposta, veiculosApi, veiculosKeys } from "@/lib/api/veiculos";
import { useAuth } from "@/lib/auth";
import { isValidPlate } from "@/utils/plate";
import { type EntradaEstado, marcaModelo } from "./estado";

/** 10 cores + "Outra" (TELAS §3.5). Nome como a oficina escreve na OS. */
const CORES = ["Branco", "Prata", "Preto", "Cinza", "Vermelho", "Azul", "Marrom", "Bege", "Verde", "Amarelo"];

export interface PassoVeiculoProps {
    estado: EntradaEstado;
    aplicar: (patch: Partial<EntradaEstado>) => void;
    /** "É este" com cliente conhecido → pula o passo 2. */
    onVeiculoExistente: (dados: PorPlacaResposta) => void;
}

export function PassoVeiculo({ estado, aplicar, onVeiculoExistente }: PassoVeiculoProps) {
    const { tenant, can } = useAuth();
    const tenantId = tenant?.id ?? null;
    const [outraCor, setOutraCor] = useState(false);
    const [recusouExistente, setRecusouExistente] = useState(false);

    const placaValida = !estado.semPlaca && isValidPlate(estado.placa);

    const existente = useQuery({
        queryKey: veiculosKeys.porPlaca(tenantId, estado.placa),
        queryFn: () => veiculosApi.porPlaca(estado.placa),
        enabled: placaValida && !estado.veiculoId,
        staleTime: 10_000,
    });

    // Consulta de placa só quando o veículo não existe: não gasta consulta paga à toa.
    const lookup = useQuery({
        queryKey: veiculosKeys.lookup(tenantId, estado.placa),
        queryFn: () => veiculosApi.lookup(estado.placa),
        enabled: placaValida && existente.isSuccess && !existente.data && can("veiculos.consultar_placa"),
        retry: false,
        staleTime: 5 * 60_000,
    });

    const achado = existente.data && !recusouExistente ? existente.data : null;

    // Dados da placa entram sozinhos no texto livre: o recepcionista confere e segue.
    useEffect(() => {
        if (!lookup.data) return;
        aplicar({
            marcaLivre: lookup.data.brand ?? estado.marcaLivre,
            modeloLivre: lookup.data.model ?? estado.modeloLivre,
            familia: lookup.data.modelFamily ?? estado.familia,
            cor: lookup.data.color ?? estado.cor,
        });
        // `aplicar` é estável (useCallback na página) — depender só do dado evita laço.
        // eslint-disable-next-line react-hooks/exhaustive-deps
    }, [lookup.data]);

    const { marca, familia } = marcaModelo(estado);
    const semProvedor = lookup.isSuccess && !lookup.data;
    const naoEncontrada = lookup.error instanceof ApiError && lookup.error.code === "placa_nao_encontrada";

    // Veículo já escolhido ("É este" ou vindo de ?os=/?garantia=): só confirma, não refaz nada.
    if (estado.veiculoId && estado.veiculoResumo) {
        return (
            <div className="flex flex-col gap-4">
                <VehicleCard
                    vehicle={estado.veiculoResumo}
                    badge={
                        <Badge color="success" size="sm">
                            Já cadastrado
                        </Badge>
                    }
                />
                <Button
                    size="lg"
                    color="link-gray"
                    className="self-start"
                    onClick={() => {
                        setRecusouExistente(true);
                        aplicar({ veiculoId: null, veiculoResumo: null });
                    }}
                >
                    Não é este veículo
                </Button>
            </div>
        );
    }

    return (
        <div className="flex flex-col gap-5">
            <PlateInput
                value={estado.placa}
                onChange={(normalizada) => {
                    aplicar({ placa: normalizada });
                    setRecusouExistente(false);
                }}
                allowNone
                isNone={estado.semPlaca}
                onNoneChange={(semPlaca) => aplicar({ semPlaca })}
                autoFocus
                size="lg"
                label="Placa"
                hint="Aceita ABC-1234 e ABC1D23. Sem placa? Use o atalho abaixo."
            />

            {/* Veículo já cadastrado: o caminho de 10 segundos. */}
            {achado && (
                <div className="flex flex-col gap-3 rounded-xl bg-success-primary p-3">
                    <div className="flex items-center gap-2">
                        <CheckCircle className="size-4 shrink-0 text-fg-success-primary" />
                        <p className="text-sm font-semibold text-primary">É este veículo?</p>
                    </div>
                    <VehicleCard
                        vehicle={achado.veiculo}
                        customer={achado.cliente}
                        footer={achado.ultimaVisita ? `Última visita: ${new Date(achado.ultimaVisita).toLocaleDateString("pt-BR")}` : "Primeira vez na oficina"}
                    />

                    {achado.osAberta && (
                        <div className="flex flex-col gap-2 rounded-lg bg-warning-primary p-3">
                            <p className="flex items-start gap-2 text-sm text-warning-primary">
                                <AlertTriangle className="mt-0.5 size-4 shrink-0" />
                                Já existe a OS #{achado.osAberta.numero} em {achado.osAberta.statusRotulo.toLowerCase()} para esta placa.
                            </p>
                            <Button size="md" color="secondary" className="min-h-11 self-start" href={`/os/${achado.osAberta.id}`}>
                                Abrir OS #{achado.osAberta.numero}
                            </Button>
                        </div>
                    )}

                    <div className="flex flex-col gap-2 sm:flex-row">
                        <Button size="lg" className="min-h-12 flex-1" onClick={() => onVeiculoExistente(achado)}>
                            É este
                        </Button>
                        <Button size="lg" color="secondary" className="min-h-12 flex-1" onClick={() => setRecusouExistente(true)}>
                            Outro dono
                        </Button>
                    </div>
                </div>
            )}

            {/* Veículo novo: cascata FIPE (prévia e bandeira aparecem durante a escolha). */}
            {(!achado || recusouExistente) && (
                <>
                    {lookup.data && <ChipDaPlaca dados={lookup.data} />}
                    {placaValida && existente.isSuccess && !existente.data && (semProvedor || lookup.isError) && (
                        <p className="flex items-start gap-2 rounded-lg bg-secondary p-3 text-xs text-tertiary">
                            <AlertTriangle className="mt-0.5 size-4 shrink-0 text-fg-warning-primary" />
                            {naoEncontrada
                                ? "A consulta não achou esta placa."
                                : semProvedor
                                  ? "A consulta automática de placa não está configurada."
                                  : "A consulta de placa não respondeu agora."}{" "}
                            Escolha o modelo abaixo — leva uns segundos.
                        </p>
                    )}

                    <VehicleComboBox
                        category={estado.categoria}
                        onCategoryChange={(categoria) => aplicar({ categoria })}
                        value={estado.fipeCodigos}
                        onValueChange={(fipeCodigos) => aplicar({ fipeCodigos })}
                        onChange={(fipe) => aplicar({ fipe, familia: fipe?.modelFamily ?? estado.familia })}
                        showPreview={false}
                    />

                    {/* A prévia aparece SEMPRE, e não só depois de haver marca: sem nada escolhido ela
                        mostra a silhueta da categoria, que dá ao passo um ponto de referência visual
                        (pedido do dono) e já muda quando ele troca carro/moto. Antes o passo começava
                        só com campos, e a foto surgia do nada no meio do caminho. */}
                    <VehiclePreview
                        brand={marca}
                        modelFamily={familia}
                        year={estado.fipe?.modelYear ?? null}
                        imageUrl={estado.fipe?.imagemUrl ?? null}
                        logoUrl={estado.fipe?.logoUrl ?? null}
                        category={estado.categoria}
                        size="lg"
                        caption={
                            estado.fipe?.price
                                ? `FIPE ${estado.fipe.price.toLocaleString("pt-BR", { style: "currency", currency: "BRL" })} · ${estado.fipe.referenceMonth ?? ""}`
                                : null
                        }
                    />

                    <div className="flex flex-col gap-2">
                        {/* Cor QUEBRA em linhas em vez de rolar na horizontal (o `scroll` do ChipGroup
                            saiu daqui): são 11 chips e, numa fila rolável de 390 px, as últimas cores
                            ficavam escondidas atrás da borda — e ninguém rola um campo que parece
                            terminado. Duas ou três linhas mostram tudo de uma vez.
                            "Tipo de veículo" segue rolando porque são 6 e cabem na primeira tela. */}
                        <span className="text-sm font-medium text-secondary">Cor</span>
                        <ChipGroup
                            aria-label="Cor do veículo"
                            options={[...CORES.map((c) => ({ id: c, label: c })), { id: "__outra", label: "Outra" }]}
                            value={outraCor ? "__outra" : CORES.includes(estado.cor) ? estado.cor : null}
                            onChange={(id) => {
                                if (id === "__outra") {
                                    setOutraCor(true);
                                    aplicar({ cor: "" });
                                } else {
                                    setOutraCor(false);
                                    aplicar({ cor: id ?? "" });
                                }
                            }}
                            allowEmpty
                        />
                        {outraCor && (
                            <Input
                                label="Qual cor?"
                                placeholder="Ex.: Grafite, Vinho, Champagne"
                                size="md"
                                value={estado.cor}
                                maxLength={30}
                                autoFocus
                                onChange={(v: string) => aplicar({ cor: v })}
                            />
                        )}
                    </div>

                    {/* Caminho manual sempre visível: ninguém fica preso quando a FIPE não tem o carro. */}
                    <details className="rounded-lg bg-secondary p-3" open={!!estado.marcaLivre && !estado.fipe}>
                        <summary className="min-h-11 cursor-pointer content-center text-sm font-semibold text-brand-secondary">
                            Não achei o modelo — digitar marca e modelo
                        </summary>
                        <div className="mt-3 grid gap-3 sm:grid-cols-2">
                            <Input
                                label="Marca"
                                placeholder="Ex.: Honda"
                                size="md"
                                value={estado.marcaLivre}
                                onChange={(v: string) => aplicar({ marcaLivre: v })}
                            />
                            <Input
                                label="Modelo"
                                placeholder="Ex.: Civic LXL 1.8"
                                size="md"
                                value={estado.modeloLivre}
                                onChange={(v: string) => aplicar({ modeloLivre: v })}
                            />
                            <Input
                                label="Nome curto (aparece nos cards)"
                                placeholder="Ex.: Civic"
                                size="md"
                                maxLength={40}
                                value={estado.familia}
                                onChange={(v: string) => aplicar({ familia: v })}
                            />
                        </div>
                    </details>
                </>
            )}
        </div>
    );
}

function ChipDaPlaca({ dados }: { dados: LookupDePlaca }) {
    return (
        <div className="flex flex-wrap items-center gap-2 rounded-lg bg-brand-primary px-3 py-2">
            <Badge color="brand" size="sm" type="pill-color">
                Dados da placa
            </Badge>
            <span className="text-sm text-primary">{[dados.brand, dados.model, dados.modelYear].filter(Boolean).join(" ")}</span>
        </div>
    );
}
