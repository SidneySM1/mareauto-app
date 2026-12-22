# Maré Auto · Notificações e mensagens

> Catálogo único de eventos, destinatários, canais, janelas, templates pt-BR, regras de dedupe, resumos agendados e o pipeline técnico. Chaves de evento em inglês `entidade.acao` (ex.: `service_order.ready`); rótulos pt-BR em `Rotulos.cs` / `labels.ts`. Semeado em `NotificationRule` + `MessageTemplate` por tenant; editável em **Mensagens**.

## 0. Princípios
1. **Nenhum endpoint fala com a uazapi.** Toda saída passa por `OutboxMessage`; só o `OutboxWorker` envia.
2. **Mensagem ao cliente é transacional ou marketing.** Transacional (execução do serviço) exige consentimento transacional (nasce concedido no cadastro com WhatsApp). Marketing (Radar, preventiva, aniversário) exige opt-in registrado, respeita teto semanal e traz `{{link.optout}}`.
3. **Janela de silêncio** sempre, exceto in-app, e-mail e grupo da oficina.
4. **Nada automático em massa.** Radar envia só após prévia humana; lembretes saem em lote pequeno diário.
5. **Dados mínimos** em grupo (primeiro nome, modelo, placa parcial) e em prompt de IA.

## 1. Canais, destinatários e janelas

| Canal | Destino | Janela | Observação |
|---|---|---|---|
| `InApp` | Usuários ativos dos papéis da regra (+ mecânico/agente da OS quando o evento é da OS) | sempre | Sino; deep link obrigatório |
| `WhatsAppCustomer` | `Customer.Phone` (ou `CustomerContact.ReceivesMessages` em PJ) | `SendWindowStart–End` (08–20); reativa até `ReactiveWindowEnd` (22) | Exige consentimento conforme `IsMarketing` |
| `WhatsAppTeam` | `AppUser.Phone` com `NotifyByWhatsApp` | `TeamWindowStart–End` (07–21) | Preferência por usuário (P2) |
| `WhatsAppGroup` | `NotificationRule.GroupJid` ou grupo padrão da uazapi | sem janela em dia útil; 08–20 fim de semana | Dados minimizados |
| `Email` | Usuário/convidado | sempre | Só com SMTP (P2); fallback: link na tela |

"Reativa" = evento causado por ação do próprio cliente nos últimos 10 min (aprovou, pagou, respondeu). Destinatários por papel: **Recepção** = `Receptionist`; **Comercial** = `Sales`; **Gerente/Dono** = `Manager`,`Owner`; **Fila da OS** = `QueueRole`/`AssignedAgentId` da OS; **Mecânico** = `LeadMechanicId` + executores de itens; **Estoquista → Recepção** = `Roles=[Stock]` com `FallbackRoles=[Receptionist]` (`NotificationRule.FallbackRoles` entra só quando nenhum usuário ativo de `Roles` existe no tenant).

## 2. Variáveis de template
`{{cliente.nome}}` `{{cliente.primeiroNome}}` · `{{veiculo.modelo}}` (família) `{{veiculo.versao}}` `{{veiculo.marca}}` `{{veiculo.ano}}` `{{veiculo.placa}}` (formatada) `{{veiculo.placaParcial}}` `{{veiculo.km}}` · `{{os.numero}}` `{{os.link}}` `{{os.status}}` `{{os.total}}` `{{os.previsao}}` `{{os.queixa}}` `{{os.motivo}}` `{{os.prontoEm}}` `{{os.prazo}}` `{{os.origemRadar}}` (bool; só em bloco condicional) · `{{orcamento.total}}` `{{orcamento.link}}` `{{orcamento.validade}}` `{{orcamento.itens}}` (ORC-11: lista dos itens a decidir, uma por linha, já formatada — vazia quando não há o que decidir, por isso vai dentro de `{{#orcamento.itens}}…{{/orcamento.itens}}`) `{{resumo.motivoAprovacao}}` (ORC-12: por que o APROVO do cliente não valeu sozinho, em frase de ação) `{{orcamento.itensAprovados}}` `{{orcamento.itensTotal}}` `{{orcamento.itemExtra}}` `{{orcamento.itemExtraValor}}` `{{orcamento.motivoRecusa}}` (rótulo pt-BR de `Quote.RejectionReason` — "Achou caro", "Vai pensar", "Vai fazer em outro lugar", "Outro" — seguido de `RejectionNote` quando houver) · `{{os.saldo}}` · `{{agendamento.data}}` `{{agendamento.hora}}` `{{agendamento.servico}}` `{{agendamento.acao}}` `{{agendamento.contato}}` `{{agendamento.telefone}}` `{{agendamento.confirmacao}}` `{{agendamento.pendente}}` (bool; só em bloco condicional) · `{{pagamento.valor}}` `{{pagamento.forma}}` `{{pagamento.pix}}` `{{parcela.valor}}` `{{parcela.vencimento}}` · `{{oficina.nome}}` `{{oficina.telefone}}` `{{oficina.endereco}}` `{{oficina.horario}}` · `{{mecanico.nome}}` `{{usuario.nome}}` `{{papel}}` · `{{peca.nome}}` `{{peca.qtd}}` `{{peca.saldo}}` `{{peca.minimo}}` `{{peca.bloqueante}}` (bool; só em bloco condicional) · `{{manutencao.item}}` `{{manutencao.previsao}}` · `{{garantia.descricao}}` `{{garantia.fim}}` · `{{radar.sugestao}}` `{{radar.sinal}}` · `{{nivel.de}}` `{{nivel.para}}` `{{nivel.cor}}` `{{nivel.motivo}}` `{{vip.nome}}` `{{vip.cor}}` `{{vip.motivo}}` (níveis; as duas cores são hexadecimais e só servem para e-mail) · `{{pesquisa.link}}` `{{pesquisa.nota}}` `{{pesquisa.comentario}}` · `{{convite.link}}` `{{senha.link}}` · `{{integracao.nome}}` `{{integracao.erro}}` `{{fila.pendentes}}` `{{fila.falhas}}` · `{{link.optout}}` `{{link.agenda}}` (link público de agendamento; **vazio quando a oficina não publicou nenhum**, por isso vai dentro de `{{#link.agenda}}…{{/link.agenda}}`) · `{{resumo.*}}` (ver §6). Dinheiro renderiza `R$ 1.289,90`; datas `06/12/2026`; horas `14:30`. Variável desconhecida fica vazia e gera aviso na prévia. **Bloco condicional** `{{#a.b}}…{{/a.b}}`: o miolo é renderizado quando `a.b` é verdadeiro (bool `true`, número ≠ 0, string não vazia, lista não vazia); sem aninhamento; bloco de variável desconhecida é removido e gera aviso. Escape: texto do cliente nunca é interpretado como variável nem como bloco.

## 3. Catálogo de eventos (roteamento padrão)

Legenda: canais `IA` in-app · `WC` WhatsApp cliente · `WT` WhatsApp equipe · `WG` grupo · `EM` e-mail. Janela `C` cliente · `C+` cliente reativa · `T` equipe · `–` sem janela. Dedupe em minutos por `DedupeKey` (`1×/…` = `DedupeWindowMinutes=null`, janela infinita por entidade); `coal.` = coalescência por OS (30 min). Sev. `I/W/C`. "Estoquista (fallback Recepção)" = `Roles=[Stock]`, `FallbackRoles=[Receptionist]`.

| Chave | Disparo | Destinatários | Canais | Janela | Dedupe | Mkt | Sev |
|---|---|---|---|---|---|---|---|
| `service_order.contact_opened` | T01 (OS em Contato) | Fila (Recepção/Comercial), agente | IA, WT | T | 5 | — | I |
| `service_order.checked_in` | T03/T05/T07 | Cliente; mecânico atribuído; grupo | WC, IA, WG | C | 1440/OS | — | I |
| `service_order.checkin_photos` | Check-in com ≥ 1 foto (P1) | Cliente | WC (mídia) | C | 1×/OS | — | I |
| `service_order.assigned` | Atribuir/trocar mecânico | Mecânico, auxiliar | IA, WT | T | 5 | — | I |
| `service_order.diagnosis_done` | Diagnóstico salvo / T13 | Recepção, Comercial | IA | – | 5 | — | I |
| `quote.sent` | T11/T13/T16 | Cliente; Recepção | WC, IA | C (sempre sai, sem coal.) | 60/versão | — | I |
| `quote.reminder` | `QuoteReminderHours` sem resposta | Cliente; Comercial | WC, IA | C | 1×/quote | — | I |
| `quote.approved` | T15 total | Cliente; mecânico; Recepção; grupo | WC (C+), IA, WT, WG | C+ | 1×/quote | — | I |
| `quote.partially_approved` | T15 parcial | Mecânico; Recepção; Comercial | IA, WG | – | 1×/quote | — | I |
| `quote.rejected` | Recusa total | Comercial; Recepção; Gerente/Dono | IA, WG | – | 1×/quote | — | W |
| `quote.expired` | Worker `ValidUntil` | Recepção; Comercial | IA | – | 1×/quote | — | W |
| `quote.additional_pending` | Round+1 criado | Recepção; Comercial | IA | – | 5 | — | I |
| `quote.additional_authorization` | Round enviado | Cliente | WC | C | 1×/round | — | I |
| `quote.update_requested` | Cliente pediu atualização (público) | Recepção | IA | – | 60 | — | I |
| `service_order.in_progress` | T19 | Cliente | WC | C, coal. | 1×/OS | — | I |
| `service_order.waiting_parts` | T20/T22 | Cliente; Estoquista (fallback Recepção); Recepção | WC, IA | C | 1440 | — | I |
| `service_order.parts_requested` | `PartRequest` criado | Estoquista (fallback Recepção) | IA, WT | T | 5 | — | I (W se Blocking) |
| `service_order.parts_received` | `PartRequest` Delivered / T25 | Mecânico; auxiliar; Recepção | IA, WT | T | 5 | — | I |
| `service_order.eta_changed` | Prazo alterado | Cliente; Recepção | WC, IA | C, coal. | 60 | — | I |
| `service_order.ready` | T23/T17 | Cliente; Recepção; grupo | WC, IA, WG | C (sempre sai) | 1×/OS | — | I |
| `service_order.ready_not_collected` | 24 h in-app; 48 h WC e a cada 3 dias (máx. 3) | Recepção; Cliente | IA, WC | C | 4320 | — | W |
| `service_order.delivered` | T26 | Cliente; Financeiro (se saldo); grupo | WC (C+), IA, WG | C+ | 1×/OS | — | I |
| `service_order.cancelled` | T06/T08/T12/T14/T18/T21/T24/T25b | Cliente (se já tinha check-in/orçamento); mecânico; Recepção; grupo | WC, IA, WG | C | 1×/OS | — | I |
| `service_order.promised_at_overdue` | Prazo vencido + tolerância | Gerente/Dono; mecânico; Recepção | IA, WT | T | 1×/OS | — | W |
| `service_order.stale` | 09:00, > `StaleOsHours` sem mudança (P1) | Gerente/Dono; mecânico | IA (agregado) | – | 1440 | — | W |
| `service_order.reopened` | T28/T29 | Gerente/Dono; mecânico; Recepção | IA | – | 5 | — | W |
| `service_order.manual_message` | Mensagem avulsa | Cliente | WC | C | 0 | — | I |
| `appointment.created` | Agendamento criado | Cliente; Recepção; mecânico | WC, IA | C | 1×/agend. | — | I |
| `appointment.reminder_24h` | 24 h antes | Cliente | WC | C | 1×/agend. | — | I |
| `appointment.confirmed` | Confirmação | Recepção | IA | – | 1×/agend. | — | I |
| `appointment.rescheduled_or_cancelled` | Remarcado/cancelado | Cliente; mecânico; Recepção | WC, IA | C | 60 | — | I |
| `appointment.no_show` | Não compareceu | Recepção | IA | – | 1×/agend. | — | W |
| `appointment.public_requested` | Pedido pelo link público (AGE-06) | Recepção (fallback Gerente); grupo; número avulso configurado | IA, WT, WG | – | — | — | W |
| `team.daily_agenda` | 07:30 (P1) | Recepção; mecânicos; auxiliares; grupo | IA, WG | – | 1×/dia | — | I |
| `payment.received` | Pagamento registrado | Cliente; Financeiro | WC (C+), IA | C+ | 0 | — | I |
| `payment.pending` | Entrega com "Pagar depois" | Cliente; Financeiro | WC, IA | C | 1440 | — | I |
| `receivable.overdue` | 3 e 10 dias após vencimento (máx. 2) | Financeiro; Dono; Cliente | IA, WC | C | 4320 | — | W |
| `stock.below_minimum` | Saldo < mínimo | Estoquista; Gerente | IA, WG | – | 1440/peça | — | W |
| `payable.due_today` | Contas que vencem hoje (FIN-05a) | Financeiro, Dono, Gerente | IA, WG | JT | 1×/dia | — | I |
| `payable.overdue` | Conta a pagar vencida | Financeiro, Dono | IA, WT | JT | 4320/conta (máx. 2) | — | W |
| `payable.created_automatically` | O sistema criou uma dívida em nome da oficina | Financeiro, Gerente | IA | – | 1×/entidade | — | I |
| `maintenance.due` | Plano `DueSoon`/`Overdue` (`MaintenanceReminderDaysBefore`) | Cliente; Recepção (lista do dia) | WC, IA | C | 43200/veículo (30 dias) | **sim** | I |
| `customer.tier_up` | Cálculo diário promoveu o cliente (NIVEIS §1.6) | Cliente (só com o benefício "avisar subida"); Recepção, Comercial | WC, IA | C | 1×/degrau | **sim** | I |
| `customer.tier_down` | Caiu de degrau depois da carência | Dono; Gerente — **nunca o cliente** | IA | – | 1×/degrau | — | I |
| `customer.vip_granted` | Ganhou a marca Cliente+ (NIVEIS §2.6) | Cliente (só com `AnnounceToCustomer`); Recepção, Comercial | WC, IA | C | 1×/cliente | **sim** | I |
| `customer.vip_removed` | Perdeu a marca | Dono; Gerente — **nunca o cliente** | IA | – | 1×/cliente | — | I |
| `warranty.expiring` | ≤ 15 dias | Cliente; Comercial | WC, IA | C | 1×/garantia | **sim** | I |
| `warranty.claimed` | OS de garantia aberta | Gerente/Dono; mecânico original | IA | – | 1×/garantia | — | W |
| `radar.queue_ready` | Lote gerado | Gerente/Dono; Comercial | IA | – | 1×/dia | — | I |
| `radar.matched` | Match | Cliente (a equipe/fila é avisada por `service_order.contact_opened`, disparado na mesma T01 — evita notificação dupla) | WC | C | 1×/sugestão | **sim** | I |
| `radar.no_reply` | `RadarContactNoReplyHours` sem resposta | Fila da OS | IA | – | 1×/OS | — | I |
| `radar.rule_review` | 3º `NotApplicable` seguido no mesmo código de sinal no tenant | Gerente/Dono | IA | – | 43200/sinal (30 dias) | — | W |
| `inbound.customer_replied` | Webhook de entrada casou OS | Fila da OS; Recepção | IA | – | 60/cliente | — | I |
| `post_delivery.follow_up` | `FollowUpDelayDays` após entrega | Cliente | WC | C | 1×/OS | — | I |
| `survey.sent` | `SurveyDelayHours` após entrega | Cliente | WC | C | 1×/OS | — | I |
| `survey.answered` | Resposta | Gerente/Dono; mecânico | IA | – | 1×/pesquisa | — | I |
| `survey.low_score` | Nota ≤ 6 | Gerente/Dono | IA, WT | T | 1×/pesquisa | — | C |
| `customer.birthday` | 10:00 do aniversário (desligado por padrão) | Cliente | WC | C | 1×/ano | **sim** | I |
| `customer.opted_out` | Opt-out | Recepção | IA | – | 60 | — | I |
| `team.invited` | Convite | Convidado | EM, WT (link) | – | 0 | — | I |
| `team.password_reset` | Recuperação | Usuário | EM, WT | – | 0 | — | I |
| `integration.session_down` | Sessão ≠ connected há > 30 min | Dono; Gerente | IA (C), EM | – | 360 | — | C |
| `integration.ai_unavailable` | 402/401 KyLLM | Dono; Gerente | IA (C), EM | – | 360 | — | C |
| `integration.send_failed` | Outbox `Failed` | Recepção; Gerente | IA (agregado 30 min) | – | 30 | — | W |
| `summary.daily_owner` | `DailySummaryHour` (P2) | Dono; Gerente | WT/WG, IA | – | 1×/dia | — | I |
| `summary.weekly` | Segunda 08:00 (P2) | Dono; Gerente; Comercial | WT/WG, IA | – | 1×/semana | — | I |

Total: **63 eventos** (57 do catálogo original + `radar.rule_review` + `appointment.public_requested` + os 4 de `niveis`). A seed de `PLANO.md` §4.1 semeia exatamente estas 63 `NotificationRule`, e `MessagingSeedDefaults.TotalDeEventos` trava o número em teste.

## 4. Templates padrão (pt-BR)

Formato: **chave** — `WC` texto ao cliente · `IA/WT` título + corpo à equipe · `WG` grupo (quando difere). Todo `WC` marketing termina com `Para não receber lembretes: {{link.optout}}`.

**Grupo da oficina (um lugar só)**: o JID vem, nesta ordem, do EVENTO (raro), da REGRA (`notification_rules.group_jid`, para mandar um evento a outro grupo) e do **grupo escolhido em Integrações › WhatsApp** (`UazapiConfig.GrupoJid`, com a lista de grupos do número pareado). Sem nenhum dos três, evento de grupo não sai — mandar para um grupo que a oficina não escolheu seria vazar movimento de OS numa conversa qualquer.

**Mídia**: `service_order.checkin_photos` sai como `WhatsAppMedia` com UMA foto anexada (a frente do carro; na falta, a primeira que não seja de avaria) e o link do álbum no texto. Uma só porque cada mídia é uma mensagem, e seis seguidas no mesmo número é o caminho curto para a Meta bloquear o chip. Sem `Storage:PublicBaseUrl` a URL sai relativa, o provedor não consegue buscá-la e a mensagem degrada para TEXTO (ver INTEGRACOES §8).

- **service_order.contact_opened** — IA/WT: "Novo atendimento" · "{{veiculo.modelo}} de {{cliente.primeiroNome}} — OS #{{os.numero}} em Contato{{#os.origemRadar}} (match de {{usuario.nome}} no Radar){{/os.origemRadar}}. Acompanhe a resposta do cliente." (`{{os.origemRadar}}` bool = `Origin == Radar`)
- **service_order.checked_in** — WC: "Oi {{cliente.primeiroNome}}! 🚗 Seu {{veiculo.modelo}} ({{veiculo.placa}}) já está com a gente aqui na {{oficina.nome}} — OS nº {{os.numero}}. Acompanhe tudo por aqui, em tempo real: {{os.link}}" · IA: "Nova OS #{{os.numero}}" · "{{veiculo.modelo}} {{veiculo.placa}} de {{cliente.primeiroNome}}. Queixa: {{os.queixa}}" · WG: "🚗 Entrada: {{veiculo.modelo}} {{veiculo.placaParcial}} ({{cliente.primeiroNome}}) — OS #{{os.numero}}"
- **service_order.checkin_photos** — WC (legenda, com UMA foto anexada): "{{cliente.primeiroNome}}, 📸 registramos o seu {{veiculo.modelo}} na entrada (OS {{os.numero}}). Todas as fotos ficam guardadas aqui: {{os.link}}"
- **service_order.assigned** — IA/WT: "OS #{{os.numero}} para você" · "{{veiculo.modelo}} {{veiculo.placa}} de {{cliente.primeiroNome}}. Queixa: {{os.queixa}}"
- **service_order.diagnosis_done** — IA: "Diagnóstico concluído" · "OS #{{os.numero}} ({{veiculo.modelo}}) — {{mecanico.nome}} concluiu o diagnóstico. Monte ou revise o orçamento."
- **quote.sent** — WC: "{{cliente.primeiroNome}}, seu orçamento está pronto! 🧾 / {{veiculo.modelo}} · OS #{{os.numero}} / (linha em branco) / {{#orcamento.itens}}{{orcamento.itens}} / (linha em branco) {{/orcamento.itens}}Total: {{orcamento.total}} ⏳ vale até {{orcamento.validade}} / (linha em branco) / Você aprova item por item aqui: {{orcamento.link}} / Qualquer dúvida, é só responder. 😉" (ORC-11; "/" marca quebra de linha) · IA: "Orçamento enviado" · "OS #{{os.numero}}: {{orcamento.total}} enviado a {{cliente.primeiroNome}}."
- **quote.reply_needs_check** — IA: "Cliente respondeu APROVO — confira" · "{{cliente.primeiroNome}} respondeu APROVO na OS #{{os.numero}}, mas {{resumo.motivoAprovacao}}." (ORC-12; severidade Aviso, Recepção com fallback Comercial — o cliente ACHA que autorizou, e OS parada esperando decisão que para ele já foi tomada é o pior dos dois mundos)
- **quote.reminder** — WC: "Oi {{cliente.primeiroNome}}, tudo bem? 😊 O orçamento do seu {{veiculo.modelo}} ainda está esperando seu ok. Ficou alguma dúvida? A gente explica com todo o gosto: {{orcamento.link}}" · IA: "Orçamento sem resposta" · "OS #{{os.numero}} aguarda {{cliente.primeiroNome}} há 24 h. Vale um contato."
- **quote.approved** — WC: "Obrigado pela confiança, {{cliente.primeiroNome}}! 🙌 Orçamento da OS {{os.numero}} aprovado — seu {{veiculo.modelo}} já entrou na fila da equipe. Previsão: {{os.previsao}}. Avisamos assim que ficar pronto! 🔧" · IA/WT: "Orçamento aprovado" · "{{cliente.primeiroNome}} aprovou a OS #{{os.numero}} ({{veiculo.placa}}). Total {{orcamento.total}}." · WG: "✅ Aprovado: OS #{{os.numero}} {{veiculo.modelo}} — {{orcamento.total}}"
- **quote.partially_approved** — IA: "Aprovação parcial" · "OS #{{os.numero}}: {{cliente.primeiroNome}} aprovou {{orcamento.itensAprovados}} de {{orcamento.itensTotal}} itens ({{orcamento.total}})."
- **quote.rejected** — IA: "Orçamento recusado" · "OS #{{os.numero}} ({{veiculo.modelo}} de {{cliente.primeiroNome}}) recusado. Motivo: {{orcamento.motivoRecusa}}. Liberar o veículo ou fazer contato?"
- **quote.expired** — IA: "Orçamento venceu" · "OS #{{os.numero}}: orçamento venceu em {{orcamento.validade}}. Ações: renovar validade, nova versão ou liberar sem serviço."
- **quote.additional_pending** — IA: "Serviço adicional encontrado" · "OS #{{os.numero}}: {{mecanico.nome}} adicionou {{orcamento.itemExtra}}. Revise e envie ao cliente."
- **quote.additional_authorization** — WC: "{{cliente.primeiroNome}}, uma coisinha 🔍: durante o serviço no {{veiculo.modelo}} encontramos {{orcamento.itemExtra}} ({{orcamento.itemExtraValor}}). Autoriza? Dá uma olhada nos detalhes e responda por aqui: {{orcamento.link}}"
- **quote.update_requested** — IA: "Cliente pediu orçamento atualizado" · "{{cliente.primeiroNome}} ({{veiculo.modelo}}) pediu atualização do orçamento vencido da OS #{{os.numero}}."
- **service_order.in_progress** — WC: "{{cliente.primeiroNome}}, mão na massa! 🔧 Começamos o serviço no seu {{veiculo.modelo}} (OS {{os.numero}}). Previsão: {{os.previsao}}. Acompanhe por aqui: {{os.link}}"
- **service_order.waiting_parts** — WC: "{{cliente.primeiroNome}}, seu {{veiculo.modelo}} está esperando a chegada das peças 📦. Nova previsão: {{os.previsao}} — assim que chegarem, retomamos e te avisamos!" · IA: "OS aguardando peças" · "OS #{{os.numero}} aguarda {{peca.nome}}."
- **service_order.parts_requested** — IA/WT: "Pedido de peça" · "{{mecanico.nome}} pediu {{peca.qtd}}× {{peca.nome}} para a OS #{{os.numero}}{{#peca.bloqueante}} e não consegue continuar sem ela{{/peca.bloqueante}}." (bloco condicional de §2; `peca.bloqueante` = `PartRequest.Urgency == Blocking`)
- **service_order.parts_received** — IA/WT: "Peças chegaram" · "Peças da OS #{{os.numero}} ({{veiculo.modelo}}) chegaram. Pode retomar."
- **service_order.eta_changed** — WC: "{{cliente.primeiroNome}}, a previsão de entrega do seu {{veiculo.modelo}} mudou para {{os.previsao}} ⏱️. Desculpe o transtorno, tá? Qualquer dúvida, estamos aqui. 🙏" · IA: "Previsão alterada" · "OS #{{os.numero}} ({{veiculo.modelo}}): nova previsão {{os.previsao}}. Motivo: {{os.motivo}}."
- **service_order.ready** — WC: "Boa notícia, {{cliente.primeiroNome}}! 🎉 Seu {{veiculo.modelo}} ({{veiculo.placa}}) está prontinho. Total: {{os.total}} · 🕐 retirada: {{oficina.horario}}. Detalhes: {{os.link}}" · IA: "Veículo pronto" · "OS #{{os.numero}} pronta para entrega." · WG: "🏁 Pronto: {{veiculo.modelo}} {{veiculo.placaParcial}} — OS #{{os.numero}}"
- **service_order.ready_not_collected** — WC: "Oi {{cliente.primeiroNome}}! 🚗 Seu {{veiculo.modelo}} está pronto desde {{os.prontoEm}} e esperando você aqui na {{oficina.nome}}. Quer combinar um horário para a retirada? 🕐" · IA: "Pronto e não retirado" · "OS #{{os.numero}} pronta desde {{os.prontoEm}}."
- **service_order.delivered** — WC: "Obrigado pela confiança, {{cliente.primeiroNome}}! 🤝 Seu {{veiculo.modelo}} foi entregue — boa estrada! 🛣️ O resumo do serviço, as garantias e o recibo ficam guardados aqui: {{os.link}}" · IA (Financeiro, só quando há saldo): "Entrega com saldo em aberto" · "OS #{{os.numero}} entregue a {{cliente.nome}} com saldo de {{os.saldo}}." · WG: "🤝 Entregue: OS #{{os.numero}} {{veiculo.modelo}} — {{os.total}}"
- **service_order.cancelled** — WC: "{{cliente.primeiroNome}}, a OS {{os.numero}} do seu {{veiculo.modelo}} foi cancelada conforme combinado. Quando precisar, a porta está aberta — é só chamar! 👋" · IA: "OS cancelada" · "OS #{{os.numero}} cancelada: {{os.motivo}}"
- **service_order.promised_at_overdue** — IA/WT: "Prazo estourado" · "OS #{{os.numero}} ({{veiculo.placa}}) passou do prazo prometido {{os.prazo}} e está {{os.status}}."
- **service_order.stale** — IA: "OS paradas" · "{{resumo.qtdParadas}} OS sem movimento há mais de 48 h. Ex.: #{{os.numero}} ({{veiculo.modelo}}) em {{os.status}}."
- **service_order.reopened** — IA: "OS reaberta" · "{{usuario.nome}} reabriu a OS #{{os.numero}}: {{os.motivo}}"
- **appointment.created** — WC: "Agendado, {{cliente.primeiroNome}}! ✅ {{agendamento.data}} às {{agendamento.hora}} para {{agendamento.servico}} no {{veiculo.modelo}}, aqui na {{oficina.nome}}. 📍 {{oficina.endereco}}. Até lá!" · IA: "Novo agendamento" · "{{agendamento.data}} {{agendamento.hora}} — {{veiculo.modelo}} de {{cliente.primeiroNome}}"
- **appointment.public_requested** — IA/WT: "Agendamento pelo link" · "{{agendamento.data}} às {{agendamento.hora}} — {{agendamento.contato}} ({{agendamento.telefone}}) para {{agendamento.servico}}{{#veiculo.modelo}}, {{veiculo.modelo}}{{/veiculo.modelo}}. Situação: {{agendamento.confirmacao}}." · WG: "🗓️ Pelo link: {{agendamento.data}} às {{agendamento.hora}} — {{agendamento.servico}} ({{agendamento.contato}}). {{agendamento.confirmacao}}." — **nada vai para o cliente por este evento**: quem marcou acabou de ver a confirmação na tela, e `appointment.created` já manda o aviso dele
- **appointment.reminder_24h** — WC: "Lembrete: amanhã, {{agendamento.data}} às {{agendamento.hora}}, seu {{veiculo.modelo}} tem horário na {{oficina.nome}}. Responda CONFIRMAR ou nos avise se precisar remarcar."
- **appointment.confirmed** — IA: "Agendamento confirmado" · "{{cliente.primeiroNome}} confirmou {{agendamento.data}} às {{agendamento.hora}}."
- **appointment.rescheduled_or_cancelled** — WC: "{{cliente.primeiroNome}}, seu horário foi {{agendamento.acao}}: 📅 {{agendamento.data}} às {{agendamento.hora}}. Qualquer coisa, fale com a gente. 😊"
- **appointment.no_show** — IA: "Não compareceu" · "{{cliente.primeiroNome}} não veio às {{agendamento.hora}} ({{veiculo.modelo}}). Reagendar?"
- **team.daily_agenda** — IA/WG: "Agenda de hoje" · "{{agendamento.data}}: {{resumo.agendaLista}}. No pátio: {{resumo.patio}}."
- **payment.received** — WC: "Pagamento confirmado! ✅ Recebemos {{pagamento.valor}} via {{pagamento.forma}} da OS {{os.numero}}. Obrigado, {{cliente.primeiroNome}}! 🙏 Seu recibo: {{os.link}}" · IA: "Pagamento recebido" · "OS #{{os.numero}}: {{pagamento.valor}} ({{pagamento.forma}})"
- **payment.pending** — WC: "{{cliente.primeiroNome}}, combinado! 🤝 O pagamento da OS {{os.numero}} ({{pagamento.valor}}) fica para {{parcela.vencimento}}. Se quiser adiantar, o PIX é este: {{pagamento.pix}} Obrigado pela confiança!" · IA: "Pagamento combinado para depois" · "OS #{{os.numero}}: {{pagamento.valor}} de {{cliente.nome}} para {{parcela.vencimento}} (autorizado por {{usuario.nome}})."
- **receivable.overdue** — WC: "Oi {{cliente.primeiroNome}}, tudo bem? 🙂 Ficou um valor em aberto de {{parcela.valor}} da OS {{os.numero}}, vencido em {{parcela.vencimento}}. Dá para resolver pelo PIX aqui: {{pagamento.pix}} Se já pagou, desconsidere — e nos avise! 🙏" · IA: "Parcela vencida" · "{{cliente.nome}} — {{parcela.valor}} vencida em {{parcela.vencimento}}."
- **stock.below_minimum** — IA/WG: "Estoque mínimo" · "{{peca.nome}} com {{peca.saldo}} un. (mínimo {{peca.minimo}})."

### Contas a pagar (FIN-05a)

**REGRA DO GRUPO: nenhum dos três vai ao cliente.** Os records de domínio não definem
`CustomerId` e os eventos não têm canal `WC` nem template de `Audience.Customer` — o despachante
escolhe o caminho do cliente justamente por esse campo, e um descuido mandaria WhatsApp ao cliente
sobre o aluguel da oficina. Há teste cravando isso.

- **payable.due_today** — IA/WG: "Contas a pagar de hoje" · "Vencem hoje: {{contas.qtdHoje}} ({{contas.totalHoje}}).{{#contas.qtdVencidas}} Em atraso: {{contas.qtdVencidas}} ({{contas.totalVencido}}).{{/contas.qtdVencidas}}" — o briefing da manhã, uma vez por dia, dedupado por `ScheduledReportRun("payables_today", dia)` no BANCO (reiniciar a API às 09:05 não manda de novo). Dia sem conta nenhuma NÃO vira mensagem: "nada vence hoje" todo dia é o que faz silenciarem o grupo.
- **payable.overdue** — IA/WT: "Conta a pagar vencida" · "{{conta.favorecido}} — {{conta.valor}} venceu em {{conta.vencimento}} ({{conta.categoria}})." **Não vai ao grupo**: conta atrasada é constrangimento, e grupo de oficina tem gente que não precisa ver.
- **payable.created_automatically** — IA: "Conta lançada pelo sistema" · "{{conta.favorecido}} — {{conta.valor}} para {{conta.vencimento}}. Origem: {{conta.origem}}. Confira antes de pagar." Só o sino: quem manda na oficina precisa saber que nasceu uma dívida em nome dela, mas isso não é notícia de WhatsApp — sino a cada boleto é o ruído que faz o dono desligar a categoria inteira.

Não existe `payable.paid`, de propósito: `activity_logs` já responde quem pagou o quê.
- **maintenance.due** — WC: "Oi {{cliente.primeiroNome}}! 🔧 Pelo nosso registro, o {{veiculo.modelo}} ({{veiculo.placa}}) está chegando na hora da {{manutencao.item}} ({{manutencao.previsao}}). Quer agendar? Responda aqui{{#link.agenda}} ou escolha um horário: {{link.agenda}}{{/link.agenda}} 🗓️ Para não receber lembretes: {{link.optout}}" · IA: "Lembretes de manutenção do dia" · "{{resumo.qtdLembretes}} lembretes enviados hoje."
- **customer.tier_up** — WC: "{{cliente.primeiroNome}}, você subiu para {{nivel.para}}! 🏆 Obrigado por confiar na {{oficina.nome}} — a partir de agora você tem as vantagens desse nível. Para não receber mensagens assim: {{link.optout}}" · IA: "Cliente subiu de nível" · "{{cliente.nome}} passou de {{nivel.de}} para {{nivel.para}} ({{nivel.motivo}})." — **só chega ao cliente** com o benefício "avisar subida" do degrau ligado; sem ele o evento sai sem destinatário cliente e acende apenas o sino
- **customer.tier_down** — IA: "Cliente caiu de nível" · "{{cliente.nome}} passou de {{nivel.de}} para {{nivel.para}} ({{nivel.motivo}})." — **nenhum template de cliente existe**, e isso é a regra, não esquecimento (NIVEIS §1.6)
- **customer.vip_granted** — WC: "{{cliente.primeiroNome}}, agora você é {{vip.nome}} na {{oficina.nome}}! ⭐ É o nosso jeito de agradecer quem é de casa. Para não receber mensagens assim: {{link.optout}}" · IA: "Cliente+ concedido" · "{{cliente.nome}} agora é {{vip.nome}} ({{vip.motivo}})." — ao cliente só com `CustomerVipSettings.AnnounceToCustomer`
- **customer.vip_removed** — IA: "Cliente+ removido" · "{{cliente.nome}} deixou de ser {{vip.nome}} ({{vip.motivo}})." — **nunca ao cliente**: perder a marca não é notícia que se dá
- **warranty.expiring** — WC: "{{cliente.primeiroNome}}, um aviso de amigo 🛡️: a garantia de {{garantia.descricao}} do seu {{veiculo.modelo}} vence em {{garantia.fim}}. Quer uma checagem antes, sem compromisso? Para não receber lembretes: {{link.optout}}" · IA (Comercial): "Garantia vencendo" · "{{garantia.descricao}} do {{veiculo.modelo}} de {{cliente.primeiroNome}} vence em {{garantia.fim}}. Vale oferecer uma checagem."
- **warranty.claimed** — IA: "Retorno em garantia" · "OS #{{os.numero}} aberta em garantia da OS #{{resumo.osOriginal}} ({{veiculo.modelo}})."
- **radar.queue_ready** — IA: "Radar pronto" · "O Radar preparou {{resumo.qtdSugestoes}} sugestões para hoje."
- **radar.matched** — WC: "{{radar.sugestao}} Para não receber sugestões: {{link.optout}}" (o texto da sugestão vem da prévia editada; a equipe recebe `service_order.contact_opened`, cujo template já cita "match de {{usuario.nome}}" quando a origem é Radar).
- **radar.no_reply** — IA: "Sem resposta do Radar" · "{{cliente.primeiroNome}} ({{veiculo.modelo}}) não respondeu à sugestão da OS #{{os.numero}} há 72 h. Ligar?"
- **radar.rule_review** — IA: "Regra do Radar para revisar" · "O sinal {{radar.sinal}} foi marcado como não se aplica 3 vezes seguidas. Revise o intervalo em Configurações › Manutenção." (deep link `/configuracoes?aba=manutencao`)
- **inbound.customer_replied** — IA: "Cliente respondeu" · "{{cliente.primeiroNome}} respondeu no WhatsApp sobre a OS #{{os.numero}}."
- **post_delivery.follow_up** — WC: "{{cliente.primeiroNome}}, tudo certo com o {{veiculo.modelo}} depois do serviço? 🙂 Se aparecer qualquer coisa, é só responder aqui que a gente resolve."
- **survey.sent** — WC: "{{cliente.primeiroNome}}, de 0 a 10, quanto você recomendaria a {{oficina.nome}}? ⭐ Leva 10 segundinhos e ajuda muito: {{pesquisa.link}}"
- **survey.answered** — IA: "Avaliação recebida" · "Nota {{pesquisa.nota}} de {{cliente.primeiroNome}} ({{veiculo.modelo}}): {{pesquisa.comentario}}"
- **survey.low_score** — IA/WT: "Avaliação baixa" · "Nota {{pesquisa.nota}} de {{cliente.nome}} na OS #{{os.numero}}: \"{{pesquisa.comentario}}\". Retornar hoje."
- **customer.birthday** — WC: "Feliz aniversário, {{cliente.primeiroNome}}! 🎉🎂 A equipe da {{oficina.nome}} deseja um dia ótimo — e estrada livre! 🚗 Para não receber mensagens: {{link.optout}}"
- **customer.opted_out** — IA: "Cliente pediu para não receber mensagens" · "{{cliente.nome}} desativou {{resumo.tipoOptOut}}."
- **team.invited** — EM/WT: "{{usuario.nome}}, você foi convidado para a equipe da {{oficina.nome}} no Maré Auto como {{papel}}. Crie sua senha: {{convite.link}} (válido por 7 dias)."
- **team.password_reset** — EM/WT: "Para redefinir sua senha no Maré Auto use este link (válido por 1 hora): {{senha.link}}. Se não foi você, ignore."
- **integration.session_down** — IA/EM: "WhatsApp desconectado" · "A sessão do WhatsApp está em '{{integracao.erro}}' há mais de 30 min. {{fila.pendentes}} mensagens aguardando. Reconecte pelo QR Code em Integrações."
- **integration.ai_unavailable** — IA/EM: "IA indisponível" · "{{integracao.nome}}: {{integracao.erro}}. O sistema segue funcionando sem IA (Radar por regras). Verifique créditos ou chave em Integrações."
- **integration.send_failed** — IA: "Mensagens não enviadas" · "{{fila.falhas}} mensagem(ns) falharam após 3 tentativas. Ex.: {{cliente.primeiroNome}}: {{integracao.erro}}. Veja em Mensagens › Fila."
- **summary.daily_owner** — WT/WG: "📊 {{oficina.nome}} — {{resumo.data}}\nRecebido: {{resumo.recebido}} (a receber {{resumo.aReceber}})\nOS: {{resumo.abertas}} abertas · {{resumo.entregues}} entregues\nOrçamentos: {{resumo.orcEnviados}} enviados · {{resumo.orcAprovados}} aprovados ({{resumo.taxa}})\nPátio: {{resumo.patio}} carros ({{resumo.patioParado}} há +3 dias)\nAmanhã: {{resumo.agendaAmanha}} agendamentos\nRadar: {{resumo.matches}} matches · Avaliações: {{resumo.avaliacoes}}"
- **summary.weekly** — WT/WG: "📈 Semana {{resumo.periodo}} — {{oficina.nome}}\nFaturamento {{resumo.faturamento}} ({{resumo.variacao}} vs anterior) · Ticket {{resumo.ticket}}\nOS por mecânico: {{resumo.porMecanico}}\nTop serviços: {{resumo.topServicos}}\nOrçamentos a recuperar: {{resumo.recusados}} · Clientes sem retorno 6m+: {{resumo.inativos}}\nRadar: {{resumo.radarConversao}} de conversão"

## 5. Dedupe, coalescência e limites
1. `DedupeKey = {tenant}|{eventKey}|{entityType}:{entityId}|{destino}|{canal}`; repetição dentro de `DedupeWindowMinutes` → `Suppressed(Dedupe)`. "1×/OS" (e 1×/quote, 1×/agend., 1×/garantia…) = `DedupeWindowMinutes=null`: janela infinita por entidade.
2. Coalescência por OS (`CoalesceMinutes=30`): eventos ao mesmo cliente da mesma OS em 30 min — o anterior ainda `Pending` vira `Suppressed(Coalesced)` e só o último sai; **exceções** (as mesmas em RN-35 e MSG-05): `quote.sent`, `service_order.ready`, `payment.received`.
3. Limite de marketing: `MarketingMaxPerCustomerPerWeek` (3) somando `radar.matched`, `maintenance.due`, `warranty.expiring`, `customer.birthday`, `customer.tier_up` e `customer.vip_granted`; excedente `Suppressed(Limit)` + in-app para a Recepção. Os dois últimos entram porque são mensagem de RELACIONAMENTO: sem eles no teto, quem subisse de degrau e fizesse aniversário na mesma semana receberia quatro agrados seguidos.
4. Grupo: eventos do mesmo tipo em 2 min são agregados numa mensagem ("3 entradas: …").
5. In-app: `Notification` não lida com a mesma `DedupeKey` é atualizada (corpo e data), não duplicada.
6. Reenvio manual pela fila ignora dedupe e coalescência; nunca ignora opt-out.
7. Por instância uazapi: delay aleatório 2–4 s entre envios e ≤ 20/min (fila espera).

## 6. Resumos agendados (`SchedulerWorker` genérico da fundação, tick 1 min, fuso do tenant)

O `SchedulerWorker` (fundação) só itera tenants e executa os `IScheduledJob` registrados por cada módulo (`Add<Modulo>()`), respeitando `Interval` por job e `Workers:Enabled`; a idempotência é de cada job (`ScheduledReportRun` para resumos; `DedupeKey`/flags de entidade para os demais). Donos: `team.daily_agenda` → `agenda` (`DailyAgendaJob`); `service_order.stale`, `promised_at_overdue`, `ready_not_collected` → `os`; `quote.expired`, `quote.reminder` → `orcamento`; `maintenance.due`, `post_delivery.follow_up`, `customer.birthday`, `appointment.reminder_24h`, `warranty.expiring` → `lembretes`; `radar.no_reply`, cancelamento T06 automático, expiração/snooze → `radar`; `survey.sent` → `pesquisa`; `summary.*` → `relatorios`.
| Chave | Quando | Conteúdo | Idempotência |
|---|---|---|---|
| `team.daily_agenda` (P1) | 07:30 | Agendamentos do dia (hora, primeiro nome, veículo, serviço) + pátio por status | `ScheduledReportRun(agenda_today, data)` |
| `service_order.stale` (P1) | 09:00 | OS sem mudança > `StaleOsHours`, agregadas — `StaleOsJob` do módulo `os` | `(yard_stale, data)` |
| `summary.daily_owner` (P2) | `DailySummaryHour` (19) | Recebido/a receber, OS, orçamentos e taxa, pátio (+3 dias), agenda de amanhã, estoque mínimo, matches, avaliações; "Sem movimento hoje" quando vazio | `(daily_owner, data)`; não marca enviado se a sessão estiver fora |
| `summary.weekly` (P2) | Segunda 08:00 | Faturamento vs semana anterior, ticket, OS por mecânico, top 5 serviços, recusados a recuperar, inativos 6 m+, conversão do Radar | `(weekly, data)` |
Variáveis `{{resumo.*}}` são calculadas pelo gerador e passadas ao template.

## 7. Pipeline técnico

```
mutação (endpoint/worker) ──▶ publica IDomainEvent na MESMA transação
        │
        ▼
INotificationDispatcher.DispatchAsync(evento)
  1. NotificationRule (tenant, eventKey); Enabled? senão fim
  2. Resolve destinatários: papéis → AppUser ativos (+ mecânico/agente da OS); cliente → telefone (ou contato PJ); grupo → GroupJid
  3. Consentimento do cliente (transacional/marketing) → sem: OutboxMessage Suppressed(NoConsent) + segue in-app
  4. Renderiza MessageTemplate por canal/audiência (TemplateRenderer: {{a.b}}, formatos pt-BR, variável desconhecida = "")
  5. ScheduledFor por janela (cliente/equipe/grupo/reativa) no fuso do tenant
  6. DedupeKey → dedupe, coalescência, limite semanal de marketing → Suppressed(motivo)
  7. Grava Notification (in-app) e OutboxMessage (Pending) + ActivityLog(evento)
        │
        ▼
OutboxWorker (BackgroundService, tick 15 s, Workers:Enabled)
  a. UPDATE outbox_messages SET status='Sending', attempts=attempts+1
       WHERE id IN (SELECT id FROM outbox_messages WHERE status IN ('Pending','Retry')
                    AND scheduled_for <= now() ORDER BY scheduled_for LIMIT 50 FOR UPDATE SKIP LOCKED) RETURNING *
  b. agrupa por tenant; resolve IWhatsAppSender pelo IntegrationSetting.Provider (v1: só "uazapi" → UazapiWhatsAppSender sobre IUazapiClient); GetStatusAsync (cache 60 s)
       - não connected → volta a Pending (sem contar tentativa); se > 30 min fora → integration.session_down (dedupe 6 h)
  c. reconfere opt-out/consentimento → Suppressed(OptOut)
  d. IWhatsAppSender.SendTextAsync / SendMediaAsync (uazapi: POST /send/text | /send/media); Task.Delay(2–4 s) entre envios; ≤ 20/min por instância
  e. 2xx → Sent + ProviderMessageId + SentAt
     4xx (≠ 429) → Failed imediato + LastError (não repetir)
     429/5xx/rede → Retry com NextAttemptAt = +1 min, +5 min, +30 min; 3ª falha → Failed + integration.send_failed (agregado 30 min)
  f. Email: System.Net.Mail (P2). Reminder/RadarSuggestion recebem OutboxMessageId.
```

Interfaces (C#):
```csharp
public interface IDomainEvent { string EventKey { get; } Guid TenantId { get; } string EntityType { get; } Guid EntityId { get; } Guid? CustomerId { get; } Guid? ActorId { get; } IReadOnlyDictionary<string, object?> Variables { get; } bool IsReactive { get; } }
public interface INotificationDispatcher { Task DispatchAsync(IDomainEvent evento, CancellationToken ct); }
public interface ITemplateRenderer { RenderResult Render(string body, IReadOnlyDictionary<string, object?> vars); } // {{a.b}} e bloco {{#a.b}}…{{/a.b}} (§2); RenderResult { Text, UnknownVariables[] }
public interface ISendWindowCalculator { DateTime NextAllowed(DateTime utcNow, WindowKind kind, bool reactive, TenantSettings s, string timezone); }
public interface IWhatsAppSender { Task<SendResult> SendTextAsync(Guid tenantId, string destination, string text, CancellationToken ct); Task<SendResult> SendMediaAsync(Guid tenantId, string destination, MediaMessage media, CancellationToken ct); Task<WhatsAppStatus> GetStatusAsync(Guid tenantId, CancellationToken ct); Task<IReadOnlyList<WhatsAppGroup>> ListGroupsAsync(Guid tenantId, CancellationToken ct); } // Domain/Abstractions; v1: UazapiWhatsAppSender
public interface IScheduledJob { string Key { get; } TimeSpan Interval { get; } Task RunAsync(Guid tenantId, DateTime localNow, CancellationToken ct); } // Domain/Abstractions; executado pelo SchedulerWorker da fundação
public interface IUnitOfWork { Task CommitAsync(CancellationToken ct); } // despacha AppDbContext.PendingEvents no INotificationDispatcher antes do SaveChanges final
```
Eventos de domínio ficam em `MareAuto.Domain.Events/<Modulo>Events.cs` (`record ServiceOrderReadyEvent(...) : IDomainEvent`). O dispatcher é chamado dentro de `IUnitOfWork.CommitAsync` via `DbContext` outbox pattern: eventos acumulados em `AppDbContext.PendingEvents` e despachados antes do `SaveChanges` final da mesma transação.

Webhook de entrada (`POST /api/webhooks/uazapi/{tenantKey}`): grava `InboundMessage` bruto → casa `Customer` por telefone normalizado → se houver OS `Contact`/`QuoteSent` do cliente, marca `CustomerRepliedAt` e publica `inbound.customer_replied`; texto exatamente `SAIR`/`PARAR` → `customer.opted_out`; `CONFIRMAR`/`SIM` com agendamento nas próximas 48 h → `appointment.confirmed`. Sempre `200`.

`IntegrationHealthWorker` (10 min): atualiza `Status` de uazapi (`/instance/status`) e KyLLM (`GET /models`); publica `integration.session_down`/`integration.ai_unavailable` com dedupe 6 h; banner no Início.

## 8. Testes (xUnit)
Renderização (variáveis conhecidas/desconhecidas, moeda, data, escape, bloco condicional `{{#a.b}}…{{/a.b}}` com true/false/ausente); janela (dentro, fora, reativa até 22 h, fuso Manaus); dedupe (janela em minutos e `null` = infinita por entidade) e coalescência (as 3 exceções); `FallbackRoles` (com e sem usuário ativo do papel principal); limite semanal de marketing; consentimento (transacional/marketing/opt-out no envio); retry (1/5/30, 4xx sem retry, 429 com retry); lock concorrente (duas instâncias não pegam a mesma linha); webhook (SAIR, resposta casa OS, tenantKey inválido → 200 sem efeito).
