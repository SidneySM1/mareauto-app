# Notas para a integração (Fase 2)

> Cada módulo da Fase 1 reporta aqui o que precisa ser ligado ou alinhado por quem edita os arquivos compartilhados (`Program.cs`, `src/main.tsx`, `src/lib/api/index.ts`, `src/lib/labels.ts`, `nav-items.ts`, migration). Preenchido conforme os módulos entregam.

## Registro de DI em `Program.cs`

| Módulo | Chamada | Observação |
|---|---|---|
| clientes | `services.AddClientes();` | registra ConsentService, CustomerSearchService, CustomerLgpdService, CustomerImportService, CepCnpjClient, HttpClient `clientes-cep-cnpj` (4 s) e o hook de seed |
| equipe | `services.AddEquipe();` | só o hook de seed; rotas entram pela varredura de `IEndpointModule` |
| auditoria | `services.AddAuditoria();` | módulo só de leitura; o método existe como ponto único (e futuro `IScheduledJob` de retenção) |
| manutencao | `services.AddManutencao();` | registra VehicleMaintenanceData, MaintenancePlanCalculator, MaintenanceRecordService, os hooks de seed e o `MaintenanceWorker` (tick de 10 min, roda às 02:00 do fuso de cada tenant) |
| catalogo | `services.AddCatalogo();` | registra CatalogSearchService, PriceAdjustService, SupplierService e os hooks de seed (por tenant e demo) |
| integracoes | `services.AddIntegracoes(builder.Configuration);` | o `IConfiguration` é opcional, mas passá-lo é o que deixa o seed demo gravar a chave de teste do KyLLM. Registra o leitor de configuração, o testador, `IUazapiClient`, `IWhatsAppSender`, `IKyLlmClient`, `IAiCallLogger`, `IPixPayloadBuilder`, `IFileStorage` (S3 só quando `Storage:Provider=S3` estiver completo, senão continua no disco da fundação), os HttpClients nomeados com os timeouts de `INTEGRACOES.md` §11 e o `IntegrationHealthWorker` (10 min) |

| mensagens | `services.AddMensagens();` | registra o `NotificationDispatcher` real por `Replace`, mais TemplateRenderer, SendWindowCalculator, DedupePolicy, RecipientResolver, InboundWebhookService, WebhookTenantKey, `IMessagingLookup` e o `OutboxWorker` |

Ordem documentada: **`AddMensagens()` depois** do registro da fundação (o módulo usa `Replace`, então venceria em qualquer ordem, mas manter a ordem deixa a intenção explícita).

## Rotas e navegação do front

| Módulo | Rotas | Menu | Observação |
|---|---|---|---|
| clientes | `clientesRoutes` (`/clientes`, `/clientes/:id`) **e `clientesPublicRoutes`** (`/p/optout/:token`) em `src/pages/clientes/routes.tsx` | `clientesNavItems` (key `clientes`, grupo cadastros) | as públicas vão **fora** do `AppLayout` |
| equipe | `equipeRoutes` (`/equipe`, `/perfil`) | `equipeNavItems` (keys `equipe` → administracao; `perfil` → conta, oculto na sidebar) | |
| auditoria | `auditoriaRoutes` (`/auditoria`) | `auditoriaNavItems` (key `auditoria`, grupo administracao) | |

As keys coincidem com os placeholders da base, então `mergeNavItems` substitui.

## Clientes de API em `src/lib/api/index.ts` e rótulos em `src/lib/labels.ts`

| Módulo | Export da API | Rótulos |
|---|---|---|
| clientes | `clientesApi` (+ `clientesKeys`) | `export * from "./labels/clientes"` |
| equipe | `equipeApi` (+ `equipeKeys`) | `./labels/equipe` |
| auditoria | `auditoriaApi` | `./labels/auditoria` |
| manutencao | `manutencaoApi` (+ `manutencaoKeys`) | `./labels/manutencao` |
| catalogo | `catalogoApi` (+ `catalogoKeys`) | `./labels/catalogo` |
| integracoes | `integracoesApi` (+ `integracoesKeys`, `INTEGRATION_PROVIDERS`) | `./labels/integracoes` |
| mensagens | `mensagensApi` (+ `mensagensKeys`) | `./labels/mensagens` |

Mensagens: `mensagensRoutes` cobre `/mensagens` **e** `/notificacoes`; `mensagensNavItems` traz as duas keys. **Trocar o sino placeholder**: plugar `<NotificationBell />` de `features/mensagens/notification-bell` no `mobile-header.tsx` e no `app-sidebar.tsx` (o módulo não editou navegação). O `useUnreadCount` já publica o total em `navBadges`, então o badge aparece na sidebar, no "Mais" e na barra inferior sem que a navegação conheça o módulo. `SendMessageSheet` recebe só ids e strings, para `os` e `clientes` usarem sem acoplar entidade.

Integrações: rotas `integracoesRoutes` (`/integracoes`) e menu `integracoesNavItems` (key `integracoes`, grupo administracao). Componente compartilhado próprio: `WhatsAppStatusDot`.

Catálogo: rotas `catalogoRoutes` (`/catalogo`, com a aba vindo de `?aba=`) e menu `catalogoNavItems` (key `catalogo`, grupo cadastros). Componentes compartilhados que outros módulos usam: `CatalogSearch` (o orçamento insere item por aqui), `MoneyInput`, `PercentInput`, `QuantityStepper`, `SupplierComboBox`.

Manutenção **não tem rota nem item de menu** (`manutencaoRoutes` e `manutencaoNavItems` são listas vazias de propósito): ela entrega componentes que outros módulos embutem.

| Componente | Quem importa | Props |
|---|---|---|
| `PlanTable` (features/manutencao/plan-table) | `veiculos`, na aba "Plano preventivo" da ficha | `veiculoId`, `kmAtual?`, `hideHeader?`, `onChange?`, `className?` — busca os dados sozinho e já traz dentro o `DeclareRecordSheet` |
| `DeclareRecordSheet` | ficha do veículo e o Radar ("já fiz fora") | `open`, `onClose`, `veiculoId`, `tipoIdsIniciais?`, `kmAtual?`, `onSaved?` |
| `MaintenanceTypesPanel` | `configuracoes`, na aba Manutenção | `className?` |

## Hooks de seed

| Módulo | Hook | Conteúdo |
|---|---|---|
| clientes | `SeedData.Demo` ← `SeedClientesDemoAsync` | 27 pessoas físicas + 3 jurídicas com contatos, consentimentos variados, 2 opt-out, CPF/CNPJ com dígito válido, última visita espalhada (alguns sem visita, para o Radar ter público) |
| equipe | `SeedData.Demo` += `SeedEquipeDemoAsync` | completa telefone/comissão dos usuários que a fundação já cria e acrescenta `convidado@`, `convite.vencido@`, `inativo@` para os estados do Badge aparecerem |

| manutencao | `PorTenant` ← `SeedManutencaoAsync` e `Demo` ← `SeedManutencaoDemoAsync` | o primeiro cria os 23 tipos de manutenção de `DOMINIO.md` §6 (é a mesma rotina do "restaurar padrão"); o segundo recalcula o plano dos veículos do tenant demo e **precisa rodar depois** dos hooks de `veiculos` e `os` (a ordem vem da ordem dos `Add<Modulo>()`; se rodar antes, o worker das 02:00 acerta) |

## Contratos entre módulos (quem chama quem)

| Quem chama | O que | Observação |
|---|---|---|
| `os` (entrega da OS) | `IMaintenanceRecordService.RegistrarEntregaDeOsAsync(tenantId, vehicleId, serviceOrderId, entregueEm, kmDeSaida, itens, …)` | monta `itens` com os `QuoteItem` que têm `ExecutionStatus=Done` **e** `MaintenanceTypeId`; itens `Skipped` ficam fora (RN-24). É idempotente por (OS, tipo, item), então reentrega não duplica |
| `veiculos` (após gravar leitura de km) | `IMaintenancePlanCalculator.RecalcularVeiculoAsync(tenantId, vehicleId)` | |
| `lembretes` | publica `maintenance.due` usando `MaintenanceDueEvent` de `Domain/Events/ManutencaoEvents.cs` | manutenção não dispara evento nenhum; o dedupe vale por item do plano |
| `catalogo` | liga cada serviço ao tipo por `MaintenanceTypeCodes.*`, resolvendo o Guid por (TenantId, Code) | |
| `radar`/`configuracoes` | alertas de regra com 3+ "não se aplica" vêm de `GET /api/radar/regras/alertas` (dono: `radar`) | ficam ao lado do painel de tipos nas Configurações |
| `orcamento` | `CatalogSearch` (shared) para inserir item e `catalogoApi.kits.obter(id)` para explodir kit em itens; `ICatalogSearchService.ContarUsoAsync(servicoIds, pecaIds)` para somar uso | |
| `mensagens` | o `tenantKey` de `POST /api/webhooks/uazapi/{tenantKey}` deve ser **validado** com `ChaveDeWebhookDoTenant.Confere` (em `Services/Integrations`), nunca reimplementado — senão a rotação da chave quebra o webhook | exige `App:PublicApiBaseUrl` (ou `App:BaseUrl`) no appsettings para a URL do card sair completa |
| `financeiro` | consome `MareAuto.Infrastructure.Services.Payments.IPixPayloadBuilder` (gera o copia-e-cola e o QR em SVG, sem pacote externo) | a interface ficou em Infrastructure porque `Domain/Abstractions` é da fundação e não a lista; mover é trivial se preferirmos |
| `estoque` | delega `/api/estoque/fornecedores` para `/api/catalogo/fornecedores` e a aba aponta para `/catalogo?aba=fornecedores`; nunca escreve em `Part.StockQuantity/ReservedQuantity/AverageCost` fora do `StockService` | fornecedor é do catálogo (decisão 56) |

**Costura a resolver na integração — vínculo serviço ↔ tipo de manutenção**: o seed do catálogo prefere um delegate `CatalogSeedDefaults.ResolvedorDeTiposDeManutencao`, que o `AddManutencao()` deveria registrar; como manutenção foi escrita antes dessa necessidade aparecer, o delegate **não está registrado**. Hoje o catálogo cai no plano B (consulta `auto.maintenance_types` por código, conferindo antes no `information_schema` para não abortar o provisionamento) e, no pior caso, nasce sem vínculo e o botão "Restaurar padrão" completa depois. Na integração: registrar o delegate (uma linha em `Program.cs` ou no `AddManutencao`), que é o caminho limpo e funciona também no SQLite dos testes.

**Conferir na integração**: a porta `IVehicleMaintenanceData` lê `auto.vehicles` e `auto.vehicle_mileage_logs` por SQL direto (as colunas de `DOMINIO.md` §2.4 em snake_case: `current_mileage`, `mileage_updated_at`, `has_timing_belt`, `fuel_type`, `status`, `plate`, `brand`, `model_family`, `model_year`, `is_correction`). Se o módulo `veiculos` nomeou alguma coluna diferente, é aqui que ajusta — ou se troca por implementação tipada, que o cálculo não muda.

## Ajustes na MIGRATION (não esquecer)

1. **Índice de busca de clientes**: a coluna `search_text` é mantida por código (`unaccent()` não é imutável, o PostgreSQL recusa em coluna gerada). Trocar o índice B-tree por GIN: `CREATE INDEX ... USING gin (search_text gin_trgm_ops)`. As extensões `pg_trgm` e `unaccent` já são declaradas pela fundação.
2. **Catálogo**: 5 tabelas (`service_catalog_items`, `parts`, `kits`, `kit_items`, `suppliers`). Trocar também aqui os índices simples de `search_text` por GIN `gin_trgm_ops` — não pôde ir na configuração da entidade porque quebraria o SQLite dos testes.
3. **Integrações**: `integration_settings` (com as colunas extras `last_alert_at` e `offline_since`, que a regra "avisa depois de 30 min fora, repetindo no máximo a cada 6 h" exige) e `ai_call_logs`.
4. **`maintenance_schedules` é global**: sem `tenant_id`, com índice único `(brand, model_family, year_from, year_to)` — é a exceção nominal de `DOMINIO.md` §1. As outras três tabelas do módulo (`maintenance_types`, `maintenance_plans`, `maintenance_records`) são por tenant.

## Verificação de testes nesta máquina

O **Controle Inteligente de Aplicativos (Smart App Control) do Windows 11 está LIGADO** (`VerifiedAndReputablePolicyState = 1`) e bloqueia as DLLs recém-compiladas: `dotnet test` falha com `FileLoadException … política de Controle de Aplicativo bloqueou este arquivo (0x800711C7)` em parte dos testes, sem relação com o código. Dois agentes contornaram compilando em árvore separada. **Não desligar**: no Windows 11 a opção é de mão única (desligada, só volta reinstalando o sistema) e a decisão é do dono da máquina. Caminho limpo para verificar:

```bash
docker run --rm -v "//c/Users/Sidney/mare-auto/src/backend://src:ro" mcr.microsoft.com/dotnet/sdk:10.0 \
  bash -lc 'cp -r /src /build && cd /build && find . -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} + ; dotnet test MareAuto.slnx'
```

## Correções já aplicadas por mim (integrador)

- `Infrastructure/Services/Messaging/MessagingLookup.cs`: faltava `using Microsoft.EntityFrameworkCore.Storage;` (o `GetDbTransaction()` é extensão dali). Estava impedindo a solução inteira de linkar e forçou dois agentes a verificar o código em árvore separada.

## Alinhamentos pendentes (decidir na integração)

1. **`operacao_invalida` não existe em `Erros.Codigos`** (fundação). O módulo equipe usa constante local. Acrescentar o código e trocar a referência.
2. **`POST /api/equipe/{id}/reatribuir-os` não foi mapeado** — depende de `ServiceOrder` e da permissão `execucao.reatribuir_lote`, então é do módulo `execucao`. O front já chama (`features/equipe/reassign-modal.tsx`) e mostra aviso enquanto a rota não existe. Quem fizer `execucao` mapeia e dispara `service_order.assigned`.
3. **Variáveis do template `team.invited` divergem**: `NOTIFICACOES.md` §3 usa `{{convite.link}}` e `{{papel}}`; o record da fundação emite `link.convite`, `usuario.papel`, `convite.expiraEm`, `oficina.nome`. O código é a fonte da verdade: `mensagens` semeia com as chaves do record e a divergência fica anotada no doc.
4. **`authApi.upload` manda o campo `arquivo`** e `ArquivosEndpoints` procura `file` — funciona só pelo fallback. Alinhar para `arquivo` nos dois lados.
5. **`ConfirmModal` da fundação é sempre destrutivo (vermelho)**: em Equipe a ação "Ativar acesso" sai com botão vermelho. Fazer o componente aceitar `color`/`icon` neutros.
6. **Rota extra `GET /api/auditoria/filtros`** (opções de autor/entidade/ação com contagem) não está em `API.md` §21. Foi necessária para o Select de autor não depender do módulo `equipe`. Documentar no API.md.
7. **Slots a ligar na ficha do cliente**: `ClienteDetalhe.resumo` (ordens abertas e totais, ticket médio, NPS, saldo) e a lista de veículos voltam zerados até `veiculos`, `os`, `pesquisa` e `financeiro` existirem. A tela já mostra estado vazio explícito com atalho para `/veiculos/novo?clienteId=` e `/os?clienteId=`.
8. **Rotas de outros donos declaradas só como constante**: `POST /api/clientes/{id}/veiculos/{veiculoId}/transferir` (RN-07, é do `veiculos`) e `GET /api/clientes/{id}/mensagens` (é do `mensagens`). A ficha do cliente também ainda não tem o `SendMessageSheet` nem a lista de lembretes.
9. **Tradução de enum no diff da auditoria** não acontece (sai "Approved → InProgress" cru), porque o módulo não sabe o tipo do campo. Melhoria futura: cruzar `entityType` + campo com `Rotulos`.
10. **Formato do `changesJson` não é imposto pela fundação**. O diff da auditoria tolera vários formatos; se a revisão quiser um esquema único, fixar no `IActivityLogger`.
11. **Período em chips da auditoria** usa `FilterBar` + `ChipGroup` e não o `DateChips` da fundação, que só olha para frente (`min={hoje}`, rótulos "Amanhã"). Se quiser o `DateChips` literal, ele precisa de modo retroativo.
12. **CSV da auditoria**: separador `;` com BOM (Excel pt-BR) e teto de 20.000 linhas — números escolhidos pelo módulo, não especificados.
13. **Status "sem registro" do plano** se chama `PlanStatus.NoRecord` (nome de `DOMINIO.md` §7), não `Unknown`. Rótulo: "Sem registro".
14. **Adiamento de item do plano** (`SnoozedUntil`): enquanto vale, o item não escala para "vencendo"/"vencido" (fica "ok" com o previsto visível), para o Radar não insistir. Decisão do módulo, documentada no cálculo.
15. **Plano de item inaplicável é removido** no recálculo (ex.: velas em veículo diesel) quando não há histórico nem ajuste manual; um registro existente prova a aplicabilidade e o plano fica.
16. **Fora da Onda 1, por decisão dos módulos**: importação de clientes por planilha (endpoints respondem 501 `importacao_em_breve`, download do modelo CSV funciona), `GET /api/equipe/perfil/notificacoes` (P2), retenção de 2 anos da auditoria (AUD-01, precisa de job de expurgo) e geração de intervalos por IA / `MaintenanceSchedule` por modelo (MAN-04 e IA-05, P2 — a entidade existe, só a leitura).
