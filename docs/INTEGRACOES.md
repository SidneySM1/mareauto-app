# Maré Auto · Integrações externas

> Cada integração: finalidade, campos de configuração (e quais são segredo), contrato HTTP exato com exemplo, normalização para o modelo interno, fallback, limites e cache. Prevalece `APIS-EXTERNAS-VERIFICADAS.md` (medido em 06/12/2026). Todos os serviços em `MareAuto.Infrastructure.Services.<Area>` com interface + implementação + `IsConfigured(tenantId)`. Config por tenant em `IntegrationSetting` (segredos cifrados por `IEncryptionService`).

## 0. Tela única e semântica comum

- `GET /api/integracoes` lista cards; `GET /api/integracoes/{provider}` devolve `config` (não secreto) + `segredos:{campo:{configurado, final4}}` — **o valor do segredo nunca sai**.
- `PUT /api/integracoes/{provider}`: `config` substitui campo a campo (ausente/`null` = não mexe; `""` = limpa); `segredos.campo`: string = novo valor cifrado, `null`/ausente = mantém, `limparSegredos:["campo"]` = apaga. Após salvar, o backend **testa sem bloquear** (`teste:{ok, detalhe}`) e atualiza `Status/StatusDetail/LastCheckedAt`.
- `IIntegrationSettingsReader.GetAsync<TConfig,TSecrets>(tenantId, provider)` decifra só dentro de Infrastructure; cache em memória 60 s invalidado no `PUT`.
- `IntegrationHealthWorker` (10 min) revalida uazapi e KyLLM; alertas `integration.session_down`/`integration.ai_unavailable` com dedupe 6 h; banner no Início para O/G.
- ActivityLog `integration.updated`/`integration.tested` sem valores de segredo; Serilog mascara `token`, `Authorization` e corpo de `/api/integracoes`.
- URLs informadas pelo usuário: `https://` obrigatório, resolução DNS bloqueando IP privado/loopback/link-local (`url_bloqueada`), sem seguir redirecionamentos.
- Cards e providers: `uazapi` WhatsApp · `kyllm` IA · `plate` Consulta de placa · `fipe` FIPE · `images` Imagens e logos · `pix` PIX · `storage` Armazenamento · `email` E-mail (P2) · `fiscal` Nota fiscal (em breve) · `webhooks` Webhooks de saída (P2) · `webpush` Web Push (P2).

## 1. WhatsApp — uazapi (`IUazapiClient`, `Services.Uazapi`)

**Finalidade**: WhatsApp por sessão (número comum pareado por QR) para cliente, equipe e grupo; estado da sessão para o banner do Radar e o worker.

**Configuração** (`config`): `baseUrl` (https, por oficina, ex.: `https://minha.uazapi.com`), `grupoJid` (de "Listar grupos"), `delayMinMs=2000`, `delayMaxMs=4000`, `maxPorMinuto=20`, `webhookUrl` (somente leitura: `https://<api>/api/webhooks/uazapi/{tenantKey}`). **Segredo**: `token` (token da **instância**; `admintoken` não é aceito nem guardado). Somente leitura: `pairedNumber`, `sessao`.

**Contrato HTTP** — header em todas as chamadas: `token: <instanceToken>` (sem `Bearer`, sem `Authorization`). Corpo JSON. Parser **tolerante** (varredura recursiva de chaves, case-insensitive), porque a uazapi não publica o envelope.
```
POST {baseUrl}/send/text
  → { "number": "5585999990000", "text": "Olá…" }        // number só dígitos com DDI; grupo = JID inteiro "1203…@g.us"
  ← 200 { "id": "3EB0…", "status": "PENDING" }  (ou messageid/key.id — procurar primeira chave id|messageid|key.id)
POST {baseUrl}/send/media
  → { "number": "5585999990000", "type": "image"|"document"|"video"|"audio", "file": "https://api/.../arquivos/abc?t=…", "text": "legenda", "docName": "os-1234.pdf" }
  ← 200 { "id": "…" }
GET  {baseUrl}/instance/status
  ← 200 { … "status": "connected" … "owner": "5585999990000@s.whatsapp.net" … }   // estado em status|state|instance.status ∈ connected|connecting|disconnected|hibernated; número em owner|jid|wid|phone|number ou qualquer string com @s.whatsapp.net (só dígitos 10–15; ignorar @g.us)
POST {baseUrl}/group/list
  → { "limit": 200, "offset": 0, "noParticipants": true }
  ← 200 [ { "JID": "1203…@g.us", "Name": "Equipe Oficina" }, … ]  // qualquer objeto com string terminada em @g.us + primeira string sem @ como nome
```
Erros: `401` → "Token inválido. Confira se é o token da INSTÂNCIA (não o token de servidor/admintoken)." (status Error, sem retry); outros `4xx` → `Failed` sem retry; `5xx`/rede/timeout (15 s) → retry do worker. Exceção carrega `(status, corpo cortado em 400 chars)`.

**Normalização de telefone** (`MareAuto.Domain.Common.Telefone.Normalizar`): só dígitos; remove `0` inicial de operadora; 10/11 dígitos com DDD válido (lista de DDDs copiada do `WhatsAppSender.cs` do Koryum) → prefixo `55`; 11 dígitos nacionais exigem 9º dígito `9` no celular; já com `55` e 12/13 dígitos → mantém; JID de grupo passa intacto. Inválido → `400 telefone_invalido`.

**Fallback**: sem configuração ou sessão ≠ `connected`: mensagens ficam `Pending` (não contam tentativa), equipe recebe in-app, Radar oferece "Registrar contato"; após 30 min fora → `integration.session_down` (in-app + e-mail; nunca pelo WhatsApp). **Limites**: ≤ 20 envios/min por instância, delay 2–4 s (feito no worker com `Task.Delay`; campo `delay` da uazapi **não** faz parte do contrato), cache do status 60 s. Aviso fixo na tela: "Use um chip dedicado da oficina; o número pode ser bloqueado pela Meta se receber denúncias."

**Webhook de entrada**: configurar no painel da uazapi a URL exibida no card (eventos de mensagem recebida). Ver `NOTIFICACOES.md` §7. A URL inclui o `tenantKey`, derivado de `Tenant.PublicTokenVersion` (rotação por `POST /api/integracoes/uazapi/webhook/rotacionar`).

**Abstração de provedor (decisão 55 de `PLANO.md` §6)**: o restante do sistema nunca vê a uazapi. `IWhatsAppSender { SendTextAsync, SendMediaAsync, GetStatusAsync, ListGroupsAsync }` fica em `MareAuto.Domain.Abstractions`; `UazapiWhatsAppSender` (`Services.Uazapi`) é a **única implementação da v1** e usa `IUazapiClient` por baixo. A implementação é escolhida por `IntegrationSetting.Provider` (`"uazapi"`); trocar de provedor no futuro = nova classe + novo valor de `Provider`, sem tocar em `OutboxWorker`, `IntegrationHealthWorker` nem nos endpoints de teste, que dependem só de `IWhatsAppSender`.

## 2. IA — KyLLM (`IKyLlmClient`, `Services.Ai`)

**Finalidade**: redação do Radar, diagnóstico estruturado, sugestão de itens, redação de mensagens, classificação de pesquisa, plano por modelo (detalhes em `IA.md`).
**Configuração**: `baseUrl` (padrão `https://tubzywibnielhcjeswww.supabase.co/functions/v1/kyllm/v1`), `modeloPadrao=kyllm-rapido`, `modeloAvancado=kyllm-avancado`, `usos:{radar:true, diagnostico:true, orcamento:true, mensagens:true, pesquisa:true, plano:false}`. **Segredo**: `apiKey` (prefixo `kyllm_test_` mostra selo "chave de teste"; `kyllm_live_` "produção"). Somente leitura: `unavailableUntil`, uso (de `AiCallLog`).
**Contrato**:
```
POST {baseUrl}/chat/completions   Authorization: Bearer <apiKey>
  → { "model": "kyllm-rapido", "messages": [{"role":"system","content":"…"},{"role":"user","content":"{…json…}"}], "temperature": 0.4, "response_format": {"type":"json_object"} }   // max_tokens ausente ou ≥ 2000
  ← 200 { "object":"chat.completion", "model":"kyllm-rapido", "choices":[{"index":0,"message":{"role":"assistant","content":"{\"headline\":…}"},"finish_reason":"stop"}], "usage":{"prompt_tokens":1812,"completion_tokens":655,"total_tokens":2467} }
GET  {baseUrl}/models  → lista de apelidos (teste/saúde; não conta no teto)
Erro: { "error": { "message": "…", "type": "…", "param": null, "code": "creditos_esgotados" } }
```
Tratamento por código: `400 json_invalido|modelo_invalido|requisicao_recusada` não repetir; `401 chave_ausente|chave_invalida` → Status Error; `402 creditos_esgotados` → `UnavailableUntil=+30 min` + alerta; `404 rota_inexistente` → URL base errada (Status Error); `429 teto_diario` → indisponível até 00:00 de Brasília; `429 limite_gateway` → retry 2/4/8 s; `500/502` → retry até 3. `finish_reason=length` com conteúdo vazio → repetir 1× com `max_tokens` dobrado.
**Fallback**: cada uso tem caminho sem IA (`IA.md` §1). **Limites**: política `ia` 30/min/tenant; lote do Radar em série com 1 s; timeouts 15–60 s por uso. Teste com chave `kyllm_test_` não gasta crédito.

## 3. Consulta de placa (`IPlateLookupProvider`, `Services.Vehicles.PlateLookup`)

**Finalidade**: preencher marca/modelo/ano/cor/chassi/FIPE pela placa na Nova entrada. Pagos, opcionais.
**Configuração**: `provedor: none|apiplacas|apibrasil` (padrão `none`), `quotaMensal` (aviso de consumo), `timeoutSegundos=12`. **Segredos**: apiplacas `token`; apibrasil `bearerToken` + `deviceToken`.
**Contratos** (não testados por exigirem chave; parser tolerante obrigatório):
```
apiplacas:  GET https://wdapi2.com.br/consulta/{PLACA}/{token}
  ← { "MARCA":"HONDA", "MODELO":"CIVIC LXL", "SUBMODELO":"…", "VERSAO":"…", "ano":"2008", "anoModelo":"2008", "cor":"PRATA", "chassi":"93HFA…", "municipio":"FORTALEZA", "uf":"CE", "placa":"ABC1D23",
       "extra": { "combustivel":"ALCOOL/GASOLINA" }, "fipe": { "dados": [ { "codigo_fipe":"014065-1", "texto_valor":"R$ 38.500,00", "texto_modelo":"Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", "ano_modelo":"2008", "score": 1 } ] } }
apibrasil:  POST https://gateway.apibrasil.io/api/v2/vehicles/dados   Authorization: Bearer <bearerToken>   DeviceToken: <deviceToken>
  → { "placa": "ABC1D23" }
  ← { "response": { "MARCA":"…", "MODELO":"…", "ano":"…", "anoModelo":"…", "cor":"…", "combustivel":"…", "chassi":"…", "municipio":"…", "uf":"…", "fipe": { "dados":[ … ] } } }
```
**Normalização → `VehicleLookupResult`** `{ Plate, Brand (Title Case), Model, ModelFamily, Version?, ModelYear?, ManufactureYear?, Color?, Fuel? (mapa de texto → FuelType: "ALCOOL/GASOLINA"→Flex, "GASOLINA"→Gasoline, "DIESEL"→Diesel, "ELETRICO"→Electric, "HIBRIDO"→Hybrid, "GNV"→Cng), Chassis?, Renavam?, City?, State?, FipeCode?, FipeModelName?, FipePrice? (texto "R$ 38.500,00" → decimal), FipeReferenceMonth?, Source, Confidence (High quando veio `codigo_fipe`; Medium quando só marca/modelo casados por nome na FIPE; Low se só marca), FetchedAt, RawJson }`. Chaves lidas case-insensitive; `fipe.dados` escolhe o item de maior `score`/primeiro. Campos ausentes = null, nunca exceção.
**Cache**: `VehicleLookupCache` por tenant e placa, 30 dias, `RawJson` íntegro (reprocessar quando o provedor mudar). **Limites**: política `lookup-placa` 20/min/tenant; aviso quando `quotaMensal` ≥ 80 %.
**Fallback**: `provedor=none` → `204`; `404 placa_nao_encontrada`; timeout/5xx → `502 provedor_indisponivel`. Em todos os casos o front segue para o FIPE manual sem erro visível (chip "Preencher manualmente").

## 4. FIPE (`IFipeClient`, `Services.Vehicles.Fipe`)

**Finalidade**: marca → modelo → ano, valor e código FIPE no cadastro; casamento por nome após consulta de placa; valor na ficha e no Radar.
**Configuração**: `enabled=true` (sem chave), `subscriptionToken` (segredo opcional; header `X-Subscription-Token` do Parallelum), `cacheHoras=24`.
**Contrato — Parallelum v2 (principal)**, base `https://parallelum.com.br/fipe/api/v2`, tipo por categoria (`cars` para Car/Pickup/Suv/LightUtility/Van, `motorcycles` para Motorcycle; `trucks` fora da v1):
```
GET /cars/brands                                        ← [ { "code":"25", "name":"Honda" }, … ]
GET /cars/brands/25/models                              ← [ { "code":"5149", "name":"Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut." }, … ]   (filtrar no backend: contains sem acento/caixa)
GET /cars/brands/25/models/5149/years                   ← [ { "code":"2013-1", "name":"2013 Gasolina" }, … ]  (sufixo 1 gasolina, 2 álcool, 3 diesel; 32000-1 = zero km)
GET /cars/brands/25/models/5149/years/2013-1            ← { "vehicleType":1, "price":"R$ 66.084,00", "brand":"Honda", "model":"Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", "modelYear":2013, "fuel":"Gasolina", "codeFipe":"014065-1", "referenceMonth":"dezembro de 2026", "fuelAcronym":"G" }
GET /references                                         ← [ { "code":"340", "month":"dezembro/2026" }, … ]
```
Erro de código → `{"error":"recurso não encontrado…"}` = não encontrado (não é falha). **A rota por código FIPE (`/cars/{codeFipe}/years`) não respondeu nos testes — não usar.**
**Reserva — BrasilAPI** (`https://brasilapi.com.br/api/fipe`): `GET /marcas/v1/carros` → `[{"nome":"Honda","valor":"25"}]`; tabelas e preço instáveis → só para marcas quando o Parallelum falhar; nunca para preço.
**Normalização → `FipeVehicle`** `{ BrandCode, BrandName, ModelCode, ModelName, ModelFamily, YearCode, ModelYear, Fuel, FuelAcronym, Price (decimal? de "R$ 66.084,00"), CodeFipe, ReferenceMonth }`. `ModelFamily` por RN-05.
**Casamento por nome** (placa sem código FIPE): normaliza acento/caixa; marca exata; modelo por Jaro-Winkler ≥ 0,85 sobre os 2 primeiros tokens; ano por `anoModelo`; `Confidence=Medium`.
**Cache**: `IMemoryCache` 24 h por rota; marcas pré-aquecidas no arranque e ao abrir o wizard. **Fallback**: Parallelum fora → BrasilAPI (marcas) → campos livres de marca/modelo/ano, `FipeValue=null`; nada bloqueia o check-in. Botão "Atualizar FIPE" na ficha chama `POST /api/vehicles/{id}/fipe/atualizar`, que refaz a consulta pelos códigos salvos (`FipeBrandCode/FipeModelCode/FipeYearCode`) e atualiza `FipeValue`/`FipeReferenceMonth` (`409 fipe_sem_codigos` quando não há códigos).

## 5. Imagens do modelo — Wikipedia pageimages (`IVehicleImageProvider`, `Services.Vehicles.Images`)

**Finalidade**: prévia do modelo no wizard, cards e Radar. **Configuração**: `enabled=true`, `idiomas=["pt","en"]`, `thumbSize=800`, `cacheDias=30`, `userAgent="MareAuto/1.0 (contato@mareauto.local)"` (obrigatório pela Wikimedia). Sem segredo.
**Contrato**:
```
1) GET https://pt.wikipedia.org/w/api.php?action=query&prop=pageimages&piprop=thumbnail|original&pithumbsize=800&titles=Honda%20Civic&format=json&redirects=1
   ← { "query": { "pages": { "483687": { "title":"Honda Civic", "thumbnail": { "source":"https://upload.wikimedia.org/…/800px-….jpg", "width":800, "height":462 }, "original": {…} } } } }
2) sem thumbnail → GET https://en.wikipedia.org/w/api.php?action=query&generator=search&gsrsearch=Honda%20Civic%202008&gsrlimit=3&prop=pageimages&piprop=thumbnail&pithumbsize=800&format=json
   ← escolher a primeira página com thumbnail cujo título contenha marca ou família
```
Título de busca = `{Marca} {ModelFamily}` (nunca o nome FIPE completo); com ano em en para achar a geração. **Normalização**: `VehicleModelImage { Brand, ModelFamily, SourceUrl, Source="wikipedia", Title, StorageKey, ContentType, Width, Height, FetchedAt, ExpiresAt }` (BaseEntity global, não por tenant — `DOMINIO.md` §1). **Cache em disco obrigatório**: na primeira consulta o backend baixa o thumbnail (≤ 800 px, timeout 8 s, User-Agent obrigatório) para `storage/vehicle-images/{brand}/{family}.jpg` via `IFileStorage` e grava `StorageKey`; a URL da Wikimedia nunca sai do backend (`CONTEXTO.md` §4.6 — sem hotlink de CDN de terceiro). Duas rotas: `GET /api/vehicles/preview/imagem?brand=&model=&year=` (**AllowAnonymous** por exceção nominal de `CONTEXTO.md` §4.4; devolve `image/*` com `Cache-Control: public, max-age=2592000`; `204` sem imagem) — é o valor de `VeiculoResumo.imagemUrl`, usado em `<img src>` no app, no Radar e nas páginas públicas `/p/*`; e `GET /api/vehicles/preview?brand=&model=&year=` (autenticada) → `{imagemUrl, source, title}` ou `204`, só para o wizard mostrar fonte/título. O front nunca chama a Wikipedia. **Fallback**: `204` → silhueta por categoria + logo; override por veículo (`PreviewImageOverridden`, arquivo próprio). **Limites**: cache 30 dias (+ cache negativo 7 dias com `StorageKey` nulo); `POST /api/integracoes/imagens/limpar-cache` apaga linhas e arquivos.

## 6. Bandeira da marca (`IBrandLogoProvider`, `Services.Vehicles.Logos`)

**Finalidade**: logo da marca em `VehiclePreview`, cards, Radar e ComboBox FIPE. **Configuração**: `simpleIcons=true`, `wikimedia=true`, `cacheDias=90`. Sem segredo. **Clearbit removido** (não respondeu).
**Chain**: 1) `GET https://cdn.simpleicons.org/{slug}` (SVG; `/{slug}/{hex}` para cor) — slugs verificados: honda toyota volkswagen fiat chevrolet ford hyundai renault nissan jeep bmw audi peugeot citroen kia mitsubishi suzuki subaru volvo porsche mini tesla ram chrysler ferrari lamborghini maserati mclaren astonmartin bentley rollsroyce mg iveco scania smart seat skoda opel mahindra polestar; **não existem**: mercedes mercedesbenz landrover jaguar byd chery jac dodge lexus gwm greatwall geely omoda lifan troller ds alfaromeo daihatsu ssangyong hafei effa cupra. 2) Mapa manual Wikimedia Commons: Mercedes-Benz → `https://upload.wikimedia.org/wikipedia/commons/9/98/Mercedes-Benz_Star_%281969-1986%2C_2025-%29.svg`; Chery/CAOA Chery → `https://upload.wikimedia.org/wikipedia/commons/b/b6/Chery_logo.svg`; Land Rover → `https://upload.wikimedia.org/wikipedia/en/9/9f/Land_Rover_logo_black.svg`; JAC → `https://upload.wikimedia.org/wikipedia/commons/d/de/New_Jac_motors_logo.png`; Troller → `https://upload.wikimedia.org/wikipedia/commons/b/bd/Troller_logo.png`. 3) SVG gerado: `<svg viewBox="0 0 64 64"><circle cx="32" cy="32" r="32" fill="#0e7490"/><text x="32" y="40" text-anchor="middle" font-size="22" font-family="system-ui" fill="#fff">BYD</text></svg>` (iniciais: até 3 letras da marca).
Tabela marca FIPE → slug em `BrandSlugs.cs` (ex.: "VW - VolksWagen" → volkswagen; "GM - Chevrolet" → chevrolet; "Kia Motors" → kia; "Citroën" → citroen). Servido por `GET /api/vehicles/brands/{brand}/logo` (`image/svg+xml`/`image/png`, `Cache-Control: public, max-age=604800`), cache em disco `storage/brand-logos/`. Nunca 404.

## 7. PIX estático (`IPixPayloadBuilder`, `Services.Payments`) — módulo Financeiro

**Finalidade**: QR/copia-e-cola na entrega, no link público (sinal) e na cobrança. Sem PSP na v1 (conciliação manual). **Configuração**: `chave` (CPF/CNPJ/e-mail/telefone/aleatória), `nomeRecebedor` (≤ 25, sem acento), `cidade` (≤ 15), `gerarComValor=true`. Sem segredo (a chave PIX é pública por natureza).
**Contrato**: nenhum externo. Payload EMV BR Code gerado localmente: `000201` + `26` (GUI `br.gov.bcb.pix` + chave) + `52040000` + `5303986` + `54<valor>` (opcional) + `5802BR` + `59<nome>` + `60<cidade>` + `62` (txid `***` ou `OS1234`) + `6304<CRC16-CCITT>`. Resposta `{copiaECola, qrSvg}` (QR desenhado no backend em SVG). **Fallback**: sem chave, a forma PIX não aparece; pagamento registrado manualmente. Fase 2: PSP (Asaas/Efí) para PIX dinâmico e conciliação.

## 8. Armazenamento (`IFileStorage`, `Services.Storage`)

**Configuração**: `provider: Local|S3`, `maxUploadMb=10`, `bucket`, `endpoint`, `region`, `publicBaseUrl`; **segredos** `accessKey`, `secretKey`. Local: `/data/uploads` (volume Docker) servido por `GET /api/arquivos/{key}?t=` com token assinado (1 h); S3-compatível (MinIO/R2/Backblaze) com URL pré-assinada (7 dias para mídia da uazapi). Imagens são comprimidas no cliente (≤ 1600 px, WebP/JPEG); thumbnails 320 px gerados no backend. Limpeza/arquivamento após 24 meses (P2).

## 9. CEP e CNPJ (sem card; sem chave)
`GET https://brasilapi.com.br/api/cep/v2/{cep}` → `{cep, state, city, neighborhood, street}`; reserva `GET https://viacep.com.br/ws/{cep}/json/` → `{logradouro, bairro, localidade, uf}`. `GET https://brasilapi.com.br/api/cnpj/v1/{cnpj}` → `{razao_social, nome_fantasia, logradouro, numero, bairro, municipio, uf, cep, ddd_telefone_1}`. Timeout 6 s; falha → digitação manual. Expostos em `GET /api/clientes/cep/{cep}` e `GET /api/clientes/cnpj/{cnpj}` (consultas, sem efeito colateral).

## 10. Fase 2 (cards presentes, implementação P2)
- **E-mail SMTP** (`IEmailSender`, `System.Net.Mail`): `host`, `porta`, `tls`, `usuario`, `remetente`; segredo `senha`; usos: convite, recuperação, alertas críticos, cópia do resumo. Sem SMTP: links na tela.
- **Webhooks de saída**: endpoints `{url https, eventos[], ativo}` + segredo `secret`; `POST` com `X-MareAuto-Event`, `X-MareAuto-Delivery`, `X-MareAuto-Timestamp`, `X-MareAuto-Signature: sha256=HMAC-SHA256(secret, timestamp + "." + corpo)`; retry 1/5/30; `410` desativa; bloqueio SSRF.
- **Web Push**: chaves VAPID geradas pelo backend; opt-in por usuário no Perfil; eventos do mecânico (OS atribuída, peça separada, aprovação).
- **Nota fiscal**: card "em breve" explicando os campos manuais da OS (`FiscalDocument*`); emissão integrada fora do escopo.

## 11. Segurança transversal
`IEncryptionService` AES-256-CBC (IV por valor; chave derivada por HKDF-SHA256 de `Encryption:Key`; rotação com `Encryption:PreviousKey` e comando `dotnet run -- recrypt`); arranque falha com `Encryption:Key` < 32 chars. `HttpClient` nomeado por provedor com timeouts (uazapi 15 s, KyLLM por uso, placa 12 s, FIPE 10 s, Wikipedia 8 s, logos 8 s, CEP 6 s), `AllowAutoRedirect=false` para URLs do usuário, User-Agent `MareAuto/1.0`. Rate limits em `LimiteDeRequisicoes.cs` (REQUISITOS FUN-10). Nenhum segredo em log, ActivityLog ou resposta.

## 12. Testes (xUnit)
Parser tolerante da uazapi (3 formatos de `/instance/status`, `group/list` envelopado); `UazapiWhatsAppSender` cumpre `IWhatsAppSender` (mapeamento de erros 401/4xx/5xx para `SendResult`); `OutboxWorker` com `IWhatsAppSender` fake (nenhuma referência a `IUazapiClient` fora de `Services.Uazapi`); normalização de telefone (DDDs, 9º dígito, grupo); `VehicleLookupResult` a partir de amostras apiplacas/apibrasil (campos ausentes → null); `FipeVehicle` (preço "R$ 66.084,00" → 66084.00; `32000-1` zero km); `ModelFamily` ("Civic Sed. LXL…" → "Civic"; "208 Allure" → "208 Allure"; "HB20 1.0" → "HB20"); chain de logos (slug existente, mapa Wikimedia, iniciais); BR Code com CRC16 válido; `PUT` de integração (null/""/limpar); bloqueio de URL privada.
