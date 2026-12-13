using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Settings;

namespace MareAuto.Tests.Configuracoes;

/// <summary>
/// Gravação das abas Oficina, Módulos, Parâmetros, Termos e Chips (API §3; CFG-01). Os dois
/// comportamentos que mais importam estão aqui: <b>nulo é "não mexer"</b> (quatro abas gravam
/// parâmetros e nenhuma pode zerar o campo da outra) e <b>desligar módulo não apaga dado</b>.
/// </summary>
public sealed class TenantSettingsServiceTests
{
    /// <summary>Chave de logo de uma oficina de verdade: `tenants/{32 hex}/logo/{arquivo}`.</summary>
    private const string ChaveDoLogo = "tenants/0199a1b2c3d47e5f8a9b0c1d2e3f4a5b/logo/x.png";

    // ───────────────────────── Leitura ─────────────────────────

    [Fact]
    public async Task Tenant_sem_linha_de_parametros_abre_com_os_padroes()
    {
        using var banco = new ConfiguracoesBanco(semLinhaDeParametros: true);
        await using var db = banco.Novo();

        var atual = await ConfiguracoesBanco.Servico(db).ObterAsync(banco.TenantId, CancellationToken.None);

        Assert.NotNull(atual);
        Assert.True(atual!.Criada);
        Assert.Equal(7, atual.Parametros.QuoteValidityDays);
        Assert.Equal(30, atual.Parametros.RadarDailyLimit);
        Assert.True(atual.Parametros.SurveyEnabled);
        Assert.False(atual.Parametros.StockEnabled);
        Assert.False(string.IsNullOrWhiteSpace(atual.Parametros.CheckInTermText));
    }

    [Fact]
    public async Task Leitura_de_tenant_inexistente_devolve_nulo()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        Assert.Null(await ConfiguracoesBanco.Servico(db).ObterAsync(Guid.CreateVersion7(), CancellationToken.None));
    }

    [Fact]
    public async Task Chips_vem_do_jsonb_e_cai_no_padrao_quando_a_coluna_esta_vazia()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var atual = (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!;
        Assert.Equal(SeedData.ChipsDeQueixaPadrao.Length, servico.LerChips(atual.Parametros).Count);

        atual.Parametros.ComplaintChipsJson = null;
        Assert.Equal(SeedData.ChipsDeQueixaPadrao.Length, servico.LerChips(atual.Parametros).Count);

        // jsonb escrito à mão no banco não pode derrubar a tela.
        atual.Parametros.ComplaintChipsJson = "{ nao e lista }";
        Assert.NotEmpty(servico.LerChips(atual.Parametros));
    }

    // ───────────────────────── Oficina ─────────────────────────

    [Fact]
    public async Task Oficina_salva_nome_fantasia_telefone_normalizado_e_endereco()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var r = await servico.SalvarOficinaAsync(banco.TenantId, new OficinaParaSalvar
        {
            Nome = "  Maré Auto Centro Automotivo  ",
            NomeFantasia = "Maré Auto",
            Cnpj = "11.222.333/0001-81",
            Telefone = "(85) 98888-7777",
            Cidade = "Fortaleza",
            Uf = "ce",
            Cep = "60000-000",
        }, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        var atual = (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!;
        Assert.Equal("Maré Auto Centro Automotivo", atual.Oficina.Name);
        Assert.Equal("Maré Auto", atual.Oficina.TradeName);
        Assert.Equal("11222333000181", atual.Oficina.Document);
        Assert.Equal("5585988887777", atual.Oficina.Phone);
        Assert.Equal("CE", atual.Oficina.State);
        Assert.Equal("60000000", atual.Oficina.ZipCode);
        Assert.Contains("nome", r.Mudancas.Keys);
    }

    [Fact]
    public async Task Oficina_recusa_cnpj_com_digito_errado()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Servico(db)
            .SalvarOficinaAsync(banco.TenantId, new OficinaParaSalvar { Cnpj = "11222333000100" }, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Equal(ConfiguracaoErro.Codigos.Validacao, r.Erro!.Code);
        Assert.True(r.Erro.Campos!.ContainsKey("cnpj"));
    }

    [Fact]
    public async Task Oficina_recusa_fuso_desconhecido_e_telefone_impossivel()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var fuso = await servico.SalvarOficinaAsync(banco.TenantId,
            new OficinaParaSalvar { Timezone = "Marte/Olympus" }, CancellationToken.None);
        Assert.False(fuso.Ok);
        Assert.True(fuso.Erro!.Campos!.ContainsKey("timezone"));

        var tel = await servico.SalvarOficinaAsync(banco.TenantId,
            new OficinaParaSalvar { Telefone = "123" }, CancellationToken.None);
        Assert.False(tel.Ok);
        Assert.True(tel.Erro!.Campos!.ContainsKey("telefone"));
    }

    [Fact]
    public async Task Oficina_com_texto_vazio_apaga_o_campo_e_nulo_nao_mexe()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        // Nulo não mexe: o telefone semeado continua.
        await servico.SalvarOficinaAsync(banco.TenantId, new OficinaParaSalvar { Cidade = "Fortaleza" }, CancellationToken.None);
        await db.SaveChangesAsync();
        Assert.Equal("5585999990000", (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!.Oficina.Phone);

        // Vazio apaga — é o jeito explícito de limpar.
        await servico.SalvarOficinaAsync(banco.TenantId, new OficinaParaSalvar { Telefone = "" }, CancellationToken.None);
        await db.SaveChangesAsync();
        Assert.Null((await servico.ObterAsync(banco.TenantId, CancellationToken.None))!.Oficina.Phone);
    }

    /// <summary>
    /// A coluna guarda a CHAVE, e não a URL que o upload devolveu — qualquer que seja o formato em
    /// que ela chegou. Com a URL gravada, o logo da oficina funcionava hoje e sumia amanhã: no disco
    /// o <c>?t=</c> vence em 1 h, e no S3 a URL inteira é pré-assinada por 1 h, sem caminho estável
    /// por baixo. Quem monta a URL de volta é <c>EnderecoDeArquivo.Estavel</c>, na leitura.
    /// </summary>
    [Theory]
    // Rota com o token de 1 h — o que está gravado hoje em produção.
    [InlineData("/api/arquivos/" + ChaveDoLogo + "?t=1765000000.AAAA", ChaveDoLogo)]
    // Rota absoluta (em staging `Storage:PublicBaseUrl` está preenchido).
    [InlineData("https://app.mareauto.local/api/arquivos/" + ChaveDoLogo, ChaveDoLogo)]
    // URL PRÉ-ASSINADA do bucket — o formato que o dia do S3 passaria a gravar.
    [InlineData("https://s3.local/amzn-ma-auto/" + ChaveDoLogo + "?X-Amz-Expires=3600&X-Amz-Signature=abc", ChaveDoLogo)]
    // Já é a chave: gravar de novo não muda nada.
    [InlineData(ChaveDoLogo, ChaveDoLogo)]
    // URL de fora passa intacta, query e tudo: é a oficina que já hospeda o logo em outro lugar.
    [InlineData("https://cdn.oficina.com.br/logo.png?v=3", "https://cdn.oficina.com.br/logo.png?v=3")]
    [InlineData("", "")]
    public void Logo_e_gravado_pela_chave_do_arquivo(string entrada, string esperado) =>
        Assert.Equal(esperado, TenantSettingsService.LogoNormalizado(entrada));

    /// <summary>
    /// Caminho de <c>/api/arquivos/</c> que o catálogo não reconhece (tenant que não é Guid, pasta
    /// inventada à mão) continua a perder só o token. Não dá para virar chave o que não tem forma de
    /// chave, e apagar o valor faria o logo de alguém desaparecer sem aviso.
    /// </summary>
    [Fact]
    public void Caminho_fora_do_catalogo_perde_apenas_o_token() =>
        Assert.Equal("/api/arquivos/tenants/abc/logo/2026/12/x.png",
            TenantSettingsService.LogoNormalizado("/api/arquivos/tenants/abc/logo/2026/12/x.png?t=1765000000.AAAA"));

    [Fact]
    public async Task Logo_enviado_no_S3_e_gravado_como_chave()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var chave = $"tenants/{banco.TenantId:N}/logo/a1b2c3d4e5f607182930414253647586.png";

        // É isto que o front devolve ao servidor: a `url` que o upload deu. No S3, pré-assinada.
        await servico.SalvarOficinaAsync(banco.TenantId,
            new OficinaParaSalvar { LogoUrl = $"https://s3.local/amzn-ma-auto/{chave}?X-Amz-Expires=3600&X-Amz-Signature=zzz" },
            CancellationToken.None);
        await db.SaveChangesAsync();

        var atual = (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!;
        Assert.Equal(chave, atual.Oficina.LogoUrl);
        Assert.DoesNotContain("X-Amz", atual.Oficina.LogoUrl!, StringComparison.Ordinal);
    }

    /// <summary>
    /// Salvar a tela SEM MEXER no logo não pode registrar mudança. O front reenvia o que recebeu — a
    /// rota estável —, e ela tem de ser reconhecida como a mesma chave que está gravada; senão toda
    /// gravação da aba Oficina entraria no ActivityLog como "logo trocado".
    /// </summary>
    [Fact]
    public async Task Reenviar_a_rota_que_o_GET_devolveu_nao_conta_como_mudanca()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var chave = $"tenants/{banco.TenantId:N}/logo/a1b2c3d4e5f607182930414253647586.png";
        await servico.SalvarOficinaAsync(banco.TenantId, new OficinaParaSalvar { LogoUrl = chave }, CancellationToken.None);
        await db.SaveChangesAsync();

        var resultado = await servico.SalvarOficinaAsync(banco.TenantId,
            new OficinaParaSalvar { LogoUrl = $"/api/arquivos/{chave}" }, CancellationToken.None);

        Assert.True(resultado.Ok);
        Assert.DoesNotContain("logoUrl", resultado.Mudancas.Keys);
    }

    [Fact]
    public async Task Oficina_de_um_tenant_nao_altera_a_do_outro()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        await servico.SalvarOficinaAsync(banco.TenantId, new OficinaParaSalvar { Nome = "Maré Nova" }, CancellationToken.None);
        await db.SaveChangesAsync();

        var outra = (await servico.ObterAsync(banco.OutroTenantId, CancellationToken.None))!;
        Assert.Equal("Outra Oficina", outra.Oficina.Name);
    }

    // ───────────────────────── Módulos ─────────────────────────

    [Fact]
    public async Task Comissao_sem_financeiro_e_recusada()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Servico(db)
            .SalvarModulosAsync(banco.TenantId, new ModulosParaSalvar { Comissao = true }, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.True(r.Erro!.Campos!.ContainsKey("comissao"));
    }

    [Fact]
    public async Task Desligar_financeiro_desliga_a_comissao_junto()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        await servico.SalvarModulosAsync(banco.TenantId,
            new ModulosParaSalvar { Financeiro = true, Comissao = true }, CancellationToken.None);
        await db.SaveChangesAsync();

        var r = await servico.SalvarModulosAsync(banco.TenantId, new ModulosParaSalvar { Financeiro = false }, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        var atual = (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!;
        Assert.False(atual.Parametros.FinanceEnabled);
        Assert.False(atual.Parametros.CommissionEnabled);
        Assert.Contains(r.Avisos, a => a.Contains("comissão", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task Desligar_estoque_com_reserva_aberta_devolve_estoque_com_reservas_e_a_lista()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        await servico.SalvarModulosAsync(banco.TenantId, new ModulosParaSalvar { Estoque = true }, CancellationToken.None);
        await db.SaveChangesAsync();
        banco.CriarPecaReservada(db, "Pastilha de freio", 3m);

        var r = await servico.SalvarModulosAsync(banco.TenantId, new ModulosParaSalvar { Estoque = false }, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.Equal("estoque_com_reservas", r.Erro!.Code);
        Assert.True(r.Erro.Conflito);
        Assert.Contains(r.Erro.Detalhes!, d => d.Contains("Pastilha de freio"));
        // A flag NÃO foi mexida: o erro é bloqueante.
        Assert.True((await servico.ObterAsync(banco.TenantId, CancellationToken.None))!.Parametros.StockEnabled);
    }

    [Fact]
    public async Task Desligar_estoque_sem_reserva_passa_e_avisa_que_nada_foi_apagado()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        await servico.SalvarModulosAsync(banco.TenantId, new ModulosParaSalvar { Estoque = true }, CancellationToken.None);
        await db.SaveChangesAsync();
        banco.CriarPecaReservada(db, "Óleo 5W30", 0m);

        var r = await servico.SalvarModulosAsync(banco.TenantId, new ModulosParaSalvar { Estoque = false }, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        Assert.False((await servico.ObterAsync(banco.TenantId, CancellationToken.None))!.Parametros.StockEnabled);
        Assert.Contains(r.Avisos, a => a.Contains("Nada foi apagado"));
        // A peça continua lá: desligar módulo esconde tela, não apaga linha.
        Assert.Single(db.Parts);
    }

    [Fact]
    public async Task Modulo_nao_enviado_nao_muda()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var r = await servico.SalvarModulosAsync(banco.TenantId, new ModulosParaSalvar { Radar = false }, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        var atual = (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!;
        Assert.False(atual.Parametros.RadarEnabled);
        Assert.True(atual.Parametros.SurveyEnabled);        // não veio no pedido
        Assert.Single(r.Mudancas);
        Assert.Contains("radar", r.Mudancas.Keys);
    }

    // ───────────────────────── Parâmetros ─────────────────────────

    [Fact]
    public async Task Parametros_gravam_so_o_que_veio_e_registram_o_antes_e_depois()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var r = await servico.SalvarParametrosAsync(banco.TenantId, new ParametrosParaSalvar
        {
            RadarDailyLimit = 50,
            DefaultHourlyRate = 150m,
            SendWindowStart = "09:00",
        }, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        var s = (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!.Parametros;
        Assert.Equal(50, s.RadarDailyLimit);
        Assert.Equal(150m, s.DefaultHourlyRate);
        Assert.Equal(new TimeOnly(9, 0), s.SendWindowStart);
        Assert.Equal(7, s.QuoteValidityDays);                 // intocado
        Assert.Equal("30 → 50", r.Mudancas["radarDailyLimit"]);
    }

    [Fact]
    public async Task Parametro_fora_da_faixa_nao_grava_nada()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var r = await servico.SalvarParametrosAsync(banco.TenantId,
            new ParametrosParaSalvar { RadarDailyLimit = 500, DefaultHourlyRate = 200m }, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.True(r.Erro!.Campos!.ContainsKey("radarDailyLimit"));
        var s = (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!.Parametros;
        Assert.Equal(30, s.RadarDailyLimit);
        Assert.Equal(120m, s.DefaultHourlyRate);              // o campo válido também não passou
    }

    [Fact]
    public async Task Zero_no_lembrete_do_orcamento_desliga_o_lembrete()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        await servico.SalvarParametrosAsync(banco.TenantId, new ParametrosParaSalvar { QuoteReminderHours = 0 }, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Null((await servico.ObterAsync(banco.TenantId, CancellationToken.None))!.Parametros.QuoteReminderHours);
    }

    [Fact]
    public async Task Fila_do_radar_muda_de_papel()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        await servico.SalvarParametrosAsync(banco.TenantId,
            new ParametrosParaSalvar { RadarDefaultQueueRole = "Sales" }, CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.Equal(UserRole.Sales, (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!.Parametros.RadarDefaultQueueRole);
    }

    [Fact]
    public async Task Salvar_sem_mexer_em_nada_nao_registra_mudanca()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        // É o que impede a auditoria de encher de linhas iguais quando alguém abre e salva a tela.
        var r = await servico.SalvarParametrosAsync(banco.TenantId,
            new ParametrosParaSalvar { RadarDailyLimit = 30, SendWindowStart = "08:00" }, CancellationToken.None);

        Assert.True(r.Ok);
        Assert.Empty(r.Mudancas);
    }

    // ───────────────────────── Termos ─────────────────────────

    [Fact]
    public async Task Termo_acima_de_oito_mil_caracteres_e_recusado()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Servico(db).SalvarTermosAsync(
            banco.TenantId, new string('a', SettingsFaixas.MaxTermo + 1), null, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.True(r.Erro!.Campos!.ContainsKey("termoCheckIn"));
    }

    [Fact]
    public async Task Termo_salvo_registra_so_o_tamanho_e_avisa_sobre_as_os_assinadas()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var r = await servico.SalvarTermosAsync(banco.TenantId, "Autorizo a {{oficina.nome}} a testar em via pública.", null,
            CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        Assert.Contains("caracteres", r.Mudancas["termoCheckIn"]);
        Assert.DoesNotContain("via pública", r.Mudancas["termoCheckIn"]);   // o texto não vai para a auditoria
        Assert.Contains(r.Avisos, a => a.Contains("assinadas"));
        Assert.StartsWith("Autorizo a {{oficina.nome}}",
            (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!.Parametros.CheckInTermText);
    }

    // ───────────────────────── Chips ─────────────────────────

    [Fact]
    public async Task Chips_sao_limpos_sem_repetir_e_sem_vazio()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var r = await servico.SalvarChipsAsync(banco.TenantId,
            [" Barulho ", "barulho", "", "   ", "Freio"], CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        var chips = servico.LerChips((await servico.ObterAsync(banco.TenantId, CancellationToken.None))!.Parametros);
        Assert.Equal(["Barulho", "Freio"], chips);
    }

    [Fact]
    public async Task Mais_de_vinte_chips_e_recusado()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var muitos = Enumerable.Range(1, SettingsFaixas.MaxChips + 1).Select(i => $"Queixa {i}").ToList();
        var r = await ConfiguracoesBanco.Servico(db).SalvarChipsAsync(banco.TenantId, muitos, CancellationToken.None);

        Assert.False(r.Ok);
        Assert.True(r.Erro!.Campos!.ContainsKey("chipsQueixa"));
    }

    [Fact]
    public async Task Chip_comprido_e_recusado()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();

        var r = await ConfiguracoesBanco.Servico(db).SalvarChipsAsync(
            banco.TenantId, [new string('x', SettingsFaixas.MaxTamanhoDoChip + 1)], CancellationToken.None);

        Assert.False(r.Ok);
        Assert.True(r.Erro!.Campos!.ContainsKey("chipsQueixa"));
    }

    [Fact]
    public async Task Lista_de_chips_vazia_limpa_todos()
    {
        using var banco = new ConfiguracoesBanco();
        await using var db = banco.Novo();
        var servico = ConfiguracoesBanco.Servico(db);

        var r = await servico.SalvarChipsAsync(banco.TenantId, [], CancellationToken.None);
        await db.SaveChangesAsync();

        Assert.True(r.Ok);
        var atual = (await servico.ObterAsync(banco.TenantId, CancellationToken.None))!;
        Assert.Equal("[]", atual.Parametros.ComplaintChipsJson);
    }
}
