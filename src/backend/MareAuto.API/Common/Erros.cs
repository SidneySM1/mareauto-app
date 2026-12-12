namespace MareAuto.API.Common;

/// <summary>
/// Respostas de erro no formato único da API (§0, §24): <c>{ error, code }</c>, com <c>fields</c> na
/// validação de vários campos e <c>retryAfter</c> no 429. Mensagens em português dizendo o que fazer.
/// </summary>
public static class Erros
{
    /// <summary>Códigos consolidados (API §24) — para ninguém digitar a string solta.</summary>
    public static class Codigos
    {
        public const string Validacao = "validacao";
        public const string TelefoneInvalido = "telefone_invalido";
        public const string NaoAutenticado = "nao_autenticado";
        public const string CredenciaisInvalidas = "credenciais_invalidas";
        public const string TokenExpirado = "token_expirado";
        public const string SemPermissao = "sem_permissao";
        public const string ModuloDesligado = "modulo_desligado";
        public const string UsuarioInativo = "usuario_inativo";
        public const string NaoEncontrado = "nao_encontrado";
        public const string ConviteInvalido = "convite_invalido";
        public const string ConviteExpirado = "convite_expirado";
        public const string LinkInvalido = "link_invalido";
        public const string LinkExpirado = "link_expirado";
        public const string ConflitoEdicao = "conflito_edicao";
        public const string ConflitoDeUnicidade = "conflito_unicidade";
        public const string TransicaoInvalida = "transicao_invalida";
        public const string EmailJaCadastrado = "email_ja_cadastrado";
        public const string ArquivoGrande = "arquivo_grande";
        public const string MuitasRequisicoes = "muitas_requisicoes";
        public const string ProvedorIndisponivel = "provedor_indisponivel";
        public const string AdminKeyInvalida = "admin_key_invalida";
        public const string PapelNaoPermitido = "papel_nao_permitido";
        public const string UltimoOwner = "ultimo_owner";
        public const string ErroInterno = "erro_interno";

        // ── Códigos que os módulos trouxeram (integração das Ondas 1 e 2) ────────
        //
        // Nasceram como constante local dentro de cada módulo porque a lista acima não os tinha, e
        // três módulos diferentes esbarraram nisso. Ficam aqui para o próximo módulo ENCONTRAR em
        // vez de inventar um sinônimo: `os_ja_aberta` e `os_aberta_para_veiculo` para a mesma coisa
        // seriam dois contratos para o front tratar. As constantes locais seguem válidas — são as
        // mesmas strings —, e migrá-las é troca de referência, não de comportamento.
        public const string OperacaoInvalida = "operacao_invalida";
        public const string OsAbertaParaVeiculo = "os_aberta_para_veiculo";
        public const string OsNaoDisponivel = "os_nao_disponivel";
        public const string CheckinIncompleto = "checkin_incompleto";
        public const string FotosMinimas = "fotos_minimas";
        public const string AceiteIncompleto = "aceite_incompleto";
        public const string KmSaidaInvalido = "km_saida_invalido";
        public const string PagamentoPendente = "pagamento_pendente";
        public const string EntregaNaoDisponivel = "entrega_nao_disponivel";
        public const string EntregaJaAssinada = "entrega_ja_assinada";
        public const string OrcamentoVazio = "orcamento_vazio";
        public const string PesquisaRespondida = "pesquisa_respondida";
        public const string ConflitoAgenda = "conflito_agenda";

        // Trazidos pelo módulo `orcamento` (Onda 2b). Os três estão em API §8/§8.1 como contrato do
        // front, mas não existiam aqui, então nasceram como string literal em QuoteErros.cs. Ficam
        // aqui pelo mesmo motivo dos de cima: para o próximo módulo achar em vez de inventar um
        // sinônimo. `orcamento_expirado` acompanha `podePedirAtualizacao: true` no corpo.
        public const string DescontoRequerAprovacao = "desconto_requer_aprovacao";
        public const string OrcamentoJaRespondido = "orcamento_ja_respondido";
        public const string OrcamentoExpirado = "orcamento_expirado";

        // Onda 2d. `estoque_com_reservas` JÁ ESTAVA em API §24 e não existia aqui — mesmo descuido
        // dos três acima. `execucao_nao_disponivel` é irmão de `os_nao_disponivel`: 503 quando a
        // rota depende de um módulo que não está no ar, e não 400, para quem chama distinguir
        // "não dá agora" de "você mandou errado".
        public const string EstoqueComReservas = "estoque_com_reservas";
        public const string ExecucaoNaoDisponivel = "execucao_nao_disponivel";

        // Do `radar`. Os quatro já estavam em API §24 e não existiam aqui — é a QUARTA vez que isto
        // acontece na mesma onda. A tabela do documento é o contrato e esta lista é a implementação:
        // conferir uma contra a outra tem de entrar no fecho de toda onda, não na boa vontade.
        public const string SugestaoInvalida = "sugestao_invalida";
        public const string LimiteGeracaoDiaria = "limite_geracao_diaria";
        public const string MensagemLonga = "mensagem_longa";
        public const string IaIndisponivel = "ia_indisponivel";

        // Cobrança PIX com intermediário (FIN-09). Nasce aqui, e não como literal no módulo: já
        // sabemos como acaba. Vai junto para API §24 no mesmo commit.
        public const string CobrancaNaoEmitida = "cobranca_nao_emitida";
    }

    public static IResult BadRequest(string mensagem, string code = Codigos.Validacao, IDictionary<string, string>? fields = null) =>
        fields is { Count: > 0 }
            ? Results.BadRequest(new { error = mensagem, code, fields })
            : Results.BadRequest(new { error = mensagem, code });

    /// <summary>400 <c>validacao</c> com o mapa campo → mensagem (API §0).</summary>
    public static IResult Validacao(IDictionary<string, string> fields, string? mensagem = null) =>
        BadRequest(mensagem ?? "Confira os campos destacados.", Codigos.Validacao, fields);

    public static IResult Unauthorized(string mensagem = "Entre para continuar.", string code = Codigos.NaoAutenticado) =>
        Results.Json(new { error = mensagem, code }, statusCode: StatusCodes.Status401Unauthorized);

    public static IResult Forbidden(string mensagem = "Você não tem permissão para esta ação.", string code = Codigos.SemPermissao) =>
        Results.Json(new { error = mensagem, code }, statusCode: StatusCodes.Status403Forbidden);

    public static IResult ModuloDesligado(string modulo) =>
        Forbidden($"O módulo {modulo} está desligado. Peça ao dono para ativar em Configurações › Módulos.", Codigos.ModuloDesligado);

    public static IResult NotFound(string mensagem = "Registro não encontrado.", string code = Codigos.NaoEncontrado) =>
        Results.NotFound(new { error = mensagem, code });

    public static IResult Conflict(string mensagem, string code) =>
        Results.Conflict(new { error = mensagem, code });

    public static IResult ConflitoEdicao() =>
        Conflict("Este registro foi alterado por outra pessoa. Recarregue a página e tente de novo.", Codigos.ConflitoEdicao);

    /// <summary>
    /// Índice único do banco recusou a gravação: outra pessoa (ou outra aba) criou o mesmo
    /// registro enquanto esta operação rodava. É CONFLITO, não defeito — 409, não 500.
    /// </summary>
    public static IResult ConflitoDeUnicidade() =>
        Conflict("Outra pessoa acabou de criar este registro. Recarregue a página e tente de novo.", Codigos.ConflitoDeUnicidade);

    public static IResult Gone(string mensagem, string code) =>
        Results.Json(new { error = mensagem, code }, statusCode: StatusCodes.Status410Gone);

    public static IResult ArquivoGrande(int maxMb) =>
        Results.Json(new { error = $"Arquivo maior que {maxMb} MB. Reduza o tamanho e tente de novo.", code = Codigos.ArquivoGrande },
            statusCode: StatusCodes.Status413PayloadTooLarge);

    public static IResult MuitasRequisicoes(int retryAfterSegundos) =>
        Results.Json(new { error = "Muitas tentativas. Aguarde um pouco e tente de novo.", code = Codigos.MuitasRequisicoes, retryAfter = retryAfterSegundos },
            statusCode: StatusCodes.Status429TooManyRequests);

    public static IResult ProvedorIndisponivel(string mensagem = "O serviço externo não respondeu. Tente de novo em instantes.", bool? fallback = null) =>
        fallback is null
            ? Results.Json(new { error = mensagem, code = Codigos.ProvedorIndisponivel }, statusCode: StatusCodes.Status502BadGateway)
            : Results.Json(new { error = mensagem, code = Codigos.ProvedorIndisponivel, fallback }, statusCode: StatusCodes.Status502BadGateway);
}
