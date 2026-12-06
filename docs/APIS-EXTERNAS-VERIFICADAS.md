# APIs externas · contratos VERIFICADOS em 06/12/2026

> Resultado de chamadas reais feitas com `curl` durante o planejamento. Quem implementa `MareAuto.Infrastructure.Services.Vehicles.*` segue ISTO (complementa `INTEGRACOES.md`; em caso de divergência, vale este arquivo porque foi medido).

## 1. FIPE — Parallelum v2 (principal) · sem chave · funcionando

Base: `https://parallelum.com.br/fipe/api/v2`. Tipos: `cars`, `motorcycles`, `trucks`. Sem autenticação (há limite de taxa não documentado: cachear 24 h).

| Chamada | Resposta real (resumida) |
|---|---|
| `GET /cars/brands` | `[{"code":"25","name":"Honda"}, …]` (code é string) |
| `GET /cars/brands/25/models` | `[{"code":"5149","name":"Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut."}, …]` (lista grande; filtrar no backend por `contains` case-insensitive sem acento) |
| `GET /cars/brands/25/models/5149/years` | `[{"code":"2013-1","name":"2013 Gasolina"}, …]` (sufixo do code: 1 gasolina, 2 álcool, 3 diesel; `32000-1` = zero km) |
| `GET /cars/brands/25/models/5149/years/2013-1` | `{"vehicleType":1,"price":"R$ 66.084,00","brand":"Honda","model":"Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.","modelYear":2013,"fuel":"Gasolina","codeFipe":"014065-1","referenceMonth":"dezembro de 2026","fuelAcronym":"G"}` |
| `GET /references` | `[{"code":"340","month":"dezembro/2026"}, …]` |

- `price` vem como texto em reais: converter para `decimal` removendo `R$`, `.` e trocando `,` por `.`.
- Código errado devolve `{"error":"recurso não encontrado para a referência informada"}` com HTTP 404-ish — tratar como "não encontrado", não como falha.
- A rota por código FIPE (`/cars/{codeFipe}/years`) NÃO respondeu nos testes; não depender dela.
- Normalização para o modelo interno `FipeVehicle { BrandCode, BrandName, ModelCode, ModelName, YearCode, ModelYear, Fuel, FuelAcronym, Price (decimal?), CodeFipe, ReferenceMonth }`.

## 2. FIPE — BrasilAPI (reserva) · instável

Base: `https://brasilapi.com.br/api/fipe`. `GET /marcas/v1/carros` respondeu (`[{"nome":"Honda","valor":"25"}]`), mas `GET /tabelas/v1` e `GET /preco/v1/{codigoFipe}` devolveram `{"message":"Fonte de dados FIPE temporariamente indisponível…"}`. Usar só como fallback de marcas/modelos, nunca como fonte primária de preço.

## 3. Prévia do modelo — Wikipedia `pageimages` · funcionando muito bem · sem chave

Obrigatório mandar `User-Agent` identificável (ex.: `MareAuto/1.0 (contato@mareauto.local)`); sem isso a Wikimedia pode recusar.

1. Tentar pt: `GET https://pt.wikipedia.org/w/api.php?action=query&prop=pageimages&piprop=thumbnail|original&pithumbsize=800&titles=Honda%20Civic&format=json&redirects=1`
   → `{"query":{"pages":{"483687":{"title":"Honda Civic","thumbnail":{"source":"https://thumb.wikimedia.org/…/960px-Honda_Civic_Hybrid….jpg","width":800,"height":462},"original":{…}}}}}`
2. Se não houver `thumbnail`, buscar em en por geração: `GET https://en.wikipedia.org/w/api.php?action=query&generator=search&gsrsearch=Honda%20Civic%20eighth%20generation&gsrlimit=1&prop=pageimages&piprop=thumbnail&pithumbsize=800&format=json`
   → `{"query":{"pages":{"18959920":{"title":"Honda Civic (eighth generation)","thumbnail":{"source":"https://thumb.wikimedia.org/…/960px-06-08_Honda_Civic_Hybrid.jpg"}}}}}`
   - Mapear ano → geração é opcional; a busca por `"{marca} {modelo} {ano}"` em en também costuma achar a geração certa.
3. Título do modelo: usar só a "família" do modelo (primeira palavra ou duas do nome FIPE: "Civic", "Corolla", "Onix", "HB20", "Strada") + marca. Guardar em `VehicleModelImage { Brand, ModelFamily, Url, Source, FetchedAt }` com cache de 30 dias. Servir pelo backend (`GET /api/vehicles/preview?brand=&model=`) devolvendo `{ url, source: "wikipedia", title }` ou 204 quando não houver.

## 4. Bandeira (logo) da marca · chain de provedores

### 4.1 SimpleIcons CDN (SVG, cor opcional) · funcionando
`GET https://cdn.simpleicons.org/{slug}` ou `/{slug}/{hexSemCerquilha}` → `image/svg+xml`, `Cache-Control: public, max-age=86400`.

Slugs testados que EXISTEM (200): `honda toyota volkswagen fiat chevrolet ford hyundai renault nissan jeep bmw audi peugeot citroen kia mitsubishi suzuki subaru volvo porsche mini tesla ram chrysler ferrari lamborghini maserati mclaren astonmartin bentley rollsroyce mg iveco scania smart seat skoda opel mahindra polestar`.

Slugs que NÃO existem (404): `mercedes mercedesbenz landrover jaguar byd chery jac dodge lexus gwm greatwall geely omoda lifan troller ds alfaromeo daihatsu ssangyong hafei effa cupra`.

### 4.2 Fallback 1: arquivo da Wikimedia Commons mapeado à mão (para as marcas sem SimpleIcons)
| Marca (nome FIPE) | URL verificada |
|---|---|
| Mercedes-Benz | `https://upload.wikimedia.org/wikipedia/commons/9/98/Mercedes-Benz_Star_%281969-1986%2C_2025-%29.svg` (thumb: `https://thumb.wikimedia.org/wikipedia/commons/thumb/9/98/Mercedes-Benz_Star_%281969-1986%2C_2025-%29.svg/330px-Mercedes-Benz_Star_%281969-1986%2C_2025-%29.svg.png`) |
| Chery / CAOA Chery | `https://upload.wikimedia.org/wikipedia/commons/b/b6/Chery_logo.svg` |
| Land Rover | `https://upload.wikimedia.org/wikipedia/en/9/9f/Land_Rover_logo_black.svg` |
| JAC | `https://upload.wikimedia.org/wikipedia/commons/d/de/New_Jac_motors_logo.png` |
| Troller | `https://upload.wikimedia.org/wikipedia/commons/b/bd/Troller_logo.png` |

A thumbnail da página da marca na Wikipedia NÃO serve como logo em geral (BYD, Jaguar, Kia, Hyundai devolveram foto de prédio/carro). Só use os arquivos acima.

### 4.3 Fallback 2: SVG gerado com as iniciais
`<svg viewBox="0 0 64 64"><circle cx="32" cy="32" r="32" fill="{corDaMarcaOuBrand}"/><text … >BYD</text></svg>` — gerado no backend, sempre funciona.

### 4.4 Clearbit (`https://logo.clearbit.com/{dominio}`) · NÃO respondeu (000) desta rede — não usar.

Servir tudo pelo backend: `GET /api/vehicles/brands/{brand}/logo` → `image/svg+xml` ou `image/png`, com cache em disco (`storage/brand-logos/`) + `Cache-Control: public, max-age=604800`. O front nunca chama CDN de terceiro diretamente.

## 5. Consulta de placa (pagos; configurável na tela de Integrações)

Não testados (exigem chave). Implementar `IPlateLookupProvider` com provedores:
- `apiplacas` — API Placas (`https://wdapi2.com.br/consulta/{placa}/{token}`; resposta tem `MARCA`, `MODELO`, `ano`, `anoModelo`, `cor`, `chassi`, `municipio`, `uf`, `extra.combustivel`, `fipe.dados[]` com `codigo_fipe`, `texto_valor`, `texto_modelo`).
- `apibrasil` — API Brasil (`POST https://gateway.apibrasil.io/api/v2/vehicles/dados` com `Authorization: Bearer`, `DeviceToken`, body `{"placa":"ABC1D23"}`).
- `none` — sem consulta; a tela cai no fluxo FIPE (marca → modelo → ano) com prévia e bandeira.

Normalizar para `VehicleLookupResult { Plate, Brand, Model, Version?, ModelYear?, ManufactureYear?, Color?, Fuel?, Chassis?, Renavam?, City?, State?, FipeCode?, FipeModelName?, FipePrice?, Source, RawJson }`. Sempre gravar `RawJson` para auditoria e para reprocessar quando o provedor mudar o formato.

## 6. uazapi (WhatsApp por sessão) — contrato do cliente real do Koryum

Header `token: <token da instância>` (NÃO `Authorization`). Base URL por oficina (ex.: `https://sua-instancia.uazapi.com`).
- `POST /send/text` body `{ "number": "5585999999999", "text": "…" }` — número só dígitos com DDI, ou JID de grupo `…@g.us` inteiro.
- `POST /send/media` body `{ "number": "...", "type": "image|document", "file": "<url ou base64>", "text": "<legenda>", "docName": "arquivo.pdf" }` (conferir na doc da instância; manter o campo `type`).
- `GET /instance/status` → estado em algum campo (`status|state|instance.status`) com valores `connected|connecting|disconnected|hibernated`; o número pareado aparece como `owner`/`jid`/`wid`/`phone` ou qualquer string com `@s.whatsapp.net`. Varrer a árvore do JSON em vez de indexar caminho fixo.
- `POST /group/list` body `{ "limit": 200, "offset": 0, "noParticipants": true }` → grupos com JID `…@g.us` e nome.
- Normalização de telefone: só dígitos; nacional (10/11 dígitos, DDD existente, celular começa com 9) ganha `55`. Copiar a lista de DDDs válidos do `WhatsAppSender.cs` do Koryum.

## 7. KyLLM — resumo do contrato (detalhes em `neohub/KyLLM-Guia.md`)

`POST {BaseUrl}/chat/completions`, `Authorization: Bearer <chave>`, body OpenAI: `{ "model": "kyllm-rapido", "messages": [...], "response_format": {"type":"json_object"}, "temperature": 0.4, "max_tokens": 4000 }`. Não mandar `max_tokens` baixo (o raciocínio conta). Resposta: `choices[0].message.content` (string; quando `json_object`, é JSON em texto). Erros: `{ "error": { "code": "...", "message": "..." } }`. Retentar só `429 limite_gateway` (2 s, 4 s, 8 s) e 5xx; `402 creditos_esgotados` → marcar integração como "sem crédito" e avisar o dono no sino; `401` → marcar "chave inválida". Chave de teste `kyllm_test_…` devolve resposta fixa (serve para o botão Testar sem gastar crédito).
