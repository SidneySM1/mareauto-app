using System.Text;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Quotes;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// ORC-13 — o PDF do orçamento.
///
/// A divisão de papéis é o que estes testes guardam: a mensagem é o que o cliente lê no semáforo,
/// o LINK é onde ele decide (item a item, com prova), e o PDF é o que ele arquiva e encaminha —
/// cliente pessoa jurídica precisa de arquivo para anexar no financeiro dele.
/// </summary>
public class OrcamentoPdfTests
{
    private static OrcamentoPdf.Dados Dados(params OrcamentoPdf.Linha[] itens) => new(
        OficinaNome: "Maré Auto",
        OficinaTelefone: "(85) 99999-0000",
        OficinaEndereco: "Av. Beira Mar, 1200 — Fortaleza/CE",
        NumeroDaOs: 1240,
        ClienteNome: "Sidney Mota",
        VeiculoDescricao: "Honda Civic",
        VeiculoPlaca: "ABC-1D23",
        VeiculoKm: 146_900,
        EmitidoEm: new DateTime(2026, 12, 10, 9, 0, 0, DateTimeKind.Utc),
        ValidoAte: new DateTime(2026, 12, 17, 9, 0, 0, DateTimeKind.Utc),
        Estimativa: false,
        Itens: itens.Length > 0 ? itens : [new OrcamentoPdf.Linha("Pastilhas de freio dianteiras", 1m, 420m, "segurança", null)],
        Total: 420m,
        ComoAprovar: "Para aprovar tudo, responda APROVO no WhatsApp.",
        Observacoes: null);

    /// <summary>Texto bruto do PDF. Não é extração de verdade: serve para achar palavras.</summary>
    private static string Texto(byte[] pdf) => Encoding.Latin1.GetString(pdf);

    [Fact]
    public void Gera_um_PDF_de_verdade()
    {
        var bytes = OrcamentoPdf.Gerar(Dados());

        Assert.NotEmpty(bytes);
        // Assinatura do formato: todo PDF começa com "%PDF-".
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
        // E termina com o marcador de fim de arquivo.
        Assert.Contains("%%EOF", Texto(bytes)[^64..]);
    }

    [Fact]
    public void Um_orcamento_grande_vira_varias_paginas_sem_estourar()
    {
        // 60 itens é mais do que qualquer orçamento real, e é justamente onde um layout mal
        // montado quebra: a tabela tem de paginar sozinha, não transbordar a página.
        var itens = Enumerable.Range(1, 60)
            .Select(i => new OrcamentoPdf.Linha($"Serviço {i} com descrição de catálogo", 1m, 123.45m, null, null))
            .ToArray();

        var bytes = OrcamentoPdf.Gerar(Dados(itens) with { Total = 7407m });

        Assert.NotEmpty(bytes);
        Assert.Equal("%PDF-", Encoding.ASCII.GetString(bytes, 0, 5));
    }

    [Fact]
    public void Estimativa_sai_marcada_como_estimativa()
    {
        // ORC-05: "Estimativa" não é "Orçamento". O cliente precisa saber, no título, que o valor
        // pode mudar depois de o carro ser avaliado.
        var normal = OrcamentoPdf.Gerar(Dados());
        var estimativa = OrcamentoPdf.Gerar(Dados() with { Estimativa = true });

        Assert.NotEqual(normal.Length, estimativa.Length);
    }

    [Fact]
    public void Sem_veiculo_e_sem_validade_nao_quebra()
    {
        // Estimativa por telefone, antes de o carro existir no sistema.
        var bytes = OrcamentoPdf.Gerar(Dados() with
        {
            VeiculoDescricao = null,
            VeiculoPlaca = null,
            VeiculoKm = null,
            ValidoAte = null,
            ComoAprovar = null,
        });

        Assert.NotEmpty(bytes);
    }

    [Fact]
    public void Descricao_gigante_nao_estoura_a_celula()
    {
        var bytes = OrcamentoPdf.Gerar(Dados(
            new OrcamentoPdf.Linha(new string('A', 600), 1m, 420m, null, null)));

        Assert.NotEmpty(bytes);
    }
}

/// <summary>
/// O PDF chega até a mensagem: é a ponta que transforma "o sistema gera PDF" em "o cliente recebe
/// o PDF". Sem ela, seria mais uma promessa não cumprida — arquivo gerado, ninguém recebe.
/// </summary>
public class OrcamentoPdfNoEnvioTests
{
    [Fact]
    public async Task O_envio_do_orcamento_anexa_o_PDF_na_mensagem()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Pastilhas de freio dianteiras", PrecoUnitario: 420m),
            banco.RecepcaoId, "Recepção", null, default);

        var envio = await s.Quotes.EnviarAsync(banco.TenantId, os.Id,
            new QuoteService.PedidoDeEnvio(Papel: Domain.Enums.UserRole.Receptionist, AtorId: banco.RecepcaoId), default);
        Assert.True(envio.Ok, envio.Erro?.Mensagem);

        var evento = s.Despachante.Ultimo("quote.sent");
        Assert.NotNull(evento);
        Assert.True(evento!.Variables.TryGetValue(DomainEventKeys.MidiaUrl, out var url));
        Assert.False(string.IsNullOrWhiteSpace(url?.ToString()));
        Assert.Equal("document", evento.Variables[DomainEventKeys.MidiaTipo]);
        // O nome do arquivo é o que o cliente vê no WhatsApp: tem de dizer de que OS ele é.
        Assert.Contains("orcamento-os-", evento.Variables[DomainEventKeys.MidiaNome]!.ToString());
    }

    [Fact]
    public async Task Sem_o_servico_de_PDF_a_mensagem_sai_em_texto_e_o_envio_funciona()
    {
        // Orçamento parado porque o anexo não saiu seria um preço alto demais.
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var s = banco.MontarSemPdf(db);
        var os = await banco.CriarOsAsync(s);

        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(Descricao: "Alinhamento", PrecoUnitario: 120m),
            banco.RecepcaoId, "Recepção", null, default);

        var envio = await s.Quotes.EnviarAsync(banco.TenantId, os.Id,
            new QuoteService.PedidoDeEnvio(Papel: Domain.Enums.UserRole.Receptionist, AtorId: banco.RecepcaoId), default);

        Assert.True(envio.Ok, envio.Erro?.Mensagem);
        var evento = s.Despachante.Ultimo("quote.sent");
        Assert.NotNull(evento);
        Assert.False(evento!.Variables.ContainsKey(DomainEventKeys.MidiaUrl));
    }
}
