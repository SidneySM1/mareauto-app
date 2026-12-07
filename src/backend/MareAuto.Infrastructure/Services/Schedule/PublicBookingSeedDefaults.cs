using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.Infrastructure.Services.Schedule;

/// <summary>
/// Padrão do link público de agendamento (AGE-06). Nasce DESLIGADO de propósito: um link público
/// ligado sem a oficina escolher serviço, tipo de veículo e para onde avisar é o tipo de coisa que
/// aparece no Instagram antes de alguém olhar.
///
/// Os tipos de veículo já vêm todos marcados (é o caso comum de um autocenter), mas a lista de
/// SERVIÇOS nasce vazia: ela é escolha explícita do dono, e "todos" não é resposta — o catálogo tem
/// item que ninguém agenda sozinho (retífica, orçamento de funilaria).
/// </summary>
public static class PublicBookingSeedDefaults
{
    /// <summary>Tipos aceitos por padrão: tudo o que uma oficina de bairro recebe.</summary>
    public static readonly IReadOnlyList<VehicleCategory> Categorias =
    [
        VehicleCategory.Car,
        VehicleCategory.Suv,
        VehicleCategory.Pickup,
        VehicleCategory.LightUtility,
        VehicleCategory.Van,
        VehicleCategory.Motorcycle,
    ];

    /// <summary>Quem fica sabendo do pedido por padrão: a Recepção (quem atende o telefone).</summary>
    public static readonly IReadOnlyList<UserRole> Papeis = [UserRole.Receptionist];

    public static PublicBookingSettings Nova(Guid tenantId)
    {
        var config = new PublicBookingSettings { TenantId = tenantId, Enabled = false };
        config.DefinirCategorias(Categorias);
        config.DefinirPapeis(Papeis);
        return config;
    }
}
