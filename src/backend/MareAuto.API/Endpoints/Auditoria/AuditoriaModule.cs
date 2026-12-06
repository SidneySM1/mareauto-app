namespace MareAuto.API.Endpoints.Auditoria;

/// <summary>
/// Registro de DI do módulo <c>auditoria</c> (PLANO §3: cada módulo expõe <c>Add&lt;Modulo&gt;()</c> e o
/// integrador chama em <c>Program.cs</c>).
///
/// O módulo é só de leitura sobre o <c>ActivityLog</c> da fundação: não tem serviço com estado, worker
/// nem job. A consulta e o diff vivem em <see cref="AuditoriaConsulta"/>, que é estático (nada para
/// injetar), e as rotas são mapeadas pela varredura de <c>IEndpointModule</c>. O método existe para o
/// integrador ter um ponto único de registro por módulo — se amanhã a retenção de 2 anos (AUD-01) virar
/// um <c>IScheduledJob</c> de expurgo, é aqui que ele entra, sem o integrador mexer em mais nada.
/// </summary>
public static class AuditoriaModule
{
    public static IServiceCollection AddAuditoria(this IServiceCollection services) => services;
}
