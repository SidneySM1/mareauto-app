# Maré Auto · Contexto técnico para quem implementa

> Documento de referência para IAs e desenvolvedores. Lê-se ANTES de escrever qualquer arquivo.
> Produto: sistema de gestão para oficina mecânica / autocenter ("Maré Auto"). Idioma da interface: pt-BR.
> Pasta do projeto: `C:\Users\Sidney\mare-auto` (monorepo: `src/backend` .NET 10 + `src/frontend` React 19).

---

## 1. Origem dos padrões (NÃO copiar regra de negócio, SÓ mecanismo)

| O que reaproveitar | De onde | Caminho local |
|---|---|---|
| Arquitetura backend (.NET 10 Minimal API, módulos `IEndpointModule`, pipeline fixo, EF Core 10 + Npgsql, tenant filter, Serilog, Dockerfile) | Assinko | `C:\Users\Sidney\assinko-app\src\backend\` |
| Cliente uazapi + tela de configuração por tenant (token nunca volta no GET) | Koryum | `C:\Users\Sidney\koryum-app\src\backend\NeoHub.Infrastructure\Services\Uazapi\UazapiClient.cs` e `...\NeoHub.API\Endpoints\NeoTeam\Settings\IntegrationSettingsEndpoints.cs` |
| Cliente KyLLM (LLM compatível com OpenAI) | Koryum + guia | `C:\Users\Sidney\koryum-app\src\backend\NeoHub.Infrastructure\Services\Integrations\KyLLMTranscriptionClient.cs` e `C:\Users\Sidney\neohub\KyLLM-Guia.md` |
| Front: componentes Untitled UI (base/application), estilos, `lib/api/client.ts`, auth provider, theme provider, sidebar responsiva, toaster/notify, tabela + mobile-list, modais, drawer | Indiko | `C:\Users\Sidney\indiko-frontend\src\` |
| Guia geral de convenções (cores semânticas, Select com `label`, kebab-case, prefixo `Aria*`) | NeoHub | `C:\Users\Sidney\neohub\NEOHUB_DEV_GUIDE.md` |

Nada do Indiko (afiliados, campanhas, recompensas), do Assinko (assinatura) ou do Koryum (clínica) entra no Maré Auto. Só mecanismo.

---

## 2. Toolchain disponível na máquina

- .NET SDK 10.0.401 · `dotnet ef` 10.0.13 · Node 24.21 · npm 11.19 · git 2.56 · Docker 29 (daemon pode estar parado).
- Sem `psql` local. Banco PostgreSQL via Docker (`docker compose -f docker/docker-compose.local.yml up -d db`) quando o daemon estiver de pé.
- Comandos de verificação obrigatórios antes de declarar algo pronto:
  - Backend: `cd src/backend && dotnet build MareAuto.slnx -warnaserror:CS8600,CS8602,CS8603,CS8604`  (mínimo: `dotnet build` sem erros)
  - Frontend: `cd src/frontend && npx tsc -b && npx vite build`
  - Testes: `dotnet test src/backend/MareAuto.slnx` e `npm test` no front (vitest).

---

## 3. Layout do repositório

```
mare-auto/
├── docs/                          # BRIEF, CONTEXTO (este), REQUISITOS, DOMINIO, API, TELAS, NOTIFICACOES, IA, INTEGRACOES, PLANO, APIS-EXTERNAS-VERIFICADAS
├── docker/                        # Dockerfile.api, Dockerfile.front, docker-compose.local.yml, nginx template
├── src/
│   ├── backend/
│   │   ├── MareAuto.slnx
│   │   ├── MareAuto.Domain/        # Entidades (sem dependência externa), enums, eventos de domínio
│   │   ├── MareAuto.Infrastructure/# EF Core (AppDbContext, Configurations, Migrations), serviços externos (uazapi, KyLLM, FIPE, placa, imagens), workers
│   │   ├── MareAuto.API/           # Endpoints (IEndpointModule por módulo), DTOs, Hospedagem (pipeline, auth, cors, rate limit), Middleware
│   │   ├── MareAuto.Host/          # Program.cs, appsettings*.json
│   │   └── MareAuto.Tests/         # xUnit
│   └── frontend/                   # Vite + React 19 + TS + Tailwind v4 + Untitled UI (react-aria-components)
│       ├── src/components/{base,application,foundations,features,shared}
│       ├── src/pages/<modulo>/
│       ├── src/lib/api/<modulo>.ts  + client.ts + index.ts
│       ├── src/lib/{auth.tsx,notify.tsx,query.ts}
│       ├── src/layouts/app-layout.tsx
│       ├── src/providers/{theme-provider,router-provider}.tsx
│       └── src/styles/{globals,theme,typography}.css
```

---

## 4. Backend — regras

### 4.1 Projetos e namespaces
- `MareAuto.Domain` → namespaces `MareAuto.Domain.Entities`, `MareAuto.Domain.Enums`, `MareAuto.Domain.Events`, `MareAuto.Domain.Common` (`BaseEntity`, `TenantEntity`, `Telefone`, `Documentos`, `Placa`), `MareAuto.Domain.Abstractions` (interfaces compartilhadas entre módulos: `IUazapiClient`, `IWhatsAppSender`, `IKyLlmClient`, `IFipeClient`, `INotificationDispatcher`, `IScheduledJob`, `IUnitOfWork`, `IFileStorage`… — lista em `PLANO.md` §3.1) e `MareAuto.Domain.ServiceOrders` (`ServiceOrderStateMachine`, fonte única das transições).
- `MareAuto.Infrastructure` → `MareAuto.Infrastructure.Data` (AppDbContext, `Configurations/`, `Migrations/`), `MareAuto.Infrastructure.Services.<Area>`.
- `MareAuto.API` → `MareAuto.API.Endpoints.<Modulo>`, `MareAuto.API.Hospedagem`, `MareAuto.API.Middleware`, `MareAuto.API.Common`.
- `MareAuto.Host` → `Program.cs` top-level.
- Target `net10.0`, `Nullable` e `ImplicitUsings` ligados. Pacotes: `Npgsql.EntityFrameworkCore.PostgreSQL 10.*`, `Microsoft.EntityFrameworkCore.Design 10.*`, `Microsoft.AspNetCore.Authentication.JwtBearer 10.*`, `Microsoft.AspNetCore.OpenApi 10.*`, `Serilog.AspNetCore 9.*`, `Serilog.Sinks.Console`, `Serilog.Sinks.File`, `System.IdentityModel.Tokens.Jwt 8.*`, `Microsoft.AspNetCore.Identity` (só o `PasswordHasher`, sem Identity completo), `Scalar.AspNetCore` ou `MapOpenApi` nativo para docs.

### 4.2 Entidades
```csharp
public abstract class BaseEntity
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? UpdatedAt { get; set; }
}
public abstract class TenantEntity : BaseEntity { public Guid TenantId { get; set; } }
```
- Toda entidade de negócio herda `TenantEntity` e recebe filtro global `e.TenantId == _currentTenantId` no `AppDbContext`. **Exceções nominais** (herdam só `BaseEntity`, sem `TenantId`, fora do filtro; nunca guardam dado de cliente): `Tenant`, `VehicleModelImage` (cache global de prévias de modelo) e `MaintenanceSchedule` (tabela global de intervalos por modelo). Lista fechada em `DOMINIO.md` §1; qualquer outra entidade é `TenantEntity`.
- `TenantId` é Guid solto (sem FK para fora do schema). Schema único: `auto`. Tabelas em `snake_case` no plural (`service_orders`, `vehicles`).
- Enums gravados como `string` (`HasConversion<string>()`), nunca int.
- Dinheiro em `decimal(12,2)`. Datas sempre `DateTime` UTC (`timestamptz`). Datas sem hora (agenda) em `DateOnly`.
- **Configuração EF por entidade em arquivo próprio** `Infrastructure/Data/Configurations/<Entidade>Configuration.cs : IEntityTypeConfiguration<T>`; o `AppDbContext.OnModelCreating` chama `ApplyConfigurationsFromAssembly`. Assim módulos diferentes não editam o mesmo arquivo.
- **DbSets por módulo em partial class**: `Infrastructure/Data/AppDbContext.<Modulo>.cs` (`public partial class AppDbContext { public DbSet<Vehicle> Vehicles => Set<Vehicle>(); ... }`). O arquivo principal `AppDbContext.cs` NÃO é editado por módulo nenhum.

### 4.3 Multi-tenant e identidade
- `ITenantProvider` lê claims `tenant_id` e `branch_id` do `HttpContext`; fora de requisição, `NullTenantProvider` (filtro desligado — workers recortam na mão).
- Claims do JWT (`MapInboundClaims = false`): `sub` (user id), `tenant_id`, `role`, `name`, `email`, `jti`. **Nunca** `ClaimTypes.NameIdentifier`.
- Helper obrigatório em `MareAuto.API.Common.Usuario`: `static bool TryTenant(HttpContext, out Guid)`, `static Guid? UserId(HttpContext)`, `static string? Role(HttpContext)`.
- Login: e-mail + senha (`PasswordHasher<AppUser>`), access token 8h + refresh token opaco (tabela `refresh_tokens`, hash SHA-256) 30 dias. Convite de equipe por link com token (aceite define senha). Recuperação de senha por link.
- Papéis (`UserRole`, string): `Owner` (dono), `Manager` (gerente), `Receptionist` (recepção), `Sales` (comercial), `Mechanic` (mecânico), `MechanicAssistant` (auxiliar), `Finance` (financeiro), `Stock` (estoquista). Matriz de permissão central em `MareAuto.API.Common.Permissoes` — um lugar só.

### 4.4 Endpoints
- Um arquivo por módulo: `Endpoints/<Modulo>/<Modulo>Endpoints.cs : IEndpointModule` com `MapEndpoints(IEndpointRouteBuilder)`. Grupo `app.MapGroup("/api/<modulo>").WithTags("<Modulo>").RequireAuthorization()`.
- Rotas públicas (acompanhamento do cliente) em `/api/public/...` com `AllowAnonymous` e token opaco na URL. **Exceções nominais** com `AllowAnonymous` fora de `/api/public/` (lista fechada): `GET /api/health`; `GET /api/vehicles/brands/{brand}/logo` e `GET /api/vehicles/preview/imagem` (imagens para `<img src>`, inclusive nas páginas `/p/*`; sem dado de cliente; `Cache-Control: public`); `POST /api/webhooks/uazapi/{tenantKey}` (entrada da uazapi; responde `200` sempre); `POST /api/webhooks/pagamentos/{tenantKey}` (retorno de Asaas/Stripe; assinatura conferida no corpo). Qualquer outra rota anônima é erro de revisão. As de `/api/public/` ficam na política de limite `public`.
- DTOs como `record` no mesmo arquivo ou em `Endpoints/<Modulo>/Dtos.cs`. Request em `camelCase` JSON (padrão do System.Text.Json).
- Erros: `Results.BadRequest(new { error = "mensagem em português", code = "snake_case" })`; 403 `Results.Json(new { error, code }, statusCode: 403)`. Listas paginadas: `{ items, total, page, pageSize }`.
- Validação na mão no endpoint (sem FluentValidation). Mensagens de erro em português, dizendo o que fazer.
- Toda mutação relevante grava `ActivityLog` (entityType, entityId, action, actorId, actorName, changesJson).

### 4.5 Migrations
- Geradas com `dotnet ef migrations add <Nome> --project MareAuto.Infrastructure --startup-project MareAuto.Host --output-dir Data/Migrations` usando `AppDbContextFactory : IDesignTimeDbContextFactory` (connection string de design-time descartável).
- `MigrationsHistoryTable("__EFMigrationsHistory", "auto")`. `SeedData.InitializeAsync` roda `MigrateAsync` no arranque e semeia o tenant de demonstração quando `Seed:Demo=true`.
- Módulos NÃO geram migration cada um: quem integra gera UMA migration depois de todas as entidades existirem.

### 4.6 Serviços externos (todos com interface + implementação + `IsConfigured`)
- `IUazapiClient` (header `token`; `POST /send/text {number,text}`, `POST /send/media`, `GET /instance/status`, `POST /group/list`). Config por tenant no banco (`IntegrationSetting` com `Provider="uazapi"`, segredos cifrados com `IEncryptionService` AES — chave `Encryption:Key`).
- `IKyLlmClient` (`POST {BaseUrl}/chat/completions`, `Authorization: Bearer`, modelo `kyllm-rapido` padrão; `response_format {type:"json_object"}` quando precisar JSON; `max_tokens` ≥ 2000 ou ausente; retry só em 429 `limite_gateway` e 5xx; 402 = sem crédito → aviso).
- `IFipeClient` (Parallelum v2 `https://parallelum.com.br/fipe/api/v2/cars/brands` … e BrasilAPI `https://brasilapi.com.br/api/fipe/...` como reserva). Cache em memória 24h.
- `IPlateLookupProvider` (consulta de placa; provedores plugáveis: `apiplacas`, `apibrasil`, `none`). Sem chave → front cai no fluxo FIPE manual.
- `IVehicleImageProvider` (prévia do modelo: Wikipedia `pageimages` em pt e en; **cache obrigatório em disco** `storage/vehicle-images/` via `IFileStorage`, 30 dias, com cache negativo 7 dias) e `IBrandLogoProvider` (SimpleIcons slug → mapa manual Wikimedia Commons → SVG com iniciais; **sem Clearbit**, que não responde — `APIS-EXTERNAS-VERIFICADAS.md` §4.4). Servidos pelo próprio backend (`GET /api/vehicles/brands/{brand}/logo` e `GET /api/vehicles/preview/imagem?brand=&model=&year=`, ambos anônimos e `image/*`; `GET /api/vehicles/preview?brand=&model=&year=` autenticado devolve só `{imagemUrl, source, title}`) para o front **nunca** referenciar `upload.wikimedia.org` nem outro CDN de terceiro.
- `INotificationDispatcher`: recebe evento de domínio → regras (quem, canal) → grava `Notification` (in-app) e `OutboxMessage` (WhatsApp) → `OutboxWorker` envia via `IWhatsAppSender` (v1: única implementação `UazapiWhatsAppSender` sobre `IUazapiClient`, escolhida por `IntegrationSetting.Provider`) com retry (3 tentativas: 1 min, 5 min, 30 min) e grava `status`, `error`, `providerMessageId`. Regras de tempo (lembretes, expirações, resumos) são `IScheduledJob` por módulo executados por um `SchedulerWorker` único da fundação.
- Templates de mensagem (`MessageTemplate`, por tenant, por evento, com variáveis `{{cliente.nome}}` etc.) com padrão semeado e editáveis na tela de Mensagens.

### 4.7 Hospedagem
- `Program.cs` enxuto: cada preocupação em `MareAuto.API.Hospedagem/*.cs` (`Autenticacao.cs`, `Pipeline.cs`, `PoliticaDeCors.cs`, `LimiteDeRequisicoes.cs`, `Observabilidade.cs`, `ResolucaoDeTenant.cs`).
- Ordem do pipeline: `GlobalExceptionMiddleware` → `UseSerilogRequestLogging` → CORS (dev) → `UseAuthentication` → `UseRateLimiter` → `UseAuthorization` → endpoints.
- `GET /api/health` anônimo. OpenAPI em `/openapi/v1.json` (dev).
- Config por `appsettings.json` + variáveis `__` (ex.: `ConnectionStrings__Default`, `Jwt__Secret`, `Encryption__Key`, `KyLLM__BaseUrl`). Sem Redis obrigatório: cache em `IMemoryCache`.

---

## 5. Frontend — regras

### 5.1 Stack e base
- Copiar de `indiko-frontend`: `package.json` (ajustar nome), `vite.config.ts`, `tsconfig*.json`, `.prettierrc`, `index.html`, `src/styles/*`, `src/components/base/**`, `src/components/application/**`, `src/components/foundations/**`, `src/utils/{cx,phone,copy-text,is-react-component}.ts`, `src/lib/api/client.ts`, `src/lib/query.ts`, `src/lib/notify.tsx`, `src/providers/*`, `src/components/application/app-navigation/**`, a estrutura da sidebar em `components/features/navigation/app-sidebar.tsx` (simplificada: sem afiliados/empresas).
- **Não** copiar nada de `features/affiliate*`, `campaigns`, `indications`, `payout-requests`, `rewards`, `my-affiliate`, `companies`, `invites`, `terms`.
- Tema: classe `.theme-mare` no `<html>` sobrescrevendo `--color-brand-*` (paleta azul-petróleo/teal "maré": 600 = `#0e7490`-ish; definir escala 25…950). Logo em `public/brand/logo.svg` (texto "Maré Auto" + marca simples em SVG).
- Dark mode por classe `dark-mode` (ThemeProvider). Tudo com tokens semânticos (`text-primary`, `bg-secondary`, `border-secondary`, `fg-quaternary`, `text-brand-secondary`, `bg-brand-solid`…). **Proibido** `text-gray-900`, `bg-blue-600` etc.

### 5.2 Convenções
- Arquivos em `kebab-case`. Imports de `react-aria-components` com prefixo `Aria*`.
- `Select`/`ComboBox` recebem items com `{ id, label, supportingText?, avatarUrl?, icon? }`.
- Chamadas HTTP só em `src/lib/api/<modulo>.ts`, agrupadas em `export const <modulo>Api = {...}` e registradas em `src/lib/api/index.ts` no objeto `api`.
- Dados com TanStack Query (`useQuery`/`useMutation`), chaves `["<modulo>", tenantScope, ...params]`. Invalidar após mutação.
- Toasts via `notify.success/warning/error`. Erros de API: `ApiError` com `status`, `message`, `data.code`.
- Formulários: estado local + validação simples; máscaras pt-BR (telefone, placa `AAA-9A99`/`AAA-9999`, dinheiro, km).
- Rotas em `src/main.tsx` dentro de `<Route element={<AppLayout />}>`. Páginas em `src/pages/<modulo>/<nome>.tsx`, `export default`.
- Cada página começa com `<div className="flex flex-col gap-6 px-4 py-6 lg:px-8">` e um `<header>` com `h1.text-display-xs.font-semibold.text-primary` + `p.text-md.text-tertiary`.

### 5.3 Responsividade (100% mobile)
- Mobile-first. Breakpoints Tailwind: `sm` 640, `md` 768, `lg` 1024, `xl` 1280.
- Sidebar vira header + gaveta abaixo de `lg` (já vem do Indiko). Adicionar **barra inferior (bottom tab bar)** no mobile com 5 atalhos: Início, OS, Radar (destaque central), Agenda, Mais.
- Tabelas: `TableCard` no desktop e `MobileList` (cards) abaixo de `md` — padrão já existente em `components/application/table/mobile-list.tsx`.
- Botões de ação principais no mobile fixos no rodapé (`sticky bottom-0`) dentro de modais/slideouts.
- Alvos de toque ≥ 44px. Nada depende de hover.
- Radar (reels): `snap-y snap-mandatory overflow-y-scroll`, um card por tela, gestos de swipe vertical, teclado ↑/↓ no desktop, `prefers-reduced-motion` respeitado.
  **`h-dvh` só na RAIZ da página, e `h-full` em tudo abaixo dela** — esta linha mandava `h-dvh`
  no deck e no cartão, e isso já custou duas telas sem saída. Medido em 13/12/2026, em 390 px:
  - o deck divide a coluna com o cabeçalho (60 px) e os banners; com `h-dvh` ele fica exatamente
    a altura deles mais alto que o próprio espaço e termina **60 px abaixo da dobra**;
  - a raiz é `overflow-hidden`, e `overflow:hidden` **não** impede rolagem por programa: o
    navegador rola esse contêiner sozinho ao trazer para a vista o cartão que recebeu foco, e vão
    junto o cabeçalho e o X de "Sair do Radar" — que no celular é a única saída da tela;
  - mas tirar o `h-dvh` da RAIZ também não serve: o `<main>` do layout é `flex-1` numa coluna
    `min-h-dvh` e não oferece altura definida, então `h-full` ali cai em `auto` e a cadeia inteira
    desaba — medido, cada cartão foi de 733 para **6774 px**. A raiz é a única altura definida da
    cadeia; quem tirar precisa dar outra no lugar.
  - **toda caixa entre a raiz e o cartão precisa passar a altura adiante.** Uma única caixa
    `w-full` sem altura no meio do caminho faz o `h-full` do cartão cair em `auto`, e aí o cartão
    mede o próprio conteúdo: os dez da fila deram dez alturas (544 a 733 px), porque a foto
    (`h-2/5`) também caiu em `auto` e assumiu a proporção do arquivo. Num celular de 640 px de
    altura isso jogava o rodapé de Pular/Match para fora da tela, e o `snap-mandatory` não deixa
    parar no meio para alcançá-lo.
  - a trava disso é `src/frontend/responsivo/radar.spec.ts`, que mede as três larguras (390×844,
    390×640 e 1280×800) e prova a régua por mutação. O que ela **não** cobre: `env(safe-area-inset-*)`
    é 0 no Chromium de mesa, a barra de endereço dinâmica não é emulada (390×640 é a aproximação
    dela) e Chromium não é o WebKit do iPhone.

---

### 5.4 Padrões de tela que NÃO se reinventa

Quatro coisas apareceram diferentes em cada tela e foram para componente ou para o CSS. Quem fizer
tela nova usa o que está aqui; quem precisar de outra coisa, diz por quê no código.

**Linha de filtros — uma altura só.** A classe `linha-de-filtros` (globals.css) impõe 44 px a todo
controle direto da linha. Sem ela, `size="sm"` rende alturas diferentes em `Input` e em `Select`, e
cada tela compensava com `min-h-11` só onde alguém lembrou. Na lista de OS havia 40, 36, 36 e 44 px
lado a lado, com um botão pulando acima dos vizinhos. 44 px é também o alvo mínimo de toque.

**Contato — `ContactActions`** (`components/shared/contact-actions.tsx`). Ligar e WhatsApp têm o
MESMO peso: dois botões iguais, só de ícone no card e na linha de tabela, com rótulo no cabeçalho de
página (`variante="rotulo"`). No pátio o telefone era ícone e o WhatsApp era texto, lado a lado, e o
olho lia isso como "o WhatsApp é mais importante". O componente também monta `tel:` e `wa.me` em
E.164 — havia tela montando a URL com `replace(/\D/g, "")`, que erra número sem o país.

**Ações de linha — `RowActions`** (`components/shared/row-actions.tsx`). A regra:

1. no máximo DUAS ações ficam na linha, como botão secundário do mesmo tamanho;
2. o resto vai para o menu de três pontos;
3. ação DESTRUTIVA vai SEMPRE para o menu, e lá aparece em vermelho — a que apaga não pode estar a
   um toque errado de distância da que só abre;
4. navegação que já está em outra coluna (o número da OS, por exemplo) vai para o menu com
   `soNoMenu`, senão vira um botão repetido em toda linha competindo com a ação que importa;
5. o `menuLabel` diz de QUAL linha é o menu. Sem isso, um leitor de tela encontra vinte botões
   iguais numa tabela de vinte linhas.

Em Garantias a mesma linha tinha três estilos de botão ao mesmo tempo; em Lembretes eram quatro
botões de peso parecido, sendo que um cancelava.

**Card em grade — ação no rodapé.** Card que vive em grade leva `h-full` e o rodapé leva `mt-auto`.
Sem isso o conteúdo de altura variável empurra o botão para posições diferentes em cada card e a
grade vira uma escada, justamente no elemento que o usuário procura primeiro. Foi o caso do pátio.

## 6. Vocabulário (interface em pt-BR)

| Termo na interface | Entidade | Nunca usar |
|---|---|---|
| Cliente | `Customer` | Paciente, lead (na interface) |
| Veículo | `Vehicle` | Carro (em rótulo de campo) |
| Ordem de serviço / OS | `ServiceOrder` | Ticket, atendimento (só no Radar: "abrir atendimento" = criar OS em Contato) |
| Orçamento | `Quote` (dentro da OS: itens `QuoteItem`) | Proposta |
| Serviço (mão de obra) | `ServiceCatalogItem` | Procedimento |
| Peça | `Part` | Produto |
| Estoque | `StockMovement` / `Part.StockQuantity` | Inventário |
| Agenda | `Appointment` | Consulta |
| Equipe | `AppUser` | Funcionário (em menu) |
| Mecânico / Auxiliar / Recepção / Comercial / Gerente / Dono / Financeiro / Estoquista | `UserRole` | — |
| Radar | `RadarSuggestion` | Reels/Shorts (só em comentário) |
| Mensagens | `MessageTemplate` / `OutboxMessage` | Notificações (reservado ao sino in-app) |
| Integrações | `IntegrationSetting` | Conectores |

Status da OS (`ServiceOrderStatus`, string): `Contact` (Contato — vindo do Radar), `Scheduled` (Agendado), `CheckedIn` (Recebido), `Diagnosing` (Em diagnóstico), `QuoteSent` (Orçamento enviado), `Approved` (Aprovado), `InProgress` (Em execução), `WaitingParts` (Aguardando peças), `Ready` (Pronto), `Delivered` (Entregue), `Cancelled` (Cancelado). Rótulo pt-BR único em `src/lib/labels.ts` (front) e `MareAuto.API.Common.Rotulos` (back).

---

## 7. O que é "pronto"

Um módulo só está pronto quando: compila (`dotnet build`), tipa (`tsc -b`), tem endpoint + tela + `lib/api` + rota + item de menu (quando couber), funciona em 390px e 1280px, grava ActivityLog em mutações, e dispara os eventos de notificação listados em `docs/REQUISITOS.md` para o módulo.
