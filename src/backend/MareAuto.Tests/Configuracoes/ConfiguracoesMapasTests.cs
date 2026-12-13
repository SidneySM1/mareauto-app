using MareAuto.API.Endpoints.Configuracoes;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Tests.Configuracoes;

/// <summary>
/// O contrato do <c>GET /api/configuracoes</c> (API §3) contra a entidade da fundação.
///
/// O teste de reflexão é o guarda mais útil deste módulo: o front já tipa
/// <c>TenantParametros</c> em <c>src/lib/api/types.ts</c> com os 43 campos de DOMINIO §2.2, e o
/// <c>useSettings</c> os consome para esconder campos e colunas. Um campo novo em
/// <c>TenantSettings</c> que ninguém publicasse aqui passaria pela compilação, pelo <c>tsc</c> e
/// pela revisão — e só apareceria como "a tela não mostra esse parâmetro" meses depois.
/// </summary>
public sealed class ConfiguracoesMapasTests
{
    /// <summary>
    /// Campos de <c>TenantSettings</c> que NÃO entram em <c>parametros</c>: as seis flags vão em
    /// <c>modulos</c>, os dois termos em <c>termos</c> e os chips em <c>chipsQueixa</c>.
    /// </summary>
    private static readonly HashSet<string> ForaDeParametros = new(StringComparer.Ordinal)
    {
        nameof(TenantSettings.StockEnabled),
        nameof(TenantSettings.FinanceEnabled),
        nameof(TenantSettings.CommissionEnabled),
        nameof(TenantSettings.SurveyEnabled),
        nameof(TenantSettings.RadarEnabled),
        nameof(TenantSettings.MultiBranchEnabled),
        // Níveis (NIVEIS.md): as três primeiras são flags de MÓDULO e vivem no `PUT /configuracoes/modulos`
        // como as outras seis. `TeamRankingPublic` não é parâmetro geral da oficina: é opção do módulo
        // `niveis` e tem rota própria (`PUT /api/niveis/equipe/ranking`, API §25.1) — publicá-la aqui
        // criaria dois lugares para ligar o mesmo mural.
        nameof(TenantSettings.TiersEnabled),
        nameof(TenantSettings.CustomerTiersEnabled),
        nameof(TenantSettings.TeamLevelsEnabled),
        nameof(TenantSettings.TeamRankingPublic),
        nameof(TenantSettings.DeliveryTermText),
        nameof(TenantSettings.CheckInTermText),
        nameof(TenantSettings.ComplaintChipsJson),
        nameof(TenantSettings.Id),
        nameof(TenantSettings.TenantId),
        nameof(TenantSettings.CreatedAt),
        nameof(TenantSettings.UpdatedAt),
    };

    [Fact]
    public void Todo_parametro_de_tenant_settings_e_publicado_pela_api()
    {
        var esperados = typeof(TenantSettings).GetProperties().Select(p => p.Name).Where(n => !ForaDeParametros.Contains(n)).ToList();
        var publicados = typeof(ParametrosResponse).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

        var faltando = esperados.Where(n => !publicados.Contains(n)).ToList();
        Assert.True(faltando.Count == 0,
            $"Parâmetros de TenantSettings sem campo em ParametrosResponse (e sem chegar ao front): {string.Join(", ", faltando)}");
    }

    [Fact]
    public void A_api_nao_publica_parametro_que_nao_existe_na_entidade()
    {
        var naEntidade = typeof(TenantSettings).GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);
        var sobrando = typeof(ParametrosResponse).GetProperties().Select(p => p.Name).Where(n => !naEntidade.Contains(n)).ToList();

        Assert.True(sobrando.Count == 0, $"ParametrosResponse publica campo que TenantSettings não tem: {string.Join(", ", sobrando)}");
    }

    [Fact]
    public void Todo_parametro_e_aceito_na_escrita()
    {
        // Campo que o GET devolve e o PUT não aceita é campo que a tela mostra e não deixa salvar.
        var lidos = typeof(ParametrosResponse).GetProperties().Select(p => p.Name).ToList();
        var escritos = typeof(MareAuto.Infrastructure.Services.Settings.ParametrosParaSalvar)
            .GetProperties().Select(p => p.Name).ToHashSet(StringComparer.Ordinal);

        var somenteLeitura = lidos.Where(n => !escritos.Contains(n)).ToList();
        Assert.True(somenteLeitura.Count == 0, $"Parâmetros sem campo no PUT: {string.Join(", ", somenteLeitura)}");
    }

    [Fact]
    public void Flags_de_modulo_saem_com_as_chaves_que_o_front_e_o_me_usam()
    {
        var modulos = ConfiguracoesMapas.Modulos(new TenantSettings { StockEnabled = true, FinanceEnabled = true, CommissionEnabled = true });

        Assert.True(modulos.Estoque);
        Assert.True(modulos.Financeiro);
        Assert.True(modulos.Comissao);
        Assert.True(modulos.Pesquisa);     // padrão ligado
        Assert.True(modulos.Radar);        // padrão ligado
        Assert.False(modulos.Filiais);
        // Níveis: a chave do módulo nasce desligada; os dois lados nascem LIGADOS por baixo, para
        // quem liga o módulo já ver as duas coisas sem caçar dois toggles escondidos.
        Assert.False(modulos.Niveis);
        Assert.True(modulos.NiveisCliente);
        Assert.True(modulos.NiveisEquipe);

        // As nove chaves de ModulosFlags (types.ts) e nada mais.
        Assert.Equal(9, typeof(ModulosResponse).GetProperties().Length);
    }

    [Fact]
    public void Horas_saem_em_hh_mm_e_o_papel_da_fila_como_texto()
    {
        var p = ConfiguracoesMapas.Parametros(new TenantSettings
        {
            SendWindowStart = new TimeOnly(8, 0),
            SendWindowEnd = new TimeOnly(20, 0),
            RadarBatchHour = new TimeOnly(3, 30),
            RadarDefaultQueueRole = UserRole.Sales,
        });

        Assert.Equal("08:00", p.SendWindowStart);
        Assert.Equal("20:00", p.SendWindowEnd);
        Assert.Equal("03:30", p.RadarBatchHour);
        Assert.Equal("Sales", p.RadarDefaultQueueRole);
    }

    [Fact]
    public void Oficina_sai_com_endereco_aninhado_como_o_front_espera()
    {
        var o = ConfiguracoesMapas.Oficina(new Tenant
        {
            Name = "Maré Auto",
            TradeName = "Maré",
            Slug = "mare",
            City = "Fortaleza",
            State = "CE",
            ZipCode = "60000000",
        });

        Assert.Equal("Maré Auto", o.Nome);
        Assert.Equal("Maré", o.NomeFantasia);
        Assert.Equal("mare", o.Slug);
        Assert.Equal("Fortaleza", o.Endereco.Cidade);
        Assert.Equal("CE", o.Endereco.Uf);
        Assert.Equal("60000000", o.Endereco.Cep);
    }

    /// <summary>
    /// O <c>logoUrl</c> da tela de Configurações não pode carregar assinatura nem validade: ele vai
    /// para um <c>&lt;img src&gt;</c> e, no caso do logo, para toda página pública da oficina. No
    /// banco está a CHAVE; o mapeador devolve a rota estável, que não vence.
    /// </summary>
    [Fact]
    public void Logo_sai_pela_rota_estavel_e_nao_pela_url_assinada()
    {
        const string chave = "tenants/0199a1b2c3d47e5f8a9b0c1d2e3f4a5b/logo/x.png";

        var o = ConfiguracoesMapas.Oficina(new Tenant { Name = "Maré Auto", Slug = "mare", LogoUrl = chave });

        Assert.Equal($"/api/arquivos/{chave}", o.LogoUrl);
        Assert.DoesNotContain("?", o.LogoUrl!, StringComparison.Ordinal);
    }

    /// <summary>A oficina que hospeda o logo em outro lugar continua vendo a própria URL.</summary>
    [Fact]
    public void Logo_de_fora_sai_intacto()
    {
        var o = ConfiguracoesMapas.Oficina(new Tenant
        {
            Name = "Maré Auto", Slug = "mare", LogoUrl = "https://cdn.oficina.com.br/logo.png?v=3",
        });

        Assert.Equal("https://cdn.oficina.com.br/logo.png?v=3", o.LogoUrl);
    }

    [Fact]
    public void Baia_e_horario_saem_com_rotulo_em_portugues()
    {
        var baia = ConfiguracoesMapas.Baia(new Bay { Name = "Rampa 1", Type = BayType.Lift, IsActive = true, SortOrder = 10 });
        Assert.Equal("Rampa", baia.TipoRotulo);

        var horario = ConfiguracoesMapas.Horario(new WorkingHours
        {
            DayOfWeek = 1,
            OpensAt = new TimeOnly(8, 0),
            ClosesAt = new TimeOnly(18, 0),
            BreakStart = new TimeOnly(12, 0),
            BreakEnd = new TimeOnly(13, 0),
        });
        Assert.Equal("Segunda", horario.DiaRotulo);
        Assert.Equal("08:00", horario.Abre);
        Assert.Equal(540, horario.MinutosAbertos);   // 10 h menos 1 h de almoço
    }
}
