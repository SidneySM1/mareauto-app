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
16. **`pesquisa_respondida` também falta em `Erros.Codigos`** (o módulo usa constante local, como `equipe` fez com `operacao_invalida`). É o segundo módulo a esbarrar nisso: ao acrescentar os dois códigos, vale revisar se a lista da fundação cobre os casos dos módulos.
17. **Fora da Onda 1, por decisão dos módulos**: importação de clientes por planilha (endpoints respondem 501 `importacao_em_breve`, download do modelo CSV funciona), `GET /api/equipe/perfil/notificacoes` (P2), retenção de 2 anos da auditoria (AUD-01, precisa de job de expurgo) e geração de intervalos por IA / `MaintenanceSchedule` por modelo (MAN-04 e IA-05, P2 — a entidade existe, só a leitura).

---

# Onda 2

## Registro de DI em `Program.cs`

| Módulo | Chamada | Observação |
|---|---|---|
| pesquisa | `services.AddPesquisa();` | **depois de `AddMensagens()`**, para `survey.sent` cair no dispatcher real. Registra IPesquisaOsPort, ISurveyService e o SurveySendJob (tudo com escopo, porque dependem do AppDbContext) |

## Rotas, menu, API e rótulos

| Módulo | Rotas | Menu | API e rótulos |
|---|---|---|---|
| pesquisa | `pesquisaRoutes` (`/pesquisas`) e **`pesquisaPublicRoutes`** (`/p/pesquisa/:token`, fora do AppLayout — substituir o placeholder) | `pesquisaNavItems` (key `pesquisas`, grupo gestao) | `pesquisasApi` (+ `pesquisasKeys`); `export * from "./labels/pesquisa"` |

## Ordem dos hooks de seed

`SeedPesquisaDemoAsync` **precisa rodar depois do hook demo de `os`**: ele amarra as 4 pesquisas a ordens entregues reais. Se rodar antes, não semeia nada e completa no arranque seguinte. Como a ordem vem da ordem dos `Add<Modulo>()`, basta `AddOs()` antes de `AddPesquisa()`.

## Migration da Onda 2

- `satisfaction_surveys`: único `(TenantId, ServiceOrderId)` — é o que garante uma pesquisa por ordem —, mais índices por data de resposta, cliente, mecânico, `FollowUpRequired` e data de envio. O índice de `FollowUpRequired` ficou comum e não parcial de propósito: parcial quebra o SQLite dos testes.

## Decisões dos módulos da Onda 2 (registrar no DOMINIO quando consolidar)

1. **`NpsCategory`** (Promotor / Neutro / Detrator) é enum novo, criado porque back e front precisavam da mesma faixa num lugar só. Não está em `DOMINIO.md` §7.
2. **Pesquisa sem consentimento não é criada** (em vez de criada e suprimida no envio), para a taxa de resposta não ser poluída por convite que nunca poderia sair. Fácil de inverter.
3. **A rota pública da pesquisa não confere a flag do módulo**, de propósito: o convite só sai com a flag ligada, e desligar o módulo depois não deve transformar em erro um link que o cliente já recebeu. As rotas internas conferem.
4. **`FollowUpDoneAt` não existe**: "retorno feito em" usa o `UpdatedAt`, já que a única atualização após a resposta é o retorno. Virar coluna própria é fácil se incomodar.
5. **Resumo do período (NPS, média, taxa de resposta) é calculado em memória** sobre no máximo 5.000 linhas do recorte, para sair do período inteiro e não da página. Serve de sobra para uma oficina; se crescer, troca-se por agregação no banco sem mexer no contrato.

## Módulo `os` — frontend entregue antes do backend: RECONCILIAR O CONTRATO

> **RESOLVIDO em 07/12/2026.** As nove ambiguidades viraram decisão escrita em `docs/API.md` §7.0, com o esquema plano do detalhe campo a campo. A tabela abaixo fica como registro do que estava em aberto e do que o front assumiu. Duas pendências nasceram dali e seguem abertas: corrigir `TELAS.md` §3.8 (põe o checklist como passo 1 do check-in, mas quem grava é o `execucao`) e o `410 link_expirado` morto em `pages/public/pesquisa.tsx` (o backend só devolve `404 link_invalido`; o ramo é defensivo e inofensivo).

O front e o back do módulo `os` foram escritos em paralelo contra `docs/API.md` §7. O front terminou primeiro e apontou **nove pontos em que o documento não decide**. Na integração, comparar linha a linha com o que o backend entregou e corrigir o lado que se afastou — e depois escrever a decisão em `API.md`, para o documento parar de ser ambíguo.

| # | Ponto | Risco | O que o front assumiu |
|---|---|---|---|
| 1 | **`GET /api/os/{id}` não tem schema** em §7 (está em prosa) | **O maior**: nome de campo diferente quebra a tela em silêncio | `{os, checkin, orcamento, versoesOrcamento, itens, workLogsAbertos, pedidosDePeca, anexos, aceites, contatos, notas, garantias, pagamentos, acoesPermitidas, transicoesPermitidas, linkPublico}`, com `os` = `OsResumo` + campos de DOMINIO §2.6 em camelCase |
| 2 | Checklist no check-in: §7 não aceita resultados no `PUT /checkin`, mas TELAS §3.8 põe o checklist como passo 1 | Decidir: ou §7 ganha `checklist[]`, ou TELAS vira 3 passos | check-in em 3 passos, checklist só em leitura (quem grava é `execucao`, API §9) |
| 3 | **"Chegou" de uma OS agendada (T07)**: `POST /api/os/entrada` tem `osContatoId` (T05) mas nada para a OS agendada | **OS duplicada** se o backend não tratar | `agendamentoId` faz o backend aplicar T07 na OS existente |
| 4 | Pré-preencher o wizard por `?agendamento=id`: TELAS §3.5 pede, mas não há rota documentada para ler o agendamento | Funciona por `?os=`, `?placa=`, `?cliente=` | só repassa o id |
| 5 | Snapshot do termo de entrega na resposta (a impressão precisa) | | `os.termoEntrega` |
| 6 | `pagarDepois` aparece como `null` sem schema | | `{parcelas?, vencimento?, observacao?}` (campo do financeiro) |
| 7 | Nome do campo multipart no `PUT` que conclui anexo pendente | | `arquivo`, igual ao `POST` |
| 8 | `filaPapel` em `POST /api/os/contato` sem domínio declarado | | `UserRole` (`Receptionist`/`Sales`) |
| 9 | Corpo do `410 link_expirado` (§7.1) deve trazer nome e telefone da oficina | | lê `error.data.{oficina,telefone}` |

### Decisões do front do `os` que valem registrar

1. **Kanban sem `@dnd-kit`** (a dependência não está no `package.json`, que é do integrador): arraste por HTML5 nativo no desktop + menu "Mover para" para teclado e toque. Trocar depois é local a `components/shared/kanban.tsx`.
2. **O `CustomerLookup` do módulo `clientes` já cria o cliente** quando o telefone não existe, então a entrada manda `cliente:{id}` e a criação do cliente deixa de ser transacional com a OS. Se incomodar, o ajuste é no `CustomerLookup`, não no `os`.
3. **Pontes de leitura** em `osApi`: `mecanicos()` → `GET /api/equipe` e `baias()` → `GET /api/configuracoes/baias`, com falha virando lista vazia (mesmo padrão de `veiculosApi.buscarClientes`).
4. Abas que a tela de detalhe espera receber: `orcamento` (20), `execucao` (30), `financeiro` (70, com `module:"financeiro"`), `garantias` (80). Passo da entrega: `pagamento` (20) do financeiro — sem ele, a conferência mostra o toggle informativo.

## Módulo `agenda`

- **DI**: `services.AddAgenda();` — registra AvailabilityService, AppointmentService, o `DailyAgendaJob` (sem worker próprio; o SchedulerWorker da fundação executa) e, com `TryAddScoped`, a implementação neutra da porta para o `os`. Tudo com escopo.
- **Front**: `agendaRoutes` (`/agenda`), `agendaNavItems` (key `agenda`, grupo operacao), `agendaApi` (+ `agendaKeys`), `export * from "./labels/agenda"`. Componentes reaproveitáveis: `WeekView`, `DayList`, `AppointmentCard`, `AppointmentSlideout`, `BlockSheet`.
- **Seed**: `PorTenant` cria 4 baias e os 7 horários da semana (seg–sex 08–18 com almoço, sábado até meio-dia, domingo fechado), idempotente e servindo de "restaurar padrão" para o módulo `configuracoes`; `Demo` cria 2 agendamentos futuros.
- **Migration**: `bays`, `working_hours`, `schedule_blocks`, `appointments` (com `xmin`). `appointments.service_catalog_item_ids` é coleção primitiva → `uuid[]` no PostgreSQL e JSON no SQLite dos testes. `Appointment.ServiceOrderId` é `Guid?` sem FK nem navegação, de propósito.

### ADAPTADOR QUE EU PRECISO ESCREVER: `IAgendaServiceOrderPort` → `IServiceOrderService`

A agenda declarou a porta `MareAuto.Infrastructure.Services.Schedule.IAgendaServiceOrderPort` com `Disponivel`, `OsAbertaDoVeiculoAsync`, `GarantirOsAgendadaAsync(contexto, osId?)` (osId informado = T04 na OS existente; nulo = T02 cria Agendada), `AplicarChegadaAsync` (T07), `CancelarOsDoAgendamentoAsync` (T08), `ResumosAsync` e `PatioPorStatusAsync`. Registrar o adaptador **antes** (ou com `Replace`), já que o padrão usa `TryAddScoped`.

Quatro regras do contrato, que o adaptador tem de respeitar:
1. usa o **mesmo `AppDbContext` e a mesma transação** do chamador — sem `SaveChanges` nem transação própria; quem confirma é a agenda, com `IUnitOfWork.CommitAsync`;
2. o adaptador **não** publica `appointment.created` (a agenda publica, uma vez só); publica os eventos da OS da transição (`service_order.checked_in` em T07, `service_order.cancelled` em T08);
3. o adaptador grava o histórico de status e o `ActivityLog` **da OS**; a agenda grava o do agendamento;
4. o `Codigo` devolvido usa os códigos de `API.md` §24 — a agenda mapeia `transicao_invalida` para 409 e o resto para 400.

### Respostas e pendências que a agenda trouxe

- **Resolve a ambiguidade nº 4 do `os`**: o wizard de Nova entrada lê o agendamento por `GET /api/agenda/{id}` (rota extra, a documentar em `API.md` §10).
- Outra rota extra a documentar: `GET /api/agenda/opcoes` (baias, mecânicos, serviços com duração, horários, flags do usuário).
- **`503 os_nao_disponivel` não está em `API.md` §24** — código novo para distinguir "módulo não ligado" de erro de validação. Decidir: documentar ou trocar por 400.
- **Baias e horários não têm rota na agenda**: são `/api/configuracoes/baias` e `/horarios`, do módulo `configuracoes` (Onda 2c), que pode reusar `AgendaSeedDefaults` no "restaurar padrão". Até lá, o `baias()` do `osApi` devolve lista vazia, como previsto.
- **Arrastar para reagendar não foi feito** de propósito: mover o card em silêncio esconderia o conflito de baia/mecânico. O reagendamento passa pelo slideout, que mostra o aviso e o "Agendar mesmo assim". O arraste pode entrar depois chamando a mesma rota.
- `enviarConfirmacao=false` hoje suprime o evento inteiro, inclusive o aviso interno à Recepção. Suprimir só o canal do cliente exige um gancho por canal no dispatcher (módulo `mensagens`).
- O lembrete de reagendar após não comparecer é do módulo `lembretes`: a agenda só publica `appointment.no_show`.
- `team.daily_agenda` está fixo em 07:30 (`DailyAgendaJob.Horario`); virar configurável exige um campo em `TenantSettings`.

## Onda 2b — módulo `garantia`

- **DI**: `services.AddGarantia();` **depois de `AddOs()`** (ordem dos hooks de seed). Registra `IWarrantyService`, a porta `IGarantiaQuotePort` e dois `IScheduledJob` executados pelo `SchedulerWorker` da fundação: `warranty.generation` (5 min) e `warranty.expiration` (6 h). Sem worker próprio.
- **Front**: `garantiaRoutes` (`/garantias`), `garantiaNavItems` (key `garantias`, grupo gestao — a key já existe na base), `garantiaApi` + `garantiaKeys`, `export * from "./labels/garantia"`. Importar `routes.tsx` é o que registra a aba `garantias` (order 80) no detalhe da OS.
- **Seed**: só `Demo` (3 garantias expirando + 1 anulada), idempotente. Oficina nova nasce sem garantia, de propósito.
- **Migration**: tabela `service_warranties`. `DateOnly` → `date`; FKs ficaram como `Guid` solto (PLANO §3) e entram na migration única. Único `(TenantId, QuoteItemId)` é a chave de idempotência da geração.
- **Evento**: `warranty.claimed`, um por acionamento (ancorado na garantia que vence primeiro), não um por garantia.

### A GERAÇÃO NA ENTREGA NÃO ESTÁ LIGADA DE VERDADE — ligar na integração

A fundação **não despacha evento de domínio para handler no processo**: `UnitOfWork.CommitAsync` (Data/UnitOfWork.cs:32-40) entrega os `PendingEvents` só ao `INotificationDispatcher`. Então o módulo não conseguiu assinar `service_order.delivered`. O que existe hoje:

1. `IWarrantyService.GerarDaEntregaAsync(tenantId, osId, atorId, atorNome, ct)` — idempotente, **não commita**, feito para rodar dentro da transação da entrega;
2. `WarrantyGenerationJob` — varre OS `Delivered` dos últimos 7 dias sem nenhuma `ServiceWarranty` e gera, a cada 5 min.

Ou seja: **funciona hoje**, mas a garantia nasce com atraso de até um tick, e não na transação de T26. Para ligar o caminho síncrono (5 edições, todas em arquivos do módulo `os`, que é meu como integrador):

- `Infrastructure/Services/ServiceOrders/DeliveryService.cs`: campo `private readonly IWarrantyService? _garantias;` após a linha 43; parâmetro opcional `, IWarrantyService? garantias = null` no construtor (linha 47); `_garantias = garantias;` após a linha 58; e entre as linhas 446 e 448 a chamada `if (_garantias is not null) await _garantias.GerarDaEntregaAsync(os.TenantId, os.Id, efetivo.AtorId, efetivo.AtorNome, ct);` mais o `using MareAuto.Infrastructure.Services.Warranties;`.
- `API/Endpoints/Os/OsModule.cs` linha 86: `sp.GetService<IWarrantyService>()` como último argumento do `new DeliveryService(...)`. **`GetService`, não `GetRequiredService`** — o `os` tem de continuar compilando sem o `garantia`.

Depois disso o job vira só rede de segurança.

### Defeito encontrado no módulo `os` pelo agente do `garantia`

**CORRIGIDO em 07/12/2026.** `OsBridge.MarcarGarantiasAcionadasAsync` (chamado de `DeliveryService.cs:438`) marcava como `Claimed` **todas** as garantias `Active` da OS original quando o retorno era entregue. Numa OS entregue com três garantias, o cliente que voltasse reclamando de UMA perdia a cobertura das outras duas, em silêncio e sem nada no histórico. O UPDATE agora exige `claimed_in_service_order_id = @p2`, ou seja, só fecha o que foi acionado naquele retorno — a leitura que o `ConcluirAcionamentosAsync` do `garantia` já fazia. Retorno criado pelo wizard sem passar pelo acionamento não tem vínculo e não é fechado aqui; quem cobre é o job do próprio `garantia`. Sem teste no `os` que afirmasse o contrário.

### Divergências de contrato a resolver

- `GarantiaDaOs.ate` (API §7, módulo `os`) é `DateTime?` e `GarantiaItem.ate` (API §12, módulo `garantia`) é `DateOnly` → o JSON sai `"2027-03-06T00:00:00"` num e `"2027-03-06"` no outro. O front tipa os dois como `string`. Uniformizar.
- `OsBridge.GarantiasDoVeiculoAsync` lê `ends_at` com `reader.GetDateTime()`, mas a coluna é `date`. Funciona no Npgsql; o problema é o `try/catch` do método, que degrada em silêncio. Vale um teste de integração do acompanhamento público `/p/os/{token}` depois da migration.
- `PLANO §3.11` pedia `Services/Warranty/` e `lib/api/garantias.ts`; ficou `Services/Warranties/` e `lib/api/garantia.ts` (`garantiaApi`), coerente com a chave do módulo. Atualizar o PLANO.
- API §12 lista 3 rotas; o módulo acrescentou `GET /api/garantias/os/{osId}` (a aba precisa das garantias da OS **e** do veículo) e `POST /api/garantias/acionar`. Documentar.
- `operacao_invalida` responde 409 aqui; API §24 não fixa o status desse código. Fixar.

### Para o módulo `lembretes` (onda 2c)

O job `warranty.expiring` é do `lembretes`, e o cálculo já está pronto: `IWarrantyService.AVencerAsync(tenantId, dias, ct)` devolve `GarantiaAVencer(Garantia, Veiculo, Placa, DiasParaVencer)` só das `Active` com `EndsAt` entre hoje e hoje+dias e `ExpiringNotifiedAt` nulo. Publicar `new WarrantyExpiringEvent(garantia, veiculo)` (Domain/Events/GarantiaEvents.cs) e marcar com `MarcarAvisoDeVencimentoAsync(tenantId, ids, ct)` antes do `CommitAsync`. Janela: `WarrantyService.JanelaDeAvisoEmDias = 15`.

## Onda 2b — módulo `orcamento`

- **DI**: `services.AddOrcamento();` **depois de `AddCatalogo()` e `AddOs()`** (ordem dos hooks de seed: o orçamento demo precisa das OS e do catálogo semeados). Registra `QuoteService`, `QuoteApprovalService`, `EstimateService`, `QuoteSuggestionService` e dois `IScheduledJob`: `quote.expiration` (1 h) e `quote.reminder` (30 min). Sem worker próprio.
- **Front**: `orcamentoRoutes` (`/os/:id/orcamento`) e `orcamentoPublicRoutes` (`/p/os/:token/orcamento`). **Sem item de menu** (o orçamento vive dentro da OS). `orcamentoApi` + `orcamentoKeys`, `export * from "./labels/orcamento"`. **O `registerOsTab` da aba Orçamento (order 20) roda no import de `pages/orcamento/routes.tsx`** — sem o import em `main.tsx` a aba simplesmente não aparece e nada acusa erro.
- **Seed**: só `Demo`, idempotente, com guarda de registro único. Nenhum `PorTenant`.
- **Migration**: `quotes` e `quote_items`, as duas com `xmin`. Único `(tenant_id, service_order_id, version)`.
- **19 rotas**, nenhuma de API §8 ficou de fora, incluindo as duas públicas.
- **Eventos**: as 9 chaves `quote.*` do catálogo, nenhuma inventada.

### Colisão de nomes que os dois agentes resolveram sozinhos

`orcamento` e `execucao` foram escritos ao mesmo tempo e os dois precisavam de `EXECUTION_STATUS_LABELS`, `EXECUTION_STATUS_COLORS` e `BLOCK_REASON_LABELS`. O `orcamento` renomeou os seus para `ITEM_EXECUCAO_LABELS`, `ITEM_EXECUCAO_COLORS` e `ITEM_BLOQUEIO_LABELS`, para o barril `labels.ts` poder reexportar os dois arquivos. **Conferido na integração: `Domain/Enums` não tem nenhum enum declarado duas vezes.** Os enums `ExecutionStatus`, `BlockReason`, `Urgency`, `ApprovalStatus`, `PartSourcing`, `QuoteStatus`, `QuoteItemType`, `QuoteItemSource` e `QuoteRejectionReason` são do `orcamento` (campos de `QuoteItem`, DOMINIO §2.7).

### Três códigos de erro a promover

Estão como string literal em `Infrastructure/Services/Quotes/QuoteErros.cs` porque `Erros.Codigos` não os tinha: `desconto_requer_aprovacao` (400, RN-13, é o que API §8 pede), `orcamento_ja_respondido` (409, API §8.1) e `orcamento_expirado` (410, com `podePedirAtualizacao: true`, API §8.1). Promover para `Erros.Codigos` e documentar em API §24.

### Divergências nos docs

- A instrução de orquestração falava em "evento `orcamento.desconto_acima_limite`". **Não é evento**: `NOTIFICACOES.md` §3 não tem essa chave. É **chave de permissão** (`Permissoes.Orcamento.DescontoAcimaLimite`, REQUISITOS §3, Gerente/Dono), e foi implementada como tal: desconto efetivo acima de `MaxDiscountPercentWithoutApproval` sem a permissão responde `400 desconto_requer_aprovacao`. Corrigir a instrução em `fase1.js`.
- `TELAS.md` §3.32 cita `consentimentoTexto`, mas `TenantSettings` só tem `CheckInTermText` e `DeliveryTermText`. O texto virou constante em `QuoteApprovalService.TextoDeConsentimento` (e `TextoDeConfirmacaoDeSeguranca` para RN-17), devolvida no GET público e gravada no `TermTextSnapshot` do aceite. Para a oficina poder editar, é campo novo em `TenantSettings` (dono: `configuracoes`).

### Escritas cruzadas, de propósito

O `orcamento` escreve em `ServiceOrder.{LaborTotal,PartsTotal,FeesTotal,ThirdPartyTotal,DiscountTotal,Total,HasPendingQuote}` (RN-12/RN-14 dão esses campos ao orçamento, e a entidade do `os` já traz o comentário), em `AcceptanceRecord` (`Kind=QuoteApproval`, via `AcceptanceService` do `os`) e em `ServiceCatalogItem` quando o usuário marca "Salvar no catálogo" num item avulso (código `AVULSO-nnn`, categoria "Avulsos"). Nunca escreve `os.Status`: toda transição passa por `IServiceOrderService`.

### Lacunas conhecidas

- **Foto por item do orçamento: o backend está pronto, o front não está ligado.** O `POST /api/os/{id}/anexos` **já aceita** `quoteItemId` (`OsEndpoints.cs:792` e `AttachmentService.cs:53`) — a nota do agente de que faltava no backend está errada, conferido na integração. O que falta é a tela passar `onPhotos` para a `LineItem`; hoje o contador de fotos aparece e a galeria do link público funciona, mas o ícone não abre upload. Correção local a `pages/orcamento/` e `components/shared/line-item.tsx`.
- **Sinal (ORC-07)**: o QR e o copia-e-cola do PIX saem no GET público quando `FinanceEnabled` e `DepositPercentForParts > 0`, mas a **baixa** do sinal (`Payment.Kind=Advance`) é do `financeiro`, que ainda não existe.
- `renovar-validade` não publica evento (API §8 não lista nenhum): o cliente só fica sabendo se a oficina reenviar. Decidir se vira evento.
- Reenviar (T16) usa a mesma rota `/enviar`; não há botão separado além de "Renovar validade" e "Nova versão".
- O resumo do orçamento **não** entra no `GET /api/os/{id}` (API §7.0 decidiu assim). A aba busca em `/api/os/{id}/orcamento`. Se um dia quiser popular, a forma do front (`orcamento`, `versoesOrcamento`, `itens`, `totais`) já é compatível e o lugar é `OsEndpoints.Detalhe`.
- O `OsBridge` lê `quote_items`/`quotes` por SQL cru. Agora que os `DbSet` existem, pode virar projeção tipada.

## Onda 2b — módulo `execucao`

- **DI**: `services.AddExecucao();` **depois de `AddOs()`, `AddCatalogo()` e `AddManutencao()`**. Registra (todos `AddScoped`) `ExecucaoBridge`, `IWorkLogService`, `IPartRequestService`, `IChecklistService`, `IReadyService`, `PatioService` e os hooks de seed. Sem worker próprio e sem job.
- **Front**: `execucaoRoutes` (`/patio` e `/patio/pedidos`), `execucaoNavItems` (key `patio`, substitui o placeholder da base), `execucaoApi` + `execucaoKeys`, `export * from "./labels/execucao"`. O import de `pages/patio/routes.tsx` é o que registra a aba `execucao` (order 30).
- **Seed**: `PorTenant` cria os 4 modelos de checklist (Entrada, Revisão geral, Freios, Suspensão) pela mesma rotina do "Restaurar padrão"; `Demo` cria apontamentos, um pedido de peça entregue e respostas de checklist. Os dois idempotentes.
- **17 rotas**, incluindo `POST /api/equipe/{id}/reatribuir-os`, que era **pendência da Onda 1** e ficou implementada aqui (o modal de reatribuição do `equipe` passa a funcionar).

### Migration: um índice que tem de ser escrito à mão

"Um apontamento aberto por usuário" é um índice **parcial**: `UX(tenant_id, user_id) WHERE ended_at IS NULL`. Ele **não** está na `Configuration` porque o SQLite dos testes não tem `HasFilter`, e um único global proibiria o segundo apontamento fechado do mesmo dia. A garantia funcional está no `WorkLogService`, que fecha o anterior com `OtherJob` na mesma transação. **O índice parcial precisa ser escrito na migration, na mão.** Sem ele, duas abas abertas pelo mesmo mecânico podem criar dois apontamentos abertos.

Cinco tabelas novas: `work_logs`, `part_requests`, `checklist_templates`, `checklist_items`, `checklist_results`.

### Portas para os módulos da Onda 2c

- **`estoque`** usa `IPartRequestService`. **Regra de ouro: nunca escrever `PartRequest.Status` direto** — é `AtualizarAsync` que dispara T25 e publica `service_order.parts_received`. Para pendurar reserva, baixa ou compra existe `VincularEstoqueAsync`, que não muda status nem publica evento. Reserva e baixa de `Part.StockQuantity`/`ReservedQuantity`/`AverageCost` seguem só no `StockService`.
- **`configuracoes`** usa `IChecklistService`. A lista de itens em `TemplateParaSalvar` é a **lista final**: item sem id é criado, com id é atualizado, ausente é removido. `ResultadoDeTemplate.Avisos` traz os itens já respondidos em OS que saíram do modelo. Modelo em uso é **arquivado**, não excluído. Os DTOs e o mapeamento da tela já existem em `API/Endpoints/Execucao` (`ChecklistTemplateDto`, `ExecucaoMapas.Template`); o módulo **não** criou rotas de CRUD de modelo, de propósito, para não colidir com `/api/configuracoes` de API §3.

### Decisões que mudam comportamento

- `TransacaoDoPatio` abre transação quando a mutação mistura EF com SQL cru da ponte. Sem ela os UPDATE dos itens seriam confirmados antes de a transição ser julgada, e um item ficaria "Feito" numa OS que continuou "Em execução".
- Fatos que a máquina de estados leria por SQL mas ainda estão no `ChangeTracker` vão por `DadosDaTransicao.FatosExtra`.
- **Cancelar pedido de peça não retoma a OS** (cancelar não é "a peça chegou"). A retomada é a rota de transição do `os`.
- Iniciar cronômetro numa OS sem responsável atribui quem iniciou, senão a mesma pessoa não poderia marcar pronto depois.
- Achado de checklist entra no orçamento como `Pending`, round+1 quando a OS está em execução, com preço do catálogo; sem catálogo vinculado entra com preço zero para o balcão precificar.
- `ChecklistTemplate` ganhou `SortOrder`, que **não** está em DOMINIO §2.8. Aditivo; acrescentar ao doc.

### 30 TESTES QUE PASSAVAM AGORA FALHAM — causa de integração, não do módulo

Com a entrada do `orcamento` na árvore, as tabelas `quotes` e `quote_items` passaram a existir. O `OsBridge` **deixou de degradar em silêncio** e os portões de T11/T13 ("orçamento vazio", "não há orçamento aberto") passaram a valer de verdade — inclusive em testes de `Os` e `Orcamento` que nunca criaram uma `Quote`. Os testes estavam passando por acidente, à sombra da degradação.

Além desses, um teste vai continuar falhando por outra razão, agora ligada ao `execucao`: `Tests/Os/ServiceOrderServiceTests.Aguardando_pecas_e_retomada_publicam_os_eventos_certos`. Com `part_requests` existindo e vazia, `TemPendenciaDePeca` é falso e T20/T22 são **corretamente** recusadas ("Registre o pedido de peça antes de parar a OS", pré-condição de DOMINIO §3). A correção é o teste criar um `PartRequest` bloqueante antes de pedir a transição.

**Isso é o padrão que já apareceu três vezes neste projeto: a ponte que degrada em silêncio esconde o defeito até o módulo vizinho existir.** Conferir na revisão adversarial se vale trocar a degradação silenciosa por falha explícita quando a tabela existe mas o dado não.

## Onda 2b/2c — módulos `financeiro` e `lembretes`

### `financeiro` (módulo opcional, flag `FinanceEnabled`)

- **DI**: `services.AddFinanceiro();` depois de `AddOs()` e `AddIntegracoes()`. Dois `IScheduledJob`: `finance.receivable_overdue` (1 h) e `finance.commission_generation` (5 min). Sem worker próprio.
- **Front**: `financeiroRoutes` (`/financeiro`, `/financeiro/receber`, `/financeiro/comissoes`), `financeiroNavItems`, `financeiroApi`, `export * from "./labels/financeiro"`. O import de `pages/financeiro/routes.tsx` é o que registra a aba `financeiro` (order 70) **e** o passo de entrega `pagamento` (order 20). Sem o import, a entrega volta ao toggle informativo e nada acusa erro.
- **Migration**: `payments`, `receivables`, `commissions`. Os únicos que importam são `payments(TenantId, RefundOfPaymentId)` e `commissions(TenantId, QuoteItemId)`: são eles que tornam estorno e comissão idempotentes.
- **Seed**: só `Demo`, idempotente, e **não liga a flag** — PLANO §4.2 passo 10 pede ligar na mão.
- Pendências do módulo: sem percentual padrão em `TenantSettings`, comissão sem percentual não é gerada; caixa/despesas/DRE (FIN-05) é P2; sem provedor de pagamento a conciliação é manual; exportar CSV não entrou porque API §18 não tem rota.

### `lembretes`

- **DI**: `services.AddLembretes();` por último entre os de produto. Seis `IScheduledJob`, cada um com janela de horário e teto diário: preventiva, pós-entrega, garantia a vencer, aniversário, lembrete de 24 h e km parado. Sem worker próprio.
- **Front**: `lembretesRoutes` (`/lembretes`), `lembretesNavItems`, `lembretesApi`, `export * from "./labels/lembretes"`. Nenhuma aba de OS.
- **Migration**: `reminders`, com **único `(tenant_id, dedupe_key)`** — é a trava que impede mensagem duplicada no WhatsApp do cliente. A guarda de "o lote já rodou hoje" é no BANCO e não em memória, porque o agendador esquece tudo ao reiniciar e um deploy às 9h05 não pode valer um segundo lote.
- Decisões que valem revisar: jobs de marketing exigem consentimento de marketing para o lembrete **nascer** (senão a fila da recepção enche de linha que nunca vira mensagem); lembrete com mensagem suprimida continua `Pending`, porque o cliente não recebeu nada e quem resolve é um telefonema; "enviar agora" ignora dedupe, mas nunca opt-out; `maintenance.due` sai uma vez por veículo, não por item do plano.
- Divergência corrigida sem editar arquivo alheio: o template de `maintenance.due` cita `{{manutencao.previsao}}`, que o record do módulo `manutencao` não entrega. O módulo preenche a variável depois de construir o evento. Sem isso o cliente receberia "está perto da Troca de óleo ()".

## Integração da rodada (feita por mim)

1. **Program.cs**: `AddOrcamento()`, `AddExecucao()`, `AddGarantia()`, `AddFinanceiro()`, `AddLembretes()`, nessa ordem, entre `AddPesquisa()` e `AddAuditoria()`. A ordem só importa para os hooks de seed.
2. **Front**: rotas, nav, `api/index.ts` e o barril de rótulos. **Removi quatro telas de espera que já tinham página real** (`/patio`, `/os/:id/orcamento`, `/garantias`, `/p/os/:token/orcamento`) mais as três do financeiro e a do lembretes. Rota de espera e rota real com o mesmo caminho se anulam em silêncio, e a de espera vence.
3. **Conferi nome por nome os 17 arquivos de rótulo**: nenhum repetido. Com `export *`, nome repetido não dá erro de compilação, só deixa o nome indefinido em quem importa daqui — foi exatamente o defeito da Onda 1.
4. **Migration única `20261207020111_Onda2b`**, 12 tabelas. **Gerada em contêiner**: o Controle Inteligente de Aplicativos recusa carregar a `MareAuto.Infrastructure.dll` recém-compilada (0x800711C7), então `dotnet ef` falha no Windows com "Could not load assembly". Comando no fim desta seção.
5. **Índice parcial escrito à mão** na migration: `ux_work_logs_aberto_por_usuario` em `(tenant_id, user_id) WHERE ended_at IS NULL`. Não cabe na configuração da entidade porque o SQLite dos testes não tem filtro de índice.
6. **Garantia e comissão passaram a nascer na transação da entrega**, como dependência opcional (`GetService`), em vez de esperar um job de 5 minutos. `ResultadoDaEntrega` ganhou `Comissoes` e o endpoint devolve a contagem real, que era `0` fixo.
7. **`pagarDepois` alinhado**: o tipo do front dizia objeto, o DTO do backend sempre foi `bool?`. Mandar objeto fazia a entrega responder 400. Ninguém tinha disparado porque nenhuma tela preenchia o campo. API §7.0 decisão 6 corrigida.
8. **36 testes caíram de uma vez** quando as tabelas vizinhas passaram a existir e as pontes pararam de degradar. Consertados com `OsBanco.DarOrcamentoAprovadoAsync` (orçamento real no auxiliar) e, no teste de espera de peça, um `PartRequest` bloqueante. `Os`, `Garantia` e `Execucao` fecharam verdes.

### Gerar migration nesta máquina

```bash
docker run --rm \
  -v "//c/Users/Sidney/mare-auto/src/backend://src:ro" \
  -v "<pasta de saída>://out" \
  mcr.microsoft.com/dotnet/sdk:10.0 bash -lc '
cp -r /src /build && cd /build
find . -type d \( -name bin -o -name obj \) -prune -exec rm -rf {} + || true
dotnet tool install --global dotnet-ef --version 10.0.15 >/dev/null 2>&1
export PATH="$PATH:/root/.dotnet/tools"
dotnet restore MareAuto.slnx
dotnet ef migrations add <Nome> --project MareAuto.Infrastructure --startup-project MareAuto.Host
cp MareAuto.Infrastructure/Data/Migrations/*<Nome>* /out/
cp MareAuto.Infrastructure/Data/Migrations/AppDbContextModelSnapshot.cs /out/'
```

Depois copiar os três arquivos para `MareAuto.Infrastructure/Data/Migrations/` e reaplicar à mão o que a configuração da entidade não declara (índices parciais e GIN).

### Tamanho do pacote do front: 1,59 MB num arquivo só (433 kB comprimido)

`vite build` passa, mas sai um único pedaço. Para um mecânico no pátio, no 4G do celular, a primeira abertura paga tudo isso — e o briefing pede fluxo rápido e 100% responsivo. A divisão por rota é o caminho óbvio, **mas tem uma armadilha que precisa de desenho, não de improviso**: hoje é o IMPORT de `pages/<modulo>/routes.tsx` que executa `registerOsTab` e `registerDeliveryStep`. Se o módulo virar `React.lazy`, o registro só acontece quando alguém visita aquela rota, e a aba Orçamento (ou o passo Pagamento) desaparece do detalhe da OS sem nenhum erro.

O desenho certo separa as duas coisas: manter o import do registro EAGER (um arquivo pequeno por módulo, só com as chamadas de registro) e tornar LAZY apenas o componente de página. Decidir na revisão adversarial, junto com a conferência de 390 px.

### Aniversário de quem nasceu em 29 de fevereiro: felicita em 28/02 nos anos comuns

Decisão tomada ao consertar `LembretesJobsTests.BirthdayJob_EhHoje_CobreOAnoBissexto`, e agora escrita em `BirthdayJob.EhHoje`. O 28/02 é o último dia que fevereiro tem, então a mensagem chega ainda no mês que a pessoa chama de seu; a alternativa (01/03) é o critério civil de contagem de prazo e chega um dia depois. Em ano bissexto cai no dia 29 de verdade.

O defeito era **do teste**, não do código: os casos da teoria compartilhavam o literal `new DateOnly(1985, mesNasc, diaNasc)`, e 1985 não é bissexto, então 29/02 estourava antes de o código rodar. O código nunca monta data — compara mês e dia como inteiros. O ano de nascimento virou parâmetro, os casos foram de 5 para 11 e entrou um teste que varre 2024–2031 e falha se alguém reintroduzir a montagem de data.

### Pendências da Onda 1 que fecharam nesta rodada

Da lista "Alinhamentos pendentes" mais acima:

1. **`operacao_invalida` não existia em `Erros.Codigos`** → existe. E foi documentado em API §24, onde também não estava: 400 por padrão, 409 quando o conflito é com outro registro.
2. **`POST /api/equipe/{id}/reatribuir-os` não estava mapeado** → o módulo `execucao` implementou em `Endpoints/Execucao/ReatribuicaoEndpoints.cs` e devolve `{reatribuidas}`. O modal de reatribuição do `equipe`, que já chamava a rota e mostrava aviso, passa a funcionar. API §2 já descrevia a rota corretamente.

Seguem abertas as de número 3 a 6 (variáveis do template `team.invited`, campo `arquivo` vs `file` no upload, `ConfirmModal` sempre vermelho, e a rota extra `GET /api/auditoria/filtros` fora do API.md).

### Dois defeitos reais que só a primeira execução dos testes revelou (`financeiro`)

1. **Comissão sobre peça, taxa e serviço de terceiro.** `CommissionService.GerarDaEntregaAsync` não filtrava por tipo de item: delegava a regra ao `WHERE i.type = 'Labor'` do SQL de `FinanceQuotePort`. Só que "comissão é sobre mão de obra" (FIN-04) e "terceiro que não executou não gera" (RN-20) são regra de NEGÓCIO, e aquela porta é declaradamente trocável. Uma projeção tipada sobre o EF, ou um dublê, mandaria peça, taxa e terceiro para a folha da equipe sem nada acusar — e o erro cai do lado caro. A regra virou `CommissionService.EhComissionavel`, aplicada antes da checagem de idempotência, com comparação sem caixa porque o tipo chega como texto cru de `quote_items`. A mesma regra foi replicada no seed, para seed e cálculo real produzirem as mesmas linhas.
2. **Cobrança repetida de hora em hora.** A guarda "um aviso por dia" comparava `DateOnly.FromDateTime(LastReminderAt)`, que é instante **UTC**, com o dia **local do tenant** que o `SchedulerWorker` passa. São dois relógios: num tenant em fuso à frente do UTC o dia gravado fica antes do dia local inteiro, a guarda nunca morde e o cliente recebe a mesma cobrança a cada tick. Entrou um segundo critério por janela de 20 h (`ReceivableService.JanelaDoAviso`), que não suprime aviso legítimo porque D+3 e D+10 estão a sete dias um do outro.

O terceiro caso era defeito de teste: o dublê criava `ServiceCatalogItem` (entidade do `catalogo`) sem `Code`, que é obrigatório e único por tenant, então dois serviços colidiam em string vazia. Corrigido criando a linha como o módulo dono a cria, inclusive o `SearchText` pelo helper do catálogo.

**Nenhum dos três era regressão das tabelas vizinhas.** Simplesmente nunca tinham rodado. É o argumento mais forte para o agente rodar a suíte em contêiner ANTES de entregar, e não só compilar — o comando vai no prompt das próximas ondas.

## Conferência no navegador (fim da Onda 2b)

Ambiente: Docker completo (`docker compose -f docker/docker-compose.local.yml up -d --build`), banco migrado com 4 migrations, demo semeado, API em 5187, front do Docker em 8087 e Vite em 5173.

### Dois Dockerfiles nunca tinham sido exercitados, e os dois estavam quebrados

Até aqui o compose só era usado para subir o Postgres. Com o Controle Inteligente de Aplicativos passando a bloquear também a EXECUÇÃO do `MareAuto.Host.exe` recém-compilado (e não só o carregamento da DLL pelo `dotnet ef`), rodar a API fora do contêiner deixou de ser possível nesta máquina, e aí as duas falhas apareceram:

1. **Não existia `.dockerignore`.** O `COPY src/backend/<Projeto>/` levava junto o `obj/` da compilação do Windows e sobrescrevia o `project.assets.json` que o `dotnet restore` tinha acabado de gerar dentro do contêiner. O arquivo do Windows aponta para `C:\Users\...\.nuget\packages`, e o `dotnet publish --no-restore` falhava com `NETSDK1064: Package Microsoft.AspNetCore.OpenApi, version 10.0.15 was not found. It might have been deleted since NuGet restore` — uma mensagem que manda procurar no lugar errado, porque o restore funcionou e foi atropelado depois. Criados `.dockerignore` na raiz e em `src/frontend`.
2. **O Dockerfile do front copiava de fora do contexto de build.** `COPY ../../docker/nginx.conf.template` com contexto em `src/frontend` é impossível: COPY não sai do contexto. O contexto passou para a raiz do repositório, igual ao da API, e os caminhos foram ajustados.

Também mudei o padrão do proxy do Vite de `localhost:5135` (API local, agora bloqueada) para `localhost:5187` (API do Docker), com `VITE_API_URL` ainda mandando para quem tiver o `dotnet run` funcionando.

### Tela de Lembretes abria em branco

`Error: A slot prop is required. Valid slot names are "selection"`, lançado pelo `Checkbox` do react-aria. `Column` e `Cell` da tabela publicam um `CheckboxContext` com o slot `selection` (a seleção nativa da tabela), e um `Checkbox` dentro deles sem slot declarado **lança** — derrubando a página inteira, não só o componente. A seleção daquela tela é do estado da própria página (envio em lote), então o certo é `slot={null}`, que sai do contexto em vez de entrar no slot. Conferido que nenhuma outra tela repete o padrão: só a `table.tsx` da base usa `slot="selection"`, e corretamente.

**Vitest não pegaria isso**: os testes do módulo cobriam rótulos e cliente de API, não a renderização da página. Vale um teste de render por página nas próximas ondas.

### Verificado de ponta a ponta

- Login, Pátio (cartões com placa, bandeira, cronômetro e ação primária), detalhe da OS com as sete abas registradas na ordem certa, Orçamento, Execução, Garantias e Lembretes.
- **A aprovação de orçamento pelo link público, que era o defeito do portão `Publico`**: `POST /api/public/os/{token}/orcamento/decidir` devolveu `{"resultado":"Approved","totalAprovado":180.00}`, a OS #92 foi de `QuoteSent` para `Approved`, o histórico gravou o ator como **"Cliente"** (e não um papel emprestado) e o `AcceptanceRecord` ficou com método `PublicLink`, nome, IP, user-agent e hash de 64 caracteres.
- Módulo desligado responde certo: `/api/financeiro/resumo` → `403 modulo_desligado` com o texto que manda ativar em Configurações.
- Seed das 12 tabelas novas, inclusive os 4 lembretes de preventiva que só existem porque o gancho passou a rodar depois do recálculo do plano.
- Índice parcial no banco: `CREATE UNIQUE INDEX ux_work_logs_aberto_por_usuario ON auto.work_logs USING btree (tenant_id, user_id) WHERE (ended_at IS NULL)`.

### Pendências abertas desta conferência

1. **Aviso de `key` duplicada no `Timeline`** do detalhe da OS (React). Não quebra nada hoje, mas lista sem chave estável reordena errado quando o conteúdo muda.
2. **390 px não foi conferido**: nesta configuração o navegador mantém o viewport em 1536 por mais que a janela seja redimensionada, então a verificação de celular precisa de outro caminho (emulação de dispositivo ou medir no CSS). Fica para a revisão adversarial, junto com a divisão do pacote do front.

## Onda 2d — módulo `busca`

Primeiro módulo a entregar com a suíte REALMENTE executada (72 testes de backend em contêiner, 65 no front). O comando do contêiner no prompt funcionou.

- **DI**: `services.AddBusca();` depois de `AddClientes()` — reusa o `ICustomerSearchService` de lá, que é a mesma consulta da lista de clientes. Sem worker, sem job, sem seed, sem evento: a busca só lê.
- **Front**: `buscaRoutes` é `[]` de propósito e `buscaNavItems` também. **O import é que registra a fonte de resultados** (`registerCommandSource`, mecanismo que a fundação já tinha). Não remover o import por parecer inútil — `pages/busca/routes.test.tsx` trava isso.
- **Uma rota**: `GET /api/busca?q=`.

### Falta um índice GIN, e sem ele a meta de tempo não se cumpre

As colunas `SearchText` de `customers`, `vehicles` e `service_orders` têm índice **B-tree**, e `LIKE '%termo%'` não usa B-tree. API §22 pede resposta abaixo de 300 ms. Com volume, não vai. A migration precisa de `CREATE INDEX ... USING gin (search_text gin_trgm_ops)` nas três tabelas; as extensões `pg_trgm` e `unaccent` a fundação já declara. **Isto é tarefa minha, não do módulo** (migrations são do integrador), e é a mesma pendência que a Onda 1 já tinha anotado para clientes e catálogo.

O plano B contra erro de digitação usa `pg_trgm` e está atrás de `_db.Database.IsNpgsql()`: no SQLite dos testes esse ramo não roda, e lá a busca é exata. Testar o trigram exige o PostgreSQL do compose.

### Duas armadilhas de detecção que os testes pegaram

1. **"GOL2015" casa com o padrão antigo de placa.** Quem digitava "gol 2015" tinha o texto detectado como placa, não achava nenhum Gol 2015 e ainda recebia a oferta "Nova entrada com a placa GOL-2015". Agora placa exige um único token, e a placa digitada separada continua sendo achada pela forma colada.
2. **"ABC1323" é a MESMA placa de "ABC1D23"** no padrão antigo. Sem comparar as duas grafias, a paleta mostrava o carro e oferecia cadastrá-lo de novo ao lado.

### Acessibilidade da paleta (aplicado por mim na fundação)

O foco nunca sai do campo de texto, então marcar a linha com `aria-selected` não bastava: sem `aria-activedescendant` o leitor de tela não anunciava nada ao navegar com as setas. Cada linha ganhou id e o campo passa a apontar para a linha ativa.

### Por que os padrões de CONTEXTO §5.4 não valem na paleta

Decisão consciente do módulo, e correta: cada linha é um `role="option"` dentro do listbox da fundação, e botão dentro de option quebra a navegação por teclado (o Enter da paleta aciona o próprio option) e a semântica ARIA. Por isso não há `ContactActions` nas linhas de cliente — o contato fica a um Enter de distância, na ficha. Se um dia quiser contato na paleta, o caminho é a fundação aceitar um slot de ação por linha, não aninhar botão no option.

## ARMADILHA DE ONDA: módulo mapeado antes de ser registrado

Aconteceu ao subir a API no meio desta onda e vai repetir em toda onda futura. As rotas entram pela **varredura** de `IEndpointModule`, mas os serviços só existem se alguém chamou `Add<Modulo>()` no `Program.cs`. Faltando o registro, o ASP.NET não reconhece o parâmetro como serviço, assume que é corpo da requisição e recusa a rota com:

```
System.InvalidOperationException: Body was inferred but the method does not allow inferred body parameters.
Parameter           | Source
servico             | Body (Inferred)
```

A mensagem fala do **parâmetro**, nunca do módulo, e o `dotnet build` não pega nada: só aparece ao montar o pipeline. O `Program.cs` agora reconhece essa mensagem e explica a causa no log fatal.

**Consequência prática para a orquestração**: enquanto uma onda roda, a API não sobe, porque os módulos dos agentes já estão na árvore sem registro e sem migration. Isso é esperado. Subir a API é passo de integração, depois da migration da onda.

## Onda 2d — módulo `configuracoes`

88 testes de backend e 47 de front, todos executados. Aplicou os padrões de CONTEXTO §5.4 por conta própria depois do aviso: `linha-de-filtros` nas linhas de controles mistos e `RowActions` nas linhas de baia e de modelo de checklist, com a ação destrutiva no menu.

- **DI**: `AddConfiguracoes()`. Duas interfaces novas, nenhum singleton. **Sem entidade nova e sem campo novo em `TenantSettings`** — os 43 parâmetros de DOMINIO §2.2 já estavam lá, e um teste por reflexão trava os dois sentidos: campo novo na entidade que ninguém publicar deixa o teste vermelho, e campo publicado que não existe na entidade também.
- **Sem seed próprio, de propósito**: cada "restaurar padrão" reaproveita a MESMA fonte de quem semeia (termos e chips da fundação, baias e horários do `agenda`, checklists do `execucao`). Duas fontes de verdade para o mesmo padrão é como elas divergem.
- **Sem evento**, só `ActivityLog` em toda mutação, com destaque nas duas que mudam o sistema: trocar módulo e restaurar a agenda.

### Decisões que valem registrar

- **`GET /api/configuracoes/baias` ficou aberto a qualquer autenticado**, contra a letra de API §3, que põe `configuracoes.editar` na linha inteira. É esta rota que o `osApi.baias()` chama para a OS escolher a baia, e a Recepção não tem `configuracoes.editar` — com 403 a lista continuaria vazia, que é o bug que já existia. Nome de rampa não é dado de cliente. A ESCRITA segue restrita. Mesmo critério para horários.
- **Oito abas, não as nove de TELAS §3.29.** Radar e Mensagens viraram grupos dentro de Atendimento, porque tudo o que mostrariam é parâmetro do mesmo registro e um único `PUT /parametros` grava os sete grupos. Duas abas para dois grupos do mesmo formulário seriam dois lugares para salvar a mesma coisa. Chips de queixa, que §3.29 não listava, virou aba porque o briefing pede.
- **Bloqueios recorrentes ficaram de fora**: já existem em `/api/agenda/bloqueios` com tela própria. Replicar seria uma segunda tela para o mesmo cadastro.
- **Baias e horários são por filial.** Com `MultiBranchEnabled` desligado isso é sempre a filial do token. Quando filiais entrar, a tela precisa de um seletor.

### Logo da oficina nas páginas públicas (resolvido por mim)

O módulo apontou e eu apliquei: `IFileStorage.EhChavePublica` não tratava `tenants/{id}/logo/…` como pública, então o logo não carregava em `/p/*`. Um `<img src>` não manda cabeçalho de autorização, e a URL assinada de 1 h expira enquanto o link do cliente vale por dias. O escopo `logo` passou a ser público — é o nome e a marca de quem está mandando a mensagem, já público por definição. Foto de veículo, anexo, assinatura e termo seguem exigindo token, e entrou um teste exaustivo nos dois sentidos, inclusive para `logotipo` (que compartilha o prefixo) e para `tenants/{id}/anexos/logo/…` (logo no meio do caminho não vale).

### Pendência que sobrou

`BaiasEHorariosService` nasceu em `Services/Settings/` porque o módulo `agenda` só publicou serviço de LEITURA de disponibilidade. É candidato natural a virar `IAgendaSetupService` dentro do `agenda` numa onda futura: mover o arquivo e trocar o namespace.

## Onda 2d — módulo `relatorios`

53 testes de backend e 59 de front, todos executados. É o dono da tela inicial, que até agora dizia "Em construção".

- **DI**: `AddRelatorios()` por último. Dois `IScheduledJob`: resumo diário (janela de 60 min a partir de `DailySummaryHour`) e semanal (desligado por padrão).
- **Front**: **duas** rotas — `/` (Início, sem guarda) e `/relatorios`. `relatoriosNavItems` traz as keys `inicio` e `relatorios`, as duas iguais às da base.
- **Migration**: `scheduled_report_runs`, com único `(tenant_id, report_key, run_date)` e `SummaryJson` como `jsonb`.
- **Seed**: em `DemoAposPlano`, com números CONTADOS das OS entregues reais em vez de inventados.

### Resolveu sozinho o problema do pacote grande

`/relatorios` entra por `React.lazy` com o Suspense dentro do próprio elemento de rota, então o recharts (~100 KB comprimido) sai do pacote inicial. O Início fica em import direto porque é a rota `/` e NF-01 pede primeira interação abaixo de 1 s no 4G. É exatamente o desenho que eu tinha anotado como pendência quando medi 433 KB: o registro de abas da OS continua eager, só o componente pesado é tardio.

### Três decisões técnicas que valem registrar

1. **Soma por dia acontece em C#, não no banco.** O balde é o dia LOCAL da oficina e a coluna é UTC. Agrupar no banco exigiria `date_trunc` no PostgreSQL e `strftime` no SQLite: duas sintaxes, dois resultados, e o teste ficaria verde no SQLite enquanto a produção somaria o dia errado. Tem teto explícito (732 dias, 20.000 OS, 100.000 linhas de histórico).
2. **Radar e estoque são lidos por tabela opcional**, resolvida pelo nome CLR da entidade no modelo do EF, com o identificador delimitado pelo gerador do provedor — por isso funciona no PostgreSQL e no SQLite. Sem a tabela, o cartão diz "ligue o Radar para ver" e **nunca mostra zero**, que seria mentira. Agora que as duas entidades entraram, dá para trocar por LINQ tipado.
3. **Com o financeiro desligado, os indicadores de dinheiro vêm nulos, não zero.** Zero é um fato; nulo é "não sei". O resumo escreve travessão.

### Paleta dos gráficos

Usa o passo 400 das cores utilitárias porque o tema inverte 400 e 600 no escuro, e esse é o único par dentro da faixa de luminosidade nos dois modos. Validada para visão normal e para daltonismo. O único aviso é contraste abaixo de 3:1, compensado com legenda sempre presente, totais rotulados e a mesma informação em tabela e CSV. Sem pizza e sem dois eixos verticais.

### Teste instável que eu consertei

`pages/configuracoes/index.test.tsx` renderiza as oito abas e leva ~8 s quando a suíte roda inteira (um worker por arquivo, 47 arquivos disputando a máquina), contra ~1 s sozinho. O limite padrão de 5 s derrubava dois casos. Subi para 20 s **naquele arquivo**. Flaky por TEMPO é o pior tipo: o nome do teste manda procurar defeito no código da aba, que está certo.

## Onda 2d — módulo `estoque`

72 testes de backend e 71 de front, todos executados. **O teste de render pegou dois defeitos reais antes da entrega** — é a prova de que aquele pedido valeu:

1. `dataHora` importado de `labels/base`, onde ele **não existe** (vive em `labels/os`). O `tsc` não pega, porque o barril é `export *`: o nome vira `undefined` em tempo de execução e a aba Movimentos quebraria com "dataHora is not a function". É o mesmo mecanismo do ciclo que quebrou `roleLabel` na Onda 1.
2. No seed, a baixa e a devolução do óleo tinham o mesmo instante, e o extrato saía fora de ordem: a coluna "saldo depois" lia 24 → 21 → 20. Exatamente o sintoma de livro-caixa torto que aquela coluna existe para denunciar.

- **DI**: `AddEstoque()` já chamado, depois de catálogo, OS e execução. Um `IScheduledJob` de 1 h (e não de 24 h: o agendador guarda a última execução em memória, então com 24 h um processo que reinicia todo dia nunca fecharia a janela; o dedupe diário por peça é do despachante).
- **Migration**: `stock_movements`, `purchase_orders`, `purchase_order_items`, 8 índices, nenhum parcial.
- **Front**: `/estoque` e `/estoque/compras`. `/estoque/fornecedores` virou **redirecionamento** para `/catalogo?aba=fornecedores` — a aba é atalho (TELAS §3.19) e a tela completa é do catálogo (CAT-06). Deixar o placeholder daria uma terceira tela de fornecedor, vazia.

### A regra de ouro do `execucao` foi respeitada

Zero escrita em `PartRequest.Status`. Separar, entregar e cancelar passam por `IPartRequestService.AtualizarAsync` (que é quem dispara T25 e publica `service_order.parts_received`), e os ids do estoque vão por `VincularEstoqueAsync`. Sem o `execucao` na árvore, as ações devolvem `503 execucao_nao_disponivel` em vez de estourar.

### Quatro rotas a mais que API §17 não tinha

A fila do estoquista (EST-04) não tinha rota. A fila em si é de §9, mas o EFEITO material — reserva, baixa e liberação — é do estoque e precisa acontecer na mesma transação da mudança de status. Entraram como rota de AÇÃO (`/separar`, `/entregar`, `/cancelar`), não como PATCH de status, justamente para a regra de ouro ser estrutural e não combinada.

### Dinheiro: o que move o custo médio e o que não move

Só ENTRADA com custo informado. Baixa, devolução, ajuste e reserva não mexem. A devolução volta pelo mesmo custo com que saiu — ponderar de novo contaria a compra duas vezes. A função é pura e testada caso de borda por caso de borda, inclusive saldo zero, saldo negativo, quantidade fracionada e três entradas seguidas sem acúmulo de erro.

**Ordem fixa no recebimento de compra**: entrada com o custo da nota primeiro, depois a baixa das linhas ligadas a pedido de peça, e o status do pedido por último. Inverter os dois primeiros faria a baixa esbarrar em "saldo insuficiente" da peça que acabou de chegar. Recebimento PARCIAL de uma linha ligada a pedido **não** destrava a OS: meia peça não executa serviço.

### Pendência de demo

A fila do estoquista nasce vazia no demo: o seed do `execucao` cria o pedido de peça ANTES de o `estoque` criar as peças, então ele cai em texto livre sem `PartId`. Resolver é inverter a ordem dos dois hooks em `Program.cs` (o seed do estoque não depende de nada do execucao) ou dar peças ao `CatalogSeedDefaults`, que hoje não semeia nenhuma.

## Onda 2d — módulo `radar` (a feature destaque)

164 testes de backend e 44 de front, todos executados. **Dois defeitos reais que os testes pegaram antes da entrega:**

1. `Dictionary<Guid, DateOnly>.GetValueOrDefault` devolve `01/01/0001`, porque `DateOnly` é tipo de VALOR e não tem nulo. Resultado: todo cliente sem histórico de mensagem virava "sem contato há 2025 anos", e o sinal de relacionamento disparava para a base inteira. É o tipo de erro que passa em revisão porque a linha parece certa.
2. `radar.rule_review` não saía na terceira marcação de "não se aplica": a contagem lia só o banco, e a decisão em curso ainda não estava salva. O evento tem de sair na mesma transação que a causa.

- **DI**: `AddRadar()`. Um `BackgroundService` (tick de 10 min: lote diário no fuso do tenant, refil quando a fila cai abaixo de 10, e troca do texto de reserva por texto de IA) e três `IScheduledJob`.
- **Migration**: `radar_suggestions`, com o índice parcial escrito à mão (abaixo). `SuggestedServiceIds`/`SkippedByUserIds` como coleção primitiva, `SignalsJson` como `jsonb`.
- **Seed**: em `DemoAposPlano`, porque todo sinal de plano depende do status derivado pelo recálculo. Usa o avaliador, o pontuador e os textos de reserva REAIS, então o demo acompanha as regras em vez de inventar texto.
- **Não publica `service_order.contact_opened`**: quem publica é o `os`, ao criar a OS em Contato. Publicar dos dois lados daria aviso dobrado da mesma transição.

### Índice parcial escrito à mão na migration

`ux_radar_viva_por_veiculo`: único em `(tenant_id, vehicle_id)` **onde** o status é `Queued` ou `Snoozed` (DOMINIO §2.13). `HasFilter` não existe no SQLite dos testes. Sem ele a garantia seria só de código, e duas gerações concorrentes poriam o mesmo carro duas vezes na fila — **o cliente receberia duas mensagens sobre o mesmo carro**, que é o pior defeito possível nesta feature.

### Índices de busca, também à mão

`LIKE '%termo%'` não usa B-tree, e é B-tree o que as Configurations declaram em `search_text`. Entraram três índices GIN com `gin_trgm_ops` em `customers`, `vehicles` e `service_orders`, fechando a pendência que o módulo `busca` levantou e que a Onda 1 já tinha anotado. GIN e não GiST porque a busca é de leitura intensa e escrita rara.

### Um detalhe visual que só aparece com dado real

A Wikipédia devolve, para alguns modelos, **o logo da marca** como imagem do artigo. Recortado com `object-cover` numa faixa alta, um logo vira uma parede de marca que engole o cartão — foi o que aconteceu com o C3 Picasso. O cartão agora mede a proporção no `onLoad`: abaixo de 1,2:1 é logo, não foto, e passa a caber inteiro sobre o degradê discreto do Radar. Continua informando a marca sem fingir que é a foto do carro.

### `BaseAddress` com path + rota com barra inicial = o `/v3` desaparece

O cliente do Asaas respondia **404 em tudo** no primeiro teste contra o sandbox de verdade. Causa: `BaseAddress = "https://api-sandbox.asaas.com/v3"` (sem barra no fim) com rota `"/customers"` (com barra no começo). O .NET resolve a URI relativa **a partir da raiz** e descarta o `/v3` — a requisição ia para `https://api-sandbox.asaas.com/customers`.

A correção é a dupla: barra NO FIM do `BaseAddress` e rota SEM barra no começo. O que interessa para as próximas integrações:

- **nenhum teste com dublê acha isso**, porque o dublê é chamado depois da montagem da URL. Foi preciso uma chamada real (com chave inválida, que o provedor rejeita sem criar nada) para o 404 aparecer;
- o teste de regressão que ficou (`AsaasPixChargeProviderTests.Toda_chamada_mantem_o_v3_no_caminho`) olha a URL do `HandlerFalso`, e não o resultado — é o único jeito de um dublê cobrir montagem de URL;
- o `StripePixChargeProvider` não tem o problema porque monta URL absoluta em cada chamada. As duas formas são válidas; misturar as duas no mesmo projeto é o que confunde.

**Padrão para o próximo provedor HTTP**: ou URL absoluta em toda chamada, ou `BaseAddress` terminando em `/` com rotas relativas sem barra. E um teste que confira a URL final.

### A chave da integração de pagamentos continua `"pix"` — dívida consciente

O card chama-se "Pagamentos online" e cobra PIX, cartão e boleto, mas `IntegrationProviders.Pix` vale `"pix"` e é essa a string gravada em `integration_settings.provider`. Renomear é uma linha de SQL (`UPDATE auto.integration_settings SET provider = 'pagamentos' WHERE provider = 'pix'`) mais o seed, o front (`pix: PixForm` no mapa de cards) e os docs — e não muda comportamento nenhum.

Ficou como está porque a troca entra no caminho crítico de uma feature de dinheiro para ganhar só clareza interna. **Se for feito, é numa migration isolada, sem nada mais no mesmo commit.** Os tipos de código já foram renomeados (`IPaymentChargeProvider`, `AsaasChargeProvider`, `StripeChargeProvider`, `PaymentChargeService`, `PaymentProvider`), então o que resta desalinhado é só a string.

### Teste que depende do relógio REAL é bomba de tempo

`ReminderServiceTests.EscoposNaJanelaAsync_...` começou a falhar sozinho em 07/12/2026, sem ninguém tocar em `lembretes`. Causa: a janela é medida do relógio FIXO do teste (`AgoraUtc = 06/12/2026`) e o `CreatedAt` da entidade nasce de `DateTime.UtcNow` — o relógio real. Enquanto a data real esteve antes de `AgoraUtc + 1 dia`, o teste passou; depois, não.

A correção é alinhar os dois no teste (`r.CreatedAt = LembretesBanco.AgoraUtc` antes de medir). **O padrão para o resto da suíte**: quando o teste usa relógio fixo, toda data que entra na conta tem de vir desse relógio — `BaseEntity.CreatedAt` é a que escapa, porque é preenchida no construtor e ninguém lembra dela.

## Onda 2d — link público de agendamento (AGE-06)

Migration `20261207121843_AgendamentoPublico`: tabela `auto.public_booking_settings` (`UX(tenant_id)`) + 6 colunas em `auto.appointments` + `UX(tenant_id, public_booking_slot_key)` + `IX(tenant_id, contact_phone, date)`. Gerada em contêiner pela receita acima; **nada escrito à mão** — não há índice parcial nem GIN aqui, e isso é decisão, não esquecimento (ver abaixo).

### O índice único da vaga é único e NÃO parcial

`public_booking_slot_key` é nula em todo agendamento criado no balcão — e no Postgres `NULL`s não colidem entre si num índice único. Então `UX(tenant_id, public_booking_slot_key)` já aceita milhares de agendamentos internos sem conflito, e serve de última linha de defesa só para os pedidos do link. Escrever um índice parcial (`WHERE public_booking_slot_key IS NOT NULL`) daria o mesmo resultado e custaria SQL na mão na migration e um `HasFilter` que o SQLite dos testes não suporta. Ficou declarativo.

### `{{link.agenda}}` apontava para uma rota que nunca existiu

Achado do agente ao mapear as variáveis, e era um defeito **em produção, na mensagem de maior alcance**: `NotificationDispatcher.MontarVariaveis` resolvia `{{link.agenda}}` sempre como `{BaseUrl}/p/agenda`, caminho que não existe em `main.tsx`. O template padrão de `maintenance.due` usa essa variável e é marketing — ou seja, **todo cliente com opt-in** que recebesse o aviso de revisão recebia um link para a tela de "não encontrado".

Agora a variável resolve o link público REAL da oficina (mesmo escopo, id e versão de token do `IPublicBookingSettingsService`, então "gerar outro link" invalida os dois juntos) e fica **vazia** quando não há link publicado — e o template passou a trazer o trecho dentro de `{{#link.agenda}}…{{/link.agenda}}`, que leva a frase inteira embora. Três testes em `NotificationDispatcherTests` trancam os três casos (com link, sem linha de configuração, link desligado).

Duas decisões de implementação: a consulta extra só acontece para o evento cujo texto realmente cita a variável (`CitaAgenda`, olhando o template salvo E o padrão do sistema), e o despachante lê a tabela em vez de chamar o serviço — o serviço CRIA a linha quando ela não existe, e um evento de manutenção não é hora de inventar configuração de agenda dentro da transação da mutação.

### A falha mais silenciosa da integração, agora com teste

A rota pública do módulo (`agendaPublicRoutes`) existia, compilava, tinha teste próprio e **não estava registrada** em `MODULE_PUBLIC_ROUTES`. Nada acusa isso: o módulo passa, o `tsc` passa, o `vite build` passa — e o cliente que recebe o link cai em "não encontrado". `src/frontend/src/main.test.ts` agora lê o `main.tsx` como TEXTO e cobra, para **todo** `export const …Routes` de `pages/*/routes.tsx`, que o nome esteja importado e espalhado, que as públicas estejam em `MODULE_PUBLIC_ROUTES` e que nenhuma pública tenha caído em `MODULE_ROUTES` (lá dentro ela exigiria sessão). Ler como texto é de propósito: importar `main.tsx` executaria `createRoot`, e a suíte roda em Node sem DOM.

### Corrida que sobrou (consciente)

Serviço longo que ocupa mais de uma faixa: a capacidade é conferida faixa por faixa e a chave de vaga tranca uma faixa só, então dois pedidos simultâneos podem, no limite, ficar sobrepostos na segunda faixa. O resultado é uma faixa com um encaixe a mais, visível para a recepção na agenda — nunca um agendamento duplicado nem um horário perdido. A correção seria `pg_advisory_xact_lock` por `(tenant, data)`, que o SQLite dos testes não tem: viraria caminho de código diferente entre teste e produção. Fica registrado em vez de meio-feito.

### O defeito que SÓ apareceu no ar: oficina "fechada" todos os dias

O teste de fumaça contra o Postgres real mostrou a página pública devolvendo os 7 dias com `fechado: true` e 31 dias sem horário nenhum — com o banco tendo seg–sex 08–18 e sáb 08–12. A causa não estava no módulo novo:

`AvailabilityService.HorariosAsync(tenantId, filialId, ct)` filtra `h.BranchId == null || h.BranchId == filialId`. A seed (e o "restaurar padrão" das Configurações) gravam as 7 linhas **na filial padrão**, porque toda oficina tem uma (DOMINIO §2.1). Quem chama com `filialId: null` — a rota pública (`PublicAgendarEndpoints`) e o próprio `SlotsAsync` (linha 215, por trás de `GET /api/agenda/disponibilidade`) — descartava **todas** as linhas. Resultado em produção: link público dizendo que a oficina nunca abre, e `slots: []` na disponibilidade interna. Esse segundo é **pré-existente**, não tem nada a ver com AGE-06.

Correção em `HorariosAsync`: quando ninguém pede filial e nenhuma linha é geral (`BranchId` nulo), cai na filial padrão. Um lugar só, e todos os chamadores presentes e futuros consertados.

**Por que 1.976 testes não pegaram**: `AgendaBanco` não criava `Branch`. Sem filial, a seed grava as linhas com `BranchId` nulo — um banco de teste mais amigável que a produção. A fixture agora cria a filial padrão (como o provisionamento real); removendo a correção, **12+ testes de agenda ficam vermelhos** (conflito, agendamento, link público). É a mesma lição do `BaseAddress` do Asaas, por outro caminho: o dublê confortável esconde a montagem errada.

Regra que fica: **fixture tem que nascer igual ao provisionamento**. Se o `SeedData` real cria uma linha, a fixture cria também — senão o teste está medindo um mundo que não existe.

### Cuidado com teste de fumaça agora que a uazapi está ligada

A integração uazapi está `enabled`/`Ok` no tenant de demonstração. Um `POST /api/public/agendar/{token}` dispara `appointment.public_requested` de verdade: o `OutboxWorker` **envia** e grava `provider_message_id`. No teste deste integrador a mensagem foi para `5585999990002`, o número de placeholder da "Recepção Demo" da seed (não existe no WhatsApp), e as três linhas criadas (agendamento, outbox, sino) foram apagadas depois. Para o próximo: desligar a integração antes, ou conferir só a fila sem deixar o worker rodar.

### Observado uma vez, sem reprodução: `configuracoes/index.test.tsx`

Numa execução da suíte do front (a que rodou junto com o `prettier --write` no mesmo comando), `"/configuracoes · render das oito abas > a aba oficina renderiza sem lançar"` falhou; a mensagem não foi capturada. Em 4 execuções seguintes, incluindo o arquivo isolado, passou — 645/645. Fica registrado sem causa atribuída: o helper `renderizar()` faz `await import("@/pages/configuracoes/index")` DENTRO do teste, e import frio sob carga é candidato a estourar o timeout de 5 s do vitest. Se voltar, hoistar o import ou subir `testTimeout` — não antes, porque mudar os dois sem evidência só mascara.

### CORREÇÃO: o SQLite dos testes ACEITA `HasFilter` (índice parcial)

Estas notas afirmavam, em vários lugares, que índice parcial não cabe na configuração da entidade porque "o SQLite dos testes não aceita `HasFilter`". **É falso**, e eu repeti isso em quatro prompts de agente hoje. O SQLite tem índice parcial desde a versão 3.8.0.

A prova está na própria base, sem guarda de provedor nenhuma:

- `CustomerConfiguration` → `.HasFilter("document IS NOT NULL")`
- `NotificationConfiguration` → `.HasFilter("read_at IS NULL")`
- `OutboxMessageConfiguration` → `.HasFilter("idempotency_key IS NOT NULL")`

Os três são incondicionais, passam pelo `EnsureCreated` das fixtures SQLite e a suíte inteira (2.174 testes) está verde. Se o provedor recusasse, toda fixture que cria `Customer` explodiria no arranque.

**O que a crença custou**, e que vale revisitar quando alguém mexer nesses arquivos: `PaymentChargeConfiguration`, `QuoteConfiguration`, `RadarSuggestionConfiguration` e `ReminderConfiguration` trocaram índice parcial por índice comum ou o escreveram à mão na migration, e `NiveisEquipe/TeamMemberProfileConfiguration` acabou de nascer com o mesmo contorno (índice completo em `suggested_level_id`, que é minoria das linhas). Nenhum está errado — só mais largo que precisava. **Os comentários desses cinco arquivos repetem a afirmação falsa**: quem passar por eles, corrija o comentário junto.

A restrição real do SQLite é outra, e mais estreita: o filtro tem de ser determinístico e só referenciar colunas da própria tabela. `WHERE coluna IS NOT NULL` e `WHERE coluna = 'valor'` cabem. **GIN continua sendo só do PostgreSQL** — essa parte da nota está certa e segue valendo.

Como isto passou tanto tempo: a afirmação nasceu de um erro real de migration gerada à mão (atributo manual, outro problema), foi anotada como se fosse limitação do provedor, e ninguém testou de novo — cada agente novo recebia a nota como fato verificado. Lição que vale além deste caso: **nota sobre limitação de ferramenta precisa de data e de como foi verificada**, senão ela se propaga sozinha.

### `<img src>` não manda `Authorization` — e isso some na revisão

Ao ligar a foto real do carro (VEI-09) a API ficou certa e a tela ficou errada: `GET /api/vehicles` devolvia `fotoUrl` apontando para `/api/arquivos/{chave}`, o DTO estava certo, o teste de render passava, e a lista mostrava **silhueta** em todo carro com foto.

A causa: `GET /api/arquivos/{key}` autoriza por **token assinado na query** (`?t=`, 1 h) OU por usuário autenticado do mesmo tenant. A sessão desta aplicação é **JWT em memória**, não cookie — então a requisição que o `<img>` faz sai ANÔNIMA, cai no `404` e o componente mostra o fallback. Nada registra erro: a tela parece apenas "sem foto".

Três consequências para quem for mexer nisto:

1. **Toda URL de arquivo que vai parar num `<img>`, `<video>` ou `<a download>` precisa de `IFileStorage.GetUrl(chave)`** — nunca `/api/arquivos/{chave}` montado à mão. Há um ajudante para isso: `API/Common/ImagemDoCarro.cs`.
2. **Guarde a CHAVE, não a URL.** `Vehicle.PhotoStorageKey` é chave justamente porque a URL assinada envelhece em 1 h; gravada no banco, ela nasce quebrada no dia seguinte. (O mesmo vale para `TenantSettings.LogoUrl`, que já tinha `LogoNormalizado` cortando o `?t=` pelo mesmo motivo.)
3. **Propriedade calculada na entidade não serve para isso.** A primeira versão tinha `Vehicle.FotoReal => $"/api/arquivos/{PhotoStorageKey}"`: compila, parece certa, passa em teste de unidade e quebra só no olho de quem abre a tela — porque a entidade não alcança o storage que assina. Foi removida; quem monta DTO recebe `IFileStorage`.

Como foi descoberto: abrindo a tela. Nenhum teste de backend pegaria — a resposta HTTP estava correta. O que pega isso em teste é afirmar que a URL da foto **tem `?t=`** — está em `MareAuto.Tests/Veiculos/ImagemDoCarroTests.cs`, e é o teste a estender quando outro arquivo do tenant for parar num `<img>`.

### Link público apontando para uma porta que não existe

Depois de um reboot o Vite (5173) não subiu de novo, e a pilha Docker continuou servindo normalmente — mas **todo link público nascia morto**: recuperação de senha, convite, aprovação de orçamento, acompanhamento da OS, link de agendamento, opt-out e os links dentro das mensagens de WhatsApp saem de `App:BaseUrl`, e o padrão do `appsettings.json` é `http://localhost:5173` (Vite + `dotnet run`).

Nesta máquina **não existe API local** — o Controle Inteligente de Aplicativos do Windows bloqueia o `MareAuto.Host.exe` recém-compilado —, então a pilha é inteiramente Docker e o padrão de desenvolvimento estava errado por construção. O `docker-compose.local.yml` passou a fixar:

```yaml
App__BaseUrl: ${APP_BASE_URL:-http://localhost:8087}
App__PublicApiBaseUrl: ${APP_API_BASE_URL:-http://localhost:5187}
```

Assim a pilha fica coerente consigo mesma (front 8087 ↔ API 5187 ↔ links 8087). Quem for trabalhar no front com `npm run dev` põe `APP_BASE_URL=http://localhost:5173` num `docker/.env`, e os links passam a nascer apontando para a aba em que a pessoa está.

**O que isso não conserta:** mensagem já gravada no outbox guarda o texto como foi montado (eram 27 no demo, com link para a 5173). É histórico do que foi enviado e não se reescreve — mas vale lembrar que uma em `Retry` sai com o link velho quando o worker tentar de novo.

Lição geral: **toda configuração que vira link para outra pessoa precisa valer no ambiente em que a pilha realmente roda**, não no ambiente que o `appsettings` imagina. Um link quebrado não aparece em teste nenhum — a API responde 200 e o texto sai bonito.

