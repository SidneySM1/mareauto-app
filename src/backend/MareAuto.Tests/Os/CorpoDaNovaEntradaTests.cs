using System.Text.Json;
using System.Text.Json.Serialization;
using MareAuto.API.Endpoints.Os;
using MareAuto.Domain.Enums;

namespace MareAuto.Tests.Os;

/// <summary>
/// O corpo de <c>POST /api/os/entrada</c> precisa ACEITAR o que o front manda — e o front manda o
/// que <c>POST /api/arquivos</c> devolveu.
///
/// Isto existe por causa de um defeito que esteve no ar desde a fundação e só apareceu quando
/// alguém criou uma entrada COM FOTO, em 13/12/2026: o upload devolve a CHAVE do arquivo no campo
/// <c>id</c> (<c>tenants/{tenant}/uploads/{ano}/{mês}/{id}.jpg</c>), o front repassa essa chave em
/// <c>arquivos[].arquivoId</c>, e o DTO declarava <c>Guid</c>. O corpo era recusado no BINDING,
/// antes de qualquer código do handler rodar — e o 400 saía sem mensagem nenhuma, então a tela
/// mostrava "Erro na requisição." no último passo, depois de a pessoa preencher tudo.
///
/// Nenhum teste pegava porque todos testavam o SERVIÇO, com objetos já construídos em C#. O que
/// quebrava era o contrato entre duas metades: upload e entrada foram escritos contra ideias
/// diferentes do que é "o id do arquivo".
///
/// Por isso o teste desserializa JSON de verdade, com as mesmas opções do servidor, em vez de
/// montar o record na mão. Trocar o tipo de volta para <c>Guid</c> deixa isto vermelho.
/// </summary>
public sealed class CorpoDaNovaEntradaTests
{
    /// <summary>As mesmas opções que o `ConfigureHttpJsonOptions` registra em `FundacaoModule`.</summary>
    private static readonly JsonSerializerOptions Opcoes = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>O corpo que o wizard monta em `montarPayload` (estado.ts), com uma foto enviada.</summary>
    private const string CorpoDoWizard = """
        {
          "veiculo": {
            "id": null, "placa": "TST1A23", "categoria": "Car", "marca": "Honda",
            "modelo": "Civic LXS 1.8", "familia": "Civic", "anoModelo": 2008, "cor": "Prata",
            "combustivel": "Flex", "fipe": null
          },
          "cliente": { "id": null, "nome": "Maria", "telefone": "5585911112222", "temWhatsApp": true },
          "queixa": "Barulho ao frear",
          "km": 150000,
          "clienteAguardando": false,
          "prioridade": "Normal",
          "arquivos": [
            { "arquivoId": "tenants/01a26cb45be879b2bd59d814a2dd858c/uploads/2026/12/01a26ff80e077b03b6a2db78d1af8134.jpg", "slot": "Front" }
          ],
          "enviarWhatsApp": true
        }
        """;

    [Fact]
    public void O_corpo_do_wizard_com_foto_e_aceito()
    {
        var corpo = JsonSerializer.Deserialize<NovaEntradaRequest>(CorpoDoWizard, Opcoes);

        Assert.NotNull(corpo);
        var arquivo = Assert.Single(corpo!.Arquivos!);

        // A chave inteira, não um pedaço dela: é com ela que o anexo encontra o arquivo no
        // armazenamento. Guardar só o nome do arquivo perderia o tenant e a pasta.
        Assert.Equal(
            "tenants/01a26cb45be879b2bd59d814a2dd858c/uploads/2026/12/01a26ff80e077b03b6a2db78d1af8134.jpg",
            arquivo.ArquivoId);
        Assert.Equal(PhotoSlot.Front, arquivo.Slot);
    }

    [Fact]
    public void A_chave_do_arquivo_tem_barras_e_nao_cabe_num_Guid()
    {
        // O coração do defeito, dito como teste: o que o upload devolve NÃO é um Guid. Se alguém
        // voltar o DTO para `Guid`, o `Deserialize` acima estoura e esta afirmação explica por quê.
        const string chave = "tenants/01a26cb45be879b2bd59d814a2dd858c/uploads/2026/12/01a26ff8.jpg";

        Assert.False(Guid.TryParse(chave, out _));
        Assert.Contains('/', chave);
    }

    [Fact]
    public void Sem_arquivos_o_corpo_continua_valido()
    {
        // A entrada sem foto sempre funcionou, e é o caminho mais comum no balcão. O conserto do
        // campo não pode ter cobrado nada dele.
        const string semFotos = """
            {
              "veiculo": { "placa": "TST1A23", "marca": "Honda", "modelo": "Civic", "categoria": "Car" },
              "cliente": { "nome": "Maria", "telefone": "5585911112222" },
              "queixa": "Barulho ao frear"
            }
            """;

        var corpo = JsonSerializer.Deserialize<NovaEntradaRequest>(semFotos, Opcoes);

        Assert.NotNull(corpo);
        Assert.Null(corpo!.Arquivos);
        Assert.Equal("Barulho ao frear", corpo.Queixa);
    }
}
