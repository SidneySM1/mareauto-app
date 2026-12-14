using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Vehicles;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Tests.Veiculos;

/// <summary>
/// VEI-09: qual foto REAL representa o carro.
///
/// A regra erra sozinha de jeitos que ninguém percebe olhando a tela: se a ENTRADA mais nova não
/// mandar, a ficha congela num carro de três anos atrás; se o ÂNGULO não mandar dentro da entrada,
/// o retrato vira a última foto que o celular terminou de subir — que no padrão de quatro cantos é
/// a traseira esquerda, e com o painel na jogada seria uma foto de odômetro.
///
/// <para>
/// Em 13/12/2026 ela deixou de EXCLUIR: foto de qualquer etapa vale, e painel/avaria passaram de
/// proibidos a último caso. O motivo foi um relato do dono — carro com foto aparecendo com a
/// ilustração da Wikipedia, na ficha e na lista. Mostrar o carro errado é pior que mostrar o carro
/// certo de um ângulo ruim.
/// </para>
/// </summary>
public class FotoDoVeiculoEscolhaTests
{
    private static FotoDoVeiculo.Candidata Foto(PhotoSlot? slot, Guid os, int minutos, int numero = 1) =>
        new(Guid.CreateVersion7(), $"tenants/x/os/{slot}-{minutos}.jpg", slot, os,
            numero, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc).AddMinutes(minutos));

    [Fact]
    public void Painel_e_avaria_ficam_no_fim_da_fila_do_retrato()
    {
        // `Elegivel` deixou de ser um VETO e virou o primeiro critério de ordem (13/12/2026): com
        // qualquer exterior disponível, painel e avaria perdem; sem nenhum, eles valem como retrato.

        Assert.False(FotoDoVeiculo.Elegivel(PhotoSlot.Dashboard));
        Assert.False(FotoDoVeiculo.Elegivel(PhotoSlot.Damage));

        // Todo o resto serve, inclusive foto sem ângulo declarado.
        Assert.True(FotoDoVeiculo.Elegivel(PhotoSlot.FrontLeft));
        Assert.True(FotoDoVeiculo.Elegivel(PhotoSlot.Other));
        Assert.True(FotoDoVeiculo.Elegivel(null));
    }

    [Fact]
    public void Canto_dianteiro_vem_antes_de_lateral_e_de_foto_sem_angulo()
    {
        Assert.True(FotoDoVeiculo.Posto(PhotoSlot.FrontLeft) < FotoDoVeiculo.Posto(PhotoSlot.Left));
        Assert.True(FotoDoVeiculo.Posto(PhotoSlot.FrontRight) < FotoDoVeiculo.Posto(PhotoSlot.RearLeft));
        Assert.True(FotoDoVeiculo.Posto(PhotoSlot.Rear) < FotoDoVeiculo.Posto(null));
        // "Other" é "não é nenhuma dessas": fica junto com quem não declarou.
        Assert.Equal(FotoDoVeiculo.Posto(null), FotoDoVeiculo.Posto(PhotoSlot.Other));
    }

    [Fact]
    public void Dentro_da_entrada_manda_o_angulo_e_nao_a_ultima_foto_enviada()
    {
        var entrada = Guid.CreateVersion7();
        var escolhida = FotoDoVeiculo.Melhor([
            Foto(PhotoSlot.FrontLeft, entrada, 0),
            Foto(PhotoSlot.RearLeft, entrada, 3),   // subiu por último
            Foto(PhotoSlot.Dashboard, entrada, 4),  // subiu depois de todas, e é odômetro
        ]);

        Assert.Equal(PhotoSlot.FrontLeft, escolhida!.Value.Slot);
    }

    [Fact]
    public void A_entrada_mais_nova_ganha_mesmo_com_angulo_pior()
    {
        var antiga = Guid.CreateVersion7();
        var nova = Guid.CreateVersion7();

        var escolhida = FotoDoVeiculo.Melhor([
            Foto(PhotoSlot.FrontLeft, antiga, 0),    // o melhor ângulo, mas de uma entrada velha
            Foto(PhotoSlot.RearLeft, nova, 500),
        ]);

        // O carro muda: roda nova, amassado novo, outra cor. Retrato velho em ângulo bonito é pior
        // que retrato novo em ângulo torto.
        Assert.Equal(nova, escolhida!.Value.OsId);
    }

    [Fact]
    public void Sem_foto_nenhuma_nao_inventa_retrato()
    {
        Assert.Null(FotoDoVeiculo.Melhor([]));
    }

    [Fact]
    public void So_painel_e_avaria_viram_retrato_em_ultimo_caso()
    {
        // MUDOU EM 13/12/2026. Painel e avaria eram PROIBIDOS como retrato, e o resultado era carro
        // COM foto aparecendo com a ilustração genérica da Wikipedia. O dono: "quero que mostre a
        // foto real quando tem, seja da entrada ou de onde for, qualquer foto que o veículo tenha".
        //
        // Um close de painel é um retrato ruim; a ilustração de um carro que não é o dele é pior.
        var entrada = Guid.CreateVersion7();
        var escolhida = FotoDoVeiculo.Melhor([Foto(PhotoSlot.Dashboard, entrada, 0), Foto(PhotoSlot.Damage, entrada, 1)]);

        Assert.NotNull(escolhida);
    }

    [Fact]
    public void Mas_qualquer_foto_de_fora_ganha_do_painel()
    {
        // Último caso é último caso: havendo exterior, é ele que identifica o carro na lista.
        var entrada = Guid.CreateVersion7();
        var escolhida = FotoDoVeiculo.Melhor([
            Foto(PhotoSlot.Dashboard, entrada, 10),  // mais recente, e perde mesmo assim
            Foto(PhotoSlot.Left, entrada, 0),
        ]);

        Assert.Equal(PhotoSlot.Left, escolhida!.Value.Slot);
    }
}

/// <summary>O recálculo contra o banco: é ele que roda quando uma foto de entrada entra ou sai.</summary>
public class FotoDoVeiculoRecalculoTests : IDisposable
{
    private sealed class TenantFake : ICurrentTenant
    {
        public Guid? TenantId { get; set; }
        public Guid? BranchId { get; set; }
        public Guid? UserId { get; set; }
        public string? Role { get; set; }
        public string? UserName { get; set; }
        public string? Email { get; set; }
        public bool IsAuthenticated => UserId is not null;
    }

    private readonly SqliteConnection _conn;
    private readonly TenantFake _tenant = new();
    private readonly Guid _oficina = Guid.CreateVersion7();
    private readonly Guid _veiculoId = Guid.CreateVersion7();
    private readonly Guid _osAntiga = Guid.CreateVersion7();
    private readonly Guid _osNova = Guid.CreateVersion7();

    public FotoDoVeiculoRecalculoTests()
    {
        _conn = new SqliteConnection("DataSource=:memory:");
        _conn.Open();
        _tenant.TenantId = _oficina;

        using var db = Novo();
        db.Database.EnsureCreated();
        db.Tenants.Add(new Tenant { Id = _oficina, Name = "Maré Auto", Slug = "mare" });

        var cliente = new Customer { TenantId = _oficina, Name = "Sidney Mota", Phone = "5585999990000" };
        db.Customers.Add(cliente);

        db.Vehicles.Add(new Vehicle
        {
            Id = _veiculoId,
            TenantId = _oficina,
            CustomerId = cliente.Id,
            Brand = "Honda",
            Model = "Civic Sed. LXL 1.8",
            ModelFamily = "Civic",
            ModelYear = 2008,
            Plate = "ABC1D23",
        });

        db.ServiceOrders.Add(Os(_osAntiga, 1180, cliente.Id));
        db.ServiceOrders.Add(Os(_osNova, 1240, cliente.Id));
        db.SaveChanges();
    }

    private ServiceOrder Os(Guid id, int numero, Guid clienteId) => new()
    {
        Id = id,
        TenantId = _oficina,
        Number = numero,
        CustomerId = clienteId,
        VehicleId = _veiculoId,
        Status = ServiceOrderStatus.Delivered,
        Origin = ServiceOrderOrigin.WalkIn,
        CustomerComplaint = "revisão",
    };

    private AppDbContext Novo() =>
        new(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_conn).Options, _tenant);

    private Attachment Anexo(Guid osId, PhotoSlot? slot, int minutos, string chave,
        AttachmentStage stage = AttachmentStage.CheckIn, UploadStatus status = UploadStatus.Uploaded) => new()
    {
        TenantId = _oficina,
        EntityType = nameof(ServiceOrder),
        EntityId = osId,
        ServiceOrderId = osId,
        Kind = AttachmentKind.Photo,
        Stage = stage,
        Slot = slot,
        FileName = $"{chave}.jpg",
        ContentType = "image/jpeg",
        SizeBytes = 1024,
        StorageKey = chave,
        UploadStatus = status,
        TakenAt = new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc).AddMinutes(minutos),
    };

    [Fact]
    public async Task Grava_a_melhor_foto_da_entrada_mais_recente()
    {
        await using (var db = Novo())
        {
            db.Attachments.Add(Anexo(_osAntiga, PhotoSlot.FrontLeft, 0, "velha-frente"));
            db.Attachments.Add(Anexo(_osNova, PhotoSlot.RearLeft, 500, "nova-traseira"));
            db.Attachments.Add(Anexo(_osNova, PhotoSlot.FrontRight, 505, "nova-frente"));
            await db.SaveChangesAsync();

            Assert.True(await FotoDoVeiculo.RecalcularAsync(db, _oficina, _veiculoId));
            await db.SaveChangesAsync();
        }

        await using var conferir = Novo();
        var v = await conferir.Vehicles.FirstAsync(x => x.Id == _veiculoId);
        Assert.Equal("nova-frente", v.PhotoStorageKey);
        Assert.NotNull(v.PhotoAttachmentId);
    }

    [Fact]
    public async Task Foto_removida_nao_volta_como_retrato()
    {
        // O filtro global do contexto é SÓ de tenant: DeletedAt entra à mão na consulta. Sem isso,
        // apagar a foto na OS deixaria ela estampada na ficha do carro para sempre.
        await using var db = Novo();
        var unica = Anexo(_osNova, PhotoSlot.FrontLeft, 500, "unica");
        db.Attachments.Add(unica);
        await db.SaveChangesAsync();

        await FotoDoVeiculo.RecalcularAsync(db, _oficina, _veiculoId);
        await db.SaveChangesAsync();
        Assert.Equal("unica", (await db.Vehicles.FirstAsync(x => x.Id == _veiculoId)).PhotoStorageKey);

        unica.DeletedAt = DateTime.UtcNow;
        await db.SaveChangesAsync();

        Assert.True(await FotoDoVeiculo.RecalcularAsync(db, _oficina, _veiculoId));
        await db.SaveChangesAsync();
        Assert.Null((await db.Vehicles.FirstAsync(x => x.Id == _veiculoId)).PhotoStorageKey);
    }

    [Fact]
    public async Task Foto_ainda_subindo_nao_vale_mas_foto_de_outra_etapa_VALE()
    {
        // MUDOU EM 13/12/2026. Só foto de CHECK-IN virava retrato, e carro fotografado apenas
        // durante o serviço ficava com a ilustração do modelo — foto existia e a tela dizia que
        // não. Pedido do dono: "qualquer foto que o veículo tenha".
        //
        // O que NÃO mudou: foto ainda subindo (`Pending`) continua fora. Ela não tem arquivo no
        // storage, então viraria um retrato quebrado.
        await using var db = Novo();
        db.Attachments.Add(Anexo(_osNova, PhotoSlot.FrontLeft, 500, "subindo", status: UploadStatus.Pending));
        db.Attachments.Add(Anexo(_osNova, PhotoSlot.FrontRight, 501, "execucao", stage: AttachmentStage.Execution));
        await db.SaveChangesAsync();

        Assert.True(await FotoDoVeiculo.RecalcularAsync(db, _oficina, _veiculoId));
        Assert.Equal("execucao", (await db.Vehicles.FirstAsync(x => x.Id == _veiculoId)).PhotoStorageKey);
    }

    [Fact]
    public async Task Entre_a_de_entrada_e_a_de_execucao_da_MESMA_OS_a_entrada_ganha()
    {
        // A foto de check-in nasceu para ser esta imagem: o carro inteiro, nos quatro cantos. A de
        // execução costuma ser um detalhe de peça.
        await using var db = Novo();
        db.Attachments.Add(Anexo(_osNova, PhotoSlot.Left, 500, "da-entrada"));
        db.Attachments.Add(Anexo(_osNova, PhotoSlot.FrontLeft, 501, "da-execucao", stage: AttachmentStage.Execution));
        await db.SaveChangesAsync();

        Assert.True(await FotoDoVeiculo.RecalcularAsync(db, _oficina, _veiculoId));
        Assert.Equal("da-entrada", (await db.Vehicles.FirstAsync(x => x.Id == _veiculoId)).PhotoStorageKey);
    }

    [Fact]
    public async Task Imagem_trocada_a_mao_nao_e_sobrescrita_pela_proxima_entrada()
    {
        // VEI-08: alguém escolheu aquela foto. A entrada de amanhã não desfaz escolha de gente.
        await using var db = Novo();
        var v = await db.Vehicles.FirstAsync(x => x.Id == _veiculoId);
        v.PreviewImageOverridden = true;
        v.PhotoStorageKey = "escolhida-a-mao";
        db.Attachments.Add(Anexo(_osNova, PhotoSlot.FrontLeft, 500, "da-entrada"));
        await db.SaveChangesAsync();

        Assert.False(await FotoDoVeiculo.RecalcularAsync(db, _oficina, _veiculoId));
        Assert.Equal("escolhida-a-mao", (await db.Vehicles.FirstAsync(x => x.Id == _veiculoId)).PhotoStorageKey);
    }

    [Fact]
    public async Task Carro_de_outra_oficina_nunca_entra()
    {
        // O recálculo recebe o tenant: pedir o veículo da oficina A com o tenant da B não pode
        // devolver nada, mesmo com o contexto recortado em A.
        await using var db = Novo();
        db.Attachments.Add(Anexo(_osNova, PhotoSlot.FrontLeft, 500, "nossa"));
        await db.SaveChangesAsync();

        Assert.False(await FotoDoVeiculo.RecalcularAsync(db, Guid.CreateVersion7(), _veiculoId));
        Assert.Null((await db.Vehicles.FirstAsync(x => x.Id == _veiculoId)).PhotoStorageKey);
    }

    public void Dispose() => _conn.Dispose();
}
