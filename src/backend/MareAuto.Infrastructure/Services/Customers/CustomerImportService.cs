namespace MareAuto.Infrastructure.Services.Customers;

/// <summary>
/// Importação de clientes por planilha (CLI-06) — **Onda 2**. Nesta onda o serviço existe só como
/// contrato e como dono do modelo de CSV que a tela oferece para baixar: não há parsing de planilha
/// nem gravação, e os endpoints de prévia/importação respondem <c>501 importacao_em_breve</c>.
/// Está aqui, e não como "a implementar depois num arquivo novo", para o endereço do código já estar
/// decidido quando a Onda 2 chegar.
/// </summary>
public interface ICustomerImportService
{
    /// <summary>Cabeçalho do CSV modelo, na ordem em que a tela mapeia as colunas (CLI-06).</summary>
    string ModeloCsv();

    /// <summary>true quando a importação já está implementada; hoje sempre false.</summary>
    bool Disponivel { get; }
}

public sealed class CustomerImportService : ICustomerImportService
{
    public const string CodigoNaoImplementado = "importacao_em_breve";

    public static readonly string[] Colunas =
    [
        "nome", "telefone", "tem_whatsapp", "tipo", "documento", "email", "nascimento",
        "cep", "logradouro", "numero", "bairro", "cidade", "uf",
        "placa", "marca", "modelo", "ano", "ultimo_km", "ultima_visita", "observacoes",
    ];

    public bool Disponivel => false;

    /// <summary>
    /// CSV com BOM e `;` como separador: é o que o Excel pt-BR abre sem perguntar nada — a planilha é
    /// preenchida pela oficina, não por um programa.
    /// </summary>
    public string ModeloCsv()
    {
        var cabecalho = string.Join(';', Colunas);
        var exemploPf = "Sidney Mota;(85) 99999-0000;sim;PF;123.456.789-09;sidney@email.com;1985-04-12;" +
                        "60000-000;Av. Beira Mar;1200;Meireles;Fortaleza;CE;" +
                        "ABC-1D23;Honda;Civic;2008;146900;2026-03-15;Cliente antigo";
        var exemploPj = "Transportes Maré ME;(85) 3333-4444;nao;PJ;12.345.678/0001-99;contato@mare.com.br;;" +
                        "60000-000;Rua do Porto;45;Centro;Fortaleza;CE;" +
                        ";;;;;;Frota de 3 veículos";
        return $"﻿{cabecalho}\n{exemploPf}\n{exemploPj}\n";
    }
}
