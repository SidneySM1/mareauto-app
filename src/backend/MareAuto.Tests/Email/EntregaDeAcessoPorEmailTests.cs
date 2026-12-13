using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Email;
using Microsoft.Extensions.Logging;

namespace MareAuto.Tests.Email;

/// <summary>
/// A entrega dos links de acesso: o que acontece quando o e-mail sai, quando falha e quando não há
/// SES nenhum.
///
/// <para>
/// <b>O fallback é o teste que importa.</b> Antes disto, o link de redefinição de senha ia para o
/// log SÓ em ambiente de desenvolvimento e sem dizer por quê — em produção sem e-mail configurado o
/// pedido do usuário simplesmente desaparecia. Os testes abaixo fixam as duas garantias: o link
/// nunca se perde, e o log diz o MOTIVO de não ter saído.
/// </para>
/// </summary>
public class EntregaDeAcessoPorEmailTests
{
    private const string Link = "https://app.exemplo/redefinir-senha/tok-123";

    [Fact]
    public async Task Com_ses_configurado_o_email_sai_com_assunto_corpo_e_link()
    {
        var (entrega, enviador, _) = Montar();

        var saiu = await entrega.RecuperacaoDeSenhaAsync("fulano@exemplo.com", "Sidney Mota", "Maré Auto Centro",
            Link, DateTime.UtcNow.AddHours(1), default);

        Assert.True(saiu);
        var envio = enviador.Envios.Single();
        Assert.Equal("fulano@exemplo.com", envio.Destinatario);
        Assert.Contains("senha", envio.Assunto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(Link, envio.Html);
        Assert.Contains(Link, envio.Texto);
    }

    [Fact]
    public async Task Sem_ses_o_link_vai_para_o_log_com_o_motivo()
    {
        var (entrega, enviador, log) = Montar(configurado: false);

        var saiu = await entrega.RecuperacaoDeSenhaAsync("fulano@exemplo.com", "Sidney", "Oficina do Zé",
            Link, DateTime.UtcNow.AddHours(1), default);

        Assert.False(saiu);
        Assert.Empty(enviador.Envios);

        var linha = log.Linhas.Single();
        Assert.Equal(LogLevel.Warning, linha.Nivel);           // aviso, não informação: falta configurar algo
        Assert.Contains(Link, linha.Texto);                    // o link não se perde
        Assert.Contains("SES não configurado", linha.Texto);   // e diz POR QUE não saiu
    }

    [Fact]
    public async Task Falha_do_provedor_tambem_registra_o_link_e_o_erro()
    {
        var (entrega, _, log) = Montar(erro: "Email address is not verified");

        var saiu = await entrega.ConviteDeEquipeAsync("novo@exemplo.com", "Ana", "Maré Auto", "Mecânico",
            Link, DateTime.UtcNow.AddDays(7), default);

        Assert.False(saiu);
        var linha = log.Linhas.Single();
        Assert.Equal(LogLevel.Warning, linha.Nivel);
        Assert.Contains(Link, linha.Texto);
        Assert.Contains("not verified", linha.Texto);
    }

    [Fact]
    public async Task Enviador_que_explode_nao_derruba_o_fluxo()
    {
        // Contrato da interface diz que não lança; isto garante que, se alguma implementação futura
        // lançar, quem pediu recuperação de senha continua recebendo 204 em vez de erro 500.
        var (entrega, _, log) = Montar(explode: true);

        var saiu = await entrega.RecuperacaoDeSenhaAsync("fulano@exemplo.com", "Sidney", "Maré Auto",
            Link, DateTime.UtcNow.AddHours(1), default);

        Assert.False(saiu);
        Assert.Equal(LogLevel.Error, log.Linhas.Single().Nivel);
        Assert.Contains(Link, log.Linhas.Single().Texto);
    }

    [Fact]
    public async Task O_convite_diz_a_oficina_e_o_papel_em_portugues()
    {
        var (entrega, enviador, _) = Montar();

        await entrega.ConviteDeEquipeAsync("novo@exemplo.com", "Ana Paula", "Maré Auto Centro", "Mecânico",
            Link, DateTime.UtcNow.AddDays(7), default);

        var envio = enviador.Envios.Single();
        Assert.Contains("Maré Auto Centro", envio.Assunto);
        Assert.Contains("Mecânico", envio.Html);
        Assert.Contains("7 dias", envio.Texto);
    }

    // ───────────────────────── apoio ─────────────────────────

    private static (EntregaDeAcessoPorEmail Entrega, EnviadorFalso Enviador, LoggerQueGuarda<EntregaDeAcessoPorEmail> Log) Montar(
        bool configurado = true, string? erro = null, bool explode = false)
    {
        var enviador = new EnviadorFalso(configurado, erro, explode);
        var log = new LoggerQueGuarda<EntregaDeAcessoPorEmail>();
        return (new EntregaDeAcessoPorEmail(enviador, log), enviador, log);
    }

    private sealed class EnviadorFalso : IEnviadorDeEmail
    {
        private readonly string? _erro;
        private readonly bool _explode;

        public EnviadorFalso(bool configurado, string? erro, bool explode)
        {
            Configurado = configurado;
            _erro = erro;
            _explode = explode;
        }

        public List<(string Destinatario, string Assunto, string Html, string Texto)> Envios { get; } = [];

        public string Provedor => "falso";

        public bool Configurado { get; }

        public string? MotivoDeNaoConfigurado => Configurado
            ? null
            : "SES não configurado neste servidor: falta Aws:SesFrom no ambiente";

        public Task<ResultadoDoEnvioDeEmail> EnviarAsync(string destinatario, string assunto, string corpoHtml,
            string corpoTexto, CancellationToken ct)
        {
            if (_explode) throw new InvalidOperationException("provedor mal-educado");

            Envios.Add((destinatario, assunto, corpoHtml, corpoTexto));
            return Task.FromResult(_erro is null
                ? ResultadoDoEnvioDeEmail.Sucesso("id-1")
                : ResultadoDoEnvioDeEmail.Falha(_erro, 400));
        }
    }
}

/// <summary>
/// <see cref="ILogger{T}"/> que guarda nível e mensagem já formatada. Existe porque o fallback do
/// e-mail É o log: afirmar "cai no log" sem conferir o que foi escrito deixaria passar justamente o
/// defeito que originou este trabalho (link registrado sem dizer o motivo).
/// </summary>
internal sealed class LoggerQueGuarda<T> : ILogger<T>
{
    public List<(LogLevel Nivel, string Texto)> Linhas { get; } = [];

    public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

    public bool IsEnabled(LogLevel logLevel) => true;

    public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
        Func<TState, Exception?, string> formatter) =>
        Linhas.Add((logLevel, formatter(state, exception)));
}
