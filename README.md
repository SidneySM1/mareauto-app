# mareauto-app

O **backend** do Maré Auto (sistema de gestão para oficina mecânica / autocenter).
.NET 10, PostgreSQL, schema `auto`.

Saiu do monorepo `mare-auto` em **12/12/2026**.

## O histórico veio junto

São os 55 commits do projeto, com os caminhos preservados: `git log -- src/backend/...` responde
**aqui**. Não precisou de `filter-repo` — o backend já estava sob um prefixo só, então bastou
remover o front do clone. Os commits que tocaram apenas o front continuam no histórico porque
aconteceram de verdade: o projeto foi monorepo até esta data.

## Compilar e testar

```bash
cd src/backend
dotnet build MareAuto.slnx
dotnet test MareAuto.slnx
```

> **Nesta máquina os testes rodam em Docker.** O Controle Inteligente de Aplicativos do Windows
> recusa executar binários .NET recém-compilados:
> ```bash
> MSYS_NO_PATHCONV=1 docker run --rm -v "$PWD/src/backend:/src" -w /src \
>   mcr.microsoft.com/dotnet/sdk:10.0 dotnet test MareAuto.slnx --nologo
> ```

## Imagem

```bash
docker build -f docker/Dockerfile -t mareauto-app .
```

O contexto é a raiz deste repositório. O build de verdade acontece no GitHub Actions
(`.github/workflows/build.yml`), que publica em `ghcr.io/<owner>/mareauto-app` com duas tags: o SHA
do commit e `latest`.

**Por que não se constrói no servidor:** a EC2 de staging é compartilhada com vários sistemas, e
compilar .NET lá rouba CPU de todo mundo por minutos a cada deploy. É divergência consciente em
relação ao Assinko, que ainda constrói na máquina.

## Branches

| | |
|---|---|
| `staging` | homologação — é **esta** que o servidor de staging acompanha |
| `main` | produção |

As duas apontam para o mesmo commit: a produção ainda não existe. O trabalho é na `staging`.

## Onde fica o resto

| | repositório |
|---|---|
| front do Maré Auto | `mareauto-web` |
| infraestrutura (compose, nginx do edge, deploy) | `neohub`, branch `staging` |
| especificação do produto | **aqui**, em `docs/` |

A especificação ficou aqui, e não no `neohub`, porque descreve o domínio — e é o backend que o
implementa. `docs/API.md` é o contrato que o `mareauto-web` consome.

## Documentação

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
| `docs/NIVEIS.md` | Níveis de cliente ("Cliente+") e da equipe |
| `docs/CONTEXTO.md` | Convenções técnicas obrigatórias para quem implementa |
| `docs/orquestracao/NOTAS-INTEGRADOR.md` | **O conhecimento operacional** — leia antes de mexer em migration, nginx ou qualquer coisa que vire URL para o cliente |
| `docs/exemplos/` | Saída real do sistema: a mensagem do orçamento e o PDF |
