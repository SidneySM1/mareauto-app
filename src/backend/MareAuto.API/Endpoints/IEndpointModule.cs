namespace MareAuto.API.Endpoints;

/// <summary>
/// Um módulo de rotas (CONTEXTO §4.4): <c>Endpoints/&lt;Modulo&gt;/&lt;Modulo&gt;Endpoints.cs</c> implementa
/// e mapeia seu grupo <c>/api/&lt;modulo&gt;</c>. O Host varre o assembly da API e mapeia todos
/// (<see cref="MapeamentoDeModulos"/>), então um módulo novo não precisa tocar em <c>Program.cs</c>
/// para suas rotas existirem — só o registro de DI (<c>Add&lt;Modulo&gt;()</c>) é do integrador.
/// </summary>
public interface IEndpointModule
{
    void MapEndpoints(IEndpointRouteBuilder app);
}
