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
/// A regra tem duas metades, e as duas erram sozinhas de um jeito que ninguém percebe olhando a
/// tela: se a ENTRADA mais nova não mandar, a ficha congela num carro de três anos atrás; se o
/// ÂNGULO não mandar dentro da entrada, o retrato vira a última foto que o celular terminou de
/// subir — que no padrão de quatro cantos é a traseira esquerda, e com o painel na jogada seria uma
/// foto de odômetro.
/// </summary>
public class FotoDoVeiculoEscolhaTests
{
    private static FotoDoVeiculo.Candidata Foto(PhotoSlot? slot, Guid os, int minutos, int numero = 1) =>
        new(Guid.CreateVersion7(), $"tenants/x/os/{slot}-{minutos}.jpg", slot, os,
            numero, new DateTime(2026, 12, 1, 8, 0, 0, DateTimeKind.Utc).AddMinutes(minutos));

    [Fact]
    public void Painel_e_avaria_nunca_viram_retrato()
    {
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
    public void Sem_candidata_que_sirva_nao_inventa_retrato()
    {
        var entrada = Guid.CreateVersion7();

        Assert.Null(FotoDoVeiculo.Melhor([]));
        Assert.Null(FotoDoVeiculo.Melhor([Foto(PhotoSlot.Dashboard, entrada, 0), Foto(PhotoSlot.Damage, entrada, 1)]));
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
    public async Task Foto_ainda_subindo_e_foto_de_outra_etapa_nao_valem()
    {
        await using var db = Novo();
        db.Attachments.Add(Anexo(_osNova, PhotoSlot.FrontLeft, 500, "subindo", status: UploadStatus.Pending));
        db.Attachments.Add(Anexo(_osNova, PhotoSlot.FrontRight, 501, "execucao", stage: AttachmentStage.Execution));
        await db.SaveChangesAsync();

        Assert.False(await FotoDoVeiculo.RecalcularAsync(db, _oficina, _veiculoId));
        Assert.Null((await db.Vehicles.FirstAsync(x => x.Id == _veiculoId)).PhotoStorageKey);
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
