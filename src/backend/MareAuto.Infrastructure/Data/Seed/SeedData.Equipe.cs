using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Security;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data.Seed;

/// <summary>
/// Seed do módulo <c>equipe</c> (PLANO §3.2/§4.1), registrado em <c>AddEquipe()</c> na lista
/// <see cref="SeedData.Demo"/>. Idempotente: roda a cada arranque com <c>Seed:Demo=true</c>.
///
/// A fundação JÁ cria o Owner <c>rubens@mareauto.site</c> e um usuário por papel
/// (<see cref="SeedData.UsuariosDemo"/>: gerente@, recepcao@, comercial@, mecanico@, auxiliar@,
/// financeiro@, estoque@ — mesma senha <see cref="SeedData.DemoSenha"/>), então aqui NÃO se repete isso:
/// só o que falta para a tela <c>/equipe</c> nascer com os quatro estados do Badge visíveis
/// (Ativo, Inativo, Convite pendente, Convite vencido) e com telefone/cor/comissão preenchidos.
/// </summary>
public static partial class SeedData
{
    /// <summary>Membros extra do demo: (prefixo, nome, papel, estado) — cada um existe para um estado da lista.</summary>
    private enum EstadoDemo { ConvitePendente, ConviteVencido, Inativo }

    private static readonly (string Prefixo, string Nome, UserRole Papel, EstadoDemo Estado)[] MembrosDeEstadoDemo =
    [
        // Nomes de gente, como em `UsuariosDemo`: o ESTADO (convite pendente, vencido, inativo) é o
        // que a lista precisa mostrar, e ela já o mostra na tarja — não no nome da pessoa.
        ("convidado", "Bruna Castro", UserRole.Receptionist, EstadoDemo.ConvitePendente),
        ("convite.vencido", "Tiago Moreira", UserRole.Mechanic, EstadoDemo.ConviteVencido),
        ("inativo", "Eduardo Pinto", UserRole.Stock, EstadoDemo.Inativo),
    ];

    /// <summary>Telefone e comissão por papel, para o demo não ficar com a coluna toda vazia.</summary>
    private static readonly Dictionary<UserRole, (string Telefone, decimal? Comissao)> DadosDemoPorPapel = new()
    {
        [UserRole.Owner] = ("5585999990000", null),
        [UserRole.Manager] = ("5585999990001", null),
        [UserRole.Receptionist] = ("5585999990002", null),
        [UserRole.Sales] = ("5585999990003", 3m),
        [UserRole.Mechanic] = ("5585999990004", 10m),
        [UserRole.MechanicAssistant] = ("5585999990005", 5m),
        [UserRole.Finance] = ("5585999990006", null),
        [UserRole.Stock] = ("5585999990007", null),
    };

    /// <summary>
    /// Completa os usuários demo (telefone, comissão, especialidades) e acrescenta os três membros que
    /// exercitam os estados de convite/inativo. Nunca mexe em quem já tem o campo preenchido — o seed
    /// roda a cada arranque e não pode desfazer o que o usuário editou na tela.
    /// </summary>
    public static async Task SeedEquipeDemoAsync(AppDbContext db, Guid tenantId, CancellationToken ct)
    {
        var senhas = new PasswordService();
        var filial = await db.Branches.IgnoreQueryFilters()
            .Where(b => b.TenantId == tenantId && b.IsDefault)
            .Select(b => (Guid?)b.Id)
            .FirstOrDefaultAsync(ct);

        var membros = await db.AppUsers.IgnoreQueryFilters().Where(u => u.TenantId == tenantId).ToListAsync(ct);

        foreach (var u in membros)
        {
            if (!DadosDemoPorPapel.TryGetValue(u.Role, out var dados)) continue;
            u.Phone ??= dados.Telefone;
            u.DefaultCommissionPercent ??= dados.Comissao;
            if (u.Role == UserRole.Mechanic) u.Specialties ??= ["Freios", "Suspensão", "Motor"];
            if (u.Role == UserRole.MechanicAssistant) u.Specialties ??= ["Troca de óleo", "Pneus"];
        }

        var existentes = membros.Select(u => u.Email).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var agora = DateTime.UtcNow;

        // Nome de placeholder de quem já existe ("Convidado Demo", "Inativo Demo") vira nome de
        // gente, pelo mesmo motivo de `SeedData.UsuariosDemo`: a criação abaixo é idempotente por
        // e-mail, então um demo antigo ficaria para sempre com o rótulo no lugar do nome. O e-mail,
        // que é o login, nunca muda.
        var nomesNovos = MembrosDeEstadoDemo.ToDictionary(x => $"{x.Prefixo}@{DemoDominio}", x => x.Nome, StringComparer.OrdinalIgnoreCase);
        foreach (var u in membros)
            if (u.Name.EndsWith(" Demo", StringComparison.Ordinal) && nomesNovos.TryGetValue(u.Email, out var nomeNovo))
            {
                u.Name = nomeNovo;
                u.UpdatedAt = agora;
            }


        foreach (var (prefixo, nome, papel, estado) in MembrosDeEstadoDemo)
        {
            var email = $"{prefixo}@{DemoDominio}";
            if (existentes.Contains(email)) continue;

            var u = new AppUser
            {
                TenantId = tenantId,
                Name = nome,
                Email = email,
                Role = papel,
                BranchId = filial,
                Phone = DadosDemoPorPapel.TryGetValue(papel, out var d) ? d.Telefone : null,
                CalendarColor = "#475467",
                IsActive = estado != EstadoDemo.Inativo,
                NotifyByWhatsApp = true,
            };

            switch (estado)
            {
                case EstadoDemo.ConvitePendente:
                    // Token de convite só com o hash: o link original não é recuperável, e é isso mesmo —
                    // a tela oferece "Reenviar convite", que gera um token novo.
                    u.InviteTokenHash = senhas.NovoToken().Hash;
                    u.InviteExpiresAt = agora.Add(ValidadeDoConvite);
                    break;
                case EstadoDemo.ConviteVencido:
                    u.InviteTokenHash = senhas.NovoToken().Hash;
                    u.InviteExpiresAt = agora.AddDays(-2);
                    break;
                case EstadoDemo.Inativo:
                    u.PasswordHash = senhas.Hash(u, DemoSenha);
                    u.LastLoginAt = agora.AddDays(-45);
                    break;
            }

            db.AppUsers.Add(u);
        }

        await db.SaveChangesAsync(ct);
    }
}
