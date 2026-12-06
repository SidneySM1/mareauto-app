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
        public const string TransicaoInvalida = "transicao_invalida";
        public const string EmailJaCadastrado = "email_ja_cadastrado";
        public const string ArquivoGrande = "arquivo_grande";
        public const string MuitasRequisicoes = "muitas_requisicoes";
        public const string ProvedorIndisponivel = "provedor_indisponivel";
        public const string AdminKeyInvalida = "admin_key_invalida";
        public const string PapelNaoPermitido = "papel_nao_permitido";
        public const string UltimoOwner = "ultimo_owner";
        public const string ErroInterno = "erro_interno";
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
