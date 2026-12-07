using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Domain.Events;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.Radar;
using MareAuto.Tests.Radar;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.EfeitosDeNivel;

/// <summary>
/// "Peso no Radar" e modelo de mensagem do nível (NIVEIS §1.4).
///
/// O peso entra na PONTUAÇÃO, e é de lá que ele "sobe a sugestão na fila": a seleção do lote é
/// amostragem ponderada por <c>score^1,5</c> (DOMINIO §5.4) e as Críticas saem ordenadas por score.
/// O embaralhamento do deck para as não-Críticas é por usuário e por dia, de propósito (duas pessoas
/// não trabalham a mesma ponta da lista), e NÃO foi mexido — está no relatório.
/// </summary>
public class RadarComNivelTests
{
    private static readonly DateOnly Hoje = DateOnly.FromDateTime(RadarBanco.AgoraUtc);

    /// <summary>Contexto mínimo para pontuar sem banco (mesma forma dos testes do <c>RadarScorer</c>).</summary>
    private static RadarVeiculoContexto Contexto()
    {
        var veiculo = new Vehicle
        {
            Id = Guid.CreateVersion7(),
            CustomerId = Guid.CreateVersion7(),
            Brand = "Honda",
            ModelFamily = "Civic",
            ModelYear = 2008,
            CurrentMileage = 100_000,
            Status = VehicleStatus.Active,
        };
        var cliente = new Customer { Id = veiculo.CustomerId, Name = "Cliente", Phone = "5585988887777", IsActive = true };

        return new RadarVeiculoContexto(veiculo, cliente, Hoje, 100_000, false, [], [], [], [], [], [],
            null, null, false, false, 0, new HashSet<string>(StringComparer.Ordinal), new TenantSettings());
    }

    [Fact]
    public void Pontuacao_sem_peso_de_nivel_e_a_de_hoje()
    {
        var pontuador = new RadarScorer();
        var ctx = Contexto();
        var sinais = new List<RadarSignal> { new("oleo_vencido", RadarPriority.High, "Óleo vencido") };

        var semNivel = pontuador.Pontuar(ctx, sinais, 0m, Guid.Empty);
        var comZero = pontuador.Pontuar(ctx, sinais, 0m, Guid.Empty, 0);

        Assert.Equal(semNivel.Total, comZero.Total);
        Assert.Equal(0, semNivel.PesoDoNivel);
    }

    [Fact]
    public void Peso_do_nivel_soma_na_pontuacao_e_tem_teto()
    {
        var pontuador = new RadarScorer();
        var ctx = Contexto();
        var sinais = new List<RadarSignal> { new("oleo_vencido", RadarPriority.High, "Óleo vencido") };

        var sem = pontuador.Pontuar(ctx, sinais, 0m, Guid.Empty);
        var com = pontuador.Pontuar(ctx, sinais, 0m, Guid.Empty, 10);
        var absurdo = pontuador.Pontuar(ctx, sinais, 0m, Guid.Empty, 10_000);

        Assert.Equal(sem.Total + 10, com.Total);
        Assert.Equal(10, com.PesoDoNivel);
        // Teto: peso gravado torto não pode passar por cima de uma faixa inteira (o degrau é 100).
        Assert.Equal(RadarScorer.MaximoPesoDoNivel, absurdo.PesoDoNivel);
    }

    [Fact]
    public async Task Lote_com_modulo_desligado_nao_da_peso_a_ninguem()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        using (var semTenant = banco.NovoSemTenant())
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);

        var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);
        Assert.Equal(1, lote.Geradas);

        var log = await db.ActivityLogs.AsNoTracking().FirstAsync(a => a.Action == "radar.lote_gerado");
        Assert.Contains("\"comPesoDeNivel\":0", log.ChangesJson);
    }

    [Fact]
    public async Task Peso_do_nivel_sobe_a_pontuacao_em_exatamente_o_peso_do_degrau()
    {
        using var banco = new RadarBanco();

        // A parcela aleatória é estável por (lote, veículo) e o lote muda entre as duas rodadas, então
        // ela é DESCONTADA dos dois lados. O resto da conta é idêntico: o único delta é o nível.
        int semNivel;
        using (var db = banco.Novo())
        {
            var s = banco.Montar(db);
            banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
            await db.SaveChangesAsync();

            using (var semTenant = banco.NovoSemTenant())
                await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);

            var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);
            var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();
            semNivel = sugestao.Score - RadarScorer.Aleatorio(lote.BatchId, sugestao.VehicleId);

            // Fila limpa: com sugestão viva o veículo é excluído do lote seguinte (DOMINIO §5.1).
            db.RadarSuggestions.RemoveRange(db.RadarSuggestions);
            await db.SaveChangesAsync();
        }

        using (var db = banco.Novo())
        {
            var s = banco.Montar(db);

            using (var semTenant = banco.NovoSemTenant())
            {
                await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
                await NiveisDeTeste.ClassificarAsync(semTenant, banco.TenantId, banco.ClienteId,
                    NiveisClienteSeedDefaults.NomeOuro);
            }

            var lote = await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);
            var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();
            var comNivel = sugestao.Score - RadarScorer.Aleatorio(lote.BatchId, sugestao.VehicleId);

            // 10 é o "Peso no Radar" padrão do degrau Ouro (NIVEIS §1.3).
            Assert.Equal(semNivel + 10, comNivel);

            var log = await db.ActivityLogs.AsNoTracking()
                .OrderByDescending(a => a.At).FirstAsync(a => a.Action == "radar.lote_gerado");
            Assert.Contains("\"comPesoDeNivel\":1", log.ChangesJson);
        }
    }

    [Fact]
    public async Task Modelo_de_mensagem_do_nivel_vem_primeiro_na_previa_do_match()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        const string chave = "radar.matched.ouro";

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.AjustarBeneficiosAsync(semTenant, banco.TenantId,
                NiveisClienteSeedDefaults.NomeOuro,
                new BeneficiosDeNivel { DescontoPercentual = 10m, PesoRadar = 10, ModeloDeMensagemRadar = chave });
            await NiveisDeTeste.ClassificarAsync(semTenant, banco.TenantId, banco.ClienteId,
                NiveisClienteSeedDefaults.NomeOuro);

            semTenant.MessageTemplates.Add(Modelo(banco.TenantId, RadarEventKeys.Matched, "Modelo genérico", true));
            semTenant.MessageTemplates.Add(Modelo(banco.TenantId, chave, "Texto exclusivo do Ouro", false));
            await semTenant.SaveChangesAsync();
        }

        await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);
        var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();

        var previa = await s.Match.PreviaAsync(banco.TenantId, sugestao.Id, default);

        Assert.NotNull(previa);
        Assert.Equal(2, previa!.Modelos.Count);
        Assert.Equal("Texto exclusivo do Ouro", previa.Modelos[0].Corpo);
        Assert.Contains("Cliente Ouro", previa.Modelos[0].Nome);
    }

    [Fact]
    public async Task Sem_modelo_no_nivel_a_lista_de_modelos_e_a_de_hoje()
    {
        using var banco = new RadarBanco();
        await using var db = banco.Novo();
        var s = banco.Montar(db);

        banco.Plano(db, MaintenanceTypeCodes.OilChange, PlanStatus.Overdue);
        await db.SaveChangesAsync();

        using (var semTenant = banco.NovoSemTenant())
        {
            await NiveisDeTeste.ProvisionarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.LigarAsync(semTenant, banco.TenantId);
            await NiveisDeTeste.ClassificarAsync(semTenant, banco.TenantId, banco.ClienteId,
                NiveisClienteSeedDefaults.NomeOuro);

            semTenant.MessageTemplates.Add(Modelo(banco.TenantId, RadarEventKeys.Matched, "Modelo genérico", true));
            await semTenant.SaveChangesAsync();
        }

        await s.Gerador.GerarAsync(banco.TenantId, 30, usarIa: false, ct: default);
        var sugestao = await db.RadarSuggestions.AsNoTracking().SingleAsync();

        var previa = await s.Match.PreviaAsync(banco.TenantId, sugestao.Id, default);

        var modelo = Assert.Single(previa!.Modelos);
        Assert.Equal("Modelo padrão", modelo.Nome);
    }

    private static MessageTemplate Modelo(Guid tenantId, string chave, string corpo, bool doSistema) => new()
    {
        TenantId = tenantId,
        EventKey = chave,
        Channel = TemplateChannel.WhatsApp,
        Audience = Audience.Customer,
        Body = corpo,
        IsSystemDefault = doSistema,
    };
}
