# Exemplos gerados

Saída REAL do sistema, não mock. Gerados em 12/12/2026 a partir do tenant de demonstração,
para o dono ver como o orçamento chega ao cliente (ORC-11, ORC-12 e ORC-13).

| Arquivo | O que é | Como foi gerado |
|---|---|---|
| `mensagem-exemplo.txt` | A mensagem de WhatsApp do envio do orçamento | `POST /api/mensagens/previa` com o modelo `quote.sent` gravado no tenant |
| `orcamento-exemplo.pdf` | O PDF anexado à mesma mensagem | `GET /api/os/{id}/orcamento/pdf` na OS #92 do demo |

Regerar depois de mexer no modelo ou no layout — exemplo velho engana mais do que ajuda.
