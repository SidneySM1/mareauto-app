using System.Text.Json;
using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Ai;
using MareAuto.Infrastructure.Services.Integrations;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.Extensions.Logging.Abstractions;

namespace MareAuto.Tests.Ia;

/// <summary>
/// Os três usos com o <see cref="KyLlmClient"/> DE VERDADE e a chave de teste
/// (<c>kyllm_test_…</c>, IA.md §0): nada sai da máquina, nenhum crédito é gasto, e ainda assim o
/// caminho exercitado é o real — configuração lida do banco, segredo decifrado, toggle por uso,
/// <c>AiCallLog</c> gravado.
///
/// Por que isto é um teste e não uma conveniência: a chave de teste devolve uma resposta FIXA
/// (<c>{"ok":true,"chaveDeTeste":true,…}</c>) que não casa com o schema de nenhum dos três usos. O
/// comportamento correto é cair no fallback — e é fácil escrever um validador que, em vez disso,
/// aceite a resposta fixa e mostre "escrito pela IA" num texto que a IA não escreveu.
///
/// A fábrica de <c>HttpClient</c> é a <see cref="IaBanco.HttpProibido"/>: se qualquer caminho tentar
/// a rede, o teste estoura em vez de passar silenciosamente chamando o provedor.
/// </summary>
public class IaChaveDeTesteTests
{
    private const string Chave = "kyllm_test_do_teste_automatizado";
    private const string Segredo = "segredo-de-teste-com-mais-de-32-caracteres";

    /// <summary>Grava a linha de integração do KyLLM com a chave informada e os toggles pedidos.</summary>
    private static void ConfigurarKyLlm(IaBanco banco, string chave, KyLlmUsos? usos = null)
    {
        var cripto = new EncryptionService(Segredo);
        using var db = banco.NovoSemTenant();

        db.IntegrationSettings.Add(new IntegrationSetting
        {
            TenantId = banco.TenantId,
            Provider = IntegrationProviders.KyLlm,
            Enabled = true,
            ConfigJson = JsonSerializer.Serialize(new KyLlmConfig { Usos = usos ?? new KyLlmUsos() },
                new JsonSerializerOptions(JsonSerializerDefaults.Web)),
            SecretsEncrypted = cripto.Encrypt(JsonSerializer.Serialize(new { apiKey = chave })),
            Status = IntegrationStatus.Ok,
        });
        db.SaveChanges();
    }

    /// <summary>Monta os três serviços sobre o <see cref="KyLlmClient"/> real.</summary>
    private static (IaDiagnosticoService Diagnostico, IaOrcamentoService Orcamento, IaMensagemService Mensagem,
        LogDeIaFake Log) Servicos(IaBanco banco, AppDbContext db)
    {
        var leitor = new IntegrationSettingsReader(db, new EncryptionService(Segredo), IaBanco.NovoCache());
        var log = new LogDeIaFake();
        var cliente = new KyLlmClient(new IaBanco.HttpProibido(), leitor, log, db,
            NullLogger<KyLlmClient>.Instance);

        var disponibilidade = new IaDisponibilidade(leitor, cliente);
        var fatos = new IaFactsBuilder();
        var contexto = new IaContextoLoader(db);

        return (
            new IaDiagnosticoService(cliente, disponibilidade, fatos, NullLogger<IaDiagnosticoService>.Instance),
            new IaOrcamentoService(cliente, disponibilidade, contexto, fatos, NullLogger<IaOrcamentoService>.Instance),
            new IaMensagemService(cliente, disponibilidade, fatos, NullLogger<IaMensagemService>.Instance),
            log);
    }

    [Fact]
    public async Task Chave_de_teste_responde_fixo_e_os_tres_usos_caem_no_fallback()
    {
        var banco = new IaBanco();
        using var _d = banco;
        ConfigurarKyLlm(banco, Chave);

        var db = banco.Novo();
        var (diagnostico, orcamento, mensagem, log) = Servicos(banco, db);
        var contexto = new IaContextoLoader(db);
        var ctx = await contexto.DaOsAsync(banco.TenantId, banco.OsId, CancellationToken.None);
        Assert.NotNull(ctx);

        var d = await diagnostico.EstruturarAsync(ctx!, ctx!.Os.CustomerComplaint, CancellationToken.None);
        var o = await orcamento.SugerirAsync(ctx!, CancellationToken.None);
        var m = await mensagem.RedigirAsync(ctx!, "agradecer", null, CancellationToken.None);

        // A resposta fixa não casa com o schema de nenhum dos três: fallback, sem erro ao usuário.
        Assert.True(d.Fallback);
        Assert.True(o.Fallback);
        Assert.True(m.Fallback);

        // E a tela segue útil nos três.
        Assert.NotEmpty(d.VerificacoesRecomendadas);
        Assert.NotEmpty(o.Itens);
        Assert.Contains("Sidney", m.Mensagem);
    }

    [Fact]
    public async Task Toda_chamada_vira_linha_em_ai_call_logs()
    {
        var banco = new IaBanco();
        using var _d = banco;
        ConfigurarKyLlm(banco, Chave);

        var db = banco.Novo();
        var (diagnostico, orcamento, mensagem, log) = Servicos(banco, db);
        var contexto = new IaContextoLoader(db);
        var ctx = (await contexto.DaOsAsync(banco.TenantId, banco.OsId, CancellationToken.None))!;

        await diagnostico.EstruturarAsync(ctx, ctx.Os.CustomerComplaint, CancellationToken.None);
        await orcamento.SugerirAsync(ctx, CancellationToken.None);
        await mensagem.RedigirAsync(ctx, "agradecer", null, CancellationToken.None);

        Assert.Equal(3, log.Linhas.Count);
        Assert.Contains(AiUseCase.Diagnosis, log.Linhas.Select(l => l.Uso));
        Assert.Contains(AiUseCase.QuoteSuggest, log.Linhas.Select(l => l.Uso));
        Assert.Contains(AiUseCase.MessageDraft, log.Linhas.Select(l => l.Uso));

        // Chave de teste responde "Ok" (a resposta chegou); quem decide fallback é o validador de
        // cada uso, e isso não muda a contabilidade de uso da IA.
        Assert.All(log.Linhas, l => Assert.Equal("kyllm-rapido", l.Modelo));
    }

    [Fact]
    public async Task Toggle_desligado_no_banco_nao_chama_nem_registra_uso()
    {
        var banco = new IaBanco();
        using var _d = banco;
        ConfigurarKyLlm(banco, Chave, new KyLlmUsos { Diagnostico = false, Orcamento = false, Mensagens = false });

        var db = banco.Novo();
        var (diagnostico, orcamento, mensagem, log) = Servicos(banco, db);
        var contexto = new IaContextoLoader(db);
        var ctx = (await contexto.DaOsAsync(banco.TenantId, banco.OsId, CancellationToken.None))!;

        var d = await diagnostico.EstruturarAsync(ctx, ctx.Os.CustomerComplaint, CancellationToken.None);
        var o = await orcamento.SugerirAsync(ctx, CancellationToken.None);
        var m = await mensagem.RedigirAsync(ctx, "agradecer", null, CancellationToken.None);

        Assert.True(d.Fallback);
        Assert.True(o.Fallback);
        Assert.True(m.Fallback);
        Assert.All(new[] { d.Motivo, o.Motivo, m.Motivo }, motivo => Assert.Contains("desligado", motivo));

        // Desligado = nem chama (IA.md §0): nenhuma chamada, nenhuma linha de uso.
        Assert.Empty(log.Linhas);
    }

    [Fact]
    public async Task Sem_linha_de_integracao_a_tela_segue_funcionando()
    {
        var banco = new IaBanco();
        using var _d = banco;
        // De propósito: NENHUMA configuração de KyLLM gravada.

        var db = banco.Novo();
        var (diagnostico, orcamento, mensagem, log) = Servicos(banco, db);
        var contexto = new IaContextoLoader(db);
        var ctx = (await contexto.DaOsAsync(banco.TenantId, banco.OsId, CancellationToken.None))!;

        var d = await diagnostico.EstruturarAsync(ctx, ctx.Os.CustomerComplaint, CancellationToken.None);
        var o = await orcamento.SugerirAsync(ctx, CancellationToken.None);
        var m = await mensagem.RedigirAsync(ctx, "agradecer", null, CancellationToken.None);

        Assert.True(d.Fallback && o.Fallback && m.Fallback);
        Assert.Empty(log.Linhas);
        Assert.NotEmpty(d.VerificacoesRecomendadas);
        Assert.NotEmpty(o.Itens);
        Assert.False(string.IsNullOrWhiteSpace(m.Mensagem));
    }

    [Fact]
    public async Task Estado_da_ia_reflete_a_configuracao_do_banco()
    {
        var banco = new IaBanco();
        using var _d = banco;
        ConfigurarKyLlm(banco, Chave, new KyLlmUsos { Diagnostico = true, Orcamento = false, Mensagens = true });

        var db = banco.Novo();
        var leitor = new IntegrationSettingsReader(db, new EncryptionService(Segredo), IaBanco.NovoCache());
        var cliente = new KyLlmClient(new IaBanco.HttpProibido(), leitor, new LogDeIaFake(), db,
            NullLogger<KyLlmClient>.Instance);

        var estado = await new IaDisponibilidade(leitor, cliente).ObterAsync(banco.TenantId, CancellationToken.None);

        Assert.True(estado.Configurada);
        Assert.True(estado.Diagnostico);
        Assert.False(estado.Orcamento);
        Assert.True(estado.Mensagens);
        Assert.Equal("kyllm-rapido", estado.Modelo);
        Assert.Null(estado.Motivo);

        Assert.True(estado.Ligado(AiUseCase.Diagnosis));
        Assert.False(estado.Ligado(AiUseCase.QuoteSuggest));
        Assert.True(estado.Ligado(AiUseCase.MessageDraft));
    }

    /// <summary>Registra as linhas que o <c>KyLlmClient</c> manda para <c>ai_call_logs</c>.</summary>
    private sealed class LogDeIaFake : IAiCallLogger
    {
        public sealed record Linha(AiUseCase Uso, string Modelo, AiCallStatus Status, string? Codigo);

        public List<Linha> Linhas { get; } = [];

        public Task RegistrarAsync(Guid tenantId, AiUseCase useCase, string modelo, AiCallStatus status,
            int promptTokens, int completionTokens, int durationMs,
            string? errorCode = null, string? entityType = null, Guid? entityId = null, Guid? userId = null,
            CancellationToken ct = default)
        {
            Linhas.Add(new Linha(useCase, modelo, status, errorCode));
            return Task.CompletedTask;
        }
    }
}
