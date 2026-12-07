using MareAuto.API.Common;
using MareAuto.API.Endpoints.Os;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Search;

namespace MareAuto.API.Endpoints.Busca;

/// <summary>
/// Resultado do serviço → DTO de API §22, num lugar só e sem <c>HttpContext</c>: assim a regra do
/// telefone mascarado e a ordem/forma da resposta têm teste de unidade, em vez de só serem exercidas
/// por quem subir a API inteira.
/// </summary>
public static class BuscaMapas
{
    /// <summary>
    /// Telefone completo só com <c>clientes.telefone_completo</c> RESOLVIDO. Para Mecânico e Auxiliar
    /// a chave está em modo <c>f</c> (REQUISITOS §3), então depende de
    /// <c>TenantSettings.MechanicSeesCustomerPhone</c> — a decisão continua em
    /// <c>Permissoes.ModoEfetivo</c>, a fonte única da fundação; aqui só se faz a pergunta.
    /// Sem settings carregadas, o modo <c>f</c> fecha (mascarado) — nunca abre por omissão.
    /// </summary>
    public static bool PodeVerTelefone(UserRole? papel, TenantSettings? settings)
    {
        if (papel is null) return false;

        var modo = Permissoes.ModoDe(papel.Value, Permissoes.Clientes.TelefoneCompleto);
        if (modo != Permissoes.Modo.Flag) return modo is Permissoes.Modo.Total or Permissoes.Modo.Proprio;

        return Permissoes.ModoEfetivo(papel.Value, Permissoes.Clientes.TelefoneCompleto, settings) == Permissoes.Modo.Total;
    }

    public static BuscaResposta Resposta(BuscaGlobalResultado resultado, bool telefoneCompleto) => new(
        resultado.Termo.Original,
        TermoDeBusca.Chave(resultado.Termo.Tipo),
        Acoes(resultado),
        resultado.Ordens
            .Select(o => OsMapas.Resumo(o.Os, o.Cliente, o.Veiculo, o.Mecanico, telefoneCompleto))
            .ToList(),
        resultado.Veiculos
            .Select(v => new VeiculoDaBusca(
                OsMapas.Veiculo(v.Veiculo)!,
                OsMapas.Cliente(v.Cliente, telefoneCompleto),
                v.UltimaVisita))
            .ToList(),
        resultado.Clientes
            .Select(c => new ClienteDaBusca(OsMapas.Cliente(c.Cliente, telefoneCompleto)!, c.Veiculos))
            .ToList());

    /// <summary>
    /// Hoje só a "Nova entrada com a placa X": placa válida, inexistente no sistema e com
    /// <c>os.criar</c> (quem não abre OS não deve ver o atalho — quem decide isso é o serviço, que
    /// recebe a permissão no escopo).
    /// </summary>
    public static List<AcaoDaBusca> Acoes(BuscaGlobalResultado resultado)
    {
        if (resultado.PlacaSemVeiculo is not { } placa) return [];

        var formatada = Placa.Formatar(placa);
        return [new AcaoDaBusca("nova_entrada", placa, formatada, Rotulos.AcaoDaBusca("nova_entrada", formatada))];
    }
}
