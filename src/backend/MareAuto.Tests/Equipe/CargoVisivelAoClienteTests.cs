using System.Text.RegularExpressions;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Messaging;

namespace MareAuto.Tests.Equipe;

/// <summary>
/// O CLIENTE NÃO VÊ CARGO DE NINGUÉM — e isto é regra, não acaso.
///
/// <para>
/// Quando o dono pediu o marcador "também mecânico" (21/12/2026), ele perguntou junto: <i>"para
/// os clientes sair sempre apenas como mecânico e/ou 'profissional responsável', não sei se hoje
/// em algum lugar o cliente vê o cargo dos funcionários"</i>.
/// </para>
///
/// <para>
/// Conferido na hora: <b>não vê</b>. Nem cargo, nem nome. As três telas públicas
/// (acompanhamento, orçamento, pesquisa), o termo de entrega e os 27 modelos de mensagem ao
/// cliente não citam papel nem <c>{{mecanico.nome}}</c>. O único <c>{{papel}}</c> do catálogo
/// está no CONVITE DE EQUIPE, que vai para o funcionário.
/// </para>
///
/// <para>
/// Mas isso era por omissão, e omissão não se mantém sozinha: bastava alguém escrever "seu
/// mecânico foi o Fulano" num modelo para a regra sumir sem ninguém notar. Com o marcador novo
/// isso passa a importar mais — "Dono · Mecânico" numa mensagem ao cliente expõe a sociedade da
/// oficina, que não é assunto dele.
/// </para>
///
/// <para>
/// Se um dia a oficina QUISER dizer quem atendeu, o certo é "profissional responsável" ou
/// "mecânico" — nunca o papel. Este teste é onde essa decisão fica escrita.
/// </para>
/// </summary>
public sealed class CargoVisivelAoClienteTests
{
    /// <summary>Os textos que o CLIENTE recebe: só o grupo de cliente do catálogo semeado.</summary>
    private static IEnumerable<(string Evento, string Texto)> TextosDeCliente()
    {
        foreach (var evento in MessagingSeedDefaults.Eventos)
            foreach (var t in evento.Templates)
                if (t.Canal == TemplateChannel.WhatsApp && t.Audiencia == Audience.Customer)
                    yield return (evento.Key, t.Corpo);
    }

    [Fact]
    public void Nenhuma_mensagem_ao_cliente_cita_o_papel_de_quem_atendeu()
    {
        var fora = TextosDeCliente()
            .Where(x => Regex.IsMatch(x.Texto, @"\{\{\s*papel\s*\}\}", RegexOptions.IgnoreCase))
            .Select(x => x.Evento)
            .ToList();

        Assert.Equal([], fora);
    }

    [Fact]
    public void Nenhuma_mensagem_ao_cliente_cita_o_NOME_de_quem_atendeu()
    {
        // `{{mecanico.nome}}` e `{{usuario.nome}}` existem e são legítimos — no SINO e no GRUPO da
        // oficina, que são internos. No texto do cliente, não.
        var fora = TextosDeCliente()
            .Where(x => x.Texto.Contains("mecanico.nome", StringComparison.OrdinalIgnoreCase)
                     || x.Texto.Contains("usuario.nome", StringComparison.OrdinalIgnoreCase))
            .Select(x => x.Evento)
            .ToList();

        Assert.Equal([], fora);
    }

    [Fact]
    public void A_palavra_dono_ou_socio_nao_aparece_em_texto_de_cliente()
    {
        // Pega o caso que a varredura por variável não pegaria: alguém escrevendo "o dono vai te
        // ligar" ou "falou com o sócio" direto no modelo.
        var proibidas = new[] { "dono", "sócio", "socio", "gerente", "proprietário", "proprietario" };

        var fora = TextosDeCliente()
            .Where(x => proibidas.Any(p => Regex.IsMatch(x.Texto, $@"\b{p}\b", RegexOptions.IgnoreCase)))
            .Select(x => $"{x.Evento}")
            .ToList();

        Assert.Equal([], fora);
    }

    [Fact]
    public void A_varredura_esta_olhando_alguma_coisa()
    {
        // Sem isto os três testes acima passariam para sempre se `TextosDeCliente` voltasse vazio
        // — uma mudança no catálogo, um filtro errado, e a trava viraria decoração verde.
        var textos = TextosDeCliente().ToList();

        Assert.True(textos.Count >= 20, $"só {textos.Count} textos de cliente — o filtro quebrou?");
        Assert.All(textos, x => Assert.False(string.IsNullOrWhiteSpace(x.Texto)));
    }
}
