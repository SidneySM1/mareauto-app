namespace MareAuto.Infrastructure.Services.Messaging;

/// <summary>
/// Catálogo de variáveis de template (NOTIFICACOES §2): o que a tela Modelos oferece como "variáveis
/// clicáveis", o que a validação do <c>PUT</c> considera conhecido e os dados FICTÍCIOS da prévia
/// (<c>POST /api/mensagens/previa</c>) — a prévia nunca toca em dado real de cliente.
/// </summary>
public static class MessagingVariables
{
    public sealed record Variavel(string Nome, string Grupo, string Descricao, object? Exemplo, bool SoEmBloco = false);

    /// <summary>Lista documentada, na ordem de NOTIFICACOES §2.</summary>
    public static readonly IReadOnlyList<Variavel> Todas =
    [
        new("cliente.nome", "Cliente", "Nome completo do cliente", "Sidney Mota"),
        new("cliente.primeiroNome", "Cliente", "Primeiro nome (use nas saudações)", "Sidney"),

        new("veiculo.modelo", "Veículo", "Família do modelo (nome curto)", "Civic"),
        new("veiculo.versao", "Veículo", "Versão completa", "Sed. LXL 1.8 Flex"),
        new("veiculo.marca", "Veículo", "Marca", "Honda"),
        new("veiculo.ano", "Veículo", "Ano do modelo", 2008),
        new("veiculo.placa", "Veículo", "Placa formatada", "ABC-1D23"),
        new("veiculo.placaParcial", "Veículo", "Placa parcial (grupo da oficina)", "ABC-1*23"),
        new("veiculo.km", "Veículo", "Quilometragem atual", 146900),

        new("os.numero", "OS", "Número da OS", 1234),
        new("os.link", "OS", "Link público de acompanhamento", "https://app.mareauto.local/p/os/exemplo"),
        new("os.status", "OS", "Status em pt-BR", "Em execução"),
        new("os.total", "OS", "Total da OS", 1289.90m),
        new("os.previsao", "OS", "Previsão de entrega", "amanhã às 18:00"),
        new("os.queixa", "OS", "Queixa nas palavras do cliente", "Barulho na roda dianteira"),
        new("os.motivo", "OS", "Motivo (cancelamento, reabertura, novo prazo)", "peça em falta no fornecedor"),
        new("os.prontoEm", "OS", "Quando ficou pronto", "02/12/2026"),
        new("os.prazo", "OS", "Prazo prometido", "05/12/2026 às 18:00"),
        new("os.saldo", "OS", "Saldo em aberto", 289.90m),
        new("os.origemRadar", "OS", "A OS nasceu de um match do Radar", true, SoEmBloco: true),

        new("orcamento.total", "Orçamento", "Total do orçamento", 1289.90m),
        new("orcamento.link", "Orçamento", "Link público de aprovação", "https://app.mareauto.local/p/os/exemplo/orcamento"),
        new("orcamento.validade", "Orçamento", "Válido até", "13/12/2026"),
        new("orcamento.itensAprovados", "Orçamento", "Itens aprovados", 2),
        new("orcamento.itensTotal", "Orçamento", "Itens do orçamento", 4),
        new("orcamento.itens", "Orçamento", "Lista dos itens a decidir, uma por linha",
            "1. Pastilhas de freio dianteiras — R$ 420,00\n2. Troca de óleo e filtro — R$ 310,00\n3. Alinhamento — R$ 120,00"),
        new("orcamento.itemExtra", "Orçamento", "Item adicional encontrado", "troca do rolamento dianteiro"),
        new("orcamento.itemExtraValor", "Orçamento", "Valor do item adicional", 420.00m),
        new("orcamento.motivoRecusa", "Orçamento", "Motivo da recusa em pt-BR", "Achou caro"),

        new("agendamento.data", "Agendamento", "Data", "09/12/2026"),
        new("agendamento.hora", "Agendamento", "Hora", "14:30"),
        new("agendamento.servico", "Agendamento", "Serviço marcado", "revisão de 10 mil"),
        new("agendamento.acao", "Agendamento", "\"remarcado\" ou \"cancelado\"", "remarcado"),
        // Link público de agendamento (AGE-06): quem pede pelo link quase nunca é cliente cadastrado,
        // então o nome e o telefone DIGITADOS são o que a recepção tem para ligar de volta.
        new("agendamento.contato", "Agendamento", "Nome de quem marcou (link público)", "Sidney Mota"),
        new("agendamento.telefone", "Agendamento", "WhatsApp de quem marcou (link público)", "(85) 99999-0000"),
        new("agendamento.confirmacao", "Agendamento", "\"confirmado automaticamente\" ou \"aguardando confirmação\"", "aguardando confirmação"),
        new("agendamento.pendente", "Agendamento", "O pedido do link espera a recepção confirmar", true, SoEmBloco: true),

        new("pagamento.valor", "Pagamento", "Valor pago", 600.00m),
        new("pagamento.forma", "Pagamento", "Forma de pagamento", "PIX"),
        new("pagamento.pix", "Pagamento", "Chave ou copia-e-cola do PIX", "oficina@mareauto.local"),
        new("parcela.valor", "Pagamento", "Valor da parcela", 289.90m),
        new("parcela.vencimento", "Pagamento", "Vencimento", "20/12/2026"),

        // ── Contas a pagar (FIN-05) ─────────────────────────────────────────────────────────
        new("conta.numero", "Contas a pagar", "Número da conta", 37),
        new("conta.favorecido", "Contas a pagar", "Para quem se paga", "Auto Peças Maré"),
        new("conta.valor", "Contas a pagar", "Valor em aberto", 2400.00m),
        new("conta.vencimento", "Contas a pagar", "Vencimento", "05/01/2027"),
        new("conta.categoria", "Contas a pagar", "Categoria da despesa", "Aluguel"),
        new("conta.origem", "Contas a pagar", "De onde a conta veio", "Pedido de compra #7"),
        new("contas.qtdHoje", "Contas a pagar", "Quantas vencem hoje", 3),
        new("contas.totalHoje", "Contas a pagar", "Soma do que vence hoje", 4120.00m),
        new("contas.qtdVencidas", "Contas a pagar", "Quantas estão em atraso", 1),
        new("contas.totalVencido", "Contas a pagar", "Soma do que está em atraso", 380.00m),

        new("oficina.nome", "Oficina", "Nome da oficina", "Maré Auto"),
        new("oficina.telefone", "Oficina", "Telefone da oficina", "(85) 99999-0000"),
        new("oficina.endereco", "Oficina", "Endereço", "Av. Beira Mar, 1200 — Fortaleza/CE"),
        new("oficina.horario", "Oficina", "Horário de funcionamento", "seg a sex, 8h às 18h"),

        new("mecanico.nome", "Equipe", "Mecânico responsável", "João"),
        new("usuario.nome", "Equipe", "Quem fez a ação", "Recepção Demo"),
        new("papel", "Equipe", "Papel do usuário em pt-BR", "Mecânico"),

        new("peca.nome", "Peças", "Peça", "pastilha de freio dianteira"),
        new("peca.qtd", "Peças", "Quantidade pedida", 2),
        new("peca.saldo", "Peças", "Saldo em estoque", 1),
        new("peca.minimo", "Peças", "Estoque mínimo", 4),
        new("peca.bloqueante", "Peças", "O serviço não continua sem a peça", true, SoEmBloco: true),

        new("manutencao.item", "Manutenção", "Item preventivo", "troca de óleo e filtro"),
        new("manutencao.previsao", "Manutenção", "Previsão do vencimento", "em 15 dias ou 800 km"),

        new("garantia.descricao", "Garantia", "O que está em garantia", "pastilhas de freio"),
        new("garantia.fim", "Garantia", "Fim da garantia", "20/12/2026"),

        new("radar.sugestao", "Radar", "Texto da sugestão (prévia aprovada por uma pessoa)", "Oi Sidney! O Civic está com a revisão de 40 mil vencida. Quer agendar?"),
        new("radar.sinal", "Radar", "Sinal que gerou a sugestão", "Correia dentada vencida"),

        new("pesquisa.link", "Pesquisa", "Link da pesquisa", "https://app.mareauto.local/p/pesquisa/exemplo"),
        new("pesquisa.nota", "Pesquisa", "Nota de 0 a 10", 9),
        new("pesquisa.comentario", "Pesquisa", "Comentário do cliente", "Atendimento rápido e honesto."),

        new("convite.link", "Acesso", "Link do convite de equipe", "https://app.mareauto.local/convite/exemplo"),
        new("senha.link", "Acesso", "Link de redefinição de senha", "https://app.mareauto.local/redefinir-senha/exemplo"),

        new("integracao.nome", "Integrações", "Integração afetada", "KyLLM"),
        new("integracao.erro", "Integrações", "Erro em pt-BR", "sem crédito"),
        new("fila.pendentes", "Integrações", "Mensagens aguardando na fila", 7),
        new("fila.falhas", "Integrações", "Mensagens que falharam", 2),

        new("link.optout", "Links", "Link para deixar de receber mensagens", "https://app.mareauto.local/p/optout/exemplo"),
        // Vazio quando a oficina não publicou o link público (AGE-06) — use dentro de
        // {{#link.agenda}}…{{/link.agenda}} para a frase sair inteira junto com ele.
        new("link.agenda", "Links", "Link público de agendamento (vazio se não publicado)", "https://app.mareauto.local/p/agendar/exemplo"),


        // Níveis (NIVEIS.md). `nivel.cor` e `vip.cor` são hexadecimais, para o selo da mensagem de
        // e-mail; em WhatsApp não servem de nada e ninguém deve pôr no template.
        new("nivel.de", "Níveis", "Degrau anterior", "Cliente"),
        new("nivel.para", "Níveis", "Degrau novo", "Cliente Ouro"),
        new("nivel.cor", "Níveis", "Cor do degrau (hexadecimal)", "#f59e0b"),
        new("nivel.motivo", "Níveis", "Por que mudou, em texto", "6 serviços em 12 meses e NPS ≥ 9"),
        new("vip.nome", "Níveis", "Nome da marca VIP como a oficina chamou", "Cliente+"),
        new("vip.cor", "Níveis", "Cor da marca (hexadecimal)", "#7c3aed"),
        new("vip.motivo", "Níveis", "Por que ganhou ou perdeu a marca", "marcado por Dona Maré"),
        new("resumo.data", "Resumos", "Data do resumo", "06/12/2026"),
        new("resumo.periodo", "Resumos", "Período do resumo semanal", "30/11 a 06/12"),
        new("resumo.recebido", "Resumos", "Recebido no dia", 4820.00m),
        new("resumo.aReceber", "Resumos", "A receber", 1290.00m),
        new("resumo.abertas", "Resumos", "OS abertas", 12),
        new("resumo.entregues", "Resumos", "OS entregues", 5),
        new("resumo.orcEnviados", "Resumos", "Orçamentos enviados", 7),
        new("resumo.orcAprovados", "Resumos", "Orçamentos aprovados", 4),
        new("resumo.taxa", "Resumos", "Taxa de aprovação", "57%"),
        new("resumo.patio", "Resumos", "Carros no pátio", 9),
        new("resumo.patioParado", "Resumos", "Carros parados há mais de 3 dias", 2),
        new("resumo.agendaAmanha", "Resumos", "Agendamentos de amanhã", 6),
        new("resumo.agendaLista", "Resumos", "Agenda do dia em uma linha", "08:00 Sidney (Civic) revisão · 10:30 Ana (Onix) freios"),
        new("resumo.matches", "Resumos", "Matches do Radar", 3),
        new("resumo.avaliacoes", "Resumos", "Avaliações recebidas", 2),
        new("resumo.faturamento", "Resumos", "Faturamento da semana", 23400.00m),
        new("resumo.variacao", "Resumos", "Variação vs semana anterior", "+12%"),
        new("resumo.ticket", "Resumos", "Ticket médio", 890.00m),
        new("resumo.porMecanico", "Resumos", "OS por mecânico", "João 7 · Pedro 5"),
        new("resumo.topServicos", "Resumos", "Serviços mais vendidos", "Troca de óleo, Freios, Alinhamento"),
        new("resumo.recusados", "Resumos", "Orçamentos recusados a recuperar", 3),
        new("resumo.inativos", "Resumos", "Clientes sem retorno há 6 meses", 18),
        new("resumo.radarConversao", "Resumos", "Conversão do Radar", "22%"),
        new("resumo.qtdParadas", "Resumos", "OS sem movimento", 4),
        new("resumo.qtdLembretes", "Resumos", "Lembretes enviados hoje", 6),
        new("resumo.qtdSugestoes", "Resumos", "Sugestões preparadas pelo Radar", 14),
        new("resumo.osOriginal", "Resumos", "Número da OS original (garantia)", 1180),
        new("resumo.tipoOptOut", "Resumos", "O que o cliente desativou", "mensagens de marketing"),
        new("resumo.motivoAprovacao", "Resumos", "Por que o APROVO do cliente não valeu sozinho (ORC-12)",
            "o orçamento mudou depois que foi enviado, então a resposta não vale para o que está na tela hoje. Reenvie e confirme com o cliente"),
    ];

    private static readonly HashSet<string> Conhecidas =
        Todas.Select(v => v.Nome).ToHashSet(StringComparer.Ordinal);

    /// <summary>A variável existe no catálogo? Usado para o aviso "Variável desconhecida".</summary>
    public static bool Conhece(string nome) => Conhecidas.Contains(nome);

    /// <summary>Dados fictícios para a prévia (MSG-03): nenhum dado real de cliente.</summary>
    public static IReadOnlyDictionary<string, object?> Exemplo()
    {
        var d = new Dictionary<string, object?>(StringComparer.Ordinal);
        foreach (var v in Todas) d[v.Nome] = v.Exemplo;
        return d;
    }

    /// <summary>
    /// Avisos de variáveis desconhecidas num corpo, sem renderizar nada — é o que o
    /// <c>PUT /api/mensagens/eventos/{eventKey}/templates/{canal}/{audiencia}</c> devolve.
    /// </summary>
    public static IReadOnlyList<string> Avisos(string? corpo) =>
        TemplateRenderer.Citadas(corpo)
            .Where(nome => !Conhece(nome))
            .Select(nome => $"Variável desconhecida: {{{{{nome}}}}}")
            .ToList();
}
