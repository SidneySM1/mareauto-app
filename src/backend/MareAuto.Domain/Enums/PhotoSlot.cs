namespace MareAuto.Domain.Enums;

/// <summary>
/// Posição sugerida da foto na entrada do veículo (DOMINIO §7; OS-03).
///
/// As quatro primeiras são os CANTOS, em três quartos, e são as que o wizard sugere (pedido do dono
/// em 07/12/2026). O motivo é geométrico, não estético: quatro fotos de canto cobrem os quatro lados
/// E as duas pontas do carro, enquanto quatro fotos retas (frente, traseira, lateral esquerda,
/// lateral direita) deixam justamente os cantos de fora — que é onde mora a maior parte dos amassados
/// de estacionamento e das discussões de "isso já estava assim". É o padrão de vistoria de seguradora
/// e de locadora, pelo mesmo motivo.
///
/// <see cref="Front"/>, <see cref="Rear"/>, <see cref="Left"/> e <see cref="Right"/> continuam
/// existindo: há fotos gravadas com elas (e vão continuar sendo tiradas, quando alguém quiser o
/// detalhe reto de um lado). Tirar do enum quebraria a leitura das linhas antigas — o
/// <c>Slot</c> é gravado como texto.
///
/// Nada aqui é obrigatório: a foto de entrada é opcional por padrão
/// (<c>TenantSettings.RequireCheckInPhotos = false</c>) e estes valores são GUIA, não exigência.
/// </summary>
public enum PhotoSlot
{
    /// <summary>Canto dianteiro esquerdo, em três quartos — pega frente + lateral esquerda.</summary>
    FrontLeft,

    /// <summary>Canto dianteiro direito, em três quartos — pega frente + lateral direita.</summary>
    FrontRight,

    /// <summary>Canto traseiro direito, em três quartos — pega traseira + lateral direita.</summary>
    RearRight,

    /// <summary>Canto traseiro esquerdo, em três quartos — pega traseira + lateral esquerda.</summary>
    RearLeft,

    /// <summary>Painel com o odômetro: é a prova do km de entrada.</summary>
    Dashboard,

    // ── Retas: ainda válidas, e usadas por fotos já gravadas ──
    Front,
    Rear,
    Left,
    Right,

    Damage,
    Other,
}
