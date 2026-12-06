using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Vehicles;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo <c>veiculos</c> (PLANO §4.1): 45 veículos de demonstração com as marcas comuns no
/// Brasil, placas nos dois padrões, km e correia dentada variados — é o que faz o Radar e o plano
/// preventivo nascerem com fila no primeiro acesso.
///
/// Idempotente (roda a cada arranque com <c>Seed:Demo=true</c>) e tolerante: os veículos precisam de
/// clientes, que são do módulo <c>clientes</c>. Enquanto não houver cliente nenhum no tenant, o hook
/// não cria nada em vez de inventar um dono.
/// </summary>
public static partial class SeedData
{
    /// <summary>Registra o hook de demonstração. Chamado por <c>AddVeiculos()</c>.</summary>
    public static void RegistrarVeiculos()
    {
        if (VeiculosRegistrado) return;
        VeiculosRegistrado = true;
        Demo.Add(SeedVeiculosAsync);
    }

    private static bool VeiculosRegistrado;

    /// <summary>
    /// (Marca, modelo FIPE, categoria, combustível, ano, correia dentada). Modelos escritos como a FIPE
    /// escreve, para a família sair pela mesma regra do cadastro real (RN-05).
    /// </summary>
    internal static readonly (string Marca, string Modelo, VehicleCategory Categoria, FuelType Combustivel, int Ano, bool? Correia)[] VeiculosDemo =
    [
        ("Volkswagen", "Gol 1.0 Flex 12V 5p", VehicleCategory.Car, FuelType.Flex, 2014, true),
        ("Volkswagen", "Gol 1.6 Power Flex 8V 4p", VehicleCategory.Car, FuelType.Flex, 2011, true),
        ("Chevrolet", "Onix Hatch LT 1.0 8V Flex 5p", VehicleCategory.Car, FuelType.Flex, 2018, false),
        ("Chevrolet", "Onix Plus Premier 1.0 Turbo Flex Aut.", VehicleCategory.Car, FuelType.Flex, 2021, false),
        ("Hyundai", "HB20 Comfort Plus 1.0 Flex 12V 5p", VehicleCategory.Car, FuelType.Flex, 2016, false),
        ("Hyundai", "HB20S Vision 1.0 Flex 12V 4p Mec.", VehicleCategory.Car, FuelType.Flex, 2020, false),
        ("Honda", "Civic Sed. LXL/ LXL SE 1.8 Flex 16V Aut.", VehicleCategory.Car, FuelType.Flex, 2008, true),
        ("Honda", "Civic Sedan EXL 2.0 Flex 16V Aut.", VehicleCategory.Car, FuelType.Flex, 2015, false),
        ("Toyota", "Corolla XEi 2.0 Flex 16V Aut.", VehicleCategory.Car, FuelType.Flex, 2017, false),
        ("Toyota", "Corolla GLi 1.8 Flex 16V Aut.", VehicleCategory.Car, FuelType.Flex, 2013, false),
        ("Fiat", "Strada Working 1.4 Flex 8V CE", VehicleCategory.Pickup, FuelType.Flex, 2015, true),
        ("Fiat", "Strada Freedom 1.3 Flex 8V CD", VehicleCategory.Pickup, FuelType.Flex, 2021, true),
        ("Fiat", "Argo Drive 1.0 Firefly Flex 6V 5p", VehicleCategory.Car, FuelType.Flex, 2019, false),
        ("Fiat", "Uno Vivace 1.0 Flex 8V 4p", VehicleCategory.Car, FuelType.Flex, 2013, true),
        ("Renault", "Kwid Zen 1.0 Flex 12V 5p Mec.", VehicleCategory.Car, FuelType.Flex, 2020, false),
        ("Renault", "Sandero Expression 1.0 Flex 12V 5p", VehicleCategory.Car, FuelType.Flex, 2016, true),
        ("Jeep", "Compass Longitude 2.0 4x2 Flex 16V Aut.", VehicleCategory.Suv, FuelType.Flex, 2018, false),
        ("Jeep", "Renegade Sport 1.8 4x2 Flex 16V Aut.", VehicleCategory.Suv, FuelType.Flex, 2017, false),
        ("Toyota", "Hilux CD SRV 2.8 4x4 Diesel Aut.", VehicleCategory.Pickup, FuelType.Diesel, 2019, false),
        ("Volkswagen", "T-Cross Comfortline 1.0 TSI Flex Aut.", VehicleCategory.Suv, FuelType.Flex, 2020, false),
        ("Volkswagen", "Polo Highline 1.0 TSI Flex 12V Aut.", VehicleCategory.Car, FuelType.Flex, 2019, false),
        ("Volkswagen", "Saveiro Robust 1.6 Flex 8V CS", VehicleCategory.Pickup, FuelType.Flex, 2018, true),
        ("Ford", "Ka SE 1.0 Flex 12V 5p", VehicleCategory.Car, FuelType.Flex, 2015, true),
        ("Ford", "Ka Sedan SE 1.5 Flex 12V 4p", VehicleCategory.Car, FuelType.Flex, 2019, true),
        ("Honda", "Fit LX 1.4 Flex 8V/16V 5p Aut.", VehicleCategory.Car, FuelType.Flex, 2012, true),
        ("Hyundai", "Creta Action 1.6 Flex 16V Aut.", VehicleCategory.Suv, FuelType.Flex, 2022, false),
        ("Chevrolet", "Tracker Premier 1.2 Turbo Flex Aut.", VehicleCategory.Suv, FuelType.Flex, 2021, false),
        ("Chevrolet", "S10 LTZ 2.8 Diesel 4x4 CD Aut.", VehicleCategory.Pickup, FuelType.Diesel, 2016, false),
        ("Honda", "CG 160 Titan", VehicleCategory.Motorcycle, FuelType.Flex, 2019, false),
        ("Honda", "Biz 125 ES", VehicleCategory.Motorcycle, FuelType.Flex, 2017, false),
        ("Nissan", "Kicks SV 1.6 Flex 16V 5p Aut.", VehicleCategory.Suv, FuelType.Flex, 2020, false),
        ("Nissan", "Versa SV 1.6 Flex 16V 4p Aut.", VehicleCategory.Car, FuelType.Flex, 2019, false),
        ("Peugeot", "208 Active 1.6 Flex 16V 5p Aut.", VehicleCategory.Car, FuelType.Flex, 2016, true),
        ("Citroën", "C3 Picasso GLX 1.6 Flex 16V 5p", VehicleCategory.Car, FuelType.Flex, 2013, true),
        ("Mercedes-Benz", "Sprinter 415 Furgão 2.2 CDI", VehicleCategory.Van, FuelType.Diesel, 2018, false),
        ("Fiat", "Fiorino Furgão Endurance 1.4 Flex 8V", VehicleCategory.LightUtility, FuelType.Flex, 2020, true),
        ("Renault", "Duster Dynamique 1.6 Flex 16V 5p", VehicleCategory.Suv, FuelType.Flex, 2015, true),
        ("Volkswagen", "Fox Trendline 1.6 Flex 8V 5p", VehicleCategory.Car, FuelType.Flex, 2014, true),
        ("Chevrolet", "Prisma LT 1.4 8V Flex 4p", VehicleCategory.Car, FuelType.Flex, 2017, false),
        ("Toyota", "Etios Sedan XLS 1.5 Flex 16V 4p", VehicleCategory.Car, FuelType.Flex, 2018, false),
        ("Ford", "EcoSport Freestyle 1.6 Flex 8V 5p", VehicleCategory.Suv, FuelType.Flex, 2014, true),
        ("Hyundai", "Tucson GLS 2.0 Flex 16V Aut.", VehicleCategory.Suv, FuelType.Flex, 2015, true),
        ("Jeep", "Compass Limited 2.0 Turbo Diesel 4x4 Aut.", VehicleCategory.Suv, FuelType.Diesel, 2020, false),
        ("Chery", "Tiggo 5X Pro 1.5 Turbo Flex Aut.", VehicleCategory.Suv, FuelType.Flex, 2022, false),
        ("Volkswagen", "Nivus Highline 1.0 TSI Flex Aut.", VehicleCategory.Suv, FuelType.Flex, 2021, false),
    ];

    private static readonly string[] CoresDemo =
        ["Prata", "Branco", "Preto", "Cinza", "Vermelho", "Azul", "Bege", "Verde"];

    /// <summary>
    /// Semeia os veículos demo distribuindo-os entre os clientes existentes. Placas determinísticas
    /// (metade Mercosul, metade antigas) para o seed ser idempotente de verdade: rodar de novo encontra
    /// a mesma placa e não duplica.
    /// </summary>
    private static async Task SeedVeiculosAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        if (await db.Vehicles.IgnoreQueryFilters().AnyAsync(v => v.TenantId == tenantId, ct)) return;

        // Clientes são do módulo `clientes`: sem eles não há dono para o veículo.
        var clientes = await ClientesDoTenantAsync(db, tenantId, ct);
        if (clientes.Count == 0) return;

        var sorteio = new Random(20261206);
        var hoje = DateTime.UtcNow;

        for (var i = 0; i < VeiculosDemo.Length; i++)
        {
            var (marca, modelo, categoria, combustivel, ano, correia) = VeiculosDemo[i];
            var placa = PlacaDemo(i);
            var km = 18_000 + sorteio.Next(0, 170_000);
            var registradoEm = hoje.AddDays(-sorteio.Next(5, 240));

            var veiculo = new Vehicle
            {
                TenantId = tenantId,
                CustomerId = clientes[i % clientes.Count],
                Plate = placa,
                PlateFormat = Placa.Formato(placa),
                Category = categoria,
                Brand = marca,
                Model = modelo,
                ModelFamily = ModelFamily.Derivar(modelo),
                ModelYear = ano,
                ManufactureYear = ano - (sorteio.Next(0, 2) == 0 ? 0 : 1),
                Color = CoresDemo[i % CoresDemo.Length],
                FuelType = combustivel,
                Transmission = modelo.Contains("Aut.", StringComparison.OrdinalIgnoreCase) ? Transmission.Automatic : Transmission.Manual,
                HasTimingBelt = correia,
                CurrentMileage = km,
                MileageUpdatedAt = registradoEm,
                AverageDailyKm = 25 + sorteio.Next(0, 60),
                Status = VehicleStatus.Active,
            };
            veiculo.AtualizarSearchText();
            db.Vehicles.Add(veiculo);

            // Duas leituras com mais de 30 dias de distância: a média diária de RN-06 já nasce válida.
            db.VehicleMileageLogs.Add(new VehicleMileageLog
            {
                TenantId = tenantId,
                VehicleId = veiculo.Id,
                Mileage = km - 1_500 - sorteio.Next(0, 2_000),
                RecordedAt = registradoEm.AddDays(-60),
                Source = MileageSource.CheckIn,
            });
            db.VehicleMileageLogs.Add(new VehicleMileageLog
            {
                TenantId = tenantId,
                VehicleId = veiculo.Id,
                Mileage = km,
                RecordedAt = registradoEm,
                Source = MileageSource.Manual,
            });
        }

        await db.SaveChangesAsync(ct);
    }

    /// <summary>
    /// Placas determinísticas: índices pares em Mercosul (<c>AAA9A99</c>), ímpares no padrão antigo
    /// (<c>AAA9999</c>) — PLANO §4.1 pede os dois formatos no seed.
    /// </summary>
    internal static string PlacaDemo(int indice)
    {
        const string letras = "ABCDEFGHIJKLMNOPQRSTUVWXYZ";
        // O índice inteiro entra na placa, então não há como dois veículos demo colidirem no índice
        // único parcial de placa (o seed precisa ser idempotente mesmo rodando em sequência).
        return indice % 2 == 0
            ? $"MAR{indice / 10 % 10}{letras[indice % 10]}{indice % 100:D2}"
            : $"DEM{indice:D4}";
    }

    /// <summary>
    /// Ids dos clientes do tenant. Lido por SQL porque <c>Customer</c> é do módulo <c>clientes</c>
    /// (mesma ponte de <c>LeitoresDeOutrosModulos</c>); sem a tabela, devolve lista vazia.
    /// </summary>
    private static async Task<List<Guid>> ClientesDoTenantAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var ids = new List<Guid>();
        if (!db.Database.IsRelational()) return ids;

        var conexao = db.Database.GetDbConnection();
        var abriAqui = conexao.State != System.Data.ConnectionState.Open;
        try
        {
            if (abriAqui) await conexao.OpenAsync(ct);
            await using var cmd = conexao.CreateCommand();
            cmd.CommandText = "SELECT id FROM auto.customers WHERE tenant_id = @tenant ORDER BY created_at";
            if (db.Database.CurrentTransaction is not null)
                cmd.Transaction = db.Database.CurrentTransaction.GetDbTransaction();
            var p = cmd.CreateParameter();
            p.ParameterName = "@tenant";
            p.Value = tenantId;
            cmd.Parameters.Add(p);

            await using var leitor = await cmd.ExecuteReaderAsync(ct);
            while (await leitor.ReadAsync(ct)) ids.Add(leitor.GetGuid(0));
        }
        catch
        {
            // Módulo `clientes` ainda não integrado: o seed de veículos simplesmente não roda.
            return [];
        }
        finally
        {
            if (abriAqui && conexao.State == System.Data.ConnectionState.Open) await conexao.CloseAsync();
        }
        return ids;
    }
}
