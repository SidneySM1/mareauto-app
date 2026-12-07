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

## 8. Manual e diagrama técnico (pedido do dono em 07/12/2026) — **não existe API aberta**

Verificado em 07/12/2026. O pedido foi "buscar manual, os diagramas de motos, e coisas do tipo do carro".

**Não há fonte gratuita e legal para manual de serviço, diagrama elétrico ou vista explodida.** Esse material é produto comercial licenciado: Autodata, Alldata, Mitchell1, HaynesPro, TecDoc/TecAlliance (o padrão de catálogo de peças com vista explodida usado no Brasil) e Cesvi. Catálogo de peças de moto com vista explodida é da própria montadora/concessionária. Baixar e servir esse conteúdo dentro do sistema é violação de direito autoral — risco para a oficina, não só para nós.

**Manual do proprietário** (diferente do de serviço) várias montadoras publicam aberto no site brasileiro, mas como página/PDF por modelo, sem API nem padrão de URL: dá para GUARDAR O LINK, não para consultar programaticamente.

### 8.1 O que foi verificado e funciona: NHTSA vPIC (decodificar VIN) · sem chave · grátis

```
GET https://vpic.nhtsa.dot.gov/api/vehicles/decodevinvalues/{vin}?format=json   → 200
GET https://vpic.nhtsa.dot.gov/api/vehicles/getallmakes?format=json             → 200
```

Para VIN brasileiro o retorno é POBRE, e isso foi medido, não suposto. Com `9BWZZZ377VT004251` (VW, Brasil) voltou `Make: VOLKSWAGEN`, `ModelYear: 1997`, `VehicleType: PASSENGER CAR` e `ErrorText: "8 - No detailed data available currently"` — `Model`, `DisplacementL`, `EngineCylinders`, `FuelTypePrimary` e `BodyClass` todos vazios. É banco americano: serve de APOIO para preencher marca/ano a partir do chassi, nunca de base para escolher diagrama.

### 8.2 O desenho que resolve o problema sem conteúdo pirata

A oficina **já tem** esse material — PDF no computador, foto de página de manual, print de diagrama, tabela de torque que circula no WhatsApp. O que falta não é a fonte: é um lugar organizado e achável no celular, dentro da OS, em vez de "pergunta pro Zé que ele tem no pen drive".

Módulo `tecnico` (biblioteca técnica da oficina), a construir:
- Documento = arquivo (o `IStorageService` e `/api/arquivos` já existem) **ou** link externo, com marca, modelo/família, ano de/até, motorização, categoria de veículo (pega moto) e **sistema** (freios, suspensão, elétrica, motor, injeção, transmissão).
- Busca por placa/modelo e **anexável à OS**: o mecânico abre o diagrama na baia, no celular, a partir da OS que ele já tem aberta.
- Tipos: manual de serviço, diagrama elétrico, vista explodida, tabela de torque, boletim técnico, procedimento próprio da oficina (este último é o que vira acervo da casa).
- **Integração paga opcional**, na tela de Integrações igual ao provedor de placa: se o dono assinar um fornecedor, plugamos o provedor e a busca passa a consultá-lo. Sem assinatura, o módulo funciona com o acervo da própria oficina — que é o caso de hoje.

### 8.3 Sites de REFERÊNCIA (acrescentado em 07/12/2026, a pedido do dono)

O dono reclamou, com razão: *"Manuais e diagramas só buscam no duckduck? não é possível pegar um site referência?"* — e mandou três exemplos, incluindo `manualpdf.com.br/mercedes/sprinter-2018/manual` ("esse é muito top e específico").

**`manualpdf.com.br` tem URL previsível, e isso dá LINK DIRETO em vez de busca.** Conferido em 07/12/2026:

```
GET https://www.manualpdf.com.br/{marca}/{modelo}-{ano}/manual
  /mercedes/sprinter-2018/manual  → 200
  /honda/civic-2015/manual        → 200
  /honda/cg-160-2018/manual       → 200   (moto, e o slug com espaço virou "cg-160")
  /volkswagen/gol-2012/manual     → 301 → /volkswagen   (a marca, não um 404)
```

O 301 é o que torna o link seguro: **modelo/ano que o site não tem cai na lista de manuais da MARCA**, nunca em erro.

**O nome da FIPE NÃO é o slug do site, e os aliases caem na home** — também conferido:

```
/mercedes 200 · /mercedes-benz 301 → /          (a HOME, não /mercedes)
/chevrolet 200 · /gm 301 → /
/volkswagen 200 · /vw 301 → /
```

Por isso existe o mapa `BuscasProntas.Referencias`: "Mercedes-Benz" → `mercedes`, "VW - VolksWagen" → `volkswagen`, "GM - Chevrolet" → `chevrolet`. **Marca fora do mapa não ganha link direto nem busca no site** — ganha as buscas genéricas, que sempre funcionam. Chutar slug mandaria a recepção para a home de um site de manuais, e parecer que o sistema achou o manual é pior que não oferecer o botão.

**Site da montadora: busca restrita, não URL curada.** `site:vw.com.br manual do proprietário Gol 2012`. Páginas de manual de montadora mudam de endereço e morrem; a busca restrita ao domínio não. Os domínios foram conferidos (`mercedes-benz.com.br`, `vw.com.br`, `chevrolet.com.br`, `ford.com.br`, `fiat.com.br`, `toyota.com.br`, `honda.com.br`, `hyundai.com.br`, `renault.com.br`, `nissan.com.br`, `peugeot.com.br`, `citroen.com.br`, `jeep.com.br`) — alguns devolvem **403 para `curl`** por proteção de bot, e isso é irrelevante: o domínio só entra DENTRO do `site:`, e quem o resolve é o buscador.

**Diagrama de fusíveis ganhou busca própria.** Era o resultado que o dono achou mais útil nos exemplos dele, e é procura específica, não "um diagrama qualquer": vai para a aba de imagens com `diagrama de fusíveis e relés {veículo}`.

**O que NÃO foi embarcado**: o terceiro exemplo do dono era um documento no Scribd. Conteúdo enviado por usuário, atrás de login, de origem incerta — não entra como fonte do sistema. Ele continua aparecendo na busca de imagens/web, que é onde esse tipo de material realmente vive.
