// Passo da placa no cadastro (VEI-02). Ao completar os 7 caracteres, em sequência:
// 1. procura a placa NO TENANT → já existe? mostra o card "É este" e evita duplicar;
// 2. não existe → tenta a consulta de placa; `204` (sem provedor) e erro NÃO aparecem como falha,
//    só acendem o chip "Preencher manualmente" e o fluxo segue pela cascata FIPE.
// Nada aqui pode impedir o cadastro — é um atalho, não um requisito.
import { useQuery } from "@tanstack/react-query";
import { AlertTriangle, CheckCircle } from "@untitledui/icons";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { PlateInput } from "@/components/shared/plate-input";
import { VehicleCard } from "@/components/shared/vehicle-card";
import { ApiError } from "@/lib/api";
import { type LookupDePlaca, type PorPlacaResposta, veiculosApi, veiculosKeys } from "@/lib/api/veiculos";
import { useAuth } from "@/lib/auth";
import { LOOKUP_CONFIDENCE_LABELS } from "@/lib/labels/veiculos";
import type { PlateFormat } from "@/lib/api/types";
import { isValidPlate } from "@/utils/plate";

export interface PlacaBuscaProps {
    placa: string;
    onPlacaChange: (placa: string, formato: PlateFormat) => void;
    semPlaca: boolean;
    onSemPlacaChange: (semPlaca: boolean) => void;
    /** Chamado quando a consulta de placa trouxe dados, para o formulário se preencher. */
    onLookup?: (dados: LookupDePlaca) => void;
    /** Chamado quando a placa já pertence a um veículo do tenant. */
    onExistente?: (existente: PorPlacaResposta) => void;
}

export function PlacaBusca({ placa, onPlacaChange, semPlaca, onSemPlacaChange, onLookup, onExistente }: PlacaBuscaProps) {
    const { tenant, can } = useAuth();
    const tenantId = tenant?.id ?? null;
    const placaValida = isValidPlate(placa) && !semPlaca;

    const existente = useQuery({
        queryKey: veiculosKeys.porPlaca(tenantId, placa),
        queryFn: () => veiculosApi.porPlaca(placa),
        enabled: placaValida,
        staleTime: 10_000,
    });

    const lookup = useQuery({
        queryKey: veiculosKeys.lookup(tenantId, placa),
        queryFn: () => veiculosApi.lookup(placa),
        // Só consulta provedor se o veículo NÃO existe (não gasta consulta paga à toa).
        enabled: placaValida && existente.isSuccess && !existente.data && can("veiculos.consultar_placa"),
        // Provedor fora do ar não é motivo para repetir: o caminho manual já resolve.
        retry: false,
        staleTime: 5 * 60_000,
    });

    const semProvedor = lookup.isSuccess && !lookup.data;
    const consultaFalhou = lookup.isError;
    const naoEncontrada = lookup.error instanceof ApiError && lookup.error.code === "placa_nao_encontrada";

    return (
        <div className="flex flex-col gap-4">
            <PlateInput
                value={placa}
                onChange={onPlacaChange}
                onComplete={() => existente.refetch()}
                allowNone
                isNone={semPlaca}
                onNoneChange={onSemPlacaChange}
                autoFocus
                size="lg"
                hint="Aceita os dois padrões: ABC-1234 e ABC1D23."
            />

            {/* Veículo já cadastrado: oferece abrir em vez de duplicar (VEI-02). */}
            {existente.data && (
                <div className="flex flex-col gap-2 rounded-xl bg-success-primary p-3">
                    <div className="flex items-center gap-2">
                        <CheckCircle className="size-4 text-fg-success-primary" />
                        <p className="text-sm font-semibold text-primary">É este veículo?</p>
                    </div>
                    <VehicleCard
                        vehicle={existente.data.veiculo}
                        customer={existente.data.cliente}
                        footer={
                            existente.data.osAberta
                                ? `OS #${existente.data.osAberta.numero} em aberto · ${existente.data.osAberta.statusRotulo}`
                                : existente.data.ultimaVisita
                                  ? `Última visita: ${new Date(existente.data.ultimaVisita).toLocaleDateString("pt-BR")}`
                                  : "Sem visitas registradas"
                        }
                    />
                    <div className="flex flex-col gap-2 sm:flex-row">
                        <Button size="md" className="min-h-11 flex-1" href={`/veiculos/${existente.data.veiculo.id}`}>
                            Abrir o veículo
                        </Button>
                        <Button
                            size="md"
                            color="secondary"
                            className="min-h-11 flex-1"
                            onClick={() => onExistente?.(existente.data!)}
                        >
                            Não é este, continuar
                        </Button>
                    </div>
                </div>
            )}

            {/* Dados da consulta de placa: chip de origem e botão para aplicar no formulário. */}
            {lookup.data && (
                <div className="flex flex-col gap-2 rounded-xl bg-secondary p-3">
                    <div className="flex flex-wrap items-center gap-2">
                        <Badge color="brand" size="sm" type="pill-color">
                            {LOOKUP_CONFIDENCE_LABELS[lookup.data.confidence]}
                        </Badge>
                        {lookup.data.fromCache && (
                            <Badge color="gray" size="sm" type="pill-color">
                                do cache
                            </Badge>
                        )}
                    </div>
                    <p className="text-sm font-medium text-primary">
                        {[lookup.data.brand, lookup.data.model, lookup.data.modelYear].filter(Boolean).join(" ")}
                    </p>
                    <p className="text-xs text-tertiary">
                        {[lookup.data.color, lookup.data.city && `${lookup.data.city}/${lookup.data.state}`]
                            .filter(Boolean)
                            .join(" · ")}
                    </p>
                    <Button size="md" className="min-h-11" onClick={() => onLookup?.(lookup.data!)}>
                        Usar estes dados
                    </Button>
                </div>
            )}

            {/* Sem provedor / provedor fora: aviso discreto, nunca um erro vermelho. */}
            {placaValida && existente.isSuccess && !existente.data && (semProvedor || consultaFalhou) && (
                <div className="flex items-start gap-2 rounded-lg bg-secondary p-3">
                    <AlertTriangle className="mt-0.5 size-4 shrink-0 text-fg-warning-primary" />
                    <p className="text-xs text-tertiary">
                        {naoEncontrada
                            ? "A consulta não achou esta placa. "
                            : semProvedor
                              ? "A consulta automática de placa não está configurada. "
                              : "A consulta de placa não respondeu agora. "}
                        Escolha marca, modelo e ano pela tabela FIPE no próximo passo — a prévia e a bandeira aparecem
                        do mesmo jeito.
                    </p>
                </div>
            )}
        </div>
    );
}
