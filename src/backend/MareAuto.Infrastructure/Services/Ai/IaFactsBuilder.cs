using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.Json.Serialization;
using MareAuto.Infrastructure.Services.Radar;

namespace MareAuto.Infrastructure.Services.Ai;

/// <summary>
/// Monta o JSON que vai no <c>role:"user"</c> dos três usos de IA da OS: IA-01 (queixa →
/// diagnóstico, IA.md §4), IA-02 (sugestão de itens, §5) e IA-03 (redigir mensagem, §6).
///
/// <b>Esta classe é a fronteira de LGPD destes três usos</b> (IA.md §0): ao prompt vão só o PRIMEIRO
/// NOME do cliente, a PLACA PARCIAL (<c>ABC-1*23</c>), os dados técnicos do veículo e o histórico de
/// manutenção. Nunca telefone, CPF/CNPJ, e-mail, endereço nem nome completo — nada disso melhora a
/// resposta, e tudo isso sairia da máquina da oficina para um provedor externo.
///
/// Por isso o objeto é montado CAMPO POR CAMPO, e não serializando a entidade: um
/// <c>JsonSerializer.Serialize(cliente)</c> mandaria telefone e documento no dia em que alguém
/// acrescentasse um campo em <c>Customer</c>, sem ninguém notar. Há teste de regressão para isto
/// (<c>MareAuto.Tests/Ia/IaFactsBuilderTests.cs</c>), com um cliente fictício que tem TODO dado
/// pessoal preenchido.
///
/// A mascaração da placa e o primeiro nome vêm de <see cref="RadarFormato"/> de propósito: é a MESMA
/// função que o Radar usa. Duas implementações de "esconder a placa" é uma a mais do que se pode
/// manter correta.
/// </summary>
public sealed class IaFactsBuilder
{
    // DINHEIRO NÃO VAI AO PROMPT destes três usos. Em IA-02 porque a IA não informa preço (IA.md §5:
    // o preço sai do catálogo). Em IA-03 porque a mensagem é validada sem "R$" e sem centavos — se o
    // total fosse no contexto, o modelo o citaria e a mensagem cairia no fallback TODA VEZ. Quem quer
    // mandar valor digita na prévia, que é editável.

    private static readonly JsonSerializerOptions Opcoes = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    // ───────────────────────── IA-01 ─────────────────────────

    /// <summary>
    /// Fatos de IA-01 (IA.md §4): <c>{ queixa, veiculo{marca,familia,ano,km,combustivel,cambio},
    /// dtc[], historicoResumido[{data,descricao}] }</c>.
    ///
    /// O cliente NÃO entra aqui: o diagnóstico é técnico e nem o primeiro nome muda a resposta.
    /// Menos dado no prompt, menos coisa para vazar.
    /// </summary>
    public string MontarDiagnostico(IaContextoDaOs ctx, string queixa)
    {
        var fatos = new JsonObject
        {
            ["queixa"] = queixa.Trim(),
            ["veiculo"] = Veiculo(ctx, comPlacaParcial: false),
            ["dtc"] = Dtc(ctx),
            ["historicoResumido"] = Historico(ctx),
        };

        return fatos.ToJsonString(Opcoes);
    }

    // ───────────────────────── IA-02 ─────────────────────────

    /// <summary>
    /// Fatos de IA-02 (IA.md §5): <c>{ queixa, diagnostico, diagnosticoJson?, dtc[], veiculo{...},
    /// catalogo{ servicos[{id,nome,categoria}], pecas[{id,nome,aplicacao}] } }</c>.
    ///
    /// O catálogo vai com os ids REAIS porque é assim que a IA devolve <c>catalogoId</c> e o preço sai
    /// do catálogo — e é por isso que a resposta é validada contra esta mesma lista: id que não
    /// estava aqui viraria item fantasma no orçamento do cliente.
    /// </summary>
    public string MontarOrcamento(IaContextoDaOs ctx, IaCatalogo catalogo)
    {
        var fatos = new JsonObject
        {
            ["queixa"] = ctx.Os.CustomerComplaint,
            ["diagnostico"] = string.IsNullOrWhiteSpace(ctx.Os.Diagnosis) ? null : ctx.Os.Diagnosis,
            ["diagnosticoJson"] = ComoJson(ctx.Os.DiagnosisJson),
            ["dtc"] = Dtc(ctx),
            ["veiculo"] = Veiculo(ctx, comPlacaParcial: false),
            ["historicoResumido"] = Historico(ctx),
            ["catalogo"] = new JsonObject
            {
                ["servicos"] = Itens(catalogo.Servicos, "categoria"),
                ["pecas"] = Itens(catalogo.Pecas, "aplicacao"),
            },
        };

        return fatos.ToJsonString(Opcoes);
    }

    // ───────────────────────── IA-03 ─────────────────────────

    /// <summary>
    /// Fatos de IA-03 (IA.md §6): <c>{ objetivo, instrucaoLivre?, contexto{ oficina, cliente,
    /// os{numero,status,previsao}, veiculo{...}, itens[] } }</c>.
    ///
    /// <b>Sem valor e sem forma de pagamento</b> — ver o comentário no topo da classe. O prazo vai
    /// porque o prompt de sistema proíbe prometer prazo que não esteja no contexto: sem a data, o
    /// objetivo "avisar atraso" não teria o que dizer.
    /// </summary>
    public string MontarMensagem(IaContextoDaOs ctx, string objetivo, string? instrucaoLivre)
    {
        var fatos = new JsonObject
        {
            ["objetivo"] = objetivo,
            ["instrucaoLivre"] = string.IsNullOrWhiteSpace(instrucaoLivre) ? null : instrucaoLivre.Trim(),
            ["contexto"] = new JsonObject
            {
                ["oficina"] = new JsonObject { ["nome"] = ctx.NomeDaOficina },
                ["cliente"] = new JsonObject { ["primeiroNome"] = PrimeiroNome(ctx) },
                ["os"] = new JsonObject
                {
                    ["numero"] = ctx.Os.Number,
                    ["status"] = IaTermos.StatusDaOs(ctx.Os.Status),
                    ["previsao"] = Dia(ctx.Os.PromisedAt),
                },
                ["veiculo"] = Veiculo(ctx, comPlacaParcial: true),
                ["itens"] = ItensDoOrcamento(ctx),
            },
        };

        return fatos.ToJsonString(Opcoes);
    }

    // ───────────────────────── Blocos compartilhados ─────────────────────────

    /// <summary>Primeiro nome do cliente ("você" quando não há nome) — nunca o nome completo.</summary>
    public static string PrimeiroNome(IaContextoDaOs ctx) => RadarFormato.PrimeiroNome(ctx.Cliente?.Name);

    /// <summary>
    /// Dados técnicos do veículo com as chaves de IA.md §4 (<c>marca, familia, ano, km, combustivel,
    /// cambio</c>). A placa só entra como PARCIAL, e só onde serve (a mensagem ao cliente, quando ele
    /// tem dois carros do mesmo modelo).
    /// </summary>
    private static JsonObject Veiculo(IaContextoDaOs ctx, bool comPlacaParcial)
    {
        var v = ctx.Veiculo;
        var bloco = new JsonObject
        {
            ["marca"] = v?.Brand,
            ["familia"] = v is null ? null : (string.IsNullOrWhiteSpace(v.ModelFamily) ? v.Model : v.ModelFamily),
            ["versao"] = v?.Model,
            ["ano"] = v?.ModelYear,
            ["km"] = Km(ctx),
            ["combustivel"] = v?.FuelType.ToString(),
            ["cambio"] = v?.Transmission?.ToString(),
        };

        if (comPlacaParcial && v is not null) bloco["placaParcial"] = RadarFormato.PlacaParcial(v.Plate);
        return bloco;
    }

    /// <summary>Km de referência: o de entrada da OS (medido no check-in) ou o último do veículo.</summary>
    private static int? Km(IaContextoDaOs ctx) =>
        ctx.Os.MileageIn is { } entrada && entrada > 0 ? entrada
        : ctx.Veiculo is { CurrentMileage: > 0 } v ? v.CurrentMileage
        : null;

    private static JsonArray Dtc(IaContextoDaOs ctx)
    {
        var array = new JsonArray();
        foreach (var codigo in ctx.Os.DtcCodes ?? [])
            if (!string.IsNullOrWhiteSpace(codigo)) array.Add(codigo.Trim());
        return array;
    }

    private static JsonArray Historico(IaContextoDaOs ctx)
    {
        var array = new JsonArray();
        foreach (var item in ctx.Historico)
            array.Add(new JsonObject
            {
                ["data"] = item.Data.ToString("yyyy-MM-dd"),
                ["descricao"] = item.Descricao,
                ["km"] = item.Km,
            });
        return array;
    }

    private static JsonArray ItensDoOrcamento(IaContextoDaOs ctx)
    {
        var array = new JsonArray();
        foreach (var item in ctx.ItensDoOrcamento)
            array.Add(new JsonObject
            {
                ["descricao"] = item.Descricao,
                ["urgencia"] = IaTermos.UrgenciaDoItem(item.Urgencia),
                ["situacao"] = IaTermos.SituacaoDoItem(item.Aprovacao),
            });
        return array;
    }

    private static JsonArray Itens(IReadOnlyList<IaItemDeCatalogo> itens, string chaveDaCategoria)
    {
        var array = new JsonArray();
        foreach (var item in itens)
            array.Add(new JsonObject
            {
                ["id"] = item.Id.ToString(),
                ["nome"] = item.Nome,
                [chaveDaCategoria] = string.IsNullOrWhiteSpace(item.Categoria) ? null : item.Categoria,
                // Preço FICA DE FORA: IA.md §5 manda a IA não informar preço, e o que ela não recebe
                // ela não repete.
            });
        return array;
    }

    /// <summary>ISO <c>yyyy-MM-dd</c> (prazo prometido; hora não muda a mensagem).</summary>
    private static JsonNode? Dia(DateTime? data) =>
        data is { } d ? JsonValue.Create(d.ToString("yyyy-MM-dd")) : null;

    /// <summary>
    /// JSON guardado em coluna <c>jsonb</c> (o diagnóstico da IA-01) entra como objeto, não como
    /// string escapada: o modelo lê a estrutura, e um texto que não seja JSON é simplesmente omitido.
    /// </summary>
    private static JsonNode? ComoJson(string? json)
    {
        if (string.IsNullOrWhiteSpace(json)) return null;
        try { return JsonNode.Parse(json); }
        catch (JsonException) { return null; }
    }
}
