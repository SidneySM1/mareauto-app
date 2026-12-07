# Maré Auto · Níveis de cliente, marca Cliente+ (VIP) e níveis da equipe

> Módulo `niveis`, opcional (flag `TiersEnabled`), previsto para o **fim da construção** (Onda 3) porque depende de quase todos os outros: só faz sentido quando já existem ordens de serviço entregues, apontamento de tempo, garantia acionada, NPS e plano preventivo.
> Pedido do dono em 06/12/2026: "nível de cliente e nível de funcionários, esquema cliente +".

---

## 0. A ideia, e por que ela cabe neste sistema

Programa de fidelidade de oficina costuma ser cartão carimbado: alguém decide na hora quem é "bom cliente" e dá desconto no olho. Aqui não precisa ser assim, porque o sistema **já mede** o que define um bom cliente: quantas ordens entregou, quanto gastou, há quanto tempo é da casa, quantos veículos tem, se segue o plano preventivo e que nota deu na pesquisa. O nível é a leitura desses dados, calculada sozinha, e não um favor.

O mesmo vale para a equipe: o sistema já sabe quanto tempo cada mecânico apontou, quantas ordens concluiu, quantas voltaram em garantia e que nota o cliente deu. O nível transforma isso em algo que a pessoa enxerga e que muda coisas concretas (comissão, autonomia, que serviço ela pega), em vez de ficar só na cabeça do dono.

Os dois lados são **opcionais** e nascem desligados. Oficina que não quiser nunca vê a palavra "nível".

---

## 1. Nível do cliente (a escada)

### 1.1 Entidades

| Entidade | Campos principais |
|---|---|
| `CustomerTier` | `TenantId`, `Name` (livre: "Prata", "Ouro"…; "Cliente+" NÃO é degrau — ver §2), `Order` (1 = base), `Color`, `IsDefault`, `RulesJson`, `BenefitsJson`, `IsActive` |
| `CustomerTierHistory` | `CustomerId`, `FromTierId?`, `ToTierId`, `Reason` (texto gerado: "4 serviços em 12 meses"), `Automatic` (bool), `ActorId?`, `ChangedAt` |
| `CustomerTierState` | 1:1 com o cliente — `CustomerId`, `TierId`, `ManualTierId?`, `ManualUntil?`, `Score`, as métricas congeladas do último cálculo, `CalculatedAt` |

`CustomerTierState` é entidade própria em vez de colunas novas em `Customer`: `Customer` é do módulo `clientes` e as regras de propriedade proíbem o módulo `niveis` de editá-lo.

### 1.2 Métricas (janela móvel de 12 meses, recalculada todo dia)

Todas saem de dados que já existem:

| Métrica | De onde vem |
|---|---|
| `ValorGasto12m` | ordens entregues (`financeiro` quando ligado; senão o total da OS) |
| `Servicos12m` | ordens entregues |
| `TempoDeCasaMeses` | primeira ordem entregue |
| `VeiculosAtivos` | `vehicles` do cliente com status ativo |
| `AderenciaPreventiva` | % dos itens do plano em dia (`maintenance_plans`) — é o mesmo sinal que o Radar usa |
| `NpsMedio` | `satisfaction_surveys` das ordens dele |
| `IndicacoesConvertidas` | clientes com `referred_by_customer_id` apontando para ele e com ao menos uma ordem entregue (a coluna já existe) |
| `Inadimplente` | contas a receber vencidas (`financeiro`); sem o módulo, sempre falso |

### 1.3 Níveis padrão (semeados, todos editáveis)

| Ordem | Nome | Regra padrão | Cor |
|---|---|---|---|
| 1 | Cliente | todo mundo | cinza |
| 2 | Cliente Prata | 3 serviços em 12 meses **ou** gasto ≥ R$ 2.000 em 12 meses; e não inadimplente | cinza-azulado |
| 3 | Cliente Ouro | 6 serviços em 12 meses, 2+ veículos ativos ou aderência ≥ 70%, NPS ≥ 9; e não inadimplente | âmbar |

A oficina muda nome, cor, quantidade de níveis e cada número. Regras em `RulesJson` com um avaliador simples (campo, operador, valor, e/ou), sem linguagem de script.

**Queda de nível** é amortecida: só cai depois de 60 dias fora da regra (`TierGraceDays`), para quem passou um mês sem vir não perder o selo no dia seguinte.

**Override manual**: dono ou gerente fixa um nível com validade (`ManualUntil`) e motivo obrigatório, que fica no histórico. Serve para o cliente antigo que todo mundo conhece e que a conta ainda não alcançou.

### 1.4 Benefícios (cada um liga ou desliga por nível)

| Benefício | Onde age |
|---|---|
| Desconto automático | o orçamento sugere o percentual do nível; o desconto manual do cliente continua valendo e o maior vence |
| Prioridade na agenda | encaixe e lista de espera ordenam pelo nível antes da ordem de chegada |
| Garantia estendida | soma dias/km à garantia padrão do item na entrega |
| Cortesias | lista de texto livre que aparece no check-in para a recepção oferecer (leva-e-traz, lavagem, café) |
| Peso no Radar | sugestão de cliente de nível alto sobe na fila e pode usar modelo de mensagem próprio |
| Aviso de subida | mensagem ao cliente quando sobe de nível — **só com consentimento de marketing**, porque é mensagem de relacionamento, não transacional |

### 1.5 Onde aparece

Selo (nome + cor) na ficha do cliente, no cabeçalho da ordem de serviço, no card do Radar, no resultado da busca e no card do cliente. Nunca aparece nas páginas públicas que o cliente abre: nível é leitura interna, e cliente descobrir que é "nível 1" não ajuda ninguém. A única comunicação ao cliente é a subida de nível, e é comemorativa.

Telas próprias: Configurações › Níveis (editar regras, benefícios e simular quantos clientes cairiam em cada nível antes de salvar) e um relatório de distribuição com migração entre níveis no período.

### 1.6 Eventos

`customer.tier_up` (interno + opcional ao cliente) e `customer.tier_down` (**só interno**, nunca ao cliente).

---

## 2. Cliente+ (VIP) — SEPARADO do nível

> Mudança pedida pelo dono em 07/12/2026: *"quero níveis para a equipe e para os clientes, mas o Cliente+ é meio que um VIP, separado do client level"*. Antes desta decisão, "Cliente+" era o degrau 2 da escada. Não é mais.

### 2.1 Por que separar

Nível é **histórico**: sai da conta de quantas ordens o cliente entregou, quanto gastou, quanto tempo é de casa. VIP é **relação**: o amigo do dono, a frota que traz oito carros, o cara que indicou meia oficina, o vizinho que paga à vista sem reclamar. Misturar os dois na mesma escada obriga uma ordenação falsa — o melhor amigo do dono, cliente novo, teria que "merecer" o degrau 2 para ser tratado como VIP, e o cliente de dez anos que sumiu continuaria VIP por inércia.

A escada em si (§1.3) perde o degrau "Cliente+" e vira Cliente → Prata → Ouro. Separados, degrau e VIP ficam como são na vida da oficina: **as duas marcas convivem**. Dá para ser `Cliente` e Cliente+, `Cliente Ouro` e Cliente+, ou `Cliente Ouro` sem ser Cliente+. São dois selos independentes, lado a lado.

### 2.2 Entidade própria, uma linha por oficina

`CustomerVipSettings` (singleton por tenant, como `PublicBookingSettings`), e **não** uma linha de `CustomerTier` com um discriminador: VIP é uma marca única, com condição própria e benefícios próprios, e a tela precisa de um lugar óbvio para "qual é a condição para ser Cliente+".

| Campo | Para quê |
|---|---|
| `Enabled` | Liga a marca. Desligada, a oficina nunca vê a palavra |
| `Name` / `Color` | "Cliente+" por padrão, editável ("VIP", "Parceiro", "Cliente Especial") |
| `AutomaticEnabled` | **Nasce `false`**: por padrão VIP é só na mão. É o que o dono descreveu — relação, não conta |
| `RulesJson` | A condição, quando o automático estiver ligado. Mesmo avaliador da escada (campo, operador, valor, e/ou), mesmas métricas |
| `BenefitsJson` | Benefícios próprios, independentes do degrau |
| `GraceDays` | Carência para perder a marca automática (60 dias, como a escada) |
| `AnnounceToCustomer` | Avisar o cliente quando ganha a marca — só com consentimento de marketing |

Estado no `CustomerTierState` (já é 1:1 com o cliente): `IsVip`, `VipSince`, `VipManual`, `VipUntil?`, `VipReason`.

### 2.3 Manual ganha do automático, sempre

- **Marcar na mão** (dono ou gerente): motivo obrigatório, validade opcional. Fica no histórico e na auditoria.
- **Marca manual nunca é removida pelo worker** — nem quando a condição automática deixa de bater. Só sai na mão, ou quando a validade vence.
- **Desmarcar na mão** um cliente que o automático marcaria: fica desmarcado até alguém reverter (`VipManual` guarda a decisão humana, não só a marca).

Isso existe porque o caso que motivou a separação é humano: quem o dono decidiu que é VIP não pode perder a marca porque passou três meses sem quebrar o carro.

### 2.4 Benefícios de duas fontes: vale o melhor

Com degrau e VIP concedendo benefícios ao mesmo tempo, a regra é **o melhor dos dois, benefício por benefício** — nunca a soma:

| Benefício | Resolução |
|---|---|
| Desconto automático | o maior percentual (e o desconto manual da OS continua valendo, maior ainda vence) |
| Prioridade na agenda | a mais alta |
| Garantia estendida | o maior acréscimo de dias e o maior de km, cada um por si |
| Cortesias | união das duas listas, sem repetir |
| Peso no Radar | o maior |

Somar daria desconto de 25% para quem é Ouro e Cliente+ sem ninguém ter decidido isso. A tela mostra, na ficha do cliente, de qual fonte veio cada benefício efetivo.

### 2.5 Dois selos, lado a lado

O selo do degrau e o selo de Cliente+ aparecem juntos (ficha do cliente, cabeçalho da OS, card do Radar, resultado da busca, card do cliente). O de VIP é visualmente distinto — não é "um degrau acima", é outra coisa. Nenhum dos dois aparece nas páginas públicas.

### 2.6 Eventos

`customer.vip_granted` (interno; ao cliente só com `AnnounceToCustomer` e consentimento de marketing) e `customer.vip_removed` (**só interno**, nunca ao cliente — perder a marca não é notícia que se dá).

---

## 3. Nível da equipe

### 3.1 Entidades

| Entidade | Campos principais |
|---|---|
| `TeamLevel` | `TenantId`, `Name` ("Auxiliar", "Mecânico II", "Especialista"), `Order`, `Color`, `RequirementsJson`, `EffectsJson`, `IsActive` |
| `TeamMemberProfile` | 1:1 com o usuário — `UserId`, `TeamLevelId`, `Points`, `LevelSince`, `Notes`, métricas congeladas, `CalculatedAt` |
| `TeamLevelHistory` | `UserId`, `FromLevelId?`, `ToLevelId`, `Reason`, `Automatic`, `ActorId?`, `ChangedAt` |

`TeamMemberProfile` existe em vez de uma coluna em `AppUser` porque `AppUser` é da fundação.

### 3.2 Métricas (janela de 90 dias) — só o que a pessoa controla

| Métrica | De onde vem | Observação |
|---|---|---|
| Ordens concluídas | ordens em que foi o mecânico responsável | |
| Aderência ao tempo padrão | `work_logs` contra o tempo do catálogo | Faixa saudável, **não "quanto menor, melhor"**: premiar velocidade pura incentiva serviço mal feito |
| Retorno em garantia | garantias acionadas nas ordens dele | Indicador invertido |
| Checklists completos | `checklist_results` | |
| NPS das ordens dele | `satisfaction_surveys` | Só quando há resposta |
| Prazo cumprido | `promised_at` contra a entrega | **Descontando** o tempo em "aguardando peças", que não é culpa dele |

Peça que atrasou, cliente que sumiu e orçamento recusado **não entram**: medir o que a pessoa não controla transforma o nível em sorteio e destrói a confiança no número.

### 3.3 Efeitos do nível

- **Comissão**: percentual por nível (quando o módulo financeiro está ligado), somando ao percentual do serviço.
- **Sugestão de atribuição**: ao distribuir a ordem, o sistema sugere quem tem a especialidade e o nível compatíveis com os itens.
- **Autonomia**: por nível, o limite de desconto que pode dar e se pode marcar "Pronto" sem conferência de outra pessoa.
- **Selo** no perfil, no card do pátio e na linha do tempo da ordem.

### 3.4 Privacidade e justiça

Por padrão, **só dono e gerente** veem os números de outra pessoa; cada um sempre vê os próprios, com a conta aberta de como o número saiu. O mural com ranking visível a todos é opt-in da oficina (`TeamRankingPublic`, desligado), porque ranking exposto costuma render mais atrito do que melhoria. Mudança de nível é sempre auditada, e a queda exige confirmação de uma pessoa: o worker sugere, o gerente aplica.

---

## 4. Encaixe no sistema

- **Módulo**: `niveis`, flag `TiersEnabled` (desligado por padrão), com `CustomerTiersEnabled` e `TeamLevelsEnabled` separados — dá para usar só o lado do cliente. A marca Cliente+ tem a chave dela em `CustomerVipSettings.Enabled`, dentro do lado do cliente: oficina que quer só o VIP, sem escada, liga `CustomerTiersEnabled` e deixa a escada com um degrau.
- **Depende de**: `clientes`, `os`, `manutencao`, `pesquisa`, `garantia`, `execucao`, `financeiro` (opcional), `catalogo`.
- **Consumido por**: `orcamento` (desconto), `agenda` (prioridade), `radar` (peso e modelo de mensagem), `financeiro` (comissão), `relatorios` (distribuição e migração).
- **Worker**: `TiersWorker` diário (junto do recálculo do plano preventivo, às 02:00), idempotente, com recálculo manual sob demanda.
- **Acoplamento**: módulos que consomem leem portas só de leitura — `ITierReader` (degrau do cliente, É VIP, benefícios efetivos já resolvidos pelo melhor-dos-dois) e `ITeamLevelReader` (nível do usuário e efeitos) com implementação padrão neutra, para que tudo continue funcionando com o módulo desligado — o mesmo padrão de porta que `agenda` e `pesquisa` usam para falar com `os`.

---

## 5. Decisões registradas

1. **Nível é calculado, não digitado** — com override manual auditado e com validade, para o caso humano que a conta não pega.
2. **Entidades próprias em vez de colunas em `Customer` e `AppUser`**, porque essas entidades pertencem a outros módulos.
3. **Queda com carência de 60 dias** e, no caso da equipe, com confirmação humana.
4. **Nada de nível nas páginas públicas**; ao cliente, só a subida, e só com consentimento de marketing.
5. **Métricas da equipe restritas ao que a pessoa controla**, e aderência ao tempo padrão medida como faixa, não como corrida.
6. **Ranking público é opt-in**, desligado por padrão.
7. **Simulação antes de salvar** a regra: a tela mostra quantos clientes mudariam de nível, para a oficina não descobrir o efeito depois de aplicar.
8. **Cliente+ é marca à parte, não degrau** (07/12/2026, pedido do dono). Nível é histórico; VIP é relação. Convivem no mesmo cliente, cada um com condição e benefícios próprios, e o benefício efetivo é **o melhor dos dois**, nunca a soma.
9. **VIP nasce manual** (`AutomaticEnabled = false`): a condição automática existe e é configurável, mas ligar é decisão do dono — e marca posta na mão nenhum worker tira.
