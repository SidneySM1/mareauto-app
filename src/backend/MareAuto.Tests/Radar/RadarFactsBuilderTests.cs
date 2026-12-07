using System.Text.Json;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Radar;

namespace MareAuto.Tests.Radar;

/// <summary>
/// O prompt que sai da oficina (IA.md §0 e §2; IA.md §10, último item).
///
/// <b>Este é um teste de REGRESSÃO DE LGPD.</b> O cliente fictício tem telefone, CPF, e-mail,
/// endereço e nome completo preenchidos; nenhum deles pode aparecer no JSON de fatos. Se alguém
/// trocar a montagem campo-por-campo por um <c>JsonSerializer.Serialize(cliente)</c> — que é a
/// mudança "inofensiva" que acontece quando o arquivo é editado às pressas —, este teste fica
/// vermelho antes de o dado sair da máquina da oficina.
/// </summary>
public class RadarFactsBuilderTests
{
    private const string Telefone = "5585988887777";
    private const string Documento = "39053344705";
    private const string Email = "sidney@exemplo.com.br";
    private const string Rua = "Rua das Palmeiras";
    private const string NomeCompleto = "Sidney Mota de Albuquerque";

    private static readonly DateOnly Hoje = new(2026, 12, 7);
    private readonly RadarFactsBuilder _fatos = new();

    [Fact]
    public void Prompt_nao_leva_telefone_documento_email_endereco_nem_nome_completo()
    {
        var json = _fatos.Montar(Candidato(), "Maré Auto");

        Assert.DoesNotContain(Telefone, json);
        Assert.DoesNotContain(Documento, json);
        Assert.DoesNotContain(Email, json);
        Assert.DoesNotContain(Rua, json);
        Assert.DoesNotContain(NomeCompleto, json);
        Assert.DoesNotContain("Albuquerque", json);
    }

    [Fact]
    public void Prompt_leva_so_o_primeiro_nome_e_a_placa_parcial()
    {
        var json = _fatos.Montar(Candidato(), "Maré Auto");
        using var doc = JsonDocument.Parse(json);

        Assert.Equal("Sidney", doc.RootElement.GetProperty("cliente").GetProperty("primeiroNome").GetString());
        Assert.Equal("ABC-1*23", doc.RootElement.GetProperty("veiculo").GetProperty("placaParcial").GetString());
        Assert.DoesNotContain("ABC1D23", json);
    }

    [Fact]
    public void Placa_parcial_esconde_o_meio_da_placa()
    {
        Assert.Equal("ABC-1*23", RadarFormato.PlacaParcial("ABC1D23"));
        Assert.Equal("ABC-1*23", RadarFormato.PlacaParcial("ABC-1D23"));
        Assert.Null(RadarFormato.PlacaParcial(null));
    }

    [Fact]
    public void Prompt_tem_a_estrutura_de_IA_md_2()
    {
        var json = _fatos.Montar(Candidato(), "Maré Auto");
        using var doc = JsonDocument.Parse(json);
        var raiz = doc.RootElement;

        foreach (var chave in new[] { "oficina", "cliente", "veiculo", "sinais", "itensRecusadosAnteriormente", "ultimosServicos", "servicosDisponiveis" })
            Assert.True(raiz.TryGetProperty(chave, out _), $"falta a chave {chave} no JSON de fatos");

        var sinal = raiz.GetProperty("sinais")[0];
        Assert.Equal("oil_overdue", sinal.GetProperty("codigo").GetString());
        Assert.Equal("Alta", sinal.GetProperty("faixa").GetString());
        Assert.False(string.IsNullOrWhiteSpace(sinal.GetProperty("rotulo").GetString()));
        Assert.True(sinal.TryGetProperty("ultimaVez", out _));
        Assert.True(sinal.TryGetProperty("intervalo", out _));
    }

    [Fact]
    public void Prompt_leva_o_catalogo_para_a_ia_escolher_os_ids()
    {
        var candidato = Candidato();
        var json = _fatos.Montar(candidato, "Maré Auto");
        using var doc = JsonDocument.Parse(json);

        var disponiveis = doc.RootElement.GetProperty("servicosDisponiveis");
        Assert.Equal(1, disponiveis.GetArrayLength());
        Assert.Equal(candidato.ServicosSugeridos[0].Id.ToString(), disponiveis[0].GetProperty("id").GetString());
    }

    [Fact]
    public void Regeneracao_acrescenta_instrucao_tom_e_mensagem_atual()
    {
        var json = _fatos.MontarRegeneracao(Candidato(), "Maré Auto", "curto", "Oi Sidney, tudo bem?");
        using var doc = JsonDocument.Parse(json);

        Assert.Contains("Reescreva apenas messagePreview", doc.RootElement.GetProperty("instrucao").GetString());
        Assert.Equal("curto", doc.RootElement.GetProperty("tom").GetString());
        Assert.Equal("Oi Sidney, tudo bem?", doc.RootElement.GetProperty("mensagemAtual").GetString());
        // E continua sem dado pessoal.
        Assert.DoesNotContain(Telefone, json);
    }

    [Fact]
    public void Km_projetado_vai_marcado_como_estimado()
    {
        var json = _fatos.Montar(Candidato(), "Maré Auto");
        using var doc = JsonDocument.Parse(json);
        var veiculo = doc.RootElement.GetProperty("veiculo");

        Assert.Equal(148_200, veiculo.GetProperty("kmProjetado").GetInt32());
        Assert.True(veiculo.GetProperty("kmEhEstimado").GetBoolean());
    }

    [Fact]
    public void Km_por_semana_vai_no_prompt_so_quando_alguem_mediu()
    {
        // Duas leituras reais do odômetro: 42,857 km/dia → "uns 300 por semana", que é a frase
        // que transforma "vence em 5.000 km" em prazo, e é o que faz o cliente marcar.
        using var medido = JsonDocument.Parse(_fatos.Montar(Candidato(42.857m, mediaEstimada: false), "Maré Auto"));
        Assert.Equal(300, medido.RootElement.GetProperty("veiculo").GetProperty("kmPorSemana").GetInt32());

        // Sem leitura suficiente o campo vai NULO em vez de levar o padrão do tenant: um nulo o
        // modelo ignora, um número ele usa como se fosse medido.
        using var estimado = JsonDocument.Parse(_fatos.Montar(Candidato(42.857m), "Maré Auto"));
        Assert.Equal(JsonValueKind.Null, estimado.RootElement.GetProperty("veiculo").GetProperty("kmPorSemana").ValueKind);
    }

    private static RadarCandidato Candidato(decimal mediaDiariaKm = 0, bool mediaEstimada = true)
    {
        var tipoId = Guid.CreateVersion7();

        var veiculo = new Vehicle
        {
            Id = Guid.CreateVersion7(),
            CustomerId = Guid.CreateVersion7(),
            Brand = "Honda",
            Model = "Civic Sed. LXL 1.8 Flex",
            ModelFamily = "Civic",
            ModelYear = 2008,
            FuelType = FuelType.Flex,
            CurrentMileage = 146_900,
            MileageUpdatedAt = Hoje.AddDays(-30).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
            Plate = "ABC1D23",
            PlateFormat = PlateFormat.Mercosul,
            Status = VehicleStatus.Active,
        };

        // Cliente com TODO dado pessoal preenchido: é o que dá valor ao teste.
        var cliente = new Customer
        {
            Id = veiculo.CustomerId,
            Name = NomeCompleto,
            Phone = Telefone,
            Phone2 = "558533334444",
            Document = Documento,
            Email = Email,
            Street = Rua,
            Number = "150",
            District = "Centro",
            City = "Fortaleza",
            State = "CE",
            ZipCode = "60000000",
            PhoneIsWhatsApp = true,
            WhatsAppMarketingAllowed = true,
            IsActive = true,
            LastVisitAt = Hoje.AddMonths(-9).ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
        };

        var plano = new RadarPlanoDoVeiculo(Guid.CreateVersion7(), tipoId, MaintenanceTypeCodes.OilChange,
            "Troca de óleo e filtro", MaintenanceCriticality.Engine, PlanStatus.Overdue,
            Hoje.AddMonths(-13), 137_800, 147_800, Hoje.AddMonths(-1), 10_000, 12);

        var recusado = new RadarItemRecusado(Guid.CreateVersion7(), tipoId, "Pastilhas dianteiras",
            Urgency.Safety, ApprovalStatus.Rejected, Guid.CreateVersion7(), 1180, Hoje.AddMonths(-9), null);

        var registro = new RadarRegistroDeManutencao(tipoId, Hoje.AddMonths(-13), 137_800);

        var ctx = new RadarVeiculoContexto(veiculo, cliente, Hoje, 148_200, KmEstimado: true,
            [plano], [], [recusado], [], [registro],
            [new RadarOsEntregue(Guid.CreateVersion7(), 1180, Hoje.AddMonths(-9), 137_800)],
            Hoje.AddMonths(-9), null, false, false, 0,
            new HashSet<string>(StringComparer.Ordinal), new TenantSettings(), mediaDiariaKm, mediaEstimada);

        var sinal = new RadarSignal(RadarSignalCodes.OilOverdue, RadarPriority.High, "Último óleo há 13 meses",
            "137.800 km em 20/11/2025", nameof(MaintenancePlan), plano.PlanoId, Hoje.AddMonths(-13), tipoId,
            "Troca de óleo e filtro");

        var servico = new RadarServicoSugerido(Guid.CreateVersion7(), "Troca de óleo e filtro", 189.9m, tipoId);

        return new RadarCandidato(ctx, [sinal],
            new RadarPontuacao(350, RadarPriority.High, 300, 0, 30, 10, 0, 10, 0, null, []), [servico]);
    }
}
