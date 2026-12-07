namespace MareAuto.Infrastructure.Services.Quotes;

/// <summary>
/// Códigos de erro que o módulo <c>orcamento</c> publica (API §8, §8.1, §24). Os que a fundação já
/// tinha ficam com a MESMA string de <c>MareAuto.API.Common.Erros.Codigos</c> — <c>Infrastructure</c>
/// não referencia a API, então a constante é repetida aqui de propósito, e o endpoint usa
/// <c>Erros.Codigos.*</c> quando monta a resposta.
///
/// Três códigos são NOVOS e não existem em <c>Erros.Codigos</c> (anotado para o integrador):
/// <see cref="DescontoRequerAprovacao"/>, <see cref="OrcamentoJaRespondido"/> e
/// <see cref="OrcamentoExpirado"/>.
/// </summary>
public static class CodigosDeOrcamento
{
    // ── já existem em Erros.Codigos (mesma string) ──
    public const string Validacao = "validacao";
    public const string NaoEncontrado = "nao_encontrado";
    public const string SemPermissao = "sem_permissao";
    public const string ConflitoEdicao = "conflito_edicao";
    public const string TransicaoInvalida = "transicao_invalida";
    public const string OperacaoInvalida = "operacao_invalida";
    public const string OrcamentoVazio = "orcamento_vazio";
    public const string LinkInvalido = "link_invalido";
    public const string LinkExpirado = "link_expirado";
    public const string AceiteIncompleto = "aceite_incompleto";

    // ── novos deste módulo (API §8 e §8.1) ──

    /// <summary>400 — desconto efetivo acima de <c>MaxDiscountPercentWithoutApproval</c> sem papel G/O (RN-13).</summary>
    public const string DescontoRequerAprovacao = "desconto_requer_aprovacao";

    /// <summary>409 — o cliente já decidiu este orçamento pelo link.</summary>
    public const string OrcamentoJaRespondido = "orcamento_ja_respondido";

    /// <summary>410 — a validade venceu; a resposta leva <c>podePedirAtualizacao: true</c>.</summary>
    public const string OrcamentoExpirado = "orcamento_expirado";
}
