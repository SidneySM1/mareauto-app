using MareAuto.API.Common;
using MareAuto.API.Hospedagem;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Services.Reports;

namespace MareAuto.API.Endpoints.Relatorios;

/// <summary>
/// <c>/api/inicio</c> (API §20; TELAS §3.2; REL-01) — a tela que o dono abre no sinal vermelho e o
/// mecânico abre ao chegar no pátio. É a PRIMEIRA tela do sistema: se ela falhar, o sistema parece
/// morto mesmo estando inteiro.
///
/// A única responsabilidade deste arquivo é TRADUZIR PERMISSÃO EM PERFIL. Quem monta os blocos é o
/// <see cref="IDashboardService"/>, que vive na Infrastructure e não enxerga <c>Permissoes</c>
/// (CONTEXTO §4.1) — então é aqui, uma vez, que a matriz de REQUISITOS §3 vira booleanos.
///
/// A rota pede <c>relatorios.operacional</c>, que TODO papel tem (REQUISITOS §3): ninguém fica sem
/// Início. O que muda é o conteúdo.
/// </summary>
public sealed class InicioEndpoints : IEndpointModule
{
    public void MapEndpoints(IEndpointRouteBuilder app)
    {
        var g = app.MapGroup("/api/inicio")
            .WithTags("Início")
            .RequireAuthorization()
            .RequireRateLimiting(LimiteDeRequisicoes.Api);

        g.MapGet("/", Inicio);
    }

    /// <summary>
    /// <c>GET /api/inicio</c> — KPIs, "Precisa de atenção", agenda de hoje, cartão do Radar, banner
    /// de integração, checklist de boas-vindas, "Meu dia" (mecânico) e funil do Radar (comercial),
    /// cada bloco conforme o papel. Blocos que não pertencem ao papel vêm nulos; blocos que FALHARAM
    /// vêm nulos e com o motivo em <c>avisos</c> — a tela mostra o cartão explicando, nunca em branco.
    /// </summary>
    private static async Task<IResult> Inicio(HttpContext ctx, IDashboardService painel, CancellationToken ct)
    {
        if (Permissoes.Exigir(ctx, Permissoes.Relatorios.Operacional) is { } erro) return erro;

        var perfil = PerfilDe(ctx);
        var inicio = await painel.MontarAsync(Usuario.Tenant(ctx), perfil, ct);
        return Results.Ok(RelatoriosMapas.Inicio(inicio));
    }

    /// <summary>
    /// A matriz de permissões (REQUISITOS §3) virando o perfil do Início. Público e <c>static</c>
    /// para o teste poder conferir, papel por papel, que o mecânico não recebe dinheiro e o
    /// estoquista não recebe o funil do Radar — sem subir um servidor.
    ///
    /// <c>SoAsProprias</c> sai do MODO da permissão, não do nome do papel: <c>os.ver</c> em modo
    /// <c>p</c> (mecânico e auxiliar) significa "só as atribuídas a mim", e é isso que recorta todas
    /// as consultas do serviço. Amarrar ao papel duplicaria a matriz.
    /// </summary>
    public static PerfilDoInicio PerfilDe(HttpContext ctx)
    {
        var papel = Usuario.Papel(ctx) ?? UserRole.Receptionist;
        var modoDaOs = Permissoes.ModoDe(papel, Permissoes.Os.Ver);

        return new PerfilDoInicio(
            Usuario.UserId(ctx),
            papel,
            VeOs: modoDaOs != Permissoes.Modo.Nenhum,
            SoAsProprias: modoDaOs == Permissoes.Modo.Proprio,
            VeAgenda: Permissoes.Pode(papel, Permissoes.Agenda.Ver),
            VeDinheiro: Permissoes.Pode(papel, Permissoes.Financeiro.Ver),
            VeRadar: Permissoes.Pode(papel, Permissoes.Radar.Ver),
            VeFilaDeMensagens: Permissoes.Pode(papel, Permissoes.Mensagens.Fila),
            // Quem pede peça (mecânico, recepção) e quem separa/compra (estoquista) olham a mesma fila.
            VePedidosDePeca: Permissoes.Pode(papel, Permissoes.Execucao.PedirPeca)
                             || Permissoes.Pode(papel, Permissoes.Estoque.Ver),
            VePesquisa: Permissoes.Pode(papel, Permissoes.Pesquisa.Ver),
            VeIntegracoes: Permissoes.Pode(papel, Permissoes.Integracoes.Ver),
            VeGerencial: Permissoes.Pode(papel, Permissoes.Relatorios.Gerencial),
            VeEquipe: Permissoes.Pode(papel, Permissoes.Equipe.Ver),
            // Quem pode CUMPRIR o checklist é quem edita configuração — mostrar a lista a quem não
            // pode agir seria uma lista de tarefas impossíveis.
            VeConfiguracoes: Permissoes.Pode(papel, Permissoes.Configuracoes.Editar));
    }
}
