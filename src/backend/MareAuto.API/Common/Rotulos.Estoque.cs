using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Stock;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do módulo estoque (DOMINIO §7), espelhados em <c>src/lib/labels/estoque.ts</c>.
/// Partial de <c>Rotulos</c> — o arquivo base é da fundação.
///
/// DELEGA para <c>MareAuto.Infrastructure.Services.Stock.EstoqueTextos</c> em vez de repetir os
/// <c>switch</c>: o MOTIVO gravado no movimento ("Reserva para a OS 1234") é escrito na
/// Infrastructure, que não referencia este projeto. Repetir aqui daria duas verdades para a mesma
/// palavra — e a do extrato é a que o estoquista lê.
///
/// <c>UrgenciaDePedido</c> e <c>StatusDePedido</c> (do <c>PartRequest</c>) NÃO estão aqui: já existem
/// em <c>Rotulos.Execucao.cs</c>, do módulo <c>execucao</c>, que é o dono do pedido de peça.
/// </summary>
public static partial class Rotulos
{
    /// <summary>"Entrada", "Baixa", "Ajuste", "Reserva", "Liberação de reserva", "Devolução".</summary>
    public static string TipoDeMovimento(StockMovementType tipo) => EstoqueTextos.TipoDeMovimento(tipo);

    /// <summary>"Rascunho", "Enviado", "Recebido em parte", "Recebido", "Cancelado".</summary>
    public static string StatusDeCompra(PurchaseOrderStatus status) => EstoqueTextos.StatusDeCompra(status);

    /// <summary>"3 un.", "1,5 L" — quantidade com a unidade da peça, sem zeros inúteis.</summary>
    public static string QuantidadeDePeca(decimal quantidade, string? unidade) =>
        EstoqueTextos.Quantidade(quantidade, unidade);

    /// <summary>
    /// Previsão em texto de balcão: "chega hoje", "chegou ontem" (atrasada), "chega em 3 dias".
    /// Recebe DIAS ATÉ A PREVISÃO (negativo = atrasada), que é o que a compra sabe calcular.
    /// </summary>
    public static string PrevisaoDeCompra(int? diasAtePrevisao) => diasAtePrevisao switch
    {
        null => "sem previsão",
        0 => "chega hoje",
        1 => "chega amanhã",
        > 1 => $"chega em {diasAtePrevisao} dias",
        -1 => "era para ter chegado ontem",
        _ => $"atrasada há {-diasAtePrevisao} dias",
    };
}
