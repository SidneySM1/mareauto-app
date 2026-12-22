# Maré Auto · Requisitos

> Documento final de requisitos. Vale junto com `DOMINIO.md` (entidades, máquina de estados, regras), `API.md` (contrato REST), `TELAS.md`, `NOTIFICACOES.md`, `IA.md`, `INTEGRACOES.md` e `PLANO.md`. Convenções técnicas obrigatórias em `CONTEXTO.md`. Idioma da interface: pt-BR.

## 0. Como ler

- **ID**: prefixo do módulo + número (ex.: `OS-07`). O ID é estável; não renumerar.
- **Prioridade**: `P0` = indispensável na primeira entrega (Onda 1), `P1` = segunda onda, `P2` = terceira onda / opcional. Ondas em `PLANO.md` §2.
- **Opcional**: módulo ligável em **Configurações › Módulos** (flag em `TenantSettings`). Quando desligado, menus, campos, colunas e validações do módulo somem e a OS continua funcionando com o comportamento degradado descrito no requisito.
- **Critérios de aceite**: verificáveis; um módulo só é "pronto" quando cumpre `CONTEXTO.md` §7 e dispara os eventos listados na coluna "Eventos" (catálogo completo em `NOTIFICACOES.md`).
- **Status da OS** (exatamente os de `CONTEXTO.md` §6): `Contact` Contato · `Scheduled` Agendado · `CheckedIn` Recebido · `Diagnosing` Em diagnóstico · `QuoteSent` Orçamento enviado · `Approved` Aprovado · `InProgress` Em execução · `WaitingParts` Aguardando peças · `Ready` Pronto · `Delivered` Entregue · `Cancelled` Cancelado.
- **Papéis** (`UserRole`): `Owner` Dono · `Manager` Gerente · `Receptionist` Recepção · `Sales` Comercial · `Mechanic` Mecânico · `MechanicAssistant` Auxiliar · `Finance` Financeiro · `Stock` Estoquista. Abreviações na matriz: O G R C M A F E; `S` = sistema (worker/evento); `Pub` = cliente anônimo via link público.

## 1. Módulos e flags

| Chave | Módulo | Opcional | Flag em `TenantSettings` | Padrão | Comportamento quando desligado |
|---|---|---|---|---|---|
| `fundacao` | Tenant, autenticação, permissões (matriz única), sequências, uploads, contratos compartilhados (abstrações, `SchedulerWorker`, componentes base) | não | — | — | — |
| `equipe` | Usuários, convite, perfil | não | — | — | — |
| `clientes` | Clientes PF/PJ, contatos, consentimento LGPD, importação | não | — | — | — |
| `veiculos` | Veículos, placa, FIPE, prévia/bandeira, km | não | — | — | — |
| `catalogo` | Serviços, peças (preço), kits, fornecedores | não | — | — | — |
| `os` | Ordem de serviço, estados, check-in, anexos, aceites, acompanhamento público | não | — | — | — |
| `orcamento` | Orçamento versionado, aprovação parcial, estimativa, link público | não | — | — | — |
| `execucao` | Pátio, apontamento, checklists, pedido de peça, pronto | não | — | — | — |
| `agenda` | Baias, horários, bloqueios, agendamentos | não | — | — | — |
| `manutencao` | Tipos de manutenção, plano preventivo por veículo, histórico | não | — | — | — |
| `garantia` | Garantia por item, retorno em garantia | não | — | — | — |
| `lembretes` | Lembretes automáticos e manuais | não | — | — | — |
| `radar` | Fila de sugestões (reels) + match | sim | `RadarEnabled` | ligado | Item Radar some da barra inferior e da sidebar; worker não roda |
| `mensagens` | Regras por evento, templates, outbox, sino, webhook de entrada | não | — | — | — |
| `integracoes` | Tela única de integrações, segredos, testes, saúde, log de IA | não | — | — | — |
| `estoque` | Movimentos, saldo, mínimo, compras (fornecedores vêm do catálogo) | sim | `StockEnabled` | desligado | Peça é só linha de preço; `PartRequest` em texto livre notifica Recepção; sem reserva/baixa |
| `financeiro` | Recebimentos, contas a receber, PIX estático, comissão | sim | `FinanceEnabled` (+ `CommissionEnabled`) | desligado | Entrega mostra só toggle "Pagamento recebido" + observação; total da OS é informativo; sem comissão |
| `pesquisa` | NPS pós-entrega | sim | `SurveyEnabled` | ligado | Evento `survey.sent` não dispara; tela Satisfação some |
| `relatorios` | Início (painel), relatórios gerenciais, resumos agendados | não | — | — | — |
| `busca` | Busca global unificada | não | — | — | — |
| `configuracoes` | Oficina, módulos, parâmetros, termos, chips de queixa, baias/horários, checklists, intervalos (abas de Configurações) | não | — | — | — |
| `auditoria` | Tela de auditoria sobre `ActivityLog` (filtros, diff, CSV) | não | — | — | — |
| `filiais` | Multi-filial | sim (P2) | `MultiBranchEnabled` | desligado | Uma filial implícita (`Branch.IsDefault`) |
| `tecnico` | Biblioteca técnica: manual, diagrama e vista explodida — **só link, nada hospedado**; buscas prontas a partir do veículo da tela | não | — | — | — (não custa nada ligado; especificação em `API.md` §26 e `APIS-EXTERNAS-VERIFICADAS.md` §8) |
| `niveis` | Escada de nível do cliente, **marca Cliente+ (VIP, separada da escada)** e níveis da equipe — classificação automática, benefícios e efeitos | sim (P2) | `TiersEnabled` (+ `CustomerTiersEnabled`, `TeamLevelsEnabled` e `TeamRankingPublic`) | desligado | Nenhum selo, desconto por nível, prioridade ou comissão por nível; tudo segue como hoje. Especificação em `NIVEIS.md` |

## 2. Requisitos por módulo

### 2.1 FUN · Fundação (tenant, auth, permissões, auditoria)

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| FUN-01 | Multi-tenant por claim | P0 | Toda entidade de negócio herda `TenantEntity`; filtro global por `tenant_id`; worker recorta na mão; teste xUnit prova que consulta de um tenant não devolve dado de outro, inclusive nas rotas públicas por token. | — |
| FUN-02 | Login, refresh e recuperação | P0 | E-mail + senha (`PasswordHasher`), access 8 h, refresh opaco 30 dias (hash SHA-256), logout revoga; recuperação por link válido 1 h; 10 tentativas/min por IP. | `team.password_reset` |
| FUN-03 | Matriz de permissões central | P0 | `MareAuto.API.Common.Permissoes` (um arquivo só, da fundação, com constantes aninhadas por módulo — `Permissoes.Os.Checkin = "os.checkin"` — e a matriz completa da §3) é o único lugar que decide papel × ação; módulos apenas consomem `Permissoes.Pode(ctx, Permissoes.Os.Checkin)` e não criam arquivo de permissões; 403 `{error, code:"sem_permissao"}`; front espelha em `src/lib/permissions.ts` só para esconder botões. | — |
| FUN-04 | Flags de módulo e parâmetros | P0 | `TenantSettings` com flags e parâmetros da §1 e de `DOMINIO.md` §2.2; `GET /api/configuracoes` entrega tudo em uma chamada; front lê uma vez (`useSettings`) e esconde menus/campos. | — |
| FUN-05 | ActivityLog em toda mutação | P0 | Entidade, id, ação, ator, `changesJson` (antes/depois dos campos alterados), IP, data. Alterações de preço após aprovação, exclusões, reaberturas e reversões recebem `Highlight=true`. Segredos nunca entram no diff. | — |
| FUN-06 | Numeração sequencial por tenant | P0 | `NumberSequence` (`OS`, `PO`) com `UPDATE … RETURNING` em transação; sem buracos visíveis; OS exibida como `#1234`. | — |
| FUN-07 | Fuso horário do tenant | P0 | `Tenant.Timezone` (padrão `America/Sao_Paulo`); janelas de envio, lotes, resumos e "hoje" usam o fuso do tenant; API sempre em UTC. | — |
| FUN-08 | Provisionamento da oficina | P0 | `POST /api/admin/tenants` protegido por header `X-Admin-Key` (`Admin:Key`) cria tenant, settings, filial padrão, sequências, semeia catálogo/tipos de manutenção/templates/regras/checklists e devolve convite do Owner. `Seed:Demo=true` cria o tenant demo com dados realistas (`PLANO.md` §4). | `team.invited` |
| FUN-09 | Segredos cifrados | P0 | `IEncryptionService` AES-256 (IV por valor, chave derivada HKDF de `Encryption:Key`); arranque falha com mensagem clara se a chave tiver < 32 chars; rotação por `Encryption:PreviousKey`. | — |
| FUN-10 | Rate limit por política | P0 | `api` 300/min/usuário · `auth` 10/min/IP · `public` 60/min/IP e 20/min/token · `integracoes-teste` 5/min/usuário · `ia` 30/min/tenant · `lookup-placa` 20/min/tenant · `upload` 60/min/usuário. 429 `{error, code:"muitas_requisicoes", retryAfter}`. | — |
| FUN-11 | Links públicos assinados | P0 | Token = `base64url(id(16 bytes) ‖ HMAC-SHA256(chave,"escopo‖id‖versão")[0..16])`; nada persistido além de `PublicTokenVersion`; escopos e dono da versão: `os` → `ServiceOrder.PublicTokenVersion`, `survey` → `SatisfactionSurvey.PublicTokenVersion`, `optout` → `Customer.PublicTokenVersion` (módulo `clientes`); validade por estado (OS: até 30 dias após Entregue/Cancelado; pesquisa: 15 dias após envio; opt-out: sem expiração). Rotacionar = incrementar a versão. `Tenant.PublicTokenVersion` rotaciona só o `tenantKey` do webhook (API §15.4). | — |
| FUN-12 | Concorrência otimista | P0 | `xmin` como token em `ServiceOrder`, `Quote`, `QuoteItem`, `Appointment`, `Part`; conflito → 409 `{code:"conflito_edicao"}`; front recarrega e avisa. | — |
| FUN-13 | Busca sem acento e trigram | P0 | `HasPostgresExtension("pg_trgm")` e `("unaccent")`; coluna `SearchText` gerada (nome + telefone + documento + placa) com índice GIN. | — |
| FUN-14 | Observabilidade | P0 | Serilog console+arquivo, request logging, `GET /api/health` anônimo, OpenAPI em dev; headers `token`/`Authorization` e corpo de `/api/integracoes` mascarados. | — |

### 2.2 EQP · Equipe

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| EQP-01 | Papéis e permissões | P0 | Os 8 papéis de `CONTEXTO.md` §4.3 com a matriz da §3 deste documento. Owner não pode ser rebaixado pelo último Owner. | — |
| EQP-02 | Convite por link | P0 | Convite (nome, e-mail, telefone, papel) gera link válido 7 dias; aceite define senha; sem SMTP o link aparece na tela para copiar/enviar por WhatsApp; desativar preserva histórico. | `team.invited` |
| EQP-03 | Perfil | P0 | Nome, avatar, telefone WhatsApp (normalizado E.164), especialidades, % comissão padrão, cor na agenda, tema. | — |
| EQP-04 | Reatribuição em lote | P1 | Gerente/Dono: "Reatribuir OS do dia" de um mecânico para outro; grava ActivityLog e dispara `service_order.assigned` ao novo; `ScheduleBlock` do mecânico lista agendamentos afetados. | `service_order.assigned` |
| EQP-05 | Preferências de notificação por usuário | P2 | Por evento que cabe ao papel: in-app e/ou WhatsApp e horário de silêncio pessoal; eventos `Critical` não podem ser desligados por Owner/Manager. | — |

### 2.3 CLI · Clientes

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| CLI-01 | Cadastro mínimo e completo | P0 | Mínimo: nome + telefone (com toggle "tem WhatsApp", ligado). Completo: PF (CPF, nascimento) ou PJ (CNPJ, razão social, fantasia), telefone 2, e-mail, endereço com CEP (BrasilAPI/ViaCEP), observações, tags, origem (Indicação, Google, Passante, Radar, Outro), desconto contratual (`DefaultDiscountPercent`). CPF/CNPJ validados por dígito e únicos por tenant quando preenchidos; telefone duplicado só avisa. | — |
| CLI-02 | Vários veículos e contatos | P0 | N veículos; PJ tem N contatos (nome, função, telefone, recebe mensagens). Transferir veículo entre clientes mantém histórico no veículo. | — |
| CLI-03 | Consentimento LGPD por finalidade | P0 | `CustomerConsent` (canal, finalidade `Transactional`/`Marketing`, concedido, origem, evidência, usuário, IP). Transacional nasce concedido ao cadastrar com WhatsApp (execução de contrato). Marketing é coletado no check-in (checkbox marcado por padrão, gravado no `AcceptanceRecord`) ou pela recepção. Flags derivadas `WhatsAppTransactionalAllowed`/`WhatsAppMarketingAllowed` recalculadas ao gravar. Opt-out por `/p/optout/{token}`, palavra SAIR (webhook) ou recepção. | `customer.opted_out` |
| CLI-04 | Ficha 360 | P1 | Veículos, OS abertas/passadas, saldo em aberto (se Financeiro), mensagens enviadas, lembretes, NPS médio, ticket médio, última visita, consentimentos, botão "Nova entrada" com o cliente. | — |
| CLI-05 | Exportação e anonimização | P1 | `GET /api/clientes/{id}/lgpd/exportar` (JSON) e `POST …/anonimizar` (nome → "Cliente removido", telefone/documento apagados; OS e financeiro preservados). Só Owner/Manager; ActivityLog. | — |
| CLI-06 | Importação por planilha | P1 | CSV/XLSX com modelo para baixar (nome, telefone, placa, marca, modelo, ano, último km, última visita); pré-visualização com mapeamento de colunas e contagem de erros; cria clientes, veículos, `VehicleMileageLog` e `MaintenanceRecord` declarados. | — |

### 2.4 VEI · Veículos

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| VEI-01 | Placa Mercosul, antiga, estrangeira ou sem placa | P0 | Aceita `AAA9A99` e `AAA9999` (com ou sem hífen), grava normalizada; `PlateFormat` derivado; `Foreign` (texto livre ≤ 10) e `None` (zero km). Índice único parcial por tenant (placa não nula e `Status=Active`). Busca também por final do chassi e nome do cliente. | — |
| VEI-02 | Cadastro assistido por placa + FIPE com prévia e bandeira | P0 | Ao completar a placa: veículo existente → card "É este"; novo → se provedor de placa configurado, preenche marca/modelo/ano/cor/chassi (chip "Dados da placa"); sempre oferece FIPE em cascata (categoria → marca → modelo → ano) com valor e código; prévia do modelo e logo da marca servidos pelo backend; falha de provedor em 3 s cai no FIPE sem erro; nunca bloqueia salvar com dados parciais. | — |
| VEI-03 | Nome curto do modelo | P0 | `Vehicle.ModelFamily` (≤ 40) derivado da 1ª–2ª palavra do nome FIPE, editável; usado em cards, headline do Radar, prévia da Wikipedia e `{{veiculo.modelo}}`; `{{veiculo.versao}}` = nome completo. | — |
| VEI-04 | FIPE por categoria | P0 | `VehicleCategory` escolhida antes da marca; `Motorcycle` → `motorcycles`, demais → `cars` (`trucks` fora da v1). | — |
| VEI-05 | Dados técnicos | P0 | VIN (17, sem I/O/Q) opcional, RENAVAM (11, DV) opcional, marca, modelo, versão, ano-modelo, ano-fabricação, cor, combustível, câmbio, categoria, motor, `HasTimingBelt` (nulo = desconhecido), km atual, FIPE (código, valor, mês), status. | — |
| VEI-06 | Histórico de quilometragem | P0 | `VehicleMileageLog` em check-in, entrega, manual, cliente (link público) e importação; km menor que o último gera aviso não bloqueante e, confirmado, grava `IsCorrection=true` com motivo (odômetro trocado, erro anterior, digitação); média diária = dois últimos registros não-correção com ≥ 30 dias de distância, senão `DefaultDailyKm` (40). | — |
| VEI-07 | Status do veículo | P0 | `Active`, `Sold`, `Wrecked`, `Inactive`; só `Active` entra no Radar e em lembretes; `RadarExcluded` por veículo. | — |
| VEI-08 | Imagem do modelo com override | P1 | "Trocar imagem" permite upload próprio (`PreviewImageOverridden`); imagem indisponível → silhueta por categoria + logo. A troca à mão ganha da foto automática e não é desfeita pela próxima entrada. | — |
| VEI-09 | Foto REAL do carro e galeria de entradas | P1 | A melhor foto de check-in vira a imagem do veículo (`PhotoStorageKey`), recalculada a cada foto que entra ou sai: a entrada mais recente manda, e dentro dela o melhor ÂNGULO (cantos dianteiros > frente > traseiros > laterais; painel e avaria nunca). Vale na ficha, na lista (avatar + popover das fotos daquela entrada), no Radar, na agenda e nas páginas públicas. Sem foto real: silhueta na lista, prévia do modelo nas demais telas. Ficha mostra a faixa das últimas entradas. | CRLV e laudos (anexo genérico de documento) continuam P2 |

### 2.5 CAT · Catálogo

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| CAT-01 | Serviços (mão de obra) | P0 | Código, nome, sinônimos, categoria, minutos padrão, preço fixo ou por hora × `DefaultHourlyRate`, garantia padrão (dias/km), `MaintenanceTypeId`, % comissão, `UsageCount`. Semeado com ~40 serviços na criação do tenant; "Restaurar catálogo padrão" só adiciona o que falta. | — |
| CAT-02 | Peças | P0 | SKU, nome, sinônimos, fabricante, código do fabricante, código de barras, unidade, custo, preço ou markup %, aplicação, garantia. Campos de estoque (saldo, mínimo, localização, fornecedor preferido) só aparecem com `StockEnabled`. | — |
| CAT-03 | Kits | P1 | `Kit` + `KitItem` (serviço ou peça, quantidade); entra no orçamento em um clique e explode em `QuoteItem` independentes; semeados "Revisão 10 mil" e "Troca de óleo completa". | — |
| CAT-04 | Busca unificada do catálogo | P0 | Um endpoint busca serviços, peças e kits por nome, código, sinônimos e aplicação (sem acento), ordenado por `UsageCount`; mostra preço, tempo e saldo (se Estoque). | — |
| CAT-05 | Reajuste em lote | P1 | Aplicar % sobre preços de serviços e/ou peças filtrados; prévia antes; ActivityLog com `Highlight`. | — |
| CAT-06 | Fornecedores | P0 | `Supplier` (nome, documento, telefone, e-mail, contato, prazo de entrega em dias, observações, ativo) vive no catálogo (sempre ligado, Onda 1) e é referenciado por `QuoteItem.SupplierId` (ORC-06), `Part.PreferredSupplierId` e `PurchaseOrder.SupplierId` (EST-03); aba **Fornecedores** em `/catalogo` (rotas `/api/catalogo/fornecedores`) com `catalogo.ver`/`catalogo.editar`; `/estoque/fornecedores` é só atalho para a mesma aba. | — |

### 2.6 OS · Ordem de serviço (núcleo)

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| OS-01 | Criação e numeração | P0 | Número sequencial, cliente, veículo, origem (`WalkIn`, `Appointment`, `Radar`, `Portal`, `Warranty`), mecânico, baia, prazo prometido, prioridade, `CustomerWaiting`, token público assinado. Nasce em `Contact`, `Scheduled` ou `CheckedIn` conforme `DOMINIO.md` §3. | `service_order.contact_opened`, `service_order.checked_in` |
| OS-02 | Máquina de estados | P0 | Exatamente as transições, papéis, pré-condições e efeitos de `DOMINIO.md` §3; transição inválida → 409 `transicao_invalida`; toda transição grava `ServiceOrderStatusHistory` + ActivityLog; testes xUnit cobrem todas as transições válidas e as inválidas por papel. | todos de `service_order.*` |
| OS-03 | Nova entrada em 5 passos (< 60 s) | P0 | Wizard tela cheia: 1 Placa e veículo, 2 Cliente, 3 Queixa e km, 4 Fotos, 5 Confirmar. Cria a OS em `CheckedIn` com `CheckInInspection` parcial (km, combustível, queixa, fotos com `UploadStatus`), não espera upload, envia WhatsApp de recebimento com prévia editável; `?agendamento=id` pré-preenche 1–3. Rascunho local por 2 h. Alerta se já existe OS aberta para a placa. | `service_order.checked_in` |
| OS-04 | Check-in completo | P0 | Tela `/os/:id/checkin` ("Completar check-in"): checklist de entrada por template (`ChecklistKind.CheckIn`, com pneus DE/DD/TE/TD/estepe), mapa de 18 zonas de avaria (tipo, severidade, pré-existente, foto), itens deixados no carro, termo de check-in (`CheckInTermText`) e assinatura (`AcceptanceRecord` CheckIn) com consentimento de marketing. `RequireFullCheckIn` (padrão false) exige antes de `QuoteSent`; `RequireCheckInPhotos` (padrão false) exige `MinCheckInPhotos` (4) antes de `QuoteSent`. Enquanto incompleto, `CheckInIncomplete=true` e tarefa in-app. | `service_order.checkin_photos` |
| OS-05 | Diagnóstico | P0 | Texto técnico interno, fotos/vídeo (≤ 60 s) visíveis ao cliente por padrão, DTC opcional, cronômetro de diagnóstico (`WorkLog` Diagnosis); botão "Estruturar queixa" (IA-01) opcional; rascunho de orçamento direto do diagnóstico. | `service_order.diagnosis_done` |
| OS-06 | Kanban e lista | P0 | Desktop: colunas por status (Entregue/Cancelado em aba "Fechadas"), arrastar com confirmação quando a transição exige dado; alternância para tabela. Mobile: abas de status roláveis + cards com um botão contextual. Filtros: mecânico, baia, período, origem, `CustomerWaiting`. "Carros no pátio" = `CheckedIn`…`Ready`. | — |
| OS-07 | Detalhe da OS | P0 | Cabeçalho (veículo, cliente com Ligar/WhatsApp/**Enviar mensagem**, status, stepper), uma ação primária por status + menu, abas Resumo, Orçamento, Execução, Fotos, Histórico (timeline), Mensagens, Financeiro (se ligado), Garantias — abas de outros módulos entram pelo registro `os-extensions` (`PLANO.md` §3.23); link público e "Imprimir". | `service_order.manual_message` |
| OS-08 | Timeline e notas | P1 | Timeline mistura status, mensagens (estado na outbox), aprovações, fotos, apontamentos, tentativas de contato e notas (internas ou visíveis ao cliente). | — |
| OS-09 | Tentativas de contato | P0 | `ContactAttempt` (canal, resultado, próxima tentativa, nota) em OS `Contact`/`QuoteSent`; botões "Respondeu: quer agendar / vai pensar / não quer / não atendeu". | — |
| OS-10 | Cliente aguardando | P0 | `CustomerWaiting` definido na entrada ordena pátio e Meu dia, pinta o card e usa prazo em horas para `service_order.promised_at_overdue`. | `service_order.promised_at_overdue` |
| OS-11 | Entrega com termo, retirada por terceiro e NF | P0 | `/os/:id/entrega` em 3 passos: conferência (itens executados/`Skipped` justificados, pertences, km de saída, fotos), pagamento (se Financeiro) e termo (`DeliveryTermText` + serviços + garantias + ressalvas) com `AcceptanceRecord` Delivery por assinatura na tela, **link no celular do cliente** (`/p/os/{token}` › "Assinar termo de entrega" → `POST /api/public/os/{token}/entrega/aceite`; a tela interna fica em "Aguardando assinatura do cliente" com polling e conclui a entrega quando o aceite chega), **retirado por terceiro** (nome, documento, vínculo) ou **assinatura recusada** com testemunha (usuário logado). Campos `FiscalDocumentType/Number/IssuedAt/Url` e anexo `Invoice`. Gera `ServiceWarranty`, `MaintenanceRecord`, comissões, baixa de estoque, lembretes e pesquisa. | `service_order.delivered`, `survey.sent` (D+1), `post_delivery.follow_up` (D+3) |
| OS-12 | Pronto não retirado | P0 | In-app Recepção 24 h após `Ready`; WhatsApp ao cliente em 48 h e a cada 3 dias (máx. 3). Diária de pátio como item `Fee` opcional (P2). | `service_order.ready_not_collected` |
| OS-13 | Acompanhamento público | P0 | `/p/os/{token}`: status em linguagem simples (stepper), previsão, fotos visíveis, itens aprovados, orçamento para aprovar (`/p/os/{token}/orcamento`), termo, atualizar km, "Falar com a oficina" (wa.me), "Não quero receber mensagens". Estados: expirado, respondido, cancelado, inválido (sem revelar dados). | — |
| OS-14 | Impressão | P0 | `/os/:id/imprimir` e `/p/os/{token}/imprimir` com `@media print` (logo, OS, check-in, orçamento, termo, garantias, recibo); botão "Imprimir / Salvar PDF" do navegador; WhatsApp envia link, não arquivo. PDF server-side (QuestPDF) é P2. | — |
| OS-15 | Reabertura e desfazer cancelamento | P0 | `Delivered→InProgress` (G,O, ≤ 7 dias, justificativa) e `Cancelled→anterior` (G,O, ≤ 24 h); ActivityLog `Highlight`. | `service_order.reopened` |
| OS-16 | OS parada | P1 | Sem mudança de status há > `StaleOsHours` (48) → alerta agregado diário 09:00 a Gerente/Dono/mecânico. | `service_order.stale` |

### 2.7 ORC · Orçamento

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| ORC-01 | Quote versionada com rounds | P0 | `Quote` 1:N por OS com `Version`, `Status`, `ValidUntil`, evidência de decisão; itens `Labor`, `Part`, `Fee`, `Discount`, `ThirdParty`; `Urgency` {Safety, Recommended, Optional}; totais = itens `Approved` da versão vigente. **Serviço adicional** na execução adiciona itens `Pending` com `Round+1` na Quote vigente (não regride status; `HasPendingQuote=true`); **nova versão** só ao reenviar após `Rejected`/`Expired` ou por decisão explícita antes da aprovação (anterior vira `Superseded`, itens aprovados copiados). | `quote.additional_pending`, `quote.additional_authorization` |
| ORC-02 | Editor rápido (< 3 min para 5 itens) | P0 | Busca unificada do catálogo autofocada, Enter adiciona e mantém foco, kits, item avulso com "Salvar no catálogo", quantidade/preço/desconto inline, explicação curta visível ao cliente por item, fotos vinculadas, totais sticky, salvamento automático (600 ms), `Round` visível. Desconto acima de `MaxDiscountPercentWithoutApproval` (10 %) exige G/O → 400 `desconto_requer_aprovacao`. Desconto contratual do cliente sugerido como item `Discount`. | — |
| ORC-03 | Envio e aprovação | P0 | "Enviar para aprovação" (destinatário, validade 3/7/15, prévia editável, link) → `QuoteSent`; "Aprovar no balcão" abre a página pública embutida com assinatura. Cliente aprova/recusa/adia item a item; recusar item `Safety` exige confirmação explícita registrada; ≥ 1 aprovado → `Approved` (parcial marcada). Evidência: `AcceptanceRecord` QuoteApproval (nome, IP, user-agent, hash dos itens, canal). Recepção pode registrar aprovação manual com canal e print. | `quote.sent`, `quote.approved`, `quote.partially_approved`, `quote.rejected` |
| ORC-04 | Lembrete e expiração | P0 | WhatsApp de lembrete após `QuoteReminderHours` (24; configurável 24/48/72/off), 1× por orçamento; destaque "Aguardando há Xh" sempre, borda de atenção após 24 h; tarefa in-app ao Comercial em 72 h. Worker marca `Expired` em `ValidUntil` → in-app com ações "Renovar validade", "Nova versão", "Liberar sem serviço". | `quote.reminder`, `quote.expired` |
| ORC-05 | Estimativa sem o carro | P0 | Em `Contact`/`Scheduled` a Quote pode ser `IsEstimate=true`, compartilhável pelo link como "estimativa sujeita a avaliação", com itens pré-aprováveis; não muda o status. Ao dar entrada com estimativa pré-aprovada, "Confirmar orçamento" converte em Quote formal `Approved` e a OS vai `CheckedIn→Approved` (ator sistema). | — |
| ORC-06 | Serviço terceirizado | P0 | `QuoteItem.Type=ThirdParty` com `SupplierId?`, `CostPrice`, `ExpectedReturnAt`; entra no total como serviço, fora da comissão; `BlockReason=ThirdParty` enquanto aguarda; OS vai a `WaitingParts` só quando nada mais pode andar (rótulo mantido, motivo "terceiro" no card). | — |
| ORC-07 | Sinal/adiantamento | P1 | Com Financeiro ligado, `Payment.Kind=Advance` a partir de `Approved`; `DepositPercentForParts` (0 = não exige) mostra "sinal de R$ X" com PIX copia-e-cola no link de aprovação; entrega abate o sinal. | `payment.received` |
| ORC-08 | Sugestão de itens por IA | P1 | Botão "Sugerir itens" (IA-02) cria itens em `Draft` com `Source=Ai` e preço do catálogo quando casar; usuário marca os que ficam. | — |
| ORC-13 | PDF do orçamento | P1 | Documento A4 (QuestPDF, licença Community) com cabeçalho da oficina, cliente, veículo, itens numerados com urgência e decisão, total, validade e como aprovar. Gerado no ENVIO e anexado à mensagem do WhatsApp (canal `WhatsAppMedia`, URL assinada de 7 dias porque a uazapi busca o arquivo na hora de enviar); `GET /api/os/{id}/orcamento/pdf` baixa na tela. Falha ao gerar NÃO bloqueia o envio: a mensagem sai em texto com o link. Divisão de papéis: a mensagem é o que se lê no semáforo, o link é onde se DECIDE, o PDF é o que se arquiva e encaminha. | `quote.sent` (com mídia) |
| ORC-12 | Aprovar respondendo APROVO | P1 | O cliente responde `APROVO`, `APROVADO` ou `AUTORIZO` no WhatsApp e o orçamento é aprovado por INTEIRO, com `AcceptanceMethod.WhatsAppReply`, `DecisionChannel.WhatsApp` e o texto da resposta no aceite. **Trava**: o envio carimba `Quote.SentContentHash`; a palavra só vale enquanto o conteúdo for o mesmo que o cliente leu — item acrescentado depois do envio não é aprovado, e a recepção é avisada (`quote.reply_needs_check`). `SIM` NÃO aprova (responde a qualquer pergunta da conversa). Parcial continua só pelo link, porque uma palavra não sabe dizer "o 1 e o 3 sim, o 2 não". | `quote.approved`, `quote.reply_needs_check` |
| ORC-11 | Itens dentro da mensagem | P1 | `{{orcamento.itens}}` lista os itens a DECIDIR (`Pending`), numerados, com quantidade quando ≠ 1 e valor de cada um; linha de desconto no fim para a soma fechar com o total. Máximo 8 linhas e "+ mais N itens no link" — o corte é por linha inteira, nunca no meio de um item. Vazia quando não há o que decidir, para o bloco `{{#orcamento.itens}}` sumir. Antes a mensagem dizia só o total, e quem só queria dizer "pode fazer" precisava abrir uma página para saber o que ia pagar. | `quote.sent` |

### 2.8 EXE · Execução (pátio)

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| EXE-01 | Pátio | P0 | `/patio`: Mecânico/Auxiliar veem as próprias OS (Hoje / Todas / Aguardando peças) com um botão primário contextual (Iniciar, Pausar/Retomar, Marcar pronto, Ver); Gerente/Dono veem o pátio geral com filtro por mecânico e carga. Ordenação: em execução, `CustomerWaiting`, prazo. | — |
| EXE-02 | Apontamento de tempo | P0 | `WorkLog` por item ou por OS, `Type` {Diagnosis, Work, Rework}, `Source` {Timer, Manual}, um aberto por usuário (iniciar outro fecha o anterior), `PauseReason` em chips ao pausar; relógio é o servidor; lançamento manual com motivo (G,O,M). Iniciar o primeiro Work move `Approved→InProgress`. | `service_order.in_progress` |
| EXE-03 | Status de execução por item | P0 | `ExecutionStatus` {NotStarted, InProgress, Blocked, Done, Skipped}; `Skipped` exige `SkipReason`, sai do total e, se tiver `MaintenanceType`, vira sinal do Radar; executor por item (mecânico ou auxiliar). | — |
| EXE-04 | Pedido de peça | P0 | `PartRequest` sempre existe (com ou sem Estoque): peça do catálogo ou texto livre, quantidade, urgência; `Blocking` move a OS para `WaitingParts` e pausa o cronômetro; notifica Estoquista (ou Recepção sem estoquista); estados Requested → Picked → Delivered; com Estoque ligado gera reserva e, se faltar, item de compra. | `service_order.parts_requested`, `service_order.waiting_parts`, `service_order.parts_received` |
| EXE-05 | Checklists de inspeção | P0 | Templates `ChecklistKind.Inspection` (Revisão geral, Freios, Suspensão, Entrada rápida) com itens ligados a `MaintenanceType`/serviço sugerido; estados OK / Atenção / Trocar / Ausente com foto e observação; salvamento por item; "Trocar/Atenção → Adicionar ao orçamento" abre a busca filtrada; resultados alimentam sinais do Radar. | — |
| EXE-06 | Marcar pronto | P0 | Valida itens `Done`/`Skipped`, checklist obrigatório (`RequireChecklistOnReady`) e foto "depois" (`RequireAfterPhotoOnReady`); para cronômetros; notifica recepção e cliente. | `service_order.ready` |
| EXE-07 | Previsão alterada | P1 | Alterar `PromisedAt` em OS aberta pede motivo e avisa cliente (coalescido 30 min). | `service_order.eta_changed` |
| EXE-08 | Modo offline leve | P2 | Ações do mecânico em fila local quando a rede cai; banner discreto. | — |

### 2.9 AGE · Agenda

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| AGE-01 | Agenda por baia e mecânico | P0 | Dia/semana; recurso = baia e/ou mecânico; duração do catálogo; arrastar reagenda; conflito avisa e não bloqueia (G,O podem sobre-reservar). | — |
| AGE-02 | Agendamento ↔ OS | P0 | Com cliente e veículo identificados, cria OS em `Scheduled` na mesma transação; só nome/telefone (`ContactName`/`ContactPhone`) fica sem OS até "Dar entrada" (wizard cria tudo em `CheckedIn`). `Status` {Scheduled, Confirmed, Arrived, NoShow, Cancelled} (sem "Completed": vem da OS). "Chegou" → `CheckedIn`; "Não compareceu" cancela a OS com motivo `no_show` e cria lembrete de reagendar. | `appointment.created`, `appointment.no_show`, `appointment.rescheduled_or_cancelled` |
| AGE-03 | Horário e bloqueios | P0 | `WorkingHours` por dia (abertura, fechamento, almoço); `ScheduleBlock` por baia/mecânico/oficina com RRULE simples. | — |
| AGE-04 | Confirmação e lembrete | P0 | Mensagem ao agendar; lembrete 24 h antes; "Confirmar" manual ou por resposta (webhook de entrada marca `Confirmed` na fase 2; v1 só sinaliza "cliente respondeu"). | `appointment.reminder_24h`, `appointment.confirmed` |
| AGE-05 | Agenda do dia à equipe | P1 | 07:30 local: in-app (e grupo) com agendamentos e pátio. | `team.daily_agenda` |
| AGE-06 | Link público de agendamento | P1 | Um link que a oficina divulga (Instagram, status do WhatsApp, Google): `/p/agendar/{token}` sem login. **Multiconfigurável** (`PublicBookingSettings`, uma linha por oficina, tela em Configurações › Link de agendamento): ligar/desligar, quais serviços do catálogo aparecem, quais **tipos de veículo** são aceitos (a oficina diz se pega moto), antecedência mínima, janela de dias, duração e **capacidade por faixa**, confirmar automático ou aguardar a recepção, exigir placa, recado no topo, tetos antirrobô (pedidos em aberto por telefone, pedidos por IP/dia) e **para onde vai o aviso**: grupo da oficina, um número avulso e/ou papéis da equipe — combináveis. Ligar exige serviço + tipo de veículo + um destino de aviso. "Gerar outro link" incrementa a versão do token e mata o anterior (FUN-11). O pedido nasce `Appointment` com `Source = Portal` e **não cria `Customer`** (vincula `CustomerId` só quando o telefone bate com cliente ativo). Disponibilidade sempre **recalculada no servidor**; capacidade da faixa + `PublicBookingSlotKey` sob índice único impedem agendamento dobrado. | `appointment.public_requested`, `appointment.created` |

### 2.10 MAN · Manutenção preventiva

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| MAN-01 | Tipos de manutenção semeados | P0 | Tabela de `DOMINIO.md` §6 (código, nome, km, meses, criticidade, combustíveis, exige correia dentada) semeada por tenant e editável. | — |
| MAN-02 | Plano por veículo | P0 | `MaintenancePlan` único por (veículo, tipo) com intervalo herdado ou sobrescrito, última execução (OS ou declarada), próximo vencimento em km e data, `Status` {Ok, DueSoon, Overdue, NoRecord} recalculado pelo worker diário e ao gravar km/OS/registro. Alimentado automaticamente quando `QuoteItem` com `MaintenanceTypeId` fica `Done` e a OS é entregue. | — |
| MAN-03 | Histórico unificado | P0 | `MaintenanceRecord` de OS, declarado ("fiz em outra oficina", com data/km aproximados), importado e Radar; linha do tempo por km na ficha do veículo. | — |
| MAN-04 | Plano por modelo (IA) | P2 | `MaintenanceSchedule` (tabela **global** sem tenant — `BaseEntity`; marca, família, faixa de ano, `Source` {Table, Ai}) gerado por IA-05 só para sugerir intervalos ao plano do veículo, com selo "estimado por IA"; ao aceitar, o gerente copia os intervalos para `MaintenancePlan.IntervalKm/IntervalMonths` dos veículos do tenant (único lugar de override da oficina). | — |

### 2.11 GAR · Garantia

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| GAR-01 | Garantia por item | P0 | Ao entregar, cada item `Done` (`Labor`, `Part`, `ThirdParty`) gera `ServiceWarranty` (dias e/ou km herdados do catálogo, editáveis); consulta por placa mostra vigentes; `/garantias` lista vigentes/expirando/acionadas. | `warranty.expiring` |
| GAR-02 | Retorno em garantia | P0 | Cria OS `Origin=Warranty` vinculada à original, itens cobertos a custo zero, garantia original `Claimed`, nova garantia do reparo ao entregar; conta como retrabalho do mecânico original. | `warranty.claimed` |

### 2.12 LEM · Lembretes

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| LEM-01 | Lembretes automáticos | P0 | Gerados por: manutenção vencendo (`MaintenanceReminderDaysBefore`=15 ou 1.000 km), retorno pós-entrega D+3, orçamento sem resposta, garantia expirando (15 dias), aniversário (desligado por padrão), agendamento 24 h, pronto não retirado, km não atualizado há 6 meses, OS em Contato sem resposta. Respeitam consentimento, janela e teto semanal de marketing (3). | `maintenance.due`, `post_delivery.follow_up`, `customer.birthday` |
| LEM-02 | Lembretes manuais e painel | P1 | Lembrete livre com data e responsável; painel com fila do dia, enviar/adiar/concluir. | — |

### 2.13 RAD · Radar (opcional, ligado por padrão)

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| RAD-01 | Fila determinística | P0 | Worker às `RadarBatchHour` (03:00, fuso do tenant) avalia regras de `DOMINIO.md` §5 (sinais com faixa Crítica/Alta/Média/Baixa, exclusões, pontuação, penalidades); seleciona `RadarDailyLimit` (30; 10–100) com Crítica primeiro e amostragem ponderada `score^1.5` no restante; refil automático quando a fila `Queued` < 10 (regras síncronas, texto de template como placeholder e IA em background); "Gerar mais agora" (O,G) até 3×/dia. Uma sugestão ativa por veículo; validade 7 dias. | `radar.queue_ready` |
| RAD-02 | Texto por IA só redige | P0 | Uma chamada KyLLM por sugestão (`IA.md` §2) devolve `headline`, `body`, `messagePreview`, `suggestedServiceIds` (só do catálogo enviado); prioridade e evidências vêm das regras (`SignalsJson` com origem); validação (JSON, sem URL, sem "R$", ≤ 1 emoji) → fallback por template com `AiFallback=true` e chip "Sugestão automática". A fila nunca fica vazia por falta de IA. | — |
| RAD-03 | Deck mobile e desktop | P0 | `h-dvh snap-y snap-mandatory`, um card por tela, swipe vertical (sem swipe horizontal), teclado no desktop (↑/↓, Enter/M, S, A, E, Esc, ?), pré-carrega 3 cards e imagens, `prefers-reduced-motion`, modo lista acessível; chips de evidência abrem a origem (OS, data, quem registrou). Estados: carregando, first-run, fila esgotada, erro, IA indisponível, WhatsApp desconectado. | — |
| RAD-04 | Match | P0 | Prévia editável (≤ 1000 chars) com destinatário, horário previsto de saída, itens sugeridos marcáveis, fila de destino (`RadarDefaultQueueRole`: Recepção/Comercial) e responsável opcional; backend revalida tudo (sugestão `Queued`/`Snoozed`, sem OS aberta, consentimento, estado) e em transação cria OS `Contact` (`Origin=Radar`, nunca atribuída ao mecânico), Quote `Draft` com itens `Source=Radar`, `OutboxMessage` (`radar.matched`), notificação à fila, sugestão `Matched`, ActivityLog com o texto final. Cliente sem WhatsApp/consentimento → "Registrar contato" (ligar, copiar, abrir OS sem enviar). Instância desconectada → banner; mensagem fica na fila. | `radar.matched`, `service_order.contact_opened` |
| RAD-05 | Pular, Adiar, Não se aplica | P0 | Pular é por usuário (`SkippedByUserIds`), sugestão segue para os outros até expirar; veículo só volta após 14 dias se expirar sem match. Adiar 7/30/90 (padrão 30), vale para o tenant. "Não se aplica" com motivo obrigatório: já fez fora → `MaintenanceRecord` declarado e recálculo; vendeu → `Vehicle.Status=Sold`; dado errado → abre ficha; cliente pediu para não receber → opt-out de marketing reversível. Desfazer no toast por 5 s. Três "não se aplica" seguidos no mesmo código de sinal no tenant disparam `radar.rule_review` (in-app ao Gerente/Dono com link para Configurações › Manutenção; dedupe 30 dias por sinal) e aparecem em `GET /api/radar/regras/alertas`. | `radar.rule_review` |
| RAD-06 | Acompanhamento da OS em Contato | P0 | Tentativas de contato (OS-09); 72 h sem resposta → in-app ao Comercial/Recepção; `RadarContactAutoCancelDays` (30) cancela com motivo "sem retorno"; cliente respondeu (webhook) marca a OS e a sugestão. | `radar.no_reply`, `inbound.customer_replied` |
| RAD-07 | Funil do Radar | P1 | Métricas por sugestão: exibida, pulada, adiada, match, respondida, agendada, entregue; relatório por usuário e receita originada. | — |

### 2.14 MSG · Mensagens e notificações

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| MSG-01 | Despachante único | P0 | Toda mutação publica evento de domínio na mesma transação; `INotificationDispatcher` carrega `NotificationRule` do tenant, resolve destinatários (papéis → usuários ativos; cliente → telefone; grupo → JID), verifica consentimento, renderiza `MessageTemplate` por canal, calcula janela, dedupe e limites, grava `Notification` e `OutboxMessage`. Nenhum endpoint chama uazapi diretamente. | — |
| MSG-02 | Regras por evento editáveis | P0 | `NotificationRule` por tenant e evento (ligado, canais, papéis, papéis de fallback — usados quando nenhum usuário ativo dos papéis existir, ex.: Estoquista → Recepção —, grupo, janela, dedupe em minutos ou `null` = 1× por entidade, severidade) semeada com o catálogo de `NOTIFICACOES.md`; tela Mensagens › Regras. | — |
| MSG-03 | Templates com variáveis e prévia | P0 | Um template por evento × canal, variáveis `{{a.b}}` documentadas e bloco condicional `{{#a.b}}…{{/a.b}}` (sem aninhamento), prévia com dados fictícios, "Restaurar padrão", aviso de variável desconhecida, limite 1000 chars. | — |
| MSG-04 | Janela de silêncio | P0 | Cliente 08:00–20:00 (fuso do tenant; exceção reativa até 22:00 para resposta a ação do próprio cliente nos últimos 10 min); equipe 07:00–21:00; grupo livre em dia útil; in-app sempre. Fora da janela: `ScheduledFor` = próxima abertura. | — |
| MSG-05 | Dedupe, coalescência e limites | P0 | `DedupeKey` = tenant|evento|entidade|destinatário|canal com janela por evento; coalescência por OS em 30 min (exceto `quote.sent`, `service_order.ready` e `payment.received`); marketing ≤ 3/semana por cliente; agregação de eventos de grupo em 2 min; in-app não lida da mesma chave é atualizada. Excedente → `Suppressed` com motivo. | — |
| MSG-06 | OutboxWorker | P0 | Tick 15 s; lock `UPDATE … WHERE status='Pending' RETURNING`; confere `/instance/status` (cache 60 s) antes de enviar; delay aleatório 2–4 s entre envios, ≤ 20/min por instância; retry 1/5/30 min; depois `Failed` + `integration.send_failed`; opt-out honrado no momento do envio; grava `Attempts`, `LastError`, `ProviderMessageId`, `SentAt`. `Workers:Enabled` para múltiplas instâncias. | `integration.send_failed`, `integration.session_down` |
| MSG-07 | Sino in-app | P0 | Contador de não lidas (polling 30 s), lista agrupada por dia, severidade, deep link obrigatório, marcar lida/todas; badge no header e no item "Mais". | — |
| MSG-08 | Fila de mensagens (tela) | P0 | Filtros por status/canal/cliente/período; reenviar (Failed/Suppressed), cancelar (Pending), ver erro e motivo de supressão; contadores. | — |
| MSG-09 | Grupo da oficina | P1 | JID escolhido em Integrações recebe eventos operacionais com dados minimizados (primeiro nome, modelo, placa parcial `ABC-1*23`). | — |
| MSG-10 | Mídia | P1 | Fotos do check-in (≤ 4) e link de impressão por `/send/media` com URL assinada do backend (7 dias); ≤ 5 MB por mídia. | `service_order.checkin_photos` |
| MSG-11 | Webhook de entrada | P0 | `POST /api/webhooks/uazapi/{tenantKey}` grava `InboundMessage` (número, texto, data, bruto) e marca "cliente respondeu" na OS em `Contact`/`QuoteSent` e na sugestão; interpretação de SAIR/CONFIRMAR na fase 2 (v1: SAIR marca opt-out apenas se a mensagem for exatamente a palavra). | `inbound.customer_replied`, `customer.opted_out` |
| MSG-12 | "Redigir com IA" | P1 | Em qualquer tela de envio: objetivo (avisar atraso, explicar orçamento, pedir autorização, cobrar, agradecer) → prévia editável (IA-03); nada sai sem clique. | — |

### 2.15 INT · Integrações

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| INT-01 | Tela única | P0 | Cards: WhatsApp (uazapi), IA (KyLLM), Consulta de placa, FIPE, Imagens e logos, PIX, Armazenamento, E-mail (P2), Nota fiscal (em breve), Webhooks de saída (P2), Web Push (P2). Cada card: selo (Não configurada / OK / Erro / Em teste), última verificação, Configurar (slideout) e Testar. `GET` devolve só `temSegredo` + `final4`; `PUT`: `null` não mexe, `""` limpa, segredo em branco não apaga, `limparSegredo:true` apaga. Só Owner/Manager. ActivityLog sem valor do segredo. | `integration.session_down`, `integration.ai_unavailable` |
| INT-02 | uazapi | P0 | Servidor https, token da instância (write-only), estado da sessão e número pareado lidos de `/instance/status`, grupo padrão via "Listar grupos", janelas, delay, "Testar envio"; aviso fixo "use um chip dedicado; token de servidor não é aceito"; 401 traduzido. | — |
| INT-03 | KyLLM | P0 | URL base, chave (prefixo `kyllm_test_` mostra selo teste), modelo padrão/avançado, toggles por caso de uso, Testar (latência, tokens), painel de uso de `AiCallLog`, 402 destacado. | — |
| INT-04 | Consulta de placa | P0 | Provedor none/apiplacas/apibrasil, credenciais, quota mensal (aviso), Testar com placa mostrando `VehicleLookupResult`; cache 30 dias por tenant e placa (`RawJson` íntegro). | — |
| INT-05 | FIPE, imagens e logos | P0 | FIPE sem chave (status do cache, mês de referência, token Parallelum opcional); imagens Wikipedia on/off e cache; logos SimpleIcons → Wikimedia mapeado → SVG iniciais (Clearbit removido). | — |
| INT-06 | PIX estático | P1 | Chave, nome do recebedor, cidade; BR Code copia-e-cola gerado no backend (sem PSP). | — |
| INT-07 | Armazenamento | P0 | Local (`/data/uploads`, servido com token) ou S3-compatível; `MaxUploadMb` 10; imagens comprimidas no cliente (≤ 1600 px). | — |
| INT-08 | Saúde | P1 | Worker a cada 10 min atualiza status de uazapi e KyLLM; banner no Início para O/G; alertas com dedupe 6 h. | `integration.session_down`, `integration.ai_unavailable` |
| INT-09 | E-mail SMTP | P2 | Convite, recuperação, alertas críticos; sem SMTP, links na tela. | — |
| INT-10 | Webhooks de saída e Web Push | P2 | HMAC-SHA256, retry 3×, bloqueio SSRF; VAPID por usuário. | — |

### 2.16 EST · Estoque (opcional)

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| EST-01 | Movimentações | P1 | `StockMovement` imutável (In, Out, Adjustment, Reservation, ReservationRelease, Return) com `BalanceAfter`/`ReservedAfter`; o `StockService` mantém `Part.StockQuantity`, `Part.ReservedQuantity` e `Part.AverageCost` (custo médio ponderado recalculado a cada `In`); reserva ao aprovar item `Stock`, saída ao concluir, estorno ao cancelar. | — |
| EST-02 | Mínimo e alerta | P1 | Abaixo do mínimo → notificação Estoquista/Gerente (dedupe 24 h por peça) e lista de reposição. | `stock.below_minimum` |
| EST-03 | Compras | P1 | `PurchaseOrder` (Draft, Sent, PartiallyReceived, Received, Cancelled) com itens e `SupplierId` (fornecedor do catálogo, CAT-06), vínculo opcional à OS; recebimento gera entrada (atualiza `Part.AverageCost`) e destrava `WaitingParts`. | `service_order.parts_received` |
| EST-04 | Pedidos de peça do pátio | P1 | Tela do estoquista lista `PartRequest` com Separar/Entregar. | — |
| EST-05 | Inventário | P2 | Contagem com diferença e ajuste em lote. | — |

### 2.17 FIN · Financeiro (opcional)

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| FIN-01 | Recebimentos | P1 | `Payment` (Pix, Cash, Debit, Credit 1–12× com taxa %, Transfer, Boleto, Check, Other), `Kind` {Advance, Settlement, Refund}, vários por OS, troco, recibo no link público; `ServiceOrder.PaidTotal` e `PaymentStatus` {Pending, Partial, Paid, Later} derivados. | `payment.received` |
| FIN-02 | Entrega exige pagamento | P1 | Com Financeiro ligado: `Ready→Delivered` exige pagamentos somando o total ou "Pagar depois" autorizado por G/O/F gerando `Receivable`. | `payment.pending` |
| FIN-03 | Contas a receber | P1 | Parcelas com vencimento e status; cobrança amigável em 3 e 10 dias (máx. 2); painel de inadimplência. | `receivable.overdue` |
| FIN-04 | Comissão | P1 | % sobre mão de obra (padrão do usuário, sobrescrito pelo catálogo; `ThirdParty` excluído) calculada ao entregar; fechamento mensal Pendente/Aprovado/Pago. | — |
| FIN-05a | **Contas a pagar** | P1 ✅ | **Entregue em 22/12/2026, a pedido do dono.** O outro lado do caixa: lançar conta avulsa ou FIXA (semanal, quinzenal, mensal, bimestral, trimestral, semestral, anual), baixa total ou parcial com data do extrato, juros e desconto no desembolso sem mexer no principal, comprovante, cancelar e estornar. 20 categorias de despesa semeadas por oficina (`Code` estável, nome editável). **Nascem sozinhas**: pedido de compra recebido por inteiro, fechamento de comissão aprovado e o salário da ficha da pessoa — todas idempotentes por `SourceKey`. A data da série sai sempre da ÂNCORA: o aluguel do dia 31 cai no 28 em fevereiro e VOLTA ao 31 em março. Fim de semana desloca a ocorrência, nunca a série; feriado fica de fora de propósito (não há calendário, e oficina de bairro tem feriado municipal). Relatório ganha `Pago`, `APagar`, despesa por categoria e **`ResultadoDeCaixa` = entrou − saiu**. | `payable.due_today`, `payable.overdue`, `payable.created_automatically` |
| FIN-05b | Caixa e DRE | P2 | Abertura/fechamento de caixa e DRE simples. **Cuidado ao fazer**: "conta paga" não pode virar TAMBÉM "saída de caixa", senão a mesma despesa conta duas vezes — o desembolso já está em `payable_payments.cash_out`, somado pela data do extrato. | — |
| FIN-09 | Pagamento online com intermediário e pagamento externo | P1 | **Pedido do dono em 07/12/2026** ("aceitar pix do asaas e do stripe… e também pagamento externo com comprovante opcional"; depois: "não vão ser só pro pix, vão ser para todos pagamentos possíveis"). Em Integrações › Pagamentos online a oficina escolhe `estatico` (BR Code de PIX nosso, baixa manual), **Asaas** ou **Stripe**, e quais MEIOS oferecer (**PIX, cartão de crédito parcelado, boleto**) com teto de parcelas. Com um dos dois configurado, o passo Pagamento oferece "Cobrar": emite a cobrança, mostra o artefato do meio (QR do PIX, linha digitável do boleto, link do provedor no cartão) e dá **baixa automática** por webhook (`PaymentCharge`). Uma cobrança viva por OS; baixa idempotente; o valor registrado é o CREDITADO e o meio é o USADO (num link aberto o cliente escolhe); a tarifa do provedor vira `FeePercent` do `Payment`. **Cartão nunca passa pelo sistema** (digitado na página do provedor — PCI-DSS). Sem intermediário (ou com ele fora do ar) o caminho é **pagamento externo**: registro manual de qualquer forma, com **comprovante opcional** (`Payment.ReceiptFileKey`). Nada bloqueia o balcão. | `payment.received` |

### 2.18 SAT · Pesquisa de satisfação (opcional, ligada)

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| SAT-01a | NPS pós-entrega — mensagem e página pública | P0 | `SurveyDelayHours` (24) após `Delivered`, job `SurveySendJob` (módulo `pesquisa`, `IScheduledJob`) envia mensagem própria com `/p/pesquisa/{token}` (transacional, 1 por OS); página pública grava `SatisfactionSurvey` (nota 0–10 + comentário); ≤ 6 dispara `survey.low_score` (in-app + tarefa de retorno); ≥ 9 oferece link do Google (`GoogleReviewUrl`). Onda 1. | `survey.sent`, `survey.answered`, `survey.low_score` |
| SAT-01b | NPS pós-entrega — tela e relatório | P1 | Tela `/pesquisas` (KPIs, lista, "Registrar retorno") e relatório por período e mecânico. Onda 2. | — |
| SAT-02 | Classificação do comentário | P2 | IA-04 classifica sentimento/temas; fallback pela nota. | — |

### 2.19 REL · Relatórios e Início

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| REL-01 | Início por papel | P0 | Recepção/Dono/Gerente: KPIs (pátio por status, aguardando cliente, prontos, faturamento do dia se Financeiro), CTA "Nova entrada", lista "Precisa de atenção", agenda de hoje, card do Radar com contador, banner de integração em erro, checklist de boas-vindas (first-run). Mecânico: Meu dia (cards do pátio de hoje) + Radar. Comercial: funil do Radar + OS em Contato. | — |
| REL-02 | Relatórios gerenciais | P1 | Faturamento (mão de obra × peças × terceiros), OS por status/origem, tempo médio por etapa (de `ServiceOrderStatusHistory`), taxa de aprovação por orçamento e item, produtividade por mecânico (horas apontadas × vendidas, OS, retrabalho), ticket médio, recorrência 12 meses, top serviços/peças, inadimplência, estoque parado, NPS, funil do Radar; CSV. | — |
| REL-03 | Resumo diário e semanal | P2 | Diário às `DailySummaryHour` (19) e semanal segunda 08:00 ao Dono/Gerente (WhatsApp + in-app) com idempotência por `ScheduledReportRun`. | `summary.daily_owner`, `summary.weekly` |

### 2.20 AUD · Auditoria

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| AUD-01 | Tela de auditoria | P1 | Filtros por entidade, ação, ator, período; detalhe com diff sem segredos; CSV; retenção 2 anos. Owner/Manager. | — |

### 2.21 CFG · Configurações

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| CFG-01 | Abas | P0 | Oficina (nome, CNPJ, endereço, logo, telefone, fuso), Módulos, Atendimento (chips de queixa, validade e lembrete de orçamento, fotos/check-in/checklist obrigatórios, prazo pronto não retirado, km/dia, valor-hora, desconto máximo, sinal), Termos (check-in, entrega), Checklists (templates), Agenda (baias, horários), Manutenção (intervalos), Radar (limite, hora, cooldowns, fila padrão, cancelamento), Mensagens (janelas, teto semanal). | — |
| CFG-02 | Filiais | P2 | `Branch` com baias, agenda e OS por filial; relatórios consolidam. | — |

### 2.22 BUS · Busca global

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| BUS-01 | Um campo, três grupos | P0 | `GET /api/busca?q=` devolve OS, veículos e clientes em uma chamada (< 300 ms); detecta placa (veículos primeiro + "Nova entrada com a placa X" se não existir), telefone (clientes primeiro), número (OS); Ctrl K / lupa; últimas 5 buscas em localStorage. | — |

### 2.23 UX · Transversal (interface)

| ID | Título | Prio | Critérios de aceite |
|---|---|---|---|
| UX-01 | Navegação | P0 | Desktop ≥ 1024: sidebar 280 px com busca, CTA "Nova entrada", grupos Operação/Cadastros/Gestão/Comunicação/Administração, itens de módulo desligado somem, AccountCard. Mobile: header 56 px (menu, logo, lupa, +) + gaveta + barra inferior 64 px com Início, OS, Radar (central 56 px elevado), Agenda, Mais; para Mecânico/Auxiliar o item OS aponta para `/patio` com rótulo "Pátio"; para Financeiro o central vira Financeiro e Agenda vira Relatórios; para Estoquista o central vira Estoque e Agenda vira Catálogo (`agenda.ver` é "—" para F/E); com `RadarEnabled=false` o central vira "Nova entrada". Barra some em `/radar`, `/os/nova`, `/p/*` e com modal/sheet aberto. |
| UX-02 | Estados | P0 | Toda lista/página: vazio com CTA (first-run), carregando (skeleton no formato real), erro com "Tentar de novo", filtros sem resultado; atualizações otimistas com rollback; toasts verbo + objeto com ação (Abrir, Desfazer 5 s, Tentar de novo). |
| UX-03 | Acessibilidade | P0 | Alvos ≥ 44 px, foco visível, contraste AA claro/escuro, `aria-label` em ícones, nada por hover, `prefers-reduced-motion`, foco preso em modais, atalhos documentados em "?". |
| UX-04 | Máscaras e testes | P0 | Placa, telefone, dinheiro, km, CPF/CNPJ com testes vitest. |
| UX-05 | PWA | P1 | `manifest.json`, service worker de shell, banner "Adicionar à tela inicial" para mecânicos. |

### 2.24 TST · Testes obrigatórios

| ID | Escopo | Prio |
|---|---|---|
| TST-01 | xUnit: máquina de estados da OS (todas as transições válidas; inválidas por papel; pré-condições: itens, fotos, pagamento). | P0 |
| TST-02 | xUnit: regras, exclusões, pontuação e seleção do Radar (segurança primeiro; cooldowns; penalidades). | P0 |
| TST-03 | xUnit: renderização de templates (variáveis conhecidas/desconhecidas, bloco condicional `{{#a.b}}…{{/a.b}}`, escape), janela de silêncio, dedupe (inclusive `DedupeWindowMinutes=null`), coalescência (3 exceções), `FallbackRoles`, limites da outbox. | P0 |
| TST-04 | xUnit: validadores (placa Mercosul/antiga, CPF, CNPJ, RENAVAM, VIN, telefone com DDDs), token público (assinatura, versão, escopo), filtro de tenant em rotas públicas. | P0 |
| TST-05 | xUnit: cálculo do plano preventivo (km projetado, DueSoon/Overdue, correção de km ignorada). | P0 |
| TST-06 | vitest: máscaras (placa, telefone, dinheiro, km, CPF/CNPJ), `labels.ts` cobre todos os status/enums, `permissions.ts` espelha a matriz. | P0 |


### 2.25 NIV · Níveis e Cliente+ (opcional, desligado) — `NIVEIS.md`

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| NIV-01 | Escada do cliente | P2 | `CustomerTier` com ordem, nome, cor, regra e benefícios; degrau de ordem 1 é a base ("todo mundo"), sem regra e não removível. Métricas de janela móvel de 12 meses recalculadas todo dia, todas vindas de dado que já existe (NIVEIS §1.2). Queda com carência de 60 dias. Override manual com motivo obrigatório e validade, auditado. | `customer.tier_up`, `customer.tier_down` (só interno) |
| NIV-02 | **Cliente+ é marca VIP, separada do nível** | P2 | `CustomerVipSettings` (uma linha por oficina) com nome, cor, condição configurável e benefícios próprios. **Convive com qualquer degrau**: dá para ser base e Cliente+, ou Ouro sem ser Cliente+. Nasce com o automático DESLIGADO — por padrão é marca na mão. Marca posta na mão nenhum worker tira; desmarcar na mão também fica gravado como decisão humana. | `customer.vip_granted`, `customer.vip_removed` (só interno) |
| NIV-03 | Benefício de duas fontes | P2 | Degrau e Cliente+ concedem benefícios ao mesmo tempo; o efetivo é **o melhor dos dois, benefício por benefício, nunca a soma**. Desconto: o maior percentual (e o manual da OS, maior ainda, continua vencendo). Cortesias: união. A ficha do cliente mostra de qual fonte veio cada benefício. | — |
| NIV-04 | Simular antes de salvar | P2 | `POST /api/niveis/cliente/simular` com a régua da tela, **sem gravar**, devolve quantos clientes cairiam em cada degrau e quantos ganham/perdem a marca. A oficina não descobre o efeito depois de aplicar. | — |
| NIV-05 | Níveis da equipe | P2 | `TeamLevel` com requisitos e efeitos (comissão, sugestão de atribuição, limite de desconto, marcar "Pronto" sem conferência). Janela de 90 dias, **só métricas que a pessoa controla** (peça atrasada, cliente que sumiu e orçamento recusado ficam fora); prazo cumprido desconta o tempo em "aguardando peças"; aderência ao tempo padrão é **faixa saudável, não corrida**. | — |
| NIV-06 | Queda da equipe é decisão humana | P2 | O job SUGERE a queda e ela espera em `GET /api/niveis/equipe/pendentes`; quem aplica é Dono ou Gerente, com motivo. Subida pode ser automática. | — |
| NIV-07 | Privacidade do número da equipe | P2 | Cada um sempre vê o próprio número com a conta aberta de como saiu; o do outro, só Dono e Gerente — a não ser que `TeamRankingPublic` (opt-in, desligado) esteja ligado. | — |
| NIV-08 | Nível não vaza para o cliente | P2 | Selo nunca aparece em página pública (`/p/*`). A única comunicação ao cliente é a SUBIDA de degrau ou o ganho da marca, só com consentimento de marketing e só se a oficina ligou o aviso. Queda e perda nunca são comunicadas. | — |
| NIV-09 | Selo embutido, não consultado em lista | P2 | Card do cliente, cabeçalho da OS, card do Radar e resultado da busca recebem `{degrau, vip}` **dentro do DTO do próprio módulo**, resolvido no servidor pela porta `ITierReader`. Uma chamada por linha seria N+1 no celular da recepção. | — |
| NIV-10 | Desligado é invisível | P2 | Com `TiersEnabled=false`, toda rota de `/api/niveis` responde `409 niveis_desligado`, nenhum selo aparece, nenhum desconto/prioridade/comissão por nível é aplicado, e **nada no resto do sistema muda de comportamento**. | — |

### 2.26 TEC · Biblioteca técnica — `API.md` §26

Pedido do dono em 07/12/2026: *"faltou no sistema a parte de buscar manual, os diagramas de motos, e coisas do tipo do carro"* e, depois: *"podemos pôr link desse tipo de coisa? sem hospedar, apenas indo ao lugar certo"*.

| ID | Título | Prio | Critérios de aceite | Eventos |
|---|---|---|---|---|
| TEC-01 | **Nada é hospedado** | P1 | Manual de serviço, diagrama elétrico e vista explodida são conteúdo LICENCIADO e não existe API aberta (`APIS-EXTERNAS-VERIFICADAS` §8, verificado em 07/12/2026). O módulo guarda **URL**, nunca arquivo: sem upload, sem proxy de PDF, sem download. URL que não seja `http`/`https` → `400 url_invalida`, conferido no servidor. | — |
| TEC-02 | Buscas prontas a partir do veículo | P1 | `GET /api/tecnico/buscas` monta a URL de busca com o que o sistema JÁ SABE do veículo da tela (marca, família, ano, categoria) mais o sistema escolhido. **Diagrama e vista explodida vão para a ABA DE IMAGENS** do buscador — diagrama é imagem, e devolver lista de páginas seria piorar o que a pessoa já fazia sozinha. Vídeo vai para o YouTube. O termo usa a **família** do modelo e não a versão da FIPE ("Volkswagen Gol 2012" acha; "GOL 1.6 MI TOTAL FLEX 8V 4P" não). | — |
| TEC-03 | Veículo sem dado não gera busca | P1 | Sem marca, família, modelo nem ano, `buscas` volta **vazio**. Botão que leva a uma busca vazia queima a confiança na tela. Só a marca já basta para gerar. | — |
| TEC-04 | Acervo de links da oficina | P1 | Documento = título + URL + tipo, com recorte por marca, família, faixa de ano, categoria (pega moto) e sistema. **Campo nulo = serve para qualquer veículo**: sem marca vale para todos; com marca e sem família vale para a marca inteira; faixa de ano nula é intervalo aberto. | — |
| TEC-05 | O acervo se organiza pelo uso | P1 | `POST /links/{id}/usei` conta o uso (permissão `tecnico.ver`: quem usa é o mecânico, que não edita o acervo). A lista vem **mais usados primeiro, depois mais recentes** — o link bom sobe sem ninguém curar nada. | — |
| TEC-06 | Alcançável de onde o trabalho acontece | P1 | A gaveta abre do **cabeçalho da OS** e da **ficha do veículo**: o mecânico abre o diagrama na baia, no celular, a partir da OS que já está aberta. Tela de gestão do acervo em `/tecnico`. | — |
| TEC-07 | Remover não apaga | P1 | `DELETE` **inativa**: o link pode estar citado numa OS antiga. A tela diz "arquivado, continua lá" e `PUT {ativo:true}` devolve ao acervo. | — |
| TEC-08 | Fornecedor pago é opcional e futuro | P2 | Se a oficina assinar Autodata/Alldata/TecDoc, o provedor entra na tela de Integrações como o de placa e a busca passa a consultá-lo antes dos buscadores. **Sem assinatura o módulo funciona com o acervo da própria oficina** — que é o caso de hoje. | — |
## 3. Matriz de permissões (papel × ação)

Chaves de `Permissoes` (constantes aninhadas por módulo em `API/Common/Permissoes.cs`, arquivo único da fundação). ✓ = permitido; `f` = depende de flag em `TenantSettings`; `p` = só o próprio (OS atribuída / próprio perfil); `L` = leitura.

| Ação (chave) | O | G | R | C | M | A | F | E |
|---|---|---|---|---|---|---|---|---|
| `clientes.ver` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | L |
| `clientes.editar` | ✓ | ✓ | ✓ | ✓ | — | — | — | — |
| `clientes.exportar` / `clientes.anonimizar` | ✓ | ✓ | — | — | — | — | — | — |
| `clientes.telefone_completo` | ✓ | ✓ | ✓ | ✓ | f (`MechanicSeesCustomerPhone`) | f | ✓ | — |
| `veiculos.ver` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | L |
| `veiculos.editar` | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — |
| `veiculos.consultar_placa` | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — |
| `catalogo.ver` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `catalogo.editar` | ✓ | ✓ | ✓ | — | — | — | — | ✓ (peças) |
| `catalogo.ver_custo_peca` | ✓ | ✓ | — | — | — | — | ✓ | ✓ |
| `catalogo.reajustar` | ✓ | ✓ | — | — | — | — | — | — |
| `os.ver` | ✓ | ✓ | ✓ | ✓ | p | p | L | L (WaitingParts) |
| `os.criar` (Nova entrada / Contato manual) | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — |
| `os.checkin` (completar) | ✓ | ✓ | ✓ | — | ✓ | ✓ | — | — |
| `os.atribuir` | ✓ | ✓ | ✓ | ✓ | — | — | — | — |
| `os.diagnosticar` | ✓ | ✓ | — | — | p | p | — | — |
| `os.cancelar` | ✓ | ✓ | ✓ (até QuoteSent) | ✓ (Contact/Scheduled/QuoteSent) | — | — | — | — |
| `os.reabrir` / `os.desfazer_cancelamento` | ✓ | ✓ | — | — | — | — | — | — |
| `os.entregar` | ✓ | ✓ | ✓ | — | f (`MechanicCanDeliver`) | — | ✓ | — |
| `os.liberar_sem_servico` | ✓ | ✓ | ✓ | — | — | — | — | — |
| `os.alterar_prazo` | ✓ | ✓ | ✓ | ✓ | p | — | — | — |
| `os.notas` | ✓ | ✓ | ✓ | ✓ | p | p | ✓ | ✓ |
| `os.contato_registrar` | ✓ | ✓ | ✓ | ✓ | — | — | — | — |
| `orcamento.editar` | ✓ | ✓ | ✓ | ✓ | p | — | — | — |
| `orcamento.enviar` | ✓ | ✓ | ✓ | ✓ | f (`MechanicCanSendQuote`) | — | — | — |
| `orcamento.aprovar_manual` | ✓ | ✓ | ✓ | ✓ | — | — | — | — |
| `orcamento.desconto_acima_limite` | ✓ | ✓ | — | — | — | — | — | — |
| `execucao.apontar` | ✓ | ✓ | — | — | p | p | — | — |
| `execucao.apontar_manual` | ✓ | ✓ | — | — | p | — | — | — |
| `execucao.checklist` | ✓ | ✓ | ✓ | — | p | p | — | — |
| `execucao.pedir_peca` | ✓ | ✓ | ✓ | — | p | p | — | — |
| `execucao.separar_peca` | ✓ | ✓ | ✓ | — | — | — | — | ✓ |
| `execucao.marcar_pronto` | ✓ | ✓ | — | — | p (responsável) | — | — | — |
| `execucao.patio_geral` | ✓ | ✓ | ✓ | — | — | — | — | — |
| `execucao.reatribuir_lote` | ✓ | ✓ | — | — | — | — | — | — |
| `agenda.ver` | ✓ | ✓ | ✓ | ✓ | p | p | — | — |
| `agenda.editar` | ✓ | ✓ | ✓ | ✓ | — | — | — | — |
| `agenda.sobre_reservar` | ✓ | ✓ | — | — | — | — | — | — |
| `manutencao.ver` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — |
| `manutencao.editar_intervalos` | ✓ | ✓ | — | — | — | — | — | — |
| `manutencao.registrar_declarado` | ✓ | ✓ | ✓ | ✓ | ✓ | — | — | — |
| `garantia.ver` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — |
| `garantia.acionar` | ✓ | ✓ | ✓ | — | ✓ | — | — | — |
| `garantia.editar` (prazo, termos, anular) | ✓ | ✓ | — | — | — | — | — | — |
| `lembretes.ver` / `lembretes.editar` | ✓ | ✓ | ✓ | ✓ | — | — | — | — |
| `radar.ver` / `radar.match` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | — | — |
| `radar.gerar_mais` | ✓ | ✓ | — | — | — | — | — | — |
| `mensagens.templates` | ✓ | ✓ | ✓ | — | — | — | — | — |
| `mensagens.regras` | ✓ | ✓ | — | — | — | — | — | — |
| `mensagens.fila` | ✓ | ✓ | ✓ | ✓ | — | — | — | — |
| `mensagens.enviar_avulsa` | ✓ | ✓ | ✓ | ✓ | p | — | ✓ | — |
| `notificacoes.proprias` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `integracoes.ver` / `integracoes.editar` / `integracoes.testar` | ✓ | ✓ | — | — | — | — | — | — |
| `estoque.ver` | ✓ | ✓ | ✓ | — | — | — | — | ✓ |
| `estoque.movimentar` / `estoque.comprar` | ✓ | ✓ | — | — | — | — | — | ✓ |
| `financeiro.ver` | ✓ | ✓ | — | — | — | — | ✓ | — |
| `financeiro.receber` | ✓ | ✓ | ✓ (na entrega) | — | — | — | ✓ | — |
| `financeiro.pagar_depois` | ✓ | ✓ | — | — | — | — | ✓ | — |
| `financeiro.comissoes` | ✓ | ✓ | — | — | p (ver as próprias) | — | ✓ | — |
| `pesquisa.ver` | ✓ | ✓ | ✓ | ✓ | — | — | — | — |
| `relatorios.operacional` (Início) | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `relatorios.gerencial` | ✓ | ✓ | — | ✓ (Radar) | — | — | ✓ (financeiro) | — |
| `equipe.ver` | ✓ | ✓ | — | — | — | — | — | — |
| `equipe.editar` / `equipe.convidar` | ✓ | ✓ (não cria Owner) | — | — | — | — | — | — |
| `configuracoes.editar` | ✓ | ✓ | — | — | — | — | — | — |
| `configuracoes.modulos` | ✓ | — | — | — | — | — | — | — |
| `auditoria.ver` | ✓ | ✓ | — | — | — | — | — | — |
| `niveis.ver` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | L |
| `niveis.editar` / `niveis.marcar_vip` | ✓ | ✓ | — | — | — | — | — | — |
| `niveis.equipe_ver` | ✓ | ✓ | p | p | p | p | p | p |
| `tecnico.ver` | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ | ✓ |
| `tecnico.editar` | ✓ | ✓ | ✓ | — | ✓ | — | — | — |
| `admin.tenants` | header `X-Admin-Key` (fora de papel) | | | | | | | |

Regras adicionais: Mecânico não vê custo de peça nem comissão alheia; Auxiliar nunca envia orçamento nem marca Pronto; Financeiro e Estoquista têm leitura de OS; `MechanicAssistant` só aponta tempo nos itens atribuídos a ele ou à OS do seu mecânico.

## 4. Requisitos não funcionais

| ID | Requisito |
|---|---|
| NF-01 | Primeira interação < 1 s em 4G; busca global < 300 ms; primeiro card do Radar < 1,5 s; mensagem na outbox < 200 ms após a mutação. |
| NF-02 | Funciona em 390 px e 1280 px em todas as telas; público também no WebView do WhatsApp. |
| NF-03 | Dados pessoais fora de prompts de IA (só primeiro nome, placa parcial) e de mensagens de grupo; `AiCallLog` sem prompt/resposta. |
| NF-04 | Workers idempotentes (lock por `UPDATE … RETURNING`, `ScheduledReportRun`), seguros para reinício; `Workers:Enabled`. |
| NF-05 | Egress seguro: https obrigatório em URLs informadas pelo usuário, bloqueio de IP privado/loopback, timeouts por provedor, User-Agent na Wikimedia. |
| NF-06 | Fotos comprimidas no cliente; upload com retry; arquivamento após 24 meses (P2). |
| NF-07 | Toda string de interface em pt-BR; chaves de código (eventos, enums, status) em inglês; rótulos em `labels.ts` / `Rotulos.cs`. |
