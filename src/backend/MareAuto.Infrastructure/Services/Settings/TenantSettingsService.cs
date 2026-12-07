using System.Text.Json;
using MareAuto.Domain.Common;
using MareAuto.Domain.Entities;
using MareAuto.Domain.Enums;
using MareAuto.Infrastructure.Data;
using MareAuto.Infrastructure.Data.Seed;
using MareAuto.Infrastructure.Services.Common;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Services.Settings;

/// <summary>
/// Implementação de <see cref="ITenantSettingsService"/>. Duas decisões que valem explicação:
///
/// <list type="number">
/// <item><b>Nulo é "não mexer"</b> em todos os pedidos. A tela tem oito abas e quatro delas gravam
/// parâmetros; se nulo virasse "apagar", salvar a aba Radar zeraria o valor-hora da aba
/// Atendimento. Para apagar texto existe o texto vazio (<c>""</c>), que é explícito.</item>
/// <item><b>Oficina e parâmetros são duas tabelas</b> (<c>tenants</c> e <c>tenant_settings</c>) e o
/// <c>Tenant</c> fica FORA do filtro global de tenant (DOMINIO §1), então toda consulta a ele é por
/// <c>Id == tenantId</c> na mão — é o que o filtro faria para as outras entidades.</item>
/// </list>
/// </summary>
public sealed class TenantSettingsService : ITenantSettingsService
{
    private readonly AppDbContext _db;

    public TenantSettingsService(AppDbContext db) => _db = db;

    public async Task<ConfiguracaoDaOficina?> ObterAsync(Guid tenantId, CancellationToken ct)
    {
        var oficina = await _db.Tenants.IgnoreQueryFilters().FirstOrDefaultAsync(t => t.Id == tenantId, ct);
        if (oficina is null) return null;

        var parametros = await _db.TenantSettings.IgnoreQueryFilters().FirstOrDefaultAsync(s => s.TenantId == tenantId, ct);
        var criada = parametros is null;
        if (parametros is null)
        {
            // Tenant provisionado antes de a linha existir (ou banco de teste): nasce com os padrões
            // de DOMINIO §2.2 e os textos semeados, para a tela nunca abrir com campo em branco.
            parametros = new TenantSettings
            {
                TenantId = tenantId,
                DeliveryTermText = SeedData.TermoDeEntregaPadrao,
                CheckInTermText = SeedData.TermoDeCheckInPadrao,
                ComplaintChipsJson = JsonSerializer.Serialize(SeedData.ChipsDeQueixaPadrao),
            };
            _db.TenantSettings.Add(parametros);
        }

        return new ConfiguracaoDaOficina(oficina, parametros, criada);
    }

    // ───────────────────────── Oficina ─────────────────────────

    public async Task<ResultadoDeConfiguracao> SalvarOficinaAsync(Guid tenantId, OficinaParaSalvar p, CancellationToken ct)
    {
        var atual = await ObterAsync(tenantId, ct);
        if (atual is null) return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.NaoAchou("Oficina não encontrada."));
        var t = atual.Oficina;

        var erros = new Dictionary<string, string>(StringComparer.Ordinal);

        var nome = p.Nome?.Trim();
        if (nome is not null && (nome.Length < 2 || nome.Length > 160))
            erros["nome"] = "O nome da oficina deve ter entre 2 e 160 caracteres.";

        var fantasia = p.NomeFantasia?.Trim();
        if (fantasia is { Length: > 160 }) erros["nomeFantasia"] = "O nome fantasia ficou longo demais (máximo 160 caracteres).";

        // CNPJ vazio apaga; preenchido tem de ser válido (o dígito verificador evita erro de digitação
        // que só apareceria na nota fiscal, meses depois).
        string? cnpj = null;
        var limparCnpj = false;
        if (p.Cnpj is not null)
        {
            if (p.Cnpj.Trim().Length == 0) limparCnpj = true;
            else
            {
                cnpj = Documentos.NormalizarCnpj(p.Cnpj);
                if (cnpj is null || !Documentos.CnpjValido(cnpj)) erros["cnpj"] = "CNPJ inválido. Confira os 14 dígitos.";
            }
        }

        string? telefone = null;
        var limparTelefone = false;
        if (p.Telefone is not null)
        {
            if (p.Telefone.Trim().Length == 0) limparTelefone = true;
            else if (!Telefone.TryNormalizar(p.Telefone, out var normalizado))
                erros["telefone"] = "Telefone inválido. Use DDD + número, como (85) 99999-0000.";
            else telefone = normalizado;
        }

        var email = p.Email?.Trim();
        if (email is { Length: > 0 } && (!email.Contains('@', StringComparison.Ordinal) || email.Length > 160))
            erros["email"] = "E-mail inválido.";

        if (p.Timezone is { Length: > 0 } fuso && !FusoHorario.EhValido(fuso))
            erros["timezone"] = "Fuso horário desconhecido. Use um identificador como America/Sao_Paulo.";

        var cep = p.Cep is null ? null : new string(p.Cep.Where(char.IsDigit).ToArray());
        if (cep is { Length: > 0 } && cep.Length != 8) erros["cep"] = "CEP inválido. Use 8 dígitos.";

        var uf = p.Uf?.Trim().ToUpperInvariant();
        if (uf is { Length: > 0 } && uf.Length != 2) erros["uf"] = "UF inválida. Use a sigla de 2 letras.";

        if (erros.Count > 0)
            return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.Invalido("Confira os campos destacados.", erros));

        var mudancas = new Dictionary<string, string>(StringComparer.Ordinal);
        Trocar(mudancas, "nome", t.Name, nome, v => t.Name = v!);
        Trocar(mudancas, "nomeFantasia", t.TradeName, fantasia, v => t.TradeName = Vazio(v));
        if (limparCnpj) Trocar(mudancas, "cnpj", t.Document, string.Empty, _ => t.Document = null);
        else Trocar(mudancas, "cnpj", t.Document, cnpj, v => t.Document = v);
        if (limparTelefone) Trocar(mudancas, "telefone", t.Phone, string.Empty, _ => t.Phone = null);
        else Trocar(mudancas, "telefone", t.Phone, telefone, v => t.Phone = v);
        Trocar(mudancas, "email", t.Email, email, v => t.Email = Vazio(v));
        Trocar(mudancas, "logoUrl", t.LogoUrl, LogoNormalizado(p.LogoUrl), v => t.LogoUrl = Vazio(v));
        Trocar(mudancas, "timezone", t.Timezone, p.Timezone?.Trim(), v => t.Timezone = Vazio(v) ?? Tenant.FusoPadrao);
        Trocar(mudancas, "logradouro", t.Street, p.Logradouro?.Trim(), v => t.Street = Vazio(v));
        Trocar(mudancas, "numero", t.Number, p.Numero?.Trim(), v => t.Number = Vazio(v));
        Trocar(mudancas, "complemento", t.Complement, p.Complemento?.Trim(), v => t.Complement = Vazio(v));
        Trocar(mudancas, "bairro", t.District, p.Bairro?.Trim(), v => t.District = Vazio(v));
        Trocar(mudancas, "cidade", t.City, p.Cidade?.Trim(), v => t.City = Vazio(v));
        Trocar(mudancas, "uf", t.State, uf, v => t.State = Vazio(v));
        Trocar(mudancas, "cep", t.ZipCode, cep, v => t.ZipCode = Vazio(v));

        if (mudancas.Count > 0) t.UpdatedAt = DateTime.UtcNow;
        return ResultadoDeConfiguracao.Sucesso(mudancas);
    }

    // ───────────────────────── Módulos ─────────────────────────

    public async Task<ResultadoDeConfiguracao> SalvarModulosAsync(Guid tenantId, ModulosParaSalvar p, CancellationToken ct)
    {
        var atual = await ObterAsync(tenantId, ct);
        if (atual is null) return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.NaoAchou("Oficina não encontrada."));
        var s = atual.Parametros;

        var estoque = p.Estoque ?? s.StockEnabled;
        var financeiro = p.Financeiro ?? s.FinanceEnabled;

        // Comissão vive dentro do Financeiro (DOMINIO §2.2). Só é ERRO quando o pedido LIGA a
        // comissão sem o Financeiro ficar ligado — pedir isso é contradição e precisa de resposta.
        // Desligar o Financeiro com a comissão ligada NÃO é erro: é o caso comum, e a comissão desce
        // junto mais abaixo (recusar ali deixaria o dono preso, sem caminho para desligar os dois).
        if (p.Comissao == true && !financeiro)
            return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.Campo(
                "comissao", "A comissão depende do módulo Financeiro. Ligue o Financeiro primeiro."));

        var avisos = new List<string>();

        if (s.StockEnabled && !estoque)
        {
            var reservadas = await _db.Parts.IgnoreQueryFilters().AsNoTracking()
                .Where(x => x.TenantId == tenantId && x.ReservedQuantity > 0)
                .OrderByDescending(x => x.ReservedQuantity)
                .Select(x => new { x.Name, x.ReservedQuantity })
                .Take(20)
                .ToListAsync(ct);

            if (reservadas.Count > 0)
                return ResultadoDeConfiguracao.Falha(new ConfiguracaoErro(
                    ConfiguracaoErro.Codigos.EstoqueComReservas,
                    "Há peças com quantidade reservada. Entregue ou cancele os pedidos de peça antes de desligar o Estoque.",
                    Conflito: true,
                    Detalhes: reservadas.Select(r => $"{r.Name} — {r.ReservedQuantity:0.###} reservada(s)").ToList()));
        }

        var filiaisAntes = s.MultiBranchEnabled;

        var mudancas = new Dictionary<string, string>(StringComparer.Ordinal);
        Flag(mudancas, "estoque", s.StockEnabled, p.Estoque, v => s.StockEnabled = v);
        Flag(mudancas, "financeiro", s.FinanceEnabled, p.Financeiro, v => s.FinanceEnabled = v);
        Flag(mudancas, "comissao", s.CommissionEnabled, p.Comissao, v => s.CommissionEnabled = v);
        Flag(mudancas, "pesquisa", s.SurveyEnabled, p.Pesquisa, v => s.SurveyEnabled = v);
        Flag(mudancas, "radar", s.RadarEnabled, p.Radar, v => s.RadarEnabled = v);
        Flag(mudancas, "filiais", s.MultiBranchEnabled, p.Filiais, v => s.MultiBranchEnabled = v);
        Flag(mudancas, "niveis", s.TiersEnabled, p.Niveis, v => s.TiersEnabled = v);
        Flag(mudancas, "niveis_cliente", s.CustomerTiersEnabled, p.NiveisCliente, v => s.CustomerTiersEnabled = v);
        Flag(mudancas, "niveis_equipe", s.TeamLevelsEnabled, p.NiveisEquipe, v => s.TeamLevelsEnabled = v);

        // Desligar o Financeiro desliga a Comissão junto: é o par coerente, e deixar CommissionEnabled
        // ligado por baixo faria a comissão voltar sozinha quando o Financeiro voltasse.
        if (!financeiro && s.CommissionEnabled)
        {
            s.CommissionEnabled = false;
            mudancas["comissao"] = "sim → não";
            avisos.Add("A comissão foi desligada junto com o Financeiro.");
        }

        if (p.Filiais == true && !filiaisAntes)
            avisos.Add("Filiais está previsto para depois (P2): as telas seguem com uma filial só.");

        // Desligar módulo não apaga dado — é o que a tela promete ao dono, e é verdade: nenhuma linha
        // é removida aqui, só a flag muda. O histórico volta a aparecer se o módulo for religado.
        if (mudancas.Count > 0)
        {
            s.UpdatedAt = DateTime.UtcNow;
            avisos.Add("Nada foi apagado: desligar um módulo só esconde as telas dele.");
        }

        return ResultadoDeConfiguracao.Sucesso(mudancas, avisos);
    }

    // ───────────────────────── Parâmetros ─────────────────────────

    public async Task<ResultadoDeConfiguracao> SalvarParametrosAsync(Guid tenantId, ParametrosParaSalvar p, CancellationToken ct)
    {
        var atual = await ObterAsync(tenantId, ct);
        if (atual is null) return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.NaoAchou("Oficina não encontrada."));
        var s = atual.Parametros;

        var erros = SettingsFaixas.Validar(p);
        if (erros.Count > 0)
            return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.Invalido("Confira os campos destacados.", erros));

        var m = new Dictionary<string, string>(StringComparer.Ordinal);

        Inteiro(m, "quoteValidityDays", s.QuoteValidityDays, p.QuoteValidityDays, v => s.QuoteValidityDays = v);
        // 0 na tela significa "sem lembrete"; no domínio isso é null (DOMINIO §2.2).
        if (p.QuoteReminderHours is { } qrh)
        {
            var novo = qrh <= 0 ? (int?)null : qrh;
            if (novo != s.QuoteReminderHours)
            {
                m["quoteReminderHours"] = $"{s.QuoteReminderHours?.ToString() ?? "desligado"} → {novo?.ToString() ?? "desligado"}";
                s.QuoteReminderHours = novo;
            }
        }
        Inteiro(m, "defaultWarrantyDays", s.DefaultWarrantyDays, p.DefaultWarrantyDays, v => s.DefaultWarrantyDays = v);
        Inteiro(m, "defaultWarrantyKm", s.DefaultWarrantyKm, p.DefaultWarrantyKm, v => s.DefaultWarrantyKm = v);

        Flag(m, "requireCheckInPhotos", s.RequireCheckInPhotos, p.RequireCheckInPhotos, v => s.RequireCheckInPhotos = v);
        Inteiro(m, "minCheckInPhotos", s.MinCheckInPhotos, p.MinCheckInPhotos, v => s.MinCheckInPhotos = v);
        Flag(m, "requireFullCheckIn", s.RequireFullCheckIn, p.RequireFullCheckIn, v => s.RequireFullCheckIn = v);
        Flag(m, "requireChecklistOnReady", s.RequireChecklistOnReady, p.RequireChecklistOnReady, v => s.RequireChecklistOnReady = v);
        Flag(m, "requireAfterPhotoOnReady", s.RequireAfterPhotoOnReady, p.RequireAfterPhotoOnReady, v => s.RequireAfterPhotoOnReady = v);
        Inteiro(m, "readyNotCollectedWhatsAppHours", s.ReadyNotCollectedWhatsAppHours, p.ReadyNotCollectedWhatsAppHours,
            v => s.ReadyNotCollectedWhatsAppHours = v);

        Inteiro(m, "defaultDailyKm", s.DefaultDailyKm, p.DefaultDailyKm, v => s.DefaultDailyKm = v);
        Inteiro(m, "maintenanceDueSoonDays", s.MaintenanceDueSoonDays, p.MaintenanceDueSoonDays, v => s.MaintenanceDueSoonDays = v);
        Inteiro(m, "maintenanceDueSoonKm", s.MaintenanceDueSoonKm, p.MaintenanceDueSoonKm, v => s.MaintenanceDueSoonKm = v);
        Inteiro(m, "maintenanceReminderDaysBefore", s.MaintenanceReminderDaysBefore, p.MaintenanceReminderDaysBefore,
            v => s.MaintenanceReminderDaysBefore = v);

        Hora(m, "sendWindowStart", s.SendWindowStart, p.SendWindowStart, v => s.SendWindowStart = v);
        Hora(m, "sendWindowEnd", s.SendWindowEnd, p.SendWindowEnd, v => s.SendWindowEnd = v);
        Hora(m, "reactiveWindowEnd", s.ReactiveWindowEnd, p.ReactiveWindowEnd, v => s.ReactiveWindowEnd = v);
        Hora(m, "teamWindowStart", s.TeamWindowStart, p.TeamWindowStart, v => s.TeamWindowStart = v);
        Hora(m, "teamWindowEnd", s.TeamWindowEnd, p.TeamWindowEnd, v => s.TeamWindowEnd = v);
        Inteiro(m, "marketingMaxPerCustomerPerWeek", s.MarketingMaxPerCustomerPerWeek, p.MarketingMaxPerCustomerPerWeek,
            v => s.MarketingMaxPerCustomerPerWeek = v);

        Flag(m, "mechanicCanSendQuote", s.MechanicCanSendQuote, p.MechanicCanSendQuote, v => s.MechanicCanSendQuote = v);
        Flag(m, "mechanicCanDeliver", s.MechanicCanDeliver, p.MechanicCanDeliver, v => s.MechanicCanDeliver = v);
        Flag(m, "mechanicSeesCustomerPhone", s.MechanicSeesCustomerPhone, p.MechanicSeesCustomerPhone, v => s.MechanicSeesCustomerPhone = v);

        Inteiro(m, "radarDailyLimit", s.RadarDailyLimit, p.RadarDailyLimit, v => s.RadarDailyLimit = v);
        Hora(m, "radarBatchHour", s.RadarBatchHour, p.RadarBatchHour, v => s.RadarBatchHour = v);
        Inteiro(m, "radarSuggestionTtlDays", s.RadarSuggestionTtlDays, p.RadarSuggestionTtlDays, v => s.RadarSuggestionTtlDays = v);
        Inteiro(m, "radarVehicleCooldownDays", s.RadarVehicleCooldownDays, p.RadarVehicleCooldownDays, v => s.RadarVehicleCooldownDays = v);
        Inteiro(m, "radarCustomerCooldownDays", s.RadarCustomerCooldownDays, p.RadarCustomerCooldownDays, v => s.RadarCustomerCooldownDays = v);
        Inteiro(m, "radarReentryAfterExpireDays", s.RadarReentryAfterExpireDays, p.RadarReentryAfterExpireDays,
            v => s.RadarReentryAfterExpireDays = v);
        if (SettingsFaixas.LerPapelDaFila(p.RadarDefaultQueueRole) is { } pr && pr != s.RadarDefaultQueueRole)
        {
            m["radarDefaultQueueRole"] = $"{s.RadarDefaultQueueRole} → {pr}";
            s.RadarDefaultQueueRole = pr;
        }
        Inteiro(m, "radarContactNoReplyHours", s.RadarContactNoReplyHours, p.RadarContactNoReplyHours, v => s.RadarContactNoReplyHours = v);
        Inteiro(m, "radarContactAutoCancelDays", s.RadarContactAutoCancelDays, p.RadarContactAutoCancelDays,
            v => s.RadarContactAutoCancelDays = v);

        if (p.GoogleReviewUrl is not null)
        {
            var url = p.GoogleReviewUrl.Trim();
            var novo = url.Length == 0 ? null : url;
            if (novo != s.GoogleReviewUrl)
            {
                m["googleReviewUrl"] = $"{s.GoogleReviewUrl ?? "vazio"} → {novo ?? "vazio"}";
                s.GoogleReviewUrl = novo;
            }
        }
        Decimal(m, "defaultHourlyRate", s.DefaultHourlyRate, p.DefaultHourlyRate, v => s.DefaultHourlyRate = v);
        Decimal(m, "maxDiscountPercentWithoutApproval", s.MaxDiscountPercentWithoutApproval, p.MaxDiscountPercentWithoutApproval,
            v => s.MaxDiscountPercentWithoutApproval = v);
        Decimal(m, "depositPercentForParts", s.DepositPercentForParts, p.DepositPercentForParts, v => s.DepositPercentForParts = v);

        Inteiro(m, "staleOsHours", s.StaleOsHours, p.StaleOsHours, v => s.StaleOsHours = v);
        Flag(m, "dailySummaryEnabled", s.DailySummaryEnabled, p.DailySummaryEnabled, v => s.DailySummaryEnabled = v);
        Inteiro(m, "dailySummaryHour", s.DailySummaryHour, p.DailySummaryHour, v => s.DailySummaryHour = v);
        Flag(m, "weeklySummaryEnabled", s.WeeklySummaryEnabled, p.WeeklySummaryEnabled, v => s.WeeklySummaryEnabled = v);
        Inteiro(m, "promisedAtOverdueGraceMinutes", s.PromisedAtOverdueGraceMinutes, p.PromisedAtOverdueGraceMinutes,
            v => s.PromisedAtOverdueGraceMinutes = v);
        Inteiro(m, "surveyDelayHours", s.SurveyDelayHours, p.SurveyDelayHours, v => s.SurveyDelayHours = v);
        Inteiro(m, "followUpDelayDays", s.FollowUpDelayDays, p.FollowUpDelayDays, v => s.FollowUpDelayDays = v);

        var avisos = new List<string>();
        if (s.RequireCheckInPhotos && s.MinCheckInPhotos > 0 && m.ContainsKey("minCheckInPhotos"))
            avisos.Add($"A partir de agora o orçamento só sai com {s.MinCheckInPhotos} foto(s) no check-in.");
        if (m.ContainsKey("radarDailyLimit"))
            avisos.Add($"O Radar passa a sugerir até {s.RadarDailyLimit} contatos por dia.");

        if (m.Count > 0) s.UpdatedAt = DateTime.UtcNow;
        return ResultadoDeConfiguracao.Sucesso(m, avisos);
    }

    // ───────────────────────── Termos ─────────────────────────

    public async Task<ResultadoDeConfiguracao> SalvarTermosAsync(
        Guid tenantId, string? termoCheckIn, string? termoEntrega, CancellationToken ct)
    {
        var atual = await ObterAsync(tenantId, ct);
        if (atual is null) return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.NaoAchou("Oficina não encontrada."));
        var s = atual.Parametros;

        var erros = new Dictionary<string, string>(StringComparer.Ordinal);
        if (termoCheckIn is { } tc && tc.Length > SettingsFaixas.MaxTermo)
            erros["termoCheckIn"] = $"O termo de check-in passou de {SettingsFaixas.MaxTermo} caracteres.";
        if (termoEntrega is { } te && te.Length > SettingsFaixas.MaxTermo)
            erros["termoEntrega"] = $"O termo de entrega passou de {SettingsFaixas.MaxTermo} caracteres.";
        if (erros.Count > 0)
            return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.Invalido("Confira os campos destacados.", erros));

        var m = new Dictionary<string, string>(StringComparer.Ordinal);

        // Só o TAMANHO entra no log: o texto do termo tem centenas de caracteres e encheria o diff
        // da auditoria sem ajudar ninguém a entender o que mudou.
        if (termoCheckIn is not null && termoCheckIn != s.CheckInTermText)
        {
            m["termoCheckIn"] = $"{s.CheckInTermText.Length} → {termoCheckIn.Length} caracteres";
            s.CheckInTermText = termoCheckIn;
        }
        if (termoEntrega is not null && termoEntrega != s.DeliveryTermText)
        {
            m["termoEntrega"] = $"{s.DeliveryTermText.Length} → {termoEntrega.Length} caracteres";
            s.DeliveryTermText = termoEntrega;
        }

        var avisos = new List<string>();
        if (m.Count > 0)
        {
            s.UpdatedAt = DateTime.UtcNow;
            // O termo vai junto com a OS no momento da assinatura (snapshot em ServiceOrder):
            // mudar aqui não reescreve o que já foi assinado.
            avisos.Add("As OS já assinadas guardam o termo antigo; o texto novo vale para as próximas.");
        }

        return ResultadoDeConfiguracao.Sucesso(m, avisos);
    }

    // ───────────────────────── Chips de queixa ─────────────────────────

    public async Task<ResultadoDeConfiguracao> SalvarChipsAsync(Guid tenantId, IReadOnlyList<string>? chips, CancellationToken ct)
    {
        var atual = await ObterAsync(tenantId, ct);
        if (atual is null) return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.NaoAchou("Oficina não encontrada."));
        var s = atual.Parametros;

        if (chips is null)
            return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.Campo("chipsQueixa", "Envie a lista de chips."));

        var limpos = new List<string>();
        foreach (var bruto in chips)
        {
            var chip = bruto?.Trim();
            if (string.IsNullOrEmpty(chip)) continue;
            if (chip.Length > SettingsFaixas.MaxTamanhoDoChip)
                return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.Campo(
                    "chipsQueixa", $"\"{chip[..Math.Min(20, chip.Length)]}…\" passou de {SettingsFaixas.MaxTamanhoDoChip} caracteres."));
            if (limpos.Any(c => c.Equals(chip, StringComparison.OrdinalIgnoreCase))) continue;
            limpos.Add(chip);
        }

        if (limpos.Count > SettingsFaixas.MaxChips)
            return ResultadoDeConfiguracao.Falha(ConfiguracaoErro.Campo(
                "chipsQueixa", $"São no máximo {SettingsFaixas.MaxChips} chips — mais que isso não cabe na tela do celular."));

        var antes = LerChips(s);
        var json = JsonSerializer.Serialize(limpos);
        var m = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!antes.SequenceEqual(limpos, StringComparer.Ordinal))
        {
            m["chipsQueixa"] = $"{antes.Count} → {limpos.Count} chips";
            s.ComplaintChipsJson = json;
            s.UpdatedAt = DateTime.UtcNow;
        }

        return ResultadoDeConfiguracao.Sucesso(m);
    }

    public IReadOnlyList<string> LerChips(TenantSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.ComplaintChipsJson)) return SeedData.ChipsDeQueixaPadrao;
        try
        {
            return JsonSerializer.Deserialize<List<string>>(settings.ComplaintChipsJson) ?? [];
        }
        catch (JsonException)
        {
            // jsonb escrito à mão no banco não derruba a tela de Configurações: cai nos padrões.
            return SeedData.ChipsDeQueixaPadrao;
        }
    }

    // ───────────────────────── Auxiliares ─────────────────────────

    private static string? Vazio(string? valor) => string.IsNullOrWhiteSpace(valor) ? null : valor;

    /// <summary>
    /// Guarda o endereço do logo SEM o token de acesso.
    ///
    /// O <c>POST /api/arquivos</c> devolve <c>/api/arquivos/{chave}?t={exp}.{assinatura}</c>, e esse
    /// token expira em 1 h (<c>IFileStorage.GetUrl</c>). Gravar a URL com token deixaria o logo
    /// funcionando hoje e quebrado amanhã — em toda OS impressa e em toda página <c>/p/*</c>. URL de
    /// fora (a oficina que já hospeda o logo em outro lugar) passa intacta.
    ///
    /// <b>Pendência da fundação, anotada para o integrador:</b> a chave fica em
    /// <c>tenants/{id}/logo/…</c>, que <c>IFileStorage.EhChavePublica</c> NÃO considera pública, e um
    /// <c>&lt;img src&gt;</c> não manda o <c>Authorization</c>. Até a fundação tratar o escopo
    /// <c>logo</c> como público (o logo da oficina já aparece nas páginas anônimas, não é dado de
    /// cliente) ou servir o logo por rota própria, o caminho que funciona é a URL externa.
    /// </summary>
    public static string? LogoNormalizado(string? valor)
    {
        var url = valor?.Trim();
        if (url is null || url.Length == 0) return url;
        if (!url.Contains("/api/arquivos/", StringComparison.OrdinalIgnoreCase)) return url;

        var interrogacao = url.IndexOf('?', StringComparison.Ordinal);
        return interrogacao < 0 ? url : url[..interrogacao];
    }

    private static void Trocar(Dictionary<string, string> m, string campo, string? antes, string? novo, Action<string?> aplicar)
    {
        if (novo is null) return;
        var normalizado = novo.Length == 0 ? null : novo;
        if (string.Equals(antes, normalizado, StringComparison.Ordinal)) return;
        m[campo] = $"{antes ?? "vazio"} → {normalizado ?? "vazio"}";
        aplicar(novo);
    }

    private static void Flag(Dictionary<string, string> m, string campo, bool antes, bool? novo, Action<bool> aplicar)
    {
        if (novo is not { } v || v == antes) return;
        m[campo] = $"{(antes ? "sim" : "não")} → {(v ? "sim" : "não")}";
        aplicar(v);
    }

    private static void Inteiro(Dictionary<string, string> m, string campo, int antes, int? novo, Action<int> aplicar)
    {
        if (novo is not { } v || v == antes) return;
        m[campo] = $"{antes} → {v}";
        aplicar(v);
    }

    private static void Decimal(Dictionary<string, string> m, string campo, decimal antes, decimal? novo, Action<decimal> aplicar)
    {
        if (novo is not { } v || v == antes) return;
        m[campo] = $"{antes:0.##} → {v:0.##}";
        aplicar(v);
    }

    private static void Hora(Dictionary<string, string> m, string campo, TimeOnly antes, string? novo, Action<TimeOnly> aplicar)
    {
        if (SettingsFaixas.LerHora(novo) is not { } v || v == antes) return;
        m[campo] = $"{SettingsFaixas.Escrever(antes)} → {SettingsFaixas.Escrever(v)}";
        aplicar(v);
    }
}
