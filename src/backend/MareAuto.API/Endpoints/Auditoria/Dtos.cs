namespace MareAuto.API.Endpoints.Auditoria;

/// <summary>
/// Autor da ação. <c>Id</c> nulo = "Sistema" (worker) ou "Cliente" (link público). As iniciais vêm
/// calculadas daqui para a tela e o CSV não divergirem ("Ana Maria" → "AM").
/// </summary>
public sealed record AtorResumo(Guid? Id, string Nome, string Iniciais);

/// <summary>
/// Uma linha do diff: campo, valor antigo e valor novo já em texto, mais o <c>Tipo</c> que diz à tela
/// como formatar (dinheiro, data, booleano…). <c>Era</c> distingue os dois casos em que falta o "antes":
/// <c>true</c> = o log traz par antes/depois (valor antigo pode ser vazio de verdade); <c>false</c> = o
/// log só registrou o valor usado, então não existe "antes" e a tela não desenha a seta.
/// </summary>
public sealed record AuditoriaAlteracao(string Campo, string Rotulo, string? De, string? Para, string Tipo, bool Era)
{
    /// <summary>Tipos reconhecidos; a tela tem um formatador por tipo (<c>labels/auditoria.ts</c>).</summary>
    public static class Tipos
    {
        public const string Texto = "texto";
        public const string Numero = "numero";
        public const string Dinheiro = "dinheiro";
        public const string Data = "data";
        public const string Booleano = "booleano";
        public const string Json = "json";
    }
}

/// <summary>
/// Linha da listagem (API §21). <c>Resumo</c> é uma frase pronta ("Status: Aprovado → Em execução") e
/// <c>Alteracoes</c> a contagem do diff, para a tabela mostrar "+N" sem abrir o detalhe.
/// </summary>
public sealed record AuditoriaItem(
    Guid Id,
    DateTime At,
    string Entidade,
    Guid EntidadeId,
    string EntidadeRotulo,
    string Acao,
    string AcaoRotulo,
    AtorResumo Ator,
    bool Destaque,
    string Resumo,
    int Alteracoes);

/// <summary>
/// Detalhe de um registro (API §21): o diff inteiro e o <c>changesJson</c> cru — este último para o caso
/// raro em que o diff não dá conta (objeto aninhado, lista). Segredos nunca chegam aqui porque nunca
/// entram no <c>ActivityLog</c> (contrato do <c>IActivityLogger</c>).
/// </summary>
public sealed record AuditoriaDetalhe(
    Guid Id,
    DateTime At,
    string Entidade,
    Guid EntidadeId,
    string EntidadeRotulo,
    string Acao,
    string AcaoRotulo,
    AtorResumo Ator,
    bool Destaque,
    string Resumo,
    string? Ip,
    IReadOnlyList<AuditoriaAlteracao> Alteracoes,
    string? ChangesJson);

/// <summary>Opções que a barra de filtro oferece — só o que existe nos registros do período.</summary>
public sealed record AuditoriaOpcoes(
    IReadOnlyList<OpcaoFiltro> Atores,
    IReadOnlyList<OpcaoFiltro> Entidades,
    IReadOnlyList<OpcaoFiltro> Acoes);

/// <summary>Item de <c>Select</c>/<c>ComboBox</c> do front (CONTEXTO §5.2: <c>{ id, label }</c>) com contagem.</summary>
public sealed record OpcaoFiltro(string Id, string Label, int Total);
