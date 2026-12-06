using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Team;

namespace MareAuto.Tests.Equipe;

/// <summary>
/// Regras de equipe (REQUISITOS EQP-01/EQP-02; API §2): Gerente não cria Owner, ninguém se rebaixa nem
/// se desativa, o último Owner ativo é intocável e o convite expira em 7 dias.
/// </summary>
public class TeamRulesTests
{
    private static AppUser Membro(UserRole papel = UserRole.Mechanic, bool ativo = true, Guid? id = null) => new()
    {
        Id = id ?? Guid.CreateVersion7(),
        TenantId = Guid.CreateVersion7(),
        Name = "Membro",
        Email = "membro@oficina.local",
        Role = papel,
        IsActive = ativo,
        PasswordHash = "hash",
    };

    // ── Gerente não cria Owner ──────────────────────────────────────────────

    [Fact]
    public void Gerente_nao_convida_owner()
    {
        Assert.Equal(TeamRuleFailure.PapelNaoPermitido, TeamRules.PodeAtribuirPapel(UserRole.Manager, UserRole.Owner));
        Assert.Equal(TeamRuleFailure.Nenhuma, TeamRules.PodeAtribuirPapel(UserRole.Owner, UserRole.Owner));
    }

    [Theory]
    [InlineData(UserRole.Manager)]
    [InlineData(UserRole.Receptionist)]
    [InlineData(UserRole.Sales)]
    public void Quem_nao_e_owner_nao_promove_ninguem_a_owner(UserRole ator)
    {
        var alvo = Membro(UserRole.Receptionist);
        var falha = TeamRules.PodeTrocarPapel(Guid.CreateVersion7(), ator, alvo, UserRole.Owner, ownersAtivos: 2);
        Assert.Equal(TeamRuleFailure.PapelNaoPermitido, falha);
    }

    [Fact]
    public void Gerente_nao_mexe_no_papel_nem_no_acesso_de_um_owner()
    {
        var owner = Membro(UserRole.Owner);
        var gerenteId = Guid.CreateVersion7();

        Assert.Equal(TeamRuleFailure.PapelNaoPermitido,
            TeamRules.PodeTrocarPapel(gerenteId, UserRole.Manager, owner, UserRole.Manager, ownersAtivos: 3));
        Assert.Equal(TeamRuleFailure.PapelNaoPermitido,
            TeamRules.PodeMudarAtivo(gerenteId, UserRole.Manager, owner, ativo: false, ownersAtivos: 3));
    }

    [Fact]
    public void Owner_promove_qualquer_papel()
    {
        var alvo = Membro(UserRole.Receptionist);
        Assert.Equal(TeamRuleFailure.Nenhuma,
            TeamRules.PodeTrocarPapel(Guid.CreateVersion7(), UserRole.Owner, alvo, UserRole.Owner, ownersAtivos: 1));
    }

    // ── Último Owner ────────────────────────────────────────────────────────

    [Fact]
    public void Ultimo_owner_ativo_nao_pode_ser_desativado()
    {
        var owner = Membro(UserRole.Owner);
        var outroOwnerId = Guid.CreateVersion7();

        Assert.Equal(TeamRuleFailure.UltimoOwner,
            TeamRules.PodeMudarAtivo(outroOwnerId, UserRole.Owner, owner, ativo: false, ownersAtivos: 1));

        // Com dois donos ativos, desativar um é permitido.
        Assert.Equal(TeamRuleFailure.Nenhuma,
            TeamRules.PodeMudarAtivo(outroOwnerId, UserRole.Owner, owner, ativo: false, ownersAtivos: 2));
    }

    [Fact]
    public void Ultimo_owner_ativo_nao_pode_ser_rebaixado()
    {
        var owner = Membro(UserRole.Owner);
        Assert.Equal(TeamRuleFailure.UltimoOwner,
            TeamRules.PodeTrocarPapel(Guid.CreateVersion7(), UserRole.Owner, owner, UserRole.Manager, ownersAtivos: 1));

        Assert.Equal(TeamRuleFailure.Nenhuma,
            TeamRules.PodeTrocarPapel(Guid.CreateVersion7(), UserRole.Owner, owner, UserRole.Manager, ownersAtivos: 2));
    }

    [Fact]
    public void Owner_inativo_nao_conta_para_a_regra_do_ultimo_owner()
    {
        // Reativar um owner inativo não dispara a regra (a contagem de ativos não cai).
        var ownerInativo = Membro(UserRole.Owner, ativo: false);
        Assert.Equal(TeamRuleFailure.Nenhuma,
            TeamRules.PodeMudarAtivo(Guid.CreateVersion7(), UserRole.Owner, ownerInativo, ativo: true, ownersAtivos: 1));
    }

    // ── Si mesmo ────────────────────────────────────────────────────────────

    [Fact]
    public void Ninguem_desativa_a_si_mesmo()
    {
        var eu = Membro(UserRole.Manager);
        Assert.Equal(TeamRuleFailure.AlvoProprio,
            TeamRules.PodeMudarAtivo(eu.Id, UserRole.Manager, eu, ativo: false, ownersAtivos: 2));
    }

    [Fact]
    public void Ninguem_muda_o_proprio_papel()
    {
        var eu = Membro(UserRole.Owner);
        Assert.Equal(TeamRuleFailure.AlvoProprio,
            TeamRules.PodeTrocarPapel(eu.Id, UserRole.Owner, eu, UserRole.Manager, ownersAtivos: 3));
    }

    [Fact]
    public void Papel_igual_ao_atual_nao_e_mudanca_e_passa()
    {
        var eu = Membro(UserRole.Owner);
        Assert.Equal(TeamRuleFailure.Nenhuma,
            TeamRules.PodeTrocarPapel(eu.Id, UserRole.Owner, eu, UserRole.Owner, ownersAtivos: 1));
    }

    // ── Convite ─────────────────────────────────────────────────────────────

    [Fact]
    public void Convite_sem_senha_e_com_token_dentro_do_prazo_fica_pendente()
    {
        var agora = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var convidado = Membro();
        convidado.PasswordHash = null;
        convidado.InviteTokenHash = new string('a', 64);
        convidado.InviteExpiresAt = agora.AddDays(7);

        Assert.True(TeamRules.ConvitePendente(convidado));
        Assert.False(TeamRules.ConviteVencido(convidado, agora));
        Assert.Equal(MembroStatus.ConvitePendente, TeamRules.Status(convidado, agora));
        Assert.Equal(TeamRuleFailure.Nenhuma, TeamRules.PodeMexerNoConvite(convidado));
    }

    [Fact]
    public void Convite_com_prazo_passado_ou_sem_prazo_esta_vencido()
    {
        var agora = new DateTime(2026, 12, 6, 12, 0, 0, DateTimeKind.Utc);
        var vencido = Membro();
        vencido.PasswordHash = null;
        vencido.InviteTokenHash = new string('b', 64);
        vencido.InviteExpiresAt = agora.AddMinutes(-1);

        Assert.True(TeamRules.ConviteVencido(vencido, agora));
        Assert.Equal(MembroStatus.ConviteVencido, TeamRules.Status(vencido, agora));
        // Vencido ainda é "pendente" para efeito de reenviar/cancelar: é justamente o caso de uso.
        Assert.Equal(TeamRuleFailure.Nenhuma, TeamRules.PodeMexerNoConvite(vencido));

        vencido.InviteExpiresAt = null;
        Assert.True(TeamRules.ConviteVencido(vencido, agora));
    }

    [Fact]
    public void Quem_ja_aceitou_nao_tem_convite_para_reenviar_ou_cancelar()
    {
        var agora = DateTime.UtcNow;
        var aceito = Membro();
        aceito.InviteTokenHash = null;

        Assert.False(TeamRules.ConvitePendente(aceito));
        Assert.Equal(MembroStatus.Ativo, TeamRules.Status(aceito, agora));
        Assert.Equal(TeamRuleFailure.ConviteJaAceito, TeamRules.PodeMexerNoConvite(aceito));
    }

    [Fact]
    public void Membro_desativado_aparece_como_inativo()
    {
        var agora = DateTime.UtcNow;
        Assert.Equal(MembroStatus.Inativo, TeamRules.Status(Membro(ativo: false), agora));
    }
}
