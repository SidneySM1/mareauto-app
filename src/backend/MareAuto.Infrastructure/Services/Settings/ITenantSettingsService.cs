using MareAuto.Domain.Entities;

namespace MareAuto.Infrastructure.Services.Settings;

/// <summary>Oficina + parâmetros de um tenant, já garantidos (a linha de settings nasce se faltar).</summary>
/// <param name="Oficina">Linha de <c>tenants</c>.</param>
/// <param name="Parametros">Linha de <c>tenant_settings</c>.</param>
/// <param name="Criada">
/// Os parâmetros acabaram de nascer nesta chamada (tenant provisionado antes de a linha existir):
/// quem leu precisa comitar para a próxima leitura não criar de novo.
/// </param>
public sealed record ConfiguracaoDaOficina(Tenant Oficina, TenantSettings Parametros, bool Criada = false);

/// <summary>Resultado de uma gravação de configuração.</summary>
/// <param name="Ok">Deu certo.</param>
/// <param name="Avisos">Avisos não bloqueantes (ex.: "Filiais é P2 e ainda não muda nada na tela").</param>
/// <param name="Mudancas">Campo → "antes → depois", o que vai para o <c>ActivityLog</c>.</param>
/// <param name="Erro">Erro de negócio.</param>
public sealed record ResultadoDeConfiguracao(
    bool Ok,
    IReadOnlyList<string> Avisos,
    IReadOnlyDictionary<string, string> Mudancas,
    ConfiguracaoErro? Erro = null)
{
    public static ResultadoDeConfiguracao Falha(ConfiguracaoErro erro) =>
        new(false, [], new Dictionary<string, string>(), erro);

    public static ResultadoDeConfiguracao Sucesso(
        IReadOnlyDictionary<string, string>? mudancas = null, IReadOnlyList<string>? avisos = null) =>
        new(true, avisos ?? [], mudancas ?? new Dictionary<string, string>());
}

/// <summary>Dados da aba Oficina (API §3: nome, fantasia, CNPJ, endereço, telefone, fuso, logo).</summary>
public sealed class OficinaParaSalvar
{
    public string? Nome { get; init; }
    public string? NomeFantasia { get; init; }
    public string? Cnpj { get; init; }
    public string? Telefone { get; init; }
    public string? Email { get; init; }
    public string? LogoUrl { get; init; }
    public string? Timezone { get; init; }
    public string? Logradouro { get; init; }
    public string? Numero { get; init; }
    public string? Complemento { get; init; }
    public string? Bairro { get; init; }
    public string? Cidade { get; init; }
    public string? Uf { get; init; }
    public string? Cep { get; init; }
}

/// <summary>Aba Módulos (API §3) — as flags de REQUISITOS §1. Nulo = não mexer.</summary>
public sealed class ModulosParaSalvar
{
    public bool? Estoque { get; init; }
    public bool? Financeiro { get; init; }
    public bool? Comissao { get; init; }
    public bool? Pesquisa { get; init; }
    public bool? Radar { get; init; }
    public bool? Filiais { get; init; }

    // Níveis (NIVEIS.md): a chave do módulo e as duas que escolhem os lados. Separadas porque a
    // oficina pode querer só o lado do cliente — o caso comum — e nunca ver nível de equipe.
    public bool? Niveis { get; init; }
    public bool? NiveisCliente { get; init; }
    public bool? NiveisEquipe { get; init; }
}

/// <summary>
/// Leitura e gravação de <c>Tenant</c> + <c>TenantSettings</c> para a tela de Configurações
/// (API §3; CFG-01). O serviço NÃO comita: quem chama grava o <c>ActivityLog</c> e chama o
/// <c>IUnitOfWork</c>, como nos outros módulos — assim log e mudança caem na mesma transação.
///
/// <b>Não cria entidade</b>: <c>TenantSettings</c> é da fundação (DOMINIO §2.2). Faltando um campo
/// lá, o caminho é anotar para o integrador, não inventar coluna aqui.
/// </summary>
public interface ITenantSettingsService
{
    /// <summary>Oficina + parâmetros; cria a linha de parâmetros com os padrões se o tenant não tiver.</summary>
    Task<ConfiguracaoDaOficina?> ObterAsync(Guid tenantId, CancellationToken ct);

    Task<ResultadoDeConfiguracao> SalvarOficinaAsync(Guid tenantId, OficinaParaSalvar pedido, CancellationToken ct);

    /// <summary>
    /// Liga/desliga módulos. Desligar o Estoque com reserva aberta devolve
    /// <c>409 estoque_com_reservas</c> com a lista das peças (API §3) — desligar ali deixaria
    /// quantidade reservada pendurada sem tela para resolver.
    /// </summary>
    Task<ResultadoDeConfiguracao> SalvarModulosAsync(Guid tenantId, ModulosParaSalvar pedido, CancellationToken ct);

    Task<ResultadoDeConfiguracao> SalvarParametrosAsync(Guid tenantId, ParametrosParaSalvar pedido, CancellationToken ct);

    /// <summary>Termos de check-in e de entrega (≤ 8000 caracteres cada).</summary>
    Task<ResultadoDeConfiguracao> SalvarTermosAsync(Guid tenantId, string? termoCheckIn, string? termoEntrega, CancellationToken ct);

    /// <summary>Chips de queixa da tela de Nova entrada (≤ 20, sem repetir).</summary>
    Task<ResultadoDeConfiguracao> SalvarChipsAsync(Guid tenantId, IReadOnlyList<string>? chips, CancellationToken ct);

    /// <summary>Chips gravados, já lidos do jsonb; cai nos padrões semeados quando a coluna está vazia.</summary>
    IReadOnlyList<string> LerChips(TenantSettings settings);
}
