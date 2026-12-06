using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Services.Customers;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.ServiceOrders;

/// <summary>
/// A PROVA do que o cliente aceitou (DOMINIO §2.6). UM serviço e UMA tabela atendem os três momentos
/// — termo de entrada, aprovação do orçamento e termo de entrega —, e os cinco métodos previstos:
/// assinatura na tela, link no celular do cliente, evidência anexada (print/áudio), retirada por
/// terceiro e recusa de assinar com testemunha.
///
/// O que cada método EXIGE está aqui, num lugar só: terceiro sem documento e vínculo, ou recusa sem
/// testemunha, devolvem <c>aceite_incompleto</c> (API §24) em vez de gravar uma prova que não prova nada.
/// O <c>DocumentHash</c> é SHA-256 do conteúdo exato aceito, para o termo não poder ser reescrito depois.
/// </summary>
public sealed class AcceptanceService
{
    private readonly AppDbContext _db;
    private readonly AttachmentService _anexos;
    private readonly IActivityLogger _log;
    private readonly IConsentService? _consentimentos;

    public AcceptanceService(AppDbContext db, AttachmentService anexos, IActivityLogger log,
        IConsentService? consentimentos = null)
    {
        _db = db;
        _anexos = anexos;
        _log = log;
        _consentimentos = consentimentos;
    }

    /// <summary>
    /// Pedido de aceite.
    /// </summary>
    /// <param name="TenantId">Oficina.</param>
    /// <param name="OsId">OS.</param>
    /// <param name="Tipo">Entrada, aprovação de orçamento ou entrega.</param>
    /// <param name="Metodo">Como foi colhido.</param>
    /// <param name="NomeAssinante">Quem assinou/retirou (obrigatório em todos os métodos).</param>
    /// <param name="Documento">CPF/CNPJ de quem retirou (obrigatório em <c>ThirdParty</c>).</param>
    /// <param name="Vinculo">Vínculo do terceiro com o cliente (obrigatório em <c>ThirdParty</c>).</param>
    /// <param name="TestemunhaId">Testemunha da recusa (obrigatória em <c>Refused</c>; use o usuário logado).</param>
    /// <param name="Canal">Canal da decisão (aprovação manual).</param>
    /// <param name="Ip">IP de quem aceitou.</param>
    /// <param name="UserAgent">Navegador de quem aceitou.</param>
    /// <param name="TermoTexto">Texto exato lido pela pessoa (vai para o snapshot e o hash).</param>
    /// <param name="ConteudoAceito">Linhas do conteúdo aceito (itens, valores) que entram no hash.</param>
    /// <param name="AssinaturaBase64">PNG da assinatura (<c>data:image/png;base64,…</c>).</param>
    /// <param name="EvidenciaAnexoId">Anexo com o print/áudio (obrigatório em <c>ManualEvidence</c>).</param>
    /// <param name="ConsentimentoMarketing">Opt-in de marketing colhido no termo de entrada (RN-08).</param>
    /// <param name="QuoteId">Orçamento aceito.</param>
    /// <param name="AtorId">Usuário que registrou.</param>
    /// <param name="AtorNome">Nome de quem registrou (ou "Cliente" no link público).</param>
    public sealed record PedidoDeAceite(
        Guid TenantId,
        Guid OsId,
        AcceptanceKind Tipo,
        AcceptanceMethod Metodo,
        string NomeAssinante,
        string? Documento = null,
        string? Vinculo = null,
        Guid? TestemunhaId = null,
        DecisionChannel? Canal = null,
        string? Ip = null,
        string? UserAgent = null,
        string? TermoTexto = null,
        IReadOnlyList<string>? ConteudoAceito = null,
        string? AssinaturaBase64 = null,
        Guid? EvidenciaAnexoId = null,
        bool? ConsentimentoMarketing = null,
        Guid? QuoteId = null,
        Guid? AtorId = null,
        string? AtorNome = null);

    /// <summary>
    /// Valida o método, grava a assinatura como anexo (quando houver), calcula o hash e cria o
    /// <see cref="AcceptanceRecord"/>. NÃO dá <c>SaveChanges</c>: quem chama confirma a transação.
    /// </summary>
    public async Task<(AcceptanceRecord? Aceite, OsErro? Erro)> RegistrarAsync(PedidoDeAceite pedido, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(pedido.NomeAssinante))
            return (null, new OsErro(CodigosDeErro.AceiteIncompleto, "Informe o nome de quem está assinando."));

        switch (pedido.Metodo)
        {
            case AcceptanceMethod.ThirdParty when string.IsNullOrWhiteSpace(pedido.Documento) || string.IsNullOrWhiteSpace(pedido.Vinculo):
                return (null, new OsErro(CodigosDeErro.AceiteIncompleto,
                    "Para retirada por terceiro informe nome, documento e vínculo com o cliente."));

            case AcceptanceMethod.Refused when pedido.TestemunhaId is null:
                return (null, new OsErro(CodigosDeErro.AceiteIncompleto,
                    "Para 'assinatura recusada' informe a testemunha (usuário logado) e o nome de quem retirou."));

            case AcceptanceMethod.ManualEvidence when pedido.EvidenciaAnexoId is null:
                return (null, new OsErro(CodigosDeErro.AceiteIncompleto,
                    "Anexe a evidência (print da conversa, e-mail ou áudio) antes de registrar o aceite."));

            // Assinatura na tela sem traço nenhum não é assinatura — exceto no termo de entrada, em que
            // a assinatura é opcional (o cliente pode nem estar presente, API §7).
            case AcceptanceMethod.ScreenSignature when pedido.Tipo != AcceptanceKind.CheckIn
                                                       && AttachmentService.BytesDeDataUrl(pedido.AssinaturaBase64) is null:
                return (null, new OsErro(CodigosDeErro.AceiteIncompleto,
                    "Peça para o cliente assinar na tela ou escolha outro método (link, terceiro ou recusa)."));
        }

        var os = await _db.ServiceOrders.IgnoreQueryFilters()
            .FirstOrDefaultAsync(o => o.Id == pedido.OsId && o.TenantId == pedido.TenantId, ct);
        if (os is null) return (null, new OsErro(CodigosDeErro.NaoEncontrado, "OS não encontrada."));

        var assinatura = await _anexos.SalvarAssinaturaAsync(pedido.TenantId, pedido.OsId, pedido.AssinaturaBase64, pedido.AtorId, ct);

        var hash = AcceptanceRecord.Hash(
            [pedido.Tipo.ToString(), os.Number.ToString(), pedido.NomeAssinante.Trim(), pedido.TermoTexto,
             .. pedido.ConteudoAceito ?? []]);

        var aceite = new AcceptanceRecord
        {
            TenantId = pedido.TenantId,
            ServiceOrderId = pedido.OsId,
            QuoteId = pedido.QuoteId,
            Kind = pedido.Tipo,
            Method = pedido.Metodo,
            SignerName = Corta(pedido.NomeAssinante, 120)!,
            SignerDocument = SomenteDigitos(pedido.Documento),
            Relationship = Corta(pedido.Vinculo, 60),
            WitnessUserId = pedido.Metodo == AcceptanceMethod.Refused ? pedido.TestemunhaId : null,
            DecisionChannel = pedido.Canal ?? CanalPadrao(pedido.Metodo),
            Ip = Corta(pedido.Ip, 45),
            UserAgent = Corta(pedido.UserAgent, 300),
            DocumentHash = hash,
            TermTextSnapshot = pedido.TermoTexto,
            SignatureAttachmentId = assinatura?.Id,
            EvidenceAttachmentId = pedido.EvidenciaAnexoId,
            MarketingConsentGranted = pedido.Tipo == AcceptanceKind.CheckIn ? pedido.ConsentimentoMarketing : null,
            AcceptedAt = DateTime.UtcNow,
        };
        _db.AcceptanceRecords.Add(aceite);

        // RN-08: o opt-in de marketing do termo de entrada é um consentimento de verdade, com evidência
        // e o id do aceite — quem recalcula as flags do cliente é o ConsentService do módulo `clientes`.
        if (pedido.Tipo == AcceptanceKind.CheckIn && pedido.ConsentimentoMarketing is { } marketing && _consentimentos is not null)
        {
            var cliente = await _db.Customers.IgnoreQueryFilters()
                .FirstOrDefaultAsync(c => c.Id == os.CustomerId && c.TenantId == pedido.TenantId, ct);
            if (cliente is not null)
                _consentimentos.Registrar(cliente, ConsentChannel.WhatsApp, ConsentPurpose.Marketing, marketing,
                    ConsentSource.CheckIn, $"termo de entrada da OS #{os.Number}", pedido.AtorId, pedido.Ip, aceite.Id);
        }

        _log.Log(pedido.TenantId, pedido.AtorId, pedido.AtorNome ?? "Usuário", "AcceptanceRecord", aceite.Id, "aceite.registrado",
            new
            {
                osId = pedido.OsId,
                tipo = pedido.Tipo.ToString(),
                metodo = pedido.Metodo.ToString(),
                assinante = aceite.SignerName,
                hash,
            });

        return (aceite, null);
    }

    /// <summary>Aceites da OS (mais recente primeiro) — usado pelo detalhe, pela timeline e pela entrega.</summary>
    public Task<List<AcceptanceRecord>> DaOsAsync(Guid tenantId, Guid osId, CancellationToken ct, AcceptanceKind? tipo = null) =>
        _db.AcceptanceRecords.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.ServiceOrderId == osId && (tipo == null || a.Kind == tipo))
            .OrderByDescending(a => a.AcceptedAt)
            .ToListAsync(ct);

    /// <summary>Aceite de entrega já existente (o que torna <c>entrega_ja_assinada</c> detectável).</summary>
    public Task<AcceptanceRecord?> AceiteDeEntregaAsync(Guid tenantId, Guid osId, CancellationToken ct) =>
        _db.AcceptanceRecords.AsNoTracking()
            .Where(a => a.TenantId == tenantId && a.ServiceOrderId == osId && a.Kind == AcceptanceKind.Delivery)
            .OrderByDescending(a => a.AcceptedAt)
            .FirstOrDefaultAsync(ct);

    /// <summary>Canal implícito do método, quando quem chama não informa.</summary>
    private static DecisionChannel CanalPadrao(AcceptanceMethod metodo) => metodo switch
    {
        AcceptanceMethod.PublicLink => DecisionChannel.PublicLink,
        AcceptanceMethod.ScreenSignature => DecisionChannel.Counter,
        AcceptanceMethod.ThirdParty => DecisionChannel.InPerson,
        AcceptanceMethod.Refused => DecisionChannel.InPerson,
        _ => DecisionChannel.Counter,
    };

    private static string? SomenteDigitos(string? valor)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var digitos = new string(valor.Where(char.IsAsciiDigit).ToArray());
        return digitos.Length == 0 ? null : Corta(digitos, 14);
    }

    private static string? Corta(string? valor, int max)
    {
        if (string.IsNullOrWhiteSpace(valor)) return null;
        var limpo = valor.Trim();
        return limpo.Length <= max ? limpo : limpo[..max];
    }
}
