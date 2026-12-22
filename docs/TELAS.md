# Maré Auto · Telas

> Especificação de interface. Base: `indiko-frontend` (Untitled UI + react-aria + Tailwind v4), regras de `CONTEXTO.md` §5. Mobile-first; cada tela descreve o comportamento em **390 px** (celular do pátio) e **1280 px** (PC da recepção). Toda string em pt-BR; rótulos de status/enums vêm de `src/lib/labels.ts`.

## 0. Base comum

- **AppLayout** (`src/layouts/app-layout.tsx`): `≥ lg` sidebar fixa 280 px + conteúdo; `< lg` header 56 px + gaveta + **BottomTabBar** 64 px (+ `safe-area-inset-bottom`). Páginas começam com `<div className="flex flex-col gap-6 px-4 py-6 lg:px-8">` e `<header>` com `h1.text-display-xs.font-semibold.text-primary` + `p.text-md.text-tertiary`.
- **Tema**: `.theme-mare` (brand azul-petróleo), dark por `.dark-mode`. Só tokens semânticos.
- **RoleGate**: rota sem permissão renderiza "Sem acesso" com botão Voltar (nunca tela branca). Permissões vêm de `GET /api/auth/me`.
- **Estados padrão** (todas as listas e páginas): `EmptyState` (ilustração SVG com tokens, título, 1 linha, botão primário, link secundário), `SkeletonList`/`SkeletonCard` no formato real (shimmer desliga em `prefers-reduced-motion`), `ErrorState` ("Não deu para carregar. Tentar de novo"), "Nada encontrado com estes filtros · Limpar filtros", `OfflineBanner`.
- **Mutações**: otimistas com rollback; toasts `notify.*` com verbo + objeto e ação ("OS #1234 marcada como pronta · Abrir"); "Desfazer" por 5 s onde indicado; erros mostram `error` da API.
- **Botões primários no mobile**: `sticky bottom-0` dentro de modais/slideouts/wizards. Alvos ≥ 44 px.
- **Atalhos globais (desktop)**: `Ctrl K` busca · `N` nova entrada (fora de inputs) · `?` legenda de atalhos · `Esc` fecha overlay.
- **Imagens**: `VehiclePreview` recebe `imageUrl = VeiculoResumo.imagemUrl` (`GET /api/vehicles/preview/imagem?brand=&model=&year=`, anônima, cacheada 30 dias — funciona em `<img src>` dentro e fora do login, inclusive em `/p/*` e no Radar); `204` ou erro de carga → placeholder (silhueta por categoria + `BrandLogo`), fade-in; fotos com lazy-load e lightbox.
- **Impressão**: rotas `/os/:id/imprimir` e `/p/os/:token/imprimir` sem layout, `@media print`.

## 1. Navegação

### 1.1 Sidebar (≥ 1024 px)
Topo: logo Maré Auto → campo de busca (abre CommandPalette; mostra `Ctrl K`) → botão primário **Nova entrada** (`bg-brand-solid`, 44 px, ícone +). Grupos:
- **Operação**: Início `/` · Ordens de serviço `/os` · Pátio `/patio` (Mecânico/Auxiliar/Recepção em leitura/Gerente/Dono — `execucao.patio_geral` e `os.ver` p) · Radar `/radar` (se `RadarEnabled`) · Agenda `/agenda` (quem tem `agenda.ver`)
- **Cadastros**: Clientes `/clientes` · Veículos `/veiculos` · Catálogo `/catalogo`
- **Gestão**: Estoque `/estoque` (se `StockEnabled`) · Financeiro `/financeiro` (se `FinanceEnabled`) · Garantias `/garantias` · Lembretes `/lembretes` · Satisfação `/pesquisas` (se `SurveyEnabled`) · Relatórios `/relatorios`
- **Comunicação**: Mensagens `/mensagens` · Notificações `/notificacoes` (badge)
- **Administração**: Equipe `/equipe` · Integrações `/integracoes` · Configurações `/configuracoes` · Auditoria `/auditoria`
Rodapé: `AccountCard` (avatar, nome, papel, tema claro/escuro/sistema, Perfil, Sair). Itens filtrados por `permissions.ts` e flags.

### 1.2 Mobile (< 1024 px)
- **Header** 56 px: [menu ☰ 44 px] [logo] [lupa 44 px] [+ 44 px → `/os/nova`].
- **Gaveta** (Drawer do Indiko) com todos os itens da sidebar + AccountCard.
- **BottomTabBar** 5 itens: **Início** `/` · **OS** `/os` (Mecânico/Auxiliar: rótulo **Pátio** → `/patio`) · **Radar** (botão circular 56 px elevado 12 px, `bg-brand-solid`; some se `RadarEnabled=false` ou se o papel não tem `radar.ver`, e aí o item central vira "Nova entrada" — para Finance vira **Financeiro**, para Stock vira **Estoque**) · **Agenda** `/agenda` (só com `agenda.ver`; Finance vê **Relatórios**, Stock vê **Catálogo**) · **Mais** (abre `MoreSheet`). Item ativo `text-brand-secondary` + indicador. Badge de não lidas no "Mais".
- **MoreSheet**: BottomSheet com grade 3 colunas (ícone 24 px + rótulo): Clientes, Veículos, Catálogo, Estoque*, Financeiro*, Garantias, Lembretes, Satisfação*, Relatórios, Mensagens, Notificações (badge), Equipe, Integrações, Configurações, Auditoria, Perfil; linha final com tema e Sair. Fecha ao escolher.
- Barra inferior **oculta** em `/radar`, `/os/nova`, `/os/:id/checkin`, `/os/:id/entrega` (wizards tela cheia), `/p/*` e com modal/sheet aberto.

### 1.3 Navegação por papel (resumo)
| Papel | Início | Barra inferior | Itens principais |
|---|---|---|---|
| Owner/Manager | Painel completo + first-run | Início, OS, Radar, Agenda, Mais | tudo |
| Receptionist | Painel + "Precisa de atenção" | idem | OS, Agenda, Clientes, Veículos, Catálogo, Mensagens, Lembretes, Garantias |
| Sales | Funil do Radar + OS em Contato | idem | Radar, OS, Clientes, Agenda, Relatórios (Radar) |
| Mechanic/Assistant | Meu dia | Início, **Pátio**, Radar, Agenda, Mais | Pátio, Radar, Veículos/Clientes (leitura), Perfil |
| Finance | KPIs financeiros | Início, OS, **Financeiro** (central), **Relatórios**, Mais | Financeiro, Relatórios, Clientes (sem Agenda: `agenda.ver` = —) |
| Stock | Pedidos de peça abertos | Início, OS, **Estoque** (central), **Catálogo**, Mais | Estoque, Catálogo (peças), OS em Aguardando peças, Veículos (leitura) |

## 2. Busca global (`CommandPalette`)
- Abre por `Ctrl K`, lupa do header ou campo da sidebar. Desktop: modal 640 px centralizado; mobile: tela cheia com input autofocado e teclado aberto.
- Debounce 200 ms, mínimo 2 chars, `GET /api/busca?q=`. Grupos: Ordens de serviço (nº, `PlateBadge`, cliente, `StatusBadge`), Veículos (`PlateBadge`, família + ano, cliente, última visita), Clientes (nome, telefone mascarado, nº de veículos). Grupo mais provável primeiro conforme `tipoDetectado`.
- Ação no topo quando placa válida sem veículo: **"Nova entrada com a placa ABC-1D23"** → `/os/nova?placa=ABC1D23`.
- ↑/↓ navega, Enter abre, Esc fecha; últimas 5 buscas em localStorage (chave por usuário). Estados: digitando (dica "placa, telefone, nome ou nº da OS"), carregando (skeleton 3 linhas), sem resultado (+ ação de nova entrada se placa).

## 3. Telas

Formato: **Rota · Nome · Papéis** · Conteúdo · Componentes · 390 px · 1280 px · Estados · Atalhos.

### 3.1 Autenticação
- **`/login` · Entrar · anônimo** — Logo, e-mail, senha (mostrar/ocultar), "Entrar", "Esqueci a senha". Erro inline em pt-BR. 390: coluna única, botão 48 px, `autocomplete`. 1280: card 400 px centralizado com fundo brand suave. Estados: carregando no botão; `usuario_inativo` com texto "Fale com o gerente". Atalho: Enter.
- **`/convite/:token` · Aceitar convite · convidado** — Nome da oficina e papel, nome, senha (medidor), "Criar minha conta". Inválido/expirado: mensagem + "Peça um novo convite ao gerente".
- **`/recuperar-senha`**, **`/redefinir-senha/:token`** — E-mail → confirmação neutra; nova senha.

### 3.2 `/` · Início · todos (conteúdo por papel)
- Conteúdo (Recepção/Dono/Gerente): `KpiStrip` (Carros no pátio, Aguardando cliente, Prontos para entrega, Atrasadas; + Faturamento do dia se Financeiro) · CTA grande **Nova entrada** · coluna **Precisa de atenção** (orçamentos sem resposta > 24 h, prazos de hoje/vencidos, mensagens que falharam, pedidos de peça abertos, prontos não retirados, OS paradas, avaliações ≤ 6) com deep links · **Agenda de hoje** (até 6 + "Ver agenda") · card **Radar** ("12 sugestões novas · 3 matches hoje" → `/radar`) · banner de integração em erro (O/G) · **Checklist de boas-vindas** (first-run, dismissível): dados da oficina, logo, módulos, catálogo conferido, WhatsApp conectado, equipe convidada, primeira entrada.
- Mecânico/Auxiliar: título "Meu dia" = cards do pátio filtrados para hoje (mesmo componente de `/patio`) + botão Radar + próximos agendamentos dele.
- Comercial: funil do Radar da semana (`FunnelMini`: enviados → respondidos → agendados → convertidos) + lista "OS em Contato" dele com botão "Registrar contato".
- Componentes: `KpiStrip` (sobre `MetricCard`), `AttentionList`, `AgendaToday`, `RadarTeaserCard`, `OnboardingChecklist`, `IntegrationBanner`.
- 390: uma coluna: CTA → KPIs em carrossel horizontal (2 por tela) → Atenção (5 itens + "Ver todas") → Agenda → Radar. 1280: grid 12 col: KPIs linha inteira; Atenção 7 col, Agenda + Radar 5 col.
- Estados: skeleton por bloco; vazio first-run com checklist em destaque; erro por bloco (não derruba a página). Atalhos: `N`.

### 3.3 `/patio` · Pátio · Mechanic, MechanicAssistant, Manager, Owner, Receptionist (leitura)
- Conteúdo: `FilterBar` segmentada **Hoje | Todas | Aguardando peças**; Gerente/Dono: `Select` mecânico + chips de carga ("João 4 · Pedro 2"). Cards grandes: `PlateBadge`, família + ano + `BrandLogo`, cliente (Ligar/WhatsApp se permitido), queixa 2 linhas, prazo colorido (hoje = warning, vencido = error), `StatusBadge`, chip "Cliente aguardando", `Stopwatch` quando em execução, itens "3/5", pedidos de peça abertos, **um botão primário contextual 48 px** (Iniciar / Pausar / Retomar / Marcar pronto / Ver) + menu "…" (Atribuir responsável, Pedir peça, Checklist, Mídia, Abrir OS). Ordenação: em execução → cliente aguardando → prazo. Puxar para atualizar.
- 390: um card por linha (≈ 120 px), botão 48 px. 1280: 2 colunas; filtro por mecânico à esquerda.
- Estados: vazio "Nenhuma OS para hoje. Bom descanso!"/"Nada aguardando peças"; skeleton 3 cards; offline mantém cache. Atalhos: —.

### 3.4 `/os` · Ordens de serviço · todos (ações por papel)
- Desktop: **Kanban** (`@dnd-kit`) com colunas Contato, Agendado, Recebido, Em diagnóstico, Orçamento enviado, Aprovado, Em execução, Aguardando peças, Pronto; aba **Fechadas** (Entregue, Cancelado) em tabela. Card: `PlateBadge`, família, cliente, avatar do responsável, prazo, ícones (atraso, cliente aguardando, orçamento pendente, peça, terceiro). Arrastar chama `POST /transicao`; transições que exigem dado (Pronto, Entregue, Cancelar) abrem o modal correspondente; inválidas mostram toast com `motivos`. Alternância **Kanban | Tabela** (`TableCard`: nº, placa, cliente, status, mecânico, prazo, total, atualizado). Filtros: mecânico, baia, período, origem, cliente aguardando; busca local.
- 390: `FilterBar` de status rolável (com contadores) + `MobileList` de cards com o botão contextual; sem arrastar (status pelo botão/menu). "+" no header.
- Estados: vazio "Nenhuma OS ainda. Dê a primeira entrada em menos de 1 minuto." + CTA; coluna vazia com texto discreto. Atalhos: `N`, `/` foca busca local.

### 3.5 `/os/nova` · Nova entrada · Owner, Manager, Receptionist, Sales, Mechanic
`FullscreenWizard` (sem sidebar/barra): `StepHeader` (fechar, título, "2 de 5") + conteúdo + `StepFooter` sticky (Continuar / Pular quando opcional). Autofoco no primeiro campo; Enter avança quando válido; `inputMode` correto. Rascunho em localStorage (2 h) com banner "Continuar a entrada da placa ABC-1D23?". `?agendamento=id` / `?os=id` (Contato → T05) / `?placa=` / `?cliente=` / `?garantia=<osId>&itens=<ids>` (retorno em garantia: veículo, cliente e itens cobertos a custo zero pré-preenchidos; OS nasce `Origin=Warranty`) pré-preenchem.
1. **Placa e veículo** — `PlateInput` grande (máscara automática Mercosul/antiga ao 5º caractere, caixa alta, rejeita inválidos sem apagar) + `PlateBadge`; toggle "Sem placa / estrangeira". Ao completar: `GET /vehicles/por-placa`. Existente → `VehicleCard` com "É este" (pula ao passo 3 com o cliente) e "Outro dono"; alerta amarelo se OS aberta ("Já existe a OS #123 em execução · Abrir OS | Criar mesmo assim"). Novo → `Select` categoria (Carro padrão) → consulta de placa (se configurada; chip "Dados da placa", timeout 3 s silencioso) → `VehicleComboBox` FIPE encadeado (Marca com logo → Modelo com busca e lista virtualizada → Ano/combustível) → `VehiclePreview` (logo imediato, imagem com skeleton e fade-in, valor FIPE) → cor em chips (10 + outra) → "Não achei o modelo" (texto livre). Marcas pré-buscadas ao abrir o wizard.
2. **Cliente** — `PhoneInput` (máscara `(11) 9 9999-9999`, `inputMode=tel`). Ao completar 10/11 dígitos → `GET /clientes/por-telefone`. Encontrado → `CustomerCard` selecionado (nome, veículos, última visita). Novo → só **Nome** + toggle "Este número tem WhatsApp" (ligado); "Completar cadastro depois" expande CPF/CNPJ, e-mail, endereço (recolhidos).
3. **Queixa e km** — `ChipGroup` de queixas (configurável) que inserem texto; textarea "O que o cliente relatou?" (+ `VoiceInputButton` P2); `KmInput` (milhar, placeholder com último km, aviso inline não bloqueante se menor → chips de motivo de correção); combustível em 5 chips (Reserva ¼ ½ ¾ Cheio); toggle **Cliente aguardando**.
4. **Fotos** — `PhotoGrid` 2×3 com slots-guia nos quatro CANTOS em três quartos, na ordem da volta ao redor do carro (Dianteira esq., Dianteira dir., Traseira dir., Traseira esq.) + Painel com km + "Mais fotos". Quatro cantos cobrem os quatro lados E as duas pontas; quatro fotos retas deixariam os cantos de fora, que é onde mora o amassado de estacionamento e a discussão de "isso já estava assim" — é o padrão de vistoria de seguradora, pelo mesmo motivo. Texto acima da grade diz que é SUGESTÃO e que dá para pular; câmera traseira (`capture=environment`) no celular; compressão ≤ 1600 px / ~0,4 MB; upload em segundo plano para `POST /api/arquivos` (política `upload`, ids genéricos — a OS ainda não existe) com progresso por miniatura; no passo 5 os ids concluídos vão em `arquivos[{arquivoId, slot}]` de `POST /api/os/entrada` (viram `Attachment(Stage=CheckIn)`), e as fotos ainda em upload entram como `fotosPendentes` → `anexosPendentes` concluídos depois por `PUT /api/os/{id}/anexos/{anexoId}`; `PhotoLightbox` (girar, legenda, excluir). "Pular" permitido (aviso de uma linha se `RequireCheckInPhotos`).
5. **Confirmar** — resumo (`VehicleCard` compacto, cliente, queixa, km, fotos); Prazo (`DateChips` Hoje, Amanhã, 2 dias, Escolher + hora); Responsável (`Select` mecânicos com avatar; "Definir depois"); Prioridade; toggle **Enviar WhatsApp de recebimento** (ligado) com `MessagePreview` em balão editável (template resolvido); botão sticky **Criar OS**.
- Sucesso: tela com nº grande, `StatusBadge` Recebido, botões "Completar check-in agora", "Orçar agora", "Compartilhar link", "Nova entrada"; estado do envio visível ("na fila · sai às 08:00").
- 390: um passo por tela. 1280: formulário 560 px à esquerda, `VehiclePreview` + resumo progressivo à direita. Estados: provedor de placa falhou → segue FIPE sem erro; FIPE fora → campos livres; offline → rascunho salvo e aviso. Atalhos: Enter avança, Esc pede confirmação para sair.

### 3.6 `/os/:id` · Detalhe da OS · todos (ações por papel)
- Cabeçalho: `VehicleCard` compacto (logo, família, `PlateBadge`), cliente com **Ligar/WhatsApp/Enviar mensagem** (telefone mascarado para mecânico se flag; **Enviar mensagem** abre `SendMessageSheet`: destinatário (cliente ou contato PJ), `MessagePreview` editável, anexo opcional, botão **Redigir com IA** com objetivo (IA-03 via `POST /api/mensagens/redigir`, MSG-12) → `POST /api/os/{id}/mensagem`; exige `mensagens.enviar_avulsa`), `StatusBadge`, `StatusStepper` horizontal (mobile: compacto com o próximo passo), chips (Cliente aguardando, Orçamento pendente, Garantia, Radar), prazo com cor. Barra de ações contextual (uma primária + menu "…"): Contato → Agendar (slideout da Agenda com `osId` → `POST /api/agenda {osId}` aplica T04 na mesma OS, nunca cria outra) / Dar entrada (`/os/nova?os=id` → T05) / Registrar contato · Agendado → Chegou · Recebido → Orçar / Completar check-in · Em diagnóstico → Orçar · Orçamento enviado → Reenviar / Aprovar no balcão / Registrar aprovação / Liberar sem serviço · Aprovado → Iniciar · Em execução → Marcar pronto / Pedir peça · Aguardando peças → Peça chegou · Pronto → Entregar · Entregue → Imprimir / Abrir garantia / Reabrir (G,O) · Cancelado → Desfazer (24 h).
- Abas: **Resumo** (queixa, km, prazo, responsável/baia, origem, link público com copiar/rotacionar, nota fiscal, tentativas de contato com botão "Registrar contato"), **Orçamento** (= 3.7; registrada pelo módulo `orcamento` via `registerOsTab`), **Execução** (`Stopwatch`, itens com `ExecutionStatus`, checklists, pedidos de peça, apontamentos; registrada pelo módulo `execucao`), **Mídia** (`PhotoGrid` por etapa, FOTO E VÍDEO; toggle visível ao cliente. Os quadros de ângulo aceitam só foto — ângulo é posição de foto —; o botão solto "Mais mídia" aceita os dois. Vídeo sobe como o celular gravou, inclusive `.mov`/HEVC do iPhone, e o `VideoWorker` o converte depois para mp4/H.264/720p. Teto de 150 MB por vídeo, conferido no navegador antes de subir. A URL `?aba=fotos` continua válida por apelido), **Histórico** (`Timeline` + "Adicionar nota" interna/visível), **Mensagens** (`GET /api/mensagens/fila?entidadeTipo=ServiceOrder&entidadeId=`, com estado e "Tentar de novo"), **Financeiro** (se ligado; registrada pelo módulo `financeiro`), **Garantias** (registrada pelo módulo `garantia`). `detalhe.tsx` só lê `useOsTabs()` de `src/lib/os-extensions.ts` (`PLANO.md` §3.23): aba não registrada não renderiza.
- 390: abas roláveis; ação primária sticky; `Stopwatch` fixo no topo em modo mecânico. 1280: conteúdo 8 col + painel lateral 4 col (Timeline resumida, link público, próximos passos).
- Estados: 404 "OS não encontrada"; `conflito_edicao` → banner "Esta OS foi alterada por outra pessoa · Recarregar". Atalhos: `O` orçamento, `E` execução, `H` histórico.

### 3.7 `/os/:id/orcamento` · Orçamento · Owner, Manager, Receptionist, Sales, Mechanic (enviar conforme flag)
- `CatalogSearch` no topo autofocado (serviços, peças, kits; preço, tempo, saldo); Enter adiciona e mantém foco; "Item avulso" (nome, tipo, qtd, preço, minutos, "Salvar no catálogo"); "Serviço de terceiro" (fornecedor via `ComboBox` de `GET /api/catalogo/fornecedores` com "+ Novo fornecedor" inline, custo, previsão). `QuoteTable` (desktop: tabela descrição/qtd/unitário/desconto/total/urgência/execução/ações; mobile: cards com `QuantityStepper`, `MoneyInput`) agrupada por **Round** quando houver round pendente; `Urgency` como segmented (Segurança/Recomendado/Pode esperar); `Explanation` inline; fotos vinculadas (ícone + contador); `TotalsBar` sticky (serviços, peças, terceiros, taxas, desconto R$/%, total; aviso de limite de desconto); salvamento automático (600 ms) com indicador "Salvo". Botões: **Enviar para aprovação** (sheet: destinatário, validade 3/7/15, `MessagePreview` editável, Enviar) · **Aprovar no balcão** (página pública embutida em modal + `SignaturePad`) · menu: Nova versão, Sugerir itens (IA), Renovar validade, Enviar round. Versões anteriores em `Select` (leitura).
- Estados: "Aguardando cliente há 2 h · Reenviar" após envio; expirado com ações; `desconto_requer_aprovacao` inline. 390: busca abre em tela cheia ao focar; `TotalsBar` acima da safe-area. Atalhos: `/` busca, `Ctrl Enter` enviar.

### 3.8 `/os/:id/checkin` · Completar check-in · Receptionist, Mechanic, MechanicAssistant, Manager, Owner
`FullscreenWizard` **3 passos**: **Avarias** (`DamageMap`: silhueta do veículo com 18 zonas tocáveis; toque abre sheet com tipo, severidade, pré-existente (padrão sim), foto; lista abaixo) → **Pertences e termo** (itens deixados em texto livre com chips: documento, estepe, som, macaco, triângulo; termo de check-in renderizado) → **Assinatura** (`SignaturePad` tela cheia, paisagem sugerida; nome; checkbox "Autorizo receber lembretes de manutenção pelo WhatsApp" marcado; "Cliente não presente" pula assinatura e registra). Concluir → `CheckInIncomplete=false`.
- **O checklist de entrada não é passo daqui.** `PUT /api/os/{id}/checkin` (API §7.0, decisão 2) não aceita resultado de checklist: quem grava `ChecklistResult` é o módulo `execucao` (API §9), que também semeia o template `Entrada`. A tela mostra o checklist só em leitura, e o preenchimento acontece pela aba Execução. Embutir aqui um passo que chame as rotas do `execucao` é possível depois, e muda só esta tela.
- 390: feito para o pátio, câmera a um toque. 1280: duas colunas (mapa + lista). Estados: rascunho local; upload pendente.

### 3.9 `/os/:id/entrega` · Entrega · Owner, Manager, Receptionist, Finance (Mechanic se flag)
3 passos (os passos vêm de `useDeliverySteps()` de `src/lib/os-extensions.ts`; o passo Pagamento é registrado pelo módulo `financeiro` e, ausente, vira o toggle informativo): **Conferência** (itens aprovados com check "executado" vindos do mecânico; não executado exige justificativa ou vira `Skipped`; pertences conferidos; `KmInput` saída pré-preenchido; fotos de saída) → **Pagamento** (se Financeiro: PIX com QR `pixQrSvg` + copia-e-cola `pixCopiaECola` do saldo vindos de `GET /api/financeiro/os/{osId}` (acessível a Recepção/Financeiro por `os.entregar`), Cartão (bandeira/parcelas/taxa), Dinheiro com troco, Transferência, "Pagar depois" (parcelas; exige G/O/F); parcial permitido; sem Financeiro: toggle "Pagamento recebido" + observação) → **Termo e assinatura** (termo renderizado; `SignaturePad`; alternativas: **"Enviar para assinar no celular do cliente"** — `POST /api/os/{id}/entrega` com `aceite.metodo=PublicLink` grava o rascunho e envia o link por WhatsApp; a tela entra em **Aguardando assinatura do cliente** (spinner, "Reenviar link", "Trocar método" → `/entrega/cancelar-assinatura`) com polling de `GET /api/os/{id}/entrega` a cada 5 s; quando `aguardandoAssinatura.aceite` chega, mostra "Assinado por {nome} às {hora}" e habilita **Entregar veículo**, que repete o `POST` com `aceiteId` —, "Retirado por terceiro" (nome, documento, vínculo), "Cliente recusou assinar" (testemunha = usuário)); campos de nota fiscal (tipo, número, URL/anexo); botão **Entregar veículo**. Sucesso: resumo, garantias geradas, "Imprimir", "Nova entrada".
- Estados: `pagamento_pendente` bloqueia só com Financeiro; `aceite_incompleto`; aguardando assinatura sobrevive a recarregar a página (rascunho no servidor). 390: passos tela cheia, assinatura paisagem.

### 3.10 `/os/:id/imprimir` · Impressão · os.ver
Página sem layout: logo e dados da oficina, OS nº/datas, cliente, veículo, km entrada/saída, queixa, check-in (checklist, avarias, pertences, fotos em miniatura), orçamento (itens aprovados/recusados com urgência), execução, termo e aceites (nome, data, método, hash curto), garantias, pagamentos/recibo, nota fiscal. Botão "Imprimir / Salvar PDF" (`window.print()`); `@page` A4; `prefers-color-scheme` ignorado (sempre claro).

### 3.11 `/radar` · Radar · Owner, Manager, Receptionist, Sales, Mechanic, MechanicAssistant
Ver §5 (interação detalhada).

### 3.12 `/agenda` · Agenda · Owner, Manager, Receptionist, Sales, Mechanic (a própria)
- Desktop: visão **semana** em colunas por dia (ou **dia** por recurso: colunas = baias ou mecânicos), linhas de 30 min, horário de funcionamento sombreado, bloqueios hachurados; cards (hora, cliente, família + placa, serviço, avatar); arrastar reagenda (confirmação); clique em vago cria. Toolbar: hoje/anterior/próximo, Dia | Semana, recurso Baia | Mecânico, filtro mecânico, "+ Agendar", "Bloquear".
- Criar agendamento (slideout): cliente/veículo pela mesma busca (ou só nome + telefone), serviços em chips (duração soma), data/hora (slots livres destacados), baia, mecânico, origem, toggle confirmação por WhatsApp (ligado) com prévia. Conflito: aviso amarelo (G/O podem forçar).
- Card do dia: "Chegou" (→ wizard pré-preenchido ou T07), "Confirmar", "Não compareceu", "Remarcar", "Cancelar".
- 390: `DateChips` roláveis no topo + lista do dia por horário; "+ Agendar" sticky; semana vira seletor de dia. Estados: vazio "Nenhum agendamento neste dia" + CTA. Atalhos: `T` hoje, `←/→` dia/semana.

### 3.13 `/clientes` · Clientes · Owner, Manager, Receptionist, Sales, Finance; Mechanic leitura
`TableCard` (nome, telefone com selo WhatsApp, tipo, veículos, última visita, saldo se Financeiro) / `MobileList` com Ligar/WhatsApp; busca unificada; filtros tipo/tag/sem visita; "+ Cliente" (slideout mínimo); estado vazio com "Importar planilha" (modal de importação: baixar modelo → enviar → mapear colunas → prévia com erros → confirmar).

### 3.14 `/clientes/:id` · Cliente · idem
Dados editáveis inline (PF/PJ), contatos (PJ), **Consentimentos** (toggles WhatsApp transacional/marketing com histórico e evidência), `VehicleCard`s dos veículos (+ "Novo veículo", "Transferir"), OS (lista), mensagens enviadas (`GET /api/clientes/{id}/mensagens`), lembretes (`GET /api/lembretes?clienteId=`), NPS (de `GET /api/clientes/{id}` → `resumo.npsMedio` e últimas pesquisas), financeiro (se ligado), ações: "Nova entrada", "Agendar", **"Enviar mensagem"** (mesmo `SendMessageSheet` da OS → `POST /api/mensagens/avulsa`, com "Redigir com IA"), LGPD (exportar/anonimizar — O/G). 390: seções em acordeão; ações sticky.

### 3.15 `/veiculos` · Veículos · todos (Stock em leitura — `veiculos.ver` = L)
`TableCard` (`PlateBadge`, **`VehicleAvatar`** + família + ano, cliente, km, plano preventivo em chips "Vencido 2 · Em breve 1", última visita) / `MobileList`; filtros status/plano; "Importar planilha".

O avatar (VEI-09) é a FOTO REAL do carro quando existe, e a silhueta da categoria quando não — nunca a foto do modelo: numa lista, um exemplar de catálogo no lugar do carro do cliente engana o olho. A bandeira da marca fica como selo no canto do avatar. Com outras fotos da mesma entrada, o avatar vira gatilho de popover com até 4 delas e o ângulo de cada uma (`HoverCard`; no toque não há hover, e a ficha continua a um clique).

### 3.16 `/veiculos/novo` · Novo veículo · Owner, Manager, Receptionist, Sales, Mechanic
Mesmo passo 1 do wizard + cliente (busca) + dados técnicos (VIN, RENAVAM, câmbio, motor, correia dentada, km) + registros declarados iniciais ("Última troca de óleo: data/km" opcional, alimenta o plano). 390: campos grandes.

### 3.17 `/veiculos/:id` · Veículo · todos (Stock em leitura)
`VehiclePreview` grande com a FOTO REAL do carro quando existe (VEI-09) e legenda dizendo de onde veio ("Imagem enviada pela oficina" / "Entrada #1180 · 12/11/2026 · dianteira esquerda" / "Foto: Wikipedia"), faixa clicável com as fotos das últimas entradas E os vídeos de qualquer etapa (clicar numa foto troca o retrato; clicar num vídeo abre o player — vídeo NUNCA vira o retrato, senão a miniatura do carro na lista viraria um quadro preto), "Trocar imagem", `PlateBadge`, FIPE (valor, mês, "Atualizar FIPE" → `POST /api/vehicles/{id}/fipe/atualizar`; desabilitado com tooltip quando `fipe_sem_codigos`), km (gráfico simples de evolução + "Registrar km"), abas: **Plano preventivo** (tabela tipo × intervalo × última × próxima × status com chips coloridos; editar intervalo; "Registrar feito fora"), **Histórico** (linha do tempo por km), **OS**, **Garantias**, **Fotos**, **Radar** (sugestões e matches). Ações: "Nova entrada", "Agendar", status (Vendido…), "Não sugerir no Radar". 390: imagem no topo, abas roláveis.

### 3.18 `/catalogo` · Catálogo · Owner, Manager, Receptionist, Sales, Stock
Abas **Serviços | Peças | Kits | Fornecedores** (`Supplier`, CAT-06: nome, documento, telefone com WhatsApp, contato, prazo de entrega, ativo); `TableCard` com busca; criação rápida em modal; sinônimos editáveis (chips); peças mostram colunas de estoque só com módulo; custo só com permissão; ações: "Restaurar catálogo padrão", "Reajuste em lote" (modal com prévia). 390: `MobileList`; criação em sheet tela cheia.

### 3.19 `/estoque` (+ `/estoque/compras`, `/estoque/fornecedores`) · Estoque · Owner, Manager, Stock (módulo)
Tabs: **Pedidos de peça** (fila do pátio: Separar/Entregar; urgência Blocking em destaque), **Saldos** (abaixo do mínimo primeiro), **Movimentos**, **Compras** (lista, criar, receber com conferência por item), **Fornecedores** (atalho para a aba Fornecedores de `/catalogo`), **Reposição** (sugestão). 390: pedidos primeiro (estoquista andando).

### 3.20 `/financeiro` (+ `/financeiro/receber`, `/financeiro/a-pagar`, `/financeiro/contas-fixas`, `/financeiro/comissoes`) · Financeiro · Owner, Manager, Finance (módulo)
Resumo do dia (`KpiStrip` de CINCO: recebido por forma, a receber, **a pagar hoje**, vencidos, comissões), lista de recebimentos, OS prontas sem pagamento, **A receber** (parcelas, quitar, cobrar), **A pagar**, **Comissões** (período, por mecânico, fechar), exportar CSV. 390: KPIs em carrossel + listas.

**A pagar** (FIN-05a) — três KPIs: *Vence hoje · Vencidas · Próximos 7 dias*. "Pago no mês" fica de fora: é número de dono olhando resultado, não de quem vai pagar. Filtros em chips (*Em aberto · Vence hoje · Vencidas · Pagas · Todas*) + busca + categoria; situação e categoria vão para a **URL** (são o destino do deep link do sino e o link que uma pessoa manda para a outra), a busca não. Linha: conta, favorecido, selo de origem quando o sistema a criou, categoria, vencimento com o tom da urgência, valor, situação. A contagem do rodapé traz a **soma**, diferente de A receber: quem paga conta soma antes de decidir o que cabe no caixa de hoje.

A gaveta de **Nova conta** nunca diz "recorrência": pergunta *"Com que frequência?"* com **Uma vez** como padrão. Escolhida uma frequência, aparecem a prévia dos 3 próximos vencimentos, o aviso do dia 29+ ("nos meses curtos cai no último dia e **volta** ao dia escolhido") e — só quando alguma das próximas de fato cai em sábado ou domingo — o que fazer nesse caso. A microcópia diz **"sábado ou domingo"** em todo lugar e nunca "dia útil": não há calendário de feriados, e prometer o que não se cumpre é pior que não prometer.

**Contas fixas** é rota filha e não quinta aba (cinco abas começam a cortar em 390 px). A aba continua marcada como "A pagar" — a pessoa não saiu dali.

390: o cartão nunca põe data, valor e situação na mesma faixa, e as ações vão todas para o menu — botão em linha ao lado do cartão rouba a largura do que importa (medido: dois botões comiam 265 dos 358 px). O "Pagar" fica DENTRO do cartão, onde o polegar alcança.

### 3.21 `/garantias` · Garantias · Owner, Manager, Receptionist, Sales, Mechanic
Abas Vigentes | Expirando (15 dias) | Acionadas | Expiradas; busca por placa; linha: veículo, item, OS origem, até data/km, mecânico; ação "Abrir retorno em garantia" (`POST /api/os/{id}/garantia/abrir` → navega para o `wizardUrl` `/os/nova?garantia=…`, wizard pré-preenchido com itens cobertos a custo zero). 390: `MobileList`.

### 3.22 `/lembretes` · Lembretes · Owner, Manager, Receptionist, Sales
Fila do dia por tipo (chips), cards com cliente/veículo/motivo/canal/estado; ações enviar, adiar, concluir; seleção múltipla "Enviar em lote" (mostra por item agendada/suprimida e motivo); "+ Lembrete".

### 3.23 `/pesquisas` · Satisfação · Owner, Manager, Receptionist, Sales (módulo; SAT-01b, Onda 2 — a página pública `/p/pesquisa` e a mensagem D+1 são SAT-01a, Onda 1)
KPIs (NPS do período, respostas, % resposta), lista de respostas (nota colorida, comentário, OS, mecânico, "Retorno feito"), alertas ≤ 6 em destaque com botão "Registrar retorno", gráfico NPS por mês e por mecânico.

### 3.24 `/relatorios` · Relatórios · Owner, Manager, Finance (financeiro), Sales (Radar)
Seletor de período; cards: Faturamento (barras), OS por status/origem, Tempo por etapa, Aprovação de orçamentos, Produtividade por mecânico (tabela), Clientes (ticket, recorrência), Catálogo (top), Funil do Radar, Financeiro, Estoque; cada card com "Exportar CSV". 390: cards empilhados com gráficos simples. (Sub-rota `/relatorios/resumos` P2.)

### 3.25 `/equipe` · Equipe · Owner, Manager
Lista (nome, papel, estado ativo/convidado, telefone, especialidades); "Convidar" (slideout: nome, e-mail, telefone, papel) → link para copiar/WhatsApp; editar; ativar/desativar; "Reatribuir OS do dia" (modal de → para).

### 3.26 `/mensagens` · Mensagens · Owner, Manager, Receptionist (modelos/fila), Sales (fila)
Abas **Modelos** (eventos agrupados Cliente/Equipe/Resumos/Integrações; editor por canal com variáveis clicáveis, `MessagePreview` em balão, "Restaurar padrão", "Enviar teste para mim"), **Regras** (O/G: tabela evento × ligado × canais × papéis × janela × dedupe; edição em slideout), **Fila** (tabela/cards de `OutboxMessage` com status, motivo de supressão, tentativas, erro, "Reenviar"/"Cancelar"; contadores no topo; filtros), **Configuração** (janelas, teto semanal de marketing, grupo). 390: `MobileList`; editor em tela cheia.

### 3.27 `/notificacoes` · Notificações · todos
Lista do sino (não lidas primeiro, agrupadas por dia, ícone por severidade, deep link), "Marcar todas como lidas", filtro por tipo (`Select` alimentado por `tipos[]` de `GET /api/notificacoes` → `?eventKey=`). Popover do sino no desktop com as 8 últimas.

### 3.28 `/integracoes` · Integrações · Owner, Manager
Grade de cards (1 col < md, 2 ≥ md, 3 ≥ xl): **WhatsApp (uazapi)** — servidor, token (final4, substituir), sessão com cor e "Atualizar", número pareado, grupo padrão ("Listar grupos"), janelas, delay, URL do webhook (copiar), "Testar envio" (número + texto), aviso fixo sobre chip dedicado e token de instância · **IA (KyLLM)** — URL, chave (selo teste/produção), modelo padrão/avançado, toggles por uso, "Testar" (latência/tokens), uso 7/30 dias, aviso 402 · **Consulta de placa** — provedor, credenciais, "Testar com placa" (resultado normalizado) · **FIPE** — status/cache/mês, token opcional, "Limpar cache" · **Imagens e logos** — on/off Wikipedia, idiomas, cache, "Testar com marca/modelo", "Limpar cache" · **PIX** — chave, recebedor, cidade, prévia do QR · **Armazenamento** — Local/S3, bucket, chaves · **E-mail (SMTP)** (P2) · **Nota fiscal** ("em breve", explica os campos manuais) · **Webhooks de saída** (P2) · **Web Push** (P2). Cada card: selo de estado, última verificação, "Configurar" (slideout com Salvar/Testar sticky), segredos com olho só para o que está sendo digitado. Banner se `Encryption:Key` ausente.

### 3.29 `/configuracoes` · Configurações · Owner, Manager (módulos só Owner)
Abas: **Oficina**, **Módulos** (toggles com explicação do que muda; desligar Estoque com reservas mostra lista), **Atendimento**, **Termos** (editor com variáveis e prévia), **Checklists** (templates e itens, arrastar ordem), **Agenda** (baias, horários, bloqueios recorrentes), **Link de agendamento** (`/configuracoes/link-agendamento`, AGE-06: liga o link público, copia a URL, escolhe serviços, tipos de veículo, antecedência, capacidade por faixa, confirmação automática, exigir placa, recado, tetos antirrobô e para onde vai o aviso — grupo, número avulso e/ou papéis; "Gerar outro link" com confirmação, porque mata o link que já está no Instagram), **Manutenção** (intervalos; alertas de regra com 3+ "não se aplica" de `GET /api/radar/regras/alertas` — destino do deep link de `radar.rule_review`), **Radar**, **Mensagens** e — com o módulo `niveis` ligado — **Níveis** (`/configuracoes/niveis`, NIVEIS.md: a escada do cliente, a marca **Cliente+** em bloco próprio e separado, os níveis da equipe, e o botão **Simular** que mostra quantos clientes mudariam de degrau ANTES de salvar). 390: abas roláveis, salvar sticky.

### 3.30 `/auditoria` · Auditoria · Owner, Manager
Tabela com filtros (entidade, ação, ator, período, só destaques), detalhe em slideout com diff antes/depois, CSV.

### 3.31 `/perfil` · Perfil · todos
Nome, avatar, telefone, senha, tema e densidade (`preferencias` → `AppUser.PreferencesJson`; tema também aplicado localmente pelo ThemeProvider), notificar por WhatsApp; (P2) preferências por evento.

### 3.32 Públicas (sem login; mobile-first; funcionam no WebView do WhatsApp; nome e logo da oficina no topo)
- **`/p/os/:token` · Acompanhamento** — `StatusStepper` vertical simplificado (Recebido → Em diagnóstico → Orçamento → Aprovado → Em execução → Pronto → Entregue; Aguardando peças como nota), previsão, veículo, fotos visíveis (galeria scroll-snap + lightbox), itens aprovados, botão "Ver e aprovar orçamento" quando houver, termo/aceite, garantias, "Atualizar km" (input), "Imprimir", **Falar com a oficina** (wa.me), "Não quero receber mensagens" (→ opt-out). **Seção "Assinar termo de entrega"** (aparece quando `entrega.aguardandoAssinatura=true`; `GET /api/public/os/{token}/entrega`): termo renderizado, itens executados, garantias que serão geradas, km de saída, "Seu nome" pré-preenchido, `SignaturePad` (paisagem sugerida), checkbox "Li e aceito o termo de entrega", botão **Assinar** → `POST /api/public/os/{token}/entrega/aceite`; depois mostra "Termo assinado em {data} — a oficina vai concluir a entrega". Estados: inválido (genérico), expirado (nome da oficina + telefone), cancelado, `entrega_ja_assinada` (leitura).
- **`/p/os/:token/orcamento` · Aprovação** — veículo, fotos do diagnóstico, grupos **Recomendado agora** (Segurança com selo vermelho + Recomendado) e **Pode esperar**, cada item com checkbox 44 px marcado, descrição, explicação, valor, fotos; total ao vivo em `TotalsBar` sticky; sinal (PIX: QR `pixQrSvg` + copia-e-cola `pixCopiaECola` de `sinal`) quando exigido; "Seu nome" pré-preenchido; checkbox "Li e autorizo os itens selecionados"; desmarcar item de segurança abre confirmação "Entendo que este item é de segurança"; botões **Aprovar selecionados (R$ X)**, **Recusar tudo** (chips de motivo obrigatórios — "Achei caro" `TooExpensive`, "Vou pensar" `WillThink`, "Vou fazer em outro lugar" `Elsewhere`, "Outro" `Other` + texto opcional → `motivoRecusaTotal`/`observacaoRecusa`), **Falar com a oficina**. Round pendente mostra só os novos itens com contexto. Estados: expirado ("Pedir orçamento atualizado"), já respondido (leitura), cancelado, inválido; estimativa com faixa "Estimativa sujeita à avaliação do veículo".
- **`/p/agendar/:token` · Agendar (AGE-06)** — a página que a oficina divulga. Topo com nome, logo, endereço e horário de funcionamento (tudo no fuso **dela**, pré-renderizado pelo servidor — o celular do cliente pode estar em outro fuso). Passos num scroll só, sem wizard: **serviço** (cartões com nome e duração, só os liberados; múltipla escolha até o limite), **tipo de veículo** (chips; a oficina escolhe se oferece moto), **dia** (faixa de dias com os fechados esmaecidos) e **horário** (chips só das faixas LIVRES — a resposta nunca diz quantos agendamentos existem nem de quem são), depois **nome + WhatsApp**, placa (quando a oficina exige) ou descrição livre do veículo ("Gol prata 2014"), observação opcional. Campo-armadilha `site` invisível para robô. Confirmação final mostra dia, hora, **protocolo** curto para citar no WhatsApp, e se o horário já está confirmado ou aguardando a recepção, com botão **Falar com a oficina** (wa.me). Estados: faixa que lotou no caminho (recarrega os horários e explica, em vez de erro seco), teto de pedidos (`muitos_pedidos`), link desligado ou inválido (mensagem genérica + telefone da oficina: a página não revela se a oficina existe).
- **`/p/pesquisa/:token` · Pesquisa** — "De 0 a 10, quanto você recomendaria a {oficina}?" em botões grandes (2 linhas), comentário opcional, Enviar; agradecimento com link do Google quando ≥ 9 e configurado; respondida → leitura.
- **`/p/optout/:token` · Preferências de mensagens** (módulo `clientes`, Onda 1; `API.md` §4.1) — toggles "Lembretes e sugestões de manutenção" (marketing) e "Avisos sobre meu serviço" (transacional, com aviso de que são necessários), Salvar, confirmação.

### 3.34 `/tecnico` · Biblioteca técnica · todos (guardar link: Owner, Manager, Receptionist, Mechanic) — `API.md` §26

Acervo de LINKS da oficina (nada hospedado, TEC-01): lista com filtro por marca, modelo, tipo e sistema, aba de arquivados, e o formulário de criar/editar com o recorte (marca, família, faixa de ano, categoria, sistema). Ordem é **mais usados primeiro** — o link bom sobe sozinho. Em 390 px a lista vira cartões; os `Select` de tipo/sistema/marca vêm preenchidos com o que EXISTE no acervo, não com a lista inteira de possibilidades.

**`ManuaisSheet` · gaveta "Manuais e diagramas"** — é por onde o módulo é usado de verdade, e abre do **cabeçalho da OS** e da **ficha do veículo** (TEC-06), porque é lá que o mecânico está quando precisa do diagrama. Mostra, em ordem: as **buscas prontas** do veículo da tela (um toque cada: diagrama e vista explodida vão para a aba de IMAGENS do buscador, vídeo vai para o YouTube), o seletor de sistema (12 + "Outro", com "+N mais" em vez de fila rolável), os links salvos que servem àquele veículo, e o formulário de colar um link novo. Veículo sem nenhum dado não oferece busca (TEC-03) — mostra o telefone da oficina e nada mais.

### 3.33 Sem acesso / não encontrado
`/sem-acesso` ("Você não tem acesso a esta área · Voltar ao início") e 404 amigável com busca.

## 4. Componentes novos (além do Indiko) — `src/components/shared` (genéricos) e `src/components/features/<modulo>`
Genéricos: `PlateInput`, `PlateBadge` (estilo Mercosul azul/branco ou antiga cinza), `BrandLogo`, `VehiclePreview`, `VehicleCard` (compacto/completo), `VehicleComboBox` (FIPE encadeado), `PhoneInput`, `CustomerLookup`, `MoneyInput`, `KmInput`, `PercentInput`, `QuantityStepper`, `StatusBadge` (mapa de cor por status), `StatusStepper`, `Kanban` (+DnD), `Timeline`, `PhotoGrid` + `CameraCapture` + `PhotoLightbox`, `SignaturePad`, `ChecklistForm` + `TriStateControl`, `DamageMap`, `CatalogSearch`, `QuoteTable`/`LineItem`, `TotalsBar`, `BottomTabBar`, `MobileHeader`, `MoreSheet`, `BottomSheet`, `CommandPalette`, `FullscreenWizard` (`StepHeader`, `StepFooter`), `ChipGroup`, `DateChips`, `EmptyState`, `ErrorState`, `SkeletonCard`/`SkeletonList`, `MessagePreview` (balão WhatsApp com contador; fundação), `WhatsAppStatusDot` (módulo `integracoes`), `SendMessageSheet` (módulo `mensagens`; usado pela OS e pela ficha do cliente), `Stopwatch`, `FilterBar`, `KpiStrip`, `RoleGate`, `OfflineBanner`, `PrintLayout`, `ConsentToggle`, `AcceptanceSummary`, `PixCode`.
Radar: `ReelsDeck`, `RadarCard`, `EvidenceChip`, `MatchSheet`, `RadarSidePanel`, `RadarListMode`.
Testes vitest: máscaras (`plate.ts`, `phone.ts`, `money.ts`, `km.ts`, `document.ts`), `labels.ts` completo, `permissions.ts`.

## 5. Radar — interação detalhada

### 5.1 Layout
- **Mobile**: rota tela cheia `h-dvh` sem header nem barra inferior. `ReelsDeck`: `snap-y snap-mandatory overflow-y-scroll overscroll-behavior-contain`, cada `RadarCard` `snap-start h-dvh`. Topo com gradiente: X (44 px) à esquerda, contador "3 de 24 · 2 matches hoje" à direita, chip "Ver como lista". Banner fino quando WhatsApp desconectado ou IA indisponível (não bloqueia).
- **Desktop (≥ lg)**: AppLayout com palco escuro; deck 480 px ao centro (card 9:16, máx. 85 vh, `rounded-2xl`, sombra); **painel lateral 380 px** à direita com abas Veículo | Histórico (últimas 5 OS) | Evidências (lista completa com origem) e, no Match, a prévia dentro do painel; painel esquerdo fino com filtros (prioridade → `?prioridade=`, tipo de sinal → `?sinal=` de `GET /api/radar/fila`; o filtro por mecânico sai — a sugestão não tem mecânico) e "restantes hoje"; rodapé com legenda de atalhos e "Ver como lista".

### 5.2 Anatomia do card
Metade superior: imagem do modelo (720 px no mobile) com gradiente para o fundo; `BrandLogo` em chip no canto superior esquerdo; `PlateBadge` no superior direito; chip de prioridade (Crítica vermelho / Alta laranja / Média amarelo / Baixa cinza) no canto inferior da imagem. Corpo: **headline** (`text-xl semibold`, ex.: "Civic 2008 de Sidney: hora do óleo e sem registro da correia de acessórios"), linha "Civic 2008 · ABC-1D23 · cerca de 148 mil km · última visita há 9 meses" (`text-sm tertiary`), **body** (2–3 frases para o mecânico, "ver mais"), **EvidenceChips** roláveis (até 4, cor pela faixa; toque abre `BottomSheet` com origem: "Última troca de óleo — OS #1180, 20/11/2025, 137.800 km, registrado por Ana" + "Abrir OS"); chip discreto "Sugestão automática" quando `iaFallback`; selo "sem autorização para WhatsApp" quando `enviavel=false`. Toque na imagem abre galeria/histórico do veículo.
Rodapé fixo acima da safe-area: **Pular** (secundário, 56 px, à esquerda) · **Match** (primário `bg-brand-solid`, 64 px, ícone coração-com-chave, à direita; vira **Registrar contato** quando não enviável) · linha de ações pequenas: Adiar (7/30/90), Não se aplica, Ver veículo.

### 5.3 Gestos e teclado
- Swipe vertical nativo (rolagem com snap); **sem swipe horizontal** (evita envio acidental com a mão suja). Rolar para o próximo não pula (só registra exibição); pular é explícito.
- Teclado desktop: `↓`/`J` próximo · `↑`/`K` anterior · `Enter`/`M` Match · `S` Pular · `A` Adiar (abre 7/30/90) · `X` Não se aplica · `E` foca a mensagem · `Ctrl Enter` envia · `Esc` fecha prévia/sai · `?` legenda. Roda do mouse rola um card por vez.
- `prefers-reduced-motion`: sem animações, snap vira rolagem comum com botões Próximo/Anterior.
- Pré-carrega 3 cards e as imagens seguintes; exibição é reportada em lote (`/exibida`).

### 5.4 Match (passo a passo)
1. Toque/`M` → verificação local (enviável? instância conectada? cache 60 s) → `GET /previa`.
2. `MatchSheet` (BottomSheet 85 % no mobile; painel lateral no desktop): destinatário (avatar com iniciais, nome, telefone mascarado/completo conforme flag, selo WhatsApp), `MessagePreview` em balão com textarea editável (variáveis resolvidas, contador /1000, rodapé de opt-out fixo não editável), botões **Regenerar** (IA-R2, spinner no botão, texto anterior preservado em falha) e **Usar modelo** (lista `modelos[]` devolvida por `GET /previa` — templates do evento `radar.matched` já resolvidos; não exige `mensagens.templates`), itens sugeridos marcáveis (com preço), `Select` **Abrir OS em Contato para** (Recepção | Comercial; padrão da configuração) e responsável opcional, toggle "Agendar já" (data/hora → `agendamento` no `POST /match`: cria o `Appointment` vinculado à mesma OS, T01→T04 na mesma transação — mesma regra do `osId` de `POST /api/agenda`), aviso "fora da janela: sai às 08:00" quando aplicável. Botão sticky **Enviar e abrir OS**.
3. `POST /match` otimista: card entra em estado "enviando"; sucesso → animação curta (coração-chave pulsa; nada em reduced-motion), texto "Enviado para Sidney · OS #1234 em Contato", toast com "Abrir OS", deck avança em 600 ms; erro → card volta, toast "Tentar de novo", texto editado preservado; `sugestao_invalida` (OS aberta) → botão "Abrir OS #1240".
4. Não enviável: sheet "Registrar contato" com **Ligar agora** (`tel:`), **Copiar mensagem**, **Abrir OS em Contato sem enviar** (cria OS com nota "Ligar para o cliente"). WhatsApp desconectado: Match segue, mensagem fica na fila (aviso no sheet).

### 5.5 Pular / Adiar / Não se aplica / Desfazer
- Pular: oculta para este usuário (sugestão continua para os outros), avança; toast "Pulado · Desfazer" 5 s.
- Adiar: sheet 7 / 30 (padrão) / 90 dias → `Snoozed`; toast com Desfazer.
- Não se aplica: sheet com motivo obrigatório: "Já fez em outro lugar" (abre mini-form por sinal: data aproximada e km → registros declarados), "Vendeu o carro", "Dado errado" (abre a ficha do veículo em nova aba/sheet), "Cliente pediu para não receber", "Outro"; toast com Desfazer.

### 5.6 Estados
- Carregando: `SkeletonCard` no formato do card (imagem, 3 linhas, 2 chips, 2 botões).
- First-run (sem veículos com histórico): ilustração + "O Radar aprende com o histórico da oficina" + CTAs "Nova entrada" e "Importar planilha".
- Fila esgotada: "Você viu tudo por hoje · próxima fila às 03:00" + "Gerar mais sugestões agora" (O/G, mostra uso de IA e restante 3×/dia) + "Ver as que pulei" (`GET /api/radar/fila?incluirPuladas=true`).
- Erro: card "Não deu para carregar o Radar · Tentar de novo".
- IA indisponível: cards normais com chip "Sugestão automática" e banner discreto; nunca bloqueia.
- WhatsApp desconectado: banner com link para Integrações (O/G); Match continua.
- Offline: toast; deck continua com os cards carregados; ações entram em fila otimista.

### 5.7 Modo lista
Botão "Ver como lista" troca o deck por lista vertical de cards compactos com as mesmas ações (para leitores de tela, quem enjoa com movimento e para o dono revisar várias). Preferência em localStorage.
