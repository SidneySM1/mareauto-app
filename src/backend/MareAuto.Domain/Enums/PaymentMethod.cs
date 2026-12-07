namespace MareAuto.Domain.Enums;

/// <summary>
/// Forma de pagamento (DOMINIO §7; FIN-01). <see cref="Credit"/> aceita 1–12 parcelas com taxa %
/// da máquina, que é o que separa o valor bruto do líquido que cai na conta da oficina.
///
/// O módulo <c>os</c> tem um enum PRÓPRIO com os mesmos valores
/// (<c>Endpoints/Os/Dtos.cs</c> → <c>PaymentMethodDto</c>) porque foi escrito antes deste existir;
/// os nomes batem, então o JSON do front não muda.
/// </summary>
public enum PaymentMethod
{
    Pix,
    Cash,
    Debit,
    Credit,
    Transfer,
    Boleto,
    Check,
    Other,
}
