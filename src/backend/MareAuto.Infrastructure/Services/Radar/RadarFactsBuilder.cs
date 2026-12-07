using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;

namespace MareAuto.Infrastructure.Services.Radar;

/// <summary>
/// Monta o JSON de FATOS que vai no <c>role:"user"</c> do prompt (IA.md §2).
///
/// <b>Esta classe é a fronteira de LGPD do Radar</b> (IA.md §0): ao prompt vão só o PRIMEIRO NOME
/// do cliente, a PLACA PARCIAL (<c>ABC-1*23</c>), os dados técnicos do veículo e o histórico de
/// manutenção. Nunca telefone, CPF/CNPJ, e-mail, endereço nem nome completo — nada disso melhora a
/// mensagem, e tudo isso sairia da máquina da oficina para um provedor externo.
///
/// Por isso o objeto é montado CAMPO POR CAMPO, e não serializando a entidade: um
/// <c>JsonSerializer.Serialize(cliente)</c> mandaria telefone e documento no dia em que alguém
/// acrescentasse um campo em <c>Customer</c>, sem ninguém notar. Há teste de regressão para isto.
/// </summary>
public sealed class RadarFactsBuilder
{
    /// <summary>Quantos serviços já executados vão no prompt (contexto suficiente, prompt curto).</summary>
    public const int UltimosServicos = 5;

    /// <summary>Quantos itens recusados vão no prompt.</summary>
    public const int ItensRecusados = 3;

    /// <summary>Teto de serviços do catálogo oferecidos à IA para escolher.</summary>
    public const int ServicosDisponiveis = 8;

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Fatos de IA-R1 (texto da sugestão).</summary>
    public string Montar(RadarCandidato candidato, string nomeDaOficina)
    {
        var ctx = candidato.Contexto;
        var veiculo = ctx.Veiculo;

        var fatos = new JsonObject
        {
            ["oficina"] = new JsonObject { ["nome"] = nomeDaOficina },
            ["cliente"] = new JsonObject
            {
                ["primeiroNome"] = RadarFormato.PrimeiroNome(ctx.Cliente.Name),
                ["ultimaVisita"] = Dia(ctx.Cliente.LastVisitAt is { } v ? DateOnly.FromDateTime(v) : UltimaEntrega(ctx)),
                ["totalOs"] = ctx.OsEntregues.Count,
            },
            ["veiculo"] = new JsonObject
            {
                ["marca"] = veiculo.Brand,
                ["familia"] = string.IsNullOrWhiteSpace(veiculo.ModelFamily) ? veiculo.Model : veiculo.ModelFamily,
                ["versao"] = veiculo.Model,
                ["ano"] = veiculo.ModelYear,
                ["placaParcial"] = RadarFormato.PlacaParcial(veiculo.Plate),
                ["combustivel"] = veiculo.FuelType.ToString(),
                ["kmUltimoRegistro"] = veiculo.CurrentMileage,
                ["dataUltimoRegistro"] = Dia(veiculo.MileageUpdatedAt is { } m ? DateOnly.FromDateTime(m) : null),
                ["kmProjetado"] = ctx.KmProjetado,
                ["kmEhEstimado"] = ctx.KmEstimado,
                // Quanto o dono roda por semana, medido entre duas leituras reais do odômetro.
                // É o fato que transforma "a correia vence em 5.000 km" em "vence em uns 4 meses",
                // que é a frase que faz o cliente marcar. Omitido quando ninguém mediu: nulo o
                // modelo ignora, número inventado ele usaria como se fosse verdade.
                ["kmPorSemana"] = ctx.KmPorSemana,
            },
            ["sinais"] = Sinais(candidato),
            ["itensRecusadosAnteriormente"] = Recusados(ctx),
            ["ultimosServicos"] = Servicos(ctx),
            ["servicosDisponiveis"] = Catalogo(candidato),
        };

        return fatos.ToJsonString(Opcoes);
    }

    /// <summary>
    /// Fatos de IA-R2 (regenerar a mensagem no Match, IA.md §3): os mesmos fatos mais a instrução,
    /// o tom pedido e o texto atual. O prompt de SISTEMA é o mesmo de IA-R1.
    /// </summary>
    public string MontarRegeneracao(RadarCandidato candidato, string nomeDaOficina, string tom, string mensagemAtual)
    {
        var fatos = JsonNode.Parse(Montar(candidato, nomeDaOficina))!.AsObject();
        fatos["instrucao"] =
            "Reescreva apenas messagePreview com outro tom (mais curto/mais caloroso/mais direto conforme 'tom'), mantendo os fatos.";
        fatos["tom"] = tom;
        fatos["mensagemAtual"] = mensagemAtual;
        return fatos.ToJsonString(Opcoes);
    }

    private static JsonArray Sinais(RadarCandidato candidato)
    {
        var ctx = candidato.Contexto;
        var array = new JsonArray();

        foreach (var sinal in candidato.Sinais)
        {
            var plano = sinal.MaintenanceTypeId is { } tipoId
                ? ctx.Planos.FirstOrDefault(p => p.TipoId == tipoId)
                : null;

            var item = new JsonObject
            {
                ["codigo"] = sinal.Code,
                ["faixa"] = RadarFallbackTexts.Faixa(sinal.Priority),
                ["rotulo"] = sinal.Label,
                ["situacao"] = plano?.Situacao(ctx.Hoje, ctx.KmProjetado) ?? sinal.Detail,
            };

            if (sinal.SourceDate is not null || plano?.UltimoKm is not null)
                item["ultimaVez"] = new JsonObject
                {
                    ["data"] = Dia(sinal.SourceDate ?? plano?.UltimaEm),
                    ["km"] = plano?.UltimoKm,
                };
            else
                item["ultimaVez"] = null;

            if (plano is not null && (plano.IntervaloKm is not null || plano.IntervaloMeses is not null))
                item["intervalo"] = new JsonObject
                {
                    ["km"] = plano.IntervaloKm,
                    ["meses"] = plano.IntervaloMeses,
                };

            array.Add(item);
        }

        return array;
    }

    private static JsonArray Recusados(RadarVeiculoContexto ctx)
    {
        var array = new JsonArray();
        foreach (var item in ctx.ItensRecusados.OrderByDescending(i => i.Data).Take(ItensRecusados))
        {
            array.Add(new JsonObject
            {
                ["descricao"] = item.Descricao,
                ["data"] = Dia(item.Data),
                ["urgencia"] = item.Urgencia.ToString(),
            });
        }
        return array;
    }

    private static JsonArray Servicos(RadarVeiculoContexto ctx)
    {
        var array = new JsonArray();

        // O histórico técnico que interessa à IA é "o que já foi feito e quando", e isso vive nos
        // registros de manutenção (que vêm de OS, de declarado e de importação).
        foreach (var registro in ctx.Registros.OrderByDescending(r => r.RealizadoEm).Take(UltimosServicos))
        {
            var nome = ctx.Planos.FirstOrDefault(p => p.TipoId == registro.TipoId)?.Nome ?? "Serviço";
            array.Add(new JsonObject
            {
                ["data"] = Dia(registro.RealizadoEm),
                ["descricao"] = nome,
                ["km"] = registro.Km,
            });
        }

        return array;
    }

    private static JsonArray Catalogo(RadarCandidato candidato)
    {
        var array = new JsonArray();
        foreach (var servico in candidato.ServicosSugeridos.Take(ServicosDisponiveis))
        {
            array.Add(new JsonObject
            {
                ["id"] = servico.Id.ToString(),
                ["nome"] = servico.Nome,
                ["preco"] = servico.Preco,
            });
        }
        return array;
    }

    private static DateOnly? UltimaEntrega(RadarVeiculoContexto ctx) =>
        ctx.OsEntregues.Count == 0 ? null : ctx.OsEntregues.Max(o => o.EntregueEm);

    /// <summary>ISO <c>yyyy-MM-dd</c>, como o exemplo de IA.md §2.</summary>
    private static JsonNode? Dia(DateOnly? data) => data is { } d ? JsonValue.Create(d.ToString("yyyy-MM-dd")) : null;
}
