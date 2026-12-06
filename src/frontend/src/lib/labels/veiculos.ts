// Rótulos pt-BR do módulo `veiculos` (CONTEXTO §6; DOMINIO §7). Espelha `Rotulos.Veiculos.cs` no
// backend. O integrador re-exporta daqui em `src/lib/labels.ts`.
import type { FuelType, MileageSource, PlateFormat, Transmission, VehicleCategory, VehicleStatus } from "@/lib/api/types";

export const VEHICLE_CATEGORY_LABELS: Record<VehicleCategory, string> = {
    Car: "Carro",
    Pickup: "Picape",
    Suv: "SUV",
    Motorcycle: "Moto",
    LightUtility: "Utilitário leve",
    Van: "Van",
};

/** Ordem dos chips de categoria no wizard: o que mais entra na oficina primeiro. */
export const VEHICLE_CATEGORY_ORDER: VehicleCategory[] = ["Car", "Suv", "Pickup", "Motorcycle", "LightUtility", "Van"];

export const PLATE_FORMAT_LABELS: Record<PlateFormat, string> = {
    Mercosul: "Mercosul",
    Old: "Antiga",
    Foreign: "Estrangeira",
    None: "Sem placa",
};

export const FUEL_TYPE_LABELS: Record<FuelType, string> = {
    Gasoline: "Gasolina",
    Ethanol: "Etanol",
    Flex: "Flex",
    Diesel: "Diesel",
    Cng: "GNV",
    Hybrid: "Híbrido",
    Electric: "Elétrico",
    Other: "Outro",
};

export const TRANSMISSION_LABELS: Record<Transmission, string> = {
    Manual: "Manual",
    Automatic: "Automático",
    Cvt: "CVT",
    Automated: "Automatizado",
};

export const VEHICLE_STATUS_LABELS: Record<VehicleStatus, string> = {
    Active: "Ativo",
    Sold: "Vendido",
    Wrecked: "Sinistrado",
    Inactive: "Inativo",
};

/** Cor do badge por situação (só tokens do `Badge` da Untitled UI). */
export const VEHICLE_STATUS_COLORS: Record<VehicleStatus, "success" | "gray" | "error" | "warning"> = {
    Active: "success",
    Sold: "gray",
    Wrecked: "error",
    Inactive: "warning",
};

export const MILEAGE_SOURCE_LABELS: Record<MileageSource, string> = {
    CheckIn: "Entrada",
    Delivery: "Entrega",
    Manual: "Manual",
    Customer: "Cliente",
    Import: "Importação",
    Radar: "Radar",
};

/** Motivos de correção de km (VEI-06): chips prontos, para a pessoa não ter que escrever. */
export const MOTIVOS_DE_CORRECAO_DE_KM = ["Odômetro trocado", "Erro no registro anterior", "Erro de digitação", "Outro"] as const;

/** Confiança do resultado da consulta de placa (INTEGRACOES §3). */
export const LOOKUP_CONFIDENCE_LABELS: Record<"High" | "Medium" | "Low", string> = {
    High: "Dados da placa",
    Medium: "Dados da placa (modelo aproximado)",
    Low: "Dados parciais da placa",
};

/** Items `{id,label}` para Select/ChipGroup (CONTEXTO §5.2). */
export const categoriaItems = VEHICLE_CATEGORY_ORDER.map((id) => ({ id, label: VEHICLE_CATEGORY_LABELS[id] }));
export const combustivelItems = (Object.keys(FUEL_TYPE_LABELS) as FuelType[]).map((id) => ({ id, label: FUEL_TYPE_LABELS[id] }));
export const cambioItems = (Object.keys(TRANSMISSION_LABELS) as Transmission[]).map((id) => ({ id, label: TRANSMISSION_LABELS[id] }));
export const statusDoVeiculoItems = (Object.keys(VEHICLE_STATUS_LABELS) as VehicleStatus[]).map((id) => ({
    id,
    label: VEHICLE_STATUS_LABELS[id],
}));
