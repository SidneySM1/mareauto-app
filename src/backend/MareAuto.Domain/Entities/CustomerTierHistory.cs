using MareAuto.Domain.Common;

namespace MareAuto.Domain.Entities;

/// <summary>
/// O que mudou no nível de um cliente, e por quê (NIVEIS §1.1). Alimenta o <c>historico</c> de
/// <c>GET /api/niveis/clientes/{clienteId}</c> e o relatório de migração entre degraus.
///
/// <b>O motivo é TEXTO, não o id da regra</b>: a régua muda com o tempo. Guardar só "subiu para o
/// degrau X" deixaria o histórico sem sentido depois que a oficina reescrevesse a condição — "4
/// serviços em 12 meses" continua explicando a decisão daquele dia. É o que
/// <c>RegrasDeNivel.Descrever</c> produz.
///
/// <b>Uma tabela para as DUAS marcas</b> (degrau e Cliente+), separadas por <see cref="Kind"/>.
/// NIVEIS §1.1 descreve só as colunas do degrau, mas §2.3 exige que marcar e desmarcar VIP "fique no
/// histórico e na auditoria", e API §25.2 devolve UM array <c>historico</c>. Duas tabelas obrigariam
/// a intercalar duas consultas na mão para montar uma lista ordenada por data — por isso
/// <see cref="FromTierId"/> e <see cref="ToTierId"/> são opcionais: numa linha de VIP não há degrau.
/// </summary>
public class CustomerTierHistory : TenantEntity
{
    /// <summary>Linha de mudança de DEGRAU.</summary>
    public const string TipoDegrau = "Degrau";

    /// <summary>Linha de mudança da marca Cliente+.</summary>
    public const string TipoVip = "Vip";

    public const int TamanhoMotivo = 400;

    public Guid CustomerId { get; set; }

    /// <summary><see cref="TipoDegrau"/> ou <see cref="TipoVip"/>.</summary>
    public string Kind { get; set; } = TipoDegrau;

    /// <summary>Degrau de onde saiu; <c>null</c> na primeira classificação e nas linhas de VIP.</summary>
    public Guid? FromTierId { get; set; }

    /// <summary>Degrau para onde foi; <c>null</c> nas linhas de VIP.</summary>
    public Guid? ToTierId { get; set; }

    /// <summary>Estado da marca Cliente+ DEPOIS da mudança; <c>null</c> nas linhas de degrau.</summary>
    public bool? VipAfter { get; set; }

    /// <summary>Texto gerado ("6 serviços em 12 meses") ou o motivo digitado no override manual.</summary>
    public string Reason { get; set; } = string.Empty;

    /// <summary><c>true</c> = o worker decidiu; <c>false</c> = uma pessoa decidiu.</summary>
    public bool Automatic { get; set; }

    /// <summary>Quem decidiu; <c>null</c> no automático.</summary>
    public Guid? ActorId { get; set; }

    /// <summary>Nome do ator na hora da decisão (o usuário pode sair da oficina depois).</summary>
    public string? ActorName { get; set; }

    public DateTime ChangedAt { get; set; } = DateTime.UtcNow;

    /// <summary>Subiu de degrau (ordem maior). Precisa das ordens, que a consulta resolve.</summary>
    public bool EhDeVip => Kind == TipoVip;
}
