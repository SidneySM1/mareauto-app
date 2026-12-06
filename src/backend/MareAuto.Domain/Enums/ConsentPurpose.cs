namespace MareAuto.Domain.Enums;

/// <summary>
/// Finalidade do consentimento (DOMINIO §7; RN-08). <see cref="Transactional"/> cobre os avisos do
/// próprio serviço (check-in, orçamento, pronto, entrega, pesquisa) e NASCE concedido por execução do
/// contrato — por isso não bloqueia o check-in. <see cref="Marketing"/> (Radar, manutenção preventiva,
/// garantia a expirar, aniversário) é opt-in explícito.
/// </summary>
public enum ConsentPurpose
{
    Transactional,
    Marketing,
}
