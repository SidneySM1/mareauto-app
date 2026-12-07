using MareAuto.Domain.Entities;

namespace MareAuto.Infrastructure.Services.Settings;

/// <summary>Baia a criar ou editar (aba Baias e horários — TELAS §3.29).</summary>
public sealed class BaiaParaSalvar
{
    public string? Nome { get; init; }

    /// <summary><c>Lift</c>, <c>Pit</c>, <c>Alignment</c>, <c>Floor</c>, <c>Outdoor</c>, <c>Bodyshop</c>.</summary>
    public string? Tipo { get; init; }
    public bool? Ativa { get; init; }
    public int? Ordem { get; init; }
}

/// <summary>Um dia da semana do horário de funcionamento.</summary>
public sealed class HorarioParaSalvar
{
    /// <summary>0 = domingo … 6 = sábado.</summary>
    public int DiaSemana { get; init; }
    public bool Fechado { get; init; }

    /// <summary>"HH:mm"; nulo quando fechado.</summary>
    public string? Abre { get; init; }
    public string? Fecha { get; init; }
    public string? AlmocoInicio { get; init; }
    public string? AlmocoFim { get; init; }
}

/// <summary>Resultado das operações de baia.</summary>
public sealed record ResultadoDeBaia(bool Ok, Bay? Baia, ConfiguracaoErro? Erro = null, IReadOnlyList<string>? Avisos = null)
{
    public static ResultadoDeBaia Falha(ConfiguracaoErro erro) => new(false, null, erro);
}

/// <summary>Os 7 dias do horário de funcionamento e quantos foram criados nesta chamada.</summary>
public sealed record ResultadoDeHorarios(IReadOnlyList<WorkingHours> Dias, int Criados);

/// <summary>
/// Baias e horário de funcionamento vistos pela tela de Configurações (API §3:
/// <c>/api/configuracoes/baias</c> e <c>/api/configuracoes/horarios</c>).
///
/// As entidades (<c>Bay</c>, <c>WorkingHours</c>) são do módulo <c>agenda</c> (DOMINIO §2.9), que
/// não publicou serviço de CRUD para elas — só a leitura em <c>IAvailabilityService</c> e os padrões
/// em <c>AgendaSeedDefaults</c>. Este serviço é a escrita que faltava, e o "restaurar padrão"
/// reaproveita <c>AgendaSeedDefaults</c> em vez de ter uma segunda lista de baias que sairia do ar
/// na primeira mudança (anotado para o integrador: candidato a virar <c>IAgendaSetupService</c> no
/// módulo agenda quando ele ganhar escrita própria).
/// </summary>
public interface IBaiasEHorariosService
{
    Task<IReadOnlyList<Bay>> ListarBaiasAsync(Guid tenantId, bool apenasAtivas, CancellationToken ct);

    Task<ResultadoDeBaia> CriarBaiaAsync(Guid tenantId, BaiaParaSalvar pedido, CancellationToken ct);

    Task<ResultadoDeBaia> AtualizarBaiaAsync(Guid tenantId, Guid baiaId, BaiaParaSalvar pedido, CancellationToken ct);

    /// <summary>
    /// Remove a baia. Baia com agendamento no histórico é DESATIVADA, não excluída — apagar
    /// levaria o nome da coluna da agenda de meses atrás junto.
    /// </summary>
    Task<ResultadoDeBaia> RemoverBaiaAsync(Guid tenantId, Guid baiaId, CancellationToken ct);

    /// <summary>
    /// Os 7 dias, criando os que faltarem a partir do padrão da agenda. <c>Criados</c> diz quantos
    /// nasceram agora: só com ele &gt; 0 o endpoint precisa comitar — num <c>GET</c> comum a leitura
    /// não abre transação.
    /// </summary>
    Task<ResultadoDeHorarios> ListarHorariosAsync(Guid tenantId, Guid? filialId, CancellationToken ct);

    /// <summary>Grava os dias enviados (um PUT pode trazer de 1 a 7).</summary>
    Task<ResultadoDeConfiguracao> SalvarHorariosAsync(
        Guid tenantId, Guid? filialId, IReadOnlyList<HorarioParaSalvar>? dias, CancellationToken ct);

    /// <summary>
    /// "Restaurar padrão": recria as baias e os dias que faltam a partir de
    /// <c>AgendaSeedDefaults</c>. Não sobrescreve o que a oficina ajustou.
    /// </summary>
    Task<(int BaiasCriadas, int DiasCriados)> RestaurarPadraoAsync(Guid tenantId, Guid? filialId, CancellationToken ct);
}
