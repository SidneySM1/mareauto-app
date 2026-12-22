using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.ServiceOrders;

namespace MareAuto.Tests.Os;

/// <summary>
/// A máquina de estados COMPLETA (DOMINIO §3, T01–T29): cada transição válida, cada papel que pode e
/// cada papel que NÃO pode, mais as pré-condições. É o teste mais importante do módulo: se esta
/// tabela andar sozinha, a OS inteira anda errado.
///
/// A abordagem é exaustiva de propósito — <see cref="TodasAsTransicoesPorPapel"/> varre o produto
/// cartesiano (transição × 8 papéis) e confere contra a tabela declarada, então nenhum papel pode ser
/// acrescentado ou removido em silêncio.
/// </summary>
public class ServiceOrderStateMachineTests
{
    private static TenantSettings Settings(bool mecanicoEnviaOrcamento = true, bool mecanicoEntrega = false) =>
        new() { MechanicCanSendQuote = mecanicoEnviaOrcamento, MechanicCanDeliver = mecanicoEntrega };

    private static ServiceOrderStateMachine.Fatos Fatos(TenantSettings? s = null) =>
        new() { Settings = s ?? Settings() };

    // ───────────────────────── a tabela em si ─────────────────────────

    [Fact]
    public void Tabela_tem_as_29_transicoes_do_documento()
    {
        // T01..T29 + T25b = 30 linhas.
        Assert.Equal(30, ServiceOrderStateMachine.Todas.Count);

        for (var n = 1; n <= 29; n++)
            Assert.NotNull(ServiceOrderStateMachine.PorCodigo($"T{n:00}"));
        Assert.NotNull(ServiceOrderStateMachine.PorCodigo("T25b"));
    }

    [Fact]
    public void Tabela_nao_tem_par_duplicado_nem_codigo_repetido()
    {
        var problemas = ServiceOrderStateMachine.Inconsistencias();
        Assert.Empty(problemas);
    }

    [Theory]
    [InlineData(ServiceOrderStatus.Contact, "T01")]
    [InlineData(ServiceOrderStatus.Scheduled, "T02")]
    [InlineData(ServiceOrderStatus.CheckedIn, "T03")]
    public void Criacao_da_os_só_nos_tres_status_previstos(ServiceOrderStatus status, string codigo)
    {
        var t = ServiceOrderStateMachine.Buscar(null, status);
        Assert.NotNull(t);
        Assert.Equal(codigo, t!.Codigo);
    }

    [Theory]
    [InlineData(ServiceOrderStatus.Approved)]
    [InlineData(ServiceOrderStatus.InProgress)]
    [InlineData(ServiceOrderStatus.Ready)]
    [InlineData(ServiceOrderStatus.Delivered)]
    [InlineData(ServiceOrderStatus.Cancelled)]
    public void Os_nunca_nasce_nesses_status(ServiceOrderStatus status) =>
        Assert.Null(ServiceOrderStateMachine.Buscar(null, status));

    /// <summary>
    /// Cada (transição × papel): a máquina responde exatamente o que a tabela declara. Pega tanto o
    /// papel que ganhou acesso sem passar pelo documento quanto o que perdeu.
    /// </summary>
    [Fact]
    public void TodasAsTransicoesPorPapel()
    {
        var settings = Settings(mecanicoEnviaOrcamento: true, mecanicoEntrega: true);

        foreach (var t in ServiceOrderStateMachine.Todas)
        {
            foreach (var papel in UserRoles.Todos)
            {
                var esperado = t.Papeis.Contains(papel) || (t.PapeisPorFlag.Contains(papel) && t.Flag!(settings));
                var alvo = t.Para ?? ServiceOrderStatus.CheckedIn;
                var obtido = ServiceOrderStateMachine.PapelPode(t, papel, settings);
                Assert.Equal(esperado, obtido);
            }

            // Papel nulo são DOIS atores diferentes, e a tabela os separa em colunas diferentes:
            // sistema (S) e cliente por link público (Pub).
            Assert.Equal(t.Sistema, ServiceOrderStateMachine.PapelPode(t, null, settings));
            Assert.Equal(t.Publico, ServiceOrderStateMachine.PapelPode(t, null, settings, atorPublico: true));
        }
    }

    /// <summary>
    /// A coluna <c>Pub</c> de DOMINIO §3 tem de valer de verdade, e não ser a mesma coisa que
    /// <c>S</c>. Antes da integração da Onda 2b nada consultava <c>Transicao.Publico</c>: com papel
    /// nulo o gate só liberava o que estava marcado <c>Sistema</c>, então a aprovação de orçamento
    /// pelo link do cliente (T15, que é pública e NÃO é de sistema) era recusada em produção com
    /// "Seu papel não pode fazer esta mudança de status". A flag era código morto, e passou batido
    /// porque nenhum caminho do próprio módulo <c>os</c> a exercita — a assinatura de entrega pelo
    /// link não aplica T26, quem conclui é a tela interna com o aceite na mão.
    /// </summary>
    [Fact]
    public void Cliente_no_link_publico_nao_e_a_mesma_coisa_que_o_sistema()
    {
        var settings = Settings();

        // Existe pelo menos uma transição pública, e ela NÃO é de sistema: é o caso que o defeito
        // escondia. Se um dia as duas colunas coincidirem em tudo, este teste avisa.
        var publicas = ServiceOrderStateMachine.Todas.Where(t => t.Publico).ToList();
        Assert.NotEmpty(publicas);
        Assert.Contains(publicas, t => !t.Sistema);

        foreach (var t in publicas)
        {
            Assert.True(ServiceOrderStateMachine.PapelPode(t, null, settings, atorPublico: true),
                $"{t.Codigo} está marcada como pública e o cliente no link deveria poder aplicá-la.");
        }

        // E o contrário: o cliente NÃO ganha as transições que são só do sistema.
        foreach (var t in ServiceOrderStateMachine.Todas.Where(t => t.Sistema && !t.Publico))
        {
            Assert.False(ServiceOrderStateMachine.PapelPode(t, null, settings, atorPublico: true),
                $"{t.Codigo} é só do sistema e não pode ser aplicada pelo cliente.");
        }

        // T15 é o caso concreto que levou ao defeito.
        Assert.True(ServiceOrderStateMachine.CanTransition(
            ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Approved, (UserRole?)null, settings, atorPublico: true));
        Assert.False(ServiceOrderStateMachine.CanTransition(
            ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Approved, (UserRole?)null, settings));
    }

    // ───────────────────────── papéis, caso a caso ─────────────────────────

    [Theory]
    [InlineData(UserRole.Owner, true)]
    [InlineData(UserRole.Manager, true)]
    [InlineData(UserRole.Receptionist, true)]
    [InlineData(UserRole.Sales, true)]
    [InlineData(UserRole.Mechanic, false)]
    [InlineData(UserRole.MechanicAssistant, false)]
    [InlineData(UserRole.Finance, false)]
    [InlineData(UserRole.Stock, false)]
    public void T01_abertura_de_contato(UserRole papel, bool pode) =>
        Assert.Equal(pode, ServiceOrderStateMachine.CanTransition(null, ServiceOrderStatus.Contact, papel, Settings()));

    [Theory]
    [InlineData(UserRole.Mechanic, true)]        // T03: mecânico pode receber o veículo
    [InlineData(UserRole.MechanicAssistant, false)]
    [InlineData(UserRole.Finance, false)]
    public void T03_nova_entrada(UserRole papel, bool pode) =>
        Assert.Equal(pode, ServiceOrderStateMachine.CanTransition(null, ServiceOrderStatus.CheckedIn, papel, Settings()));

    [Fact]
    public void T09_confirmacao_de_estimativa_é_só_do_sistema()
    {
        // Nenhum papel humano aplica T09 (quem confirma é o fluxo da entrada).
        foreach (var papel in UserRoles.Todos)
            Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Approved,
                papel, Settings()));

        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Approved,
            (UserRole?)null, Settings()));
    }

    [Fact]
    public void T11_mecanico_envia_orcamento_só_com_a_flag_ligada()
    {
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.QuoteSent,
            UserRole.Mechanic, Settings(mecanicoEnviaOrcamento: true)));

        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.QuoteSent,
            UserRole.Mechanic, Settings(mecanicoEnviaOrcamento: false)));

        // Auxiliar nunca envia orçamento, com flag ou sem (REQUISITOS §3).
        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.QuoteSent,
            UserRole.MechanicAssistant, Settings(mecanicoEnviaOrcamento: true)));
    }

    [Fact]
    public void T26_mecanico_entrega_só_com_a_flag_ligada()
    {
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Mechanic, Settings(mecanicoEntrega: true)));
        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Mechanic, Settings(mecanicoEntrega: false)));

        // Financeiro entrega sempre (recebe e libera o carro).
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Finance, Settings()));
        // Comercial não entrega.
        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Sales, Settings()));
    }

    [Fact]
    public void Cancelamento_aperta_conforme_a_os_avanca()
    {
        // Em Contato/Agendado, o balcão todo cancela.
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Contact, ServiceOrderStatus.Cancelled, UserRole.Sales, Settings()));
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Scheduled, ServiceOrderStatus.Cancelled, UserRole.Sales, Settings()));

        // Depois da entrada, Comercial sai de cena (T12/T14 = R, G, O).
        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Cancelled, UserRole.Sales, Settings()));
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Cancelled, UserRole.Receptionist, Settings()));

        // Com orçamento aprovado em diante, só gerência (T21/T24/T25b).
        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Approved, ServiceOrderStatus.Cancelled, UserRole.Receptionist, Settings()));
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Approved, ServiceOrderStatus.Cancelled, UserRole.Manager, Settings()));
        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.InProgress, ServiceOrderStatus.Cancelled, UserRole.Mechanic, Settings()));
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.WaitingParts, ServiceOrderStatus.Cancelled, UserRole.Owner, Settings()));
    }

    [Fact]
    public void T23_marcar_pronto_é_do_mecanico_e_da_gerencia_mas_nunca_do_auxiliar()
    {
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready, UserRole.Mechanic, Settings()));
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready, UserRole.Manager, Settings()));
        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready, UserRole.MechanicAssistant, Settings()));
        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready, UserRole.Receptionist, Settings()));
    }

    [Fact]
    public void Estoquista_para_e_retoma_a_os_mas_nao_cancela_nem_entrega()
    {
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Approved, ServiceOrderStatus.WaitingParts, UserRole.Stock, Settings()));
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.InProgress, ServiceOrderStatus.WaitingParts, UserRole.Stock, Settings()));
        Assert.True(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.WaitingParts, ServiceOrderStatus.InProgress, UserRole.Stock, Settings()));
        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.WaitingParts, ServiceOrderStatus.Cancelled, UserRole.Stock, Settings()));
        Assert.False(ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered, UserRole.Stock, Settings()));
    }

    [Fact]
    public void Reversoes_auditadas_são_só_da_gerencia()
    {
        foreach (var papel in UserRoles.Todos)
        {
            var esperado = papel is UserRole.Owner or UserRole.Manager;
            Assert.Equal(esperado, ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Delivered,
                ServiceOrderStatus.InProgress, papel, Settings()));
            Assert.Equal(esperado, ServiceOrderStateMachine.CanTransition(ServiceOrderStatus.Cancelled,
                ServiceOrderStatus.CheckedIn, papel, Settings()));
        }
    }

    // ───────────────────────── transições inexistentes ─────────────────────────

    [Theory]
    [InlineData(ServiceOrderStatus.Contact, ServiceOrderStatus.InProgress)]
    [InlineData(ServiceOrderStatus.Contact, ServiceOrderStatus.Ready)]
    [InlineData(ServiceOrderStatus.Contact, ServiceOrderStatus.Delivered)]
    [InlineData(ServiceOrderStatus.Scheduled, ServiceOrderStatus.QuoteSent)]
    [InlineData(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Ready)]
    [InlineData(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.Delivered)]
    [InlineData(ServiceOrderStatus.QuoteSent, ServiceOrderStatus.InProgress)]
    [InlineData(ServiceOrderStatus.Approved, ServiceOrderStatus.Ready)]
    [InlineData(ServiceOrderStatus.Approved, ServiceOrderStatus.Delivered)]
    [InlineData(ServiceOrderStatus.WaitingParts, ServiceOrderStatus.Ready)]
    [InlineData(ServiceOrderStatus.Ready, ServiceOrderStatus.QuoteSent)]
    [InlineData(ServiceOrderStatus.Delivered, ServiceOrderStatus.Delivered)]
    [InlineData(ServiceOrderStatus.Delivered, ServiceOrderStatus.Cancelled)]
    public void Transicoes_que_não_existem_no_fluxo(ServiceOrderStatus de, ServiceOrderStatus para)
    {
        Assert.Null(ServiceOrderStateMachine.Buscar(de, para));

        // Nem o Dono faz o que o fluxo não prevê.
        var r = ServiceOrderStateMachine.Avaliar(de, para, UserRole.Owner, Fatos());
        Assert.False(r.Permitida);
        Assert.False(r.SemPermissao);   // é 409, não 403
    }

    [Fact]
    public void Delivered_só_volta_para_InProgress()
    {
        Assert.NotNull(ServiceOrderStateMachine.Buscar(ServiceOrderStatus.Delivered, ServiceOrderStatus.InProgress));
        foreach (var status in Enum.GetValues<ServiceOrderStatus>().Where(s => s != ServiceOrderStatus.InProgress))
            Assert.Null(ServiceOrderStateMachine.Buscar(ServiceOrderStatus.Delivered, status));
    }

    [Fact]
    public void Cancelled_volta_para_qualquer_status_aberto_por_T29()
    {
        foreach (var status in ServiceOrderStateMachine.Abertos)
        {
            var t = ServiceOrderStateMachine.Buscar(ServiceOrderStatus.Cancelled, status);
            Assert.NotNull(t);
            Assert.Equal("T29", t!.Codigo);
        }
        Assert.Null(ServiceOrderStateMachine.Buscar(ServiceOrderStatus.Cancelled, ServiceOrderStatus.Delivered));
    }

    // ───────────────────────── pré-condições ─────────────────────────

    [Fact]
    public void T01_recusa_veiculo_com_os_aberta_e_cliente_inativo()
    {
        var comOsAberta = ServiceOrderStateMachine.Avaliar(null, ServiceOrderStatus.Contact, UserRole.Receptionist,
            Fatos() with { TemOsAbertaParaVeiculo = true });
        Assert.False(comOsAberta.Permitida);
        Assert.Contains(comOsAberta.Motivos, m => m.Contains("OS aberta"));

        var inativo = ServiceOrderStateMachine.Avaliar(null, ServiceOrderStatus.Contact, UserRole.Receptionist,
            Fatos() with { ClienteEVeiculoAtivos = false });
        Assert.False(inativo.Permitida);
    }

    [Fact]
    public void T06_exige_motivo()
    {
        var sem = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Contact, ServiceOrderStatus.Cancelled,
            UserRole.Receptionist, Fatos() with { TemMotivo = false });
        Assert.False(sem.Permitida);
        Assert.Contains(sem.Motivos, m => m.Contains("motivo"));

        var com = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Contact, ServiceOrderStatus.Cancelled,
            UserRole.Receptionist, Fatos());
        Assert.True(com.Permitida);
    }

    [Fact]
    public void T11_respeita_orcamento_vazio_check_in_e_fotos_minimas()
    {
        var vazio = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.QuoteSent,
            UserRole.Receptionist, Fatos() with { ItensNoOrcamento = 0 });
        Assert.False(vazio.Permitida);
        Assert.Contains(vazio.Motivos, m => m.Contains("vazio"));

        var exigeCheckIn = new TenantSettings { RequireFullCheckIn = true };
        var incompleto = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.QuoteSent,
            UserRole.Receptionist, Fatos(exigeCheckIn) with { CheckInCompleto = false });
        Assert.False(incompleto.Permitida);
        Assert.Contains(incompleto.Motivos, m => m.Contains("check-in"));

        var exigeFotos = new TenantSettings { RequireCheckInPhotos = true, MinCheckInPhotos = 4 };
        var poucasFotos = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.QuoteSent,
            UserRole.Receptionist, Fatos(exigeFotos) with { FotosDeCheckIn = 2 });
        Assert.False(poucasFotos.Permitida);
        Assert.Contains(poucasFotos.Motivos, m => m.Contains("fotos"));

        var ok = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.CheckedIn, ServiceOrderStatus.QuoteSent,
            UserRole.Receptionist, Fatos(exigeFotos) with { FotosDeCheckIn = 4 });
        Assert.True(ok.Permitida);
    }

    [Fact]
    public void T15_exige_item_aprovado_e_confirmacao_de_recusa_de_seguranca()
    {
        var semItem = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Approved,
            UserRole.Receptionist, Fatos() with { ItensAprovados = 0 });
        Assert.False(semItem.Permitida);

        var segurancaSemConfirmar = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Approved,
            UserRole.Receptionist, Fatos() with { ItemDeSegurancaRecusadoSemConfirmar = true });
        Assert.False(segurancaSemConfirmar.Permitida);
        Assert.Contains(segurancaSemConfirmar.Motivos, m => m.Contains("segurança"));
    }

    [Fact]
    public void T17_liberar_sem_servico_só_com_orcamento_recusado_ou_expirado()
    {
        var naoRecusado = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Ready,
            UserRole.Receptionist, Fatos() with { OrcamentoRecusadoOuExpirado = false });
        Assert.False(naoRecusado.Permitida);

        var recusado = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Ready,
            UserRole.Receptionist, Fatos());
        Assert.True(recusado.Permitida);
    }

    [Fact]
    public void T23_lista_os_itens_que_faltam_e_o_round_pendente()
    {
        var comItens = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready,
            UserRole.Mechanic, Fatos() with
            {
                ItensAprovadosEmAberto = ["Pastilhas dianteiras (a fazer)", "Fluido de freio (em andamento)"],
            });
        Assert.False(comItens.Permitida);

        // UM motivo para os dois itens, e não um por item (15/12/2026): a tela monta a frase
        // juntando os motivos E lista cada um embaixo, então um por item aparecia em dobro.
        var motivo = Assert.Single(comItens.Motivos);
        Assert.Contains("Faltam concluir 2 itens", motivo);
        Assert.Contains("Pastilhas dianteiras (a fazer)", motivo);
        Assert.Contains("Fluido de freio (em andamento)", motivo);
        Assert.Contains("aba Execução", motivo);
        // Nome de enum em inglês nunca chega à tela.
        Assert.DoesNotContain("NotStarted", motivo);

        var umItem = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready,
            UserRole.Mechanic, Fatos() with { ItensAprovadosEmAberto = ["Pastilhas dianteiras (a fazer)"] });
        Assert.Contains("Falta concluir Pastilhas dianteiras (a fazer)", Assert.Single(umItem.Motivos));

        // Mais de três: o aviso é balão, não relatório — diz QUANTOS faltam e onde resolver.
        var muitos = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready,
            UserRole.Mechanic, Fatos() with { ItensAprovadosEmAberto = ["a", "b", "c", "d", "e"] });
        var resumo = Assert.Single(muitos.Motivos);
        Assert.Contains("Faltam concluir 5 itens", resumo);
        Assert.Contains("e mais 2", resumo);
        Assert.DoesNotContain("d", resumo.Split(':')[1].Split('.')[0].Replace("e mais 2", ""));

        var comRound = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready,
            UserRole.Mechanic, Fatos() with { RoundPendenteSemDecisao = true });
        Assert.False(comRound.Permitida);

        var checklist = new TenantSettings { RequireChecklistOnReady = true };
        var semChecklist = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready,
            UserRole.Mechanic, Fatos(checklist) with { ChecklistObrigatorioCompleto = false });
        Assert.False(semChecklist.Permitida);

        var foto = new TenantSettings { RequireAfterPhotoOnReady = true };
        var semFoto = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready,
            UserRole.Mechanic, Fatos(foto) with { TemFotoDepois = false });
        Assert.False(semFoto.Permitida);

        var ok = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready,
            UserRole.Mechanic, Fatos());
        Assert.True(ok.Permitida);
    }

    [Fact]
    public void T26_exige_km_de_saida_aceite_e_pagamento()
    {
        var baseFatos = Fatos() with { KmEntrada = 100_000, KmSaida = 100_010 };

        var semKm = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Receptionist, baseFatos with { KmSaida = null });
        Assert.False(semKm.Permitida);

        var kmMenor = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Receptionist, baseFatos with { KmSaida = 99_000 });
        Assert.False(kmMenor.Permitida);

        var kmMenorConfirmado = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Receptionist, baseFatos with { KmSaida = 99_000, CorrecaoDeKmAutorizada = true });
        Assert.True(kmMenorConfirmado.Permitida);

        var semAceite = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Receptionist, baseFatos with { TemAceiteDeEntrega = false });
        Assert.False(semAceite.Permitida);
        Assert.Contains(semAceite.Motivos, m => m.Contains("aceite"));

        var semPagamento = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Receptionist, baseFatos with { PagamentoEmOrdem = false });
        Assert.False(semPagamento.Permitida);
        Assert.Contains(semPagamento.Motivos, m => m.Contains("Financeiro"));

        Assert.True(ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Receptionist, baseFatos).Permitida);
    }

    [Fact]
    public void T28_reabre_até_7_dias_e_T29_desfaz_até_24_horas()
    {
        var agora = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var f = Fatos() with { Agora = agora };

        var dentroDoPrazo = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Delivered, ServiceOrderStatus.InProgress,
            UserRole.Manager, f with { EntregueEm = agora.AddDays(-3) });
        Assert.True(dentroDoPrazo.Permitida);

        var fora = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Delivered, ServiceOrderStatus.InProgress,
            UserRole.Manager, f with { EntregueEm = agora.AddDays(-8) });
        Assert.False(fora.Permitida);
        Assert.Contains(fora.Motivos, m => m.Contains("7 dias"));

        var desfaz = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Cancelled, ServiceOrderStatus.CheckedIn,
            UserRole.Owner, f with { CanceladaEm = agora.AddHours(-2), StatusAnterior = ServiceOrderStatus.CheckedIn });
        Assert.True(desfaz.Permitida);
        Assert.Equal(ServiceOrderStatus.CheckedIn, desfaz.Alvo);

        var tarde = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Cancelled, ServiceOrderStatus.CheckedIn,
            UserRole.Owner, f with { CanceladaEm = agora.AddHours(-30), StatusAnterior = ServiceOrderStatus.CheckedIn });
        Assert.False(tarde.Permitida);
        Assert.Contains(tarde.Motivos, m => m.Contains("24 h"));
    }

    [Fact]
    public void T29_só_restaura_o_status_anterior_registrado()
    {
        var agora = DateTime.UtcNow;
        var f = Fatos() with { CanceladaEm = agora.AddHours(-1), StatusAnterior = ServiceOrderStatus.QuoteSent, Agora = agora };

        var certo = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Cancelled, ServiceOrderStatus.QuoteSent, UserRole.Owner, f);
        Assert.True(certo.Permitida);

        var errado = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Cancelled, ServiceOrderStatus.InProgress, UserRole.Owner, f);
        Assert.False(errado.Permitida);
        Assert.Contains(errado.Motivos, m => m.Contains("status anterior"));

        var semHistorico = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Cancelled, ServiceOrderStatus.QuoteSent,
            UserRole.Owner, f with { StatusAnterior = null });
        Assert.False(semHistorico.Permitida);
    }

    // ───────────────────────── eventos e botões ─────────────────────────

    [Theory]
    [InlineData("T03", "service_order.checked_in")]
    [InlineData("T19", "service_order.in_progress")]
    [InlineData("T20", "service_order.waiting_parts")]
    [InlineData("T23", "service_order.ready")]
    [InlineData("T25", "service_order.parts_received")]
    [InlineData("T26", "service_order.delivered")]
    [InlineData("T28", "service_order.reopened")]
    [InlineData("T06", "service_order.cancelled")]
    public void Transicao_declara_o_evento_que_o_catalogo_espera(string codigo, string chave)
    {
        var t = ServiceOrderStateMachine.PorCodigo(codigo);
        Assert.NotNull(t);
        Assert.Contains(chave, t!.Eventos);
        Assert.Contains(chave, t.EventosDoModulo);
    }

    [Fact]
    public void Eventos_de_outros_modulos_não_entram_em_EventosDoModulo()
    {
        var t11 = ServiceOrderStateMachine.PorCodigo("T11")!;
        Assert.Contains("quote.sent", t11.Eventos);
        Assert.Empty(t11.EventosDoModulo);

        var t26 = ServiceOrderStateMachine.PorCodigo("T26")!;
        Assert.Contains("survey.sent", t26.Eventos);
        Assert.DoesNotContain("survey.sent", t26.EventosDoModulo);
        Assert.Single(t26.EventosDoModulo);
    }

    [Fact]
    public void TransicoesPermitidas_entrega_só_o_que_o_papel_alcança()
    {
        var doMecanico = ServiceOrderStateMachine.TransicoesPermitidas(ServiceOrderStatus.InProgress, UserRole.Mechanic, Settings());
        Assert.Contains(ServiceOrderStatus.Ready, doMecanico);
        Assert.Contains(ServiceOrderStatus.WaitingParts, doMecanico);
        Assert.DoesNotContain(ServiceOrderStatus.Cancelled, doMecanico);

        var daGerencia = ServiceOrderStateMachine.TransicoesPermitidas(ServiceOrderStatus.InProgress, UserRole.Manager, Settings());
        Assert.Contains(ServiceOrderStatus.Cancelled, daGerencia);

        var doFinanceiro = ServiceOrderStateMachine.TransicoesPermitidas(ServiceOrderStatus.Ready, UserRole.Finance, Settings());
        Assert.Equal([ServiceOrderStatus.Delivered], doFinanceiro);

        // Em Cancelado, o alvo de T29 é o status anterior — sem ele, nada é oferecido.
        var semAnterior = ServiceOrderStateMachine.TransicoesPermitidas(ServiceOrderStatus.Cancelled, UserRole.Owner, Settings());
        Assert.Empty(semAnterior);
        var comAnterior = ServiceOrderStateMachine.TransicoesPermitidas(ServiceOrderStatus.Cancelled, UserRole.Owner,
            Settings(), ServiceOrderStatus.Approved);
        Assert.Equal([ServiceOrderStatus.Approved], comAnterior);
    }

    [Fact]
    public void Status_abertos_fechados_e_patio_batem_com_o_documento()
    {
        Assert.Equal(9, ServiceOrderStateMachine.Abertos.Count);
        Assert.Equal(2, ServiceOrderStateMachine.Finais.Count);
        Assert.Equal(7, ServiceOrderStateMachine.NoPatio.Count);
        Assert.DoesNotContain(ServiceOrderStatus.Contact, ServiceOrderStateMachine.NoPatio);
        Assert.DoesNotContain(ServiceOrderStatus.Scheduled, ServiceOrderStateMachine.NoPatio);
        Assert.True(ServiceOrderStateMachine.EhFinal(ServiceOrderStatus.Delivered));
        Assert.True(ServiceOrderStateMachine.EhFinal(ServiceOrderStatus.Cancelled));
        Assert.False(ServiceOrderStateMachine.EhFinal(ServiceOrderStatus.Ready));
    }

    [Fact]
    public void Papel_sem_direito_devolve_sem_permissao_e_nao_conflito()
    {
        var r = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.InProgress, ServiceOrderStatus.Cancelled,
            UserRole.Mechanic, Fatos());
        Assert.False(r.Permitida);
        Assert.True(r.SemPermissao);

        // Com flag desligada, o motivo é a flag — e a mensagem da API muda por causa disso.
        var comFlag = ServiceOrderStateMachine.Avaliar(ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered,
            UserRole.Mechanic, Fatos(Settings(mecanicoEntrega: false)));
        Assert.True(comFlag.SemPermissao);
        Assert.Equal(nameof(TenantSettings.MechanicCanDeliver), comFlag.FlagFaltante);
    }
}
