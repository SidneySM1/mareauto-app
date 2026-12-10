# Maré Auto · Domínio

> Entidades, enums, máquina de estados da OS, regras de negócio, regras do Radar e plano de manutenção padrão. Vale `CONTEXTO.md` §4.2: toda entidade de negócio herda `TenantEntity`; schema `auto`; tabelas `snake_case` no plural; enums como `string`; dinheiro `decimal(12,2)`; datas `DateTime` UTC (`timestamptz`), datas sem hora `DateOnly`; configuração EF em `Configurations/<Entidade>Configuration.cs`; DbSets em `AppDbContext.<Modulo>.cs`.

## 1. Convenções do documento

- Campos herdados (`Id` Guid v7, `CreatedAt`, `UpdatedAt?`, `TenantId`) não são repetidos. **Exceções sem tenant** (herdam só `BaseEntity` e ficam fora do filtro global `e.TenantId == _currentTenantId`; registradas em `CONTEXTO.md` §4.2): `Tenant`, `VehicleModelImage` (cache global de imagens) e `MaintenanceSchedule` (tabela global de intervalos por modelo). Nenhuma delas guarda dado de cliente.
- Tipo C# com `?` = nullable. `string(n)` = `HasMaxLength(n)`. `jsonb` = `string` mapeado para `jsonb` (ou `JsonDocument`).
- Enums: nome C# em `MareAuto.Domain.Enums`, valores listados em §7; gravados como string.
- `xmin` concurrency token em `ServiceOrder`, `Quote`, `QuoteItem`, `Appointment`, `Part` (`UseXminAsConcurrencyToken`).
- Índices: `UX` único, `IX` comum, `(…) WHERE …` parcial. Todo índice único de entidade de negócio inclui `TenantId`; exceções: `UX(Slug)` em `tenants`, `UX(TokenHash)` em `refresh_tokens` (hash globalmente único), `UX(Brand, ModelFamily)` em `vehicle_model_images` e `UX(Brand, ModelFamily, YearFrom, YearTo)` em `maintenance_schedules` (tabelas globais).
- `SearchText`: coluna gerada (`unaccent(lower(...))`) com índice GIN `gin_trgm_ops` em `customers`, `vehicles`, `service_orders`.

## 2. Entidades

### 2.1 Fundação

#### Tenant → `tenants` (BaseEntity)
| Campo | Tipo | Nulo | Obs. |
|---|---|---|---|
| Name | string(160) | não | Razão social ou nome da oficina |
| TradeName | string(160) | sim | Nome fantasia (usado em `{{oficina.nome}}` quando houver) |
| Document | string(14) | sim | CNPJ só dígitos |
| Phone | string(13) | sim | E.164 sem `+` (WhatsApp da oficina para `wa.me`) |
| Email | string(160) | sim | |
| Street, Number, Complement, District, City | string | sim | |
| State | string(2) | sim | |
| ZipCode | string(8) | sim | |
| LogoUrl | string | sim | |
| Timezone | string(60) | não | Padrão `America/Sao_Paulo` |
| Slug | string(40) | não | `UX(Slug)`; usado em `tenantKey` do webhook |
| IsActive | bool | não | |
| PublicTokenVersion | int | não | Rotaciona o `tenantKey` do webhook da uazapi (API §15.4; padrão 1). Tokens de opt-out usam `Customer.PublicTokenVersion` |

Relações: 1:1 `TenantSettings`; 1:N `Branch`, `AppUser`.

#### TenantSettings → `tenant_settings`
Um registro por tenant (`UX(TenantId)`). Campos em §2.2.

#### Branch → `branches`
| Campo | Tipo | Nulo |
|---|---|---|
| Name | string(120) | não |
| Phone | string(13) | sim |
| Street…ZipCode | string | sim |
| IsDefault | bool | não |
| IsActive | bool | não |

Relações: 1:N `Bay`, `Appointment`, `ServiceOrder`, `WorkingHours`. Sempre existe uma com `IsDefault=true`.

#### AppUser → `app_users`
| Campo | Tipo | Nulo | Obs. |
|---|---|---|---|
| Name | string(120) | não | |
| Email | string(160) | não | `UX(TenantId, Email)` |
| PasswordHash | string | sim | Nulo enquanto convite pendente |
| Role | UserRole | não | |
| Phone | string(13) | sim | WhatsApp da equipe |
| AvatarUrl | string | sim | |
| Specialties | string[] | sim | ex.: `["Freios","Elétrica"]` |
| DefaultCommissionPercent | decimal(5,2) | sim | |
| CalendarColor | string(7) | sim | `#RRGGBB` |
| BranchId | Guid | sim | FK `Branch` |
| IsActive | bool | não | |
| NotifyByWhatsApp | bool | não | Padrão true |
| InviteTokenHash | string(64) | sim | SHA-256 |
| InviteExpiresAt | DateTime | sim | |
| PasswordResetTokenHash | string(64) | sim | |
| PasswordResetExpiresAt | DateTime | sim | |
| LastLoginAt | DateTime | sim | |
| PreferencesJson | jsonb | sim | Preferências de interface `{ "tema": "light|dark|system", "densidade": "confortavel|compacta" }` (GET/PUT `/api/equipe/perfil`) |

Relações: 1:N `RefreshToken`, `WorkLog`, `Commission`, `Notification`, `UserNotificationPreference`.

#### RefreshToken → `refresh_tokens`
`UserId` Guid FK; `TokenHash` string(64) `UX`; `ExpiresAt`; `RevokedAt?`; `CreatedByIp` string(45)?; `ReplacedByTokenHash` string(64)?.

#### ActivityLog → `activity_logs` (append-only)
| Campo | Tipo | Nulo |
|---|---|---|
| EntityType | string(40) | não |
| EntityId | Guid | não |
| Action | string(40) | não |
| ActorId | Guid | sim |
| ActorName | string(120) | não |
| ChangesJson | jsonb | sim |
| Highlight | bool | não |
| Ip | string(45) | sim |
| At | DateTime | não |

`IX(TenantId, EntityType, EntityId, At desc)`, `IX(TenantId, ActorId, At desc)`.

#### NumberSequence → `number_sequences`
`Key` string(20) (`OS`, `PO`); `NextValue` int; `UX(TenantId, Key)`. Incremento `UPDATE … SET next_value = next_value + 1 RETURNING` dentro da transação da criação.

### 2.2 Parâmetros de `TenantSettings`

| Campo | Tipo | Padrão | Uso |
|---|---|---|---|
| StockEnabled | bool | false | Módulo Estoque |
| FinanceEnabled | bool | false | Módulo Financeiro |
| CommissionEnabled | bool | false | Comissão (exige Financeiro) |
| SurveyEnabled | bool | true | Pesquisa NPS |
| RadarEnabled | bool | true | Radar |
| MultiBranchEnabled | bool | false | Filiais (P2) |
| QuoteValidityDays | int | 7 | `Quote.ValidUntil` |
| QuoteReminderHours | int? | 24 | Lembrete ao cliente; `null` = desligado |
| DefaultWarrantyDays | int | 90 | Herança quando o catálogo não define |
| DefaultWarrantyKm | int | 5000 | |
| RequireCheckInPhotos | bool | false | Exige `MinCheckInPhotos` antes de `QuoteSent` |
| MinCheckInPhotos | int | 4 | |
| RequireFullCheckIn | bool | false | Exige check-in completo (checklist + avarias + assinatura) antes de `QuoteSent` |
| RequireChecklistOnReady | bool | false | |
| RequireAfterPhotoOnReady | bool | false | |
| ReadyNotCollectedWhatsAppHours | int | 48 | Depois a cada 3 dias, máx. 3 |
| DefaultDailyKm | int | 40 | Projeção quando não há média |
| MaintenanceDueSoonDays | int | 30 | `PlanStatus.DueSoon` |
| MaintenanceDueSoonKm | int | 1000 | |
| MaintenanceReminderDaysBefore | int | 15 | Lembrete `maintenance.due` |
| SendWindowStart / SendWindowEnd | TimeOnly | 08:00 / 20:00 | Cliente |
| ReactiveWindowEnd | TimeOnly | 22:00 | Exceção reativa |
| TeamWindowStart / TeamWindowEnd | TimeOnly | 07:00 / 21:00 | Equipe (WhatsApp) |
| MarketingMaxPerCustomerPerWeek | int | 3 | Radar + preventiva + aniversário |
| MechanicCanSendQuote | bool | true | |
| MechanicCanDeliver | bool | false | |
| MechanicSeesCustomerPhone | bool | true | |
| DeliveryTermText | text | semeado | Termo de entrega |
| CheckInTermText | text | semeado | Autorização de teste em via pública, itens deixados, prazo de retirada, diária |
| ComplaintChipsJson | jsonb | semeado | Chips de queixa |
| RadarDailyLimit | int | 30 | 10–100 |
| RadarBatchHour | TimeOnly | 03:00 | |
| RadarSuggestionTtlDays | int | 7 | |
| RadarVehicleCooldownDays | int | 30 | Após Match |
| RadarCustomerCooldownDays | int | 15 | Após qualquer mensagem de marketing |
| RadarReentryAfterExpireDays | int | 14 | Veículo volta após expirar sem match |
| RadarDefaultQueueRole | UserRole | Receptionist | `Receptionist` ou `Sales` |
| RadarContactNoReplyHours | int | 72 | Alerta |
| RadarContactAutoCancelDays | int | 30 | Cancela OS Contato "sem retorno"; 0 desliga |
| GoogleReviewUrl | string | null | NPS ≥ 9 |
| DefaultHourlyRate | decimal(12,2) | 120.00 | Mão de obra por hora |
| MaxDiscountPercentWithoutApproval | decimal(5,2) | 10 | Acima exige G/O |
| DepositPercentForParts | decimal(5,2) | 0 | Sinal; 0 = não exige |
| StaleOsHours | int | 48 | `service_order.stale` |
| DailySummaryEnabled / DailySummaryHour | bool / int | true / 19 | Resumo ao dono (P2) |
| WeeklySummaryEnabled | bool | false | |
| PromisedAtOverdueGraceMinutes | int | 30 | Tolerância antes do alerta |
| SurveyDelayHours | int | 24 | Pesquisa após entrega |
| FollowUpDelayDays | int | 3 | "Tudo certo?" |

### 2.3 Clientes

#### Customer → `customers`
| Campo | Tipo | Nulo | Obs. |
|---|---|---|---|
| Type | CustomerType | não | `Individual`, `Company` |
| Name | string(160) | não | |
| TradeName | string(160) | sim | PJ |
| Document | string(14) | sim | CPF/CNPJ dígitos; `UX(TenantId, Document) WHERE Document IS NOT NULL` |
| Phone | string(13) | não | E.164 sem `+`; `IX(TenantId, Phone)` |
| Phone2 | string(13) | sim | |
| PhoneIsWhatsApp | bool | não | Padrão true |
| Email | string(160) | sim | |
| BirthDate | DateOnly | sim | |
| Street…ZipCode | string | sim | |
| Notes | text | sim | |
| Tags | string[] | não | |
| Source | string(40) | sim | Indicação, Google, Passante, Radar, Outro |
| ReferredByCustomerId | Guid | sim | |
| PreferredChannel | PreferredChannel | não | Padrão WhatsApp |
| DefaultDiscountPercent | decimal(5,2) | sim | Frota/PJ |
| WhatsAppTransactionalAllowed | bool | não | Derivado de `CustomerConsent` |
| WhatsAppMarketingAllowed | bool | não | Derivado |
| LastVisitAt | DateTime | sim | Atualizado em `Delivered` |
| PublicTokenVersion | int | não | Versão do token de escopo `optout` (FUN-11; `/p/optout/{token}`, módulo `clientes`) |
| IsActive | bool | não | |
| SearchText | string (gerada) | — | GIN trigram |

Relações: 1:N `Vehicle`, `CustomerContact`, `CustomerConsent`, `ServiceOrder`, `Reminder`, `SatisfactionSurvey`, `Receivable`.

#### CustomerContact → `customer_contacts`
`CustomerId` FK; `Name` string(120); `RoleLabel` string(60)?; `Phone` string(13); `Email`?; `ReceivesMessages` bool; `IsPrimary` bool; `Notes`?.

#### CustomerConsent → `customer_consents`
| Campo | Tipo | Nulo |
|---|---|---|
| CustomerId | Guid | não |
| Channel | ConsentChannel (`WhatsApp`, `Email`) | não |
| Purpose | ConsentPurpose (`Transactional`, `Marketing`) | não |
| Granted | bool | não |
| Source | ConsentSource | não |
| EvidenceText | string(300) | sim |
| AcceptanceRecordId | Guid | sim |
| CapturedByUserId | Guid | sim |
| Ip | string(45) | sim |

`IX(TenantId, CustomerId, Channel, Purpose, CreatedAt desc)`. Vale o registro mais recente por (canal, finalidade).

### 2.4 Veículos

#### Vehicle → `vehicles`
| Campo | Tipo | Nulo | Obs. |
|---|---|---|---|
| CustomerId | Guid | não | |
| Plate | string(10) | sim | Normalizada (maiúscula, sem hífen); `UX(TenantId, Plate) WHERE Plate IS NOT NULL AND Status='Active'` |
| PlateFormat | PlateFormat | não | `Mercosul`, `Old`, `Foreign`, `None` |
| Vin | string(17) | sim | Sem I/O/Q; `IX(TenantId, Vin)` |
| Renavam | string(11) | sim | DV validado |
| Category | VehicleCategory | não | |
| Brand | string(60) | não | |
| Model | string(120) | não | Nome completo (FIPE ou livre) |
| ModelFamily | string(40) | não | Nome curto ("Civic"); derivado, editável |
| Version | string(120) | sim | |
| ModelYear | int | sim | |
| ManufactureYear | int | sim | |
| Color | string(40) | sim | |
| FuelType | FuelType | não | Padrão `Flex` |
| Transmission | Transmission | sim | |
| EngineInfo | string(60) | sim | |
| HasTimingBelt | bool | sim | nulo = desconhecido |
| CurrentMileage | int | não | |
| MileageUpdatedAt | DateTime | sim | |
| AverageDailyKm | decimal(6,1) | sim | Recalculado |
| FipeBrandCode, FipeModelCode, FipeYearCode | string(20) | sim | |
| FipeCode | string(12) | sim | |
| FipeValue | decimal(12,2) | sim | |
| FipeReferenceMonth | string(30) | sim | |
| PreviewImageUrl | string | sim | Cacheado |
| PreviewImageOverridden | bool | não | Trocada à mão (VEI-08): o recálculo automático não encosta |
| PhotoStorageKey | string(400) | sim | VEI-09: CHAVE (não URL) da foto real do carro. Chave porque a URL do storage vem com `?t=` de 1 h; guardada, envelhece |
| PhotoAttachmentId | Guid | sim | Qual anexo virou a foto — é como se sabe, ao remover uma, se era ESTA |
| PhotoTakenAt | DateTime | sim | Quando a foto foi tirada (legenda "Entrada #1180 · 12/11") |
| BrandLogoUrl | string | sim | |
| Status | VehicleStatus | não | `Active` padrão |
| RadarExcluded | bool | não | |
| RadarExcludedReason | string(120) | sim | |
| Notes | text | sim | |
| SearchText | gerada | — | placa + modelo + família + VIN final |

Relações: N:1 `Customer`; 1:N `VehicleMileageLog`, `ServiceOrder`, `MaintenancePlan`, `MaintenanceRecord`, `RadarSuggestion`, `ServiceWarranty`, `Appointment`.

#### VehicleMileageLog → `vehicle_mileage_logs`
`VehicleId`; `Mileage` int; `RecordedAt` DateTime; `Source` MileageSource; `ServiceOrderId?`; `RecordedById?`; `IsCorrection` bool; `CorrectionReason` string(60)?. `IX(TenantId, VehicleId, RecordedAt desc)`.

#### VehicleModelImage → `vehicle_model_images` (**BaseEntity** — cache global sem tenant, fora do filtro; ver §1)
`Brand` string(60); `ModelFamily` string(40); `SourceUrl` string? (URL de origem na Wikimedia; nunca exposta ao front); `Source` string(20) (`wikipedia`); `Title`?; `StorageKey` string? (arquivo baixado em `storage/vehicle-images/` via `IFileStorage` — **obrigatório** quando há imagem); `ContentType` string(40)?; `Width`/`Height` int?; `FetchedAt`; `ExpiresAt` (+30 dias; cache negativo 7 dias quando `StorageKey` nulo). `UX(Brand, ModelFamily)`. Servida por `GET /api/vehicles/preview/imagem` (API §5).

#### VehicleLookupCache → `vehicle_lookup_cache`
`Plate` string(10); `Provider` string(20); `ResultJson` jsonb (`VehicleLookupResult`); `RawJson` jsonb; `FetchedAt`; `ExpiresAt` (+30 dias). `UX(TenantId, Plate)`.

### 2.5 Catálogo

#### ServiceCatalogItem → `service_catalog_items`
| Campo | Tipo | Nulo |
|---|---|---|
| Code | string(20) | não (`UX(TenantId, Code)`) |
| Name | string(160) | não |
| Synonyms | string[] | não |
| Description | text | sim |
| Category | string(60) | não |
| StandardMinutes | int | não |
| PriceType | PriceType (`Fixed`, `Hourly`) | não |
| Price | decimal(12,2) | não |
| WarrantyDays / WarrantyKm | int | sim |
| MaintenanceTypeId | Guid | sim |
| CommissionPercent | decimal(5,2) | sim |
| UsageCount | int | não |
| IsActive | bool | não |
| SortOrder | int | não |

#### Part → `parts`
| Campo | Tipo | Nulo |
|---|---|---|
| Sku | string(40) | não (`UX(TenantId, Sku)`) |
| Name | string(160) | não |
| Synonyms | string[] | não |
| Description | text | sim |
| Manufacturer | string(80) | sim |
| ManufacturerCode | string(60) | sim |
| Barcode | string(20) | sim |
| Unit | string(10) | não (UN) |
| CostPrice | decimal(12,2) | sim |
| SalePrice | decimal(12,2) | não |
| MarkupPercent | decimal(6,2) | sim |
| Application | text | sim |
| WarrantyDays | int | sim |
| StockQuantity | decimal(12,3) | não (0) |
| ReservedQuantity | decimal(12,3) | não (0) — mantido pelo `StockService` (reservas abertas) |
| AverageCost | decimal(12,2) | sim — custo médio ponderado, recalculado pelo `StockService` a cada `StockMovement.In` |
| MinStockQuantity | decimal(12,3) | sim |
| Location | string(40) | sim |
| PreferredSupplierId | Guid | sim |
| UsageCount | int | não |
| IsActive | bool | não |

#### Kit → `kits` · KitItem → `kit_items`
Kit: `Code` string(20) `UX`; `Name`; `Description`?; `IsActive`. KitItem: `KitId`; `ServiceCatalogItemId?` ou `PartId?` (exatamente um); `Quantity` decimal(10,3); `SortOrder`.

#### Supplier → `suppliers` (catálogo; sempre ligado — CAT-06)
`Name` string(160); `Document` string(14)?; `Phone` string(13)?; `Email`?; `ContactName`?; `LeadTimeDays` int?; `Notes`?; `IsActive`. Referenciado por `QuoteItem.SupplierId` (ThirdParty, ORC-06), `Part.PreferredSupplierId` e `PurchaseOrder.SupplierId` (módulo Estoque, opcional). Rotas em `/api/catalogo/fornecedores` (API §6).

### 2.6 Ordem de serviço

#### ServiceOrder → `service_orders` (agregado central; `xmin`)
| Campo | Tipo | Nulo | Obs. |
|---|---|---|---|
| Number | int | não | `UX(TenantId, Number)` |
| CustomerId | Guid | não | |
| VehicleId | Guid | não | |
| BranchId | Guid | sim | |
| Status | ServiceOrderStatus | não | `IX(TenantId, Status)` |
| Origin | ServiceOrderOrigin | não | |
| Priority | ServiceOrderPriority | não | `Normal` |
| CustomerWaiting | bool | não | |
| LeadMechanicId | Guid | sim | |
| BayId | Guid | sim | |
| AppointmentId | Guid | sim | |
| RadarSuggestionId | Guid | sim | |
| QueueRole | UserRole | sim | Fila da OS em Contato |
| AssignedAgentId | Guid | sim | Recepção/Comercial responsável |
| WarrantyOfServiceOrderId | Guid | sim | OS original (retorno em garantia) |
| CustomerComplaint | text | não | Nas palavras do cliente |
| Diagnosis | text | sim | |
| DiagnosisJson | jsonb | sim | IA-01 |
| DtcCodes | string[] | sim | |
| InternalNotes | text | sim | |
| MileageIn / MileageOut | int | sim | |
| FuelLevelIn | short | sim | 0–8 |
| ItemsLeftInVehicle | text | sim | |
| CheckInIncomplete | bool | não | |
| CheckedInAt, PromisedAt, ReadyAt, DeliveredAt, CancelledAt | DateTime | sim | |
| CancelReason | string(200) | sim | |
| HasPendingQuote | bool | não | Round pendente |
| CustomerRepliedAt | DateTime | sim | Webhook / manual |
| LaborTotal, PartsTotal, FeesTotal, ThirdPartyTotal, DiscountTotal, Total | decimal(12,2) | não | Itens `Approved` da Quote vigente |
| PaidTotal | decimal(12,2) | não | |
| PaymentStatus | PaymentStatus | não | Derivado: `Pending`, `Partial`, `Paid`, `Later`, `NotApplicable` |
| PublicTokenVersion | int | não | |
| DeliveryTermText | text | sim | Snapshot |
| FiscalDocumentType | FiscalDocumentType | não | `None` |
| FiscalDocumentNumber | string(60) | sim | |
| FiscalDocumentIssuedAt | DateTime | sim | |
| FiscalDocumentUrl | string | sim | |
| DeliveryDraftJson | jsonb | sim | Rascunho da entrega (km de saída, itens conferidos, pagamentos, NF) enquanto aguarda assinatura pelo link público; apagado em T26 |
| DeliverySignatureRequestedAt | DateTime | sim | Link de assinatura enviado ao cliente (`AcceptanceMethod.PublicLink`) |
| LastStatusChangeAt | DateTime | não | OS parada |
| SearchText | gerada | — | número + placa + cliente |

Relações: N:1 `Customer`, `Vehicle`, `AppUser`(mecânico, agente), `Bay`, `Appointment`, `RadarSuggestion`; 1:1 `CheckInInspection`, `SatisfactionSurvey`; 1:N `Quote`, `WorkLog`, `ServiceOrderStatusHistory`, `ServiceOrderNote`, `Attachment`, `AcceptanceRecord`, `ContactAttempt`, `PartRequest`, `ChecklistResult`, `Payment`, `Receivable`, `ServiceWarranty`, `Commission`.

#### ServiceOrderStatusHistory → `service_order_status_history`
`ServiceOrderId`; `FromStatus` ServiceOrderStatus?; `ToStatus`; `ActorId?`; `ActorName` string(120); `Note` string(300)?; `At`. `IX(TenantId, ServiceOrderId, At)`.

#### ServiceOrderNote → `service_order_notes`
`ServiceOrderId`; `AuthorId`; `Body` text; `Visibility` NoteVisibility (`Internal`, `Customer`).

#### CheckInInspection → `checkin_inspections`
`ServiceOrderId` `UX`; `Mileage` int; `FuelLevel` short (0–8); `GeneralNotes`?; `PerformedById`; `PerformedAt`; `CustomerPresent` bool; `CompletedAt` DateTime? (check-in completo). Checklist de entrada vive em `ChecklistResult` (`ChecklistKind.CheckIn`); avarias em `VehicleDamage`; fotos em `Attachment` (`Stage=CheckIn`).

#### VehicleDamage → `vehicle_damages`
`InspectionId`; `Zone` string(40) (código de 18 zonas: `front_bumper, hood, windshield, roof, door_fl, door_fr, door_rl, door_rr, fender_fl, fender_fr, quarter_rl, quarter_rr, trunk, rear_bumper, glass_left, glass_right, mirrors, wheels`); `DamageType`; `Severity`; `Description`?; `PreExisting` bool (padrão true); `AttachmentId`?.

#### Attachment → `attachments` (polimórfico)
| Campo | Tipo | Nulo |
|---|---|---|
| EntityType | string(40) | não |
| EntityId | Guid | não |
| ServiceOrderId | Guid | sim (atalho para consulta) |
| QuoteItemId | Guid | sim |
| ChecklistResultId | Guid | sim |
| Kind | AttachmentKind | não |
| Stage | AttachmentStage | sim |
| Slot | PhotoSlot | sim |
| FileName, ContentType | string | não |
| SizeBytes | long | não |
| StorageKey | string | não |
| Url, ThumbnailUrl | string | sim |
| Caption | string(200) | sim |
| VisibleToCustomer | bool | não (padrão true para fotos de diagnóstico, false para internas) |
| UploadStatus | UploadStatus | não |
| TakenAt | DateTime | sim |
| UploadedById | Guid | sim |

`IX(TenantId, EntityType, EntityId)`, `IX(TenantId, ServiceOrderId)`.

#### AcceptanceRecord → `acceptance_records` (prova jurídica unificada)
| Campo | Tipo | Nulo |
|---|---|---|
| ServiceOrderId | Guid | não |
| QuoteId | Guid | sim |
| Kind | AcceptanceKind (`CheckIn`, `QuoteApproval`, `Delivery`) | não |
| Method | AcceptanceMethod (`ScreenSignature`, `PublicLink`, `ManualEvidence`, `ThirdParty`, `Refused`) | não |
| SignerName | string(120) | não |
| SignerDocument | string(14) | sim |
| Relationship | string(60) | sim (terceiro) |
| WitnessUserId | Guid | sim (recusa) |
| DecisionChannel | DecisionChannel | sim |
| Ip | string(45) | sim |
| UserAgent | string(300) | sim |
| DocumentHash | string(64) | não (SHA-256 do conteúdo aceito: itens, termo) |
| TermTextSnapshot | text | sim |
| SignatureAttachmentId | Guid | sim |
| EvidenceAttachmentId | Guid | sim (print) |
| MarketingConsentGranted | bool | sim (CheckIn) |
| AcceptedAt | DateTime | não |

#### ContactAttempt → `contact_attempts`
`ServiceOrderId`; `Channel` ContactChannel (`Phone`, `WhatsApp`, `InPerson`); `Result` ContactResult (`NoAnswer`, `WillThink`, `WantsSchedule`, `NotInterested`, `Other`); `Note` string(300)?; `NextAttemptAt` DateTime?; `ActorId`.

### 2.7 Orçamento

#### Quote → `quotes` (`xmin`)
| Campo | Tipo | Nulo | Obs. |
|---|---|---|---|
| ServiceOrderId | Guid | não | `UX(TenantId, ServiceOrderId, Version)` |
| Version | int | não | |
| Status | QuoteStatus | não | |
| IsEstimate | bool | não | Estimativa sem o carro |
| CurrentRound | int | não | 1 |
| SentAt, SentById | | sim | |
| SentContentHash | string(64) | sim | ORC-12: SHA-256 do que FOI ENVIADO (versão + descrição, quantidade, total e tipo de cada item). A aprovação por resposta no WhatsApp só vale enquanto o conteúdo de agora bater com este carimbo |
| ValidUntil | DateTime | sim | |
| DecidedAt | DateTime | sim | |
| DecisionChannel | DecisionChannel | sim | |
| AcceptanceRecordId | Guid | sim | |
| LaborTotal, PartsTotal, FeesTotal, ThirdPartyTotal, DiscountTotal, Total | decimal(12,2) | não | Todos os itens |
| ApprovedTotal | decimal(12,2) | não | Itens `Approved` |
| Notes | text | sim | |
| ReminderSentAt | DateTime | sim | |
| RejectionReason | QuoteRejectionReason | sim | `TooExpensive`, `WillThink`, `Elsewhere`, `Other`; preenchido em T18, na decisão pública com todos os itens recusados e na aprovação manual com todos os itens `Rejected` |
| RejectionNote | string(200) | sim | Texto livre do motivo (opcional) |

Relações: 1:N `QuoteItem`; N:1 `ServiceOrder`.

#### QuoteItem → `quote_items` (`xmin`)
| Campo | Tipo | Nulo | Obs. |
|---|---|---|---|
| QuoteId | Guid | não | |
| Round | int | não | 1 = original |
| Type | QuoteItemType | não | `Labor`, `Part`, `Fee`, `Discount`, `ThirdParty` |
| Source | QuoteItemSource | não | `Manual`, `Kit`, `Radar`, `Ai`, `Checklist`, `Warranty` |
| ServiceCatalogItemId | Guid | sim | |
| PartId | Guid | sim | |
| KitId | Guid | sim | |
| MaintenanceTypeId | Guid | sim | Herdado do catálogo |
| Description | string(200) | não | |
| Explanation | string(300) | sim | Visível ao cliente |
| Quantity | decimal(10,3) | não | |
| UnitPrice | decimal(12,2) | não | |
| Discount | decimal(12,2) | não | |
| Total | decimal(12,2) | não | |
| EstimatedMinutes | int | sim | |
| Urgency | Urgency | não | `Safety`, `Recommended`, `Optional` |
| ApprovalStatus | ApprovalStatus | não | `Pending` |
| ApprovalAt | DateTime | sim | |
| SafetyRejectionConfirmed | bool | não | Recusa de item de segurança confirmada |
| PartSourcing | PartSourcing | sim | `Stock`, `Purchase`, `CustomerSupplied` |
| SupplierId | Guid | sim | ThirdParty / compra — FK `Supplier` do catálogo (§2.5) |
| CostPrice | decimal(12,2) | sim | ThirdParty / peça |
| ExpectedReturnAt | DateTime | sim | ThirdParty |
| AssignedUserId | Guid | sim | Executor |
| ExecutionStatus | ExecutionStatus | não | `NotStarted` |
| BlockReason | BlockReason | sim | `Part`, `ThirdParty`, `Approval` |
| SkipReason | string(200) | sim | Obrigatório em `Skipped` |
| CompletedAt | DateTime | sim | |
| WarrantyDays / WarrantyKm | int | sim | |
| IsCoveredByWarranty | bool | não | Retorno em garantia |
| SortOrder | int | não | |

`IX(TenantId, QuoteId)`, `IX(TenantId, ApprovalStatus, Urgency)` (Radar).

### 2.8 Execução

#### WorkLog → `work_logs`
`ServiceOrderId`; `QuoteItemId?`; `UserId`; `Type` WorkLogType (`Diagnosis`, `Work`, `Rework`); `StartedAt`; `EndedAt?`; `Minutes` int (calculado ao encerrar); `Source` WorkLogSource (`Timer`, `Manual`); `PauseReason` PauseReason? (`WaitingPart`, `WaitingApproval`, `Break`, `OtherJob`, `Other`); `Notes`?. `UX(TenantId, UserId) WHERE EndedAt IS NULL` (um aberto por usuário).

#### PartRequest → `part_requests`
`ServiceOrderId`; `QuoteItemId?`; `PartId?`; `Description` string(200); `Quantity` decimal(10,3); `Urgency` PartRequestUrgency (`Normal`, `Blocking`); `Status` PartRequestStatus (`Requested`, `Picked`, `Delivered`, `Cancelled`); `ExpectedAt` DateOnly?; `SupplierNote` string(200)?; `RequestedById`; `HandledById?`; `HandledAt?`; `PurchaseOrderItemId?`; `StockMovementId?`.

#### ChecklistTemplate → `checklist_templates` · ChecklistItem → `checklist_items` · ChecklistResult → `checklist_results`
Template: `Name` string(120); `Kind` ChecklistKind (`CheckIn`, `Inspection`); `IsDefault` bool; `IsRequiredOnReady` bool; `IsActive`; `IsSystemDefault`.
Item: `TemplateId`; `Label` string(120); `Group` string(60)?; `SortOrder`; `MaintenanceTypeId?`; `SuggestedCatalogItemId?`; `TirePosition` string(10)? (`FL`, `FR`, `RL`, `RR`, `SPARE`).
Result: `ServiceOrderId`; `ChecklistTemplateId`; `ChecklistItemId`; `State` ChecklistState (`Ok`, `Attention`, `Replace`, `Missing`, `NotChecked`); `Note` string(300)?; `TwiOk` bool? / `PressurePsi` short? (pneus); `CheckedById`; `CheckedAt`; `AddedToQuoteItemId?`. `UX(TenantId, ServiceOrderId, ChecklistItemId)`; `IX(TenantId, State)`.

### 2.9 Agenda

#### Bay → `bays`
`BranchId?`; `Name` string(60); `Type` BayType (`Lift`, `Pit`, `Alignment`, `Floor`, `Outdoor`, `Bodyshop`); `IsActive`; `SortOrder`.

#### WorkingHours → `working_hours`
`BranchId?`; `DayOfWeek` int 0–6; `OpensAt`/`ClosesAt` TimeOnly?; `BreakStart`/`BreakEnd` TimeOnly?; `IsClosed` bool. `UX(TenantId, BranchId, DayOfWeek)`.

#### ScheduleBlock → `schedule_blocks`
`BayId?`; `MechanicId?` (ambos nulos = oficina toda); `StartAt`; `EndAt`; `Reason` string(120); `RecurrenceRule` string(200)? (RRULE simples: `FREQ=WEEKLY;BYDAY=SA`).

#### Appointment → `appointments` (`xmin`)
| Campo | Tipo | Nulo |
|---|---|---|
| CustomerId | Guid | sim |
| VehicleId | Guid | sim |
| ServiceOrderId | Guid | sim |
| ContactName / ContactPhone | string | sim (sem cliente cadastrado) |
| BayId / MechanicId / BranchId | Guid | sim |
| Date | DateOnly | não |
| StartTime / EndTime | TimeOnly | não |
| Status | AppointmentStatus (`Scheduled`, `Confirmed`, `Arrived`, `NoShow`, `Cancelled`) | não |
| Reason | string(200) | não |
| ServiceCatalogItemIds | Guid[] | não |
| EstimatedMinutes | int | não |
| Source | AppointmentSource (`Phone`, `WhatsApp`, `WalkIn`, `Radar`, `Portal`) | não |
| Notes | text | sim |
| ConfirmedAt / ReminderSentAt / ArrivedAt | DateTime | sim |
| CancelReason | string(120) | sim |
| PublicRequestedAt | DateTime | sim (preenchido = pedido pelo link público, AGE-06) |
| PublicBookingSlotKey | string(40) | sim (`AAAAMMDD-HHMM-n`, a "vaga" tomada na faixa) |
| PublicRequestIp | string(45) | sim (IPv6 cabe; usado só para o teto por IP/dia) |
| ContactVehicleCategory | string(20) | sim (tipo escolhido no link, quando não há `VehicleId`) |
| ContactVehicleDescription | string(80) | sim ("Gol prata 2014" — o cliente descreve, a recepção identifica) |
| ContactVehiclePlate | string(10) | sim (quando a oficina exige placa no link) |

`IX(TenantId, Date, BayId)`, `IX(TenantId, Date, MechanicId)`.

`UX(TenantId, PublicBookingSlotKey)` — **único e NÃO parcial**: é a última linha de defesa contra dois pedidos simultâneos na mesma vaga. No Postgres `NULL`s não colidem entre si, então todo agendamento criado no balcão (sem chave) conviveu sem conflito; trocar por índice parcial não mudaria nada além de exigir SQL na mão. `IX(TenantId, ContactPhone, Date)` serve ao teto de pedidos em aberto por telefone.

#### PublicBookingSettings → `public_booking_settings` (AGE-06)
Uma linha por oficina (`UX(TenantId)`), criada desligada na primeira visita à tela. Tabela própria, e não colunas em `TenantSettings`, por dois motivos: a configuração é do módulo `agenda` (e `TenantSettings` é de `configuracoes` — módulos diferentes não editam a mesma entidade) e o `Id` separado é o que permite assinar o token do link sobre ESTA linha, sem expor o `TenantId` na URL.

| Campo | Tipo | Nulo |
|---|---|---|
| Enabled | bool | não (desligado = quem abre o link vê só o telefone da oficina) |
| PublicTokenVersion | int | não (incrementar = "gerar outro link", mata o anterior — FUN-11) |
| AllowedServiceIds | Guid[] | não (escolha EXPLÍCITA: vazio é vazio, não "todos") |
| AllowedVehicleCategories | string[] | não (nomes de `VehicleCategory`) |
| MinLeadHours / MaxLeadDays | int | não (2 h e 30 dias; limites 0–720 h e 1–180 dias) |
| SlotDurationMinutes | int | não (60; 15–480 — usado quando os serviços não somam duração) |
| SlotCapacity | int | não (quantos pedidos cabem na MESMA faixa; até 20) |
| AutoConfirm | bool | não (`Confirmed` na hora ou `Scheduled` esperando a recepção) |
| NotifyGroup | bool | não (grupo escolhido em Integrações › WhatsApp) |
| NotifyPhone | string(20) | sim (um número avulso) |
| NotifyRoles | string[] | não (papéis que recebem no WhatsApp pessoal) |
| RequirePlate | bool | não |
| MaxOpenRequestsPerPhone / MaxRequestsPerIpPerDay | int | não (tetos antirrobô) |
| WelcomeText | string(280) | sim (recado no topo da página) |

Ligar exige `AllowedServiceIds` + `AllowedVehicleCategories` + um destino de aviso (`PodeLigar`): link ligado que não oferece nada, ou cujo pedido não chega a ninguém, é pior que link desligado.

### 2.10 Manutenção preventiva

#### MaintenanceType → `maintenance_types`
| Campo | Tipo | Nulo |
|---|---|---|
| Code | string(40) | não (`UX(TenantId, Code)`) |
| Name | string(120) | não |
| DefaultIntervalKm | int | sim |
| DefaultIntervalMonths | int | sim |
| Criticality | MaintenanceCriticality (`Safety`, `Engine`, `Comfort`) | não |
| AppliesToFuel | FuelType[] | sim (nulo = todos) |
| RequiresTimingBelt | bool | não |
| IsSystemDefault | bool | não |
| IsActive | bool | não |
| SortOrder | int | não |

#### MaintenancePlan → `maintenance_plans`
`VehicleId`; `MaintenanceTypeId`; `IntervalKm?`; `IntervalMonths?` (nulos = herda do tipo); `LastDoneAt` DateOnly?; `LastDoneKm` int?; `LastSource` LastSource (`ServiceOrder`, `Declared`, `Unknown`); `NextDueKm` int?; `NextDueAt` DateOnly?; `Status` PlanStatus (`Ok`, `DueSoon`, `Overdue`, `NoRecord`); `StatusComputedAt`; `SnoozedUntil` DateOnly?; `Notes`?. `UX(TenantId, VehicleId, MaintenanceTypeId)`; `IX(TenantId, Status)`.

#### MaintenanceRecord → `maintenance_records`
`VehicleId`; `MaintenanceTypeId`; `PerformedAt` DateOnly; `Mileage` int?; `ServiceOrderId?`; `QuoteItemId?`; `Source` RecordSource (`ServiceOrder`, `Declared`, `Imported`, `Radar`); `Description` string(200)?; `PerformedBy` string(120)? (outra oficina); `Notes`?; `RecordedById?`. `IX(TenantId, VehicleId, PerformedAt desc)`.

#### MaintenanceSchedule → `maintenance_schedules` (P2; **BaseEntity** — tabela global sem tenant, fora do filtro; ver §1)
`Brand` string(60); `ModelFamily` string(40); `YearFrom`/`YearTo` int?; `Source` ScheduleSource (`Table`, `Ai`); `ItemsJson` jsonb `[{code, intervalKm, intervalMonths, note}]`; `AiCallLogId?` (Guid solto). `UX(Brand, ModelFamily, YearFrom, YearTo)`. **Não há override por tenant nesta tabela**: quando o gerente aceita a sugestão ("estimado por IA"), os intervalos são copiados para `MaintenancePlan.IntervalKm/IntervalMonths` dos veículos do tenant que casam (marca/família/ano) — o plano por veículo é o único lugar de ajuste da oficina (MAN-02).

### 2.11 Garantia

#### ServiceWarranty → `service_warranties`
`ServiceOrderId`; `QuoteItemId`; `VehicleId`; `CustomerId`; `Description` string(200); `StartsAt` DateOnly; `EndsAt` DateOnly?; `StartKm` int; `EndKm` int?; `Terms` text?; `Status` WarrantyStatus (`Active`, `Expired`, `Claimed`, `Void`); `VoidReason` string(120)? (obrigatório ao anular — `PUT /api/garantias/{id}`); `ClaimedInServiceOrderId?`; `ExpiringNotifiedAt?`. `IX(TenantId, VehicleId, Status)`.

### 2.12 Lembretes

#### Reminder → `reminders`
| Campo | Tipo | Nulo |
|---|---|---|
| CustomerId | Guid | não |
| VehicleId | Guid | sim |
| Type | ReminderType | não |
| DueAt | DateTime | não |
| Channel | ReminderChannel (`WhatsApp`, `InApp`, `Both`) | não |
| Status | ReminderStatus (`Pending`, `Sent`, `Done`, `Cancelled`, `Snoozed`) | não |
| MaintenancePlanId / ServiceOrderId / AppointmentId / QuoteId / ServiceWarrantyId | Guid | sim |
| Message | text | sim |
| SentAt | DateTime | sim |
| OutboxMessageId | Guid | sim |
| AssignedUserId | Guid | sim |
| DedupeKey | string(200) | não (`UX(TenantId, DedupeKey)`) |

`ReminderType`: `MaintenanceDue`, `PostDeliveryFollowUp`, `QuoteFollowUp`, `WarrantyExpiring`, `Birthday`, `AppointmentReminder`, `ReadyNotCollected`, `MileageUpdate`, `ContactFollowUp`, `Custom`.

### 2.13 Radar

#### RadarSuggestion → `radar_suggestions`
| Campo | Tipo | Nulo | Obs. |
|---|---|---|---|
| VehicleId | Guid | não | `UX(TenantId, VehicleId) WHERE Status IN ('Queued','Snoozed')` |
| CustomerId | Guid | não | |
| BatchId | Guid | não | |
| GeneratedAt | DateTime | não | |
| Priority | RadarPriority (`Critical`, `High`, `Medium`, `Low`) | não | Maior faixa entre os sinais |
| Score | int | não | |
| SignalsJson | jsonb | não | `[{code, priority, label, detail, sourceEntityType, sourceEntityId, sourceDate}]` |
| Headline | string(120) | não | |
| Body | text | não | Para o mecânico |
| MessagePreview | text | não | Para o cliente (sem o rodapé de opt-out, que o sistema anexa) |
| SuggestedServiceIds | Guid[] | não | |
| EstimatedKm | int | sim | |
| KmEstimated | bool | não | Texto diz "cerca de" |
| Sendable | bool | não | Cliente com WhatsApp + consentimento de marketing |
| AiModel | string(40) | sim | |
| AiTokens | int | sim | |
| AiFallback | bool | não | |
| Status | RadarSuggestionStatus (`Queued`, `Matched`, `Snoozed`, `NotApplicable`, `Expired`) | não | |
| SkippedByUserIds | Guid[] | não | Pular é por usuário |
| ShownCount | int | não | |
| FirstShownAt / LastShownAt | DateTime | sim | |
| DecidedById / DecidedAt | | sim | |
| NotApplicableReason | NotApplicableReason (`DoneElsewhere`, `VehicleSold`, `WrongData`, `CustomerDeclined`, `Other`) | sim | |
| SnoozedUntil | DateTime | sim | |
| ServiceOrderId | Guid | sim | OS criada |
| OutboxMessageId | Guid | sim | |
| FinalMessage | text | sim | Texto enviado |
| ExpiresAt | DateTime | não | |

`IX(TenantId, Status, Priority, Score desc)`, `IX(TenantId, VehicleId, GeneratedAt desc)`.

### 2.14 Mensagens e notificações

#### NotificationRule → `notification_rules`
`EventKey` string(60) `UX(TenantId, EventKey)`; `Enabled` bool; `Channels` NotificationChannel[] (`InApp`, `WhatsAppCustomer`, `WhatsAppTeam`, `WhatsAppGroup`, `Email`); `Roles` UserRole[]; `FallbackRoles` UserRole[]? (usados quando nenhum usuário ativo de `Roles` existir no tenant — ex.: `parts_requested` com `Roles=[Stock]`, `FallbackRoles=[Receptionist]`); `GroupJid` string(60)?; `WindowKind` WindowKind (`Customer`, `Team`, `None`); `DedupeWindowMinutes` int? (`null` = 1× por entidade, janela infinita); `CoalesceMinutes` int (0 = não coalesce); `IsMarketing` bool; `Severity` NotificationSeverity (`Info`, `Warning`, `Critical`); `IsSystemDefault` bool.

#### MessageTemplate → `message_templates`
`EventKey`; `Channel` TemplateChannel (`WhatsApp`, `InApp`, `Email`); `Audience` Audience (`Customer`, `Team`); `Subject` string(160)? (e-mail/in-app título); `Body` text; `IsSystemDefault`; `UpdatedByUserId?`. `UX(TenantId, EventKey, Channel, Audience)`.

#### Notification → `notifications`
`UserId`; `EventKey`; `Title` string(120); `Body` string(500); `Severity`; `EntityType` string(40)?; `EntityId` Guid?; `Link` string(300) (obrigatório); `DedupeKey` string(200); `ReadAt?`. `IX(TenantId, UserId, ReadAt, CreatedAt desc)`; `UX(TenantId, UserId, DedupeKey) WHERE ReadAt IS NULL`.

#### OutboxMessage → `outbox_messages`
| Campo | Tipo | Nulo |
|---|---|---|
| Channel | OutboxChannel (`WhatsAppText`, `WhatsAppMedia`, `Email`) | não |
| Destination | string(160) | não (E.164 sem `+`, JID `@g.us` ou e-mail) |
| Body | text | não |
| MediaUrl / MediaType / MediaName | string | sim |
| EventKey | string(60) | não |
| EntityType / EntityId | | sim |
| CustomerId | Guid | sim |
| TemplateId | Guid | sim |
| IsMarketing | bool | não |
| DedupeKey | string(200) | não |
| ScheduledFor | DateTime | não |
| Status | OutboxStatus (`Pending`, `Sending`, `Sent`, `Retry`, `Failed`, `Cancelled`, `Suppressed`) | não |
| SuppressedReason | SuppressedReason (`OptOut`, `NoConsent`, `Dedupe`, `Limit`, `Coalesced`, `Cancelled`) | sim |
| Attempts | int | não |
| NextAttemptAt | DateTime | sim |
| LastError | string(400) | sim |
| ProviderMessageId | string(120) | sim |
| SentAt | DateTime | sim |
| CreatedByUserId | Guid | sim |

`IX(TenantId, Status, ScheduledFor)`, `IX(TenantId, CustomerId, CreatedAt desc)`, `IX(TenantId, DedupeKey, CreatedAt desc)`.

#### InboundMessage → `inbound_messages`
`FromNumber` string(13); `Text` text?; `ReceivedAt`; `RawJson` jsonb; `CustomerId?`; `MatchedServiceOrderId?`; `MatchedRadarSuggestionId?`; `Interpretation` string(20)? (`OptOut`, `Confirm`, `None`); `ProcessedAt?`. `IX(TenantId, FromNumber, ReceivedAt desc)`.

#### UserNotificationPreference → `user_notification_preferences` (P2)
`UserId`; `EventKey`; `InApp` bool; `WhatsApp` bool; `QuietStart`/`QuietEnd` TimeOnly?. `UX(TenantId, UserId, EventKey)`.

### 2.15 Integrações

#### IntegrationSetting → `integration_settings`
`Provider` string(20) (`uazapi`, `kyllm`, `plate`, `fipe`, `images`, `pix`, `storage`, `email`, `fiscal`, `webhooks`, `webpush`) `UX(TenantId, Provider)`; `Enabled` bool; `ConfigJson` jsonb (não secreto); `SecretsEncrypted` text (JSON cifrado AES); `SecretHints` jsonb (`{"token":"…a9f3"}`); `Status` IntegrationStatus (`Unknown`, `Ok`, `Error`); `StatusDetail` string(300)?; `LastCheckedAt?`; `PairedNumber` string(13)? (uazapi); `UnavailableUntil` DateTime? (KyLLM 402); `UpdatedByUserId?`.

#### AiCallLog → `ai_call_logs` (sem prompt nem resposta)
`UseCase` AiUseCase (`Radar`, `RadarRegenerate`, `Diagnosis`, `QuoteSuggest`, `MessageDraft`, `SurveyClassify`, `MaintenanceSchedule`, `Test`); `Model` string(40); `PromptTokens`, `CompletionTokens`, `TotalTokens` int; `DurationMs` int; `Status` AiCallStatus (`Ok`, `Error`, `Fallback`); `ErrorCode` string(40)?; `EntityType`/`EntityId`?; `UserId?`. `IX(TenantId, CreatedAt desc)`.

### 2.16 Estoque (opcional)

Fornecedor (`Supplier`) pertence ao catálogo (§2.5); o estoque só o referencia (`PurchaseOrder.SupplierId`).

#### StockMovement → `stock_movements` (imutável)
`PartId`; `Type` StockMovementType (`In`, `Out`, `Adjustment`, `Reservation`, `ReservationRelease`, `Return`); `Quantity` decimal(12,3) (sinal pelo tipo); `UnitCost` decimal(12,2)?; `BalanceAfter` decimal(12,3); `ReservedAfter` decimal(12,3); `ServiceOrderId?`; `QuoteItemId?`; `PurchaseOrderId?`; `PartRequestId?`; `Reason` string(200)?; `ActorId`. `IX(TenantId, PartId, CreatedAt desc)`.

#### PurchaseOrder → `purchase_orders` · PurchaseOrderItem → `purchase_order_items`
PO: `Number` int (`UX`); `SupplierId`; `Status` PurchaseOrderStatus (`Draft`, `Sent`, `PartiallyReceived`, `Received`, `Cancelled`); `ExpectedAt` DateOnly?; `ServiceOrderId?`; `Total`; `Notes`?; `ReceivedAt?`. Item: `PurchaseOrderId`; `PartId?`; `Description` string(200); `Quantity`; `ReceivedQuantity`; `UnitCost`; `PartRequestId?`.

### 2.17 Financeiro (opcional)

#### Payment → `payments`
`ServiceOrderId`; `ReceivableId?`; `Kind` PaymentKind (`Advance`, `Settlement`, `Refund`); `Method` PaymentMethod (`Pix`, `Cash`, `Debit`, `Credit`, `Transfer`, `Boleto`, `Check`, `Other`); `Amount`; `Installments` int (1); `FeePercent` decimal(5,2)?; `FeeAmount`?; `NetAmount`; `ChangeGiven` decimal(12,2)?; `PaidAt`; `Reference` string(80)? (txid/NSU); `Status` PaymentRecordStatus (`Paid`, `Refunded`, `Cancelled`); `ReceivedById`; `Notes`?.

#### PaymentCharge → `payment_charges` (2.17b, FIN-09)
`ServiceOrderId`; `CustomerId`; `ReceivableId?`; `Provider` PaymentProvider (`Static`, `Asaas`, `Stripe`); `Status` PaymentChargeStatus (`Pending`, `Paid`, `Expired`, `Cancelled`, `Failed`); `Method` PaymentMethod? (meio PEDIDO; nulo = o cliente escolhe na página do provedor — depois de pago, o meio que ele USOU); `Installments` int (1); `NetAmount`? (o que o provedor diz que vai cair); `CheckoutUrl`? (página do provedor; é o link que vai por WhatsApp e o único lugar onde cartão é digitado); `Amount`; `ProviderChargeId` string(120)? (`pay_…`/`pi_…`); `ProviderStatus` string(60)?; `TxId` string(40)?; `CopyPaste` text? (BR Code do PIX **ou** linha digitável do boleto — o uso é idêntico, copiar e colar); `QrImageBase64` text?; `ExpiresAt?`; `PaidAt?`; `PaymentId?`; `CreatedById?`. `IX(TenantId, ServiceOrderId, Status)`, `IX(TenantId, ProviderChargeId)`, `IX(TenantId, TxId)` + únicos PARCIAIS `ux_payment_charges_viva_por_os` (`status = 'Pending'`) e `ux_payment_charges_provider_id`.

É entidade própria, e não campos em `Payment`, porque a cobrança existe ANTES do pagamento e pode nunca virar um: guardar o QR num `Payment` obrigaria a criar pagamento "pendente", que somaria errado no caixa do dia. O QR é GRAVADO porque o provedor devolve o BR Code uma vez — pedir outro ao reabrir a tela criaria duas cobranças do mesmo saldo.

`Payment` ganhou `PaymentChargeId?` (cobrança que gerou a baixa) e `ReceiptFileKey?` (comprovante opcional do pagamento externo).

#### Receivable → `receivables`
`ServiceOrderId`; `CustomerId`; `InstallmentNumber`; `InstallmentCount`; `DueDate` DateOnly; `Amount`; `PaidAmount`; `Status` ReceivableStatus (`Pending`, `Paid`, `Overdue`, `Cancelled`); `AuthorizedById`; `PaidAt?`; `RemindersSent` int; `Notes`?. `IX(TenantId, Status, DueDate)`.

#### Commission → `commissions`
`UserId`; `ServiceOrderId`; `QuoteItemId?`; `BaseAmount`; `Percent` decimal(5,2); `Amount`; `Period` string(7) (`AAAA-MM`); `Status` CommissionStatus (`Pending`, `Approved`, `Paid`); `PaidAt?`. `IX(TenantId, UserId, Period)`.

### 2.18 Pesquisa

#### SatisfactionSurvey → `satisfaction_surveys`
`ServiceOrderId` `UX`; `CustomerId`; `MechanicId?`; `PublicTokenVersion` int; `SentAt?`; `AnsweredAt?`; `Score` short? (0–10); `Comment` text?; `Sentiment` string(10)? (IA-04); `Themes` string[]?; `FollowUpRequired` bool; `FollowUpDoneById?`; `FollowUpNotes`?; `ReviewLinkShownAt?`.

### 2.19 Relatórios

#### ScheduledReportRun → `scheduled_report_runs` (P2)
`ReportKey` string(30) (`daily_owner`, `weekly`, `agenda_today`, `yard_stale`); `RunDate` DateOnly; `SentAt`; `Destination` string(160); `SummaryJson` jsonb. `UX(TenantId, ReportKey, RunDate)`.


### 2.20 Níveis e Cliente+ (opcional, desligado) — `NIVEIS.md`

Quatro tabelas do lado cliente e três do lado equipe. Entidades PRÓPRIAS, e não colunas em `Customer`/`AppUser`: essas duas são de outros módulos (`clientes` e a fundação), e módulo não edita entidade de outro dono.

`Order` sai como coluna **`order`**, palavra reservada no PostgreSQL. O EF sempre delimita, então funciona; SQL escrito à mão precisa de `"order"`. Vale para `CustomerTier` e `TeamLevel` — se um dia virar `sort_order`, muda nos dois juntos.

#### CustomerTier → `customer_tiers`
`Name` string(40); `Order` int; `Color` string(20); `IsDefault` bool; `RulesJson` jsonb; `BenefitsJson` jsonb; `GraceDays` int; `IsActive` bool. **`UX(TenantId, Order)`**.
O degrau de ordem 1 é a base ("todo mundo"), não tem regra e não pode ser removido.

#### CustomerTierState → `customer_tier_states` (1:1 com o cliente)
`CustomerId`; `TierId?`; `ManualTierId?`; `ManualUntil?`; `ManualReason` string(400)?; `ManualById?`; `TierSince?`; `OutOfRuleSince?`; `IsVip` bool; `VipSince?`; **`VipManual` bool? (TRÊS estados: nulo = ninguém decidiu, true = marcado na mão, false = DESMARCADO na mão)**; `VipUntil?`; `VipReason` string(400)?; `VipById?`; `VipOutOfRuleSince?`; métricas congeladas (`SpentLast12m` decimal(12,2), `ServicesLast12m`, `MonthsAsCustomer`, `ActiveVehicles`, `PreventiveAdherence?`, `NpsAverage` decimal(4,2)?, `ConvertedReferrals`, `Overdue` bool); `Score` int; `CalculatedAt`.
**`UX(TenantId, CustomerId)`** (é o que garante o 1:1 no banco) · `IX(TenantId, TierId)` · `IX(TenantId, IsVip)` · `IX(TenantId, CalculatedAt)`.
`VipManual` com três estados existe porque NIVEIS §2.3 exige que a decisão humana seja gravada, e não só a marca: desmarcar na mão quem a regra marcaria tem de ficar desmarcado.

#### CustomerTierHistory → `customer_tier_history`
`CustomerId`; `Kind` string(10) (`Degrau`/`Vip`); `FromTierId?`; `ToTierId?`; `VipAfter` bool?; `Reason` string(400); `Automatic` bool; `ActorId?`; `ActorName` string(120)?; `ChangedAt`. `IX(TenantId, CustomerId, ChangedAt)` · `IX(TenantId, ChangedAt)`.
O motivo é guardado em **TEXTO** de propósito: a régua muda com o tempo, e só o id do degrau deixaria o histórico sem sentido depois que a oficina reescrevesse a regra. É por isso que `from_tier_id`/`to_tier_id` **não** têm FK — apagar um degrau é permitido, e o histórico continua legível.

#### CustomerVipSettings → `customer_vip_settings` (uma linha por oficina)
`Enabled` bool; `Name` string(40); `Color` string(20); `AutomaticEnabled` bool (**nasce `false`**); `RulesJson` jsonb; `BenefitsJson` jsonb; `GraceDays` int; `AnnounceToCustomer` bool. **`UX(TenantId)`**.

#### TeamLevel → `team_levels`
`Name` string(60); `Order` int; `Color` string(20); `RequirementsJson` jsonb; `EffectsJson` jsonb; `IsActive` bool. `IX(TenantId, Order)` · `IX(TenantId, IsActive)` — **nenhum único**: a escada é salva inteira e trocar dois degraus de posição é um swap, que quebraria no meio do `SaveChanges`.

#### TeamMemberProfile → `team_member_profiles` (1:1 com o usuário)
`UserId`; `TeamLevelId?`; `Points` int; `LevelSince?`; `Notes` string(500)?; métricas congeladas (`CompletedOrders`, `TimeAdherencePercent` decimal(6,2)?, `WarrantyReturnPercent`?, `ChecklistCompletePercent`?, `NpsAverage` decimal(4,2)?, `NpsAnswers`, `OnTimePercent`?); `MetricsJson` jsonb; `CalculatedAt?`; `SuggestedLevelId?`; `SuggestedReason` string(400)?; `SuggestedAt?`.
**`UX(TenantId, UserId)`** · `IX(TenantId, TeamLevelId)` · `IX(TenantId, SuggestedLevelId)`.
Os três campos `Suggested*` são a QUEDA que o job sugeriu e espera confirmação humana (NIVEIS §3.4): o worker nunca rebaixa sozinho.

#### TeamLevelHistory → `team_level_history`
`UserId`; `FromLevelId?`; `ToLevelId`; `Reason` string(400); `Automatic` bool; `ActorId?`; `ActorName` string(120); `ChangedAt`; `IsPromotion` bool. `IX(TenantId, UserId, ChangedAt)`. Sem FK para `team_levels`, pelo mesmo motivo do histórico do cliente.

### 2.21 Biblioteca técnica — `API.md` §26

#### TechnicalLink → `technical_links`
`Title` string(160); `Url` string(2048); `Kind` TechnicalLinkKind (string); `Brand` string(60)?; `ModelFamily` string(80)?; `YearFrom` int?; `YearTo` int?; `Category` VehicleCategory?; `System` string(40)?; `Notes` string(500)?; `UsageCount` int; `LastUsedAt?`; `CreatedByUserId?`; `IsActive` bool.
`IX(TenantId, IsActive, UsageCount, CreatedAt)` (o `WHERE`+`ORDER BY` da gaveta) · `IX(TenantId, Brand, ModelFamily)`. **Nenhum único** — e em especial **não** em `(TenantId, Url)`: a mesma página com recortes diferentes é caso legítimo, e o duplicado real (mesma URL + mesmo recorte) é recusado pelo serviço com `409`.

**Só LINK, nada hospedado.** Manual de serviço, diagrama elétrico e vista explodida são conteúdo licenciado (APIS-EXTERNAS-VERIFICADAS §8); guardar cópia põe a oficina em risco de direito autoral. **Campo nulo = "serve para qualquer veículo"**: link sem marca vale para todos, com marca e sem família vale para a marca inteira, `YearFrom`/`YearTo` nulos são intervalo aberto.
## 3. Máquina de estados da OS

Papéis: **O** Owner · **G** Manager · **R** Receptionist · **C** Sales · **M** Mechanic · **A** MechanicAssistant · **F** Finance · **E** Stock · **S** sistema · **Pub** cliente via link. `M*` = Mechanic só com `MechanicCanSendQuote`. "Resp." = mecânico responsável (`LeadMechanicId`) ou executor de item.

Regras gerais (valem para todas as transições):
1. A transição é validada no servidor por `ServiceOrderStateMachine.CanTransition(from, to, role, settings)` (Domain) — fonte única usada por endpoints, Kanban e testes. Inválida → 409 `{code:"transicao_invalida"}`; sem papel → 403 `sem_permissao`.
2. Toda transição grava `ServiceOrderStatusHistory`, atualiza `LastStatusChangeAt`, grava `ActivityLog` e publica o evento indicado na mesma transação.
3. `Delivered` e `Cancelled` são finais, exceto as reversões auditadas (T26, T27).
4. Serviço adicional descoberto na execução **não** muda o status: adiciona itens `Round+1` na Quote vigente e marca `HasPendingQuote` (RN-14).

| # | De → Para | Quem | Pré-condições | Efeitos colaterais | Eventos |
|---|---|---|---|---|---|
| T01 | (novo) → `Contact` | S (match do Radar, em nome de quem deu match), R, C, G, O (manual) | Cliente e veículo ativos; sem OS aberta para o veículo | `Number`, `Origin` (Radar/WalkIn), `QueueRole`, Quote v1 `Draft` (Radar: itens `Source=Radar`); vincula `RadarSuggestion` | `service_order.contact_opened` (fila), `radar.matched` (cliente, quando Radar) |
| T02 | (novo) → `Scheduled` | R, C, G, O (criar agendamento) | Cliente e veículo identificados | `Appointment` vinculado; `Origin=Appointment` | `appointment.created` |
| T03 | (novo) → `CheckedIn` | R, C, G, O, M (Nova entrada) | Placa/veículo e cliente (mínimo nome + telefone); queixa | `CheckInInspection` parcial; `VehicleMileageLog` (CheckIn); `CheckedInAt`; fotos `Pending`; consentimento transacional se novo cliente; `CheckInIncomplete=true` até completar | `service_order.checked_in` (cliente, mecânico se atribuído), `service_order.assigned` (se atribuído) |
| T04 | `Contact` → `Scheduled` | R, C, G, O | Via `POST /api/agenda {osId}` ou `POST /api/os/{id}/transicao {para:"Scheduled", dados:{data, inicio, minutos, baiaId?, mecanicoId?}}` — nunca cria outra OS para o veículo | Cria `Appointment` vinculado (`ServiceOrderId`; `Source=Radar` quando origem Radar); `Origin` da OS preservado; `AppointmentId` preenchido | `appointment.created` |
| T05 | `Contact` → `CheckedIn` | R, C, G, O, M | Wizard pré-preenchido | Igual a T03; se Quote `IsEstimate` pré-aprovada → segue T09 | `service_order.checked_in` |
| T06 | `Contact` → `Cancelled` | R, C, G, O; S após `RadarContactAutoCancelDays` | Motivo obrigatório (`sem_retorno`, `nao_quer`, `outro`) | Sugestão do Radar mantém `Matched`; veículo volta ao ciclo após cooldown | `service_order.cancelled` (só equipe) |
| T07 | `Scheduled` → `CheckedIn` | R, C, G, O, M ("Chegou") | — | `Appointment.Status=Arrived`; igual a T03 | `service_order.checked_in` |
| T08 | `Scheduled` → `Cancelled` | R, C, G, O | Motivo (`no_show`, `cliente_desistiu`, `outro`) | `Appointment` → `NoShow`/`Cancelled`; lembrete de reagendar em no-show | `appointment.no_show` ou `appointment.rescheduled_or_cancelled` |
| T09 | `CheckedIn` → `Approved` | S | Quote `IsEstimate` com ≥ 1 item pré-aprovado confirmada na entrada ("Confirmar orçamento") | Quote vira formal (`IsEstimate=false`, `Status=Approved`/`PartiallyApproved`, `SentAt=DecidedAt=agora`, `DecisionChannel` da pré-aprovação) | `quote.approved` |
| T10 | `CheckedIn` → `Diagnosing` | M, A, G, O | — (automático ao iniciar `WorkLog` Diagnosis) | — | — |
| T11 | `CheckedIn` → `QuoteSent` | R, C, G, O, M* | Quote `Draft` com ≥ 1 item; fotos mínimas se `RequireCheckInPhotos`; check-in completo se `RequireFullCheckIn` | Quote `Sent`, `ValidUntil`; `SentAt` | `quote.sent` |
| T12 | `CheckedIn` → `Cancelled` | R, G, O | Motivo | — | `service_order.cancelled` |
| T13 | `Diagnosing` → `QuoteSent` | R, C, G, O, M* | Igual a T11 | Fecha `WorkLog` Diagnosis aberto | `quote.sent`, `service_order.diagnosis_done` |
| T14 | `Diagnosing` → `Cancelled` | R, G, O | Motivo | — | `service_order.cancelled` |
| T15 | `QuoteSent` → `Approved` | Pub (link), R, C, G, O (manual com canal + evidência) | ≥ 1 item `Approved`; recusa de item `Safety` com `SafetyRejectionConfirmed` | Quote `Approved` ou `PartiallyApproved`; `AcceptanceRecord` QuoteApproval; totais recalculados; reservas de estoque (se ligado); itens `Rejected`/`Deferred` viram sinais do Radar | `quote.approved` ou `quote.partially_approved` |
| T16 | `QuoteSent` → `QuoteSent` | R, C, G, O, M* | Nova versão (`Superseded` na anterior, itens aprovados copiados) ou reenvio | `Version+1` | `quote.sent` |
| T17 | `QuoteSent` → `Ready` | R, G, O ("Liberar sem serviço") | Quote `Rejected`/`Expired` e carro no pátio | `ReadyAt`; sem itens aprovados | `service_order.ready` |
| T18 | `QuoteSent` → `Cancelled` | R, C, G, O | Motivo (`recusa_total`, `desistencia`) + `motivoRecusa` (`QuoteRejectionReason`) e `observacaoRecusa?` | Quote `Rejected` com `RejectionReason`/`RejectionNote` | `quote.rejected` (equipe), `service_order.cancelled` |
| T19 | `Approved` → `InProgress` | M, A, G, O | — (automático ao iniciar `WorkLog` Work) | Baixa reservas em uso (Estoque) | `service_order.in_progress` |
| T20 | `Approved` → `WaitingParts` | M, A, E, R, G, O (igual a T22); S quando o `PartRequest` `Blocking` é criado — aplica T20/T22 em nome de quem pediu (RN-23) | `PartRequest` `Blocking` ou item `ThirdParty` enviado | Itens `Blocked` com `BlockReason` | `service_order.waiting_parts` |
| T21 | `Approved` → `Cancelled` | G, O | Motivo | Libera reservas; estorna sinal (`Refund`) se houver | `service_order.cancelled` |
| T22 | `InProgress` → `WaitingParts` | M, A, E, G, O | Igual a T20 | Pausa `WorkLog` com `PauseReason=WaitingPart` | `service_order.waiting_parts` |
| T23 | `InProgress` → `Ready` | M resp., G, O | Todos os itens aprovados `Done` ou `Skipped` com motivo; checklist obrigatório completo; foto "depois" se exigida; nenhum `Round` pendente sem decisão (ou decidido como `Rejected`) | `ReadyAt`; fecha `WorkLog` abertos; estoque `Out` definitivo dos itens `Done` | `service_order.ready` |
| T24 | `InProgress` → `Cancelled` | G, O | Motivo | Igual a T21 | `service_order.cancelled` |
| T25 | `WaitingParts` → `InProgress` | M, A, E, R, G, O | Peça recebida/terceiro retornou (`PartRequest` → `Delivered`) | Itens desbloqueados | `service_order.parts_received` |
| T25b | `WaitingParts` → `Cancelled` | G, O | Motivo | Cancela compras vinculadas em `Draft`/`Sent`; libera reservas | `service_order.cancelled` |
| T26 | `Ready` → `Delivered` | R, F, G, O; M se `MechanicCanDeliver` | `MileageOut` ≥ `MileageIn` (ou correção); `AcceptanceRecord` Delivery (qualquer método: `ScreenSignature`, `PublicLink` — assinado pelo cliente em `/p/os/{token}` › "Assinar termo de entrega" e concluído pela tela interna —, `ThirdParty`, `Refused` com testemunha); com Financeiro: `PaidTotal` ≥ `Total` ou `Receivable` autorizado (`PaymentStatus=Later`) | `DeliveredAt`; `VehicleMileageLog` Delivery; `ServiceWarranty` por item `Done`; `MaintenanceRecord` por item com tipo; `MaintenancePlan` recalculado; `Commission` (se ligado); `Customer.LastVisitAt`; lembretes (follow-up D+3, manutenção); pesquisa (D+1); garantia original `Claimed` em retorno | `service_order.delivered`, `survey.sent` (agendado), `post_delivery.follow_up` (agendado), `payment.pending` (se `Later`) |
| T27 | `Ready` → `InProgress` | M, G, O | Retrabalho antes de entregar | `WorkLog` `Rework` | — |
| T28 | `Delivered` → `InProgress` | G, O | ≤ 7 dias após `DeliveredAt`; justificativa | `DeliveredAt` preservado em histórico; ActivityLog `Highlight`; garantias e comissões revisadas ao reentregar | `service_order.reopened` |
| T29 | `Cancelled` → status anterior | G, O | ≤ 24 h após `CancelledAt`; justificativa | Restaura reservas quando possível; ActivityLog `Highlight` | `service_order.reopened` |

Mudanças de dados que não são transição mas têm regra: atribuir/trocar mecânico (`service_order.assigned`); alterar `PromisedAt` em OS aberta (`service_order.eta_changed`, motivo obrigatório); `Round+1` (`quote.additional_pending` à equipe; `quote.additional_authorization` ao cliente quando enviado).

## 4. Regras de negócio (RN)

**Clientes e veículos**
- RN-01 Cliente mínimo = nome + telefone. Telefone normalizado por `Telefone.Normalizar` (só dígitos; nacional com DDD válido ganha `55`; celular tem 9º dígito; lista de DDDs copiada do `WhatsAppSender.cs` do Koryum). Telefone duplicado avisa e não bloqueia.
- RN-02 CPF/CNPJ validados por dígito verificador; únicos por tenant quando preenchidos.
- RN-03 Placa normalizada (maiúscula, sem hífen). `AAA9A99` → `Mercosul`; `AAA9999` → `Old`; outro texto ≤ 10 → `Foreign`; vazio → `None`. Só um veículo `Active` por placa no tenant.
- RN-04 VIN: 17 caracteres, sem I/O/Q. RENAVAM: 11 dígitos com DV. Ambos opcionais.
- RN-05 `ModelFamily` = primeira palavra do nome FIPE; se tiver ≤ 3 caracteres ou for numérica (ex.: "208", "C3"), junta a segunda palavra. Editável.
- RN-06 Km menor que o último registro: aviso não bloqueante; ao confirmar, grava `IsCorrection=true` com motivo. Média diária = (km₂ − km₁)/dias entre os dois últimos registros não-correção com ≥ 30 dias de distância; sem isso, `DefaultDailyKm`. Km projetado = último km + média × dias desde o registro.
- RN-07 Transferir veículo de cliente mantém `VehicleMileageLog`, `MaintenancePlan`, `MaintenanceRecord`, `ServiceWarranty` e OS passadas no veículo; grava ActivityLog em veículo e nos dois clientes.
- RN-08 Consentimento: `Transactional` nasce `Granted` ao cadastrar cliente com `PhoneIsWhatsApp` (fonte `Registration`, evidência "cadastro na recepção"). `Marketing` só com registro explícito (`CheckIn` via `AcceptanceRecord`, `Reception`, `PublicLink`, `Import`). Opt-out grava `Granted=false` e recalcula flags; o `OutboxWorker` reconfere no envio.

**Catálogo e preços**
- RN-09 Preço de mão de obra `Hourly` = `DefaultHourlyRate` × minutos/60 no momento de adicionar ao orçamento (depois é editável no item).
- RN-10 Peça: `SalePrice` informado ou `CostPrice × (1 + MarkupPercent/100)`. Mecânico nunca vê `CostPrice`.
- RN-11 Kit explode em itens independentes; cada item guarda `KitId` para relatório.

**Orçamento**
- RN-12 Total do item = `Quantity × UnitPrice − Discount`; `Discount` tipo item entra negativo. Totais da OS = soma dos itens `Approved` da Quote vigente por tipo; `ThirdParty` compõe `ThirdPartyTotal` (exibido como "Serviços de terceiros").
- RN-13 Desconto efetivo (itens + item `Discount`) acima de `MaxDiscountPercentWithoutApproval` exige papel G/O → 400 `desconto_requer_aprovacao` para os demais. Desconto contratual do cliente é sugerido como item `Discount` (`Source=Manual`, descrição "Desconto contratual X %").
- RN-14 Round: durante `InProgress`/`WaitingParts`, itens novos entram com `Round = CurrentRound+1` e `ApprovalStatus=Pending`; `HasPendingQuote=true`; enviar o round ao cliente usa o mesmo link (`quote.additional_authorization`); decisão por item zera `HasPendingQuote` quando nenhum `Pending` restar. Rounds não regridem o status.
- RN-15 Nova versão: só quando a Quote vigente está `Rejected`/`Expired` ou por ação explícita antes de qualquer aprovação; a anterior vira `Superseded`; itens `Approved` são copiados com o mesmo `ApprovalStatus`.
- RN-16 Aprovação parcial: `Approved` ≥ 1 item e algum `Rejected`/`Deferred` → Quote `PartiallyApproved`; todos aprovados → `Approved`; nenhum aprovado → `Rejected`.
- RN-17 Recusar item `Urgency=Safety` exige confirmação explícita ("Entendo que este item é de segurança") gravada em `SafetyRejectionConfirmed` e no `DocumentHash` do aceite.
- RN-18 `ValidUntil = SentAt + QuoteValidityDays`. Worker diário marca `Expired` quando passou e a Quote segue `Sent`.
- RN-19 Estimativa (`IsEstimate`): permitida só em OS `Contact`/`Scheduled`; o link mostra "estimativa sujeita a avaliação"; pré-aprovação grava `ApprovalStatus` nos itens e `AcceptanceRecord` com `DecisionChannel`, sem mudar o status da OS; T09 converte.
- RN-20 `ThirdParty`: `CostPrice` obrigatório; não gera comissão; `Done` só quando o terceiro devolveu (ação "Retornou do terceiro"); conta no relatório de margem.

**Execução**
- RN-21 Um `WorkLog` aberto por usuário; abrir outro fecha o anterior com `PauseReason=OtherJob`. Relógio do servidor; `Minutes` calculado no fechamento; manual exige `Notes`.
- RN-22 Primeiro `WorkLog` Work da OS em `Approved` dispara T19. `WorkLog` Diagnosis em `CheckedIn` dispara T10.
- RN-23 `PartRequest` `Blocking` dispara T20/T22 e pausa o `WorkLog` do solicitante; `Delivered` do último pedido bloqueante dispara T25.
- RN-24 Item `Skipped` exige `SkipReason`, zera sua participação no total e na comissão; se tiver `MaintenanceTypeId`, não gera `MaintenanceRecord` e o Radar o trata como item adiado.
- RN-25 Checklist `Replace`/`Attention` com `MaintenanceTypeId` ou `SuggestedCatalogItemId` oferece "Adicionar ao orçamento" (item `Source=Checklist`, `Urgency` = `Safety` se o tipo for `Safety`, senão `Recommended`).

**Entrega, garantia, manutenção**
- RN-26 Entrega: `MileageOut` ≥ `MileageIn` (ou correção auditada); `AcceptanceRecord` Delivery obrigatório em qualquer método; com Financeiro ligado, `PaidTotal ≥ Total` ou `Receivable` autorizado por G/O/F; sem Financeiro, toggle informativo `PaymentStatus=NotApplicable`.
- RN-27 Garantia por item `Done` de tipo `Labor`, `Part`, `ThirdParty`: `EndsAt = DeliveredAt + WarrantyDays` (item → catálogo → `DefaultWarrantyDays`), `EndKm = MileageOut + WarrantyKm` (idem). Expira na primeira condição atingida.
- RN-28 Retorno em garantia: OS `Origin=Warranty` com `WarrantyOfServiceOrderId`; itens `IsCoveredByWarranty=true` com `UnitPrice=0` por padrão (editável para o que não está coberto); garantia original `Claimed` em `Delivered`; conta como retrabalho do mecânico da OS original.
- RN-29 `MaintenanceRecord` é criado em `Delivered` para cada item `Done` com `MaintenanceTypeId` (`Source=ServiceOrder`, `Mileage=MileageOut`); atualiza `MaintenancePlan.LastDone*` e recalcula.
- RN-30 Plano: `NextDueKm = LastDoneKm + IntervalKm`; `NextDueAt = LastDoneAt + IntervalMonths`. Status: `NoRecord` sem última execução; `Overdue` se km projetado ≥ `NextDueKm` ou hoje ≥ `NextDueAt`; `DueSoon` se faltar ≤ `MaintenanceDueSoonKm` ou ≤ `MaintenanceDueSoonDays`; senão `Ok`. Tipos com `RequiresTimingBelt=true` só se aplicam a `HasTimingBelt != false`; `AppliesToFuel` filtra por combustível. Recalculado pelo `MaintenanceWorker` (02:00) e ao gravar km, OS entregue ou registro declarado.
- RN-31 Pronto não retirado: in-app Recepção 24 h após `ReadyAt`; WhatsApp ao cliente em `ReadyNotCollectedWhatsAppHours` e a cada 3 dias, máximo 3 mensagens. Diária de pátio (P2) é item `Fee` adicionado manualmente.
- RN-32 `PromisedAt` vencido + `PromisedAtOverdueGraceMinutes` → `service_order.promised_at_overdue` (1× por OS; com `CustomerWaiting` o alerta sai sem tolerância).

**Mensagens**
- RN-33 Mensagens transacionais (`IsMarketing=false`: check-in, orçamento, aprovado, pronto, entrega, pagamento, agendamento, pesquisa) exigem `WhatsAppTransactionalAllowed`; marketing (`Radar`, `maintenance.due`, `customer.birthday`) exige `WhatsAppMarketingAllowed` e respeita `MarketingMaxPerCustomerPerWeek`. Toda mensagem de marketing termina com a frase de opt-out contendo `{{link.optout}}`.
- RN-34 Janela: cliente `SendWindowStart`–`SendWindowEnd` no fuso do tenant, todos os dias; reativa (resposta a ação do próprio cliente nos últimos 10 min) até `ReactiveWindowEnd`; equipe `TeamWindowStart`–`TeamWindowEnd`; grupo sem janela em dia útil; in-app e e-mail sempre.
- RN-35 Dedupe: `DedupeKey = tenant|evento|entidade|destino|canal`; repetição dentro de `DedupeWindowMinutes` → `Suppressed(Dedupe)`. Coalescência por OS: dois eventos ao mesmo cliente em `CoalesceMinutes` (30) → só o último sai (`Suppressed(Coalesced)` no anterior), exceto `quote.sent`, `service_order.ready` e `payment.received`. `DedupeWindowMinutes=null` = 1× por entidade (janela infinita).

**Radar** — ver §5. **Segurança** — ver `REQUISITOS.md` FUN-09..FUN-13 e `INTEGRACOES.md` §8.

## 5. Radar — regras

### 5.1 Universo e exclusões (avaliadas na geração e revalidadas no Match)
Entra na avaliação: veículo `Status=Active`, `RadarExcluded=false`, cliente `IsActive` com telefone. Excluído quando:
1. Existe OS do veículo em status ≠ `Delivered`/`Cancelled`, ou `Appointment` futuro (`Scheduled`/`Confirmed`).
2. Sugestão `Matched` para o veículo há < `RadarVehicleCooldownDays` (30).
3. Cliente recebeu mensagem `IsMarketing` há < `RadarCustomerCooldownDays` (15) ou já atingiu `MarketingMaxPerCustomerPerWeek`.
4. Sugestão ativa (`Queued`/`Snoozed`) já existe para o veículo; `Snoozed` até a data.
5. Sugestão `Expired` sem match há < `RadarReentryAfterExpireDays` (14).
6. `NotApplicable` para o mesmo código de sinal há < 180 dias (o sinal é descartado; outros sinais podem gerar sugestão).
7. Mesmo cliente duas vezes no mesmo lote (fica o veículo de maior score).
Cliente **sem** WhatsApp/consentimento de marketing **entra** com `Sendable=false` (card mostra "sem autorização para WhatsApp"; Match vira "Registrar contato"); para esses não se chama IA (`AiFallback=true`).

### 5.2 Sinais (código · faixa · condição · origem exibida no chip)
| Código | Faixa | Condição | Origem |
|---|---|---|---|
| `brake_pads_overdue` | Crítica | Plano `BrakePads` `Overdue`, ou `ChecklistResult` `Attention`/`Replace` em item com `MaintenanceType=BrakePads` sem `MaintenanceRecord` posterior | plano / checklist (OS, data) |
| `timing_belt_overdue` | Crítica | `HasTimingBelt != false` e (plano `TimingBelt` `Overdue`, ou `NoRecord` com km ≥ 60.000 ou idade ≥ 5 anos) | plano |
| `brake_fluid_overdue` | Crítica | `BrakeFluid` `Overdue`, ou `NoRecord` em veículo com ≥ 2 OS entregues | plano |
| `tires_worn` | Crítica | Checklist pneu `Replace` (ou `TwiOk=false`) sem item `Tires` `Done` depois | checklist |
| `safety_item_rejected` | Crítica | `QuoteItem` `Urgency=Safety` `Rejected`/`Deferred`/`Skipped` há ≥ 30 dias sem OS posterior cobrindo o mesmo `MaintenanceType`/serviço | orçamento (OS, data) |
| `safety_checklist_replace` | Crítica | Qualquer `Replace` em item com tipo `Criticality=Safety` não coberto depois | checklist |
| `oil_overdue` | Alta | `OilChange` ou `OilFilter` `Overdue` | plano |
| `filters_overdue` | Alta | `AirFilter`, `FuelFilter` ou `CabinFilter` `Overdue` | plano |
| `spark_plugs_overdue` | Alta | `SparkPlugs` `Overdue` (não Diesel/Elétrico) | plano |
| `battery_aging` | Alta | `Battery` ≥ 36 meses desde última troca, ou checklist "bateria" `Attention`/`Replace` | plano / checklist |
| `general_inspection_overdue` | Alta | `GeneralInspection` `Overdue` e nenhuma OS entregue no intervalo | plano |
| `recommended_item_rejected` | Alta | Item `Recommended` `Rejected`/`Deferred`/`Skipped` há ≥ 30 dias não coberto | orçamento |
| `customer_reactivation` | Alta | Cliente com ≥ 2 OS entregues e sem visita há > 12 meses | cliente |
| `plan_due_soon` | Média | Qualquer plano `DueSoon` | plano |
| `alignment_overdue` | Média | `Alignment`, `Balancing` ou `TireRotation` `Overdue` | plano |
| `coolant_overdue` | Média | `Coolant` `Overdue` | plano |
| `transmission_fluid_overdue` | Média | `TransmissionFluid` `Overdue` (câmbio automático/CVT) | plano |
| `no_record_high_km` | Média | Tipo com intervalo em km `NoRecord` e km projetado ≥ 2× intervalo (máx. 2 por sugestão) | plano |
| `warranty_expiring` | Média | `ServiceWarranty` `Active` expirando em ≤ 15 dias | garantia |
| `seasonal` | Média | `AcService` set–nov; `Wipers`/`Tires` em período de chuva (configurável; padrão dez–mar); GNV: inspeção do cilindro > 12 meses | calendário |
| `relationship_touch` | Baixa | Nenhum contato (mensagem ou OS) há > 6 meses e nenhum sinal acima | cliente |
| `mileage_stale` | Baixa | `MileageUpdatedAt` há > 6 meses (pede km atual) | veículo |
| `review_request` | Baixa | NPS ≥ 9 nos últimos 60 dias sem `ReviewLinkShownAt` e `GoogleReviewUrl` configurado | pesquisa |

`Priority` da sugestão = maior faixa entre os sinais. Cada sinal grava em `SignalsJson`: `code`, `priority`, `label` (pt-BR, ≤ 40 chars, ex.: "Último óleo há 11 meses"), `detail`, `sourceEntityType`, `sourceEntityId`, `sourceDate`.

### 5.3 Pontuação
`Score = base + extras + confiança + ticket − penalidades + aleatório`
- base: Crítica 400 · Alta 300 · Média 200 · Baixa 100.
- extras: +10 por sinal além do primeiro (máx. +60).
- confiança (0–30): +15 se ≥ 2 OS entregues; +15 se km atualizado há < 90 dias.
- ticket (0–20): soma dos preços dos serviços sugeridos: < R$ 200 → 0; 200–500 → 10; > 500 → 20.
- penalidades: NPS ≤ 6 nos últimos 60 dias −20 (e sugestão direcionada à fila `Sales`); veículo > 15 anos sem OS há > 2 anos −10; cliente com ≥ 2 mensagens de marketing sem resposta nos últimos 90 dias −15.
- aleatório 0–40 (semente = `BatchId` + `VehicleId`, estável no lote).

### 5.4 Seleção e ordem
1. Todas as sugestões Crítica entram primeiro (até `RadarDailyLimit`).
2. Vagas restantes: amostragem aleatória ponderada com peso `score^1.5` entre Alta/Média/Baixa.
3. Ordem de exibição por usuário: Crítica nas 3 primeiras posições; o resto embaralhado com semente `userId + data`, estável durante o dia; sugestões em `SkippedByUserIds` do usuário não aparecem para ele.
4. Refil: ao abrir `/radar`, se `Queued` visíveis ao usuário < 10, gera até 10 na hora (regras síncronas; texto de template como placeholder; IA em background substitui).

### 5.5 Validade e estados
- `ExpiresAt = GeneratedAt + RadarSuggestionTtlDays` (7). Worker marca `Expired`; o veículo volta após `RadarReentryAfterExpireDays` se os sinais persistirem.
- `Snoozed` (7/30/90, padrão 30) volta a `Queued` no vencimento se ainda elegível (revalidação completa).
- `NotApplicable` exige motivo: `DoneElsewhere` → `MaintenanceRecord(Declared)` para os tipos dos sinais + recálculo; `VehicleSold` → `Vehicle.Status=Sold`; `WrongData` → abre ficha e marca sinais do lote como descartados; `CustomerDeclined` → `CustomerConsent(Marketing, false, Source=Reception)`. Três `NotApplicable` seguidos no mesmo código de sinal no tenant → evento `radar.rule_review` (NOTIFICACOES §3: in-app ao Gerente/Dono com link para Configurações › Manutenção; dedupe 30 dias por sinal) e entrada em `GET /api/radar/regras/alertas`.
- Match revalida: sugestão `Queued`/`Snoozed`, veículo sem OS aberta, consentimento se for enviar, estado da instância (só informativo). Falha → 409 `{code:"sugestao_invalida", motivo}`.

### 5.6 Métricas por sugestão
`ShownCount`, pulos (tamanho de `SkippedByUserIds`), `Matched`, `CustomerRepliedAt` da OS, OS → `Scheduled`/`CheckedIn` (respondida), OS → `Delivered` (convertida) e receita (`Total` da OS). Base do relatório "Funil do Radar".

## 6. Plano de manutenção preventiva padrão (seed de `MaintenanceType`)

| Código | Nome | Km | Meses | Criticidade | Combustíveis | Exige correia dentada |
|---|---|---|---|---|---|---|
| `OilChange` | Troca de óleo do motor | 10.000 | 12 | Engine | todos exceto Electric | não |
| `OilFilter` | Filtro de óleo | 10.000 | 12 | Engine | todos exceto Electric | não |
| `AirFilter` | Filtro de ar do motor | 20.000 | 24 | Engine | todos exceto Electric | não |
| `FuelFilter` | Filtro de combustível | 20.000 | 24 | Engine | Gasoline, Ethanol, Flex, Diesel, Cng | não |
| `CabinFilter` | Filtro de cabine (ar-condicionado) | 15.000 | 12 | Comfort | todos | não |
| `SparkPlugs` | Velas de ignição | 40.000 | 48 | Engine | Gasoline, Ethanol, Flex, Cng, Hybrid | não |
| `TimingBelt` | Correia dentada | 60.000 | 60 | Safety | todos exceto Electric | sim |
| `AccessoryBelt` | Correia de acessórios (alternador) | 60.000 | 60 | Engine | todos exceto Electric | não |
| `BrakePads` | Pastilhas de freio (inspeção a cada 10.000) | 30.000 | — | Safety | todos | não |
| `BrakeDiscs` | Discos de freio | 60.000 | — | Safety | todos | não |
| `BrakeFluid` | Fluido de freio | — | 24 | Safety | todos | não |
| `Coolant` | Líquido de arrefecimento | 40.000 | 24 | Engine | todos exceto Electric | não |
| `TransmissionFluid` | Óleo do câmbio automático/CVT | 60.000 | 48 | Engine | todos | não |
| `Battery` | Bateria | — | 36 | Engine | todos | não |
| `Alignment` | Alinhamento | 10.000 | 12 | Safety | todos | não |
| `Balancing` | Balanceamento | 10.000 | — | Comfort | todos | não |
| `TireRotation` | Rodízio de pneus | 10.000 | — | Comfort | todos | não |
| `Tires` | Pneus | 50.000 | 60 | Safety | todos | não |
| `Shocks` | Amortecedores | 60.000 | — | Safety | todos | não |
| `Wipers` | Palhetas do limpador | — | 12 | Safety | todos | não |
| `AcService` | Higienização/revisão do ar-condicionado | — | 12 | Comfort | todos | não |
| `CngInspection` | Inspeção do cilindro GNV | — | 12 | Safety | Cng | não |
| `GeneralInspection` | Revisão geral | 10.000 | 12 | Engine | todos | não |

Regras do seed: `IsSystemDefault=true`, editável por oficina (intervalos e ativo); `AppliesToFuel` nulo = todos; "Restaurar padrão" só recria os que faltam. O catálogo semeado liga cada serviço ao seu tipo (`MaintenanceTypeId`), por exemplo "Troca de óleo e filtro" → `OilChange` + `OilFilter` (kit "Troca de óleo completa"), "Revisão 10 mil" → `GeneralInspection` (kit), "Alinhamento e balanceamento" → `Alignment` + `Balancing`.

## 7. Enums (nome C# · valores)

`UserRole`: Owner, Manager, Receptionist, Sales, Mechanic, MechanicAssistant, Finance, Stock ·
`ServiceOrderStatus`: Contact, Scheduled, CheckedIn, Diagnosing, QuoteSent, Approved, InProgress, WaitingParts, Ready, Delivered, Cancelled ·
`ServiceOrderOrigin`: WalkIn, Appointment, Radar, Portal, Warranty ·
`ServiceOrderPriority`: Normal, High, Urgent ·
`PaymentStatus` (OS, derivado): Pending, Partial, Paid, Later, NotApplicable ·
`FiscalDocumentType`: None, NFSe, NFe, Cupom ·
`NoteVisibility`: Internal, Customer ·
`CustomerType`: Individual, Company · `PreferredChannel`: WhatsApp, Phone, Email, None ·
`ConsentChannel`: WhatsApp, Email · `ConsentPurpose`: Transactional, Marketing · `ConsentSource`: Registration, CheckIn, PublicLink, Reception, Import, Inbound ·
`PlateFormat`: Mercosul, Old, Foreign, None · `VehicleCategory`: Car, Pickup, Suv, Motorcycle, LightUtility, Van · `FuelType`: Gasoline, Ethanol, Flex, Diesel, Cng, Hybrid, Electric, Other · `Transmission`: Manual, Automatic, Cvt, Automated · `VehicleStatus`: Active, Sold, Wrecked, Inactive · `MileageSource`: CheckIn, Delivery, Manual, Customer, Import, Radar ·
`PriceType`: Fixed, Hourly ·
`QuoteStatus`: Draft, Sent, PartiallyApproved, Approved, Rejected, Expired, Superseded · `QuoteRejectionReason`: TooExpensive, WillThink, Elsewhere, Other · `QuoteItemType`: Labor, Part, Fee, Discount, ThirdParty · `QuoteItemSource`: Manual, Kit, Radar, Ai, Checklist, Warranty · `Urgency`: Safety, Recommended, Optional · `ApprovalStatus`: Pending, Approved, Rejected, Deferred · `PartSourcing`: Stock, Purchase, CustomerSupplied · `ExecutionStatus`: NotStarted, InProgress, Blocked, Done, Skipped · `BlockReason`: Part, ThirdParty, Approval · `DecisionChannel`: PublicLink, Counter, WhatsApp, Phone, InPerson ·
`AcceptanceKind`: CheckIn, QuoteApproval, Delivery · `AcceptanceMethod`: ScreenSignature, PublicLink, ManualEvidence, ThirdParty, Refused ·
`ContactChannel`: Phone, WhatsApp, InPerson · `ContactResult`: NoAnswer, WillThink, WantsSchedule, NotInterested, Other ·
`DamageType`: Scratch, Dent, Crack, Paint, Missing, Wear · `DamageSeverity`: Light, Medium, Severe ·
`TechnicalLinkKind`: Manual, Diagrama, VistaExplodida, Torque, Boletim, ProcedimentoProprio, Video, Outro (biblioteca técnica, API §26; `procedimento_proprio` é o único conteúdo que a oficina de fato produz, e com o tempo vira o acervo da casa) ·
`AttachmentKind`: Photo, Video, Document, Signature, ApprovalEvidence, Invoice, Other · `AttachmentStage`: CheckIn, Diagnosis, Execution, Delivery, Other · `PhotoSlot`: **FrontLeft, FrontRight, RearRight, RearLeft** (os quatro cantos em três quartos — são os slots-guia do wizard, nesta ordem, que é a volta ao redor do carro), Dashboard, Front, Rear, Left, Right (retas; seguem válidas e usadas por fotos já gravadas), Damage, Other · `UploadStatus`: Pending, Uploaded, Failed ·
`WorkLogType`: Diagnosis, Work, Rework · `WorkLogSource`: Timer, Manual · `PauseReason`: WaitingPart, WaitingApproval, Break, OtherJob, Other ·
`PartRequestUrgency`: Normal, Blocking · `PartRequestStatus`: Requested, Picked, Delivered, Cancelled ·
`ChecklistKind`: CheckIn, Inspection · `ChecklistState`: Ok, Attention, Replace, Missing, NotChecked ·
`BayType`: Lift, Pit, Alignment, Floor, Outdoor, Bodyshop · `AppointmentStatus`: Scheduled, Confirmed, Arrived, NoShow, Cancelled · `AppointmentSource`: Phone, WhatsApp, WalkIn, Radar, Portal ·
`MaintenanceCriticality`: Safety, Engine, Comfort · `PlanStatus`: Ok, DueSoon, Overdue, NoRecord · `LastSource`: ServiceOrder, Declared, Unknown · `RecordSource`: ServiceOrder, Declared, Imported, Radar · `ScheduleSource`: Table, Ai ·
`WarrantyStatus`: Active, Expired, Claimed, Void ·
`ReminderType`: MaintenanceDue, PostDeliveryFollowUp, QuoteFollowUp, WarrantyExpiring, Birthday, AppointmentReminder, ReadyNotCollected, MileageUpdate, ContactFollowUp, Custom · `ReminderChannel`: WhatsApp, InApp, Both · `ReminderStatus`: Pending, Sent, Done, Cancelled, Snoozed ·
`RadarPriority`: Critical, High, Medium, Low · `RadarSuggestionStatus`: Queued, Matched, Snoozed, NotApplicable, Expired · `NotApplicableReason`: DoneElsewhere, VehicleSold, WrongData, CustomerDeclined, Other ·
`NotificationChannel`: InApp, WhatsAppCustomer, WhatsAppTeam, WhatsAppGroup, Email · `WindowKind`: Customer, Team, None · `NotificationSeverity`: Info, Warning, Critical · `TemplateChannel`: WhatsApp, InApp, Email · `Audience`: Customer, Team ·
`OutboxChannel`: WhatsAppText, WhatsAppMedia, Email · `OutboxStatus`: Pending, Sending, Sent, Retry, Failed, Cancelled, Suppressed · `SuppressedReason`: OptOut, NoConsent, Dedupe, Limit, Coalesced, Cancelled ·
`IntegrationStatus`: Unknown, Ok, Error · `AiUseCase`: Radar, RadarRegenerate, Diagnosis, QuoteSuggest, MessageDraft, SurveyClassify, MaintenanceSchedule, Test · `AiCallStatus`: Ok, Error, Fallback ·
`StockMovementType`: In, Out, Adjustment, Reservation, ReservationRelease, Return · `PurchaseOrderStatus`: Draft, Sent, PartiallyReceived, Received, Cancelled ·
`PaymentKind`: Advance, Settlement, Refund · `PaymentMethod`: Pix, Cash, Debit, Credit, Transfer, Boleto, Check, Other · `PaymentRecordStatus`: Paid, Refunded, Cancelled · `ReceivableStatus`: Pending, Paid, Overdue, Cancelled · `CommissionStatus`: Pending, Approved, Paid.

Rótulos pt-BR de todos os valores em `MareAuto.API.Common.Rotulos` (partial por módulo — `Rotulos.<Modulo>.cs`; diferente de `Permissoes`, que é arquivo único da fundação) e `src/lib/labels/<modulo>.ts` (re-exportados em `src/lib/labels.ts`).
