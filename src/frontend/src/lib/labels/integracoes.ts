// Rótulos pt-BR do módulo `integracoes` (NF-07). Espelha MareAuto.API.Common.Rotulos.Integracoes.
// O integrador re-exporta daqui em `src/lib/labels.ts`.
import type { IntegrationStatus } from "@/lib/api/types";
import type { AiUseCaseKey, IntegrationProvider, WhatsAppEstado } from "@/lib/api/integracoes";

export const INTEGRATION_PROVIDER_LABELS: Record<IntegrationProvider, string> = {
    uazapi: "WhatsApp (uazapi)",
    kyllm: "IA (KyLLM)",
    plate: "Consulta de placa",
    fipe: "Tabela FIPE",
    images: "Imagens e logos de veículo",
    pix: "PIX",
    storage: "Armazenamento de arquivos",
    email: "E-mail (SMTP)",
    webhooks: "Webhooks de saída",
    webpush: "Notificações no navegador",
    fiscal: "Nota fiscal",
};

/** "Não configurada" e não "Desconhecido": é o que o dono da oficina entende olhando o card. */
export const INTEGRATION_STATUS_LABELS: Record<IntegrationStatus, string> = {
    Unknown: "Não configurada",
    Ok: "Funcionando",
    Error: "Com erro",
};

/** Cor do ponto e do badge por status (só tokens semânticos). */
export const INTEGRATION_STATUS_COLORS: Record<IntegrationStatus, "gray" | "success" | "error"> = {
    Unknown: "gray",
    Ok: "success",
    Error: "error",
};

export const WHATSAPP_ESTADO_LABELS: Record<WhatsAppEstado, string> = {
    connected: "Conectado",
    connecting: "Conectando",
    disconnected: "Desconectado",
    hibernated: "Hibernado",
    unknown: "Desconhecido",
};

/** Verde conectado · amarelo conectando · vermelho fora · cinza desconhecido (TELAS §3.28). */
export const WHATSAPP_ESTADO_COLORS: Record<WhatsAppEstado, "success" | "warning" | "error" | "gray"> = {
    connected: "success",
    connecting: "warning",
    disconnected: "error",
    hibernated: "warning",
    unknown: "gray",
};

/** Uma linha dizendo o que fazer, para o card não deixar o dono adivinhando. */
export const WHATSAPP_ESTADO_AJUDA: Record<WhatsAppEstado, string> = {
    connected: "A oficina está enviando e recebendo mensagens.",
    connecting: "Pareando. Se demorar, leia o QR Code na uazapi de novo.",
    disconnected: "Pareie o número lendo o QR Code na uazapi. As mensagens ficam na fila até voltar.",
    hibernated: "A uazapi hibernou a instância. Abra a instância para reativar.",
    unknown: "Não foi possível ler o estado da sessão. Confira o servidor e o token.",
};

export const AI_USE_CASE_LABELS: Record<AiUseCaseKey, string> = {
    Radar: "Texto do Radar",
    RadarRegenerate: "Regerar mensagem do Radar",
    Diagnosis: "Queixa → diagnóstico",
    QuoteSuggest: "Sugestão de itens",
    MessageDraft: "Redigir mensagem",
    SurveyClassify: "Classificar pesquisa",
    MaintenanceSchedule: "Plano de manutenção",
    Test: "Teste da integração",
};

/** Toggles por uso no card da IA (IA.md §0) — a chave é o campo em `config.usos`. */
export const AI_USO_LABELS: Record<string, string> = {
    radar: "Textos do Radar",
    diagnostico: "Queixa → diagnóstico",
    orcamento: "Sugestão de itens de orçamento",
    mensagens: "Redigir mensagem ao cliente",
    pesquisa: "Classificar comentário da pesquisa",
    plano: "Plano de manutenção por modelo",
};

export const PLATE_PROVEDOR_LABELS: Record<string, string> = {
    none: "Nenhum (cadastro manual pela FIPE)",
    apiplacas: "API Placas",
    apibrasil: "API Brasil",
};

export const STORAGE_PROVIDER_LABELS: Record<string, string> = {
    Local: "Disco do servidor",
    S3: "Bucket compatível com S3",
};

export const integrationProviderLabel = (provider: IntegrationProvider) => INTEGRATION_PROVIDER_LABELS[provider] ?? provider;

export const integrationStatusLabel = (status: IntegrationStatus) => INTEGRATION_STATUS_LABELS[status] ?? status;

export const whatsAppEstadoLabel = (estado: WhatsAppEstado | string | null | undefined) =>
    WHATSAPP_ESTADO_LABELS[(estado ?? "unknown") as WhatsAppEstado] ?? WHATSAPP_ESTADO_LABELS.unknown;

export const aiUseCaseLabel = (caso: AiUseCaseKey) => AI_USE_CASE_LABELS[caso] ?? caso;

/** Mensagem do campo de segredo: nunca mostramos o valor, só o final. */
export const segredoHint = (final4: string | null | undefined) =>
    final4 ? `Gravado · termina em ${final4}. Deixe em branco para manter.` : "Nenhum valor gravado ainda.";

/** Aviso fixo do card de WhatsApp (INTEGRACOES §1) — o risco é real e precisa estar visível. */
export const AVISO_CHIP_DEDICADO =
    "Use um chip dedicado da oficina. Em envio massivo o número pode ser bloqueado pela Meta se receber denúncias.";

export const AVISO_TOKEN_DE_INSTANCIA =
    "É o token da INSTÂNCIA, não o token de servidor (admintoken). O token de servidor não é aceito.";

export const AVISO_EM_BREVE = "Este card é informativo: a integração entra numa próxima entrega.";
