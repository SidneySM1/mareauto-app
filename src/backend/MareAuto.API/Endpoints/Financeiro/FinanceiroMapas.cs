using MareAuto.API.Common;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Finance;

namespace MareAuto.API.Endpoints.Financeiro;

/// <summary>
/// Entidade → DTO num lugar só (o padrão de <c>OsMapas</c>/<c>GarantiaMapas</c>): as três telas do
/// módulo e a aba da OS mostram as MESMAS linhas, e um rótulo divergente entre elas é bug visível.
///
/// Os nomes de cliente, mecânico e o número da OS chegam em dicionários resolvidos pelo endpoint:
/// são de outros módulos e as consultas são feitas em lote (uma por lista), nunca uma por linha.
/// </summary>
internal static class FinanceiroMapas
{
    /// <summary>Parcelamento máximo no cartão (FIN-01: 1–12×).</summary>
    internal const int MaxParcelasCartao = 12;

    internal static PagamentoDto Pagamento(Payment p, string? recebidoPor)
    {
        return new PagamentoDto(
            p.Id,
            p.ServiceOrderId,
            p.Kind,
            Rotulos.NaturezaDoPagamento(p.Kind),
            p.Method,
            Rotulos.FormaDePagamento(p.Method),
            p.Amount,
            p.Installments,
            p.FeePercent,
            p.FeeAmount,
            p.NetAmount,
            p.ChangeGiven,
            p.PaidAt,
            p.Reference,
            p.Status,
            Rotulos.SituacaoDoPagamento(p.Status),
            p.ReceivedById,
            recebidoPor,
            p.Notes,
            p.ReceivableId,
            Conta: p.ContaNoPago,
            PodeEstornar: p.Kind != PaymentKind.Refund && p.Status == PaymentRecordStatus.Paid,
            ComprovanteUrl: string.IsNullOrWhiteSpace(p.ReceiptFileKey) ? null : $"/api/arquivos/{p.ReceiptFileKey}",
            CobrancaId: p.PaymentChargeId);
    }

    /// <summary>
    /// Cobrança PIX para a tela. <c>null</c> entra e <c>null</c> sai — é o que deixa o chamador
    /// escrever <c>Cobranca(await ...VivaDaOsAsync(...))</c> sem um <c>if</c> em cada rota.
    /// </summary>
    internal static CobrancaDto? Cobranca(PaymentCharge? c) =>
        c is null
            ? null
            : new CobrancaDto(
                c.Id,
                c.Provider,
                Rotulos.ProvedorDePix(c.Provider),
                c.Status,
                Rotulos.SituacaoDaCobranca(c.Status),
                c.Amount,
                c.CopyPaste,
                c.QrImageBase64,
                c.TxId,
                c.ExpiresAt,
                c.PaidAt,
                c.PaymentId,
                c.Method,
                // Sem meio é cobrança de link aberto: o rótulo diz isso, e não um "PIX" que mentiria.
                c.Method is { } m ? Rotulos.FormaDePagamento(m) : "O cliente escolhe",
                c.Installments,
                c.CheckoutUrl,
                c.NetAmount);

    /// <param name="telefoneCompleto">
    /// Só para quem tem <c>clientes.telefone_completo</c> (REQUISITOS §3): sem a permissão vai
    /// <c>null</c> e a tela usa o mascarado — o mesmo contrato de <c>ClienteResumo</c> da API §0.
    /// </param>
    internal static ParcelaDto Parcela(Receivable r, DateOnly hoje, string cliente, string? telefone,
        bool telefoneCompleto, int osNumero, string? autorizadoPor, uint? rowVersion)
    {
        var atraso = r.DiasDeAtraso(hoje);

        return new ParcelaDto(
            r.Id,
            r.ServiceOrderId,
            osNumero,
            r.CustomerId,
            cliente,
            telefoneCompleto ? telefone : null,
            Telefone.Mascarar(telefone),
            r.InstallmentNumber,
            r.InstallmentCount,
            r.Rotulo,
            r.DueDate,
            r.Amount,
            r.PaidAmount,
            r.Saldo,
            r.Status,
            Rotulos.SituacaoDaParcela(r.Status),
            atraso,
            Rotulos.VencimentoDaParcela(atraso),
            r.RemindersSent,
            r.LastReminderAt,
            // A cobrança manual só faz sentido em parcela aberta e com telefone para onde mandar.
            PodeCobrar: r.EstaAberta && !string.IsNullOrWhiteSpace(telefone),
            r.AuthorizedById,
            autorizadoPor,
            r.Notes,
            rowVersion);
    }

    internal static ComissaoDto Comissao(LinhaDeComissao linha) =>
        new(linha.Comissao.Id,
            linha.Comissao.UserId,
            linha.MecanicoNome,
            linha.Comissao.ServiceOrderId,
            linha.OsNumero,
            linha.Comissao.QuoteItemId,
            linha.Comissao.Description,
            linha.Comissao.BaseAmount,
            linha.Comissao.Percent,
            linha.Comissao.Amount,
            linha.Comissao.Period,
            linha.Comissao.Status,
            Rotulos.SituacaoDaComissao(linha.Comissao.Status),
            linha.Comissao.DeliveredAt,
            linha.Comissao.PaidAt);

    internal static ComissaoPorMecanicoDto PorMecanico(ComissaoPorMecanico m) =>
        new(m.UsuarioId, m.Nome, m.Papel, Rotulos.Papel(m.Papel), m.Itens, m.Base, m.Total, m.Pendente, m.Aprovado, m.Pago,
            m.NivelNome, m.AcrescimoDoNivelPercentual);

    internal static ResumoResposta Resumo(ResumoDoDia r) =>
        new(r.Dia,
            r.RecebidoBruto,
            r.RecebidoLiquido,
            r.Estornado,
            r.PorForma.Select(f => new RecebidoPorFormaDto(f.Metodo, Rotulos.FormaDePagamento(f.Metodo),
                f.Bruto, f.Liquido, f.Quantidade)).ToList(),
            r.AReceber,
            r.Vencido,
            r.ParcelasVencidas,
            r.ProntasSemPagamento.Select(o => new OsProntaSemPagamentoDto(o.OsId, o.Numero, o.Cliente, o.Total, o.Saldo, o.ProntaEm)).ToList(),
            r.ComissoesPendentes);
}
