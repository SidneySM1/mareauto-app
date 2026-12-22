using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Matriz de permissões papel × ação (REQUISITOS §3; FUN-03) — ARQUIVO ÚNICO DA FUNDAÇÃO.
/// Módulos consomem <c>Permissoes.Pode(ctx, Permissoes.Os.Criar)</c> / <c>Exigir</c> e nunca criam
/// arquivo de permissões. As constantes aninhadas por módulo são as chaves da matriz; a tabela
/// <see cref="Matriz"/> transcreve REQUISITOS §3 coluna a coluna (O G R C M A F E) com os símbolos:
/// <c>X</c> permitido · <c>f</c> depende de flag em <c>TenantSettings</c> · <c>p</c> só o próprio ·
/// <c>L</c> leitura · <c>-</c> não.
///
/// <see cref="Pode"/> responde "o papel chega perto desta ação?" (qualquer modo ≠ Nenhum); o endpoint
/// refina com <see cref="ModoDe"/>: <c>Proprio</c> exige checar o dono da OS/perfil, <c>Leitura</c>
/// bloqueia escrita, <c>Flag</c> consulta <see cref="FlagAtiva"/>. O front espelha em <c>permissions.ts</c>
/// a partir de <c>GET /api/auth/me</c> (<see cref="Efetivas"/>).
/// </summary>
public static class Permissoes
{
    public enum Modo { Nenhum, Total, Flag, Proprio, Leitura }

    // ───────────────────────── Chaves por módulo ─────────────────────────

    public static class Clientes
    {
        public const string Ver = "clientes.ver";
        public const string Editar = "clientes.editar";
        public const string Exportar = "clientes.exportar";
        public const string Anonimizar = "clientes.anonimizar";
        public const string TelefoneCompleto = "clientes.telefone_completo";
    }

    public static class Veiculos
    {
        public const string Ver = "veiculos.ver";
        public const string Editar = "veiculos.editar";
        public const string ConsultarPlaca = "veiculos.consultar_placa";
    }

    public static class Catalogo
    {
        public const string Ver = "catalogo.ver";
        public const string Editar = "catalogo.editar";
        public const string VerCustoPeca = "catalogo.ver_custo_peca";
        public const string Reajustar = "catalogo.reajustar";
    }

    public static class Os
    {
        public const string Ver = "os.ver";
        public const string Criar = "os.criar";
        public const string Checkin = "os.checkin";
        public const string Atribuir = "os.atribuir";
        public const string Diagnosticar = "os.diagnosticar";
        public const string Cancelar = "os.cancelar";
        public const string Reabrir = "os.reabrir";
        public const string DesfazerCancelamento = "os.desfazer_cancelamento";
        public const string Entregar = "os.entregar";
        public const string LiberarSemServico = "os.liberar_sem_servico";
        public const string AlterarPrazo = "os.alterar_prazo";
        public const string Notas = "os.notas";
        public const string ContatoRegistrar = "os.contato_registrar";
    }

    public static class Orcamento
    {
        public const string Editar = "orcamento.editar";
        public const string Enviar = "orcamento.enviar";
        public const string AprovarManual = "orcamento.aprovar_manual";
        public const string DescontoAcimaLimite = "orcamento.desconto_acima_limite";
    }

    public static class Execucao
    {
        public const string Apontar = "execucao.apontar";
        public const string ApontarManual = "execucao.apontar_manual";
        public const string Checklist = "execucao.checklist";
        public const string PedirPeca = "execucao.pedir_peca";
        public const string SepararPeca = "execucao.separar_peca";
        public const string MarcarPronto = "execucao.marcar_pronto";
        public const string PatioGeral = "execucao.patio_geral";
        public const string ReatribuirLote = "execucao.reatribuir_lote";
    }

    public static class Agenda
    {
        public const string Ver = "agenda.ver";
        public const string Editar = "agenda.editar";
        public const string SobreReservar = "agenda.sobre_reservar";
    }

    public static class Manutencao
    {
        public const string Ver = "manutencao.ver";
        public const string EditarIntervalos = "manutencao.editar_intervalos";
        public const string RegistrarDeclarado = "manutencao.registrar_declarado";
    }

    public static class Garantia
    {
        public const string Ver = "garantia.ver";
        public const string Acionar = "garantia.acionar";
        public const string Editar = "garantia.editar";
    }

    public static class Lembretes
    {
        public const string Ver = "lembretes.ver";
        public const string Editar = "lembretes.editar";
    }

    public static class Radar
    {
        public const string Ver = "radar.ver";
        public const string Match = "radar.match";
        public const string GerarMais = "radar.gerar_mais";
    }

    public static class Mensagens
    {
        public const string Templates = "mensagens.templates";
        public const string Regras = "mensagens.regras";
        public const string Fila = "mensagens.fila";
        public const string EnviarAvulsa = "mensagens.enviar_avulsa";
    }

    public static class Notificacoes
    {
        public const string Proprias = "notificacoes.proprias";
    }

    public static class Integracoes
    {
        public const string Ver = "integracoes.ver";
        public const string Editar = "integracoes.editar";
        public const string Testar = "integracoes.testar";
    }

    public static class Estoque
    {
        public const string Ver = "estoque.ver";
        public const string Movimentar = "estoque.movimentar";
        public const string Comprar = "estoque.comprar";
    }

    public static class Financeiro
    {
        public const string Ver = "financeiro.ver";
        public const string Receber = "financeiro.receber";
        public const string PagarDepois = "financeiro.pagar_depois";
        public const string Comissoes = "financeiro.comissoes";

        /// <summary>
        /// Contas a pagar (FIN-05): lançar, editar, dar baixa, cancelar, e as contas fixas.
        ///
        /// <para>
        /// NÃO inclui a Recepção, e isso é decisão. Ela tem <see cref="Receber"/> porque recebe no
        /// balcão na hora da entrega; decidir o que a OFICINA paga é outra coisa, e a tela mostra
        /// aluguel, pró-labore e salário. É o mesmo corte de <see cref="PagarDepois"/> e do
        /// estorno, que o <c>FinanceiroAcesso.PodeAutorizar</c> já desenha.
        /// </para>
        ///
        /// <para>
        /// Uma chave só para as contas e para as regras: duas permissões aqui seriam uma a mais
        /// para o dono errar, e ninguém quer quem lança a conta sem poder criar a recorrência dela.
        /// </para>
        /// </summary>
        public const string Pagar = "financeiro.pagar";
    }

    public static class Pesquisa
    {
        public const string Ver = "pesquisa.ver";
    }

    public static class Relatorios
    {
        public const string Operacional = "relatorios.operacional";
        public const string Gerencial = "relatorios.gerencial";
    }

    public static class Equipe
    {
        public const string Ver = "equipe.ver";
        public const string Editar = "equipe.editar";
        public const string Convidar = "equipe.convidar";
    }


    /// <summary>
    /// Módulo `niveis` (NIVEIS.md), flag <c>TiersEnabled</c>. Separado em quatro chaves porque são
    /// quatro decisões diferentes: ver o selo (quase todos), mexer na régua (dono e gerente),
    /// marcar alguém de Cliente+ na mão (dono e gerente, e é auditado) e ver o número DO OUTRO na
    /// equipe — este último `p` para os demais papéis: cada um sempre vê o próprio.
    /// </summary>
    public static class Niveis
    {
        public const string Ver = "niveis.ver";
        public const string Editar = "niveis.editar";
        public const string MarcarVip = "niveis.marcar_vip";
        public const string EquipeVer = "niveis.equipe_ver";
    }

    /// <summary>
    /// Biblioteca técnica (`tecnico`): manual, diagrama e vista explodida — **só LINK**, nada
    /// hospedado (APIS-EXTERNAS-VERIFICADAS §8). Ver é de todo mundo que põe a mão no carro,
    /// inclusive Auxiliar e Estoquista: diagrama na baia é ferramenta de trabalho, não informação
    /// sensível. Guardar link é de quem cuida do acervo (Dono, Gerente, Recepção e Mecânico) —
    /// quem acha o diagrama certo é quem está com o carro na frente.
    /// </summary>
    public static class Tecnico
    {
        public const string Ver = "tecnico.ver";
        public const string Editar = "tecnico.editar";
    }
    public static class Configuracoes
    {
        public const string Editar = "configuracoes.editar";
        public const string Modulos = "configuracoes.modulos";
    }

    /// <summary>
    /// Portfólio público da oficina (`/port/{slug}`): a vitrine montada a partir do catálogo ativo.
    ///
    /// Chave PRÓPRIA e não `configuracoes.editar`: isto é peça de divulgação, não ajuste de sistema,
    /// e quem cuida dela na oficina é quem fala com cliente. Por isso o Comercial edita e o
    /// Financeiro não — enquanto a mesma pessoa não deveria poder mexer em imposto e fuso horário
    /// só porque precisa corrigir o texto da vitrine.
    ///
    /// Publicar vive junto de editar de propósito: separar daria um fluxo de aprovação que ninguém
    /// pediu, numa página que a própria oficina reescreve quando quiser.
    /// </summary>
    public static class Portfolio
    {
        public const string Ver = "portfolio.ver";
        public const string Editar = "portfolio.editar";
    }

    public static class Auditoria
    {
        public const string Ver = "auditoria.ver";
    }

    /// <summary>Fora de papel: protegido pelo header <c>X-Admin-Key</c> (API §1). Não entra na matriz.</summary>
    public static class Admin
    {
        public const string Tenants = "admin.tenants";
    }

    // ───────────────────────── Matriz (REQUISITOS §3) ─────────────────────────

    // Ordem das colunas: O G R C M A F E (Owner Manager Receptionist Sales Mechanic MechanicAssistant Finance Stock).
    private static readonly (string Chave, string Linha)[] Tabela =
    [
        (Clientes.Ver,                      "XXXXXXXL"),
        (Clientes.Editar,                   "XXXX----"),
        (Clientes.Exportar,                 "XX------"),
        (Clientes.Anonimizar,               "XX------"),
        (Clientes.TelefoneCompleto,         "XXXXffX-"),
        (Veiculos.Ver,                      "XXXXXXXL"),
        (Veiculos.Editar,                   "XXXXX---"),
        (Veiculos.ConsultarPlaca,           "XXXXX---"),
        (Catalogo.Ver,                      "XXXXXXXX"),
        (Catalogo.Editar,                   "XXX----X"),
        (Catalogo.VerCustoPeca,             "XX----XX"),
        (Catalogo.Reajustar,                "XX------"),
        (Os.Ver,                            "XXXXppLL"),
        (Os.Criar,                          "XXXXX---"),
        (Os.Checkin,                        "XXX-XX--"),
        (Os.Atribuir,                       "XXXX----"),
        (Os.Diagnosticar,                   "XX--pp--"),
        (Os.Cancelar,                       "XXXX----"),
        (Os.Reabrir,                        "XX------"),
        (Os.DesfazerCancelamento,           "XX------"),
        (Os.Entregar,                       "XXX-f-X-"),
        (Os.LiberarSemServico,              "XXX-----"),
        (Os.AlterarPrazo,                   "XXXXp---"),
        (Os.Notas,                          "XXXXppXX"),
        (Os.ContatoRegistrar,               "XXXX----"),
        (Orcamento.Editar,                  "XXXXp---"),
        (Orcamento.Enviar,                  "XXXXf---"),
        (Orcamento.AprovarManual,           "XXXX----"),
        (Orcamento.DescontoAcimaLimite,     "XX------"),
        (Execucao.Apontar,                  "XX--pp--"),
        (Execucao.ApontarManual,            "XX--p---"),
        (Execucao.Checklist,                "XXX-pp--"),
        (Execucao.PedirPeca,                "XXX-pp--"),
        (Execucao.SepararPeca,              "XXX----X"),
        (Execucao.MarcarPronto,             "XX--p---"),
        (Execucao.PatioGeral,               "XXX-----"),
        (Execucao.ReatribuirLote,           "XX------"),
        (Agenda.Ver,                        "XXXXpp--"),
        (Agenda.Editar,                     "XXXX----"),
        (Agenda.SobreReservar,              "XX------"),
        (Manutencao.Ver,                    "XXXXXX--"),
        (Manutencao.EditarIntervalos,       "XX------"),
        (Manutencao.RegistrarDeclarado,     "XXXXX---"),
        (Garantia.Ver,                      "XXXXXXX-"),
        (Garantia.Acionar,                  "XXX-X---"),
        (Garantia.Editar,                   "XX------"),
        (Lembretes.Ver,                     "XXXX----"),
        (Lembretes.Editar,                  "XXXX----"),
        (Radar.Ver,                         "XXXXXX--"),
        (Radar.Match,                       "XXXXXX--"),
        (Radar.GerarMais,                   "XX------"),
        (Mensagens.Templates,               "XXX-----"),
        (Mensagens.Regras,                  "XX------"),
        (Mensagens.Fila,                    "XXXX----"),
        (Mensagens.EnviarAvulsa,            "XXXXp-X-"),
        (Notificacoes.Proprias,             "XXXXXXXX"),
        (Integracoes.Ver,                   "XX------"),
        (Integracoes.Editar,                "XX------"),
        (Integracoes.Testar,                "XX------"),
        (Estoque.Ver,                       "XXX----X"),
        (Estoque.Movimentar,                "XX-----X"),
        (Estoque.Comprar,                   "XX-----X"),
        (Financeiro.Ver,                    "XX----X-"),
        (Financeiro.Receber,                "XXX---X-"),
        (Financeiro.PagarDepois,            "XX----X-"),
        (Financeiro.Comissoes,              "XX--p-X-"),
        (Financeiro.Pagar,                  "XX----X-"),
        (Pesquisa.Ver,                      "XXXX----"),
        (Relatorios.Operacional,            "XXXXXXXX"),
        (Relatorios.Gerencial,              "XX-X--X-"),
        (Equipe.Ver,                        "XX------"),
        (Equipe.Editar,                     "XX------"),
        (Equipe.Convidar,                   "XX------"),
        (Configuracoes.Editar,              "XX------"),
        (Portfolio.Ver,                     "XXXX----"),
        (Portfolio.Editar,                  "XX-X----"),
        (Configuracoes.Modulos,             "X-------"),
        (Auditoria.Ver,                     "XX------"),
        (Niveis.Ver,                        "XXXXXXXL"),
        (Niveis.Editar,                     "XX------"),
        (Niveis.MarcarVip,                  "XX------"),
        (Niveis.EquipeVer,                  "XXpppppp"),
        (Tecnico.Ver,                       "XXXXXXXX"),
        (Tecnico.Editar,                    "XXX-X---"),
    ];

    /// <summary>Flags (marcador <c>f</c>): chave → papéis afetados e qual campo de <c>TenantSettings</c> decide.</summary>
    private static readonly Dictionary<string, (UserRole[] Papeis, Func<TenantSettings, bool> Flag, string Nome)> Flags = new()
    {
        [Clientes.TelefoneCompleto] = ([UserRole.Mechanic, UserRole.MechanicAssistant], s => s.MechanicSeesCustomerPhone, nameof(TenantSettings.MechanicSeesCustomerPhone)),
        [Os.Entregar] = ([UserRole.Mechanic], s => s.MechanicCanDeliver, nameof(TenantSettings.MechanicCanDeliver)),
        [Orcamento.Enviar] = ([UserRole.Mechanic], s => s.MechanicCanSendQuote, nameof(TenantSettings.MechanicCanSendQuote)),
    };

    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<UserRole, Modo>> Matriz = Montar();

    /// <summary>Todas as chaves da matriz, na ordem de REQUISITOS §3.</summary>
    public static readonly IReadOnlyList<string> Chaves = Tabela.Select(t => t.Chave).ToList();

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<UserRole, Modo>> Montar()
    {
        var m = new Dictionary<string, IReadOnlyDictionary<UserRole, Modo>>(StringComparer.Ordinal);
        foreach (var (chave, linha) in Tabela)
        {
            if (linha.Length != UserRoles.Todos.Count)
                throw new InvalidOperationException($"Linha da matriz de permissões com tamanho errado: {chave}.");
            var porPapel = new Dictionary<UserRole, Modo>();
            for (var i = 0; i < linha.Length; i++)
            {
                porPapel[UserRoles.Todos[i]] = linha[i] switch
                {
                    'X' => Modo.Total,
                    'f' => Modo.Flag,
                    'p' => Modo.Proprio,
                    'L' => Modo.Leitura,
                    '-' => Modo.Nenhum,
                    var c => throw new InvalidOperationException($"Símbolo desconhecido '{c}' em {chave}."),
                };
            }
            m[chave] = porPapel;
        }
        return m;
    }

    // ───────────────────────── Consulta ─────────────────────────

    public static Modo ModoDe(UserRole papel, string chave) =>
        Matriz.TryGetValue(chave, out var linha) && linha.TryGetValue(papel, out var modo) ? modo : Modo.Nenhum;

    public static Modo ModoDe(string? papel, string chave) =>
        UserRoles.TryParse(papel, out var p) ? ModoDe(p, chave) : Modo.Nenhum;

    /// <summary>Verdadeiro se o papel chega à ação em qualquer modo (total, flag, próprio ou leitura).</summary>
    public static bool Pode(HttpContext ctx, string chave) => ModoDe(Usuario.Role(ctx), chave) != Modo.Nenhum;

    public static bool Pode(UserRole papel, string chave) => ModoDe(papel, chave) != Modo.Nenhum;

    /// <summary>Verdadeiro só para <see cref="Modo.Total"/> — sem restrição de dono, flag ou leitura.</summary>
    public static bool PodeTotal(HttpContext ctx, string chave) => ModoDe(Usuario.Role(ctx), chave) == Modo.Total;

    /// <summary>
    /// Resolve a permissão com as flags do tenant: <c>Flag</c> vira <c>Total</c> ou <c>Nenhum</c>
    /// conforme <paramref name="settings"/>; os demais modos passam direto.
    /// </summary>
    public static Modo ModoEfetivo(UserRole papel, string chave, TenantSettings? settings)
    {
        var modo = ModoDe(papel, chave);
        if (modo != Modo.Flag) return modo;
        if (settings is null) return Modo.Nenhum;
        return FlagAtiva(chave, settings) ? Modo.Total : Modo.Nenhum;
    }

    /// <summary>Estado da flag que governa a chave (<c>MechanicCanSendQuote</c> etc.); <c>true</c> se a chave não tem flag.</summary>
    public static bool FlagAtiva(string chave, TenantSettings settings) =>
        !Flags.TryGetValue(chave, out var f) || f.Flag(settings);

    /// <summary>Nome do campo de <c>TenantSettings</c> que decide a chave, para o front mostrar o motivo; <c>null</c> sem flag.</summary>
    public static string? NomeDaFlag(string chave) => Flags.TryGetValue(chave, out var f) ? f.Nome : null;

    /// <summary>
    /// 403 padrão quando o papel não alcança a ação (API §0); <c>null</c> quando pode. Uso:
    /// <c>if (Permissoes.Exigir(ctx, Permissoes.Os.Criar) is { } erro) return erro;</c>
    /// </summary>
    public static IResult? Exigir(HttpContext ctx, string chave) =>
        Pode(ctx, chave) ? null : Erros.Forbidden();

    /// <summary>Como <see cref="Exigir(HttpContext,string)"/>, mas aceita só <see cref="Modo.Total"/> (ações sem variante "próprio").</summary>
    public static IResult? ExigirTotal(HttpContext ctx, string chave) =>
        PodeTotal(ctx, chave) ? null : Erros.Forbidden();

    /// <summary>
    /// Chaves efetivas de um papel para <c>GET /api/auth/me</c>: inclui Total, Próprio e Leitura
    /// (o front mostra o botão; o back refina) e as Flag que estiverem ligadas no tenant.
    /// </summary>
    public static IReadOnlyList<string> Efetivas(UserRole papel, TenantSettings? settings) =>
        Chaves.Where(c => ModoEfetivo(papel, c, settings) != Modo.Nenhum).ToList();

    /// <summary>Mapa chave → modo (<c>total|proprio|leitura</c>) das chaves efetivas, para o front saber a restrição.</summary>
    public static IReadOnlyDictionary<string, string> ModosEfetivos(UserRole papel, TenantSettings? settings) =>
        Chaves.Select(c => (c, m: ModoEfetivo(papel, c, settings)))
              .Where(x => x.m != Modo.Nenhum)
              .ToDictionary(x => x.c, x => x.m switch
              {
                  Modo.Proprio => "proprio",
                  Modo.Leitura => "leitura",
                  _ => "total",
              });
}
