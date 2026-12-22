# Maré Auto · Contrato REST

> Contrato completo da API (`MareAuto.API`). Um arquivo por módulo em `Endpoints/<Modulo>/<Modulo>Endpoints.cs : IEndpointModule`; grupo `/api/<modulo>` com `RequireAuthorization()`; rotas públicas em `/api/public/...` com `AllowAnonymous` e token opaco. DTOs `record` em `Endpoints/<Modulo>/Dtos.cs`.

## 0. Convenções

- **Autenticação**: `Authorization: Bearer <access>`; claims `sub`, `tenant_id`, `role`, `name`, `email`, `jti` (`MapInboundClaims=false`). Helper `Usuario.TryTenant/UserId/Role`.
- **Permissão**: cada rota lista a chave de `Permissoes` (REQUISITOS §3). Falta de permissão → `403 {"error":"Você não tem permissão para esta ação.","code":"sem_permissao"}`.
- **JSON**: `camelCase`; datas ISO-8601 UTC (`2026-12-06T14:03:00Z`); datas sem hora `2026-12-06`; horas `08:00`; dinheiro número decimal (`189.9`); ids Guid; enums como string (valores de `DOMINIO.md` §7); km inteiro.
- **Paginação**: query `page` (1), `pageSize` (20, máx. 100), `sort` (`campo` ou `-campo`), `q` (busca livre). Resposta `{ "items": [...], "total": 123, "page": 1, "pageSize": 20 }`.
- **Erros**: sempre `{ "error": "mensagem em português dizendo o que fazer", "code": "snake_case" }`; validação de vários campos acrescenta `"fields": { "placa": "Placa inválida. Use AAA-9999 ou AAA9A99." }`. Códigos comuns: `400 validacao`, `401 nao_autenticado`, `403 sem_permissao`, `403 modulo_desligado`, `404 nao_encontrado`, `409 conflito_edicao`, `409 transicao_invalida`, `413 arquivo_grande`, `429 muitas_requisicoes` (+ `retryAfter` segundos), `502 provedor_indisponivel`.
- **Concorrência**: entidades com `xmin` devolvem `rowVersion` (uint) e exigem o mesmo valor no `PUT`/ações de edição; divergência → `409 conflito_edicao`.
- **Flags de módulo**: rota de módulo desligado → `403 modulo_desligado`.
- **Idempotência**: ações que criam mensagens aceitam header `Idempotency-Key` (opcional; 24 h).
- **ActivityLog**: todo `POST/PUT/PATCH/DELETE` grava; não há rota de escrita sem log.
- **Rate limit** (política): `api` padrão; `auth` em `/api/auth/*`; `public` em `/api/public/*`; `integracoes-teste`; `ia`; `lookup-placa`; `upload`.

Objetos resumidos reutilizados nas respostas:
```json
"ClienteResumo":  { "id": "…", "nome": "Sidney Mota", "telefone": "5585999990000", "telefoneMascarado": "(85) 9****-0000", "temWhatsApp": true, "tipo": "Individual" }
"VeiculoResumo":  { "id": "…", "placa": "ABC1D23", "placaFormatada": "ABC-1D23", "formatoPlaca": "Mercosul", "marca": "Honda", "modelo": "Civic Sed. LXL 1.8 Flex", "familia": "Civic", "anoModelo": 2008, "cor": "Prata", "kmAtual": 146900, "imagemUrl": "/api/vehicles/preview/imagem?brand=Honda&model=Civic&year=2008", "logoUrl": "/api/vehicles/brands/Honda/logo" }
"UsuarioResumo":  { "id": "…", "nome": "João", "papel": "Mechanic", "avatarUrl": null, "cor": "#0e7490" }
"OsResumo":       { "id": "…", "numero": 1234, "status": "InProgress", "statusRotulo": "Em execução", "origem": "WalkIn", "cliente": ClienteResumo, "veiculo": VeiculoResumo, "mecanico": UsuarioResumo, "prazo": "2026-12-07T18:00:00Z", "atrasada": false, "clienteAguardando": false, "total": 1289.9, "temOrcamentoPendente": false, "atualizadoEm": "…" }
```

## 1. Autenticação e provisionamento (`/api/auth`, `/api/admin`) — módulo `fundacao`

| Método | Rota | Acesso | Descrição |
|---|---|---|---|
| POST | `/api/auth/login` | anônimo (`auth`) | E-mail + senha → tokens |
| POST | `/api/auth/refresh` | anônimo (`auth`) | Troca refresh por novo par; o antigo é revogado |
| POST | `/api/auth/logout` | autenticado | Revoga o refresh informado |
| GET | `/api/auth/me` | autenticado | Usuário, papel, tenant, settings resumidas, permissões efetivas |
| POST | `/api/auth/recuperar-senha` | anônimo (`auth`) | `{email}` → sempre 204 (não revela existência); envia `team.password_reset` |
| POST | `/api/auth/redefinir-senha` | anônimo (`auth`) | `{token, novaSenha}` |
| GET | `/api/auth/convite/{token}` | anônimo | Dados do convite (oficina, papel, nome) ou `404 convite_invalido` / `410 convite_expirado` |
| POST | `/api/auth/convite/{token}/aceitar` | anônimo (`auth`) | `{nome, senha}` → ativa usuário e devolve tokens |
| POST | `/api/admin/tenants` | header `X-Admin-Key` | Cria oficina + Owner + seed |

```json
// POST /api/auth/login
{ "email": "demo@mareauto.local", "senha": "Demo@123" }
// 200
{ "accessToken": "eyJ…", "expiresIn": 28800, "refreshToken": "b64url…", "usuario": { "id": "…", "nome": "Sidney", "email": "…", "papel": "Owner", "tenantId": "…", "oficina": "Maré Auto Demo" } }
// 401 { "error": "E-mail ou senha incorretos.", "code": "credenciais_invalidas" } · 403 { "error": "Usuário desativado. Fale com o gerente.", "code": "usuario_inativo" }

// GET /api/auth/me → 200
{ "usuario": UsuarioResumo, "tenant": { "id": "…", "nome": "Maré Auto Demo", "timezone": "America/Sao_Paulo", "logoUrl": null, "telefone": "5585…" }, "modulos": { "estoque": false, "financeiro": false, "comissao": false, "pesquisa": true, "radar": true, "filiais": false }, "permissoes": ["os.criar", "os.checkin", "…"] }

// POST /api/admin/tenants
{ "nome": "Oficina do Zé", "nomeFantasia": "Zé Autocenter", "cnpj": "12345678000199", "telefone": "5585999990000", "timezone": "America/Sao_Paulo", "owner": { "nome": "José", "email": "ze@oficina.com", "telefone": "5585999990001" } }
// 201 { "tenantId": "…", "slug": "ze-autocenter", "conviteUrl": "https://app/convite/…", "conviteExpiraEm": "…" }
// 401 { "code": "admin_key_invalida" } · 409 { "code": "email_ja_cadastrado" }
```

## 2. Equipe (`/api/equipe`) — módulo `equipe`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/equipe` | `equipe.ver` | Lista (`q`, `papel`, `ativo`) |
| GET | `/api/equipe/{id}` | `equipe.ver` ou próprio | Detalhe |
| POST | `/api/equipe/convites` | `equipe.convidar` | `{nome, email, telefone?, papel}` → `{usuarioId, conviteUrl, expiraEm}`; Manager não cria `Owner` (`400 papel_nao_permitido`) |
| POST | `/api/equipe/{id}/reenviar-convite` | `equipe.convidar` | Novo token (7 dias) |
| PUT | `/api/equipe/{id}` | `equipe.editar` | Nome, papel, telefone, especialidades, comissão padrão, cor, filial |
| PATCH | `/api/equipe/{id}/ativo` | `equipe.editar` | `{ativo}`; último Owner ativo não pode ser desativado (`400 ultimo_owner`) |
| GET/PUT | `/api/equipe/perfil` | próprio | Nome, avatar, telefone, `preferencias:{tema, densidade}` (→ `AppUser.PreferencesJson`), notificar por WhatsApp |
| PUT | `/api/equipe/perfil/senha` | próprio | `{senhaAtual, novaSenha}` |
| POST | `/api/equipe/{id}/reatribuir-os` | `execucao.reatribuir_lote` | `{paraUsuarioId, data?}` → `{reatribuidas: 4}`; dispara `service_order.assigned` |
| GET/PUT | `/api/equipe/perfil/notificacoes` | próprio (P2) | Preferências por evento |

## 3. Configurações (`/api/configuracoes`) — módulo `configuracoes`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/configuracoes` | autenticado | `{ oficina, modulos, parametros, termos, chipsQueixa }` (todos os campos de `DOMINIO.md` §2.2); leitura liberada a todos para o front esconder campos |
| PUT | `/api/configuracoes/oficina` | `configuracoes.editar` | Nome, fantasia, CNPJ, endereço, telefone, fuso, logo |
| PUT | `/api/configuracoes/modulos` | `configuracoes.modulos` (Owner) | `{estoque, financeiro, comissao, pesquisa, radar, filiais}`; desligar Estoque com reservas abertas → `409 estoque_com_reservas` (lista) |
| PUT | `/api/configuracoes/parametros` | `configuracoes.editar` | Parâmetros numéricos/horários (validação de faixas: `RadarDailyLimit` 10–100 etc.) |
| PUT | `/api/configuracoes/termos` | `configuracoes.editar` | `{termoCheckIn, termoEntrega}` (≤ 8000 chars; variáveis permitidas) |
| PUT | `/api/configuracoes/chips-queixa` | `configuracoes.editar` | `string[]` ≤ 20 |
| GET/POST/PUT/DELETE | `/api/configuracoes/baias[/{id}]` | `configuracoes.editar` | Baias |
| GET/PUT | `/api/configuracoes/horarios` | `configuracoes.editar` | 7 dias |
| GET/POST/PUT/DELETE | `/api/configuracoes/checklists[/{id}]` | `configuracoes.editar` | Templates com itens aninhados `{nome, tipo:"CheckIn|Inspection", obrigatorioNoPronto, itens:[{rotulo, grupo, maintenanceTypeId?, catalogoId?, posicaoPneu?}]}` |
| POST | `/api/configuracoes/checklists/restaurar-padrao` | `configuracoes.editar` | Recria templates do sistema que faltam |

## 4. Clientes (`/api/clientes`) — módulo `clientes`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/clientes` | `clientes.ver` | Paginado; `q` (nome/telefone/documento/placa), `tipo`, `tag`, `semVisitaDesde` |
| GET | `/api/clientes/por-telefone?telefone=` | `clientes.ver` | `200 ClienteResumo + veiculos[]` ou `204` |
| GET | `/api/clientes/{id}` | `clientes.ver` | Ficha completa (dados, contatos, consentimentos vigentes, veículos, resumo: OS abertas, última visita, ticket médio, NPS médio, saldo em aberto se Financeiro) |
| POST | `/api/clientes` | `clientes.editar` | Cria (mínimo `{nome, telefone}`); duplicidade de telefone devolve `201` com `avisos:["Já existe cliente com este telefone: Maria (…)"]` |
| PUT | `/api/clientes/{id}` | `clientes.editar` | Dados completos |
| PATCH | `/api/clientes/{id}/ativo` | `clientes.editar` | |
| GET/POST/PUT/DELETE | `/api/clientes/{id}/contatos[/{contatoId}]` | `clientes.editar` | Contatos PJ |
| GET | `/api/clientes/{id}/consentimentos` | `clientes.ver` | Histórico |
| POST | `/api/clientes/{id}/consentimentos` | `clientes.editar` | `{canal:"WhatsApp", finalidade:"Marketing", concedido:true, evidencia:"Autorizou por telefone em 06/12"}` |
| GET | `/api/clientes/{id}/mensagens` | `clientes.ver` | Outbox do cliente (paginado) |
| GET | `/api/clientes/{id}/lgpd/exportar` | `clientes.exportar` | JSON com tudo do cliente |
| POST | `/api/clientes/{id}/lgpd/anonimizar` | `clientes.anonimizar` | `{confirmacao:"ANONIMIZAR"}` → 204 |
| POST | `/api/clientes/{id}/veiculos/{veiculoId}/transferir` | `clientes.editar` | `{paraClienteId}` |
| GET | `/api/clientes/importacao/modelo` | `clientes.editar` | CSV modelo |
| POST | `/api/clientes/importacao/previa` | `clientes.editar` | multipart → `{colunas, mapeamentoSugerido, linhas: 120, erros:[{linha, campo, mensagem}]}` |
| POST | `/api/clientes/importacao` | `clientes.editar` | `{arquivoId, mapeamento}` → `{clientes: 118, veiculos: 130, registros: 95, ignorados: 2}` |
| GET | `/api/clientes/cep/{cep}` | autenticado | Proxy BrasilAPI/ViaCEP → `{logradouro, bairro, cidade, uf}` ou `404 cep_nao_encontrado` |
| GET | `/api/clientes/cnpj/{cnpj}` | autenticado | Proxy BrasilAPI → `{razaoSocial, fantasia, endereco…}` |

```json
// POST /api/clientes
{ "nome": "Sidney Mota", "telefone": "(85) 99999-0000", "temWhatsApp": true, "tipo": "Individual", "documento": "12345678909", "email": null, "origem": "Passante" }
// 201 { "id": "…", "nome": "Sidney Mota", "telefone": "5585999990000", "temWhatsApp": true, "consentimentos": { "transacional": true, "marketing": false }, "avisos": [] }
// 400 { "error": "CPF inválido. Confira os dígitos.", "code": "validacao", "fields": { "documento": "CPF inválido." } }
// 409 { "error": "Já existe um cliente com este CPF.", "code": "documento_duplicado", "clienteId": "…" }
```

### 4.1 Público — opt-out (`/api/public/optout/{token}`) — AllowAnonymous, política `public`, módulo `clientes`

Token de escopo `optout` (FUN-11) sobre `Customer.PublicTokenVersion`; usado por `{{link.optout}}` em toda mensagem de marketing (RN-33), pela palavra SAIR do webhook e por "Não quero receber mensagens" em `/p/os/{token}`. Vive em `clientes` (Onda 1, sempre ligado) porque a Onda 1 já envia marketing (`radar.matched`, `maintenance.due`, `warranty.expiring`).

| Método | Rota | Descrição |
|---|---|---|
| GET | `/api/public/optout/{token}` | `{cliente:{primeiroNome}, oficina:{nome, logoUrl}, marketingAtivo, transacionalAtivo}` · `404 link_invalido` |
| POST | `/api/public/optout/{token}` | `{marketing:false, transacional?:false}` → grava `CustomerConsent` (`Source=PublicLink`, `Ip`), recalcula flags, dispara `customer.opted_out` → `{ok:true}` |

## 5. Veículos (`/api/vehicles`) — módulo `veiculos`

Rotas de dados de veículo mantêm o prefixo `/api/vehicles` exigido por `CONTEXTO.md` §4.6 (`/preview`, `/preview/imagem`, `/brands/{brand}/logo`). As duas rotas de imagem (`/preview/imagem`, `/brands/{brand}/logo`) são `AllowAnonymous` por exceção nominal (`CONTEXTO.md` §4.4): servem `<img src>` nas páginas internas e públicas `/p/*`; não devolvem dado de cliente. Os endpoints de teste `/api/integracoes/{placa,fipe,imagens}/*` (§16) também pertencem a este módulo (arquivo `Endpoints/Vehicles/IntegracoesVeiculosEndpoints.cs`).

**Foto real do carro (VEI-09).** `VeiculoResumo.imagemUrl` passa a ser, nesta ordem: a foto escolhida à mão → a melhor foto de check-in do carro → a prévia do modelo. As duas primeiras são arquivos do tenant e saem **com `?t=` assinado** (`IFileStorage.GetUrl`, 1 h), porque `GET /api/arquivos/{key}` autoriza por token na query OU por sessão — e um `<img src>` não manda `Authorization`. Por isso o mapeador recebe o `IFileStorage` (`API/Common/ImagemDoCarro.cs`) em vez de montar a URL sozinho. Nas páginas públicas a foto não sai por aí: lá vale `/api/public/os/{token}/anexos/{id}`, a rota por token do próprio link do cliente.

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/vehicles` | `veiculos.ver` | Paginado; `q`, `clienteId`, `status`, `planoStatus` (`Overdue`, `DueSoon`). Cada linha traz `fotoUrl` (foto REAL do carro, assinada, ou `null`) e `fotos[]` (até 4 da mesma entrada, com `anguloRotulo` e `osNumero`) — VEI-09 |
| GET | `/api/vehicles/por-placa/{placa}` | `veiculos.ver` | `200 { veiculo: VeiculoResumo, cliente: ClienteResumo, osAberta: OsResumo|null, ultimaVisita }` ou `204` |
| GET | `/api/vehicles/{id}` | `veiculos.ver` | Ficha (dados, FIPE, km e histórico, plano preventivo com status por tipo, garantias vigentes, OS, sugestões do Radar) + `fotoUrl` e `fotos[]` (até 12 fotos de entrada, da mais nova para a mais velha) — VEI-09 |
| POST | `/api/vehicles` | `veiculos.editar` | Cria (mínimo `{clienteId, categoria, marca, modelo}` + placa opcional) |
| PUT | `/api/vehicles/{id}` | `veiculos.editar` | |
| PATCH | `/api/vehicles/{id}/status` | `veiculos.editar` | `{status:"Sold", motivo?}` |
| PATCH | `/api/vehicles/{id}/radar` | `veiculos.editar` | `{excluido:true, motivo}` |
| POST | `/api/vehicles/{id}/km` | `veiculos.editar` | `{km, origem:"Manual", correcao?:true, motivoCorrecao?}` → `{aviso?: "Km menor que o último registrado (146.900)."}` quando sem `correcao` (não grava) ou grava com `IsCorrection` |
| GET | `/api/vehicles/{id}/km` | `veiculos.ver` | Histórico |
| POST | `/api/vehicles/{id}/imagem` | `veiculos.editar` | multipart → override da prévia; grava também `PhotoStorageKey` (a escolha à mão É a foto real do carro) e bloqueia o recálculo automático |
| POST | `/api/vehicles/{id}/fipe/atualizar` | `veiculos.editar` | Refaz a consulta FIPE pelos códigos salvos (`FipeBrandCode/FipeModelCode/FipeYearCode`) → atualiza `FipeValue`, `FipeReferenceMonth` e devolve `{valor, mesReferencia, anterior}`; `409 fipe_sem_codigos` quando o veículo não tem códigos; `502 provedor_indisponivel` |
| GET | `/api/vehicles/lookup/{placa}` | `veiculos.consultar_placa` (`lookup-placa`) | `200 VehicleLookupResult` · `204` sem provedor · `404 placa_nao_encontrada` · `502 provedor_indisponivel` |
| GET | `/api/vehicles/fipe/marcas?categoria=Car` | autenticado | `[{id:"25", label:"Honda", logoUrl:"/api/vehicles/brands/Honda/logo"}]` |
| GET | `/api/vehicles/fipe/marcas/{marca}/modelos?categoria=&q=` | autenticado | `[{id:"5149", label:"Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", familia:"Civic"}]` filtrado no backend sem acento |
| GET | `/api/vehicles/fipe/marcas/{marca}/modelos/{modelo}/anos?categoria=` | autenticado | `[{id:"2013-1", label:"2013 Gasolina"}]` |
| GET | `/api/vehicles/fipe/marcas/{marca}/modelos/{modelo}/anos/{ano}?categoria=` | autenticado | `FipeVehicle` |
| GET | `/api/vehicles/preview?brand=&model=&year=` | autenticado | `200 { imagemUrl:"/api/vehicles/preview/imagem?…", source:"wikipedia", title }` ou `204`; `model` = família. Só para o wizard exibir fonte/título; **nunca** devolve URL da Wikimedia |
| GET | `/api/vehicles/preview/imagem?brand=&model=&year=` | anônimo | Devolve `image/*` do cache em disco (`VehicleModelImage.StorageKey`, `storage/vehicle-images/`), `Cache-Control: public, max-age=2592000` (30 dias); primeira chamada baixa e grava; `204` quando não houver imagem (front usa silhueta por categoria + `BrandLogo`). É o valor de `VeiculoResumo.imagemUrl`; funciona em `<img src>` e nas páginas `/p/*` |
| GET | `/api/vehicles/brands/{brand}/logo` | anônimo | `image/svg+xml`/`image/png`, `Cache-Control: public, max-age=604800`; nunca 404 (SVG de iniciais) |

```json
// GET /api/vehicles/lookup/ABC1D23 → 200
{ "plate": "ABC1D23", "brand": "Honda", "model": "Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", "modelFamily": "Civic", "version": null, "modelYear": 2008, "manufactureYear": 2008, "color": "Prata", "fuel": "Flex", "chassis": "93HFA66…", "renavam": null, "city": "Fortaleza", "state": "CE", "fipeCode": "014065-1", "fipeModelName": "Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", "fipePrice": 38500.00, "fipeReferenceMonth": "dezembro de 2026", "source": "apiplacas", "confidence": "High", "fetchedAt": "…", "fromCache": false }

// GET /api/vehicles/fipe/marcas/25/modelos/5149/anos/2008-3?categoria=Car → 200 (FipeVehicle)
{ "brandCode": "25", "brandName": "Honda", "modelCode": "5149", "modelName": "Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", "modelFamily": "Civic", "yearCode": "2008-3", "modelYear": 2008, "fuel": "Flex", "fuelAcronym": "G", "price": 38500.00, "codeFipe": "014065-1", "referenceMonth": "dezembro de 2026" }

// POST /api/vehicles
{ "clienteId": "…", "categoria": "Car", "placa": "ABC-1D23", "marca": "Honda", "modelo": "Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", "familia": "Civic", "anoModelo": 2008, "anoFabricacao": 2008, "cor": "Prata", "combustivel": "Flex", "kmAtual": 146900, "fipe": { "codigo": "014065-1", "valor": 38500.00, "mesReferencia": "dezembro de 2026", "marcaCodigo": "25", "modeloCodigo": "5149", "anoCodigo": "2008-3" }, "chassi": null, "temCorreiaDentada": true }
// 201 VeiculoResumo + { "planoPreventivo": [{ "tipo": "OilChange", "status": "NoRecord" }, …] }
// 409 { "error": "Já existe um veículo ativo com a placa ABC-1D23 (cliente Maria).", "code": "placa_duplicada", "veiculoId": "…" }
```

## 6. Catálogo (`/api/catalogo`) — módulo `catalogo`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/catalogo/busca?q=&tipos=servico,peca,kit&limite=20` | `catalogo.ver` | `[{ tipo:"servico|peca|kit", id, codigo, nome, preco, minutos?, saldo? (só Estoque), garantiaDias?, maintenanceTypeId? }]` ordenado por `usageCount`; custo de peça só com `catalogo.ver_custo_peca` |
| GET/POST/PUT | `/api/catalogo/servicos[/{id}]` | `catalogo.ver` / `catalogo.editar` | CRUD; `PATCH …/ativo` |
| GET/POST/PUT | `/api/catalogo/pecas[/{id}]` | idem | Campos de estoque ignorados quando `StockEnabled=false` |
| GET/POST/PUT | `/api/catalogo/kits[/{id}]` | idem | `{codigo, nome, itens:[{servicoId?|pecaId?, quantidade}]}` |
| POST | `/api/catalogo/reajuste` | `catalogo.reajustar` | `{alvo:"servicos|pecas", percentual: 8.5, categoria?, previa:true}` → lista antes/depois; `previa:false` aplica |
| POST | `/api/catalogo/restaurar-padrao` | `catalogo.editar` | Adiciona serviços/kits padrão que faltam → `{servicosCriados, kitsCriados}` |
| GET/POST/PUT | `/api/catalogo/fornecedores[/{id}]` | `catalogo.ver` / `catalogo.editar` | `Supplier` (CAT-06): `{nome, documento?, telefone?, email?, contato?, prazoEntregaDias?, observacoes?}`; `GET` aceita `q`, `ativo`; `PATCH …/ativo`. Usado pelo seletor de fornecedor do item `ThirdParty` (§8) e pelas compras (§17) |

## 7. Ordem de serviço (`/api/os`) — módulo `os`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/os` | `os.ver` | Paginado; `status[]`, `mecanicoId`, `baiaId`, `origem`, `de`, `ate`, `clienteAguardando`, `q`, `fechadas=true` |
| GET | `/api/os/kanban` | `os.ver` | `{ colunas: [{ status, total, itens: OsResumo[] (até 50) }] }` nos 9 status abertos |
| GET | `/api/os/{id}` | `os.ver` (p) | Detalhe completo: dados, check-in, quote vigente e versões, itens, work logs abertos, pedidos de peça, anexos, aceites, tentativas de contato, garantias, pagamentos (se Financeiro), `acoesPermitidas: ["enviar_orcamento","cancelar"]`, `transicoesPermitidas: ["QuoteSent","Cancelled"]`, `linkPublico` |
| POST | `/api/os/entrada` | `os.criar` | **Nova entrada** (wizard) — ver exemplo. Fotos do passo 4 sobem antes por `POST /api/arquivos` (§23) e entram em `arquivos[]` → convertidas em `Attachment(Stage=CheckIn, Slot, UploadStatus=Uploaded)`; `fotosPendentes` reserva ids só para fotos ainda não enviadas (offline/rede lenta). `garantiaOsId`/`garantiaItemIds` (vindos de `/garantia/abrir`) criam a OS com `Origin=Warranty` |
| POST | `/api/os/contato` | `os.criar` | `{clienteId, veiculoId, queixa, filaPapel?, responsavelId?}` → OS `Contact` manual |
| PUT | `/api/os/{id}` | `os.ver`+edição por campo | Queixa, prioridade, `clienteAguardando`, baia, notas internas, nota fiscal (`{fiscal:{tipo, numero, emitidaEm, url}}`) |
| POST | `/api/os/{id}/transicao` | conforme T01–T29 | `{para:"Ready", motivo?, justificativa?, dados?}` → aplica máquina de estados; `409 transicao_invalida` com `{motivos:["2 itens aprovados não foram concluídos nem justificados"]}` |
| POST | `/api/os/{id}/atribuir` | `os.atribuir` | `{mecanicoId, baiaId?}` → `service_order.assigned` |
| POST | `/api/os/{id}/prazo` | `os.alterar_prazo` | `{prazo, motivo}` → `service_order.eta_changed` |
| GET/PUT | `/api/os/{id}/checkin` | `os.checkin` | Check-in completo: `{km, combustivel(0-8), itensDeixados, observacoes, clientePresente, avarias:[{zona, tipo, severidade, descricao?, preExistente, anexoId?}], concluir:true}`; `concluir` zera `CheckInIncomplete` |
| POST | `/api/os/{id}/checkin/aceite` | `os.checkin` | `{nomeAssinante, assinaturaBase64?, consentimentoMarketing: true}` → `AcceptanceRecord` CheckIn |
| POST | `/api/os/{id}/diagnostico` | `os.diagnosticar` | `{texto, dtc?: ["P0301"], diagnosticoJson?}` |
| POST | `/api/os/{id}/diagnostico/estruturar` | `os.diagnosticar` (`ia`) | IA-01 → `{sintomas[], sistemasProvaveis[], hipoteses[], verificacoes[], urgencia, perguntas[]}` ou `{fallback:true}` |
| GET/POST | `/api/os/{id}/notas` | `os.notas` | `{texto, visibilidade:"Internal|Customer"}` |
| GET/POST | `/api/os/{id}/contatos` | `os.contato_registrar` | `ContactAttempt` `{canal, resultado, nota?, proximaTentativa?}`; `resultado=WantsSchedule` devolve `sugestao:"agendar"` |
| GET | `/api/os/{id}/timeline` | `os.ver` | Eventos mesclados (status, mensagens com estado, aceites, fotos, apontamentos, notas, contatos) ordem inversa |
| POST | `/api/os/{id}/anexos` | `os.ver` (p) (`upload`) | multipart `arquivo`, `stage`, `slot?`, `legenda?`, `visivelCliente?`, `quoteItemId?`, `checklistResultId?` → `Attachment` (`UploadStatus=Uploaded`) |
| POST | `/api/os/{id}/anexos/pendentes` | idem | Reserva ids para upload em segundo plano: `{quantidade:4, stage:"CheckIn", slots:[…]}` → ids `Pending` |
| PUT | `/api/os/{id}/anexos/{anexoId}` | idem | multipart (conclui upload pendente) ou `{legenda, visivelCliente}` |
| DELETE | `/api/os/{id}/anexos/{anexoId}` | `os.ver` (p) | Soft delete + ActivityLog |
| GET | `/api/os/{id}/entrega` | `os.entregar` | Pré-conferência: itens com `executado`, pertences, km de entrada, saldo (se Financeiro), termo renderizado, garantias que serão geradas, `rascunho` (`DeliveryDraftJson`) e `aguardandoAssinatura:{solicitadoEm, linkPublico, aceite: {id, nome, aceitoEm}|null}` — a tela faz polling (5 s) até `aceite` chegar |
| POST | `/api/os/{id}/entrega` | `os.entregar` | Ver exemplo; aplica T26. Com `aceite.metodo="PublicLink"` **sem** `aceiteId`: grava `DeliveryDraftJson`, `DeliverySignatureRequestedAt`, envia o link por `service_order.manual_message` (texto padrão de `Rotulos`, editável) e devolve `202 {aguardandoAssinatura:true}` — a OS continua `Ready`. Com `aceiteId` (do aceite público): conclui T26 usando o rascunho + corpo |
| POST | `/api/os/{id}/entrega/cancelar-assinatura` | `os.entregar` | Limpa `DeliverySignatureRequestedAt` (trocar o método) |
| POST | `/api/os/{id}/liberar-sem-servico` | `os.liberar_sem_servico` | T17 |
| POST | `/api/os/{id}/garantia/abrir` | `garantia.acionar` | `{garantiaIds:[…]}` → valida garantias `Active` do veículo e devolve `{wizardUrl:"/os/nova?garantia=<osId>&itens=<quoteItemIds>"}`; o wizard cria a OS via `POST /api/os/entrada` com `garantiaOsId`/`garantiaItemIds` → `Origin=Warranty`, `WarrantyOfServiceOrderId`, Quote v1 `Draft` com itens cobertos (`Source=Warranty`, `IsCoveredByWarranty=true`, `UnitPrice=0`); garantia original vai a `Claimed` em `Delivered` (RN-28) |
| GET | `/api/os/{id}/imprimir` | `os.ver` | HTML de impressão (mesmo conteúdo do público) |
| POST | `/api/os/{id}/link/rotacionar` | `os.ver` (R,C,G,O) | Incrementa `PublicTokenVersion`; links antigos param |
| POST | `/api/os/{id}/mensagem` | `mensagens.enviar_avulsa` | `{texto, destinatario?: "cliente|contatoId", midiaAnexoId?}` → `OutboxMessage` (`EventKey=service_order.manual_message`) |

```json
// POST /api/os/entrada  (Nova entrada — tudo em uma transação)
{
  "veiculo": { "id": null, "placa": "ABC-1D23", "categoria": "Car", "marca": "Honda", "modelo": "Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", "familia": "Civic", "anoModelo": 2008, "cor": "Prata", "combustivel": "Flex", "fipe": { "codigo": "014065-1", "valor": 38500.0, "mesReferencia": "dezembro de 2026" } },
  "cliente": { "id": null, "nome": "Sidney Mota", "telefone": "(85) 99999-0000", "temWhatsApp": true },
  "queixa": "Barulho na frente ao frear e luz do óleo acendendo",
  "km": 146900, "combustivel": 4, "clienteAguardando": false,
  "prazo": "2026-12-07T18:00:00Z", "mecanicoId": null, "prioridade": "Normal",
  "arquivos": [{ "arquivoId": "…", "slot": "Front" }, { "arquivoId": "…", "slot": "Dashboard" }],
  "fotosPendentes": 1,
  "enviarWhatsApp": true, "mensagemWhatsApp": "Olá Sidney! Recebemos seu Civic (ABC-1D23)…",
  "agendamentoId": null, "osContatoId": null, "garantiaOsId": null, "garantiaItemIds": []
}
// 201
{ "os": OsResumo, "clienteCriado": true, "veiculoCriado": true, "anexos": ["idA","idB"], "anexosPendentes": ["idC"], "linkPublico": "https://app/p/os/…", "mensagem": { "outboxId": "…", "status": "Pending", "agendadaPara": "2026-12-06T14:03:10Z" }, "checkInIncompleto": true, "avisos": ["Veículo já teve a OS #1180 cancelada há 3 dias."] }
// 409 { "error": "Já existe a OS #1234 em execução para esta placa. Abra a OS ou crie outra marcando 'criar mesmo assim'.", "code": "os_aberta_para_veiculo", "osId": "…", "osNumero": 1234 }  (enviar "criarMesmoAssim": true para ignorar)

// POST /api/os/{id}/transicao
{ "para": "Cancelled", "motivo": "cliente_desistiu", "justificativa": "Vai fazer na concessionária", "rowVersion": 18 }
// 200 { "os": OsResumo, "historicoId": "…", "eventos": ["service_order.cancelled"] }
// 409 { "error": "A OS não pode ir para Pronto: 2 itens aprovados não foram concluídos nem justificados.", "code": "transicao_invalida", "motivos": ["item: Pastilhas dianteiras (NotStarted)", "item: Fluido de freio (InProgress)"] }

// POST /api/os/{id}/entrega
{
  "kmSaida": 147010,
  "itens": [{ "quoteItemId": "…", "executado": true }, { "quoteItemId": "…", "executado": false, "justificativa": "Peça não chegou; cliente vai voltar" }],
  "pertencesConferidos": true,
  "pagamentos": [{ "metodo": "Pix", "valor": 889.9, "referencia": "E123…" }],
  "pagarDepois": null,
  "aceite": { "metodo": "ScreenSignature", "nomeAssinante": "Sidney Mota", "assinaturaBase64": "data:image/png;base64,…", "documento": null, "vinculo": null, "aceiteId": null },
  "fiscal": { "tipo": "NFSe", "numero": "2026/1234", "url": null },
  "rowVersion": 23
}
// 200 { "os": OsResumo, "garantias": [{ "id": "…", "descricao": "Pastilhas dianteiras", "ate": "2027-03-06", "ateKm": 152010 }], "comissoes": 1, "mensagens": ["service_order.delivered"], "linkPublico": "…" }
// 400 { "error": "Com o módulo Financeiro ligado, a entrega exige pagamento total ou 'Pagar depois' autorizado.", "code": "pagamento_pendente", "saldo": 889.9 }
// 400 { "error": "Para 'assinatura recusada' informe a testemunha (usuário logado é usado) e o nome de quem retirou.", "code": "aceite_incompleto" }
```

### 7.0 Esquema do detalhe e decisões do contrato (fechadas na integração da Onda 2a)

O `GET /api/os/{id}` acima estava descrito só em prosa. Backend e frontend foram escritos em paralelo
contra esse texto e chegaram a formas diferentes — o risco que a falta de esquema cria. O que vale é
o que está aqui; onde `TELAS.md` discordar, vale este bloco.

**A resposta é PLANA.** Os campos da OS ficam na raiz, não dentro de um objeto `os`:

`id`, `numero`, `status`, `statusRotulo`, `origem`, `origemRotulo`, `prioridade`, `prioridadeRotulo`,
`clienteAguardando`, `cliente`, `veiculo`, `mecanico`, `baiaId`, `agendamentoId`, `sugestaoRadarId`,
`filaPapel`, `responsavelId`, `garantiaDeOsId`, `queixa`, `diagnostico`, `dtc`, `notasInternas`,
`kmEntrada`, `kmSaida`, `combustivelEntrada`, `itensDeixados`, `checkInIncompleto`, `recebidaEm`,
`prazo`, `prontaEm`, `entregueEm`, `canceladaEm`, `motivoCancelamento`, `temOrcamentoPendente`,
`clienteRespondeuEm`, `total`, `maoDeObra`, `pecas`, `taxas`, `terceiros`, `descontos`, `pago`,
`saldo`, `situacaoPagamento`, `situacaoPagamentoRotulo`, `fiscal`, `checkIn`, `anexos`, `aceites`,
`contatos`, `notas`, `historico`, `garantias`, `acoesPermitidas`, `transicoesPermitidas`,
`motivosDePendencia`, `linkPublico`, `atualizadoEm`, `rowVersion`.

**O detalhe NÃO traz o que é de outro módulo.** Nada de `orcamento`, `versoesOrcamento`, `itens`,
`workLogsAbertos`, `pedidosDePeca` nem `pagamentos`. Cada aba busca o que é dela, na rota do seu
próprio módulo (§8, §9, §18). O motivo é não acoplar a rota mais usada do sistema a seis módulos
opcionais, e não pagar o custo dessas consultas em toda abertura de OS.

O frontend consome uma forma aninhada por conveniência das telas; a conversão mora num lugar só,
`src/lib/api/os.ts` (`aninharDetalhe`). Quem muda o backend mexe lá, não nas telas.

| # | Ponto que estava ambíguo | Decisão |
|---|---|---|
| 1 | Esquema do `GET /api/os/{id}` | Plano, com os campos listados acima. Sem as coleções de outros módulos. |
| 2 | Checklist no check-in | O `PUT /api/os/{id}/checkin` **não** aceita `checklist[]`. O check-in tem 3 passos e mostra o checklist só em leitura; quem grava resultado é o módulo `execucao` (§9). Corrigir `TELAS.md` §3.8, que ainda põe o checklist como passo 1. |
| 3 | "Chegou" de uma OS agendada (T07) | `POST /api/os/entrada` aceita `agendamentoId`. O backend acha a OS `Scheduled` daquele agendamento e aplica T07 nela, em vez de criar uma segunda OS. A proteção é no servidor (`ServiceOrderService`), não no cliente — o `agendamentoId` sozinho basta. |
| 4 | Pré-preencher o wizard por `?agendamento=id` | `GET /api/agenda/{id}` (rota do módulo `agenda`, §10). |
| 5 | Snapshot do termo de entrega | Não vem no detalhe. Sai de `GET /api/os/{id}/entrega` (campo `termo`, já renderizado) e do HTML de `GET /api/os/{id}/imprimir`. |
| 6 | `pagarDepois` no corpo da entrega | **Booleano**, e só a autorização (exige Gerente/Dono/Financeiro). **Corrigido na Onda 2c**: esta linha dizia `{parcelas?, vencimento?, observacao?}`, mas o DTO do backend sempre foi `bool?` — mandar objeto fazia a desserialização falhar e a entrega responder 400. Ninguém tinha disparado porque nenhuma tela preenchia o campo. O ACORDO de parcelas é do módulo `financeiro` e vai por `POST /api/financeiro/os/{osId}/pagar-depois`, **antes** de concluir a entrega; a entrega lê o resultado em `PaidTotal`/`PaymentStatus=Later`, que é o que RN-26 confere. |
| 7 | Nome do campo multipart no `PUT` que conclui anexo pendente | `arquivo`, igual ao `POST`. |
| 8 | Domínio de `filaPapel` em `POST /api/os/contato` | `UserRole`, e só `Receptionist` ou `Sales`. |
| 9 | Corpo do erro de link público ruim | **Não existe `410 link_expirado` nas rotas públicas da OS nem da pesquisa.** As duas devolvem um único `404 link_invalido`, genérico, **sem** nome nem telefone da oficina. Separar "expirou" de "nunca existiu" confirma a um adivinhador que aquela OS existe, e o nome da oficina vazaria dado do tenant numa rota sem autenticação (FUN-11). A tela mostra texto genérico com saída útil. O código `link_expirado` segue em §24 para quem precisar decidir diferente. |

### 7.1 Público — acompanhamento (`/api/public/os/{token}`) — AllowAnonymous, política `public`

| Método | Rota | Descrição |
|---|---|---|
| GET | `/api/public/os/{token}` | `{ oficina:{nome, telefone, logoUrl, endereco, horario}, os:{numero, status, statusRotulo, etapas:[…], previsao, queixa, kmEntrada}, veiculo: VeiculoResumo (sem km se nulo; `imagemUrl` anônima), fotos:[{url, legenda, stage}] (só `VisibleToCustomer`), itensAprovados:[…], orcamento:{status, versao, linkAprovacao} , termo:{aceitoEm, url}, entrega:{aguardandoAssinatura, assinadoEm}|null, garantias:[…], pesquisa:{linkOuNull}, podeAtualizarKm, optoutLink }` · `404 link_invalido` · `410 link_expirado` (com nome da oficina e telefone) |
| POST | `/api/public/os/{token}/km` | `{km}` → `VehicleMileageLog(Customer)` (aviso se menor) |
| GET | `/api/public/os/{token}/entrega` | Termo de entrega renderizado (`DeliveryTermText` + itens executados + garantias + ressalvas), km de saída, `nomeSugerido`; só quando `DeliverySignatureRequestedAt` está preenchido e ainda não há aceite → senão `409 entrega_nao_disponivel` / `409 entrega_ja_assinada` |
| POST | `/api/public/os/{token}/entrega/aceite` | `{nome, assinaturaBase64?, aceiteTermo:true}` → `AcceptanceRecord(Kind=Delivery, Method=PublicLink, SignerName, Ip, UserAgent, DocumentHash, TermTextSnapshot, SignatureAttachmentId?)` → `{aceiteId, aceitoEm}`; a tela interna (polling de `GET /api/os/{id}/entrega`) conclui T26 com `aceiteId`; `409 entrega_ja_assinada` |
| GET | `/api/public/os/{token}/imprimir` | HTML de impressão (OS, check-in, orçamento, termo, recibo) |
| GET | `/api/public/os/{token}/anexos/{anexoId}` | Arquivo (só `VisibleToCustomer`) |

Token: ver `REQUISITOS.md` FUN-11. Inválido → resposta genérica sem dados.

## 8. Orçamento (`/api/os/{osId}/orcamento`) — módulo `orcamento`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/os/{osId}/orcamento` | `os.ver` | Quote vigente + versões anteriores (resumo) |
| GET | `/api/os/{osId}/orcamento/versoes/{versao}` | `os.ver` | Versão específica completa |
| GET | `/api/os/{osId}/orcamento/pdf` | `os.ver` | ORC-13: `application/pdf` inline (`orcamento-os-{numero}.pdf`); `404` quando a OS não tem orçamento. O mesmo documento que vai anexado na mensagem do envio |
| POST | `/api/os/{osId}/orcamento` | `orcamento.editar` | Cria Quote `Draft` v1 (ou `{estimativa:true}` em Contact/Scheduled) |
| POST | `/api/os/{osId}/orcamento/itens` | `orcamento.editar` | Adiciona item (catálogo, peça, kit, avulso); em `InProgress`/`WaitingParts` entra no `Round+1` |
| PUT | `/api/os/{osId}/orcamento/itens/{itemId}` | `orcamento.editar` | Quantidade, preço, desconto, urgência, explicação, sourcing, fornecedor/custo (ThirdParty), executor; item `Approved` só G/O e com `Highlight` |
| DELETE | `/api/os/{osId}/orcamento/itens/{itemId}` | `orcamento.editar` | Só `Pending` (aprovado → recusar/skip) |
| PUT | `/api/os/{osId}/orcamento/desconto` | `orcamento.editar` | `{tipo:"percentual|valor", valor}` → item `Discount`; acima do limite sem G/O → `400 desconto_requer_aprovacao` |
| POST | `/api/os/{osId}/orcamento/enviar` | `orcamento.enviar` | `{validadeDias:7, destinatario:{telefone?, contatoId?}, mensagem}` → T11/T13/T16; `400 orcamento_vazio`; `400 fotos_minimas` / `400 checkin_incompleto` quando exigido |
| POST | `/api/os/{osId}/orcamento/nova-versao` | `orcamento.editar` | Copia itens (aprovados mantidos) → `Draft` vN+1; anterior `Superseded` |
| POST | `/api/os/{osId}/orcamento/renovar-validade` | `orcamento.enviar` | `{dias}` em `Expired` → volta `Sent` |
| POST | `/api/os/{osId}/orcamento/round/enviar` | `orcamento.enviar` | Envia itens `Pending` do round atual ao cliente (`quote.additional_authorization`) |
| POST | `/api/os/{osId}/orcamento/aprovacao-manual` | `orcamento.aprovar_manual` | `{decisoes:[{itemId, status:"Approved|Rejected|Deferred", confirmacaoSeguranca?}], canal:"WhatsApp|Phone|InPerson", nomeAprovador, evidenciaAnexoId?, motivoRecusa?:"TooExpensive|WillThink|Elsewhere|Other", observacaoRecusa?}` → T15 ou decide round; todos `Rejected` → Quote `Rejected` com `RejectionReason`/`RejectionNote` (obrigatório `motivoRecusa` nesse caso) |
| POST | `/api/os/{osId}/orcamento/aprovar-no-balcao` | `orcamento.aprovar_manual` | Mesmo corpo do público + `assinaturaBase64` → `AcceptanceRecord(Method=ScreenSignature, DecisionChannel=Counter)` |
| POST | `/api/os/{osId}/orcamento/estimativa/confirmar` | `orcamento.enviar` | T09 ao dar entrada com estimativa pré-aprovada |
| POST | `/api/os/{osId}/orcamento/sugerir-itens` | `orcamento.editar` (`ia`) | IA-02 → itens `Draft` `Source=Ai` |
| POST | `/api/os/{osId}/orcamento/itens/{itemId}/terceiro/retornou` | `execucao.apontar` | `ThirdParty` → `Done` (desbloqueia) |

```json
// POST /api/os/{osId}/orcamento/itens
{ "tipo": "Labor", "servicoId": "…", "quantidade": 1, "urgencia": "Safety", "explicacao": "Pastilha com 2 mm; risco de danificar o disco", "rowVersion": 5 }
// ou peça: { "tipo": "Part", "pecaId": "…", "quantidade": 2, "origemPeca": "Stock" }
// ou kit:  { "kitId": "…" } → devolve vários itens
// ou avulso: { "tipo": "Labor", "descricao": "Limpeza de bicos", "quantidade": 1, "precoUnitario": 180, "minutos": 60, "salvarNoCatalogo": true }
// ou terceiro: { "tipo": "ThirdParty", "descricao": "Retífica de cabeçote", "precoUnitario": 1800, "custo": 1200, "fornecedorId": "…" /* de GET /api/catalogo/fornecedores */, "previsaoRetorno": "2026-12-10" }
// 201 { "itens": [ { "id": "…", "round": 1, "tipo": "Labor", "descricao": "Troca de pastilhas dianteiras", "quantidade": 1, "precoUnitario": 189.9, "desconto": 0, "total": 189.9, "urgencia": "Safety", "aprovacao": "Pending", "execucao": "NotStarted", "rowVersion": 1 } ], "totais": { "maoDeObra": 189.9, "pecas": 0, "taxas": 0, "terceiros": 0, "descontos": 0, "total": 189.9, "aprovado": 0 }, "quoteRowVersion": 6 }

// POST /api/os/{osId}/orcamento/enviar
{ "validadeDias": 7, "destinatario": { "telefone": "5585999990000" }, "mensagem": "Sidney, o orçamento do seu Civic ficou em R$ 889,90…", "rowVersion": 6 }
// 200 { "quote": { "id": "…", "versao": 1, "status": "Sent", "validaAte": "2026-12-13T14:00:00Z", "linkAprovacao": "https://app/p/os/…/orcamento" }, "os": OsResumo, "mensagem": { "outboxId": "…", "status": "Pending" } }
```

### 8.1 Público — aprovação (`/api/public/os/{token}/orcamento`)

| Método | Rota | Descrição |
|---|---|---|
| GET | `/api/public/os/{token}/orcamento` | `{ estado:"aberto|respondido|expirado|cancelado", oficina, veiculo, quote:{versao, validaAte, estimativa, round, grupos:{ recomendadoAgora:[item…], podeEsperar:[item…] }, totais}, fotos, sinal:{percentual, valor, pixCopiaECola, pixQrSvg}|null (QR em SVG gerado por `IPixPayloadBuilder` com o valor do sinal), nomeSugerido, consentimentoTexto }`; item: `{id, descricao, explicacao, quantidade, precoUnitario, total, urgencia, aprovacao, fotos[], bloqueadoParaDecisao}` |
| POST | `/api/public/os/{token}/orcamento/decidir` | `{ decisoes:[{itemId, status:"Approved|Rejected|Deferred"}], confirmacaoSegurancaItens:[itemId…], nome:"Sidney Mota", aceiteTermo:true, motivoRecusaTotal?:"TooExpensive|WillThink|Elsewhere|Other", observacaoRecusa? }` → `{ resultado:"Approved|PartiallyApproved|Rejected", totalAprovado, previsao, redirect:"/p/os/{token}" }`; grava IP/user-agent/hash; T15 ou decisão de round; resultado `Rejected` grava `Quote.RejectionReason/RejectionNote` (`motivoRecusaTotal` obrigatório quando nenhum item foi aprovado); `409 orcamento_ja_respondido`, `410 orcamento_expirado` (com `podePedirAtualizacao:true`) |
| POST | `/api/public/os/{token}/orcamento/pedir-atualizacao` | Em expirado → `Notification` à Recepção (`quote.update_requested`) |

## 9. Execução (`/api/execucao`) — módulo `execucao`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/execucao/patio?filtro=hoje|todas|aguardando_pecas&mecanicoId=` | `os.ver` (p) / `execucao.patio_geral` | Cards do pátio: `OsResumo + { acaoPrimaria:"iniciar|pausar|retomar|marcar_pronto|ver", cronometro:{ativo, inicioEm, minutosAcumulados}, itensResumo:{total, concluidos, bloqueados}, pedidosPeca:{abertos} }` ordenado por em execução → `clienteAguardando` → prazo |
| GET | `/api/execucao/os/{osId}` | `os.ver` (p) | Visão do mecânico: itens com execução, work logs, checklists disponíveis/resultados, pedidos de peça, fotos por etapa |
| POST | `/api/execucao/os/{osId}/cronometro/iniciar` | `execucao.apontar` | `{tipo:"Diagnosis|Work|Rework", quoteItemId?}` → fecha aberto anterior (`OtherJob`); dispara T10/T19 |
| POST | `/api/execucao/os/{osId}/cronometro/pausar` | `execucao.apontar` | `{motivo:"WaitingPart|WaitingApproval|Break|OtherJob|Other", nota?}`; `WaitingPart` devolve `sugestao:"aguardando_pecas"` |
| POST | `/api/execucao/os/{osId}/cronometro/retomar` | `execucao.apontar` | Novo `WorkLog` mesmo item |
| POST | `/api/execucao/os/{osId}/apontamento-manual` | `execucao.apontar_manual` | `{tipo, quoteItemId?, inicio, fim, nota}` (`Source=Manual`) |
| GET | `/api/execucao/os/{osId}/apontamentos` | `os.ver` | Lista `WorkLog` com totais por item e por usuário |
| PATCH | `/api/execucao/os/{osId}/itens/{itemId}/execucao` | `execucao.apontar` | `{status:"InProgress|Done|Skipped|Blocked", motivoSkip?, bloqueio?:"Part|ThirdParty|Approval", executorId?}` |
| GET/POST | `/api/execucao/os/{osId}/pedidos-peca` | `execucao.pedir_peca` | `{pecaId?|descricao, quantidade, urgencia:"Normal|Blocking", quoteItemId?, previsao?}`; `Blocking` → T20/T22 + pausa |
| PATCH | `/api/execucao/pedidos-peca/{id}` | `execucao.separar_peca` | `{status:"Picked|Delivered|Cancelled", nota?}`; último `Delivered` bloqueante → T25 |
| GET | `/api/execucao/pedidos-peca?status=` | `execucao.separar_peca` | Fila do estoquista/recepção |
| GET | `/api/execucao/os/{osId}/checklists` | `execucao.checklist` | Templates aplicáveis + resultados existentes (progresso `8/20`) |
| PUT | `/api/execucao/os/{osId}/checklists/{templateId}/itens/{itemId}` | `execucao.checklist` | `{estado:"Ok|Attention|Replace|Missing", nota?, twiOk?, pressaoPsi?}` → upsert; resposta inclui `podeAdicionarAoOrcamento` |
| POST | `/api/execucao/os/{osId}/checklists/resultados/{resultadoId}/adicionar-ao-orcamento` | `orcamento.editar` | Cria item `Source=Checklist` |
| POST | `/api/execucao/os/{osId}/marcar-pronto` | `execucao.marcar_pronto` | `{marcarTodosComoExecutados?: true}` → valida e aplica T23; `409 transicao_invalida` com motivos |

```json
// POST /api/execucao/os/{osId}/cronometro/iniciar
{ "tipo": "Work", "quoteItemId": "…" }
// 200 { "workLogId": "…", "inicioEm": "2026-12-06T13:02:11Z", "fechouAnterior": { "osNumero": 1230, "motivo": "OtherJob" }, "os": OsResumo (status InProgress) }
```

## 10. Agenda (`/api/agenda`) — módulo `agenda`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/agenda?de=2026-12-08&ate=2026-12-14&recurso=baia|mecanico&baiaId=&mecanicoId=` | `agenda.ver` (p) | `{ dias:[{data, horario:{abre, fecha, almoco}, bloqueios:[…], agendamentos:[{id, inicio, fim, status, cliente, veiculo, servicos, mecanico, baia, osId, osNumero, podeDarEntrada}]}] }` |
| GET | `/api/agenda/disponibilidade?data=&minutos=&baiaId=&mecanicoId=` | `agenda.ver` | Slots livres |
| POST | `/api/agenda` | `agenda.editar` | `{osId?, clienteId?, veiculoId?, contatoNome?, contatoTelefone?, data, inicio, minutos, servicoIds[], baiaId?, mecanicoId?, motivo, origem, enviarConfirmacao:true}`. Com `osId` (OS em `Contact`): vincula o `Appointment` à OS existente e aplica **T04** (`Contact→Scheduled`) **sem criar outra OS** — equivalente a `POST /api/os/{id}/transicao {para:"Scheduled", dados:{data, inicio, minutos, baiaId?, mecanicoId?}}`; é o caminho da ação "Agendar" na OS em Contato e do "Agendar já" do MatchSheet (T01→T04). Sem `osId`: cria OS `Scheduled` (T02) quando cliente+veículo; se o veículo já tiver OS aberta → `409 os_aberta_para_veiculo` (front oferece "Agendar nesta OS"). Conflito de horário → `200` com `avisos` (ou `409 conflito_agenda` se sem `agenda.sobre_reservar` e `forcar=false`) |
| PUT | `/api/agenda/{id}` | `agenda.editar` | Reagendar/editar (`appointment.rescheduled_or_cancelled`) |
| POST | `/api/agenda/{id}/confirmar` | `agenda.editar` | → `Confirmed` |
| POST | `/api/agenda/{id}/chegou` | `os.criar` | → `Arrived`; devolve `{wizardUrl:"/os/nova?agendamento=…"}` ou aplica T07 quando a OS já existe |
| POST | `/api/agenda/{id}/nao-compareceu` | `agenda.editar` | → `NoShow`, T08, lembrete de reagendar |
| POST | `/api/agenda/{id}/cancelar` | `agenda.editar` | `{motivo}` → T08 |
| GET | `/api/agenda/link-publico` | `configuracoes.editar` | **AGE-06.** `{ligado, link, versaoDoLink, servicoIds[], categoriasDeVeiculo[], antecedenciaMinimaHoras, janelaMaximaDias, minutosPorEncaixe, porFaixaDeHorario, confirmacaoAutomatica, avisarGrupo, avisarNumero, avisarNumeroFormatado, avisarPapeis[], exigirPlaca, maximoEmAbertoPorTelefone, maximoPorIpPorDia, recado, podeLigar, apoio:{servicos[], tiposDeVeiculo[], papeis[], baiasAtivas, grupoConfigurado, maximoPorFaixa}}`. `apoio` é o que a tela usa para EXPLICAR cada escolha (inclusive `grupoConfigurado: false`, que é o motivo de "avisar no grupo" não entregar nada) |
| PUT | `/api/agenda/link-publico` | `configuracoes.editar` | Campos opcionais, só o que vem é alterado: `{ligado?, servicoIds?, categoriasDeVeiculo?, antecedenciaMinimaHoras?, janelaMaximaDias?, minutosPorEncaixe?, porFaixaDeHorario?, confirmacaoAutomatica?, avisarGrupo?, avisarNumero?, limparAvisarNumero?, avisarPapeis?, exigirPlaca?, maximoEmAbertoPorTelefone?, maximoPorIpPorDia?, recado?}`. `ligado: true` sem serviço, sem tipo de veículo ou sem destino de aviso → `400 validacao` (`podeLigar` diz antes) |
| POST | `/api/agenda/link-publico/novo-link` | `configuracoes.editar` | Gera outro link: incrementa a versão do token (FUN-11) e **mata o anterior na hora** — para quando o link vazou ou virou alvo de robô |
| GET/POST/PUT/DELETE | `/api/agenda/bloqueios[/{id}]` | `agenda.editar` | `{baiaId?, mecanicoId?, inicio, fim, motivo, rrule?}` |

### 10.1 Link público de agendamento (`/api/public/agendar`) — AGE-06

Rotas **anônimas** (`AllowAnonymous`, política de limite `public`, CONTEXTO §4.4), recortadas pelo token assinado do link — escopo `booking` sobre a linha de `public_booking_settings` e a sua `PublicTokenVersion`. O `tenant_id` **não** aparece na URL.

| Método | Rota | Descrição |
|---|---|---|
| GET | `/api/public/agendar/{token}?servicoIds=a,b` | `{oficina:{nome, logoUrl, telefone, telefoneFormatado, endereco, fuso, horarios[]}, recado, servicos:[{id, nome, minutos, categoria}], tiposDeVeiculo[], minutos, antecedenciaMinimaHoras, janelaMaximaDias, exigirPlaca, confirmacaoAutomatica, maximoDeServicos, dias:[{data, diaSemanaRotulo, fechado, horarios:["09:00", …]}]}` — só faixas **livres**, já no fuso da oficina |
| POST | `/api/public/agendar/{token}` | `{servicoIds[], categoriaDeVeiculo, nome, telefone, data, inicio, placa?, veiculoDescricao?, observacao?, site?}` → `{ok, status, statusRotulo, data, inicio, protocolo, mensagem, oficina}` |

**O que o cliente recebe de volta não é um id**: é um `protocolo` curto, que serve para citar o pedido no WhatsApp. Id interno de agendamento não sai por rota anônima.

**Nada do navegador é confiado.** A disponibilidade é recalculada no servidor; `servicoIds` e `categoriaDeVeiculo` são conferidos contra as listas permitidas; há teto de pedidos em aberto por telefone e de pedidos por IP por dia. `site` é campo-armadilha (invisível na tela, preenchido só por robô): pedido com ele preenchido responde **sucesso e não grava nada**.

| Código | HTTP | Quando |
|---|---|---|
| `link_invalido` | 404 | Token ruim, versão velha (alguém gerou outro link) ou configuração que não existe mais. Mensagem genérica de propósito: a resposta não diz se a oficina existe |
| `agendamento_desligado` | 404 | Link desligado, ou sem serviço/tipo de veículo escolhidos |
| `horario_ocupado` | 409 | A faixa lotou entre a consulta e o envio. A resposta traz as faixas livres atualizadas, não um erro seco |
| `muitos_pedidos` | 429 | Teto por telefone ou por IP/dia estourado |
| `validacao` | 400 | Campo obrigatório, telefone inválido, data fora da janela ou antes da antecedência mínima |

**O pedido não cria `Customer`.** Nasce `Appointment` com `Source = Portal`, `ContactName`/`ContactPhone` e `PublicRequestedAt`; o `CustomerId` só é preenchido quando o telefone normalizado bate com um cliente ativo. Quem decide se aquilo é um cliente novo é a recepção, no balcão — a mesma regra do contato que chega pelo WhatsApp.

**Contra agendamento dobrado**, três camadas: recálculo da disponibilidade, conferência da capacidade da faixa (`porFaixaDeHorario`) e, por último, a coluna `public_booking_slot_key` (`AAAAMMDD-HHMM-n`) sob índice **único** `(tenant_id, public_booking_slot_key)` — dois pedidos simultâneos na mesma vaga: um grava, o outro recebe `horario_ocupado`. O índice é único e **não** parcial: no Postgres `NULL`s não colidem entre si, então todo agendamento criado no balcão (slot key nula) conviveu sem conflito.

## 11. Manutenção (`/api/manutencao`) — módulo `manutencao`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET/PUT | `/api/manutencao/tipos[/{id}]` | `manutencao.ver` / `manutencao.editar_intervalos` | Tipos (intervalos, ativo) |
| POST | `/api/manutencao/tipos/restaurar-padrao` | `manutencao.editar_intervalos` | |
| GET | `/api/manutencao/veiculos/{veiculoId}/plano` | `manutencao.ver` | `[{tipo, nome, criticidade, intervaloKm, intervaloMeses, ultimaEm, ultimaKm, ultimaOrigem, proximoKm, proximoEm, status, kmProjetado}]` |
| PUT | `/api/manutencao/veiculos/{veiculoId}/plano/{tipoId}` | `manutencao.editar_intervalos` | Sobrescreve intervalo / snooze |
| GET | `/api/manutencao/veiculos/{veiculoId}/historico` | `manutencao.ver` | `MaintenanceRecord` por km |
| POST | `/api/manutencao/veiculos/{veiculoId}/registros` | `manutencao.registrar_declarado` | `{tipoId, data, km?, realizadoPor?, observacao?}` (`Source=Declared`) → recalcula |
| POST | `/api/manutencao/veiculos/{veiculoId}/recalcular` | `manutencao.ver` | Força recálculo |
| GET | `/api/manutencao/vencendo?status=Overdue,DueSoon&page=` | `manutencao.ver` | Veículos com plano vencido/vencendo |

## 12. Garantia (`/api/garantias`) — módulo `garantia`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/garantias?status=&placa=&expirandoEmDias=` | `garantia.ver` | Paginado |
| GET | `/api/garantias/veiculo/{veiculoId}` | `garantia.ver` | Vigentes/expiradas/acionadas |
| PUT | `/api/garantias/{id}` | `garantia.editar` (O,G) | `{ateData?, ateKm?, termos?}` ou `{status:"Void", motivo}` → `ServiceWarranty.VoidReason` (obrigatório); ActivityLog `Highlight` |
| GET | `/api/garantias/os/{osId}` | `garantia.ver` | **Acrescentada na Onda 2b.** `{daOs, doVeiculo, garantiaDeOsId, garantiaDeOsNumero, entregue}`. A aba Garantias precisa das garantias **geradas por aquela OS** e das **vigentes do veículo**; `GET /api/os/{id}` só devolve as do veículo |
| POST | `/api/garantias/acionar` | `garantia.acionar` | **Acrescentada na Onda 2b.** `{garantiaIds, osDeRetornoId}` → `{garantias, osDeRetornoId, osDeRetornoNumero}`. Fecha o lado da garantia do retorno: grava o vínculo com o status ainda `Active`, e o `Claimed` só vem quando o retorno é entregue. É esse vínculo que permite encerrar **só** as garantias acionadas, e não todas as do veículo |

A listagem devolve também `contadores` (`vigentes`, `expirando`, `acionadas`, `expiradas`, `anuladas`), que contam o **recorte do filtro** e não a página, e aceita `veiculoId`, `clienteId`, `osId` e `q` além dos filtros acima.

**Geração**: as garantias nascem na mesma transação de T26, dentro do `DeliveryService` (dependência opcional: sem o módulo, nada nasce ali). O `WarrantyGenerationJob` do módulo é rede de segurança para OS entregues que ficaram sem garantia, não o caminho principal.

## 13. Lembretes (`/api/lembretes`) — módulo `lembretes`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/lembretes?data=hoje&tipo=&status=&clienteId=&veiculoId=` | `lembretes.ver` | Fila; `clienteId`/`veiculoId` alimentam a ficha do cliente (TELAS §3.14) e do veículo |
| POST | `/api/lembretes` | `lembretes.editar` | Manual `{clienteId, veiculoId?, tipo:"Custom", vencimento, canal, mensagem, responsavelId?}` |
| POST | `/api/lembretes/{id}/enviar` | `lembretes.editar` | Agora (respeita consentimento/janela; devolve `agendadaPara`) |
| POST | `/api/lembretes/{id}/adiar` | `lembretes.editar` | `{dias}` |
| POST | `/api/lembretes/{id}/concluir` · `/cancelar` | `lembretes.editar` | |
| POST | `/api/lembretes/enviar-lote` | `lembretes.editar` | `{ids[]}` → por item `{id, status, agendadaPara|motivoSupressao}` |

**Resposta da listagem** (API §13 não definia): paginado, mais `contadores` por aba, que contam o **recorte do filtro** e não a página (é o que TELAS §3.22 mostra nos chips). `data` aceita `hoje`, `atrasados`, `semana`, `todos` e `AAAA-MM-DD`; **`data=hoje` inclui o atrasado**, de propósito, porque uma fila de hoje que esconde o que ficou para trás faz a recepção perder o cliente. Filtros extras: `osId`, `responsavelId`, `q`.

**Supressão não vira "enviado".** Lembrete cuja mensagem foi suprimida (opt-out, fora da janela, dedupe) continua `Pending`, com `motivoSupressao` resolvido pelo outbox: o cliente não recebeu nada, e quem resolve é um telefonema. O "enviar agora" ignora dedupe, por ser pedido humano (NOTIFICACOES §5 item 6), mas **nunca** ignora opt-out.

**Marketing exige consentimento para o lembrete NASCER**, não só para enviar (preventiva, garantia a vencer e aniversário). Senão a fila da recepção encheria de linhas que nunca poderiam virar mensagem. Os transacionais (pós-entrega, lembrete de 24 h) exigem o consentimento transacional.

## 14. Radar (`/api/radar`) — módulo `radar`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/radar/fila?cursor=&limite=10&incluirPuladas=false&prioridade=&sinal=` | `radar.ver` | Cards na ordem do usuário (Crítica primeiro; embaralhado estável); dispara refil se < 10; `incluirPuladas=true` devolve só as que o usuário pulou ("Ver as que pulei"); `prioridade` (`Critical|High|Medium|Low`) e `sinal` (código de §5.2 do DOMINIO) filtram (painel esquerdo do desktop); `{ items:[Card], proximoCursor, totalHoje, vistosHoje, matchesHoje, puladasHoje, whatsappConectado, iaDisponivel }` |
| GET | `/api/radar/sugestoes/{id}` | `radar.ver` | Card + painel lateral (histórico do veículo: últimas 5 OS, plano completo, últimas mensagens, sugestões anteriores) |
| POST | `/api/radar/sugestoes/{id}/exibida` | `radar.ver` | Incrementa `ShownCount` (batched pelo front) |
| GET | `/api/radar/sugestoes/{id}/previa` | `radar.match` | `{ mensagem (variáveis resolvidas, com rodapé de opt-out), destinatario:{nome, telefoneMascarado, temWhatsApp, consentimentoMarketing}, agendadaPara (se fora da janela), itensSugeridos:[{servicoId, nome, preco}], filas:["Receptionist","Sales"], filaPadrao, responsaveis:[UsuarioResumo], modelos:[{id, nome, corpo}] (templates WhatsApp do evento `radar.matched` já resolvidos — fonte do "Usar modelo", sem exigir `mensagens.templates`), bloqueios:[] | ["os_aberta"], enviavel:true }` |
| POST | `/api/radar/sugestoes/{id}/regenerar` | `radar.match` (`ia`) | IA-R2 (`IA.md` §3) → `{tom:"curto|caloroso|direto"}` → nova `messagePreview` (texto anterior preservado em falha) |
| POST | `/api/radar/sugestoes/{id}/match` | `radar.match` | Ver exemplo |
| POST | `/api/radar/sugestoes/{id}/pular` | `radar.ver` | Adiciona usuário em `SkippedByUserIds` → `{desfazerAte}` |
| POST | `/api/radar/sugestoes/{id}/adiar` | `radar.ver` | `{dias:7|30|90}` → `Snoozed` |
| POST | `/api/radar/sugestoes/{id}/nao-se-aplica` | `radar.ver` | `{motivo:"DoneElsewhere|VehicleSold|WrongData|CustomerDeclined|Other", detalhe?, registros?:[{tipoId, data?, km?}]}` |
| POST | `/api/radar/sugestoes/{id}/desfazer` | `radar.ver` | Até 5 s após pular/adiar/não se aplica (reverte, sem desfazer match) |
| POST | `/api/radar/gerar` | `radar.gerar_mais` | Até 3×/dia → `{geradas, limiteRestanteHoje}`; `429 limite_geracao_diaria` |
| GET | `/api/radar/metricas?de=&ate=` | `relatorios.gerencial` / Sales | Funil |
| GET | `/api/radar/regras/alertas` | `manutencao.editar_intervalos` | Sinais com 3+ "não se aplica" seguidos (`[{sinal, vezes, ultimaEm, motivos[], tipoManutencaoId}]`); a notificação correspondente é `radar.rule_review` |

```json
// Card (item de /api/radar/fila)
{ "id": "…", "prioridade": "High", "score": 356, "veiculo": VeiculoResumo, "cliente": { "id": "…", "primeiroNome": "Sidney", "nome": "Sidney Mota", "temWhatsApp": true, "consentimentoMarketing": true, "ultimaVisitaEm": "2026-03-14", "totalOs": 4 },
  "headline": "Civic 2008 de Sidney: hora do óleo e sem registro da correia de acessórios",
  "body": "Última troca de óleo em 20/11/2025 a 137.800 km; km projetado 148.200 (cerca de). Sem registro de correia de acessórios em 148 mil km — vale inspecionar.",
  "messagePreview": "Oi Sidney, aqui é da Maré Auto. Olhando o histórico do seu Civic 2008, a última troca de óleo foi há 11 meses e não temos registro da correia de acessórios. Quer agendar uma olhada? É só responder por aqui.",
  "sinais": [{ "code": "oil_overdue", "priority": "High", "label": "Último óleo há 11 meses", "detail": "137.800 km em 20/11/2025", "sourceEntityType": "ServiceOrder", "sourceEntityId": "…", "sourceDate": "2025-11-20" }, { "code": "no_record_high_km", "priority": "Medium", "label": "Sem registro de correia de acessórios", "sourceEntityType": "MaintenancePlan", "sourceEntityId": "…" }],
  "servicosSugeridos": [{ "id": "…", "nome": "Troca de óleo e filtro", "preco": 189.9 }, { "id": "…", "nome": "Inspeção da correia de acessórios", "preco": 60 }],
  "kmEstimado": 148200, "kmEhEstimado": true, "enviavel": true, "iaFallback": false, "expiraEm": "2026-12-13T03:00:00Z", "puladaPorMim": false }

// POST /api/radar/sugestoes/{id}/match
{ "mensagem": "Oi Sidney, aqui é da Maré Auto…", "servicoIds": ["…","…"], "filaPapel": "Receptionist", "responsavelId": null, "enviarMensagem": true, "agendamento": null }
// 201 { "os": OsResumo (status Contact, origem Radar), "outbox": { "id": "…", "status": "Pending", "agendadaPara": "2026-12-06T14:05:00Z" } | null, "sugestao": { "id": "…", "status": "Matched" }, "notificados": ["Receptionist"] }
// 409 { "error": "Este veículo já tem a OS #1240 aberta. Abra a OS existente.", "code": "sugestao_invalida", "motivo": "os_aberta", "osId": "…" }
// 400 { "error": "Mensagem com mais de 1000 caracteres.", "code": "mensagem_longa" }
```

## 14.1 IA na OS (`/api/ia`) — módulo `ia` (IA-01, IA-02, IA-03)

Os três usos de IA que não são do Radar. Grupo próprio, e não rotas penduradas em `os`/`orcamento`/`mensagens`, por dois motivos: a política de limite `ia` fica num lugar só, e vale para todas a mesma regra — **nada aqui grava nada**. Toda resposta é sugestão para alguém confirmar.

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/ia/estado` | `os.ver` | `{disponivel, diagnostico, orcamento, mensagens, modelo, motivo}` — os três booleanos são os toggles `KyLlmUsos`. É o que faz a tela esconder o botão em vez de oferecer algo que vai falhar |
| POST | `/api/ia/os/{osId}/diagnostico` | `os.diagnosticar` | **IA-01.** `{texto?}` (relato ainda não salvo; vazio usa `CustomerComplaint`) → sintomas, sistemas provaveis, hipóteses com probabilidade, verificações, urgência, perguntas ao cliente. Mecânico em modo "próprio" só na OS dele |
| POST | `/api/ia/os/{osId}/itens-de-orcamento` | `orcamento.editar` | **IA-02.** Sem corpo → até 12 itens com `catalogoId` **sempre existente no catálogo do tenant** (id inventado é zerado e a linha vira item livre), preço e minutos vindos do catálogo |
| POST | `/api/ia/os/{osId}/mensagem` | `mensagens.enviar_avulsa` | **IA-03.** `{objetivo?, instrucao?}` → `{mensagem, tom, fallback, motivo, limiteDeCaracteres}` para a prévia editável. Nada é enviado por esta rota |

**Falha de IA nunca é erro HTTP.** Desligada por toggle, sem chave, sem crédito, fora do ar ou devolvendo resposta inválida → `200` com `fallback: true` e `motivo`, e um texto determinístico no lugar. A tela segue funcionando sem a sugestão; `429 limite_geracao_diaria` e `429 muitas_requisicoes` continuam sendo erro de verdade.

**Garantias do servidor na IA-03** (as mesmas de `RadarTextService.MensagemValida`, literalmente a mesma função): sem URL, sem `R$`/" reais"/centavos, no máximo 2 emojis, com o primeiro nome do cliente, ≤ 400 caracteres. Resposta que viola cai no fallback — o modelo não entrega texto direto na prévia de quem vai enviar.

**LGPD (IA.md §0).** IA-01 e IA-02 não levam cliente nenhum, nem placa parcial: diagnóstico e orçamento são técnicos. Só a IA-03 leva primeiro nome e placa parcial. Nenhum dos três leva telefone, CPF/CNPJ, e-mail, endereço, nome completo, VIN ou RENAVAM, e há teste de regressão sobre os três prompts (`IaFactsBuilderTests`) com um cliente fictício que tem todos esses campos preenchidos.

**Dinheiro fora do prompt da IA-03**: `IA.md` §6 lista `os.total` no contexto, mas a validação obrigatória recusa "R$" — mandar o total faria o modelo citá-lo e a mensagem cairia no fallback **sempre**. Vão número, status, previsão, veículo e descrições/urgências dos itens; valor, nunca.

**Opções do KyLLM** (IA.md §1): diagnóstico 0,3/20 s · orçamento 0,2/25 s · mensagem 0,7/15 s, sem `max_tokens` nos três (o raciocínio conta no teto).

## 15. Mensagens, notificações e webhooks — módulo `mensagens`

### 15.1 Regras e templates (`/api/mensagens`)
| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/mensagens/eventos` | `mensagens.templates` | Catálogo: `[{eventKey, rotulo, grupo, descricao, variaveis[], regra:{enabled, canais[], papeis[], papeisFallback[], grupoJid, janela, dedupeMin (null = 1× por entidade), coalesceMin, marketing, severidade}, templates:[{canal, audiencia, corpo, padrao}]}]` |
| PUT | `/api/mensagens/eventos/{eventKey}/regra` | `mensagens.regras` | Regra |
| PUT | `/api/mensagens/eventos/{eventKey}/templates/{canal}/{audiencia}` | `mensagens.templates` | `{corpo, assunto?}` → valida variáveis (`avisos:["Variável desconhecida: {{cliente.apelido}}"]`), ≤ 1000 chars |
| POST | `/api/mensagens/eventos/{eventKey}/templates/{canal}/{audiencia}/restaurar` | `mensagens.templates` | Volta ao seed |
| POST | `/api/mensagens/previa` | `mensagens.templates` | `{corpo, eventKey}` → `{renderizado, avisos}` com dados fictícios |
| POST | `/api/mensagens/teste` | `mensagens.templates` (`integracoes-teste`) | `{eventKey, canal}` → envia para o telefone do usuário logado |
| GET | `/api/mensagens/variaveis` | `mensagens.templates` | Lista documentada |

### 15.2 Fila (`/api/mensagens/fila`)
| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/mensagens/fila?status=&canal=&clienteId=&entidadeTipo=&entidadeId=&de=&ate=&eventKey=` | `mensagens.fila` (a aba Mensagens da OS usa `entidadeTipo=ServiceOrder&entidadeId=` e é liberada a quem tem `os.ver` daquela OS) | Paginado `{id, criadaEm, agendadaPara, destino (mascarado), eventKey, canal, status, motivoSupressao, tentativas, ultimoErro, enviadaEm, providerMessageId, entidade:{tipo,id,rotulo}}` + `contadores:{pendentes, aguardandoJanela, falhas24h, suprimidas24h}` |
| GET | `/api/mensagens/fila/{id}` | `mensagens.fila` | Corpo completo + erro bruto |
| POST | `/api/mensagens/fila/{id}/reenviar` | `mensagens.fila` | `Failed`/`Suppressed`/`Cancelled` → `Pending` agora (ignora dedupe; respeita opt-out) |
| POST | `/api/mensagens/fila/{id}/cancelar` | `mensagens.fila` | `Pending`/`Retry` → `Cancelled` |
| POST | `/api/mensagens/avulsa` | `mensagens.enviar_avulsa` | `{clienteId|telefone, texto, osId?, midiaAnexoId?}` |
| POST | `/api/mensagens/redigir` | `mensagens.enviar_avulsa` (`ia`) | IA-03 `{objetivo, osId?, contexto?}` → `{mensagem, tom}` ou `{fallback:true, mensagem}` |

### 15.3 Notificações in-app (`/api/notificacoes`)
| Método | Rota | Descrição |
|---|---|---|
| GET | `/api/notificacoes?naoLidas=true&eventKey=&page=` | Do usuário logado; `eventKey` = "filtro por tipo" da tela; `{items, total, naoLidas, tipos:[{eventKey, rotulo, total}]}` |
| GET | `/api/notificacoes/contador` | `{naoLidas: 3}` (polling 30 s) |
| POST | `/api/notificacoes/{id}/lida` · `/api/notificacoes/lidas` | Marca uma/todas |

### 15.4 Webhook de entrada (`/api/webhooks/uazapi/{tenantKey}`) — AllowAnonymous
`tenantKey` = `Tenant.Slug` + `-` + 12 chars de `HMAC-SHA256(chave, "webhook‖tenantId‖Tenant.PublicTokenVersion")` (configurado no painel da uazapi; exibido no card WhatsApp; incrementar `Tenant.PublicTokenVersion` em `POST /api/integracoes/uazapi/webhook/rotacionar` troca a URL). `POST` com corpo bruto da uazapi (varrido de forma tolerante: número de origem em `from|sender|chatid|key.remoteJid`, texto em `text|body|message.conversation|caption`). Efeitos: grava `InboundMessage`; casa cliente por telefone; marca `CustomerRepliedAt` em OS `Contact`/`QuoteSent` do cliente e `Notification` `inbound.customer_replied` à fila/recepção; texto exatamente `SAIR`/`PARAR` (case-insensitive) → opt-out de marketing (`customer.opted_out`); responde `200 {ok:true}` sempre (inclusive tenantKey inválido, para não vazar). Rate limit `public`.

## 16. Integrações (`/api/integracoes`) — módulo `integracoes`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/integracoes` | `integracoes.ver` | `[{provider, rotulo, enabled, status, statusDetail, lastCheckedAt, hint, temSegredo, disponivel:true|"em_breve"}]` |
| GET | `/api/integracoes/{provider}` | `integracoes.ver` | `{enabled, config:{…não secreto…}, segredos:{token:{configurado:true, final4:"a9f3"}}, status, statusDetail, lastCheckedAt, extras}` (uazapi: `extras.sessao`, `extras.numeroPareado`, `extras.webhookUrl`; kyllm: `extras.uso`) |
| PUT | `/api/integracoes/{provider}` | `integracoes.editar` | `{enabled, config:{…}, segredos:{token:"novo"|null|""}, limparSegredos:["token"]}` — `null` não mexe, `""` limpa, ausente não mexe; valida https; testa após salvar sem bloquear; devolve o mesmo do GET + `teste:{ok, detalhe}` |
| POST | `/api/integracoes/uazapi/testar` | `integracoes.testar` (`integracoes-teste`) | `{numero, texto}` → envia direto (sem outbox/dedupe) → `{ok, providerMessageId, erro}`; traduz 401 |
| GET | `/api/integracoes/uazapi/status` | `integracoes.ver` (+ cache 60 s para `radar.ver`) | `IWhatsAppSender.GetStatusAsync` → `{estado:"connected|connecting|disconnected|hibernated|unknown", numero, verificadoEm, provedor:"uazapi"}` |
| POST | `/api/integracoes/uazapi/grupos` | `integracoes.editar` | `/group/list` → `[{id: jid, label: nome}]` |
| POST | `/api/integracoes/kyllm/testar` | `integracoes.testar` | `{prompt?: "Responda ok"}` (≤ 200 chars) → `{ok, modelo, latenciaMs, tokens, resposta, chaveDeTeste}` |
| GET | `/api/integracoes/kyllm/uso?periodo=7d` | `integracoes.ver` | Agregado de `AiCallLog` por caso de uso `{chamadas, tokens, erros, fallbacks, custoEstimado}` |
| POST | `/api/integracoes/uazapi/webhook/rotacionar` | `integracoes.editar` | Incrementa `Tenant.PublicTokenVersion` → novo `webhookUrl` (§15.4) |
| POST | `/api/integracoes/placa/testar` | `integracoes.testar` (`lookup-placa`) — **módulo `veiculos`** (`Endpoints/Vehicles/IntegracoesVeiculosEndpoints.cs`) | `{placa}` → `VehicleLookupResult` normalizado + `raw` (mascarado) |
| GET | `/api/integracoes/fipe/status` | `integracoes.ver` — módulo `veiculos` | `{fonte:"parallelum", mesReferencia, cache:{itens, idadeMin}, reserva:"brasilapi"}` |
| POST | `/api/integracoes/fipe/limpar-cache` | `integracoes.editar` — módulo `veiculos` | |
| POST | `/api/integracoes/imagens/testar` | `integracoes.testar` — módulo `veiculos` | `{marca, modelo}` → `{imagemUrl (rota /preview/imagem), logoUrl, fontes}` |
| POST | `/api/integracoes/imagens/limpar-cache` | `integracoes.editar` — módulo `veiculos` | Apaga `VehicleModelImage` e arquivos em `storage/vehicle-images/` |
| POST | `/api/integracoes/pix/previa` | `integracoes.ver` | `{valor?}` → `{copiaECola, qrSvg}` |
| POST | `/api/integracoes/email/testar` | `integracoes.testar` (P2) | Envia para o usuário logado |

```json
// PUT /api/integracoes/uazapi
{ "enabled": true, "config": { "baseUrl": "https://minha.uazapi.com", "grupoJid": "1203…@g.us", "delayMinMs": 2000, "delayMaxMs": 4000, "maxPorMinuto": 20 }, "segredos": { "token": "4f1c…" } }
// 200 { "provider": "uazapi", "enabled": true, "config": { … }, "segredos": { "token": { "configurado": true, "final4": "c9e2" } }, "status": "Ok", "statusDetail": "Sessão connected · número 5585999990000", "lastCheckedAt": "…", "extras": { "sessao": "connected", "numeroPareado": "5585999990000", "webhookUrl": "https://api/.../api/webhooks/uazapi/mare-demo-7f3a9c1b2d4e" }, "teste": { "ok": true } }
// 200 com erro de teste: "status":"Error", "statusDetail":"Token inválido. Confira se é o token da INSTÂNCIA (não o token de servidor/admintoken).", "teste": { "ok": false, "codigo": "token_invalido" }
// 400 { "error": "A URL do servidor precisa começar com https://", "code": "url_invalida" } · 400 { "code": "url_bloqueada" } (IP privado/loopback)
```

## 17. Estoque (`/api/estoque`) — módulo `estoque` (flag `StockEnabled`)

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/estoque/saldos?abaixoDoMinimo=true&q=` | `estoque.ver` | `{pecaId, sku, nome, saldo, reservado, disponivel, minimo, localizacao, custoMedio}` |
| GET | `/api/estoque/movimentos?pecaId=&tipo=&de=&ate=` | `estoque.ver` | Paginado |
| POST | `/api/estoque/movimentos` | `estoque.movimentar` | `{pecaId, tipo:"In|Out|Adjustment|Return", quantidade, custoUnitario?, motivo}` |
| POST | `/api/estoque/inventario` | `estoque.movimentar` (P2) | `{contagens:[{pecaId, contado}]}` → ajustes em lote |
| GET/POST/PUT | `/api/estoque/fornecedores[/{id}]` | `estoque.comprar` | **Atalho**: delega a `/api/catalogo/fornecedores` (§6); a entidade `Supplier` é do catálogo |
| GET/POST/PUT | `/api/estoque/compras[/{id}]` | `estoque.comprar` | `{fornecedorId, previsao, osId?, itens:[{pecaId?|descricao, quantidade, custoUnitario, partRequestId?}]}` |
| POST | `/api/estoque/compras/{id}/enviar` · `/cancelar` | `estoque.comprar` | |
| POST | `/api/estoque/compras/{id}/receber` | `estoque.movimentar` | `{itens:[{itemId, quantidadeRecebida, custoUnitario?}]}` → `In`, status, destrava `PartRequest`/T25 |
| GET | `/api/estoque/reposicao` | `estoque.ver` | Sugestão de compra (abaixo do mínimo + pedidos abertos) |

## 18. Financeiro (`/api/financeiro`) — módulo `financeiro` (flag `FinanceEnabled`)

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/financeiro/resumo?data=` | `financeiro.ver` | Recebido no dia por forma, a receber, vencidos, OS prontas sem pagamento |
| GET | `/api/financeiro/os/{osId}` | `financeiro.ver` / `os.entregar` | **Onda 2e**: acrescenta `pixProvedor`, `pixAutomatico`, `cobranca` (a aberta desta OS), `meiosDeCobranca` (o que o intermediário cobra e a oficina habilitou), `maxParcelasCobranca` e `permiteClienteEscolher`. Total, pago, saldo, pagamentos, parcelas, `pixCopiaECola` e `pixQrSvg` (BR Code com o valor do saldo, gerados por `IPixPayloadBuilder`; `null` sem PIX configurado) — é daqui que Recepção/Financeiro exibem o QR no passo Pagamento (TELAS §3.9), sem precisar de `integracoes.ver` |
| POST | `/api/financeiro/os/{osId}/pagamentos` | `financeiro.receber` | `{tipo:"Advance|Settlement", metodo, valor, parcelas?, taxaPercent?, referencia?, troco?}` → `payment.received` |
| POST | `/api/financeiro/os/{osId}/cobranca` | `financeiro.receber` | **Onda 2e.** `{valor, metodo?, parcelas?}` → cobrança no intermediário configurado (Asaas/Stripe). `metodo`: `Pix` (devolve `copiaECola`/`qrImagemBase64`), `Credit` (com `parcelas`), `Boleto` (devolve a linha digitável em `copiaECola`) ou **nulo** para o cliente escolher na página do provedor; em todos, `checkoutUrl` é a página do provedor (o único lugar onde cartão é digitado). Reaproveita a cobrança aberta de mesmo valor, meio e parcelas; `400 cobranca_nao_emitida` quando não há intermediário, o meio está desligado no card, a credencial foi recusada ou o Asaas exige o CPF do cliente |
| GET | `/api/financeiro/cobrancas/{id}` | `financeiro.ver` / `os.entregar` | **Onda 2e.** Situação agora — consulta o provedor quando ainda está `Pending` e registra o pagamento se ele disser que caiu. É o que a tela chama de 4 em 4 s com o cliente no balcão |
| POST | `/api/financeiro/cobrancas/{id}/cancelar` | `financeiro.receber` | **Onda 2e.** O cliente pagou de outra forma. Fecha aqui e NÃO no provedor: se o PIX cair depois, o webhook ainda acha a cobrança |
| POST | `/api/financeiro/pagamentos/{id}/estornar` | `financeiro.receber` (G,O,F) | `{motivo}` → `Refund` |
| POST | `/api/financeiro/os/{osId}/pagar-depois` | `financeiro.pagar_depois` (G,O,F) | `{parcelas:[{vencimento, valor}]}` **ou** `{quantidade, primeiroVencimento, observacao?}` → `Receivable[]`, `PaymentStatus=Later`. A segunda forma foi acrescentada na Onda 2b porque é o que o passo Pagamento manda: a divisão em parcelas é feita no servidor, e a prévia na tela espelha a mesma conta. Idempotente |
| GET | `/api/financeiro/receber?status=&vencidasAte=` | `financeiro.ver` | Paginado |
| POST | `/api/financeiro/receber/{id}/quitar` | `financeiro.receber` | `{metodo, valor, referencia?}` |
| POST | `/api/financeiro/receber/{id}/cobrar` | `financeiro.receber` | WhatsApp `receivable.overdue` manual |
| GET | `/api/financeiro/comissoes?periodo=2026-12&usuarioId=` | `financeiro.comissoes` | Por mecânico com status |
| POST | `/api/financeiro/comissoes/fechar` | `financeiro.comissoes` (G,O,F) | `{periodo, usuarioId?, status:"Approved|Paid"}` |
| POST | `/api/financeiro/receber/{id}/cancelar` | `financeiro.receber` (G,O,F) | **Acrescentada na Onda 2b.** Cancela a parcela (acordo desfeito), sem apagar histórico |
| GET | `/api/financeiro/recibo/{pagamentoId}` | `financeiro.ver` | HTML de impressão |

**Restrições de papel são no endpoint, não só na permissão.** `financeiro.receber` inclui a Recepção, mas estorno, pagar-depois, cancelar parcela e fechar comissões são só Gerente, Dono e Financeiro. A permissão sozinha abriria essas quatro ações para o balcão.

### §18.1 Contas a pagar (FIN-05a) — o outro lado do caixa

Mesmo grupo `/api/financeiro` e mesma guarda (flag do módulo ANTES da permissão). A chave nova é
`financeiro.pagar` = **Dono, Gerente e Financeiro** — a Recepção fica de fora: ela recebe no balcão
na entrega, e decidir o que a OFICINA paga é outra coisa (a tela mostra aluguel, pró-labore e
salário). Como a chave já é exatamente esses três, as rotas de pagar e cancelar **não** chamam
`ExigirAutorizador`: seria redundante.

| Verbo | Rota | Permissão | Notas |
|---|---|---|---|
| GET | `/api/financeiro/a-pagar?status=&categoriaId=&venceAte=&venceDe=&fornecedorId=&contaFixaId=&q=` | `financeiro.ver` | Paginado. **Totais do RECORTE, não da página** (`totalEmAberto`, `totalVencido`, `vencidas`, `totalVenceHoje`, `venceHoje`, `totalProximos7`): quem paga conta soma antes de decidir |
| GET | `/api/financeiro/a-pagar/resumo` | `financeiro.ver` | Cartões: vence hoje, vencido, próximos 7 dias, pago no mês |
| GET | `/api/financeiro/a-pagar/{id}` | `financeiro.ver` | Com as baixas |
| POST | `/api/financeiro/a-pagar` | `financeiro.pagar` | Conta avulsa. Exige fornecedor OU favorecido |
| PUT | `/api/financeiro/a-pagar/{id}` | `financeiro.pagar` | `rowVersion`; valor não pode ficar abaixo do já pago |
| POST | `/api/financeiro/a-pagar/{id}/pagar` | `financeiro.pagar` | `{metodo, valor?, pagoEm?, juros?, desconto?, referencia?, comprovanteChave?}`. Parcial permitido; acima do saldo recusado |
| POST | `/api/financeiro/a-pagar/{id}/cancelar` | `financeiro.pagar` | Motivo ≥ 3. Conta com pagamento NÃO cancela: estorna-se |
| POST | `/api/financeiro/a-pagar/{id}/adiar` | `financeiro.pagar` | Só o vencimento |
| POST | `/api/financeiro/a-pagar/pagamentos/{id}/estornar` | `financeiro.pagar` | Linha nova com `ReversalOfId`, nunca exclusão |
| GET | `/api/financeiro/contas-fixas` | `financeiro.ver` | As regras |
| POST | `/api/financeiro/contas-fixas` | `financeiro.pagar` | Devolve a regra **e as ocorrências já geradas** |
| PUT | `/api/financeiro/contas-fixas/{id}` | `financeiro.pagar` | Devolve `atualizadas`/`regeradas` |
| POST | `/api/financeiro/contas-fixas/{id}/pausar` · `/retomar` · `/encerrar?cancelarFuturas=` | `financeiro.pagar` | Retomar NÃO cobra o período pausado |
| GET | `/api/financeiro/categorias` | `financeiro.ver` | 20 semeadas por oficina |
| POST/PUT | `/api/financeiro/categorias[/{id}]` · `/restaurar-padrao` | `configuracoes.editar` | Ajuste de sistema, como os tipos de manutenção. `Code` NUNCA muda: é por ele que as automáticas acham a categoria |
| POST | `/api/equipe/{id}/conta-fixa-salario` | `financeiro.pagar` | O salário da ficha vira conta fixa mensal. **Não é folha**: repete o valor definido |

**Zero códigos de erro novos** — tudo cai em `CodigosDoFinanceiro` e `FinanceiroAcesso.ErroHttp`.

**`rowVersion` vem NULO nas listas**, e é de propósito: as consultas são `AsNoTracking`, e
`db.Entry()` numa entidade não rastreada devolveria `xmin = 0`. Publicar esse zero fazia **todo**
pagamento feito a partir da lista bater em `conflito_edicao` — defeito real, encontrado clicando,
que os testes não pegam porque o SQLite não tem `xmin`.

**Três eventos, nenhum para o cliente**: `payable.due_today` (sino + grupo, 1×/dia),
`payable.overdue` (sino + equipe; **não** vai ao grupo — conta atrasada é constrangimento) e
`payable.created_automatically` (só sino). Nenhum define `CustomerId`, e há teste cravando: o
despachante escolhe o caminho do cliente por esse campo, e um descuido mandaria WhatsApp ao cliente
sobre o aluguel da oficina.

**Comissões** nascem na mesma transação de T26, dentro do `DeliveryService` (dependência opcional). A resposta de `POST /api/os/{id}/entrega` devolve a contagem real em `comissoes` — até a Onda 2b era `0` fixo, e o valor só aparecia quando o job rodava. O `finance.commission_generation` segue como rede de segurança. Comissão de item `ThirdParty` não é gerada, e item sem percentual no catálogo nem no mecânico também não (não há percentual padrão em `TenantSettings`).


### 18.1 Webhook de pagamento (anônimo)

`POST /api/webhooks/pagamentos/{asaas|stripe}/{tenantKey}` — o aviso do intermediário de que o pagamento (PIX, cartão ou boleto) caiu. **Responde `200 {ok:true}` SEMPRE** (chave errada, corpo ilegível, falha no meio): erro faz o provedor reenfileirar e repetir por horas.

Duas camadas de autenticação, e sem as duas nada é aplicado:
1. a `tenantKey` da URL — formato `slug-hmac12`, derivada com `info="pagamentos"`, **diferente da do webhook da uazapi** (aquela circula em prints e painéis de terceiros, e não pode disparar baixa de pagamento);
2. a assinatura do provedor — token `asaas-access-token` no Asaas, `Stripe-Signature` (HMAC-SHA256 do corpo cru, janela de 5 min) no Stripe.

O corpo é lido CRU e uma vez: a assinatura do Stripe é sobre os bytes exatos. Detalhes de cada provedor em INTEGRACOES §7.

## 19. Pesquisa (`/api/pesquisas`) — módulo `pesquisa` (flag `SurveyEnabled`)

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/pesquisas?de=&ate=&mecanicoId=&notaMax=` | `pesquisa.ver` | Respostas + `nps` do período (promotores − detratores) |
| POST | `/api/pesquisas/{id}/retorno` | `pesquisa.ver` | `{nota, feitoPor}` → fecha `FollowUpRequired` |
| GET | `/api/public/pesquisa/{token}` | anônimo | `{oficina, veiculo, respondida, perguntaTexto}` |
| POST | `/api/public/pesquisa/{token}` | anônimo | `{nota:0-10, comentario?}` → `{obrigado, linkAvaliacao?}`; `409 pesquisa_respondida`; dispara `survey.answered` / `survey.low_score` |

Opt-out público (`/api/public/optout/{token}`) é do módulo `clientes` — ver §4.1. As rotas públicas da pesquisa (`survey.sent` + `/p/pesquisa`) são Onda 1 (SAT-01a); as rotas internas `/api/pesquisas/*` são Onda 2 (SAT-01b).

## 20. Relatórios e Início (`/api/relatorios`, `/api/inicio`) — módulo `relatorios`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/inicio` | `relatorios.operacional` | Por papel: `{ kpis:{patioPorStatus, aguardandoCliente, prontos, atrasadas, faturamentoDia?}, atencao:[{tipo, rotulo, link, severidade}], agendaHoje:[…], radar:{novasHoje, matchesHoje}, integracoesComErro:[…], firstRun:{itens:[{chave, feito, link}]}|null, meuDia (mecânico):[cards], funilRadar (comercial):{…} }` |
| GET | `/api/relatorios/faturamento?de=&ate=&agrupar=dia|semana|mes` | `relatorios.gerencial` | Mão de obra × peças × terceiros × taxas − descontos |
| GET | `/api/relatorios/os?de=&ate=` | `relatorios.gerencial` | Por status, origem (quantas do Radar), tempo médio por etapa (de `ServiceOrderStatusHistory`), taxa de aprovação (orçamentos e itens) |
| GET | `/api/relatorios/mecanicos?de=&ate=` | `relatorios.gerencial` | Horas apontadas × vendidas, OS concluídas, retrabalho (garantia), ticket, NPS |
| GET | `/api/relatorios/clientes?de=&ate=` | `relatorios.gerencial` | Ticket médio, recorrência 12 m, novos × recorrentes, sem retorno 6 m+ |
| GET | `/api/relatorios/catalogo?de=&ate=` | `relatorios.gerencial` | Top serviços/peças, kits, itens mais recusados |
| GET | `/api/relatorios/radar?de=&ate=` | `relatorios.gerencial` / Sales | Funil: geradas → exibidas → match → respondidas → agendadas → entregues → receita; por usuário |
| GET | `/api/relatorios/financeiro?de=&ate=` | `relatorios.gerencial` (Finance) | Recebimentos por forma, inadimplência, comissões |
| GET | `/api/relatorios/estoque` | `relatorios.gerencial` | Parado > 180 dias, abaixo do mínimo, giro |
| GET | `/api/relatorios/*/csv` | idem | Mesmos filtros, `text/csv` |
| GET/POST | `/api/relatorios/resumos[/enviar-agora]` | `relatorios.gerencial` (P2) | Histórico `ScheduledReportRun`; envio manual do diário |

## 21. Auditoria (`/api/auditoria`) — módulo `auditoria`

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/auditoria?entidade=&entidadeId=&acao=&atorId=&de=&ate=&destaque=true` | `auditoria.ver` | Paginado `{id, at, entidade, entidadeId, entidadeRotulo, acao, ator, destaque, resumo}` |
| GET | `/api/auditoria/{id}` | `auditoria.ver` | `changesJson` completo (segredos nunca presentes) |
| GET | `/api/auditoria/csv` | `auditoria.ver` | |

## 22. Busca global (`/api/busca`) — módulo `busca`

`GET /api/busca?q=` (mín. 2 chars; `api`) → `{ tipoDetectado:"placa|telefone|numero|texto", acoes:[{tipo:"nova_entrada", placa:"ABC1D23"}], os:[OsResumo…≤5], veiculos:[{VeiculoResumo, cliente, ultimaVisita}…≤5], clientes:[{ClienteResumo, veiculos:2}…≤5] }`. Placa detectada e inexistente → `acoes` com "Nova entrada com a placa". Ordem dos grupos conforme `tipoDetectado`. Meta < 300 ms (índices GIN em `SearchText`).

## 23. Uploads e arquivos (`/api/arquivos`) — módulo `fundacao`

| Método | Rota | Descrição |
|---|---|---|
| POST | `/api/arquivos` (`upload`) | multipart genérico (logo da oficina, avatar, prévia de veículo, importação, **fotos do wizard de Nova entrada antes de a OS existir**) → `{id, url, contentType, sizeBytes}`; ≤ `MaxUploadMb`; tipos: imagem, pdf, csv, xlsx, mp4. Arquivo sem dono (não referenciado por `Attachment`/entidade) é apagado após 24 h |
| GET | `/api/arquivos/{storageKey}?t=` | Serve arquivo local com token assinado curto (1 h) quando `storage=Local`; S3 devolve URL pré-assinada |

## 24. Códigos de erro consolidados

| HTTP | code | Quando |
|---|---|---|
| 400 | `validacao` | Campo inválido (+ `fields`) |
| 400 | `telefone_invalido` | Telefone não normalizável por `Telefone.Normalizar` (INTEGRACOES §1) |
| 400 | `desconto_requer_aprovacao` | Desconto acima do limite sem G/O |
| 400 | `orcamento_vazio` · `fotos_minimas` · `checkin_incompleto` | Pré-condições de envio |
| 400 | `pagamento_pendente` · `aceite_incompleto` · `km_saida_invalido` | Entrega |
| 400 | `mensagem_longa` · `variavel_desconhecida` | Templates/mensagens |
| 400 | `cobranca_nao_emitida` | Cobrança PIX: sem intermediário configurado, credencial recusada, provedor fora do ar ou cliente sem CPF/CNPJ (o Asaas exige). A mensagem é o texto que a recepção lê; `409` com o mesmo code quando a cobrança já não está aberta |
| 400 | `motivo_obrigatorio` · `regra_invalida` · `degrau_base_obrigatorio` | Níveis (§25): mexer na mão sem motivo, regra que o avaliador não entende, tentativa de apagar o degrau de ordem 1 |
| 400 | `url_invalida` (também na biblioteca técnica, §26: link que não é http/https) · `url_bloqueada` · `papel_nao_permitido` · `ultimo_owner` · `admin_key_invalida`(401) | Config/equipe |
| 401 | `nao_autenticado` · `credenciais_invalidas` · `token_expirado` | Auth |
| 403 | `sem_permissao` · `modulo_desligado` · `usuario_inativo` | |
| 404 | `nao_encontrado` · `placa_nao_encontrada` · `cep_nao_encontrado` · `convite_invalido` · `link_invalido` | |
| 409 | `niveis_desligado` (módulo `niveis` desligado) · `degrau_em_uso` (degrau com cliente fixado na mão) · `cobranca_nao_emitida` (cobrança já fechada) · `conflito_edicao` · `transicao_invalida` · `os_aberta_para_veiculo` · `placa_duplicada` · `documento_duplicado` · `email_ja_cadastrado` · `conflito_agenda` · `estoque_com_reservas` · `sugestao_invalida` · `orcamento_ja_respondido` · `pesquisa_respondida` · `entrega_nao_disponivel` · `entrega_ja_assinada` · `fipe_sem_codigos` | |
| 410 | `convite_expirado` · `link_expirado` · `orcamento_expirado` | |
| 413 | `arquivo_grande` | |
| 429 | `muitas_requisicoes` · `limite_geracao_diaria` | |
| 502 | `provedor_indisponivel` · `ia_indisponivel` (com `fallback:true` no corpo quando houver) | |
| 503 | `os_nao_disponivel` | O módulo `os` não está no ar. Distingue "não dá para fazer agora" de erro de validação, e por isso **não** é 400: quem chama (a agenda) deve poder diferenciar e tentar de novo |

**Acrescentados na integração da Onda 2b** (estavam em uso no código sem constar nesta tabela):

| HTTP | code | Quando |
|---|---|---|
| 400 ou 409 | `operacao_invalida` | Ação que o estado atual não permite, fora da máquina de estados da OS. **400 por padrão; 409 quando o conflito é com outro registro** (é o caso da garantia já acionada e do pedido de peça já encerrado). Quem devolve 409 diz no corpo com o que conflita |

Os três códigos do módulo `orcamento` (`desconto_requer_aprovacao`, `orcamento_ja_respondido`, `orcamento_expirado`) já estavam nesta tabela, mas **não existiam em `Erros.Codigos`**, então nasceram como texto solto dentro do módulo. Agora existem como constante. A lição vale para o próximo: esta tabela é o contrato, `Erros.Codigos` é a implementação, e as duas precisam ser conferidas uma contra a outra ao fechar cada onda.

---

## 25. Níveis (`/api/niveis`) — módulo `niveis` (flag `TiersEnabled`)

> Entra depois da §24 de propósito: a §24 é apêndice e já é citada por número em outros documentos. Os códigos de erro novos estão lá dentro, na tabela consolidada.

Três assuntos no mesmo módulo (NIVEIS.md): a **escada do cliente**, a **marca Cliente+ (VIP, separada da escada)** e o **nível da equipe**. Com `TiersEnabled=false` toda rota aqui responde `409 niveis_desligado` — e nenhuma outra tela do sistema muda.

**Dois `config` e não um** (`/cliente/config` e `/equipe/config`): os dois lados ligam e desligam separados (`CustomerTiersEnabled`, `TeamLevelsEnabled`) e cada um é de um dono no código. A tela de Configurações › Níveis chama os dois, uma aba cada.

**O selo NÃO se busca por aqui em lista.** Card do cliente, cabeçalho da OS, card do Radar e resultado da busca recebem o selo **embutido no DTO do próprio módulo** (`{degrau:{nome,cor,ordem}, vip:bool}`), resolvido no servidor pela porta `ITierReader`. Uma chamada por linha de lista seria N+1 no celular da recepção.

### 25.1 Régua (`niveis.editar`)

| Método | Rota | Descrição |
|---|---|---|
| GET | `/api/niveis/cliente/config` | `{ligado, degraus:[{id, nome, ordem, cor, regras, beneficios, ativo, clientes}], vip:{ligado, nome, cor, automaticoLigado, regras, beneficios, carenciaDias, avisarCliente, clientes}, metricas:[{campo, rotulo, tipo, unidade}], calculadoEm}`. `metricas` é o catálogo de campos do editor de regra — a tela monta o editor a partir dele, sem lista fixa no front |
| GET | `/api/niveis/equipe/config` | `{ligado, rankingPublico, niveis:[{id, nome, ordem, cor, requisitos, efeitos, ativo, pessoas}], metricas:[{campo, rotulo, tipo, unidade, alvo, faixa}], calculadoEm}` |
| PUT | `/api/niveis/cliente/degraus` | A escada INTEIRA de uma vez: `{degraus:[{id?, nome, ordem, cor, regras, beneficios, ativo}]}`. Vem como bloco porque renomear, reordenar e mexer no número é uma edição só. O degrau de ordem 1 é a base, não tem regra e não pode sair |
| PUT | `/api/niveis/cliente/vip` | `{ligado?, nome?, cor?, automaticoLigado?, regras?, beneficios?, carenciaDias?, avisarCliente?}` |
| POST | `/api/niveis/cliente/simular` | Mesmo corpo do PUT (escada e/ou VIP), **sem salvar** → `{degraus:[{nome, ordem, clientes, de:[{degrau, quantos}]}], vip:{quantos, ganham, perdem}}`: quantos clientes caem em cada degrau e quem muda. É a exigência de NIVEIS §5.7 — a oficina vê o efeito antes de aplicar |
| PUT | `/api/niveis/equipe/niveis` | Igual à escada do cliente, com `requisitos` e `efeitos` |
| PUT | `/api/niveis/equipe/ranking` | `{publico}` — o mural (NIVEIS §3.4, opt-in) |
| POST | `/api/niveis/recalcular` | Roda o cálculo agora, sem esperar as 02:00. Idempotente |

### 25.2 Cliente (`niveis.ver`; escrever exige `niveis.editar` / `niveis.marcar_vip`)

| Método | Rota | Descrição |
|---|---|---|
| GET | `/api/niveis/clientes/{clienteId}` | `{degrau:{id, nome, cor, ordem}, manual:{degrauId, ate, motivo}?, vip:{marcado, desde, manual, ate, motivo}, beneficios:[{chave, rotulo, valor, fonte:"degrau"\|"vip"}], metricas:{…}, score, calculadoEm, historico:[{de, para, motivo, automatico, por, em}]}`. `beneficios` já vem **resolvido pelo melhor-dos-dois** (NIVEIS §2.4) e cada linha diz de onde veio |
| POST | `/api/niveis/clientes/{clienteId}/degrau` | `{degrauId, motivo, ate?}` — fixa o degrau na mão (`niveis.editar`). Motivo obrigatório |
| DELETE | `/api/niveis/clientes/{clienteId}/degrau` | Devolve o cliente ao cálculo automático |
| POST | `/api/niveis/clientes/{clienteId}/vip` | `{marcar, motivo, ate?}` (`niveis.marcar_vip`). `marcar: false` **desmarca e mantém desmarcado** mesmo que a regra automática bata: a decisão humana fica gravada, não só a marca |

### 25.3 Equipe (`niveis.equipe_ver`)

| Método | Rota | Descrição |
|---|---|---|
| GET | `/api/niveis/equipe` | Lista. Papel sem `Total` (modo `p`) recebe **só a própria linha**, a não ser que `TeamRankingPublic` esteja ligado |
| GET | `/api/niveis/equipe/{userId}` | `{nivel, pontos, nivelDesde, metricas:[{campo, rotulo, valor, alvo, faixa, peso, conta}], historico:[…]}`. `conta` é a conta aberta de como o número saiu — cada um sempre vê a sua |
| GET | `/api/niveis/equipe/pendentes` | `niveis.editar`. Quedas que o worker SUGERIU e esperam confirmação humana (NIVEIS §3.4: o worker sugere, o gerente aplica) |
| POST | `/api/niveis/equipe/{userId}/nivel` | `niveis.editar`. `{nivelId, motivo}` — aplica subida ou confirma queda. Motivo obrigatório, sempre auditado |

**Aderência ao tempo padrão é FAIXA, não corrida** (NIVEIS §3.2): a métrica devolve `alvo` e `faixa`, e a tela mostra a faixa saudável. Premiar "quanto menor, melhor" paga serviço mal feito.

---

### 25.4 Formas fechadas na implementação (07/12/2026)

O §25 descrevia os campos; a implementação fechou as formas abaixo. Registradas aqui porque o front consome exatamente isto.

**`beneficios`** (de um degrau ou da marca) é objeto, não lista: `{descontoPercentual, prioridadeAgenda, garantiaDias, garantiaKm, cortesias[], pesoRadar, avisarSubida, modeloDeMensagemRadar}`. Quem edita a régua **devolve `modeloDeMensagemRadar` como veio** mesmo sem editá-lo — sem isso, salvar a régua apagaria em silêncio o modelo de mensagem do Radar.

**`cor` é hexadecimal** (`#rgb`, `#rrggbb` ou `#rrggbbaa`) e o servidor VALIDA. A paleta da tela grava hex; o selo mapeia hex → cor de `Badge` e usa o hex no pontinho. Hex fora da paleta aparece como "Personalizada (#…)".

**`carenciaDias` é POR DEGRAU**, não da escada (a dúvida ficou aberta no §25.1): dá para a oficina querer carência maior no topo, onde cair dói mais. O `degraus[]` também traz `base: true` no degrau de ordem 1.

**`efeitos` da equipe**: `{comissaoPercentual, limiteDeDesconto, podeMarcarProntoSemConferencia, pesoNaAtribuicao}` — o peso é **inteiro** (0 = sem preferência), não booleano.

**`GET /equipe`** devolve `{items, total, rankingPublico, vejoTodos}`; `vejoTodos` poupa a tela de deduzir a permissão. **`GET /equipe/pendentes`** devolve `{items, total}` e o motivo, a data da sugestão e o `nivelId` vivem dentro de `para`.

**`POST /cliente/simular`** recebe `{degraus, vip}` (e não os campos do VIP na raiz, que era a leitura ambígua de "mesmo corpo do PUT").

**Ficha do cliente (§25.2)** traz também `vip.nome`, `vip.cor` — para o selo não exigir uma segunda chamada — e `historico[].tipo` (`"Degrau"`/`"Vip"`), sem o qual a tela não sabe de qual das duas marcas a linha fala.

**`POST /api/niveis/recalcular`** (a rota dos dois lados) devolve `{cliente, equipe, em}`: com um lado desligado, o outro roda e a tela precisa saber qual. Os dois lados têm também `/cliente/recalcular` e nada mais — a rota geral é a única que atravessa os dois, e por isso mora no integrador.

**Primeira classificação não publica evento.** Ligar o módulo numa oficina com 500 clientes mandaria 500 avisos de "subiu de nível" sem ninguém ter subido: o primeiro cálculo só grava histórico.

## 26. Biblioteca técnica (`/api/tecnico`) — módulo `tecnico`, **só link**

Manual, diagrama elétrico, vista explodida, tabela de torque. **Nada é hospedado** (APIS-EXTERNAS-VERIFICADAS §8): esse conteúdo é licenciado, e guardar cópia põe a oficina em risco de direito autoral. O módulo faz duas coisas, as duas sem hospedar nada:

1. **Buscas prontas** — monta a URL que cai no lugar certo a partir do veículo que já está na tela. Diagrama vai para a **aba de imagens** do buscador (diagrama é imagem) e vídeo vai para o YouTube. O ganho sobre buscar à mão é não ter de digitar "Honda CG 160 Fan 2018" com a chave de roda na outra mão.
2. **Acervo de links da oficina** — o que ela achou e quer achar de novo, classificado por marca/família/ano/categoria/sistema. Só URL, título e observação.

Sem flag de módulo: não custa nada ligado e não há o que configurar.

| Método | Rota | Permissão | Descrição |
|---|---|---|---|
| GET | `/api/tecnico/buscas?veiculoId=&sistema=&buscador=` | `tecnico.ver` | `{veiculo:{marca, familia, ano, categoria}, sistemas:[…], buscas:[{tipo, rotulo, termo, url}]}`. Sem `veiculoId`, aceita `marca`/`familia`/`ano`/`categoria` soltos (veículo que ainda não existe). **Veículo sem nenhum dado devolve `buscas: []`** — botão que leva a uma busca vazia queima a confiança na tela |
| GET | `/api/tecnico/links?veiculoId=&marca=&familia=&ano=&sistema=&tipo=&q=&page=&pageSize=` | `tecnico.ver` | Links do acervo que **servem para aquele veículo**: campo nulo no link = "serve para qualquer um". Ordem: mais usados primeiro, depois mais recentes — o acervo se organiza pelo uso |
| POST | `/api/tecnico/links` | `tecnico.editar` | `{titulo, url, tipo, marca?, familia?, anoDe?, anoAte?, categoria?, sistema?, observacao?}` → `400 url_invalida` para o que não é `http(s)` |
| PUT | `/api/tecnico/links/{id}` | `tecnico.editar` | Mesmos campos |
| DELETE | `/api/tecnico/links/{id}` | `tecnico.editar` | Inativa (o link pode estar citado numa OS antiga) |
| POST | `/api/tecnico/links/{id}/usei` | `tecnico.ver` | Conta um uso e marca a data. É o que faz o link bom subir na lista — e `tecnico.ver` de propósito: quem usa é o mecânico, que não edita o acervo |

**Tipos de link**: `manual`, `diagrama`, `vista_explodida`, `torque`, `boletim`, `procedimento_proprio`, `video`, `outro`. `procedimento_proprio` é o que com o tempo vira o acervo da casa — e o único que a oficina de fato produz.

**Integração paga opcional (futuro)**: se o dono assinar um fornecedor (Autodata, Alldata, TecDoc), ele entra na tela de Integrações como o provedor de placa, e `GET /api/tecnico/buscas` passa a consultá-lo antes dos buscadores. Sem assinatura, o módulo funciona com o acervo da própria oficina — que é o caso de hoje.


**Sites de referência** (acrescentado em 07/12/2026; detalhes e verificação em `APIS-EXTERNAS-VERIFICADAS.md` §8.3). Além das buscas genéricas, `GET /buscas` devolve, quando a marca está no mapa:

- **`Manual do modelo (PDF)`** — LINK DIRETO para `manualpdf.com.br/{marca}/{modelo}-{ano}/manual`, não busca. Exige marca mapeada **e** família **e** ano (sem o ano a URL ficaria quebrada). Modelo que o site não tem redireciona para a página da marca.
- **`No site da {Marca}`** — busca restrita ao domínio da montadora (`site:vw.com.br …`). Exige só a marca mapeada; não depende do ano.
- **`Diagrama de fusíveis`** — busca própria, em imagens, para todo veículo.

Marca fora do mapa **não** recebe os dois primeiros: chutar o slug mandaria a recepção para a home de um site de manuais, parecendo que o sistema achou o manual. Os dois viajam com `tipo: "manual"` (o ícone é o mesmo; a diferença está no rótulo) e vêm **primeiro na lista**, porque link direto vale mais que busca.
### 26.1 Formas fechadas na implementação (07/12/2026)

**Os tipos viajam no nome C#**, não em snake_case: `VistaExplodida`, `ProcedimentoProprio`. A tabela acima escreve `vista_explodida` porque é como se lê; a conversão mora num lugar só (`TiposDeLink`, em `Endpoints/Tecnico/Dtos.cs`) e a coluna guarda o nome C#, como todo enum do sistema.

**`GET /buscas`** devolve também `buscador` (o escolhido) e `buscadores[]` (os aceitos), e `veiculo` leva `modelo` e `categoriaRotulo`. `veiculoId` que não existe **cai nos parâmetros soltos** em vez de `404`: a gaveta abre de uma tela já montada, e derrubar a busca porque o id envelheceu seria pior que buscar pelo que se sabe.

**`GET /links`** devolve `{items, total, page, pageSize}` **mais** `tipos[]`, `sistemas[]` e `marcas[]` — só o que EXISTE no acervo, para os `Select` da tela não listarem possibilidades vazias. Aceita `incluirInativos=true` (aba Arquivados) e `tipo` como lista separada por vírgula.

**Cada link** traz, além dos campos de gravação: `tipoRotulo`, `categoriaRotulo`, `alcance` ("Honda · CG 160 · 2016–2020 · elétrica", ou "Qualquer veículo"), `usos`, `ultimoUsoEm`, `ativo` e `criadoEm`. `alcance` é texto pronto porque montá-lo na tela daria duas versões da mesma frase.

**`PUT`** aceita `ativo: true` (devolve ao acervo). **`DELETE` responde `200` com o link**, não `204`: a tela precisa dizer "arquivado, continua lá".

Erros a mais do que a tabela acima lista:

| Código | HTTP | Quando |
|---|---|---|
| `operacao_invalida` | 409 | Mesma URL com o MESMO recorte. O corpo traz `link`, o existente — a mesma página com recortes diferentes é caso legítimo e não é barrada |
| `validacao` | 400 | Quando há outros campos errados junto com a URL: um código só não comportaria os dois, então vem `fields.url` |
| `validacao` (`fields.marca`) | 400 | Família sem marca. "Gol" sem marca apareceria em qualquer modelo homônimo |
