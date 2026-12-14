# Maré Auto · Templates da WhatsApp Cloud API (Meta)

> Catálogo dos **28 templates** que cobrem as mensagens **ao cliente** na API oficial da Meta.
> O corpo pronto para enviar está em [`meta-templates.json`](meta-templates.json) — cada item do array é exatamente o corpo de um `POST /{waba-id}/message_templates`.
>
> **Submetidos em 12-13/12/2026** na conta (WABA) `1440722274599370` — e esta linha dizia o contrário
> por um dia inteiro depois de deixar de ser verdade, o que custou meia hora de diagnóstico no dia 13.
>
> Estado conferido em 13/12/2026, 14h: **27 dos 28 `APPROVED`**; `koryumm_service_order_checked_in`
> em `PENDING`, com `rejected_reason: NONE` — ou seja, na fila de revisão, sem nada a corrigir.
>
> Para ver o estado agora, na máquina do servidor:
>
> ```bash
> cd ~/neohub && python3 scripts/submeter-templates-meta.py        # relata
> cd ~/neohub && python3 scripts/submeter-templates-meta.py --aplicar   # submete o que faltar
> ```
>
> O script pula o que já existe, e o token nunca é escrito nem ecoado.
>
> **Template em `PENDING` não derruba mais o aviso do cliente**: desde 13/12/2026 a recusa da
> família `132xxx` cai na sessão (uazapi), que manda o mesmo texto. Ver `OutboxWorker.EnviarAsync`.

## 1. Por que este catálogo existe

A uazapi manda qualquer texto a qualquer hora porque é uma sessão de WhatsApp comum. A Cloud API não: **toda mensagem que a oficina INICIA exige um template aprovado**. Texto livre só existe dentro da janela de 24 h aberta por uma mensagem *do cliente*. Os 27 eventos de cliente do sistema são todos proativos — logo, todos precisam de template, e aprovação da Meta leva dias.

A uazapi **continua** para grupo da oficina, equipe e resumos: a Cloud API não envia para grupo.

| | |
|---|---|
| Templates | **28** |
| `UTILITY` | 22 |
| `MARKETING` | 6 (`is_marketing = true` no banco) |
| Com cabeçalho de mídia | 3 (2 `DOCUMENT`, 1 `IMAGE`) |
| Com botão | 26 (16 só URL, 7 só resposta rápida, 3 mistos) |
| Sem botão | 2 — `appointment.created` e `appointment.rescheduled_or_cancelled`, os dois de AGENDA |
| Idioma | `pt_BR` em todos |

**28 e não 27**: os 27 eventos que têm `message_templates` de cliente no banco, mais `service_order.manual_message` — que tem regra de notificação (`WhatsAppCustomer`, habilitada) mas nenhum corpo semeado, porque hoje o texto é digitado na hora. Na Meta, digitado na hora fora da janela de 24 h = não sai. Ver §6.3.
`customer.birthday` entra com template mesmo estando com a regra **desligada por padrão** (`enabled = false`): quando a oficina ligar, o template já precisa estar aprovado.

## 2. Regras da Meta aplicadas (todas verificadas por script)

- **Nome**: `koryumm_` + chave do evento com `.` → `_`. Só minúsculas, dígitos e `_`. 28 nomes únicos.
- **Idioma** `pt_BR`; **categoria** `MARKETING` só para `is_marketing = true`, `UTILITY` no resto.
- **Variáveis posicionais** `{{1}}…{{n}}` em sequência, sem pular número.
- **Nenhum corpo começa ou termina com variável**, e não há duas variáveis coladas. Os cinco corpos que começavam com `{{cliente.primeiroNome}}` viraram "Oi, {{1}}! …" mantendo o tom.
- **`example` obrigatório** em todo componente com variável — dados de uma oficina em Fortaleza (Sidney, Civic `ABC-1D23`, Maré Auto, Av. Beira Mar).
- Corpo ≤ 1024 caracteres, rodapé ≤ 60, texto de botão ≤ 25, ≤ 3 botões por template, resposta rápida sempre **agrupada** (a Meta rejeita `[QR, URL, QR]`), variável de botão URL sempre como **sufixo**.
- **Sem URL crua no corpo**: todo link virou botão (§6.2). O que ficou no corpo é a chave PIX, que não é link.

## 3. Antes de submeter — três coisas que ainda não dão para saber

1. **WABA id** — vai no caminho do `POST`.
2. **Domínio definitivo.** Os botões de URL usam `https://app.mareauto.site`. **O domínio entra no template aprovado**: trocar depois exige criar template novo e esperar aprovação outra vez. Confirmar antes de submeter (hoje `Storage:PublicBaseUrl` está vazio no `appsettings.json`).
3. **`header_handle` dos 3 templates de mídia** (`koryumm_quote_sent`, `koryumm_quote_additional_authorization`, `koryumm_service_order_checkin_photos`). O valor está como `SUBSTITUIR_PELO_HANDLE_DO_UPLOAD_RESUMABLE` porque é **impossível** saber antes: o handle sai do Resumable Upload API (`POST /{app-id}/uploads`) com um PDF e uma foto de exemplo. Não é omissão, é a ordem que a Meta impõe. Os outros 25 vão sem edição nenhuma.

## 3.9 Todo aviso ao cliente com OS leva o link

**Decisão do dono, 14/12/2026.** A mensagem ao cliente sai pelo número da **plataforma**, não pelo
da oficina. Quem responde ali não está falando com a oficina — e a oficina não fica sabendo. O
botão de URL é o **caminho de volta**: a página pública da OS tem "Falar com a oficina", com o
WhatsApp real dela.

Por isso a regra deixou de ser caso a caso:

> Todo template de cliente cujo evento publica `os.link` **tem** botão de URL.

**19 dos 28** têm botão de URL. Os 9 que não têm é porque o evento **não tem OS** para apontar, e
não por escolha:

| Evento | Por que não dá |
|---|---|
| `appointment.created`, `appointment.rescheduled_or_cancelled`, `appointment.reminder_24h` | `AgendaEvents` não publica link; o agendamento pode nem ter OS |
| `maintenance.due` | `ManutencaoEvents` não publica link — é sobre o veículo, não sobre uma OS |
| `warranty.expiring` | idem em `GarantiaEvents` |
| `customer.birthday`, `customer.tier_up`, `customer.vip_granted` | `ClientesEvents` não publica link |
| `radar.matched` | `RadarEvents` traz `radar.osId` e o link INTERNO (`/os/{id}`), não o token público. Dá para resolver: ver abaixo |

**O que falta para o `radar.matched`.** Ele é o caso em que o link mais faria falta — é a mensagem
que o cliente menos espera, vinda de um número que ele não conhece. A OS em `Contact` já existe no
mesmo Match; falta o evento publicar `os.link` a partir do token público dela, como os eventos de
OS fazem. Enquanto isso, ele tem as duas respostas rápidas.

## 4. Tabela do catálogo

Legenda de botões: **URL** = botão de link (sufixo variável) · **RR** = resposta rápida (o `payload` vai no envio, ver §6.4).

| Template | Evento | Cat. | Cabeçalho | Botões |
|---|---|---|---|---|
| `koryumm_appointment_created` | `appointment.created` | UTILITY | — | — |
| `koryumm_appointment_reminder_24h` | `appointment.reminder_24h` | UTILITY | — | RR "Confirmar" · RR "Preciso remarcar" |
| `koryumm_appointment_rescheduled_or_cancelled` | `appointment.rescheduled_or_cancelled` | UTILITY | — | — |
| `koryumm_customer_birthday` | `customer.birthday` | **MARKETING** | — | RR "Parar promoções" |
| `koryumm_customer_tier_up` | `customer.tier_up` | **MARKETING** | — | RR "Parar promoções" |
| `koryumm_customer_vip_granted` | `customer.vip_granted` | **MARKETING** | — | RR "Parar promoções" |
| `koryumm_maintenance_due` | `maintenance.due` | **MARKETING** | — | RR "Quero agendar" · RR "Parar promoções" |
| `koryumm_payment_pending` | `payment.pending` | UTILITY | — | — |
| `koryumm_payment_received` | `payment.received` | UTILITY | — | URL "Ver o recibo" |
| `koryumm_post_delivery_follow_up` | `post_delivery.follow_up` | UTILITY | — | — |
| `koryumm_quote_additional_authorization` | `quote.additional_authorization` | UTILITY | **DOCUMENT** | URL "Ver e autorizar" · RR "Autorizo" |
| `koryumm_quote_approved` | `quote.approved` | UTILITY | — | — |
| `koryumm_quote_reminder` | `quote.reminder` | UTILITY | — | URL "Ver o orçamento" · RR "Aprovo" |
| `koryumm_quote_sent` | `quote.sent` | UTILITY | **DOCUMENT** | URL "Escolher item por item" · RR "Aprovar tudo" |
| `koryumm_radar_matched` | `radar.matched` | **MARKETING** | — | RR "Quero agendar" · RR "Parar promoções" |
| `koryumm_receivable_overdue` | `receivable.overdue` | UTILITY | — | — |
| `koryumm_service_order_cancelled` | `service_order.cancelled` | UTILITY | — | — |
| `koryumm_service_order_checked_in` | `service_order.checked_in` | UTILITY | — | URL "Acompanhar a OS" |
| `koryumm_service_order_checkin_photos` | `service_order.checkin_photos` | UTILITY | **IMAGE** | URL "Ver todas as fotos" |
| `koryumm_service_order_delivered` | `service_order.delivered` | UTILITY | — | URL "Ver o resumo" |
| `koryumm_service_order_eta_changed` | `service_order.eta_changed` | UTILITY | — | — |
| `koryumm_service_order_in_progress` | `service_order.in_progress` | UTILITY | — | URL "Acompanhar a OS" |
| `koryumm_service_order_manual_message` | `service_order.manual_message` | UTILITY | — | — |
| `koryumm_service_order_ready` | `service_order.ready` | UTILITY | — | URL "Ver os detalhes" |
| `koryumm_service_order_ready_not_collected` | `service_order.ready_not_collected` | UTILITY | — | URL "Ver os detalhes" |
| `koryumm_service_order_waiting_parts` | `service_order.waiting_parts` | UTILITY | — | — |
| `koryumm_survey_sent` | `survey.sent` | UTILITY | — | URL "Responder a pesquisa" |
| `koryumm_warranty_expiring` | `warranty.expiring` | **MARKETING** | — | RR "Quero agendar" · RR "Parar promoções" |

## 5. Corpo final e o que cada número significa

O mapeamento é a ordem exata em que o backend preenche `components[].parameters` do `BODY`.

### `koryumm_appointment_created` · `appointment.created` · UTILITY
```
Agendado, {{1}}! ✅
{{2}} às {{3}} para {{4}} no {{5}}, aqui na {{6}}.
📍 {{7}}
Até lá!
```
`{{1}}` cliente.primeiroNome · `{{2}}` agendamento.data · `{{3}}` agendamento.hora · `{{4}}` agendamento.servico · `{{5}}` veiculo.modelo · `{{6}}` oficina.nome · `{{7}}` oficina.endereco

### `koryumm_appointment_reminder_24h` · `appointment.reminder_24h` · UTILITY
```
⏰ Lembrete: amanhã, {{1}} às {{2}}, seu {{3}} tem horário na {{4}}.
Dá para confirmar? Se precisar remarcar, é só dizer — sem problema nenhum. 😉
```
`{{1}}` agendamento.data · `{{2}}` agendamento.hora · `{{3}}` veiculo.modelo · `{{4}}` oficina.nome
Saiu o "Responda CONFIRMAR": quem confirma agora toca no botão. `payload` da RR "Confirmar" = `CONFIRMAR` (já reconhecido). `payload` de "Preciso remarcar" = `REMARCAR` (**novo**, §7.3).

### `koryumm_appointment_rescheduled_or_cancelled` · `appointment.rescheduled_or_cancelled` · UTILITY
```
Oi, {{1}}! Seu horário foi {{2}}: 📅 {{3}} às {{4}}.
Qualquer coisa, fale com a gente. 😊
```
`{{1}}` cliente.primeiroNome · `{{2}}` agendamento.acao ("remarcado"/"cancelado") · `{{3}}` agendamento.data · `{{4}}` agendamento.hora
Começava com variável; virou "Oi, {{1}}! Seu horário…".

### `koryumm_customer_birthday` · `customer.birthday` · MARKETING
```
Feliz aniversário, {{1}}! 🎉🎂
A equipe da {{2}} deseja um dia ótimo — e estrada livre! 🚗
```
`{{1}}` cliente.primeiroNome · `{{2}}` oficina.nome
Rodapé: "Não quer mais receber? Toque em Parar promoções." O `{{link.optout}}` do corpo virou botão (§6.3).

### `koryumm_customer_tier_up` · `customer.tier_up` · MARKETING
```
Oi, {{1}}! Você subiu para {{2}}! 🏆
Obrigado por confiar na {{3}} — a partir de agora você tem as vantagens desse nível.
```
`{{1}}` cliente.primeiroNome · `{{2}}` nivel.para · `{{3}}` oficina.nome
Começava com variável. Rodapé + botão de opt-out.

### `koryumm_customer_vip_granted` · `customer.vip_granted` · MARKETING
```
Oi, {{1}}! Agora você é {{2}} na {{3}}! ⭐
É o nosso jeito de agradecer quem é de casa.
```
`{{1}}` cliente.primeiroNome · `{{2}}` vip.nome · `{{3}}` oficina.nome
Começava com variável. Rodapé + botão de opt-out.

### `koryumm_maintenance_due` · `maintenance.due` · MARKETING
```
Oi, {{1}}! 🔧 Pelo nosso registro, o {{2}} ({{3}}) está chegando na hora da {{4}} ({{5}}).
Quer agendar? Toque aqui embaixo ou responda esta mensagem. 🗓️
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` veiculo.placa · `{{4}}` manutencao.item · `{{5}}` manutencao.previsao
O `{{#link.agenda}}…{{/link.agenda}}` **não tem equivalente na Meta** (template é fixo, não há bloco condicional, e um botão de URL não pode ser omitido no envio). Virou resposta rápida "Quero agendar", que funciona com ou sem link público publicado. `payload` = `AGENDAR` (**novo**, §7.3).

### `koryumm_payment_pending` · `payment.pending` · UTILITY
```
Oi, {{1}}, combinado! 🤝
O pagamento da OS {{2}} ({{3}}) fica para {{4}}.
Se quiser adiantar, o PIX é este:
{{5}}
Obrigado pela confiança!
```
`{{1}}` cliente.primeiroNome · `{{2}}` os.numero · `{{3}}` pagamento.valor · `{{4}}` parcela.vencimento · `{{5}}` pagamento.pix
A chave PIX fica **no corpo** de propósito: não é link, é copia-e-cola — e continua lá, ao lado do botão.

> **Corrigido em 14/12/2026.** Esta linha dizia *"sem botão porque o payload deste evento não traz `os.link`"*. Traz: `FinanceiroEvents` publica `os.link` junto das variáveis de pagamento. A afirmação estava errada e segurou o botão de dois templates (`payment.pending` e `receivable.overdue`) por um motivo que não existia. Os dois têm botão agora (§3.9).

### `koryumm_payment_received` · `payment.received` · UTILITY
```
Pagamento confirmado! ✅
Recebemos {{1}} via {{2}} da OS {{3}}.
Obrigado, {{4}}! 🙏
```
`{{1}}` pagamento.valor · `{{2}}` pagamento.forma · `{{3}}` os.numero · `{{4}}` cliente.primeiroNome
Botão URL "Ver o recibo" → `https://app.mareauto.site/p/os/{{1}}`, parâmetro = **token** de `os.link`.

### `koryumm_post_delivery_follow_up` · `post_delivery.follow_up` · UTILITY
```
Oi, {{1}}! Tudo certo com o {{2}} depois do serviço? 🙂
Se aparecer qualquer coisa, é só responder aqui que a gente resolve.
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo

### `koryumm_quote_additional_authorization` · `quote.additional_authorization` · UTILITY · cabeçalho DOCUMENT
```
Oi, {{1}}, uma coisinha 🔍
Durante o serviço no {{2}} a gente encontrou {{3}} ({{4}}).
Autoriza? O PDF aqui em cima mostra o detalhe — e qualquer dúvida, é só responder. 😉
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` orcamento.itemExtra · `{{4}}` orcamento.itemExtraValor
PDF = o mesmo `OrcamentoPdfService` (ORC-13) para o round adicional — **conferir que ele gera para round > 1** (§7.5). Botão URL "Ver e autorizar" → token do orçamento. RR "Autorizo", `payload` = `AUTORIZO`, que já está em `PalavrasDeAprovacao`.

### `koryumm_quote_approved` · `quote.approved` · UTILITY
```
Obrigado pela confiança, {{1}}! 🙌
Orçamento da OS {{2}} aprovado — seu {{3}} já entrou na fila da equipe.
Previsão: {{4}}.
Avisamos assim que ficar pronto! 🔧
```
`{{1}}` cliente.primeiroNome · `{{2}}` os.numero · `{{3}}` veiculo.modelo · `{{4}}` os.previsao

### `koryumm_quote_reminder` · `quote.reminder` · UTILITY
```
Oi, {{1}}, tudo bem? 😊
O orçamento do seu {{2}} ainda está esperando seu ok. Ficou alguma dúvida? A gente explica com todo o gosto. 🙂
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo
Botão URL "Ver o orçamento" → token do orçamento. RR "Aprovo", `payload` = `APROVO` — o fluxo ORC-12 aceita a aprovação pela cobrança também, não só pelo envio.

### `koryumm_quote_sent` · `quote.sent` · UTILITY · cabeçalho DOCUMENT
```
Oi, {{1}}, seu orçamento está pronto! 🧾
{{2}} · OS #{{3}}

Itens para você decidir: {{4}}. O PDF aqui em cima mostra um por um, com valor.
Total: {{5}} ⏳ vale até {{6}}

Se estiver tudo certo, toque em Aprovar tudo. Para escolher item por item, use o outro botão. 😉
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` os.numero · `{{4}}` orcamento.**itensTotal** (quantidade) · `{{5}}` orcamento.total · `{{6}}` orcamento.validade
**A mudança mais pesada do catálogo.** O corpo de hoje imprime `{{orcamento.itens}}` — a lista item por item, uma por linha (ORC-11). A Meta **proíbe `\n` dentro de valor de parâmetro** e também parâmetro vazio, e `orcamento.itens` é multilinha e pode vir vazio. Então, no canal Meta, a itemização migra para o **PDF do cabeçalho** (ORC-13, que já existe e já é guardado no storage) e o corpo passa a dizer só *quantos* itens são. Nada se perde para o cliente — ele vê os itens, só que no anexo. Ver §7.1.
Botão URL "Escolher item por item" → token do orçamento. RR "Aprovar tudo", `payload` = `APROVO` (§6.4 — é a resposta do "responda APROVO" de hoje).

### `koryumm_radar_matched` · `radar.matched` · MARKETING
```
Oi, {{1}}! 👋 Dando uma olhada no histórico do seu {{2}} aqui na {{3}}, apareceu um ponto de atenção: {{4}}.
Quer que a gente organize um horário para dar uma olhada, sem compromisso?
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` oficina.nome · `{{4}}` radar.sinal **em frase minúscula** ("a revisão de 40 mil está vencida")
**Segunda mudança pesada.** Hoje o corpo é `{{radar.sugestao}} Para não receber sugestões: {{link.optout}}` — ou seja, o corpo inteiro É uma variável (começa e termina com variável: proibido duas vezes) e o conteúdo é texto livre editado por uma pessoa na prévia do Radar, que pode ter quebra de linha (proibido em parâmetro). Na Meta isso **não existe**: o texto fica fixo e só o sinal é variável. Consequência de produto: a prévia do Radar deixa de ser "edite a mensagem" e passa a ser "confira o sinal e aprove o envio". Ver §7.2.
RR "Quero agendar" (`AGENDAR`, novo) + RR "Parar promoções" (`PARAR`) + rodapé.

### `koryumm_receivable_overdue` · `receivable.overdue` · UTILITY
```
Oi, {{1}}, tudo bem? 🙂
Ficou um valor em aberto de {{2}} da OS {{3}}, vencido em {{4}}.
Dá para resolver pelo PIX aqui:
{{5}}
Se já pagou, desconsidere — e nos avise! 🙏
```
`{{1}}` cliente.primeiroNome · `{{2}}` parcela.valor · `{{3}}` os.numero · `{{4}}` parcela.vencimento · `{{5}}` pagamento.pix
Cobrança de dívida de serviço prestado é `UTILITY`. PIX no corpo, como em `payment.pending`.

### `koryumm_service_order_cancelled` · `service_order.cancelled` · UTILITY
```
Oi, {{1}}! A OS {{2}} do seu {{3}} foi cancelada conforme combinado.
Quando precisar, a porta está aberta — é só chamar! 👋
```
`{{1}}` cliente.primeiroNome · `{{2}}` os.numero · `{{3}}` veiculo.modelo

### `koryumm_service_order_checked_in` · `service_order.checked_in` · UTILITY
```
Oi, {{1}}! 🚗 Seu {{2}} ({{3}}) já está com a gente aqui na {{4}} — OS nº {{5}}.
Você acompanha tudo em tempo real no botão aqui embaixo. 😉
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` veiculo.placa · `{{4}}` oficina.nome · `{{5}}` os.numero
Botão URL "Acompanhar a OS" → token de `os.link`.

### `koryumm_service_order_checkin_photos` · `service_order.checkin_photos` · UTILITY · cabeçalho IMAGE
```
Oi, {{1}}! 📸 Registramos o seu {{2}} na entrada (OS {{3}}).
Todas as fotos ficam guardadas no álbum da OS — o botão aqui embaixo abre.
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` os.numero
Uma foto só no cabeçalho, igual à regra de hoje (a frente do carro; na falta, a primeira que não seja de avaria) — e por um motivo que não mudou: cada mídia é uma mensagem. Botão URL "Ver todas as fotos" → token de `os.link`.

### `koryumm_service_order_delivered` · `service_order.delivered` · UTILITY
```
Obrigado pela confiança, {{1}}! 🤝
Seu {{2}} foi entregue — boa estrada! 🛣️
O resumo do serviço, as garantias e o recibo ficam guardados no botão aqui embaixo.
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo
Botão URL "Ver o resumo" → token de `os.link`. Sem `DOCUMENT`: ninguém gera PDF de entrega hoje (§6.1).

### `koryumm_service_order_eta_changed` · `service_order.eta_changed` · UTILITY
```
Oi, {{1}}! A previsão de entrega do seu {{2}} mudou para {{3}} ⏱️
Desculpe o transtorno, tá? Qualquer dúvida, estamos aqui. 🙏
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` os.previsao

### `koryumm_service_order_in_progress` · `service_order.in_progress` · UTILITY
```
Oi, {{1}}, mão na massa! 🔧
Começamos o serviço no seu {{2}} (OS {{3}}). Previsão: {{4}}.
Acompanhe pelo botão aqui embaixo. 😉
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` os.numero · `{{4}}` os.previsao
Botão URL "Acompanhar a OS" → token de `os.link`.

### `koryumm_service_order_manual_message` · `service_order.manual_message` · UTILITY
```
Oi, {{1}}! Mensagem da {{2}} sobre o seu {{3}} (OS {{4}}):

{{5}}

Se precisar, é só responder por aqui que a gente continua. 😉
```
`{{1}}` cliente.primeiroNome · `{{2}}` oficina.nome · `{{3}}` veiculo.modelo · `{{4}}` os.numero · `{{5}}` **o texto digitado pela recepção**
Template novo, sem corpo no banco. Regras que a tela precisa impor em `{{5}}`: não vazio, **sem quebra de linha**, sem sequência de 4 espaços, ≤ 800 caracteres. **Caminho preferido continua sendo a janela de 24 h**: se o cliente escreveu nas últimas 24 h, a Cloud API aceita texto livre e este template não é usado. O template só entra quando a janela está fechada. É também o item com maior risco de rejeição (a Meta olha com desconfiança template que é quase só variável) — se reprovar, a saída é restringir mensagem avulsa à janela de 24 h, que é a política da Meta de qualquer jeito.

### `koryumm_service_order_ready` · `service_order.ready` · UTILITY
```
Boa notícia, {{1}}! 🎉
Seu {{2}} ({{3}}) está prontinho.
Total: {{4}} · 🕐 retirada: {{5}}
Os detalhes estão no botão aqui embaixo.
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` veiculo.placa · `{{4}}` os.total · `{{5}}` oficina.horario
Botão URL "Ver os detalhes" → token de `os.link`.

### `koryumm_service_order_ready_not_collected` · `service_order.ready_not_collected` · UTILITY
```
Oi, {{1}}! 🚗 Seu {{2}} está pronto desde {{3}} e esperando você aqui na {{4}}.
Quer combinar um horário para a retirada? 🕐
Os detalhes estão no botão aqui embaixo.
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` os.prontoEm · `{{4}}` oficina.nome
Botão URL "Ver os detalhes" → token de `os.link`.

> **Mudou em 14/12/2026, e vale registrar por quê.** Este parágrafo dizia *"sem botão de
> propósito: qualquer resposta em texto já cai em `inbound.customer_replied`… um botão aqui só
> criaria um `payload` novo para o backend tratar sem ganhar nada"*. O argumento é bom — e é sobre
> botão de RESPOSTA RÁPIDA, que de fato gera um `payload`. Botão de **URL** não gera nada: é um
> link, o backend não trata coisa alguma. Ao recusar a resposta rápida, a decisão derrubou o link
> junto.
>
> O dono recebeu este aviso e resumiu: *"não tem ação, link, nem nada"*. E era o pior lugar para
> faltar — o `service_order.ready` leva o botão, e esta é a COBRANÇA que vai para quem ainda não
> foi buscar o carro, perguntando "quer combinar um horário?" sem oferecer como.

### `koryumm_service_order_waiting_parts` · `service_order.waiting_parts` · UTILITY
```
Oi, {{1}}! Seu {{2}} está esperando a chegada das peças 📦
Nova previsão: {{3}} — assim que chegarem, retomamos e te avisamos!
```
`{{1}}` cliente.primeiroNome · `{{2}}` veiculo.modelo · `{{3}}` os.previsao

### `koryumm_survey_sent` · `survey.sent` · UTILITY
```
Oi, {{1}}! De 0 a 10, quanto você recomendaria a {{2}}? ⭐
Leva 10 segundinhos e ajuda muito a gente. 🙏
```
`{{1}}` cliente.primeiroNome · `{{2}}` oficina.nome
Botão URL "Responder a pesquisa" → `https://app.mareauto.site/p/pesquisa/{{1}}`, parâmetro = token de `pesquisa.link`.
`UTILITY` porque `is_marketing = false` e a pesquisa é consequência direta de um serviço entregue. **Risco conhecido**: pesquisa de satisfação é a fronteira onde a Meta mais recategoriza. Se vier `MARKETING`, aceitar a recategorização e tratar o evento como marketing no `NotificationDispatcher` (teto semanal + opt-in) — não insistir.

### `koryumm_warranty_expiring` · `warranty.expiring` · MARKETING
```
Oi, {{1}}, um aviso de amigo 🛡️
A garantia de {{2}} do seu {{3}} vence em {{4}}.
Quer uma checagem antes, sem compromisso?
```
`{{1}}` cliente.primeiroNome · `{{2}}` garantia.descricao · `{{3}}` veiculo.modelo · `{{4}}` garantia.fim
Começava com variável. RR "Quero agendar" (`AGENDAR`, novo) + RR "Parar promoções" (`PARAR`) + rodapé.

## 6. As decisões, com o porquê

### 6.1 Cabeçalho de mídia — só onde o arquivo existe de verdade

| Evento | Cabeçalho | Por quê |
|---|---|---|
| `quote.sent` | `DOCUMENT` | O PDF do orçamento já é gerado e guardado no storage (ORC-13, `OrcamentoPdfService`, URL de 7 dias). É o anexo que o cliente guarda, imprime e mostra para o cunhado — e, agora, é **onde a itemização vive** (§7.1). |
| `quote.additional_authorization` | `DOCUMENT` | É um orçamento sendo enviado, igual ao de cima, só que do round adicional. Mesmo gerador. |
| `service_order.checkin_photos` | `IMAGE` | O evento existe para mostrar o carro na entrada. Sem foto no cabeçalho, a mensagem não tem razão de ser. |

**Não ganharam mídia** `service_order.delivered` e `payment.received`, embora "resumo" e "recibo" peçam um PDF: **esse PDF não existe no sistema**. Template com cabeçalho `DOCUMENT` é promessa de arquivo em todo envio — se não houver arquivo, a mensagem simplesmente não sai. Quando houver um gerador de resumo/recibo da OS, aí vale um template novo.

**Nota boa da migração**: a degradação "sem `Storage:PublicBaseUrl` a mídia vira texto" (NOTIFICACOES §4) **deixa de ser necessária**. A Cloud API aceita `media id` de upload direto (`POST /{phone-number-id}/media`) — não precisa de URL pública para a Meta buscar. Some o modo degradado e some o acoplamento com o storage público.

### 6.2 Botões de URL — um por link, e só onde o link já chega no evento

Links do sistema e para onde vão:

| Variável de hoje | Botão | URL do template |
|---|---|---|
| `os.link` | "Acompanhar a OS" / "Ver os detalhes" / "Ver o resumo" / "Ver o recibo" / "Ver todas as fotos" | `https://app.mareauto.site/p/os/{{1}}` |
| `orcamento.link` | "Escolher item por item" / "Ver o orçamento" / "Ver e autorizar" | `https://app.mareauto.site/p/orcamento/{{1}}` |
| `pesquisa.link` | "Responder a pesquisa" | `https://app.mareauto.site/p/pesquisa/{{1}}` |
| `link.optout` | resposta rápida "Parar promoções" (§6.3) | — |
| `link.agenda` | resposta rápida "Quero agendar" (§6.3) | — |
| `pagamento.pix` | **nenhum** — não é link, é chave de copia-e-colar; fica no corpo | — |

Critério: **botão de URL só onde o payload do evento já traz o link**. `payment.pending` e `quote.approved` não trazem `os.link` hoje, então não ganharam botão — inventar um botão obrigaria a mexer no payload do evento e um botão quebrado é pior que nenhum.

**O parâmetro é só o token**, nunca a URL inteira: na Meta a variável de botão de URL é **sufixo** do endereço fixo. Por isso `orcamento.link` precisa de rota nova: hoje é `/p/os/{token}/orcamento`, com o token no **meio**, o que não dá sufixo. Ver §7.4.

### 6.3 Opt-out de marketing — virou botão, e não é só estética

Os 6 templates `MARKETING` perderam o `Para não receber mensagens: {{link.optout}}` do corpo e ganharam:
- resposta rápida **"Parar promoções"** com `payload` = `PARAR`;
- rodapé fixo "Não quer mais receber? Toque em Parar promoções." (48 caracteres).

Por que o botão e não o link: é o padrão que a Meta recomenda e **mede** — toque no opt-out não derruba a qualidade do número como um bloqueio derruba. E `PARAR` já está em `InboundWebhookService.PalavrasDeOptOut`, então o `DesligarMarketingAsync` existente atende sem mudança de regra, desde que o webhook leia o `payload` (§7.3).
A página `/p/optout/{token}` **continua necessária** (RN-33, e-mail, link avulso na tela do cliente) — só deixa de ser o caminho principal no WhatsApp.
O mesmo raciocínio vale para `link.agenda` em `maintenance.due`: botão de URL no template é fixo e obrigatório, e o link público de agendamento é opcional por oficina — resposta rápida "Quero agendar" resolve nos dois casos.

### 6.4 Resposta rápida vs. a palavra APROVO — o ponto que decide trabalho de backend

O medo correto é: *"o texto do botão vira o texto da resposta, então o rótulo tem de casar com o que o backend reconhece"*. Na Cloud API dá para fazer melhor: **o rótulo e o `payload` são coisas separadas**.

- No **template** (`message_templates`) a resposta rápida declara só o `text` — o rótulo que o cliente lê.
- No **envio** (`POST /{phone-number-id}/messages`) cada botão recebe o seu `payload`:
  ```json
  { "type": "button", "sub_type": "quick_reply", "index": 0,
    "parameters": [ { "type": "payload", "payload": "APROVO" } ] }
  ```
- No **webhook de entrada**, o toque chega como `messages[].button` com `{ "payload": "APROVO", "text": "Aprovar tudo" }`.

Logo: o botão pode dizer "Aprovar tudo" (que é o que soa bem para o cliente) e ainda assim entregar `APROVO` ao backend — sem relaxar `PalavrasDeAprovacao`, que de propósito deixou `SIM` de fora. O que o backend precisa é **ler o `payload`** onde hoje lê `text.body`.

`payload` por botão:

| Botão | `payload` | Backend hoje |
|---|---|---|
| "Aprovar tudo" (`quote.sent`) | `APROVO` | ✅ `PalavrasDeAprovacao` |
| "Aprovo" (`quote.reminder`) | `APROVO` | ✅ |
| "Autorizo" (`quote.additional_authorization`) | `AUTORIZO` | ✅ |
| "Confirmar" (`appointment.reminder_24h`) | `CONFIRMAR` | ✅ `PalavrasDeConfirmacao` |
| "Parar promoções" (6 × marketing) | `PARAR` | ✅ `PalavrasDeOptOut` |
| "Quero agendar" (`maintenance.due`, `radar.matched`, `warranty.expiring`) | `AGENDAR` | ❌ novo |
| "Preciso remarcar" (`appointment.reminder_24h`) | `REMARCAR` | ❌ novo |

Os dois `payload` novos degradam de forma aceitável: sem tratamento específico, caem no caminho genérico (`InboundMessage` gravado + `inbound.customer_replied` para a fila), que é exatamente o que uma resposta em texto faz hoje. Não bloqueiam a migração.

O "Para aprovar TUDO, responda APROVO" **sai do corpo** de `quote.sent` (o botão diz isso melhor), mas a **palavra digitada continua valendo**: o cliente que responde "aprovo" na mão tem de seguir aprovando. Nada no backend precisa mudar para isso — só não se deve apagar o caminho de texto ao ganhar o de botão.

### 6.5 Categoria

`MARKETING` nos 6 com `is_marketing = true` (`customer.birthday`, `customer.tier_up`, `customer.vip_granted`, `maintenance.due`, `radar.matched`, `warranty.expiring`) e `UTILITY` nos outros 22. O catálogo segue o banco, não o palpite. Fronteiras a vigiar: `survey.sent` (§5) e `service_order.ready_not_collected`/`post_delivery.follow_up`, que são acompanhamento de serviço prestado e devem passar como `UTILITY`. Se a Meta recategorizar, **vale a Meta** — e o evento precisa virar marketing no `NotificationDispatcher` também, senão a oficina manda marketing sem opt-in e sem teto semanal.

## 7. O que isto exige do backend (em ordem de peso)

1. **`quote.sent` perde a lista de itens no corpo (ORC-11) e passa a depender do PDF (ORC-13).** `{{orcamento.itens}}` é multilinha e pode ser vazio; a Meta proíbe `\n` e valor vazio em parâmetro. No canal Meta o corpo manda `orcamento.itensTotal` e o PDF carrega a itemização — o que torna o PDF **obrigatório** neste envio, não opcional: sem documento, o template com cabeçalho `DOCUMENT` não sai. O `QuoteService` precisa garantir o PDF antes de enfileirar, e o envio falhar alto se não houver.
2. **`radar.matched` deixa de mandar texto livre.** A prévia humana do Radar hoje produz uma frase editável (`{{radar.sugestao}}`); na Meta ela não cabe (corpo inteiro variável, texto multilinha, e o corpo começaria e terminaria com variável). A prévia tem de virar "confira o sinal e aprove", com `radar.sinal` em frase minúscula. É mudança de **produto**, não só de código — vale confirmar com o dono antes de submeter.
3. **Webhook de entrada precisa ler botão.** O `InboundWebhookService` extrai `texto` do payload da uazapi; o webhook da Cloud API entrega `messages[].button.payload` (template) e `messages[].interactive.button_reply.id` (interativo). Mapear os dois para o mesmo `texto` normalizado (`Trim().ToUpperInvariant()`) faz `PalavrasDeAprovacao`, `PalavrasDeConfirmacao` e `PalavrasDeOptOut` funcionarem **sem alteração**. Opcional, depois: tratar `AGENDAR` e `REMARCAR`.
4. **Rota `/p/orcamento/{token}`.** A variável de botão de URL só pode ser sufixo; `/p/os/{token}/orcamento` tem o token no meio. Criar `/p/orcamento/{token}` (redirect 302 para a rota atual) e usá-la no `{{orcamento.link}}` do canal Meta. `/p/os/{token}` e `/p/pesquisa/{token}` já servem.
5. **PDF do round adicional.** Confirmar que o `OrcamentoPdfService` gera para `round > 1`; se não, `koryumm_quote_additional_authorization` não pode ser enviado (cabeçalho `DOCUMENT` sem documento).
6. **`IWhatsAppSender` ganha uma segunda implementação, e um roteador por audiência.** `WhatsAppCustomer` → Cloud API (sempre template, exceto dentro da janela de 24 h); `WhatsAppTeam` e `WhatsAppGroup` → uazapi (a Meta não envia para grupo). Isso é exatamente o que PLANO §55 previu: o `OutboxWorker` depende só da interface. O `OutboxMessage` precisa de campos novos para o envio por template: nome do template, idioma, lista ordenada de parâmetros do corpo, parâmetro do botão de URL, `payload` dos botões, e `media id`/handle do cabeçalho — o `Body` renderizado continua valendo como o que foi dito ao cliente (histórico e tela de Mensagens).
7. **Janela de 24 h é uma regra nova no despachante.** Hoje a janela é só de horário (08–20 cliente). Na Meta existe a segunda: dentro de 24 h de uma mensagem do cliente, texto livre é permitido e **não se paga template**. Vale guardar em `Customer`/`InboundMessage` o último inbound para decidir entre texto livre e template — é o que faz `service_order.manual_message` funcionar bem no dia a dia.
8. **Mensagem avulsa precisa de validação na tela** (§5, `manual_message`): não vazio, sem `\n`, sem 4 espaços seguidos, ≤ 800 caracteres — quando o envio for por template.
9. **Opt-out continua tendo página.** `/p/optout/{token}` não sai de cena; só deixa de ser citado no corpo das 6 mensagens de marketing.
10. **Domínio congelado no template.** Fechar `Storage:PublicBaseUrl` e o domínio público **antes** de submeter; trocar depois custa um ciclo de aprovação por template de botão.

## 8. Verificação feita

```bash
python -c "import json;d=json.load(open('docs/meta-templates.json',encoding='utf-8'));print(len(d),'templates');[print(t['name']) for t in d]"
```
→ `28 templates`, 28 nomes, todos `koryumm_*`.

Checagem automática (script descartável, rodado sobre o `.json`), sem nenhuma falha:
nome em `[a-z0-9_]`, prefixo `koryumm_`, unicidade, `pt_BR`, categoria válida, exatamente um `BODY`, corpo ≤ 1024, numeração `{{1}}…{{n}}` sem pular, corpo não começa nem termina com variável, sem variáveis coladas, sem 4 espaços seguidos, `example` presente e com a contagem exata de valores, nenhum exemplo vazio ou com `\n`, rodapé ≤ 60 e sem variável, cabeçalho de mídia com `header_handle`, ≤ 3 botões, ≤ 2 URL, respostas rápidas agrupadas, rótulo ≤ 25, variável de URL como sufixo e com `example`.

Conferência contra o banco: os 27 `event_key` de `auto.message_templates` (`audience='Customer'`, `channel='WhatsApp'`) têm template; o 28º é `service_order.manual_message`, que tem regra em `auto.notification_rules` e nenhum corpo semeado.
