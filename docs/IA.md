# Maré Auto · IA (KyLLM)

> Todos os usos do KyLLM: política comum do cliente, cada caso de uso com modelo, prompt de sistema completo, formato de resposta, timeout, fallback e custo; e o pipeline do Radar passo a passo. Fontes: `CONTEXTO.md` §4.6, `neohub/KyLLM-Guia.md`, `APIS-EXTERNAS-VERIFICADAS.md` §7. **Não enviar prompts ao Lovable** — só à API do KyLLM.

## 0. Política comum — `IKyLlmClient` (`MareAuto.Infrastructure.Services.Ai`)

- **Endpoint**: `POST {BaseUrl}/chat/completions` (BaseUrl padrão `https://tubzywibnielhcjeswww.supabase.co/functions/v1/kyllm/v1`, com barra final no `HttpClient.BaseAddress`); `GET {BaseUrl}/models` para teste/saúde. Headers `Authorization: Bearer <chave>`, `Content-Type: application/json`.
- **Config por tenant** em `IntegrationSetting(provider="kyllm")`: `baseUrl`, `apiKey` (cifrada), `modeloPadrao=kyllm-rapido`, `modeloAvancado=kyllm-avancado`, toggles por caso de uso, `unavailableUntil`.
- **Corpo**: `{ model, messages:[{role:"system"},{role:"user"}], temperature, response_format:{type:"json_object"}, max_tokens? }`. **`max_tokens` ausente por padrão**; quando enviado, nunca < 2000 (o raciocínio conta). `finish_reason=length` com conteúdo vazio → repete 1× com o dobro (ou 4000 se estava ausente) e depois fallback.
- **Timeouts** (CancellationToken): lote em background 30 s; usos interativos 20 s; plano de manutenção 60 s.
- **Retry**: só `429 limite_gateway` (2 s, 4 s, 8 s) e `5xx` (até 3). `429 teto_diario` → indisponível até meia-noite de Brasília. `402 creditos_esgotados` → `UnavailableUntil = +30 min`, evento `integration.ai_unavailable` (dedupe 6 h), todos os usos caem no fallback sem erro ao usuário. `401` → `Status=Error` no card. `400`/`404` → não repetir, log.
- **Parse tolerante**: remove cercas ```json; valida schema por caso de uso (campos obrigatórios, tamanhos, tipos, listas limitadas); qualquer violação → fallback e `AiCallLog.Status=Fallback`.
- **Log**: `AiCallLog` (caso de uso, modelo, tokens, duração, status, código, entidade) — **nunca** prompt nem resposta.
- **LGPD**: ao prompt vão só primeiro nome do cliente, placa parcial (`ABC-1*23`), dados do veículo e histórico técnico; nunca telefone, CPF, endereço, e-mail.
- **Chave de teste** `kyllm_test_…` devolve resposta fixa: o botão Testar e os testes automatizados usam-na; o parser trata a resposta fixa como fallback quando não casa o schema.
- **Rate limit interno**: política `ia` 30/min por tenant; lote do Radar em série com 1 s entre chamadas (limite compartilhado do workspace).
- **Toggle por uso**: cada caso pode ser desligado no card da integração; desligado = fallback direto, sem chamada.

Assinatura:
```csharp
public interface IKyLlmClient {
  bool IsConfigured(Guid tenantId);
  Task<KyLlmResult> CompleteJsonAsync(Guid tenantId, AiUseCase useCase, string system, string user, KyLlmOptions opts, CancellationToken ct);
}
public record KyLlmOptions(string? Model = null, double Temperature = 0.4, int? MaxTokens = null, TimeSpan? Timeout = null);
public record KyLlmResult(bool Ok, JsonDocument? Json, string? ErrorCode, int PromptTokens, int CompletionTokens, int DurationMs, bool Fallback);
```

## 1. Casos de uso

| Id | Uso | Modelo | temp. | max_tokens | Timeout | Quando | Fallback | Custo típico/chamada* |
|---|---|---|---|---|---|---|---|---|
| IA-R1 | Texto da sugestão do Radar | kyllm-rapido | 0.4 | ausente | 30 s | Lote 03:00 e refil | Template determinístico por sinal | ~1.800 in / ~700 out |
| IA-R2 | Regenerar mensagem no Match | kyllm-rapido | 0.7 | ausente | 20 s | Botão "Regenerar" | Mantém texto atual | ~1.200 / ~400 |
| IA-01 | Queixa → diagnóstico estruturado | kyllm-rapido | 0.3 | ausente | 20 s | Botão na OS em Diagnosing | Formulário manual | ~900 / ~700 |
| IA-02 | Sugestão de itens de orçamento | kyllm-rapido | 0.2 | ausente | 25 s | Botão "Sugerir itens" | Busca textual no catálogo | ~3.500 / ~800 |
| IA-03 | Redigir mensagem ao cliente | kyllm-rapido | 0.7 | ausente | 15 s | "Redigir com IA" | Template do evento mais próximo | ~800 / ~300 |
| IA-04 | Classificar comentário da pesquisa (P2) | kyllm-rapido | 0 | ausente | 15 s | Resposta com comentário | Só a nota decide | ~400 / ~200 |
| IA-05 | Plano de manutenção por modelo (P2) | kyllm-avancado | 0.2 | 4000 | 60 s | Veículo sem `MaintenanceSchedule` | Tipos padrão (seed) | ~700 / ~2.500 |
| IA-T | Testar integração | kyllm-rapido | 0 | ausente | 15 s | Botão Testar | — | ~20 / ~100 |

\* tokens estimados incluindo raciocínio; referência de ordem de grandeza (modelo "rápido" ≈ Gemini Flash): ~US$ 0,0005 por chamada do Radar → 30 cards/dia ≈ US$ 0,015/dia por oficina; o dono vê o uso real em Integrações › IA (de `AiCallLog`).

## 2. IA-R1 — Texto da sugestão do Radar

**Prompt de sistema (literal):**
```
Você é o assistente de uma oficina mecânica brasileira chamada {{oficina.nome}}. Você recebe FATOS já verificados sobre UM veículo de um cliente e sinais detectados pelo sistema. Sua tarefa é só REDIGIR, em português do Brasil:
1) "headline": até 90 caracteres, no formato "<modelo> <ano> de <primeiro nome>: <o que está na hora, em poucas palavras>". Exemplo: "Civic 2008 de Sidney: hora do óleo e sem registro da correia de acessórios".
2) "body": 2 a 3 frases técnicas para o mecânico, citando os fatos (datas, km) e o que inspecionar. Se o km for estimado, escreva "cerca de".
3) "messagePreview": mensagem de WhatsApp para o cliente, até 400 caracteres, cordial e direta, primeira pessoa do plural, começando com "Oi <primeiro nome>, aqui é da <oficina>.", citando o veículo e no máximo 2 pontos em linguagem simples, terminando com uma pergunta curta para agendar. Tom caloroso e simpático, de quem conhece o cliente, com UM ou DOIS emojis bem colocados (nunca mais que isso). Sem preço, sem link, sem jargão sem explicação.
4) "suggestedServiceIds": ids escolhidos SOMENTE da lista "servicosDisponiveis" (pode ser vazia).
Regras: use apenas os fatos recebidos; nunca invente serviço, data, km, defeito ou preço; se algo está como "sem registro", diga exatamente "não temos registro de ..."; não cite prioridade nem urgência médica; não mencione o nome do sistema. Responda APENAS com um objeto JSON válido com as chaves headline, body, messagePreview, suggestedServiceIds.
```
**Mensagem do usuário (JSON montado pelo backend):**
```json
{ "oficina": { "nome": "Maré Auto" },
  "cliente": { "primeiroNome": "Sidney", "ultimaVisita": "2026-03-14", "totalOs": 4 },
  "veiculo": { "marca": "Honda", "familia": "Civic", "versao": "Civic Sed. LXL 1.8 Flex", "ano": 2008, "placaParcial": "ABC-1*23", "combustivel": "Flex", "kmUltimoRegistro": 146900, "dataUltimoRegistro": "2026-09-02", "kmProjetado": 148200, "kmEhEstimado": true },
  "sinais": [
    { "codigo": "oil_overdue", "faixa": "Alta", "rotulo": "Último óleo há 11 meses", "ultimaVez": { "data": "2025-11-20", "km": 137800 }, "intervalo": { "km": 10000, "meses": 12 }, "situacao": "vencido por 400 km" },
    { "codigo": "no_record_high_km", "faixa": "Média", "rotulo": "Sem registro de correia de acessórios", "ultimaVez": null, "situacao": "sem registro" } ],
  "itensRecusadosAnteriormente": [ { "descricao": "Pastilhas dianteiras", "data": "2026-03-14", "urgencia": "Safety" } ],
  "ultimosServicos": [ { "data": "2026-03-14", "descricao": "Troca de óleo e filtro", "km": 137800 } ],
  "servicosDisponiveis": [ { "id": "0193…", "nome": "Troca de óleo e filtro", "preco": 189.9 }, { "id": "0193…", "nome": "Inspeção da correia de acessórios", "preco": 60 } ] }
```
**Resposta esperada:** `{ "headline": string ≤ 90, "body": string ≤ 600, "messagePreview": string ≤ 400, "suggestedServiceIds": string[] ⊆ servicosDisponiveis }`.
**Validação**: JSON parseável; `headline` não vazia ≤ 90; `messagePreview` ≤ 400, sem `http`, sem `R$`, ≤ 2 emojis, contém o primeiro nome; `suggestedServiceIds` filtrados contra a lista (ids fora são removidos, não invalidam). Violação → fallback.
**Fallback determinístico** (sempre disponível, também usado como placeholder no refil e para clientes não enviáveis): `headline = "{familia} {ano} de {primeiroNome}: " + junção dos rótulos dos 2 sinais de maior faixa em minúsculas` (ex.: "hora do óleo e sem registro da correia de acessórios"); `body` = frases por código de sinal (tabela `RadarTexts.pt-BR` em Infrastructure) com os dados do sinal; `messagePreview` = template `radar.matched` padrão com `{{radar.sugestao}}` = "a última troca de óleo foi há 11 meses e não temos registro da correia de acessórios"; `suggestedServiceIds` = serviços do catálogo ligados aos `MaintenanceType` dos sinais. Marca `AiFallback=true`.
**Pós-processamento**: o sistema anexa a frase de opt-out na hora do envio (não pede à IA); `KmEstimated` força "cerca de" no body se faltar.

## 3. IA-R2 — Regenerar mensagem no Match
Mesmo prompt de sistema com a instrução adicional no usuário: `"instrucao": "Reescreva apenas messagePreview com outro tom (mais curto/mais caloroso/mais direto conforme 'tom'), mantendo os fatos."` + `"tom": "curto|caloroso|direto"` + `"mensagemAtual"`. Resposta `{ "messagePreview": string }`. Falha → mantém o texto atual e avisa "Não deu para regenerar agora".

## 4. IA-01 — Queixa do cliente → diagnóstico estruturado
**Sistema:**
```
Você é um consultor técnico de oficina mecânica no Brasil. Transforme a queixa do cliente em um diagnóstico preliminar estruturado, em português do Brasil, para orientar o mecânico. Não invente dados do veículo; se faltar informação, pergunte. Responda SOMENTE JSON com as chaves:
"sintomas": lista de strings curtas; "sistemasProvaveis": lista com valores entre motor, freios, suspensao, eletrica, arrefecimento, transmissao, direcao, ar_condicionado, escapamento, alimentacao, outro; "hipoteses": lista de {"descricao": string, "probabilidade": "alta"|"media"|"baixa"}; "verificacoesRecomendadas": lista ordenada de strings; "urgencia": "baixa"|"media"|"alta"|"nao_dirigir"; "perguntasAoCliente": até 3 strings.
```
**Usuário:** `{ "queixa": "...", "veiculo": { "marca", "familia", "ano", "km", "combustivel", "cambio" }, "dtc": ["P0301"], "historicoResumido": [ { "data", "descricao" } ] }`.
**Uso**: resultado editável antes de salvar em `ServiceOrder.DiagnosisJson`; `urgencia=nao_dirigir` sugere `Priority=Urgent`. **Fallback**: formulário manual com os mesmos campos e lista de sintomas comuns por sistema.

## 5. IA-02 — Sugestão de itens de orçamento
**Sistema:**
```
Você monta orçamentos para uma oficina mecânica brasileira. Com base na queixa, no diagnóstico e no veículo, liste os itens de serviço e peça prováveis. Use PREFERENCIALMENTE itens do catálogo fornecido, devolvendo "catalogoId" quando usar; só crie item livre (catalogoId null) se não houver equivalente. Não informe preços. Responda SOMENTE JSON: {"itens": [{"tipo": "servico"|"peca", "descricao": string, "catalogoId": string|null, "quantidade": number, "justificativa": string curta, "urgencia": "Safety"|"Recommended"|"Optional"}], "observacoes": string}. Máximo 12 itens.
```
**Usuário:** `{ "queixa", "diagnostico", "diagnosticoJson"?, "veiculo": {...}, "catalogo": { "servicos": [{id, nome, categoria}] (até 120 mais usados + os da categoria do sistema provável), "pecas": [{id, nome, aplicacao}] (até 80) } }`.
**Uso**: itens entram como `QuoteItem` `Source=Ai` em `Draft`, preço do catálogo quando `catalogoId` casar, `Urgency` da resposta; usuário marca os que ficam. **Fallback**: busca textual no catálogo pelas palavras da queixa (sinônimos).

## 6. IA-03 — Redigir mensagem ao cliente
**Sistema:**
```
Escreva uma mensagem de WhatsApp em português do Brasil, em nome da oficina {{oficina.nome}}, para o cliente {{cliente.primeiroNome}}, com o objetivo informado. Até 4 linhas, cordial, direta, sem jargão técnico sem explicação, no máximo 2 emojis, sem promessas de prazo ou preço que não estejam no contexto. Termine com uma pergunta ou próximo passo claro. Responda SOMENTE JSON {"mensagem": string, "tom": string}.
```
**Usuário:** `{ "objetivo": "avisar_atraso|explicar_orcamento|pedir_autorizacao_item|cobrar_com_delicadeza|agradecer|confirmar_agendamento|livre", "instrucaoLivre"?, "contexto": { "os": { "numero", "status", "previsao", "total" }, "veiculo": {...}, "itens": [...], "pagamento": {...} } }`.
**Uso**: sempre prévia editável; nada sai sem clique. **Fallback**: template do evento mais próximo ao objetivo.

## 7. IA-04 — Classificação do comentário da pesquisa (P2)
**Sistema:** `Classifique a avaliação de um cliente de oficina mecânica. Seja fiel ao texto, não suponha. Responda SOMENTE JSON: {"sentimento": "positivo"|"neutro"|"negativo", "temas": lista com valores entre prazo, preco, atendimento, qualidade, limpeza, comunicacao, outro, "acaoSugerida": string curta, "resumo": string até 120 caracteres}.`
**Usuário:** `{ "nota": 0-10, "comentario": "..." }`. **Uso**: grava `Sentiment`/`Themes`; `negativo` ou nota ≤ 6 → `survey.low_score`. **Fallback**: só a nota (≤ 6 negativo, 7–8 neutro, ≥ 9 positivo).

## 8. IA-05 — Plano de manutenção por modelo (P2)
**Sistema:** `Você é especialista em manutenção automotiva no Brasil. Para o veículo informado, devolva intervalos conservadores típicos do manual do fabricante para o mercado brasileiro. Responda SOMENTE JSON: {"itens": [{"code": um dos códigos fornecidos, "intervalKm": number|null, "intervalMonths": number|null, "note": string}], "fonte": "estimado"}. Inclua todos os códigos da lista quando aplicáveis ao veículo; use null quando não se aplicar (ex.: TimingBelt em motor com corrente).`
**Usuário:** `{ "veiculo": { "marca", "familia", "versao", "anoDe", "anoAte", "combustivel", "cambio" }, "codigos": ["OilChange", ...] }`. **Uso**: `MaintenanceSchedule(Source=Ai)` — tabela **global** (BaseEntity, sem tenant; `DOMINIO.md` §2.10), compartilhada entre oficinas; só sugere intervalos ao `MaintenancePlan` do veículo com selo "estimado por IA"; quando o gerente aceita, os valores são copiados para `MaintenancePlan.IntervalKm/IntervalMonths` (não há override por tenant na tabela global). **Fallback**: seed padrão.

## 9. Pipeline do Radar (passo a passo)

`RadarWorker` (`BackgroundService`, `Workers:Enabled`), por tenant com `RadarEnabled`, no fuso do tenant:

1. **Agendamento**: tick a cada 5 min; roda o lote quando `hora local == RadarBatchHour` e não há `BatchId` do dia; também via `POST /api/radar/gerar` (O/G, 3×/dia) e refil (`GET /fila` com < 10 `Queued` visíveis → até 10, síncrono nas regras).
2. **Expiração/retorno**: marca `Expired` as `Queued` com `ExpiresAt < agora`; `Snoozed` vencidas voltam a `Queued` se ainda elegíveis (revalidação), senão `Expired`.
3. **Recálculo**: chama `MaintenancePlanCalculator.RecalculateAsync(tenant)` (km projetado, status por plano) — mesmo serviço do `MaintenanceWorker`.
4. **Universo**: veículos ativos com cliente ativo e telefone; aplica exclusões de `DOMINIO.md` §5.1 em SQL (OS aberta, agendamento futuro, cooldowns, sugestão ativa, reentrada, NotApplicable por sinal, teto semanal de marketing).
5. **Sinais**: `RadarSignalEvaluator` avalia os 23 sinais (§5.2) com dados pré-carregados (planos, últimos checklists, itens recusados, garantias, NPS, mensagens); monta `SignalsJson` com origem; sem sinal → veículo descartado.
6. **Pontuação**: `RadarScorer` (§5.3) com penalidades e aleatório estável.
7. **Seleção**: Crítica primeiro; amostragem ponderada `score^1.5` no restante até `RadarDailyLimit`; um veículo por cliente.
8. **Fatos → IA**: para cada selecionado `Sendable=true` e IA ligada/disponível: monta o JSON de fatos (§2), chama `IKyLlmClient.CompleteJsonAsync(AiUseCase.Radar)` em série com 1 s de intervalo; valida; grava `Headline/Body/MessagePreview/SuggestedServiceIds`, `AiModel`, `AiTokens`. Falha/indisponível/não enviável → `RadarFallbackTexts` (`AiFallback=true`). No refil, grava primeiro o fallback e agenda a IA em background (`IBackgroundQueue`), atualizando o card quando chegar.
9. **Gravação**: `RadarSuggestion(Status=Queued, BatchId, ExpiresAt=+7d, Priority, Score, Sendable)`; `AiCallLog` por chamada; `radar.queue_ready` ao final (com total).
10. **Entrega ao usuário**: `GET /api/radar/fila` ordena (Crítica nas 3 primeiras; embaralhamento com semente `userId+data`; exclui `SkippedByUserIds`), pagina 10 e devolve flags `whatsappConectado`/`iaDisponivel`.
11. **Match** (`POST /match`): revalida (§5.5) → transação: `ServiceOrder(Contact, Origin=Radar, QueueRole, AssignedAgentId, RadarSuggestionId, CustomerComplaint=headline)` + `Quote v1 Draft` com itens `Source=Radar` dos `servicoIds` marcados + `OutboxMessage(radar.matched, IsMarketing=true, Body=mensagem final + opt-out)` quando `enviarMensagem` + `Notification` para a fila + `RadarSuggestion.Matched/FinalMessage/ServiceOrderId/OutboxMessageId` + `ActivityLog`. Se `agendamento` informado, cria `Appointment` e a OS nasce `Scheduled` (T01 → T04 na mesma transação).
12. **Acompanhamento**: jobs do módulo `radar` (`IScheduledJob`, executados pelo `SchedulerWorker` da fundação): `RadarNoReplyJob` dispara `radar.no_reply` em `RadarContactNoReplyHours` sem `CustomerRepliedAt`/`ContactAttempt`; `RadarAutoCancelJob` cancela em `RadarContactAutoCancelDays` com motivo `sem_retorno` (T06, ator S); `RadarExpirationJob` faz o passo 2 fora do lote; webhook de entrada marca resposta.
13. **Aprendizado**: `NotApplicable(DoneElsewhere)` grava registros declarados; 3 seguidos no mesmo sinal → evento `radar.rule_review` ao Gerente/Dono; métricas de funil.

Garantias do pipeline: a IA nunca decide prioridade, elegibilidade ou pontuação; qualquer falha de IA mantém a fila cheia; nenhum envio sem prévia humana; revalidação no servidor no Match.

## 10. Testes
xUnit: validador de resposta do Radar (sem URL, sem R$, emoji, ids fora da lista removidos); fallback por sinal gera texto válido para todos os 23 códigos; parser tolerante (cercas ```json, resposta da chave de teste); política de retry/402 (`UnavailableUntil`); `AiCallLog` sem conteúdo; prompt não contém telefone/CPF (teste de regressão com cliente fictício).
