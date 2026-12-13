using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Quotes;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Orcamento;

/// <summary>
/// CPF/CNPJ PEDIDO NA HORA DE ENVIAR O ORÇAMENTO — e opcional de verdade.
///
/// <para>
/// Pedido do dono em 13/12/2026: "na hora de emitir um orçamento, solicite cpf do cliente ou cnpj
/// se for empresa, opcional, se não tiver, segue sem". Faz sentido ser agora e não no cadastro: é
/// quando o documento passa a valer para alguma coisa — o PDF o imprime, e é ele que transforma o
/// papel em peça que o cliente leva ao seguro ou à frota (art. 40 do CDC).
/// </para>
///
/// <para>
/// "Opcional" é a parte fácil de escrever e a fácil de quebrar: basta alguém tornar o campo
/// obrigatório na validação, ou fazer o envio falhar com string vazia, para a recepção deixar de
/// conseguir mandar orçamento de quem não tem o documento à mão. Daí o primeiro teste.
/// </para>
/// </summary>
public sealed class DocumentoNoEnvioTests
{
    /// <summary>CPF válido de teste — passa no dígito verificador.</summary>
    private const string CpfValido = "529.982.247-25";

    private static async Task<(ServiceOrder Os, OrcamentoBanco.Servicos S)> PreparadoAsync(
        OrcamentoBanco banco, AppDbContext db)
    {
        var s = banco.Montar(db);
        var os = await banco.CriarOsAsync(s);
        await s.Quotes.AdicionarItensAsync(banco.TenantId, os.Id,
            new QuoteService.NovoItem(ServicoId: banco.ServicoId), banco.RecepcaoId, "Recepção", null, default);
        return (os, s);
    }

    private static QuoteService.PedidoDeEnvio Envio(OrcamentoBanco banco, string? documento = null) =>
        new(Papel: UserRole.Receptionist, AtorId: banco.RecepcaoId, DocumentoDoCliente: documento);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Sem_documento_o_orcamento_sai_do_mesmo_jeito(string? documento)
    {
        // O coração do pedido: "se não tiver, segue sem". A recepção costuma estar com o cliente
        // na frente, e nem sempre o documento está à mão.
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var (os, s) = await PreparadoAsync(banco, db);

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, Envio(banco, documento), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        var cliente = await db.Customers.FirstAsync(c => c.Id == banco.ClienteId);
        Assert.True(string.IsNullOrWhiteSpace(cliente.Document));
    }

    [Fact]
    public async Task Com_documento_valido_ele_entra_no_cadastro_e_o_envio_segue()
    {
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var (os, s) = await PreparadoAsync(banco, db);

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, Envio(banco, CpfValido), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        var cliente = await db.Customers.FirstAsync(c => c.Id == banco.ClienteId);
        // Guardado NORMALIZADO, só dígitos: a formatação é de quem mostra, e dois formatos no
        // banco é o que faz a busca por documento deixar de achar metade dos clientes.
        Assert.Equal("52998224725", cliente.Document);
    }

    [Fact]
    public async Task Documento_invalido_nao_passa_e_o_orcamento_nao_e_enviado()
    {
        // Em branco é silencioso; errado não pode ser. Um número torto entraria no cadastro e sairia
        // impresso no PDF de um cliente que nunca o conferiu.
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var (os, s) = await PreparadoAsync(banco, db);

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, Envio(banco, "111.111.111-11"), default);

        Assert.False(r.Ok);
        Assert.Contains("CPF ou CNPJ", r.Erro!.Mensagem);

        var cliente = await db.Customers.FirstAsync(c => c.Id == banco.ClienteId);
        Assert.True(string.IsNullOrWhiteSpace(cliente.Document));
    }

    [Fact]
    public async Task Quem_ja_tem_documento_nao_tem_o_seu_sobrescrito()
    {
        // A gaveta só pergunta a quem não tem (`ClienteResumo.TemDocumento`), mas o servidor não
        // confia nisso: um corpo montado à mão, ou dois envios ao mesmo tempo, não podem trocar o
        // documento de um cliente. Alteração de cadastro é na ficha, com auditoria.
        using var banco = new OrcamentoBanco();
        await using var db = banco.Novo();
        var (os, s) = await PreparadoAsync(banco, db);

        var cliente = await db.Customers.FirstAsync(c => c.Id == banco.ClienteId);
        cliente.Document = "11144477735";
        await db.SaveChangesAsync();

        var r = await s.Quotes.EnviarAsync(banco.TenantId, os.Id, Envio(banco, CpfValido), default);

        Assert.True(r.Ok, r.Erro?.Mensagem);
        await db.Entry(cliente).ReloadAsync();
        Assert.Equal("11144477735", cliente.Document);
    }

    [Fact]
    public async Task O_resumo_do_cliente_diz_se_ha_documento_sem_mostrar_o_numero()
    {
        // É este SIM/NÃO que a gaveta lê para decidir se pergunta. O número não vai junto: nenhuma
        // tela que recebe o resumo o mostra, e dado pessoal que não é usado não deve circular.
        var semDocumento = new Customer { Name = "Sidney Mota", Phone = "5585999990000" };
        var comDocumento = new Customer { Name = "Mota Transportes", Phone = "5585999990000", Document = "52998224725" };

        var resumoSem = API.Endpoints.Os.OsMapas.Cliente(semDocumento, telefoneCompleto: false);
        var resumoCom = API.Endpoints.Os.OsMapas.Cliente(comDocumento, telefoneCompleto: false);

        Assert.False(resumoSem!.TemDocumento);
        Assert.True(resumoCom!.TemDocumento);

        // E o número não aparece em lugar nenhum do resumo.
        Assert.DoesNotContain("52998224725", System.Text.Json.JsonSerializer.Serialize(resumoCom));
    }
}
