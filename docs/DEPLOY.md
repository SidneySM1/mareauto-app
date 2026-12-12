# Subir o Maré Auto · staging (`mareauto.site`)

Compose na EC2, nginx do host com certbot, Route 53 apontando para o EIP — como o neohub.

**O build NÃO acontece no servidor.** A EC2 (t3.large) é compartilhada com vários sistemas, e
compilar .NET + Vite nela rouba CPU de todo mundo por minutos a cada deploy. Quem constrói é o
GitHub Actions, que publica as imagens no GHCR; a EC2 só faz `pull` — segundos, sem CPU.

De quebra, é o que dá um rollback decente: a imagem leva o SHA do commit como tag, então voltar é
subir a tag anterior. Não reconstrói e não depende do estado do git na máquina.

> **Antes de tudo, leia a seção "A uazapi manda mensagem de verdade" no fim.** É o único passo
> deste documento que, se pulado, causa dano fora do servidor.

---

## 1. O que precisa existir antes

| Item | Onde | Quem faz |
|---|---|---|
| Registro A `mareauto.site` → EIP da EC2 | Route 53 | Sidney |
| Registro A `www.mareauto.site` → mesmo EIP | Route 53 | Sidney |
| Porta livre para o front (padrão 8090) | EC2 | conferir: `ss -ltnp \| grep 8090` |
| Chave SSH de deploy | GitHub Secrets | Sidney |

## 2. Primeira subida (uma vez)

### 2.1. O banco vive no Postgres do neohub

Decisão do dono em 12/12/2026: **um Postgres só na EC2**. O Maré Auto usa um banco `mare_auto`
na instância que já existe, com usuário próprio — não sobe Postgres dele.

```bash
# na EC2, como o superusuário do Postgres do neohub
docker exec -it neohub-db-staging psql -U "$RDS_USERNAME" -d postgres
```

```sql
CREATE USER mare_auto_app WITH PASSWORD 'a-senha-que-você-gerou';
CREATE DATABASE mare_auto OWNER mare_auto_app;
```

O `OWNER` não é detalhe: as migrations criam as extensões `pg_trgm` e `unaccent` (a busca por
semelhança depende delas), e no PostgreSQL 13+ as duas são *trusted* — o dono do banco cria
sozinho, sem superusuário. Sem `OWNER`, a primeira subida falha na criação da extensão.

**O isolamento foi medido, não suposto** (12/12/2026, PostgreSQL 16.15):

| Pergunta | Resposta medida |
|---|---|
| `mare_auto_app` lê tabela do banco do neohub? | **Não** — `ERROR: permission denied for table` |
| Enxerga a lista de tabelas de lá? | **Não** — `information_schema` devolve 0 |
| Consegue *conectar* no banco do neohub? | **Sim** — o Postgres concede `CONNECT` ao `PUBLIC` por padrão |

Conectar sem poder ler é inofensivo. Se quiser fechar também a conexão:

```sql
REVOKE CONNECT ON DATABASE <banco_do_neohub> FROM PUBLIC;
GRANT  CONNECT ON DATABASE <banco_do_neohub> TO <usuário_do_neohub>;
```

> A segunda linha **não é opcional**: `REVOKE … FROM PUBLIC` tira o acesso de todo mundo,
> inclusive do próprio neohub, se ele depender do `PUBLIC`. Rodar só a primeira derruba o neohub.

### 2.2. Subir o Maré Auto

**Na primeira vez, construindo na própria EC2** — é o jeito de ver rodando antes de existir
workflow, imagem publicada ou segredo de registro:

```bash
docker compose -f docker/docker-compose.staging.yml --env-file docker/.env.staging up -d --build
```

O `--build` constrói aqui e marca com a mesma tag que o compose espera, então o resultado é
idêntico ao que viria do GHCR. **Depois do primeiro deploy pelo Actions, não use mais `--build`**:
o `pull` traz a imagem pronta e o build local só gasta CPU da máquina compartilhada.

Daqui em diante:

```bash
# na EC2
sudo mkdir -p /opt/mare-auto && sudo chown "$USER" /opt/mare-auto
git clone https://github.com/SidneySM1/mare-auto.git /opt/mare-auto
cd /opt/mare-auto

cp docker/.env.staging.example docker/.env.staging
nano docker/.env.staging        # preencher TODOS os segredos (o arquivo explica cada um)
```

Gerar os segredos (não reaproveite os do neohub — ambiente comprometido não deve arrastar o outro):

```bash
openssl rand -base64 24   # DB_PASSWORD
openssl rand -base64 48   # JWT_SECRET
openssl rand -base64 32   # ENCRYPTION_KEY
```

Subir:

```bash
docker compose -f docker/docker-compose.staging.yml --env-file docker/.env.staging up -d --build
docker compose -f docker/docker-compose.staging.yml --env-file docker/.env.staging logs -f api
```

A primeira subida roda as migrations antes de responder — leva até uns dois minutos. Espere ver
`Banco migrado (N migrations)` no log.

Conferir por dentro:

```bash
curl -fsS http://127.0.0.1:8090/api/health && echo " ✓ API no ar"
```

## 3. nginx + HTTPS (uma vez)

```bash
sudo cp /opt/mare-auto/docker/nginx-mareauto.site.conf /etc/nginx/sites-available/mareauto.site
sudo ln -s /etc/nginx/sites-available/mareauto.site /etc/nginx/sites-enabled/
sudo nginx -t && sudo systemctl reload nginx

sudo certbot --nginx -d mareauto.site -d www.mareauto.site
```

O certbot reescreve o arquivo acrescentando o bloco 443 e o redirecionamento do 80 — é esperado.
Confirme a renovação automática: `sudo systemctl status certbot.timer`.

Conferir por fora:

```bash
curl -s -o /dev/null -w "%{http_code}\n" https://mareauto.site/api/health   # 200
```

## 4. Deploy automático (GitHub Actions)

`.github/workflows/deploy-staging.yml` roda a cada push na `main` que toque em `src/`, `docker/`
ou no próprio workflow. A sequência é: **testes → build → SSH → pull → up --build → health check**,
e **volta sozinho para a versão anterior** se o health check reprovar em 5 minutos.

Segredos a cadastrar em *Settings › Secrets and variables › Actions*:

| Segredo | Valor | Observação |
|---|---|---|
| `EC2_HOST` | IP ou DNS da EC2 | |
| `EC2_USER` | `ubuntu` | ou o usuário que você usa |
| `EC2_SSH_KEY` | chave PRIVADA de deploy | gere uma **só para isto**, não reaproveite a sua pessoal |
| `EC2_APP_DIR` | `/opt/mare-auto` | |
| `EC2_PORT` | `22` | opcional |
| `EC2_FRONT_PORT` | `8090` | opcional, precisa casar com o `.env.staging` |

As imagens vão para o **GHCR** (`ghcr.io/<owner>/mare-auto-api` e `-front`), autenticadas pelo
`GITHUB_TOKEN` que o próprio Actions fornece — não precisa criar segredo para publicar.

**Mas a EC2 precisa conseguir BAIXAR.** Pacote de repositório privado nasce privado, e `docker
pull` anônimo falha com `denied`. Duas saídas:

- **Token de leitura na EC2** (recomendado): crie um *classic PAT* só com `read:packages` e,
  uma vez, na máquina:
  ```bash
  echo "$TOKEN" | docker login ghcr.io -u SidneySM1 --password-stdin
  ```
  O Docker guarda em `~/.docker/config.json` e o deploy nem percebe.
- **Tornar os pacotes públicos** em *Packages › Package settings*. Mais simples, mas publica o
  código compilado e os assets do front para qualquer pessoa.

### 4.1. Voltar atrás, com imagem

```bash
cd /opt/mare-auto
cat .tag-no-ar                     # o que está no ar (o deploy grava aqui)
MARE_IMAGE_TAG=<sha-anterior> docker compose -f docker/docker-compose.staging.yml   --env-file docker/.env.staging up -d
```

Segundos, sem reconstruir, e funciona mesmo que o commit ruim já tenha sido apagado do git. O
workflow faz isso sozinho quando o health check reprova em 5 minutos.

Chave de deploy dedicada:

```bash
ssh-keygen -t ed25519 -C "deploy mare-auto" -f ~/.ssh/mare-auto-deploy -N ""
# a PÚBLICA vai para ~/.ssh/authorized_keys na EC2; a PRIVADA vai para o segredo EC2_SSH_KEY
```

## 5. Atualizar à mão (quando precisar)

Normalmente não precisa: o push na `main` já faz. Quando precisar, puxe a imagem — **sem
`--build`**, que gastaria CPU da máquina compartilhada à toa:

```bash
cd /opt/mare-auto && git pull           # por causa do compose, não do código
docker compose -f docker/docker-compose.staging.yml --env-file docker/.env.staging pull
docker compose -f docker/docker-compose.staging.yml --env-file docker/.env.staging up -d
```

Isso sobe a `latest`. Para uma versão específica, use `MARE_IMAGE_TAG=<sha>` na frente.

`--build` só em duas situações: a **primeira subida** (§2.2) e emergência com o Actions fora.

## 6. Voltar atrás

**Código:** §4.1 — troca a tag da imagem, em segundos.

**Banco: migration não volta sozinha.** Se o commit ruim criou coluna ou tabela, voltar a imagem
não desfaz o esquema. Em staging com dados de teste isso raramente importa; no dia em que
importar, o caminho é restaurar o backup (§7) — por isso ele existe antes de precisar.

**Configuração** (compose, nginx, `.env`): essa sim mora no git da EC2.

```bash
cd /opt/mare-auto
git log --oneline -5
git reset --hard <commit>
docker compose -f docker/docker-compose.staging.yml --env-file docker/.env.staging up -d
```

## 7. Backup

Nada aqui faz backup sozinho. Em staging com dados de teste é aceitável; **antes de entrar
cliente real, não é**.

```bash
# banco — roda no container do Postgres do NEOHUB, que é onde o `mare_auto` vive
docker exec neohub-db-staging pg_dump -U mare_auto_app -d mare_auto | gzip > ~/mare-auto-$(date +%F).sql.gz

# fotos e PDFs (volume do storage)
docker run --rm -v mare-auto-staging_mare-auto-api-storage-staging:/dados -v ~:/saida alpine \
  tar czf /saida/mare-auto-storage-$(date +%F).tar.gz -C /dados .
```

Restaurar o banco:

```bash
gunzip -c ~/mare-auto-2026-12-12.sql.gz | docker exec -i neohub-db-staging psql -U mare_auto_app -d mare_auto
```

> Dump restaurado traz as integrações **criptografadas com a `ENCRYPTION_KEY` do ambiente de
> origem**. Restaurar sem levar a chave junto deixa os segredos ilegíveis — nada quebra, mas cada
> integração precisa ser configurada de novo pela tela.

## 8. Convivendo com o neohub na mesma EC2

A instância é **t3.large (8 GB)** e divide a casa com vários sistemas — o neohub entre eles. O
Maré Auto acrescenta uma API .NET e um nginx (o Postgres é compartilhado, §2.1).

O compose põe **teto de memória** em cada serviço (API 1 GB, front 192 MB; ajustáveis por
`API_MEM_LIMIT`/`FRONT_MEM_LIMIT`). Teto não é reserva: não tira memória de ninguém, só impede
que um processo com vazamento leve a máquina junto — e quem o OOM killer mata não é
necessariamente quem cresceu, pode ser o vizinho.

E é por a máquina ser compartilhada que **o build saiu dela** (§4): compilar rouba CPU de todo
mundo, e o vizinho que fica lento não tem como saber por quê.

**Meça antes de confiar**, logo depois da primeira subida e de novo com o sistema em uso:

```bash
free -m
docker stats --no-stream
```

**O Postgres já é compartilhado** (§2.1) — foi a decisão de 12/12/2026, e economiza os ~300 MB
que um segundo banco custaria. O que isso significa na prática, para você saber antes de doer:

- manutenção no Postgres do neohub (reinício, upgrade, `VACUUM FULL`) **para a oficina junto**;
- um `DROP DATABASE` ou restore errado ali alcança os dois;
- o backup do Maré Auto passa a sair do container do neohub (§7).

O que continua separado: banco, usuário, senha, dados e o `.env` (§8.1). O usuário do Maré Auto
**não lê nada** do banco do neohub — medido, tabela em §2.1.

Se ainda assim faltar memória, em ordem:

1. **subir para t3.medium** (4 GB);
2. **mover o Maré Auto para uma EC2 própria** — isolamento total, mais caro;
3. voltar a um Postgres próprio *na mesma máquina*, se o que faltar for isolamento e não RAM:
   `DB_HOST=db` no `.env.staging` e `--profile banco-proprio` no comando.

## 8.1. O que é do Maré Auto NÃO entra no neohub

Decisão do dono, e o desenho já a respeita:

| | Onde fica | Confirmado por |
|---|---|---|
| Variáveis de ambiente | `/opt/mare-auto/docker/.env.staging` | o Compose só lê o que vem no `--env-file`; nada do `/opt/neohub` |
| Projeto Compose | `mare-auto-staging` | `name:` no topo do compose |
| Rede | `mare-auto-staging_default` | própria; nenhum `external:` no arquivo |
| Volumes | `mare-auto-staging_*` | prefixados pelo projeto |
| Containers | `mare-auto-*-staging` | sem colisão de nome |
| Segredos | gerados só para este sistema | `.env.staging.example` manda gerar novos |
| Banco e usuário | `mare_auto` / `mare_auto_app` | instância compartilhada, **dados não**: `permission denied` medido em §2.1 |

O único recurso REALMENTE compartilhado é o **nginx do host** (uma instância só pode escutar a
porta 443). Ainda assim, o Maré Auto vive num arquivo próprio em `sites-available/mareauto.site`
— mexer nele não toca a configuração do neohub, e vice-versa.

E segredo não se reaproveita entre os dois: `JWT_SECRET` e `ENCRYPTION_KEY` são gerados novos
aqui. Compartilhar significaria que vazar um sistema entrega o outro junto.

## 9. A uazapi manda mensagem de verdade

**Este é o passo que causa dano fora do servidor.**

O token da uazapi não é variável de ambiente: fica criptografado no banco, configurado pela tela
de Integrações. A semente de demonstração nasce com ele **vazio**, de propósito.

Mas o banco de desenvolvimento daqui está com a **uazapi ligada e com token real**. Se você
restaurar esse dump na EC2, o sistema sobe pronto para enviar — e os dados semeados têm números de
exemplo (`5585999990002` e companhia) que pertencem a alguém. O `OutboxWorker` roda sozinho.

Antes de subir um dump nessas condições:

```sql
UPDATE auto.integration_settings SET enabled = false WHERE provider = 'uazapi';
```

E ligue de volta **pela tela, você mesmo**, depois de conferir os números do tenant.

O mesmo cuidado vale para o KyLLM: chave `kyllm_live_` gasta crédito a cada geração do Radar. Em
staging, prefira `kyllm_test_` (resposta fixa, sem custo) ou deixe vazio — sem IA o Radar cai no
texto por regras e nada quebra.

## 10. O que AINDA NÃO foi feito e você deve saber

| Pendência | Risco de subir assim |
|---|---|
| Fase 4 (revisão adversarial) nunca rodou | Defeito de correção/segurança que ninguém procurou ainda |
| Fase 5 (smoke test de 14 passos) nunca rodou | O fluxo inteiro nunca foi percorrido de ponta a ponta no ar |
| 390 px nunca conferido em aparelho | A tela do mecânico no pátio é celular |
| Pacote do front: 1,8 MB num arquivo só | Primeira abertura no 4G paga tudo de uma vez |
| `Microsoft.Bcl.Cryptography` 10.0.2 com CVE de severidade alta | Dependência transitiva; conferir se há versão corrigida |
| Sem backup automático | Seção 7 é manual |

Para staging com dados de teste, nenhuma delas impede subir. **Antes de cliente real, todas
importam** — e as duas primeiras são portões que o próprio `PLANO.md` define.
