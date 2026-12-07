using MareAuto.API.Common;
using MareAuto.Domain.Enums;

namespace MareAuto.API.Endpoints.Clientes;

// ───────────────────────── Requisições ─────────────────────────

/// <summary>
/// Cadastro/edição de cliente (API §4). Mínimo: <c>nome</c> + <c>telefone</c> (RN-01); todo o resto é
/// opcional. <c>consentimentoMarketing</c> só aparece no POST: depois disso a mudança é por
/// <c>POST /api/clientes/{id}/consentimentos</c>, que exige evidência.
/// </summary>
public sealed record ClienteRequest(
    string? Nome,
    string? Telefone,
    bool? TemWhatsApp,
    CustomerType? Tipo,
    string? NomeFantasia,
    string? Documento,
    string? Telefone2,
    string? Email,
    DateOnly? Nascimento,
    string? Cep,
    string? Logradouro,
    string? Numero,
    string? Complemento,
    string? Bairro,
    string? Cidade,
    string? Uf,
    string? Observacoes,
    string[]? Tags,
    string? Origem,
    Guid? IndicadoPorClienteId,
    PreferredChannel? CanalPreferido,
    decimal? DescontoPadrao,
    bool? ConsentimentoMarketing);

public sealed record ClienteAtivoRequest(bool Ativo);

public sealed record ContatoRequest(
    string? Nome,
    string? Telefone,
    string? Relacao,
    string? Email,
    bool? RecebeMensagens,
    bool? Principal,
    string? Observacoes);

/// <summary>Registro manual de consentimento pela recepção (API §4).</summary>
public sealed record ConsentimentoRequest(
    ConsentChannel? Canal,
    ConsentPurpose? Finalidade,
    bool Concedido,
    string? Evidencia,
    ConsentSource? Origem,
    Guid? AceiteId);

public sealed record AnonimizarRequest(string? Confirmacao);

public sealed record TransferirVeiculoRequest(Guid ParaClienteId);

/// <summary>Opt-out público (API §4.1). <c>transacional</c> ausente = mantém os avisos do serviço.</summary>
public sealed record OptOutRequest(bool Marketing, bool? Transacional);

// ───────────────────────── Respostas ─────────────────────────
// REMOVIDO (07/12/2026): havia aqui um `record ClienteResumo` que ninguém usava — a lista usa
// `ClienteLista`, o lookup usa `ClientePorTelefone` e os outros módulos usam o `ClienteResumo` do
// módulo `os`, que é o resumo COMPARTILHADO de API §0. Dois records com o mesmo nome em módulos
// diferentes convidam a embutir campo novo no errado: ao pôr o selo de nível nos DTOs, foi
// exatamente o risco apontado. Se um dia `clientes` precisar de um resumo próprio, que nasça com
// outro nome.


public sealed record ConsentimentosResumo(bool Transacional, bool Marketing);

/// <summary>
/// Linha da lista (<c>GET /api/clientes</c>) — o que a tabela e os cards mostram.
///
/// <c>Selo</c> é o nível do cliente EMBUTIDO (API §25: "o selo NÃO se busca por aqui em lista"):
/// a página inteira sai de UMA consulta à porta <c>ITierReader</c>. <c>null</c> com o módulo
/// desligado ou cliente sem degrau e sem marca.
/// </summary>
public sealed record ClienteLista(
    Guid Id,
    string Nome,
    string? NomeFantasia,
    CustomerType Tipo,
    string TipoRotulo,
    string? Telefone,
    string? TelefoneMascarado,
    bool TemWhatsApp,
    string? Documento,
    string? DocumentoFormatado,
    string? Email,
    string? Cidade,
    string[]? Tags,
    DateTime? UltimaVisita,
    ConsentimentosResumo Consentimentos,
    bool Ativo,
    SeloDoClienteResponse? Selo = null);

public sealed record ContatoResposta(
    Guid Id,
    string Nome,
    string? Relacao,
    string? Telefone,
    string? TelefoneMascarado,
    string? Email,
    bool RecebeMensagens,
    bool Principal,
    string? Observacoes);

public sealed record ConsentimentoResposta(
    Guid Id,
    ConsentChannel Canal,
    string CanalRotulo,
    ConsentPurpose Finalidade,
    string FinalidadeRotulo,
    bool Concedido,
    ConsentSource Origem,
    string OrigemRotulo,
    string? Evidencia,
    Guid? RegistradoPorUsuarioId,
    string? Ip,
    DateTime Em);

public sealed record EnderecoResposta(
    string? Cep,
    string? Logradouro,
    string? Numero,
    string? Complemento,
    string? Bairro,
    string? Cidade,
    string? Uf);

/// <summary>Resumo 360 da ficha (CLI-04). Campos de outros módulos vêm nulos até eles existirem.</summary>
public sealed record ClienteResumoFicha(
    int OsAbertas,
    int OsTotal,
    DateTime? UltimaVisita,
    decimal? TicketMedio,
    double? NpsMedio,
    decimal? SaldoEmAberto,
    int Veiculos);

/// <summary>Ficha completa (<c>GET /api/clientes/{id}</c>).</summary>
public sealed record ClienteDetalhe(
    Guid Id,
    string Nome,
    string? NomeFantasia,
    CustomerType Tipo,
    string TipoRotulo,
    string? Telefone,
    string? TelefoneMascarado,
    string? Telefone2,
    bool TemWhatsApp,
    string? Documento,
    string? DocumentoFormatado,
    string? Email,
    DateOnly? Nascimento,
    EnderecoResposta Endereco,
    string? Observacoes,
    string[]? Tags,
    string? Origem,
    Guid? IndicadoPorClienteId,
    PreferredChannel CanalPreferido,
    string CanalPreferidoRotulo,
    decimal? DescontoPadrao,
    ConsentimentosResumo Consentimentos,
    bool Ativo,
    DateTime CriadoEm,
    DateTime? AtualizadoEm,
    IReadOnlyList<ContatoResposta> Contatos,
    IReadOnlyList<ConsentimentoResposta> Historico,
    ClienteResumoFicha Resumo,
    // Link de preferências de mensagens do cliente ({{link.optout}}), para copiar/colar numa mensagem manual.
    string LinkOptOut,
    // Selo de nível na FICHA (NIVEIS §1.5), com o nome e a cor que a oficina deu à marca Cliente+.
    // Os benefícios efetivos e o histórico continuam em GET /api/niveis/clientes/{id} (API §25.2):
    // aqui vai só o que o cabeçalho mostra.
    SeloDoClienteResponse? Selo = null);

/// <summary>Criação: devolve o essencial + avisos não bloqueantes (telefone duplicado — RN-01).</summary>
public sealed record ClienteCriado(
    Guid Id,
    string Nome,
    string? Telefone,
    bool TemWhatsApp,
    ConsentimentosResumo Consentimentos,
    IReadOnlyList<string> Avisos);

/// <summary>Lookup por telefone (<c>GET /api/clientes/por-telefone</c>), usado pelo wizard de entrada.</summary>
public sealed record ClientePorTelefone(
    Guid Id,
    string Nome,
    string? Telefone,
    string? TelefoneMascarado,
    bool TemWhatsApp,
    CustomerType Tipo,
    ConsentimentosResumo Consentimentos,
    bool Ativo,
    IReadOnlyList<object> Veiculos);

public sealed record CepResposta(string Cep, string? Logradouro, string? Bairro, string? Cidade, string? Uf, string? Complemento);

public sealed record CnpjResposta(
    string Cnpj,
    string RazaoSocial,
    string? Fantasia,
    string? Telefone,
    string? Email,
    EnderecoResposta Endereco);

// ───────────────────────── Público (API §4.1) ─────────────────────────

public sealed record OptOutOficina(string Nome, string? LogoUrl, string? Telefone);

public sealed record OptOutCliente(string PrimeiroNome);

public sealed record OptOutResposta(OptOutCliente Cliente, OptOutOficina Oficina, bool MarketingAtivo, bool TransacionalAtivo);

public sealed record OptOutSalvo(bool Ok, bool MarketingAtivo, bool TransacionalAtivo);
