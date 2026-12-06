using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo <c>os</c> (PLANO §4.1): ~90 OS ENTREGUES espalhadas em 24 meses (com check-in,
/// avarias, termo assinado, nota de serviço e <c>MaintenanceRecord</c>) e 3 OS ABERTAS em status
/// diferentes. É o que faz a oficina de demonstração abrir com histórico: o Radar nasce com fila, o
/// plano preventivo tem última execução e os relatórios têm série temporal.
///
/// IDEMPOTENTE, e isso não é detalhe: o hook <c>Demo</c> roda a CADA ARRANQUE com
/// <c>Seed:Demo=true</c>. A guarda é simples e definitiva — se o tenant já tem alguma OS, o hook não
/// faz nada. Assim ninguém acorda com 900 OS depois de dez reinícios.
///
/// Tudo é determinístico (semente fixa): a mesma oficina demo sai igual em qualquer máquina, o que
/// torna o roteiro de smoke test de PLANO §4.2 repetível.
///
/// O que NÃO é semeado aqui, de propósito: <c>QuoteItem</c> (módulo <c>orcamento</c>) e <c>WorkLog</c>
/// (módulo <c>execucao</c>) — este módulo não cria entidade de outro dono. Os totais da OS ficam
/// preenchidos com valores reais do catálogo, então as telas de histórico e os relatórios de ticket
/// médio já têm número; os itens entram quando aqueles módulos semearem os seus.
/// </summary>
public static partial class SeedData
{
    /// <summary>Quantas OS entregues a demonstração cria.</summary>
    public const int OsEntreguesDemo = 90;

    /// <summary>Meses de histórico cobertos.</summary>
    public const int MesesDeHistoricoDemo = 24;

    /// <summary>
    /// Serviços da demonstração: (código do serviço no catálogo, código do tipo de manutenção,
    /// descrição amigável, valor base). Os códigos são os do seed do catálogo (CatalogSeedDefaults) e
    /// de <c>MaintenanceTypeCodes</c>; o que não existir no tenant é simplesmente ignorado.
    /// </summary>
    private static readonly (string Servico, string Tipo, string Descricao, decimal Valor)[] ServicosDemo =
    [
        ("OLEO-MOTOR", MaintenanceTypeCodes.OilChange, "Troca de óleo e filtro", 189.90m),
        ("FILTRO-AR", MaintenanceTypeCodes.AirFilter, "Troca do filtro de ar", 89.90m),
        ("FILTRO-COMB", MaintenanceTypeCodes.FuelFilter, "Troca do filtro de combustível", 129.90m),
        ("VELAS", MaintenanceTypeCodes.SparkPlugs, "Troca das velas", 249.90m),
        ("PASTILHAS", MaintenanceTypeCodes.BrakePads, "Troca das pastilhas de freio", 389.90m),
        ("DISCOS", MaintenanceTypeCodes.BrakeDiscs, "Troca dos discos de freio", 659.90m),
        ("FLUIDO-FREIO", MaintenanceTypeCodes.BrakeFluid, "Troca do fluido de freio", 149.90m),
        ("ARREFECIMENTO", MaintenanceTypeCodes.Coolant, "Troca do líquido de arrefecimento", 219.90m),
        ("CORREIA-DENT", MaintenanceTypeCodes.TimingBelt, "Troca da correia dentada", 980.00m),
        ("ALINHAMENTO", MaintenanceTypeCodes.Alignment, "Alinhamento de direção", 99.90m),
        ("BALANCEAMENTO", MaintenanceTypeCodes.Balancing, "Balanceamento das rodas", 79.90m),
        ("AMORTECEDORES", MaintenanceTypeCodes.Shocks, "Troca dos amortecedores", 1290.00m),
        ("PALHETAS", MaintenanceTypeCodes.Wipers, "Troca das palhetas", 69.90m),
        ("AR-COND", MaintenanceTypeCodes.AcService, "Higienização do ar-condicionado", 199.90m),
        ("REVISAO", MaintenanceTypeCodes.GeneralInspection, "Revisão geral", 349.90m),
        ("BATERIA", MaintenanceTypeCodes.Battery, "Troca da bateria", 549.90m),
    ];

    /// <summary>Queixas reais de balcão, para a demonstração não parecer preenchida por robô.</summary>
    private static readonly string[] QueixasDemo =
    [
        "Barulho na frente ao frear",
        "Luz do óleo acendendo no painel",
        "Carro falhando em marcha lenta",
        "Ar-condicionado não gela",
        "Puxando para a direita",
        "Revisão dos 30 mil",
        "Batendo na suspensão em lombada",
        "Perda de força na subida",
        "Troca de óleo e filtros",
        "Vazamento de água embaixo do motor",
        "Embreagem alta e pesada",
        "Painel acendendo luz de injeção",
        "Pneus gastando de forma irregular",
        "Rangido ao virar o volante",
        "Bateria descarregando sozinha",
    ];

    /// <summary>Avarias comuns registradas no check-in (zona, tipo, gravidade).</summary>
    private static readonly (string Zona, DamageType Tipo, DamageSeverity Gravidade)[] AvariasDemo =
    [
        ("front_bumper", DamageType.Scratch, DamageSeverity.Light),
        ("door_fl", DamageType.Dent, DamageSeverity.Medium),
        ("wheels", DamageType.Wear, DamageSeverity.Light),
        ("rear_bumper", DamageType.Paint, DamageSeverity.Light),
        ("windshield", DamageType.Crack, DamageSeverity.Severe),
    ];

    /// <summary>
    /// Hook <c>Demo</c>. Precisa de clientes e veículos já semeados (<c>AddClientes</c>/
    /// <c>AddVeiculos</c> vêm antes de <c>AddOs</c> em <c>Program.cs</c>); sem veículo, não faz nada.
    /// </summary>
    public static async Task SeedOsDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        // Idempotência (hook roda a cada arranque): oficina que já tem OS não recebe mais nenhuma.
        var jaTemOs = await db.ServiceOrders.IgnoreQueryFilters().AnyAsync(o => o.TenantId == tenantId, ct);
        if (jaTemOs) return;

        var veiculos = await db.Vehicles.IgnoreQueryFilters()
            .Where(v => v.TenantId == tenantId && v.Status == VehicleStatus.Active)
            .OrderBy(v => v.CreatedAt)
            .Select(v => new { v.Id, v.CustomerId, v.Plate, v.Brand, v.ModelFamily, v.CurrentMileage, v.HasTimingBelt })
            .ToListAsync(ct);
        if (veiculos.Count == 0) return;

        var nomesDeClientes = await db.Customers.IgnoreQueryFilters()
            .Where(c => c.TenantId == tenantId)
            .ToDictionaryAsync(c => c.Id, c => c.Name, ct);

        var mecanicos = await db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.IsActive && (u.Role == UserRole.Mechanic || u.Role == UserRole.MechanicAssistant))
            .Select(u => new { u.Id, u.Name })
            .ToListAsync(ct);
        var recepcao = await db.AppUsers.IgnoreQueryFilters()
            .Where(u => u.TenantId == tenantId && u.IsActive && u.Role == UserRole.Receptionist)
            .Select(u => new { u.Id, u.Name })
            .FirstOrDefaultAsync(ct);

        var filialId = await db.Branches.IgnoreQueryFilters()
            .Where(b => b.TenantId == tenantId && b.IsDefault).Select(b => (Guid?)b.Id).FirstOrDefaultAsync(ct);

        // Catálogo e tipos de manutenção já foram semeados (hooks PorTenant do catálogo e da manutenção).
        var servicos = await db.ServiceCatalogItems.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId)
            .ToDictionaryAsync(s => s.Code, s => new { s.Id, s.Name, s.Price, s.MaintenanceTypeId }, ct);
        var tipos = await db.MaintenanceTypes.IgnoreQueryFilters()
            .Where(t => t.TenantId == tenantId)
            .ToDictionaryAsync(t => t.Code, t => t.Id, ct);

        var termo = await db.TenantSettings.IgnoreQueryFilters()
            .Where(s => s.TenantId == tenantId).Select(s => s.DeliveryTermText).FirstOrDefaultAsync(ct)
            ?? TermoDeEntregaPadrao;

        // Semente fixa: a demonstração é sempre a mesma em qualquer máquina.
        var sorteio = new Random(20261206);
        var agora = DateTime.UtcNow;
        var numero = await ProximoNumeroDeOsAsync(db, tenantId, ct);

        var osCriadas = new List<ServiceOrder>();
        var registrosDeManutencao = new List<MaintenanceRecord>();

        // ───────────────── 90 OS entregues, espalhadas em 24 meses ─────────────────
        for (var i = 0; i < OsEntreguesDemo; i++)
        {
            var veiculo = veiculos[i % veiculos.Count];

            // Espalha as entregas de trás para a frente: a mais recente tem ~5 dias, a mais antiga ~24 meses.
            var diasAtras = 5 + (int)Math.Round(i * (MesesDeHistoricoDemo * 30.0 - 5) / OsEntreguesDemo);
            var entregueEm = agora.AddDays(-diasAtras).AddHours(-sorteio.Next(0, 8));
            var recebidoEm = entregueEm.AddDays(-sorteio.Next(0, 3)).AddHours(-sorteio.Next(1, 6));

            // Km coerente: quanto mais antiga a OS, menor o km (≈ 40 km/dia).
            var kmEntrada = Math.Max(1000, veiculo.CurrentMileage - diasAtras * 40 - sorteio.Next(0, 300));
            var kmSaida = kmEntrada + sorteio.Next(2, 40);

            // 1 a 3 serviços por OS, sempre aplicáveis ao veículo.
            var escolhidos = new List<(string Servico, string Tipo, string Descricao, decimal Valor)>();
            var quantos = 1 + sorteio.Next(0, 3);
            for (var k = 0; k < quantos; k++)
            {
                var candidato = ServicosDemo[(i * 7 + k * 3) % ServicosDemo.Length];
                if (candidato.Tipo == MaintenanceTypeCodes.TimingBelt && veiculo.HasTimingBelt == false) continue;
                if (escolhidos.Any(e => e.Servico == candidato.Servico)) continue;
                escolhidos.Add(candidato);
            }
            if (escolhidos.Count == 0) escolhidos.Add(ServicosDemo[0]);

            var maoDeObra = 0m;
            var pecas = 0m;
            foreach (var e in escolhidos)
            {
                var preco = servicos.TryGetValue(e.Servico, out var s) && s.Price > 0 ? s.Price : e.Valor;
                // Metade do valor como mão de obra, metade como peça: aproxima o rateio real da oficina.
                maoDeObra += Math.Round(preco * 0.55m, 2);
                pecas += Math.Round(preco * 0.45m, 2);
            }
            var total = maoDeObra + pecas;

            var mecanico = mecanicos.Count == 0 ? null : mecanicos[i % mecanicos.Count];

            var os = new ServiceOrder
            {
                TenantId = tenantId,
                Number = numero++,
                CustomerId = veiculo.CustomerId,
                VehicleId = veiculo.Id,
                BranchId = filialId,
                Status = ServiceOrderStatus.Delivered,
                Origin = i % 9 == 0 ? ServiceOrderOrigin.Radar : i % 5 == 0 ? ServiceOrderOrigin.Appointment : ServiceOrderOrigin.WalkIn,
                Priority = i % 17 == 0 ? ServiceOrderPriority.High : ServiceOrderPriority.Normal,
                CustomerWaiting = i % 11 == 0,
                LeadMechanicId = mecanico?.Id,
                CustomerComplaint = QueixasDemo[i % QueixasDemo.Length],
                Diagnosis = $"Conferido: {string.Join("; ", escolhidos.Select(e => e.Descricao.ToLowerInvariant()))}.",
                MileageIn = kmEntrada,
                MileageOut = kmSaida,
                FuelLevelIn = (short)(2 + i % 6),
                CheckInIncomplete = false,
                CheckedInAt = recebidoEm,
                PromisedAt = recebidoEm.AddHours(8),
                ReadyAt = entregueEm.AddHours(-2),
                DeliveredAt = entregueEm,
                LaborTotal = maoDeObra,
                PartsTotal = pecas,
                Total = total,
                PaidTotal = total,
                PaymentStatus = PaymentStatus.NotApplicable,
                DeliveryTermText = termo,
                FiscalDocumentType = i % 3 == 0 ? FiscalDocumentType.NFSe : FiscalDocumentType.None,
                FiscalDocumentNumber = i % 3 == 0 ? $"{entregueEm:yyyy}/{numero - 1}" : null,
                FiscalDocumentIssuedAt = i % 3 == 0 ? entregueEm : null,
                LastStatusChangeAt = entregueEm,
                CreatedAt = recebidoEm,
            };
            os.AtualizarSearchText(veiculo.Plate, nomesDeClientes.GetValueOrDefault(veiculo.CustomerId), veiculo.ModelFamily);
            db.ServiceOrders.Add(os);
            osCriadas.Add(os);

            // Histórico completo da OS (a timeline da demonstração mostra o caminho inteiro).
            var autor = recepcao?.Name ?? "Recepção Demo";
            AdicionarHistorico(db, os, null, ServiceOrderStatus.CheckedIn, recebidoEm, autor);
            AdicionarHistorico(db, os, ServiceOrderStatus.CheckedIn, ServiceOrderStatus.QuoteSent, recebidoEm.AddHours(1), autor);
            AdicionarHistorico(db, os, ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Approved, recebidoEm.AddHours(2), "Cliente");
            AdicionarHistorico(db, os, ServiceOrderStatus.Approved, ServiceOrderStatus.InProgress, recebidoEm.AddHours(3),
                mecanico?.Name ?? "Mecânico Demo");
            AdicionarHistorico(db, os, ServiceOrderStatus.InProgress, ServiceOrderStatus.Ready, os.ReadyAt!.Value,
                mecanico?.Name ?? "Mecânico Demo");
            AdicionarHistorico(db, os, ServiceOrderStatus.Ready, ServiceOrderStatus.Delivered, entregueEm, autor);

            // Check-in com avaria em parte das OS (é o que dá conteúdo ao mapa de 18 zonas).
            var inspecao = new CheckInInspection
            {
                TenantId = tenantId,
                ServiceOrderId = os.Id,
                Mileage = kmEntrada,
                FuelLevel = os.FuelLevelIn ?? 4,
                PerformedById = recepcao?.Id,
                PerformedAt = recebidoEm,
                CustomerPresent = i % 4 != 0,
                CompletedAt = recebidoEm.AddMinutes(20),
                GeneralNotes = i % 6 == 0 ? "Cliente pediu para conferir o barulho na suspensão." : null,
                CreatedAt = recebidoEm,
            };
            db.CheckInInspections.Add(inspecao);

            if (i % 3 == 0)
            {
                var avaria = AvariasDemo[i % AvariasDemo.Length];
                db.VehicleDamages.Add(new VehicleDamage
                {
                    TenantId = tenantId,
                    InspectionId = inspecao.Id,
                    Zone = avaria.Zona,
                    DamageType = avaria.Tipo,
                    Severity = avaria.Gravidade,
                    PreExisting = true,
                    Description = "Registrado na entrada.",
                    CreatedAt = recebidoEm,
                });
            }

            // O que foi feito, em texto — enquanto `orcamento` não semeia os QuoteItem.
            db.ServiceOrderNotes.Add(new ServiceOrderNote
            {
                TenantId = tenantId,
                ServiceOrderId = os.Id,
                AuthorId = mecanico?.Id,
                AuthorName = mecanico?.Name ?? "Mecânico Demo",
                Body = "Serviços executados: " + string.Join(", ", escolhidos.Select(e => e.Descricao)) + ".",
                Visibility = NoteVisibility.Customer,
                CreatedAt = os.ReadyAt!.Value,
            });

            // Termo de entrada e termo de entrega assinados (a prova que a oficina guarda).
            var nomeCliente = nomesDeClientes.GetValueOrDefault(veiculo.CustomerId) ?? "Cliente Demo";
            db.AcceptanceRecords.Add(new AcceptanceRecord
            {
                TenantId = tenantId,
                ServiceOrderId = os.Id,
                Kind = AcceptanceKind.CheckIn,
                Method = AcceptanceMethod.ScreenSignature,
                SignerName = nomeCliente,
                DecisionChannel = DecisionChannel.Counter,
                DocumentHash = AcceptanceRecord.Hash([nameof(AcceptanceKind.CheckIn), os.Number.ToString(), nomeCliente]),
                TermTextSnapshot = TermoDeCheckInPadrao,
                MarketingConsentGranted = i % 2 == 0,
                AcceptedAt = recebidoEm.AddMinutes(25),
                CreatedAt = recebidoEm.AddMinutes(25),
            });
            db.AcceptanceRecords.Add(new AcceptanceRecord
            {
                TenantId = tenantId,
                ServiceOrderId = os.Id,
                Kind = AcceptanceKind.Delivery,
                Method = i % 7 == 0 ? AcceptanceMethod.PublicLink : AcceptanceMethod.ScreenSignature,
                SignerName = nomeCliente,
                DecisionChannel = i % 7 == 0 ? DecisionChannel.PublicLink : DecisionChannel.Counter,
                DocumentHash = AcceptanceRecord.Hash([nameof(AcceptanceKind.Delivery), os.Number.ToString(), nomeCliente, termo]),
                TermTextSnapshot = termo,
                AcceptedAt = entregueEm,
                CreatedAt = entregueEm,
            });

            // RN-29: histórico do plano preventivo. Escrito direto porque o hook de seed não tem DI para
            // o IMaintenanceRecordService; o hook demo da `manutencao` recalcula os planos depois.
            foreach (var e in escolhidos)
            {
                if (!tipos.TryGetValue(e.Tipo, out var tipoId)) continue;
                if (registrosDeManutencao.Any(r => r.VehicleId == veiculo.Id && r.MaintenanceTypeId == tipoId
                                                   && r.PerformedAt == DateOnly.FromDateTime(entregueEm))) continue;
                registrosDeManutencao.Add(new MaintenanceRecord
                {
                    TenantId = tenantId,
                    VehicleId = veiculo.Id,
                    MaintenanceTypeId = tipoId,
                    PerformedAt = DateOnly.FromDateTime(entregueEm),
                    Mileage = kmSaida,
                    ServiceOrderId = os.Id,
                    Source = RecordSource.ServiceOrder,
                    Description = e.Descricao,
                    CreatedAt = entregueEm,
                });
            }
        }

        db.MaintenanceRecords.AddRange(registrosDeManutencao);

        // ───────────────── 3 OS abertas, em status diferentes ─────────────────
        // Escolhe veículos SEM OS entregue recente para não brigar com "uma OS aberta por veículo".
        var usadosRecentemente = osCriadas.OrderByDescending(o => o.DeliveredAt).Take(10).Select(o => o.VehicleId).ToHashSet();
        var disponiveis = veiculos.Where(v => !usadosRecentemente.Contains(v.Id)).ToList();
        if (disponiveis.Count < 3) disponiveis = veiculos;

        var abertas = new (ServiceOrderStatus Status, string Queixa, int HorasAtras, bool ClienteAguardando)[]
        {
            (ServiceOrderStatus.CheckedIn, "Barulho na frente ao frear e luz do óleo acendendo", 3, true),
            (ServiceOrderStatus.QuoteSent, "Revisão dos 40 mil e ar-condicionado fraco", 26, false),
            (ServiceOrderStatus.InProgress, "Troca de pastilhas e discos dianteiros", 50, false),
        };

        // Um veículo só pode ter UMA OS aberta (DOMINIO §3, T01): numa oficina de demonstração com
        // poucos veículos, cria menos OS abertas em vez de furar a própria regra.
        var veiculosDasAbertas = new HashSet<Guid>();

        for (var i = 0; i < abertas.Length; i++)
        {
            var (status, queixa, horas, aguardando) = abertas[i];
            var veiculo = disponiveis.FirstOrDefault(v => !veiculosDasAbertas.Contains(v.Id));
            if (veiculo is null) break;
            veiculosDasAbertas.Add(veiculo.Id);
            var recebidoEm = agora.AddHours(-horas);
            var mecanico = mecanicos.Count == 0 ? null : mecanicos[i % mecanicos.Count];
            var autor = recepcao?.Name ?? "Recepção Demo";

            var os = new ServiceOrder
            {
                TenantId = tenantId,
                Number = numero++,
                CustomerId = veiculo.CustomerId,
                VehicleId = veiculo.Id,
                BranchId = filialId,
                Status = status,
                Origin = ServiceOrderOrigin.WalkIn,
                Priority = aguardando ? ServiceOrderPriority.High : ServiceOrderPriority.Normal,
                CustomerWaiting = aguardando,
                LeadMechanicId = status == ServiceOrderStatus.CheckedIn ? null : mecanico?.Id,
                CustomerComplaint = queixa,
                MileageIn = veiculo.CurrentMileage,
                FuelLevelIn = 4,
                // A primeira fica com o check-in incompleto de propósito: é o estado que a tela
                // "Completar check-in" existe para resolver (OS-04).
                CheckInIncomplete = status == ServiceOrderStatus.CheckedIn,
                CheckedInAt = recebidoEm,
                PromisedAt = recebidoEm.AddHours(aguardando ? 4 : 24),
                Total = status == ServiceOrderStatus.InProgress ? 1049.80m : 0m,
                LaborTotal = status == ServiceOrderStatus.InProgress ? 577.39m : 0m,
                PartsTotal = status == ServiceOrderStatus.InProgress ? 472.41m : 0m,
                PaymentStatus = PaymentStatus.NotApplicable,
                LastStatusChangeAt = recebidoEm.AddHours(1),
                CreatedAt = recebidoEm,
            };
            os.AtualizarSearchText(veiculo.Plate, nomesDeClientes.GetValueOrDefault(veiculo.CustomerId), veiculo.ModelFamily);
            db.ServiceOrders.Add(os);

            AdicionarHistorico(db, os, null, ServiceOrderStatus.CheckedIn, recebidoEm, autor);
            if (status != ServiceOrderStatus.CheckedIn)
                AdicionarHistorico(db, os, ServiceOrderStatus.CheckedIn, ServiceOrderStatus.QuoteSent, recebidoEm.AddHours(1), autor);
            if (status == ServiceOrderStatus.InProgress)
            {
                AdicionarHistorico(db, os, ServiceOrderStatus.QuoteSent, ServiceOrderStatus.Approved, recebidoEm.AddHours(2), "Cliente");
                AdicionarHistorico(db, os, ServiceOrderStatus.Approved, ServiceOrderStatus.InProgress, recebidoEm.AddHours(3),
                    mecanico?.Name ?? "Mecânico Demo");
            }

            db.CheckInInspections.Add(new CheckInInspection
            {
                TenantId = tenantId,
                ServiceOrderId = os.Id,
                Mileage = veiculo.CurrentMileage,
                FuelLevel = 4,
                PerformedById = recepcao?.Id,
                PerformedAt = recebidoEm,
                CustomerPresent = true,
                CompletedAt = status == ServiceOrderStatus.CheckedIn ? null : recebidoEm.AddMinutes(15),
                CreatedAt = recebidoEm,
            });

            // Uma tentativa de contato na OS com orçamento enviado: a tela de contatos nasce com dado.
            if (status == ServiceOrderStatus.QuoteSent)
                db.ContactAttempts.Add(new ContactAttempt
                {
                    TenantId = tenantId,
                    ServiceOrderId = os.Id,
                    Channel = ContactChannel.WhatsApp,
                    Result = ContactResult.WillThink,
                    Note = "Cliente vai confirmar à tarde.",
                    ActorId = recepcao?.Id,
                    ActorName = autor,
                    CreatedAt = recebidoEm.AddHours(4),
                });
        }

        await db.SaveChangesAsync(ct);

        // A sequência de numeração continua DEPOIS da última OS semeada: sem isto, a primeira OS real
        // da oficina tentaria o número 1 e bateria no índice único (TenantId, Number).
        await AvancarSequenciaDeOsAsync(db, tenantId, numero, ct);
    }

    private static void AdicionarHistorico(AppDbContext db, ServiceOrder os, ServiceOrderStatus? de,
        ServiceOrderStatus para, DateTime quando, string autor) =>
        db.ServiceOrderStatusHistory.Add(new ServiceOrderStatusHistory
        {
            TenantId = os.TenantId,
            ServiceOrderId = os.Id,
            FromStatus = de,
            ToStatus = para,
            ActorName = autor,
            At = quando,
            CreatedAt = quando,
        });

    private static async Task<int> ProximoNumeroDeOsAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var sequencia = await db.NumberSequences.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Key == "OS", ct);
        var maior = await db.ServiceOrders.IgnoreQueryFilters()
            .Where(o => o.TenantId == tenantId)
            .Select(o => (int?)o.Number)
            .MaxAsync(ct) ?? 0;
        return Math.Max(sequencia?.NextValue ?? 1, maior + 1);
    }

    private static async Task AvancarSequenciaDeOsAsync(AppDbContext db, Guid tenantId, int proximo, CancellationToken ct)
    {
        var sequencia = await db.NumberSequences.IgnoreQueryFilters()
            .FirstOrDefaultAsync(s => s.TenantId == tenantId && s.Key == "OS", ct);
        if (sequencia is null)
        {
            db.NumberSequences.Add(new NumberSequence { TenantId = tenantId, Key = "OS", NextValue = proximo });
        }
        else if (sequencia.NextValue < proximo)
        {
            sequencia.NextValue = proximo;
        }
        await db.SaveChangesAsync(ct);
    }
}
