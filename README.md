# Maré Auto

Sistema de gestão para oficina mecânica / autocenter. Monorepo com backend em .NET 10 (`src/backend`) e frontend em React 19 + Vite + Tailwind v4 + Untitled UI (`src/frontend`).

Documentação do produto e do plano em [`docs/`](docs/):

| Arquivo | O que tem |
|---|---|
| `docs/BRIEF.md` | O pedido original do cliente |
| `docs/PLANO.md` | Plano de implementação e decisões de produto |
| `docs/REQUISITOS.md` | Requisitos por módulo com prioridade e matriz de permissões |
| `docs/DOMINIO.md` | Entidades, máquina de estados da OS, regras de negócio e do Radar |
| `docs/API.md` | Contrato REST |
| `docs/TELAS.md` | Telas, navegação e comportamento mobile/desktop |
| `docs/NOTIFICACOES.md` | Catálogo de eventos e mensagens (WhatsApp via uazapi + in-app) |
| `docs/IA.md` | Usos do KyLLM e pipeline do Radar |
| `docs/INTEGRACOES.md` | uazapi, KyLLM, FIPE, consulta de placa, imagens e logos |
| `docs/NIVEIS.md` | Níveis de cliente ("Cliente+") e da equipe — previsto para o fim |
| `docs/CONTEXTO.md` | Convenções técnicas obrigatórias para quem implementa |

## Rodar localmente

```bash
# 1. Banco
docker compose -f docker/docker-compose.local.yml up -d db

# 2. API (http://localhost:5135 pelo launchSettings; OpenAPI em /scalar em dev)
cd src/backend && dotnet run --project MareAuto.Host

# 3. Front (http://localhost:5173, proxy /api → 5135)
cd src/frontend && npm install && npm run dev
```

Login de demonstração (quando `Seed:Demo=true`): `demo@mareauto.local` / `Demo@123`.

## Tudo em Docker

```bash
docker compose -f docker/docker-compose.local.yml up -d --build
# Front em http://localhost:8087 · API em http://localhost:5187 (porta publicada pelo compose)
```

## Verificar

```bash
cd src/backend && dotnet build MareAuto.slnx && dotnet test MareAuto.slnx
cd src/frontend && npx tsc -b && npx vite build && npm test
```
