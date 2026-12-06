using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Messaging;

namespace MareAuto.Tests.Mensagens;

/// <summary>
/// Janela de silêncio (MSG-04; NOTIFICACOES §8): dentro, fora, reativa até 22 h, fuso de Manaus,
/// equipe 07–21 e grupo livre em dia útil. Fora da janela a mensagem é AGENDADA, não descartada.
/// </summary>
public sealed class SendWindowCalculatorTests
{
    private readonly SendWindowCalculator _calc = new();
    private readonly TenantSettings _settings = new();
    private const string Sp = "America/Sao_Paulo";
    private const string Manaus = "America/Manaus";

    /// <summary>Monta um instante UTC a partir de uma hora local do fuso informado.</summary>
    private static DateTime Utc(string fusoId, int ano, int mes, int dia, int hora, int minuto = 0)
    {
        var fuso = TimeZoneInfo.FindSystemTimeZoneById(fusoId);
        return TimeZoneInfo.ConvertTimeToUtc(new DateTime(ano, mes, dia, hora, minuto, 0, DateTimeKind.Unspecified), fuso);
    }

    private static DateTime Local(string fusoId, DateTime utc) =>
        TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(utc, DateTimeKind.Utc), TimeZoneInfo.FindSystemTimeZoneById(fusoId));

    [Fact]
    public void Dentro_da_janela_do_cliente_sai_agora()
    {
        var agora = Utc(Sp, 2026, 12, 7, 10, 0); // segunda, 10h local

        var quando = _calc.NextAllowed(agora, WindowKind.Customer, reactive: false, _settings, Sp);

        Assert.Equal(agora, quando);
    }

    [Fact]
    public void Antes_da_abertura_agenda_para_as_8_do_mesmo_dia()
    {
        var agora = Utc(Sp, 2026, 12, 7, 6, 30);

        var quando = _calc.NextAllowed(agora, WindowKind.Customer, reactive: false, _settings, Sp);

        var local = Local(Sp, quando);
        Assert.Equal(new DateTime(2026, 12, 7, 8, 0, 0), local);
    }

    [Fact]
    public void Depois_do_fechamento_agenda_para_as_8_do_dia_seguinte()
    {
        var agora = Utc(Sp, 2026, 12, 7, 21, 30);

        var quando = _calc.NextAllowed(agora, WindowKind.Customer, reactive: false, _settings, Sp);

        var local = Local(Sp, quando);
        Assert.Equal(new DateTime(2026, 12, 8, 8, 0, 0), local);
    }

    [Fact]
    public void Reativa_sai_na_hora_ate_as_22()
    {
        // 21h30: fora de 08–20, mas o cliente acabou de agir → janela reativa até 22h.
        var agora = Utc(Sp, 2026, 12, 7, 21, 30);

        var reativa = _calc.NextAllowed(agora, WindowKind.Customer, reactive: true, _settings, Sp);
        var normal = _calc.NextAllowed(agora, WindowKind.Customer, reactive: false, _settings, Sp);

        Assert.Equal(agora, reativa);
        Assert.NotEqual(agora, normal);
    }

    [Fact]
    public void Reativa_depois_das_22_ainda_espera_a_manha()
    {
        var agora = Utc(Sp, 2026, 12, 7, 22, 30);

        var quando = _calc.NextAllowed(agora, WindowKind.Customer, reactive: true, _settings, Sp);

        Assert.Equal(new DateTime(2026, 12, 8, 8, 0, 0), Local(Sp, quando));
    }

    [Fact]
    public void Fuso_de_manaus_usa_a_hora_local_de_manaus()
    {
        // 09:00 em São Paulo é 08:00 em Manaus: dentro da janela nos dois.
        // Já 07:30 em Manaus (10:30 UTC) está FORA: tem de agendar para 08:00 de Manaus.
        var agora = Utc(Manaus, 2026, 12, 7, 7, 30);

        var quando = _calc.NextAllowed(agora, WindowKind.Customer, reactive: false, _settings, Manaus);

        Assert.Equal(new DateTime(2026, 12, 7, 8, 0, 0), Local(Manaus, quando));
    }

    [Fact]
    public void Equipe_usa_a_janela_de_07_as_21()
    {
        var seteDaManha = Utc(Sp, 2026, 12, 7, 7, 15);

        Assert.Equal(seteDaManha, _calc.NextAllowed(seteDaManha, WindowKind.Team, reactive: false, _settings, Sp));
        // O mesmo instante está FORA da janela do cliente (abre às 08).
        Assert.NotEqual(seteDaManha, _calc.NextAllowed(seteDaManha, WindowKind.Customer, reactive: false, _settings, Sp));
    }

    [Fact]
    public void Sem_janela_sai_sempre()
    {
        var madrugada = Utc(Sp, 2026, 12, 7, 3, 0);

        Assert.Equal(madrugada, _calc.NextAllowed(madrugada, WindowKind.None, reactive: false, _settings, Sp));
    }

    [Fact]
    public void Sino_e_email_ignoram_a_janela()
    {
        var madrugada = Utc(Sp, 2026, 12, 7, 3, 0);

        Assert.Equal(madrugada, _calc.NextAllowedForChannel(madrugada, NotificationChannel.InApp, WindowKind.Customer, false, _settings, Sp));
        Assert.Equal(madrugada, _calc.NextAllowedForChannel(madrugada, NotificationChannel.Email, WindowKind.Customer, false, _settings, Sp));
    }

    [Fact]
    public void Grupo_e_livre_em_dia_util_e_respeita_a_janela_no_fim_de_semana()
    {
        var segundaDeMadrugada = Utc(Sp, 2026, 12, 7, 3, 0);   // 07/12/2026 é segunda
        var domingoDeMadrugada = Utc(Sp, 2026, 12, 6, 3, 0);   // 06/12/2026 é domingo

        Assert.Equal(segundaDeMadrugada,
            _calc.NextAllowedForChannel(segundaDeMadrugada, NotificationChannel.WhatsAppGroup, WindowKind.None, false, _settings, Sp));

        var noDomingo = _calc.NextAllowedForChannel(domingoDeMadrugada, NotificationChannel.WhatsAppGroup, WindowKind.None, false, _settings, Sp);
        Assert.Equal(new DateTime(2026, 12, 6, 8, 0, 0), Local(Sp, noDomingo));
    }
}
