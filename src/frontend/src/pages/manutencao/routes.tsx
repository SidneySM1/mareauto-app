// Rotas e itens de menu do módulo manutenção (PLANO §3). Propositalmente VAZIOS: o plano preventivo
// não tem página própria (TELAS não lista nenhuma) — ele aparece como aba da ficha do veículo
// (§3.17) e como aba das Configurações (§3.29), através dos componentes que este módulo exporta:
//
//   import { PlanTable } from "@/components/features/manutencao/plan-table";                    // aba Plano preventivo
//   import { DeclareRecordSheet } from "@/components/features/manutencao/declare-record-sheet";  // "Registrar feito fora"
//   import { MaintenanceTypesPanel } from "@/components/features/manutencao/maintenance-types-panel"; // Configurações › Manutenção
//
// O arquivo existe para o integrador poder importar daqui sem caso especial, e para o dia em que o
// módulo ganhar uma tela própria (ex.: "Manutenções vencendo", hoje servida por
// `GET /api/manutencao/vencendo` e consumida pelo Radar e pelos lembretes).
import type { RouteObject } from "react-router";
import type { NavItem } from "@/components/features/navigation/nav-items";

export const manutencaoRoutes: RouteObject[] = [];

export const manutencaoNavItems: NavItem[] = [];
