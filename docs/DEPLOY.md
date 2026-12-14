# Subir o Maré Auto · `app.mareauto.site`

O Maré Auto vive na **EC2 compartilhada do neohub**, como mais uma stack ao lado de Koryum,
Assinko, Indiko e Ibramec. Não tem máquina, Postgres, nginx nem certificado próprios.

```
  você clica em "Run workflow"              GitHub Actions
          │                                 ├─ testes
          │                                 ├─ constrói a imagem → ECR (mareauto/app, mareauto/web)
          │                                 └─ manda o deploy ──┐
          │                                                     │ Systems Manager (sem SSH)
          ▼                                                     ▼
  https://app.mareauto.site ◄─ Cloudflare ◄─ edge (nginx) ◄─ EC2: ~/neohub/scripts/deploy-mareauto.sh
                                                              └─ pull do ECR + up -d
```

**O build não acontece no servidor.** A máquina é dividida por cinco produtos; compilar .NET +
Vite nela rouba CPU de todos por minutos, e o vizinho que fica lento não tem como saber por quê.
A EC2 só faz `pull` — segundos, sem CPU.

De quebra é o que dá um rollback decente: a imagem leva o SHA do commit como tag, então voltar é
trocar uma variável e subir. Não reconstrói e não depende do estado do git na máquina.

> **Antes do primeiro cliente real, leia §11.** É o único passo deste documento que, se pulado,
> causa dano fora do servidor: a uazapi manda mensagem de verdade.

---

## 1. Onde mora cada coisa

| | Onde | Observação |
|---|---|---|
| Código do backend | `github.com/SidneySM1/mareauto-app` | branch **`main`**, a única que sai da máquina |
| Código do front | `github.com/SidneySM1/mareauto-web` | idem |
| Código-fonte de trabalho | `C:\Users\Sidney\mare-auto` | é daqui que os dois repositórios acima são espelhados |
| Imagens | ECR `926634327746.dkr.ecr.sa-east-1.amazonaws.com/mareauto/{app,web}` | `sa-east-1` |
| Compose | `~/neohub/docker-compose.mareauto.prod.yml` | repositório `neohub`, branch `staging` |
| Script do deploy | `~/neohub/scripts/deploy-mareauto.sh` | versionado; roda à mão também |
| Segredos | `~/mareauto/.env` na EC2 | **não** o `.env.staging` do neohub (§9.1) |
| Arquivos (foto, vídeo, PDF, logo) | bucket S3 `amzn-ma-auto`, `sa-east-1` | **ligado**; sem credencial a API recusa subir fora de `Development` (§5.1) |
| E-mail (convite, recuperação) | SES em `sa-east-1` | **configurado**; o canal de fila `Email` ainda não é despachado pelo `OutboxWorker` (§12) |
| Roteamento | `MAREAUTO_HOSTS` no `~/neohub/.env.staging` | única variável do produto que mora lá: quem lê é o edge |
| Banco | Postgres `neohub-db-staging`, banco `mareauto`, usuário `mareauto_app` | instância compartilhada, dados não (§8.1) |
| TLS | Cloudflare | **não há certbot nesta máquina**; o edge fala HTTP na 80 dentro da rede |

`staging` só existe **no computador do Sidney** (`mareauto.localhost`). Não há ambiente de staging
na AWS para este produto: `app.mareauto.site` é o ambiente único.

## 2. Publicar uma versão (o dia a dia)

**Dois botões, nesta ordem — backend primeiro.**

1. `github.com/SidneySM1/mareauto-app` › **Actions** › **Testes e imagem** › *Run workflow* (branch `main`)
2. o mesmo em `mareauto-web`

Cada um faz, sozinho: testes → imagem no ECR → `ssm send-command` → a EC2 puxa e sobe → espera o
`/api/health` responder 200 (até 5 min). Falhou o health check, o job fica vermelho; a saída da
máquina vem no log do próprio job, não é preciso entrar nela.

**É manual de propósito** (decisão do Sidney, 12/12/2026): ninguém publica imagem sem querer, e o
registro não enche de versão nascida de commit de passagem. O que isso *custa*, e precisa ser
dito: commit empurrado não é mais testado sozinho — código quebrado na `main` fica quebrado em
silêncio até alguém clicar, e aí a falha aparece longe do commit que a causou. Com uma pessoa só
no projeto, que roda as suítes antes de empurrar, o risco é pequeno; com mais gente, vale um
gatilho só para os **testes**, deixando a imagem no manual.

**Por que backend primeiro:** as duas tags são independentes (repositórios separados), então a
ordem passa a importar. Front novo contra backend velho é o que quebra.

## 3. O que a máquina faz quando você clica

`~/neohub/scripts/deploy-mareauto.sh`, chamado pelo Systems Manager. Duas coisas nele não são
detalhe, e as duas já custaram um `denied` que não explica nada:

- **Roda como `ubuntu`, não root.** O SSM executa como root, mas `~/neohub` e `~/mareauto/.env`
  são do `ubuntu` e o `docker login` do ECR vale **por usuário**. Como root, o `pull` falha com
  `denied` — mensagem que não cita usuário nenhum. Daí o `runuser -l ubuntu -c` no workflow.
- **Refaz o login a cada deploy**, porque o token do ECR dura **12 horas**. Sem isso o deploy
  funciona hoje e falha amanhã, de novo com `denied`.

Quem autentica é a role da **própria instância** (`koryum-ec2-ssm`, com
`AmazonEC2ContainerRegistryReadOnly`): não há token guardado na máquina, nem para renovar. Foi por
isso que saímos do GHCR quando os repositórios foram fechar — lá a EC2 precisaria de um token que
um dia expira, e o `pull` falharia com `denied` sem dizer que o problema é autenticação.

O script também faz `git pull --ff-only` do `neohub` (o compose pode ter mudado junto com o
código) e apaga imagem com mais de 7 dias. `--ff-only` para o deploy nunca criar merge sozinho:
se a máquina divergiu, é melhor falhar ali e alguém olhar.

## 4. O que foi configurado uma vez na AWS

Nada disto precisa ser refeito. Está aqui para quando precisar entender ou recriar. É a AWS do
**deploy** — publicar imagem e mandar comando; a AWS do **produto** (bucket de arquivos e envio de
e-mail) é outra coisa, está em §5, e **essa já está ligada** (bucket `amzn-ma-auto`, SES em `sa-east-1`).

| Item | Valor |
|---|---|
| Provedor OIDC | `token.actions.githubusercontent.com`, audience `sts.amazonaws.com` |
| Role assumida pelo Actions | `mareauto-github-ecr` |
| Política da role | `mareauto-ecr-push` (push no ECR **+** `ssm:SendCommand`) |
| Variável nos dois repositórios | `AWS_ROLE_ARN` = ARN da role (*Settings › Variables*, **não** segredo) |
| Role da instância | `koryum-ec2-ssm` + `AmazonEC2ContainerRegistryReadOnly` |
| Instância | `i-0d83ba71c25657984` |

**`AWS_ROLE_ARN` é variável e não segredo** porque ARN de role não é segredo: aparece em qualquer
mensagem de erro do IAM. Quem protege é a política de confiança, que aceita apenas estes
repositórios. E **não há chave de acesso em lugar nenhum** — chave de usuário IAM não expira:
vaza uma vez e vale para sempre, sem ninguém descobrir que vazou.

A política de confiança usa **`StringLike`**, e isso foi medido, não deduzido: o `sub` que o
GitHub emite carrega os IDs numéricos, não só os nomes —

```
repo:SidneySM1@65373312/mareauto-app@1494040226:ref:refs/heads/main
```

Com `StringEquals` em `repo:SidneySM1/mareauto-app:ref:refs/heads/main`, o `AssumeRole` falha com
*"Not authorized to perform sts:AssumeRoleWithWebIdentity"* — mensagem que **não diz o que não
bateu**, com provedor, audience, ARN e política todos corretos no papel.

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Effect": "Allow",
      "Principal": { "Federated": "arn:aws:iam::926634327746:oidc-provider/token.actions.githubusercontent.com" },
      "Action": "sts:AssumeRoleWithWebIdentity",
      "Condition": {
        "StringEquals": { "token.actions.githubusercontent.com:aud": "sts.amazonaws.com" },
        "StringLike": { "token.actions.githubusercontent.com:sub": "repo:SidneySM1*/mareauto-*:*" }
      }
    }
  ]
}
```

A política `mareauto-ecr-push` — **uma só**, publicar e implantar juntos, porque é um movimento só
e quem o faz é o mesmo workflow na mesma execução:

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Sid": "TokenDeAutenticacao",
      "Effect": "Allow",
      "Action": "ecr:GetAuthorizationToken",
      "Resource": "*"
    },
    {
      "Sid": "PublicarSomenteMareAuto",
      "Effect": "Allow",
      "Action": [
        "ecr:BatchCheckLayerAvailability",
        "ecr:InitiateLayerUpload",
        "ecr:UploadLayerPart",
        "ecr:CompleteLayerUpload",
        "ecr:PutImage",
        "ecr:BatchGetImage",
        "ecr:GetDownloadUrlForLayer"
      ],
      "Resource": "arn:aws:ecr:sa-east-1:926634327746:repository/mareauto/*"
    },
    {
      "Sid": "MandarODeploy",
      "Effect": "Allow",
      "Action": "ssm:SendCommand",
      "Resource": [
        "arn:aws:ec2:sa-east-1:926634327746:instance/i-0d83ba71c25657984",
        "arn:aws:ssm:sa-east-1::document/AWS-RunShellScript"
      ]
    },
    {
      "Sid": "LerOResultado",
      "Effect": "Allow",
      "Action": ["ssm:GetCommandInvocation", "ssm:ListCommandInvocations"],
      "Resource": "*"
    }
  ]
}
```

Três coisas que a Amazon não avisa e geram erro de leitura difícil:

- `ecr:GetAuthorizationToken` **não aceita recurso**: ou é `"*"`, ou o `docker login` falha.
- `ssm:SendCommand` precisa das **duas** linhas de recurso — a instância *e* o documento
  `AWS-RunShellScript`. Só a instância devolve `AccessDeniedException` apontando o documento.
- `ssm:GetCommandInvocation` também não tem permissão por recurso. Sem ela o deploy roda e o job
  falha logo depois, na hora de ler o resultado — parecendo que o deploy falhou.

## 5. A AWS do produto: arquivos no S3, e-mail no SES

§4 é a AWS do **deploy** — publicar imagem e mandar comando. Esta é a AWS do **produto**: onde a
foto de check-in e o PDF do orçamento ficam guardados, e por onde sai o e-mail de recuperação de
senha e de convite de equipe.

As duas coisas são **da plataforma, não da oficina**, e saíram da tela de Integrações em
13/12/2026. O motivo é o mesmo da Meta (§11.2): o bucket é **um só** — o arquivo de cada oficina
vive nele separado por prefixo de tenant na chave (`tenants/{tenantId}/…`) — e o remetente é o
domínio de quem hospeda o sistema. Pedir isso numa tela significaria pedir a uma oficina mecânica
que criasse bucket, usuário IAM e registro DNS de verificação; enquanto não fizesse, perderia foto
e não mandaria convite.

| | Valor |
|---|---|
| Bucket | `amzn-ma-auto`, região `sa-east-1` |
| SES | mesma região, `sa-east-1` |
| Credenciais | `Aws__AccessKey`, `Aws__SecretKey`, `Aws__Region`, `Aws__S3Bucket`, `Aws__S3Endpoint`, `Aws__SesFrom` |
| Vêm de | `MAREAUTO_AWS_*` em **`~/mareauto/.env`** — **não** o `.env.staging` do neohub (§9.1) |

### 5.1. Está LIGADO — e sem S3 a API não sobe

**Estado em 13/12/2026:** o `~/mareauto/.env` da EC2 tem as credenciais, a região `sa-east-1`, o
bucket **`amzn-ma-auto`** e o remetente do SES preenchidos. `MAREAUTO_AWS_S3_ENDPOINT` fica vazio
de propósito: endpoint só se preenche para bucket compatível que não seja a AWS (MinIO).

> Este parágrafo já disse o contrário ("vazio é um estado válido — e é o de hoje") depois de a
> AWS ter sido ligada. Documento que descreve um estado passado como se fosse o atual é pior que
> documento ausente: ele é lido com confiança. Se mudar, mude aqui também.

**Não existe mais "modo sem S3"** (decisão do dono, 13/12/2026). Fora de `Development` a API
**recusa subir** sem credencial e bucket, com uma mensagem que diz qual chave falta e como
conferir. Antes ela caía no disco do container em silêncio, e o silêncio é o problema:

- o volume `mareauto-api-storage` é de **uma máquina só**, sem backup automático (§10) — foto e
  vídeo novos iriam para lá sem ninguém notar;
- **as fotos que já estão no bucket somem da tela no mesmo instante**, porque a chave passa a ser
  procurada no disco. O sintoma ("as fotos sumiram") aparece longe da causa, que é uma variável de
  ambiente.

Credencial preenchida **sem** bucket não conta como configurado — `S3Configurado` exige os dois —
e agora isso também recusa, em vez de enganar.

Disco local continua valendo em **`Development`**: é o que permite rodar a pilha local sem conta na
AWS. A EC2 sobe como `Staging`, então ela exige.

**Antes de publicar backend, confira o mapeamento** — o `~/mareauto/.env` usa `MAREAUTO_AWS_*` e o
container recebe `Aws__*`; quem traduz é o compose do neohub:

```bash
docker exec mareauto-api printenv | grep -i '^Aws__'   # tem de listar as seis
```

Se não listar, **conserte o compose antes de subir a imagem nova**: com a recusa em vigor, a API
não sobe.

### 5.2. O que o Sidney faz no console (uma vez)

**1. Usuário IAM próprio — não reaproveite a chave do Koryum.**

O Koryum usa `AWS_ACCESS_KEY`/`AWS_SECRET_KEY` (no env do neohub) com acesso ao bucket
`neohub-assets-prod`, que guarda **arquivo de paciente de clínica**. Usar a mesma credencial aqui
daria ao Maré Auto acesso de leitura e escrita a esses arquivos: um defeito no Maré Auto, ou o
`~/mareauto/.env` vazando, passaria a ser um incidente da clínica. E chave de usuário IAM **não
expira** — vaza uma vez e vale para sempre, sem ninguém descobrir que vazou.

*IAM › Users › Create user* (sem acesso ao console), nome `mareauto-app`, e depois
*Security credentials › Create access key › Application running outside AWS*. A secret aparece
**uma vez só**.

**2. Política mínima, anexada a esse usuário** (*Add permissions › Create inline policy › JSON*),
nome sugerido `mareauto-s3-ses`:

```json
{
  "Version": "2012-10-17",
  "Statement": [
    {
      "Sid": "ArquivosSomenteNesteBucket",
      "Effect": "Allow",
      "Action": [
        "s3:PutObject",
        "s3:GetObject",
        "s3:DeleteObject"
      ],
      "Resource": "arn:aws:s3:::amzn-ma-auto/*"
    },
    {
      "Sid": "SaberQueOObjetoNaoExiste",
      "Effect": "Allow",
      "Action": "s3:ListBucket",
      "Resource": "arn:aws:s3:::amzn-ma-auto"
    },
    {
      "Sid": "MandarEmailENadaMais",
      "Effect": "Allow",
      "Action": [
        "ses:SendEmail",
        "ses:SendRawEmail"
      ],
      "Resource": "arn:aws:ses:sa-east-1:926634327746:identity/*"
    }
  ]
}
```

**As três ações de objeto** cobrem tudo que o código faz: o `S3FileStorage` assina à mão `PUT`
(gravar), `GET` (ler e assinar a URL pré-assinada), `HEAD` (existe?) e `DELETE`. `HEAD` de objeto
é autorizado por `s3:GetObject` — daí não haver uma quarta.

### `s3:ListBucket` não é para listar — repare no `Resource`

Esta é a linha que mais engana nesta política, e **ficou de fora na primeira versão**. O sistema
realmente nunca lista o bucket: o índice dos arquivos é o banco. Mas o `s3:ListBucket` governa
outra coisa, que ninguém espera:

> Sem `s3:ListBucket`, o S3 responde **403 e não 404** para um objeto que NÃO EXISTE.

É deliberado — sem permissão de listar, você não pode nem descobrir se uma chave existe. O efeito
prático é que **todo "não tenho esse arquivo" vira erro**, e quem lê o log vai conferir a permissão
de leitura, que está lá e está certa.

Aconteceu em 13/12/2026, no dia em que o bucket foi ligado: as linhas de `vehicle_model_images`
apontavam para arquivos do volume antigo, o S3 respondia 403, e **todo carro que já tinha foto
ficou sem**, com 500 na rota da imagem. Custou meia hora para achar. O código agora degrada em vez
de estourar e a mensagem de erro cita esta permissão, mas a política correta evita o sintoma.

Repare que o `Resource` aqui é o **ARN DO BUCKET**, sem `/*`: é permissão sobre o bucket, não
sobre o objeto. É por isso que escapa de quem monta a política pensando só em ler e gravar arquivo.

Efeito colateral aceito: `aws s3 ls s3://amzn-ma-auto` passa a funcionar com essa chave. É
listagem de nomes de arquivo, no bucket do próprio sistema — e o preço de não a ter era o sistema
não conseguir distinguir "não existe" de "não pode".

O que deliberadamente **não** está na política, e o efeito de não estar:

- **`s3:PutObjectAcl`** — o upload manda só o `Content-Type`, nunca ACL. Bucket novo nasce com
  *Object Ownership: bucket owner enforced* (ACL desligada), e assim deve ficar.
- **Qualquer `ses:Verify*`, `ses:Delete*`, `ses:Get*`** — verificar identidade é trabalho de
  console, feito por você, não pelo sistema. Com `SendEmail`/`SendRawEmail` ele manda e-mail e
  **nada mais**.
- O `Resource` do SES pode ficar mais apertado: troque `identity/*` pelo ARN da identidade
  depois de verificá-la (`…:identity/mareauto.site`). Com `identity/*` o usuário só pode enviar
  por identidades **desta conta**, que são as suas.

> `ses:SendEmail` cobre a API v2 e a v1; `ses:SendRawEmail` é a v1, que é a que manda e-mail com
> `Nome <endereço>` e anexo. As duas juntas evitam um `AccessDenied` que depende de qual API o
> cliente .NET usou — custam nada, porque o recurso já está restrito.

**3. SES — verificar a identidade, e o detalhe que pega todo mundo.**

*Amazon SES › Configuration › Identities › Create identity*, **na região `sa-east-1`** (identidade
verificada em outra região não vale aqui; é a conta mais comum de "está tudo certo e não envia").
Duas opções:

- **domínio** (`mareauto.site`): a AWS dá registros CNAME de DKIM para publicar no DNS — na
  Cloudflare, que é quem hospeda a zona. Sai **qualquer** `@mareauto.site` como remetente, e é o
  que você quer no fim;
- **endereço só** (`nao-responda@mareauto.site`): chega um e-mail de confirmação, você clica e
  pronto. Serve para começar, e não depende de DNS.

**A conta nova de SES nasce em SANDBOX, e isto precisa estar claro antes de você achar que o
sistema está com defeito:** em sandbox o SES só entrega para endereço **também verificado**, com
limite de 200 mensagens por dia. Ou seja: você verifica o remetente, configura tudo certo, manda
um convite para o e-mail do dono da oficina — e o SES **recusa**, porque o destinatário não é
verificado. Não é bug do Maré Auto.

Sair do sandbox é um pedido: *SES › Account dashboard › Request production access*, descrevendo o
uso (e-mail transacional: convite de equipe e recuperação de senha, só para quem se cadastrou) e
como você trata bounce e reclamação. A AWS responde em até 24 h, e pode pedir mais detalhe —
conte com **dias**, não minutos. Enquanto não sair:

- verifique também o seu próprio endereço e o do dono da oficina, para testar de verdade;
- ou deixe `MAREAUTO_AWS_SES_FROM` **vazio**: "e-mail não sai" é melhor que "e-mail falha sempre",
  e o convite continua indo por WhatsApp.

**4. Conferir o bucket — ele deve continuar FECHADO.**

*S3 › amzn-ma-auto › Permissions*:

| Item | Como deve ficar | Por quê |
|---|---|---|
| **Block all public access** | **ON**, as quatro opções | Todo link que sai do sistema é **URL pré-assinada** SigV4 gerada pelo backend (`S3FileStorage.GetUrl`: 1 h; 7 dias quando a mídia vai para a uazapi buscar, que é o máximo do SigV4). Nada, em lugar nenhum, depende de leitura anônima — nem os caches globais `vehicle-images/` e `brand-logos/`, nem o logo da oficina: todos saem assinados do mesmo jeito. |
| **Bucket policy** | **nenhuma** | A permissão está do lado do usuário IAM (§5.2, passo 2). Uma bucket policy aqui só acrescentaria uma segunda fonte da verdade. |
| **Object Ownership** | *bucket owner enforced* (padrão) | O código nunca manda ACL. |
| **CORS** | **não precisa** | Ver abaixo. |
| Região | `sa-east-1` | Tem de ser a mesma de `MAREAUTO_AWS_REGION`: a assinatura SigV4 inclui a região, e com a região errada o S3 responde `SignatureDoesNotMatch`. |

**CORS não é necessário, e isto foi conferido no código, não suposto.** A pergunta certa é se o
*navegador* lê a URL pré-assinada por `fetch`/`XHR` ou se ela só vai em atributo de tag. No Maré
Auto:

- as URLs de arquivo entram em `<img src>`, link de download e `<video>` — e **nenhum** desses é
  sujeito a CORS;
- **o upload não vai do navegador para o S3**: ele vai para `POST /api/arquivos` (multipart) e é o
  backend que grava. Não existe URL pré-assinada de `PUT` no código — `GetUrl` assina só `GET`;
- nada lê imagem de arquivo para dentro de um `canvas` (os dois usos de canvas no front são a
  câmera e o campo de assinatura, ambos com dado local), que é o caso em que `<img>` passaria a
  precisar de CORS.

Se um dia o upload direto do navegador para o S3 for implementado, **aí** o CORS passa a ser
obrigatório — e o sintoma será um erro só no console do navegador, sem nada no log do servidor.

**5. Pôr os valores no `~/mareauto/.env` — na EC2, e só nele.**

```bash
nano ~/mareauto/.env
```

```
MAREAUTO_AWS_ACCESS_KEY=AKIA…
MAREAUTO_AWS_SECRET_KEY=…
MAREAUTO_AWS_REGION=sa-east-1
MAREAUTO_AWS_S3_BUCKET=amzn-ma-auto
MAREAUTO_AWS_S3_ENDPOINT=
MAREAUTO_AWS_SES_FROM=Maré Auto <nao-responda@mareauto.site>
```

**Não** no `~/neohub/.env.staging`: nenhum segredo do Maré Auto entra no env da infra (§9.1), e a
chave do Koryum que vive lá é justamente a que não deve ser usada aqui. `MAREAUTO_AWS_S3_ENDPOINT`
fica **vazio** para a AWS — o endpoint é derivado da região (`https://s3.sa-east-1.amazonaws.com`);
ele existe para bucket que não é da AWS (MinIO, R2, B2).

**6. Valer, e conferir que valeu.** Variável no arquivo não é variável no processo:

```bash
~/neohub/scripts/deploy-mareauto.sh
docker exec mareauto-api printenv | grep -i '^Aws__'      # tem de listar as seis
```

Depois, os dois testes que provam de ponta a ponta:

- **S3**: suba o logo da oficina em *Configurações* e procure o objeto no console
  (*S3 › amzn-ma-auto › Objects › `tenants/…/logo/…`*). Se a imagem aparecer quebrada na tela e
  o objeto existir no bucket, o que falta é `s3:GetObject` — a URL pré-assinada vale o que a
  **chave que a assinou** pode fazer, e sem leitura o navegador recebe um `AccessDenied` em XML
  dentro da tag `<img>`. Não há erro no log do servidor.
- **SES**: peça recuperação de senha para um endereço **verificado** (seu) e veja chegar. Com um
  endereço não verificado em sandbox, o certo é falhar (§5.2, passo 3).

> **Não teste com o `aws` CLI na EC2 esperando que use esta chave.** O CLI na máquina usa a role da
> instância (`koryum-ec2-ssm`, só ECR), não o `.env` do Maré Auto. Um `AccessDenied` ali não diz
> nada sobre a credencial do produto.

### 5.3. O que é obrigatório e o que pode esperar

**Obrigatório antes do primeiro cliente real — tudo FEITO em 13/12/2026:**

1. ✅ usuário IAM próprio + política de §5.2 (passo 2);
2. ✅ identidade verificada no SES e `MAREAUTO_AWS_SES_FROM` preenchido;
3. ✅ `Block all public access` em ON (reconfira se o bucket for recriado);
4. ✅ os valores em `~/mareauto/.env`, com `chmod 600`.

Falta uma coisa para o e-mail chegar de fato: o `OutboxWorker` **exclui** `OutboxChannel.Email` nas
duas consultas, enquanto o despachante cria as linhas — elas ficam `Pending` para sempre. O SES
está pronto; o caminho até ele, não (§12).

**Pode esperar:**

- **sair do sandbox do SES** — enquanto a equipe for pequena e os endereços estiverem verificados,
  o sandbox atende. Mas peça **antes** de depender disso, porque leva dias;
- **apertar o `Resource` do SES** para o ARN da identidade (§5.2, passo 2);
- **versionamento e regra de ciclo de vida** no bucket (`Lifecycle` para mandar o que tem mais de
  24 meses para uma classe barata) — é economia e proteção contra exclusão acidental, não
  requisito de funcionamento;
- **migrar o que já está no volume `mareauto-api-storage`** para o bucket. Não há rotina para
  isso: ligar o S3 faz os arquivos **novos** irem para lá, e os antigos continuam no volume, onde
  o sistema não os acha mais pelo S3. Se já houver foto que importe, copie o conteúdo do volume
  para o bucket mantendo as chaves, antes de ligar.

## 6. Voltar atrás

**Código — segundos, sem reconstruir.** A tag é o SHA do commit, então funciona mesmo que o
commit ruim já tenha sido apagado do git:

```bash
# na EC2
nano ~/mareauto/.env          # MAREAUTO_APP_TAG=<sha-anterior>  (e/ou MAREAUTO_WEB_TAG)
~/neohub/scripts/deploy-mareauto.sh
```

Para saber o que está no ar: `docker inspect mareauto-api --format '{{.Config.Image}}'`.

**Banco: migration não volta sozinha.** Se o commit ruim criou coluna ou tabela, voltar a imagem
não desfaz o esquema. Com dados de teste raramente importa; no dia em que importar, o caminho é
restaurar o backup (§10) — por isso ele existe antes de precisar.

**Configuração** (compose, edge): mora no git do `neohub` na máquina.

## 7. Subir à mão

Quando o Actions estiver fora, ou para conferir:

```bash
# na EC2 — exatamente o que o deploy automático faz
~/neohub/scripts/deploy-mareauto.sh
```

**Sem `--build`.** O `pull` traz a imagem pronta; construir ali gasta CPU da máquina compartilhada
à toa. A primeira subida roda as migrations antes de atender — até uns dois minutos.

```bash
docker compose -f ~/neohub/docker-compose.mareauto.prod.yml --env-file ~/mareauto/.env logs -f mareauto-api
curl -s -o /dev/null -w '%{http_code}\n' https://app.mareauto.site/api/health   # 200
```

## 8. Primeira subida, se um dia for do zero

### 8.1. O banco vive no Postgres do neohub

Decisão do dono em 12/12/2026: **um Postgres só na EC2**. O Maré Auto usa um banco `mareauto` na
instância que já existe, com usuário próprio — não sobe Postgres dele.

```bash
docker exec -i neohub-db-staging sh -c 'psql -U "$POSTGRES_USER" -d postgres' <<SQL
CREATE USER mareauto_app WITH PASSWORD 'a-senha-que-voce-gerou';
CREATE DATABASE mareauto OWNER mareauto_app;
SQL
```

O `OWNER` não é detalhe: as migrations criam `pg_trgm` e `unaccent` (a busca por semelhança
depende delas) e, no PostgreSQL 13+, as duas são *trusted* — o dono do banco cria sozinho, sem
superusuário. Sem `OWNER`, a primeira subida falha ali.

**O isolamento foi medido, não suposto** (12/12/2026, PostgreSQL 16.15):

| Pergunta | Resposta medida |
|---|---|
| `mareauto_app` lê tabela do banco do neohub? | **Não** — `ERROR: permission denied for table` |
| Enxerga a lista de tabelas de lá? | **Não** — `information_schema` devolve 0 |
| Consegue *conectar* no banco do neohub? | **Sim** — o Postgres concede `CONNECT` ao `PUBLIC` por padrão |

Conectar sem poder ler é inofensivo. Para fechar também a conexão:

```sql
REVOKE CONNECT ON DATABASE <banco_do_neohub> FROM PUBLIC;
GRANT  CONNECT ON DATABASE <banco_do_neohub> TO <usuario_do_neohub>;
```

> A segunda linha **não é opcional**: `REVOKE … FROM PUBLIC` tira o acesso de todo mundo,
> inclusive do próprio neohub, se ele depender do `PUBLIC`. Rodar só a primeira o derruba.

### 8.2. O env

```bash
mkdir -p ~/mareauto
cp ~/neohub/mareauto.env.prod.example ~/mareauto/.env
chmod 600 ~/mareauto/.env
nano ~/mareauto/.env          # o arquivo explica cada variável
```

Gere segredos **novos** — não reaproveite os de outro produto, senão vazar um entrega o outro:

```bash
openssl rand -base64 48   # MAREAUTO_JWT_SECRET
openssl rand -base64 32   # MAREAUTO_ENCRYPTION_KEY
```

A stack **recusa subir** com qualquer um dos dois vazio. Subir com segredo conhecido é pior que
não subir: o JWT viraria forjável por quem leu o repositório.

### 8.3. Roteamento (edge) e TLS

Não há nginx de host nem certbot. O **edge** é o único container que publica a porta 80, e o TLS é
da Cloudflare.

```bash
nano ~/neohub/.env.staging    # MAREAUTO_HOSTS="app.mareauto.site"
docker compose -f ~/neohub/docker-compose.infra.yml --env-file ~/neohub/.env.staging up -d edge
```

O prefixo `MAREAUTO_` já está no `NGINX_ENVSUBST_FILTER` do `docker-compose.infra.yml`. **Prefixo
novo que não esteja nesse filtro vira variável vazia** no template, e o edge sobe com `server_name`
em branco — sem erro.

> Uma porta publicada a mais na stack do produto e o **edge não sobe** — e some com os cinco
> produtos de uma vez. Nenhum serviço do Maré Auto tem `ports:`, de propósito.

## 9. Convivendo na mesma EC2

A instância é **t3.large (8 GB)** e divide a casa com cinco sistemas. O Maré Auto acrescenta uma
API .NET e um nginx de arquivos estáticos (o Postgres é compartilhado, §8.1).

**Meça antes de confiar**, depois de subir e de novo com o sistema em uso:

```bash
free -m
docker stats --no-stream
```

O que a compartilhação do Postgres significa na prática, para saber antes de doer:

- manutenção no Postgres do neohub (reinício, upgrade, `VACUUM FULL`) **para a oficina junto**;
- um `DROP DATABASE` ou restore errado ali alcança os dois;
- o backup do Maré Auto sai do container do neohub (§10).

Se faltar memória, em ordem: subir a instância; mover o Maré Auto para uma EC2 própria (isolamento
total, mais caro); ou voltar a um Postgres próprio na mesma máquina, se o que faltar for
isolamento e não RAM.

### 9.1. O que é do Maré Auto NÃO entra no neohub

Decisão do dono, e o desenho já a respeita:

| | Onde fica | Confirmado por |
|---|---|---|
| Variáveis de ambiente | `~/mareauto/.env` | o Compose só lê o que vem no `--env-file` |
| Projeto Compose | `mareauto` | `name:` no topo do compose |
| Volumes | `mareauto-api-{logs,storage,dpkeys}` | prefixados pelo projeto |
| Containers | `mareauto-api`, `mareauto-web` | sem colisão de nome |
| Segredos | gerados só para este sistema | §8.2 |
| Banco e usuário | `mareauto` / `mareauto_app` | instância compartilhada, **dados não** (§8.1) |

Compartilhados mesmo: a **rede** `neohub_default` (é como o edge alcança os containers) e o
**edge**. Ainda assim o Maré Auto ocupa um `server` próprio no template — mexer nele não toca o
resto.

## 10. Backup

Nada aqui faz backup sozinho. Com dados de teste é aceitável; **antes de cliente real, não é.**

```bash
# banco — roda no container do Postgres do NEOHUB, que é onde o `mareauto` vive
docker exec neohub-db-staging pg_dump -U mareauto_app -d mareauto | gzip > ~/mareauto-$(date +%F).sql.gz

# fotos e PDFs
docker run --rm -v mareauto_mareauto-api-storage:/dados -v ~:/saida alpine \
  tar czf /saida/mareauto-storage-$(date +%F).tar.gz -C /dados .
```

Restaurar o banco:

```bash
gunzip -c ~/mareauto-2026-12-12.sql.gz | docker exec -i neohub-db-staging psql -U mareauto_app -d mareauto
```

> Dump restaurado traz as integrações **criptografadas com a `ENCRYPTION_KEY` do ambiente de
> origem**. Restaurar sem levar a chave junto deixa os segredos ilegíveis — nada quebra, mas cada
> integração precisa ser configurada de novo pela tela. **E a mesma chave assina as URLs de webhook
> e os links públicos**: trocá-la invalida os links que já foram para clientes.

## 11. WhatsApp — o passo que causa dano fora do servidor

### 11.1. A uazapi manda mensagem de verdade

O token da uazapi **não é variável de ambiente**: fica criptografado no banco, configurado pela
tela de Integrações. A semente de demonstração nasce com ele vazio, de propósito (medido:
`uazapi enabled=false` num banco semeado do zero), então uma subida limpa não envia nada.

Mas **se você restaurar um dump que já tem a uazapi configurada**, o sistema sobe pronto para
enviar — e os dados semeados têm números de exemplo (`5585999990002` e companhia) que pertencem a
alguém. O `OutboxWorker` roda sozinho.

```sql
UPDATE auto.integration_settings SET enabled = false WHERE provider = 'uazapi';
```

E ligue de volta **pela tela, você mesmo**, depois de conferir os números.

O mesmo cuidado com o KyLLM: chave `kyllm_live_` gasta crédito a cada geração do Radar, e o worker
roda sozinho às 05h. `kyllm_test_` dá resposta fixa sem custo; vazia, o Radar cai no texto por
regras e nada quebra.

### 11.2. A Meta é da plataforma, não da oficina

As credenciais da Cloud API ficam em `~/mareauto/.env` (`MAREAUTO_META_*`) e **saíram da tela de
Integrações em 13/12/2026**: o número é **um só** para todas as oficinas, com os 28 templates
`koryumm_*` aprovados uma vez na conta da Meta. Configurar aquilo pede id de número, token de
usuário de sistema, app secret e verify token — ninguém numa oficina mecânica vai fazer isso.

**Vazio = Meta desligada e tudo continua saindo pela uazapi.** É o padrão seguro, e serve de
interruptor de emergência.

O número é o do **Koryum**, não o do Assinko: os templates foram aprovados na conta do Koryum e na
do Assinko não existem — todo envio seria recusado.

O grupo da oficina segue na uazapi em qualquer cenário: **a Cloud API não envia para grupo.**

### 11.3. O Koryum repassa o webhook — e é o Koryum de PRODUÇÃO

Um número da Cloud API entrega as mensagens recebidas para **uma** URL de callback. Conferido no
painel da Meta em 13/12/2026, essa URL é:

```
https://sistema.neohub.app.br/api/webhooks/whatsapp
```

**Produção, não a staging.** Importa porque o Maré Auto mora na EC2 que o neohub chama de staging
(`ip-172-31-30-170`), e o Koryum de produção é outra máquina (`ip-172-31-12-72`), em outra branch
(`main`) e com outro env (`.env.prod`). Fazer o repasse na staging não entrega nada: as respostas
dos clientes nunca passam por lá.

Sem repasse, o cliente toca em "Aprovar tudo", a Meta entrega no Koryum, e o Maré Auto não fica
sabendo: o orçamento não aprova e o cliente acha que aprovou. É pior do que não ter o botão.

O repasse manda os **bytes crus** e o `X-Hub-Signature-256` original. Os dois produtos usam o
mesmo app da Meta, logo o mesmo app secret: o Maré Auto confere o HMAC por conta própria, a
autenticação continua sendo a da Meta de ponta a ponta, e não existe um segundo mecanismo de
confiança para manter em dia.

É **aguardado**, não dispara-e-esquece: sem `await` a chamada seguiria depois de o ASP.NET
descartar o escopo da requisição, levando o `HttpClient` injetado junto — falharia no ar e em
silêncio. O custo está limitado a **5 s** pelo `Timeout` do `AddHttpClient`, e toda falha vira
log: o Maré Auto fora do ar **atrasa** a resposta à Meta, nunca a impede.

E vai pelo **domínio público**: as duas máquinas são diferentes, não há container ao lado para
chamar por dentro da rede como é com o Assinko.

**1. Descobrir a URL** — na máquina DO MARÉ AUTO, porque a `tenantKey` é assinada com a chave de
criptografia de lá:

```bash
cd ~/neohub && ./scripts/url-webhook-mareauto.sh
```

**2. Ligar — na máquina de PRODUÇÃO do Koryum:**

```bash
cd ~/neohub && git pull --ff-only
nano .env.prod                # MAREAUTO_WEBHOOK_URL=https://app.mareauto.site/api/webhooks/meta/<tenantKey>
cd ~/koryum-app && git pull --ff-only
cd ~/neohub && bash scripts/subir-producao.sh koryum-api
```

Pelo `subir-producao.sh`, **nunca** por um `docker compose` à mão: ele lê a configuração
resolvida e recusa se não for a de produção, antes de recriar. Existe porque esquecer o overlay
`.prod.yml` subiu o Koryum com a configuração de staging sobre o banco de produção em 28/10/2026
— e nada deu erro por 50 minutos. Ele já faz `build` + `up -d --force-recreate`.

**3. Conferir que chegou ao processo** (é o passo que falha calado):

```bash
docker exec koryum-api printenv | grep -i mareauto
```

#### Testar a chave sem depender da Meta

O endpoint resolve a oficina **antes** de conferir a assinatura, e isso dá um teste de fora:

```bash
curl -s -o /dev/null -w '%{http_code}\n' -X POST "https://app.mareauto.site/api/webhooks/meta/<tenantKey>" \
  -H 'Content-Type: application/json' -H 'X-Hub-Signature-256: sha256=naoeassinatura' -d '{}'
```

- **401** = a chave é válida; parou na assinatura, que só a Meta cumpre. É o que se quer ver.
- **200** = a chave **não** resolveu oficina nenhuma e o evento seria descartado em silêncio.

> **Rode o script de novo depois de rotacionar o webhook** (`POST
> /api/integracoes/uazapi/webhook/rotacionar` incrementa `public_token_version`), e também quando
> a oficina real deixar de ser a `demo` semeada: a URL muda e o repasse passa a bater numa chave
> velha. O 200 para chave inválida é de propósito — para a Meta não repetir por horas —, então a
> falha é **silenciosa**: o cliente toca em "Aprovar tudo" e nada acontece.

**Limite conhecido:** `/api/webhooks/meta/{tenantKey}` é uma URL por oficina, mas o Koryum repassa
para **uma** só. Com mais de uma oficina usando a Meta, as respostas de todas cairiam no tenant
configurado. Resolver é escolher o destino pelo número que recebeu — e hoje há uma oficina.

## 12. O que ainda não foi feito e você deve saber

| Pendência | Risco |
|---|---|
| Fase 5 (smoke test de 14 passos) nunca rodou de ponta a ponta no ar | O fluxo inteiro nunca foi percorrido em produção |
| 390 px nunca conferido em aparelho de verdade | A tela do mecânico no pátio é celular |
| Pacote do front num arquivo só | Primeira abertura no 4G paga tudo de uma vez |
| `Microsoft.Bcl.Cryptography` com CVE de severidade alta | Dependência transitiva; conferir se há versão corrigida |
| Sem backup automático | §10 é manual |
| O canal de e-mail da fila nunca é enviado | O SES está configurado, mas o `OutboxWorker` exclui `OutboxChannel.Email` nas duas consultas: o despachante CRIA as linhas e elas ficam `Pending` para sempre |
| SES provavelmente em sandbox | Mesmo com a chave configurada, só entrega para endereço verificado — sair leva dias, então peça antes de precisar (§5.2) |
| `MAREAUTO_SEED_DEMO=true` no ar | `app.mareauto.site` ainda é demonstração; antes do cliente real, `false` e limpar os fictícios |
| Par VAPID do push não existe (§12.1) | O aviso no celular da equipe está no ar e **não apita**: a tela diz que o administrador não ligou |
| Vídeo na OS consome bucket (§12.2) | A aba Mídia aceita vídeo desde 13/12/2026; o convertido fica em centenas de KB, mas o original de até 150 MB trafega pela máquina antes da troca |

### 12.2. Vídeo na OS: o que ligar e o que vigiar

A aba **Mídia** (antiga "Fotos") aceita vídeo. O arquivo sobe como o celular gravou — inclusive o
`.mov`/HEVC que o iPhone produz no ajuste "Alta Eficiência" — e o **`VideoWorker`** o converte
depois para **mp4 / H.264 / 720p**, sobrescrevendo a mesma chave no storage (nenhuma URL já enviada
por WhatsApp quebra).

Medido em 13/12/2026 com um `.mov` de 1080p: **1.391.448 → 132.685 bytes**, 91% menor, áudio
preservado e metadado do arquivo original removido (inclusive geolocalização, que o celular grava e
que iria junto para a página pública do cliente).

| Variável | Padrão | Para que serve |
|---|---|---|
| `Video__FfmpegPath` | `ffmpeg` | Caminho do binário. **Vazio desliga a conversão**: o worker dorme e o vídeo original continua servível |
| `Video__MaxHeight` | `720` | Altura máxima do convertido. A escala só REDUZ, nunca amplia |
| `Video__TimeoutSeconds` | `300` | Teto por conversão. A EC2 é compartilhada (§9); ffmpeg preso seguraria CPU |
| `Storage__MaxVideoUploadMb` | `150` | Teto de upload de vídeo, separado do de foto (`Storage__MaxUploadMb`, 10 MB) |

Nada disso precisa ser configurado para funcionar: o `ffmpeg` entra na imagem da API pelo
`docker/Dockerfile.api` e os padrões servem. As variáveis existem para **desligar ou afrouxar** se a
máquina apertar.

**O que vigiar:**

- **Disco e bucket.** O vídeo vai para o `amzn-ma-auto` como todo anexo (§5). O convertido fica na
  casa das centenas de KB a poucos MB, mas o original de até 150 MB **trafega pela máquina** antes
  de ser trocado: ele é baixado para `/tmp` para o ffmpeg ler. O temporário é apagado sempre, no
  `finally`.
- **CPU.** A conversão é **uma por vez**, de propósito. Se mesmo assim a API ficar lenta em horário
  de pico, `Video__FfmpegPath` vazio desliga tudo sem perder vídeo nenhum.
- **Falha não perde o vídeo.** Depois de três tentativas o anexo sai da fila e continua servível
  como veio. O motivo fica em `attachments.transcode_error`.

### 12.1. Ligar o aviso no celular da equipe (Web Push)

O código foi publicado em 13/12/2026 e **degrada de propósito**: sem o par de chaves o
`PushWorker` nem consulta o banco e o cartão em `/notificacoes` diz que não foi configurado. Nada
quebra, só não apita. É por isso que subiu antes da chave.

Gere o par **uma vez**, numa máquina qualquer com `openssl`:

```bash
openssl ecparam -genkey -name prime256v1 -noout -out vapid.pem
openssl ec -in vapid.pem -outform DER | tail -c +8 | head -c 32 | basenc --base64url | tr -d '='   # privada
openssl ec -in vapid.pem -pubout -outform DER | tail -c 65 | basenc --base64url | tr -d '='        # pública
```

E ponha em `~/mareauto/.env` na EC2 (o mesmo arquivo de §5, `chmod 600`):

| Variável | Valor |
|---|---|
| `WebPush__PublicKey` | a pública (65 bytes, base64url) |
| `WebPush__PrivateKey` | a privada (32 bytes, base64url) — **segredo**, nunca no git |
| `WebPush__Subject` | `mailto:` de contato, exigido pelo VAPID |

**Trocar o par depois invalida toda inscrição já feita** — cada aparelho precisa tocar o botão de
novo, e ninguém é avisado disso. Então gere antes de a equipe começar a usar, e guarde o
`vapid.pem` junto dos outros segredos.

Duas coisas que vão ser perguntadas:

- **iPhone só apita no modo instalado** (ícone na tela de início). Fora disso o iOS resolve o
  pedido de permissão com "negado" **sem mostrar diálogo** — a tela mostra o passo a passo em vez
  de um botão morto. Para demonstrar num iPhone, instale antes.
- **Só a equipe.** O cliente é avisado por WhatsApp, que chega sem ele instalar nem autorizar
  nada. Não há push para cliente, e é decisão, não falta.
