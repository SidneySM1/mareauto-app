namespace MareAuto.Domain.Abstractions;

/// <summary>
/// Numeração sequencial por tenant (FUN-06): <c>NumberSequence(Key="OS"|"PO")</c> com
/// <c>UPDATE … SET next_value = next_value + 1 … RETURNING</c> dentro da transação da criação.
/// Sem buracos visíveis; a OS é exibida como <c>#1234</c>.
/// </summary>
public interface INumberSequence
{
    /// <summary>Devolve o próximo número e avança a sequência. Cria a sequência (começando em 1) se não existir.</summary>
    Task<int> NextAsync(Guid tenantId, string key, CancellationToken ct);
}

/// <summary>Chaves conhecidas de <c>NumberSequence</c>.</summary>
public static class NumberSequenceKeys
{
    public const string ServiceOrder = "OS";
    public const string PurchaseOrder = "PO";

    /// <summary>
    /// Conta a pagar (FIN-05). O VALOR é <c>"AP"</c> — é ele que vai para a coluna <c>key</c>, e
    /// não o nome da constante. Trocar um pelo outro num <c>UPDATE</c> à mão faz o comando não
    /// casar com linha nenhuma, e <c>UPDATE</c> que não casa não é erro: passa batido.
    /// </summary>
    public const string Payable = "AP";
}
