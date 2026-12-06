// Rótulos pt-BR do módulo `clientes` (DOMINIO §7). Espelha `MareAuto.API.Common.Rotulos.Clientes`.
// O integrador re-exporta daqui em `src/lib/labels.ts`.
import type { ConsentChannel, ConsentPurpose, ConsentSource, CustomerType, PreferredChannel } from "@/lib/api/types";

export const CUSTOMER_TYPE_LABELS: Record<CustomerType, string> = {
    Individual: "Pessoa física",
    Company: "Pessoa jurídica",
};

/** Versão curta para tabela e cards, onde a coluna é estreita. */
export const CUSTOMER_TYPE_SHORT_LABELS: Record<CustomerType, string> = {
    Individual: "PF",
    Company: "PJ",
};

export const PREFERRED_CHANNEL_LABELS: Record<PreferredChannel, string> = {
    WhatsApp: "WhatsApp",
    Phone: "Telefone",
    Email: "E-mail",
    None: "Não quer ser contatado",
};

export const CONSENT_CHANNEL_LABELS: Record<ConsentChannel, string> = {
    WhatsApp: "WhatsApp",
    Email: "E-mail",
};

/** Texto que o cliente entende — é o mesmo da página pública de preferências. */
export const CONSENT_PURPOSE_LABELS: Record<ConsentPurpose, string> = {
    Transactional: "Avisos sobre o serviço",
    Marketing: "Lembretes e sugestões de manutenção",
};

export const CONSENT_PURPOSE_HINTS: Record<ConsentPurpose, string> = {
    Transactional: "Orçamento, carro pronto, entrega e pesquisa. São necessários para o atendimento.",
    Marketing: "Revisão prevista, garantia a vencer e novidades da oficina.",
};

export const CONSENT_SOURCE_LABELS: Record<ConsentSource, string> = {
    Registration: "Cadastro",
    CheckIn: "Check-in assinado",
    PublicLink: "Link enviado ao cliente",
    Reception: "Recepção",
    Import: "Importação",
    Inbound: "Resposta no WhatsApp",
};

/** Origens sugeridas do cadastro (CLI-01). Campo livre no banco; a tela oferece estas. */
export const CUSTOMER_SOURCES = ["Indicação", "Google", "Passante", "Radar", "Outro"] as const;

export const CUSTOMER_TYPE_ITEMS = (Object.keys(CUSTOMER_TYPE_LABELS) as CustomerType[]).map((id) => ({
    id,
    label: CUSTOMER_TYPE_LABELS[id],
}));

export const PREFERRED_CHANNEL_ITEMS = (Object.keys(PREFERRED_CHANNEL_LABELS) as PreferredChannel[]).map((id) => ({
    id,
    label: PREFERRED_CHANNEL_LABELS[id],
}));

export const CUSTOMER_SOURCE_ITEMS = CUSTOMER_SOURCES.map((id) => ({ id, label: id }));
