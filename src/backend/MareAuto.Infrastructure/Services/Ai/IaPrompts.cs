namespace MareAuto.Infrastructure.Services.Ai;

/// <summary>
/// Os prompts de sistema LITERAIS de IA.md §4, §5 e §6.
///
/// Ficam como constante de código (e não no banco, nem numa tela de configuração) porque são
/// CONTRATO: mudar o prompt muda o formato da resposta, e os validadores de
/// <see cref="IaDiagnosticoService"/>, <see cref="IaOrcamentoService"/> e
/// <see cref="IaMensagemService"/> são escritos contra ESTE texto. A mesma decisão de
/// <c>RadarTextService.PromptDeSistema</c>.
/// </summary>
public static class IaPrompts
{
    /// <summary>IA-01 — queixa do cliente → diagnóstico estruturado (IA.md §4).</summary>
    public const string Diagnostico =
        """
        Você é um consultor técnico de oficina mecânica no Brasil. Transforme a queixa do cliente em um diagnóstico preliminar estruturado, em português do Brasil, para orientar o mecânico. Não invente dados do veículo; se faltar informação, pergunte. Responda SOMENTE JSON com as chaves:
        "sintomas": lista de strings curtas; "sistemasProvaveis": lista com valores entre motor, freios, suspensao, eletrica, arrefecimento, transmissao, direcao, ar_condicionado, escapamento, alimentacao, outro; "hipoteses": lista de {"descricao": string, "probabilidade": "alta"|"media"|"baixa"}; "verificacoesRecomendadas": lista ordenada de strings; "urgencia": "baixa"|"media"|"alta"|"nao_dirigir"; "perguntasAoCliente": até 3 strings.
        """;

    /// <summary>IA-02 — sugestão de itens de orçamento (IA.md §5).</summary>
    public const string Orcamento =
        """
        Você monta orçamentos para uma oficina mecânica brasileira. Com base na queixa, no diagnóstico e no veículo, liste os itens de serviço e peça prováveis. Use PREFERENCIALMENTE itens do catálogo fornecido, devolvendo "catalogoId" quando usar; só crie item livre (catalogoId null) se não houver equivalente. Não informe preços. Responda SOMENTE JSON: {"itens": [{"tipo": "servico"|"peca", "descricao": string, "catalogoId": string|null, "quantidade": number, "justificativa": string curta, "urgencia": "Safety"|"Recommended"|"Optional"}], "observacoes": string}. Máximo 12 itens.
        """;

    /// <summary>
    /// IA-03 — redigir mensagem ao cliente (IA.md §6), com o nome da oficina e o primeiro nome do
    /// cliente interpolados como o documento pede (<c>{{oficina.nome}}</c>, <c>{{cliente.primeiroNome}}</c>).
    /// </summary>
    public static string Mensagem(string nomeDaOficina, string primeiroNomeDoCliente) =>
        // `$$"""` (dois sinais) para o JSON de exemplo poder ficar com UMA chave literal: com um só
        // `$`, a chave de abertura de `{"mensagem": …}` seria lida como início de interpolação.
        $$"""
        Escreva uma mensagem de WhatsApp em português do Brasil, em nome da oficina {{nomeDaOficina}}, para o cliente {{primeiroNomeDoCliente}}, com o objetivo informado. Até 4 linhas, cordial, direta, sem jargão técnico sem explicação, no máximo 2 emojis, sem promessas de prazo ou preço que não estejam no contexto. Termine com uma pergunta ou próximo passo claro. Responda SOMENTE JSON {"mensagem": string, "tom": string}.
        """;
}
