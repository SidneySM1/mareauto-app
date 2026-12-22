# Quem pode o quê no sistema

> Guia para escolher o papel de cada pessoa da equipe. Escrito em 21/12/2026 a partir da matriz
> de permissões do código (`Permissoes.cs`), que é a fonte da verdade — 84 permissões, 8 papéis.
> Atualizado em 22/12/2026 com contas a pagar (FIN-05a).

Cada pessoa tem **um papel só**. Ele decide o que ela vê e o que ela pode fazer, em toda a tela.

Quando a tabela diz:

| | Significa |
|---|---|
| **sim** | acesso completo |
| **só as próprias** | só as OS em que ela é a responsável |
| **só leitura** | vê, não altera |
| **depende** | a oficina liga ou desliga em Configurações |
| — | não tem acesso, e o item nem aparece na tela |

---

## Resumo: do mais amplo ao mais restrito

| Papel | Quanto do sistema | Para quem é |
|---|---|---|
| **Dono** | 84 de 84 | sócio |
| **Gerente** | 83 de 84 | quem toca a operação inteira no lugar do dono |
| **Recepção** | 48 de 84 | balcão: atende, abre OS, agenda, cobra na entrega |
| **Comercial** | 37 de 84 | vende e acompanha orçamento, não mexe no pátio |
| **Mecânico** | 35 de 84 | executa o serviço |
| **Auxiliar** | 21 de 84 | ajuda na execução |
| **Financeiro** | 21 de 84 | dinheiro, do recebimento à comissão |
| **Estoquista** | 16 de 84 | peças |

**Dono e Gerente são praticamente iguais.** A única diferença é ligar e desligar módulos do
sistema em Configurações. Todo o resto — financeiro, equipe, relatórios, auditoria — os dois têm.

---

## O que cada um faz

### Dono
Tudo. Inclui o que mais ninguém tem: **ligar e desligar módulos** (Financeiro, Estoque, Radar…).

### Gerente
Tudo, menos ligar e desligar módulos. Pode mexer em equipe, convidar gente, ver custo de peça,
reajustar preço, ver o relatório gerencial, acionar garantia, ver a auditoria.

### Recepção
O balcão inteiro:

- **clientes e veículos**: ver, cadastrar, editar, consultar placa, ver telefone completo
- **OS**: criar, fazer o check-in, atribuir a um mecânico, alterar prazo, cancelar, entregar
- **orçamento**: montar, enviar ao cliente, aprovar no balcão
- **agenda**: marcar e remarcar
- **pátio**: ver o pátio inteiro, checklist, pedir e separar peça
- **dinheiro**: receber o pagamento na entrega
- **mais**: lembretes, Radar (ver e dar Match), garantia (ver e acionar), modelos de mensagem,
  fila de mensagens, mensagem avulsa, relatório operacional, biblioteca técnica

**O que a Recepção NÃO tem:** ver o financeiro por inteiro (ela recebe, mas não vê o apanhado de
contas a receber, comissões e fechamento), relatório gerencial, custo da peça, reajuste de preço,
reabrir OS, mexer na equipe, auditoria e configurações.

### Comercial
Parecido com a Recepção, mas **fora do pátio**: não faz check-in, não mexe em checklist, não
pede nem separa peça, não entrega o carro. Em compensação vê o **relatório gerencial** e edita a
vitrine pública.

### Mecânico
Executa, e **vê apenas as OS em que ele é o responsável** (mais as que ainda não têm ninguém).

- apontar tempo, checklist, pedir peça, marcar pronto — **nas próprias**
- diagnosticar e escrever no orçamento — **nas próprias**
- criar OS e fazer check-in de carro que chegou
- ver as **próprias comissões**
- agenda: só a dele

**Depende de configuração:** ver o telefone completo do cliente, enviar o orçamento e entregar o
carro. São três chaves que a oficina liga em Configurações se quiser.

### Auxiliar
A metade do Mecânico: apontar, checklist e pedir peça **nas próprias OS**. Não monta orçamento,
não marca pronto, não entrega.

### Financeiro
Só dinheiro, e **vê as OS em modo leitura**: recebimento, "pagar depois", comissões, relatório
gerencial e operacional, custo da peça. Pode registrar a entrega (quando o pagamento fecha).

**Desde 22/12/2026 também as CONTAS A PAGAR**: lançar, editar, dar baixa, cancelar, estornar, e
criar as contas fixas (aluguel, contador, internet, salário). É a tela do administrativo da
oficina.

### Estoquista
Peças: ver e movimentar estoque, comprar, separar peça para a OS, editar o catálogo e ver o custo.
Vê clientes, veículos e OS **só em leitura**.

---

## Três coisas que confundem

**1. "Só as próprias OS" é de verdade.** Mecânico e Auxiliar não enxergam a OS de ninguém —
nem na busca, nem na lista, nem no pátio. É por isso que **atribuir a OS a um mecânico importa**:
sem responsável, ela aparece para todos eles; com responsável, só para ele.

**2. Quem pode ser escolhido como mecânico de uma OS.** Só quem tem papel **Mecânico** ou
**Auxiliar** aparece nessa lista. Dono, Gerente e Recepção podem fazer o serviço (apontar,
checklist, marcar pronto), mas **não aparecem como responsáveis** — e, por isso, não entram nas
métricas por mecânico nem na agenda por pessoa.

**3. "Depende" é uma chave da oficina, não da pessoa.** Quando a tabela diz que o Mecânico pode
entregar o carro "dependendo", é uma opção em Configurações que vale para todos os mecânicos de
uma vez.

---

**4. Quem vê o que a oficina PAGA.** Contas a pagar é **Dono, Gerente e Financeiro** — a Recepção
fica de fora, e isso é decisão, não esquecimento: ela recebe no balcão na entrega, mas a tela de
contas a pagar mostra aluguel, pró-labore e salário, que não é assunto do balcão. Salário é o dado
mais sensível do sistema: só aparece para esses três, e toda alteração fica registrada com nome e
hora.

## Oficina com sócios que também são mecânicos

É o caso mais comum, e o sistema ainda não o resolve bem: o papel diz **o quanto a pessoa pode**
e, ao mesmo tempo, **se ela faz o serviço**. Quem é sócio e põe a mão no carro cai entre os dois.

- como **Dono**, ela manda em tudo e faz o serviço — mas não pode ser registrada como a
  responsável pela OS, e some das métricas por mecânico;
- como **Mecânico**, ela aparece em tudo do pátio — mas passa a ver **só as próprias OS**, e
  perde cancelar, reabrir, relatório gerencial, equipe e configurações.

**A recomendação é Dono**, porque os sócios precisam do alcance — e desde 21/12/2026 **não há mais
perda**: o marcador "também mecânico", na tela de Equipe, põe o Dono ou o Gerente na lista de
responsável pela OS, na agenda por pessoa e nas métricas, sem tirar nada do que ele pode. Para a
equipe ele aparece como "Dono · Mecânico"; **para o cliente, nunca** — nenhuma tela pública ou
mensagem cita cargo de ninguém.
