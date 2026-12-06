using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed demo do módulo `clientes` (PLANO §4.1): 30 clientes — 27 PF e 3 PJ com contatos —,
/// consentimentos variados e 2 opt-out, para a lista, a busca e a fila do Radar nascerem com conteúdo.
/// Idempotente: se o tenant já tem clientes, não faz nada (o seed roda a cada arranque com
/// <c>Seed:Demo=true</c>).
///
/// Roda com o filtro de tenant desligado, por isso todo <c>TenantId</c> é preenchido na mão.
/// Documentos são gerados com dígito verificador de verdade: um CPF inválido aqui faria a tela de
/// edição recusar o próprio cliente de demonstração.
/// </summary>
public static partial class SeedData
{
    public static async Task SeedClientesDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        if (await db.Customers.IgnoreQueryFilters().AnyAsync(c => c.TenantId == tenantId, ct))
            return;

        var hoje = DateTime.UtcNow;
        var clientes = new List<Customer>();
        var consentimentos = new List<CustomerConsent>();
        var contatos = new List<CustomerContact>();

        for (var i = 0; i < NomesPf.Length; i++)
        {
            var nome = NomesPf[i];
            var cidade = Cidades[i % Cidades.Length];
            var temWhats = i % 9 != 4;                      // um a cada nove só tem fixo
            var marketing = i % 3 != 2;                     // dois terços autorizaram marketing
            var optOut = i is 7 or 19;                      // 2 clientes pediram para sair
            var ultimaVisita = i % 11 == 0 ? (DateTime?)null : hoje.AddDays(-(20 + i * 17));

            var cliente = new Customer
            {
                TenantId = tenantId,
                Type = CustomerType.Individual,
                Name = nome,
                Phone = TelefoneDemo(i),
                PhoneIsWhatsApp = temWhats,
                Document = i % 4 == 3 ? null : CpfDemo(100_000_000 + i * 1_234_567),
                Email = i % 5 == 0 ? null : $"{PrimeiroNomeSlug(nome)}@email.local",
                BirthDate = new DateOnly(1960 + i % 40, 1 + i % 12, 1 + i % 28),
                City = cidade.Nome,
                State = cidade.Uf,
                ZipCode = cidade.Cep,
                Street = $"Rua {ExemplosDeRua[i % ExemplosDeRua.Length]}",
                Number = (100 + i * 7).ToString(),
                District = BairrosPorCidade[cidade.Nome][i % BairrosPorCidade[cidade.Nome].Length],
                Source = OrigensDemo[i % OrigensDemo.Length],
                PreferredChannel = temWhats ? PreferredChannel.WhatsApp : PreferredChannel.Phone,
                Tags = i % 6 == 0 ? ["antigo"] : null,
                LastVisitAt = ultimaVisita,
                CreatedAt = hoje.AddDays(-(400 - i * 9)),
                IsActive = true,
            };
            cliente.AtualizarSearchText();
            clientes.Add(cliente);

            // Transacional nasce concedido com WhatsApp (RN-08); marketing e opt-out viram histórico.
            consentimentos.Add(Consentimento(cliente, ConsentPurpose.Transactional, temWhats,
                ConsentSource.Registration, "cadastro na recepção", cliente.CreatedAt));

            if (marketing)
                consentimentos.Add(Consentimento(cliente, ConsentPurpose.Marketing, true,
                    ConsentSource.CheckIn, "autorizou no termo de check-in", cliente.CreatedAt.AddMinutes(5)));

            if (optOut)
                consentimentos.Add(Consentimento(cliente, ConsentPurpose.Marketing, false,
                    ConsentSource.PublicLink, "decisão do cliente na página de preferências", hoje.AddDays(-30 + i)));

            cliente.WhatsAppTransactionalAllowed = temWhats;
            cliente.WhatsAppMarketingAllowed = marketing && !optOut;
        }

        for (var i = 0; i < EmpresasPj.Length; i++)
        {
            var (razao, fantasia, responsavel, funcao) = EmpresasPj[i];
            var cidade = Cidades[i % Cidades.Length];
            var indice = NomesPf.Length + i;

            var cliente = new Customer
            {
                TenantId = tenantId,
                Type = CustomerType.Company,
                Name = razao,
                TradeName = fantasia,
                Phone = TelefoneDemo(indice),
                PhoneIsWhatsApp = true,
                Document = CnpjDemo(10_000_000 + i * 7_654_321),
                Email = $"contato@{Slugificar(fantasia)}.local",
                City = cidade.Nome,
                State = cidade.Uf,
                ZipCode = cidade.Cep,
                Street = $"Av. {ExemplosDeRua[i % ExemplosDeRua.Length]}",
                Number = (1000 + i * 150).ToString(),
                District = BairrosPorCidade[cidade.Nome][0],
                Source = "Indicação",
                PreferredChannel = PreferredChannel.WhatsApp,
                // PJ de frota entra com desconto contratual (RN-13 sugere como item Discount no orçamento).
                DefaultDiscountPercent = 5m + i * 2.5m,
                Tags = ["frota"],
                LastVisitAt = hoje.AddDays(-(15 + i * 23)),
                CreatedAt = hoje.AddDays(-(500 - i * 30)),
                IsActive = true,
                WhatsAppTransactionalAllowed = true,
                WhatsAppMarketingAllowed = i != 1,
            };
            cliente.AtualizarSearchText();
            clientes.Add(cliente);

            consentimentos.Add(Consentimento(cliente, ConsentPurpose.Transactional, true,
                ConsentSource.Registration, "cadastro na recepção", cliente.CreatedAt));
            consentimentos.Add(Consentimento(cliente, ConsentPurpose.Marketing, i != 1,
                ConsentSource.Reception, i != 1 ? "autorizou por telefone" : "pediu para não receber novidades", cliente.CreatedAt.AddHours(1)));

            contatos.Add(new CustomerContact
            {
                TenantId = tenantId,
                CustomerId = cliente.Id,
                Name = responsavel,
                RoleLabel = funcao,
                Phone = TelefoneDemo(indice + 40),
                Email = $"{Slugificar(responsavel)}@{Slugificar(fantasia)}.local",
                ReceivesMessages = true,
                IsPrimary = true,
                CreatedAt = cliente.CreatedAt,
            });
            contatos.Add(new CustomerContact
            {
                TenantId = tenantId,
                CustomerId = cliente.Id,
                Name = "Motorista de plantão",
                RoleLabel = "Motorista",
                Phone = TelefoneDemo(indice + 60),
                ReceivesMessages = false,
                CreatedAt = cliente.CreatedAt,
            });
        }

        db.Customers.AddRange(clientes);
        db.CustomerConsents.AddRange(consentimentos);
        db.CustomerContacts.AddRange(contatos);
        await db.SaveChangesAsync(ct);
    }

    // ───────────────────────── Dados ─────────────────────────

    private static readonly string[] NomesPf =
    [
        "Sidney Mota", "Maria Clara Souza", "João Pedro Alves", "Ana Beatriz Lima", "Carlos Eduardo Rocha",
        "Fernanda Gomes", "Rafael Nogueira", "Juliana Castro", "Marcos Vinícius Dias", "Patrícia Barbosa",
        "Antônio Carlos Freitas", "Luciana Martins", "Bruno Cavalcante", "Camila Ferreira", "Diego Almeida",
        "Eduarda Pinheiro", "Felipe Moreira", "Gabriela Teixeira", "Henrique Sales", "Isabela Duarte",
        "José Ribamar Santos", "Karina Melo", "Leonardo Bezerra", "Mariana Oliveira", "Natália Correia",
        "Otávio Prado", "Priscila Vasconcelos",
    ];

    private static readonly (string Razao, string Fantasia, string Responsavel, string Funcao)[] EmpresasPj =
    [
        ("Transportes Maré Alta LTDA", "Maré Transportes", "Ricardo Lopes", "Gestor de frota"),
        ("Distribuidora Litoral ME", "Litoral Distribuidora", "Sandra Aguiar", "Compras"),
        ("Construtora Dunas S.A.", "Dunas Engenharia", "Paulo Henrique Matos", "Suprimentos"),
    ];

    private static readonly (string Nome, string Uf, string Cep)[] Cidades =
    [
        ("Fortaleza", "CE", "60165121"),
        ("Caucaia", "CE", "61600000"),
        ("Maracanaú", "CE", "61900000"),
        ("Eusébio", "CE", "61760000"),
    ];

    private static readonly Dictionary<string, string[]> BairrosPorCidade = new()
    {
        ["Fortaleza"] = ["Meireles", "Aldeota", "Benfica", "Montese", "Parangaba"],
        ["Caucaia"] = ["Centro", "Icaraí", "Jurema"],
        ["Maracanaú"] = ["Centro", "Pajuçara", "Jereissati"],
        ["Eusébio"] = ["Centro", "Precabura", "Tamatanduba"],
    };

    private static readonly string[] ExemplosDeRua =
    [
        "Beira Mar", "Santos Dumont", "Dom Luís", "Bezerra de Menezes", "Treze de Maio", "Pontes Vieira",
    ];

    private static readonly string[] OrigensDemo = ["Indicação", "Google", "Passante", "Radar", "Outro"];

    // ───────────────────────── Geradores ─────────────────────────

    /// <summary>Celular de Fortaleza válido (DDD 85 + 9 dígitos começando em 9), determinístico.</summary>
    private static string TelefoneDemo(int i) => $"55859{1000 + i:D4}{2000 + i:D4}";

    /// <summary>CPF com DV calculado a partir dos 9 primeiros dígitos (evita CPF inválido no demo).</summary>
    public static string CpfDemo(int baseNove)
    {
        var d = Math.Abs(baseNove % 1_000_000_000).ToString("D9");
        if (d.Distinct().Count() == 1) d = "123456789";      // CPF com todos os dígitos iguais é inválido
        var dv1 = DvMod11(d, 10);
        var dv2 = DvMod11(d + dv1, 11);
        return d + dv1 + dv2;
    }

    /// <summary>CNPJ numérico com DV calculado (matriz de pesos da Receita).</summary>
    public static string CnpjDemo(int baseOito)
    {
        var raiz = Math.Abs(baseOito % 100_000_000).ToString("D8") + "0001";
        var dv1 = DvCnpj(raiz, [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]);
        var dv2 = DvCnpj(raiz + dv1, [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]);
        return raiz + dv1 + dv2;
    }

    private static int DvMod11(string digitos, int pesoInicial)
    {
        var soma = 0;
        for (var i = 0; i < digitos.Length; i++) soma += (digitos[i] - '0') * (pesoInicial - i);
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    private static int DvCnpj(string digitos, int[] pesos)
    {
        var soma = 0;
        for (var i = 0; i < pesos.Length; i++) soma += (digitos[i] - '0') * pesos[i];
        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    private static CustomerConsent Consentimento(Customer cliente, ConsentPurpose finalidade, bool concedido,
        ConsentSource origem, string evidencia, DateTime quando) => new()
    {
        TenantId = cliente.TenantId,
        CustomerId = cliente.Id,
        Channel = ConsentChannel.WhatsApp,
        Purpose = finalidade,
        Granted = concedido,
        Source = origem,
        EvidenceText = evidencia,
        CreatedAt = quando,
    };

    private static string PrimeiroNomeSlug(string nome) =>
        Slugificar(nome.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]);
}
