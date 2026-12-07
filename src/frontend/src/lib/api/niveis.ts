// Níveis (API.md §25): a escada do cliente, a marca **Cliente+ (VIP, separada da escada)** e os
// níveis da equipe. Único arquivo do módulo que fala HTTP (CONTEXTO §5.2).
// Chaves de cache: ["niveis", tenantId, ...].
//
// Quatro decisões que explicam o tamanho deste arquivo:
//
//  1. TODA RESPOSTA É NORMALIZADA AQUI. Campo de lista que volta `null` (`degraus`, `condicoes`,
//     `cortesias`, `de`) derruba a tela inteira num `.map` e não dá erro de compilação. As funções
//     `do*` abaixo garantem lista vazia em vez de `null`, número em vez de `undefined` e `beneficios`
//     sempre no mesmo formato. A tela pode escrever `config.degraus.map(...)` sem defesa.
//
//  2. O CATÁLOGO DE MÉTRICAS VEM DA API (`metricas`), não daqui. O editor de regra é montado a
//     partir dele (API §25.1): o front não tem — e não pode ter — a lista de métricas escrita no
//     código, senão ligar o módulo financeiro deixaria de acrescentar métrica sem deploy do front.
//     `labels/niveis.ts` só traz rótulo de RESERVA para quando a resposta vier sem `rotulo`.
//
//  3. A REGRA TEM O FORMATO DO AVALIADOR DO BACKEND, verificado em
//     `MareAuto.Infrastructure/Services/Niveis/RegrasDeNivel.cs`:
//     `{ "modo": "e" | "ou", "condicoes": [ { "campo", "op", "valor" } | <grupo> ] }`,
//     operadores `= != > >= < <= contem`, aninhamento de dois níveis, 24 condições no máximo, e
//     **lista vazia = regra que nunca bate** (não "bate sempre"). É o que faz a marca Cliente+
//     nascer manual (NIVEIS §2.2).
//
//  4. BENEFÍCIO ACEITA AS DUAS FORMAS NA LEITURA. API §25.1 não diz o formato de `beneficios` no
//     `config` (§25.2 mostra `[{chave, rotulo, valor, fonte}]`, mas aquele é o benefício EFETIVO de
//     um cliente, já resolvido). Então a leitura aceita objeto (`{descontoPercentual: 10}`) ou lista
//     (`[{chave:"descontoPercentual", valor:10}]`), e a escrita manda objeto — num lugar só
//     (`beneficiosParaApi`), para o integrador trocar numa linha se o backend fechar na outra forma.
import { ApiError, request } from "./client";

// ── Regra (mesmo avaliador para degrau, Cliente+ e requisito da equipe) ───

export type ModoDeRegra = "e" | "ou";
export type OperadorDeRegra = "=" | "!=" | ">" | ">=" | "<" | "<=" | "contem";
export type ValorDeRegra = string | number | boolean | null;

/** Um nó: ou condição (`campo` preenchido), ou grupo (`condicoes` preenchido). Nunca os dois. */
export interface NoDeRegra {
    modo?: ModoDeRegra;
    condicoes?: NoDeRegra[];
    campo?: string;
    op?: OperadorDeRegra;
    valor?: ValorDeRegra;
}

/** Limites do avaliador do backend (`RegrasDeNivel`). A tela impede antes de o PUT recusar. */
export const REGRA_MAX_CONDICOES = 24;
export const REGRA_PROFUNDIDADE_MAXIMA = 2;
export const REGRA_OPERADORES: OperadorDeRegra[] = ["=", "!=", ">", ">=", "<", "<=", "contem"];

/** Tipo do campo de métrica, como o catálogo da API o declara. */
export type TipoDeMetrica = "numero" | "dinheiro" | "percentual" | "booleano" | "texto" | "data";

/** Faixa saudável da métrica da equipe (NIVEIS §3.2: faixa, não corrida). */
export interface FaixaDeMetrica {
    de: number | null;
    ate: number | null;
}

export interface MetricaDeNivel {
    campo: string;
    rotulo: string;
    tipo: TipoDeMetrica;
    unidade: string | null;
    /** Só no catálogo da equipe: o alvo da métrica. */
    alvo: number | null;
    /** Só no catálogo da equipe: a faixa saudável. */
    faixa: FaixaDeMetrica | null;
}

// ── Benefícios do cliente (degrau e Cliente+ têm o MESMO conjunto, NIVEIS §1.4/§2.2) ──

export const BENEFICIO_CHAVES = ["descontoPercentual", "prioridadeAgenda", "garantiaDias", "garantiaKm", "cortesias", "pesoRadar", "avisarSubida"] as const;

export type BeneficioChave = (typeof BENEFICIO_CHAVES)[number];

export interface BeneficiosDeCliente {
    /** Percentual sugerido no orçamento; o desconto manual maior continua vencendo. */
    descontoPercentual: number | null;
    /** Peso na fila de encaixe e lista de espera. */
    prioridadeAgenda: number | null;
    garantiaDias: number | null;
    garantiaKm: number | null;
    /** Texto livre que a recepção oferece no check-in. */
    cortesias: string[];
    pesoRadar: number | null;
    /** Mensagem comemorativa ao cliente; só com consentimento de marketing. */
    avisarSubida: boolean;
    /**
     * Toda chave de benefício que esta tela NÃO edita, guardada como veio para VOLTAR como veio.
     * Sem isto, salvar a régua apagaria em silêncio o que o backend já grava e o front ainda não
     * mostra (hoje, `modeloDeMensagemRadar`) — e ninguém descobriria pelo erro, porque não haveria
     * erro.
     */
    extras: Record<string, unknown>;
}

export const BENEFICIOS_VAZIOS: BeneficiosDeCliente = {
    descontoPercentual: null,
    prioridadeAgenda: null,
    garantiaDias: null,
    garantiaKm: null,
    cortesias: [],
    pesoRadar: null,
    avisarSubida: false,
    extras: {},
};

/** Efeitos do nível da equipe (NIVEIS §3.3). */
export const EFEITO_CHAVES = ["comissaoPercentual", "limiteDeDesconto", "podeMarcarProntoSemConferencia", "pesoNaAtribuicao"] as const;

export type EfeitoChave = (typeof EFEITO_CHAVES)[number];

export interface EfeitosDeNivel {
    /** Soma ao percentual do serviço; só com o módulo financeiro ligado. */
    comissaoPercentual: number | null;
    /** Autonomia: até quanto de desconto a pessoa pode dar sem aprovação. */
    limiteDeDesconto: number | null;
    /** Autonomia: marcar "Pronto" sem conferência de outra pessoa. */
    podeMarcarProntoSemConferencia: boolean;
    /** Peso na sugestão de atribuição: maior aparece primeiro. 0 = sem preferência. */
    pesoNaAtribuicao: number | null;
    /** Mesmo motivo do `extras` dos benefícios: o que a tela não edita volta como veio. */
    extras: Record<string, unknown>;
}

export const EFEITOS_VAZIOS: EfeitosDeNivel = {
    comissaoPercentual: null,
    limiteDeDesconto: null,
    podeMarcarProntoSemConferencia: false,
    pesoNaAtribuicao: null,
    extras: {},
};

/** Benefício já resolvido pelo melhor-dos-dois (API §25.2): cada linha diz DE ONDE veio. */
export type FonteDeBeneficio = "degrau" | "vip";

export interface BeneficioEfetivo {
    chave: string;
    rotulo: string;
    valor: number | string | boolean | string[] | null;
    fonte: FonteDeBeneficio;
}

// ── Régua do cliente ──────────────────────────────────────────────────────

export interface DegrauDeCliente {
    id: string;
    nome: string;
    /** 1 = base ("todo mundo"): sem regra e não removível (NIVEIS §1.3). */
    ordem: number;
    cor: string | null;
    regras: NoDeRegra | null;
    beneficios: BeneficiosDeCliente;
    ativo: boolean;
    /** Quantos clientes estão nele hoje. */
    clientes: number;
    /**
     * Dias fora da regra antes de cair DESTE degrau. Não está em API §25.1 e a tela não o edita —
     * é lido e devolvido igual na gravação, para o `PUT` da escada inteira não zerar o que a oficina
     * configurou por outro caminho.
     */
    carenciaDias: number | null;
}

export interface MarcaVipConfig {
    ligado: boolean;
    nome: string;
    cor: string | null;
    /** Nasce `false`: por padrão Cliente+ é marca na mão (NIVEIS §2.2). */
    automaticoLigado: boolean;
    regras: NoDeRegra | null;
    beneficios: BeneficiosDeCliente;
    carenciaDias: number;
    avisarCliente: boolean;
    clientes: number;
}

export interface ClienteConfig {
    /** `CustomerTiersEnabled`. Com `TiersEnabled=false` a rota nem responde (409 `niveis_desligado`). */
    ligado: boolean;
    degraus: DegrauDeCliente[];
    vip: MarcaVipConfig;
    /** Catálogo de campos do editor de regra. */
    metricas: MetricaDeNivel[];
    calculadoEm: string | null;
}

export interface NivelDaEquipe {
    id: string;
    nome: string;
    ordem: number;
    cor: string | null;
    requisitos: NoDeRegra | null;
    efeitos: EfeitosDeNivel;
    ativo: boolean;
    /** Quantas pessoas estão nele hoje. */
    pessoas: number;
}

export interface EquipeConfig {
    /** `TeamLevelsEnabled`. */
    ligado: boolean;
    /** O mural (NIVEIS §3.4): opt-in, desligado por padrão. */
    rankingPublico: boolean;
    niveis: NivelDaEquipe[];
    metricas: MetricaDeNivel[];
    calculadoEm: string | null;
}

// ── Corpos de gravação ────────────────────────────────────────────────────

export interface DegrauBody {
    /** Ausente ou `null` = degrau novo. */
    id?: string | null;
    nome: string;
    ordem: number;
    cor: string | null;
    regras: NoDeRegra | null;
    beneficios: Record<string, unknown>;
    ativo: boolean;
    /** Devolvido como veio; ausente = o servidor mantém o que já tem. */
    carenciaDias?: number | null;
}

/** A escada INTEIRA de uma vez (API §25.1): renomear, reordenar e mexer no número é uma edição só. */
export interface DegrausBody {
    degraus: DegrauBody[];
}

export interface VipBody {
    ligado?: boolean;
    nome?: string;
    cor?: string | null;
    automaticoLigado?: boolean;
    regras?: NoDeRegra | null;
    beneficios?: Record<string, unknown>;
    carenciaDias?: number;
    avisarCliente?: boolean;
}

/**
 * Corpo da simulação: o mesmo das duas gravações, junto e **sem salvar** (API §25.1).
 * O `vip` entra embrulhado porque no `PUT /cliente/vip` ele é o corpo inteiro (campos na raiz) e
 * aqui precisa conviver com `degraus` — anotado no relatório como divergência de contrato.
 */
export interface SimularBody {
    degraus?: DegrauBody[];
    vip?: VipBody;
}

export interface NivelDaEquipeBody {
    id?: string | null;
    nome: string;
    ordem: number;
    cor: string | null;
    requisitos: NoDeRegra | null;
    efeitos: Record<string, unknown>;
    ativo: boolean;
}

export interface NiveisDaEquipeBody {
    niveis: NivelDaEquipeBody[];
}

// ── Simulação ─────────────────────────────────────────────────────────────

export interface OrigemNaSimulacao {
    /** Nome do degrau de onde o cliente sai. */
    degrau: string;
    quantos: number;
}

export interface DegrauSimulado {
    nome: string;
    ordem: number;
    clientes: number;
    de: OrigemNaSimulacao[];
}

export interface VipSimulado {
    quantos: number;
    ganham: number;
    perdem: number;
}

export interface Simulacao {
    degraus: DegrauSimulado[];
    /** `null` quando a simulação não incluiu a marca. */
    vip: VipSimulado | null;
}

// ── Ficha do cliente e da equipe ──────────────────────────────────────────

export interface DegrauResumo {
    id: string | null;
    nome: string;
    cor: string | null;
    ordem: number;
}

/**
 * O selo como os OUTROS módulos o entregam embutido no próprio DTO (API §25, NIV-09):
 * `{degrau:{nome,cor,ordem}, vip:bool}`. É o que `SeloDeNivel`/`SeloVip` consomem — nenhuma lista
 * busca nível por linha (seria N+1 no celular da recepção).
 */
export interface SeloDoCliente {
    degrau: DegrauResumo | null;
    vip: boolean;
}

export interface OverrideDeDegrau {
    degrauId: string;
    ate: string | null;
    motivo: string;
}

export interface EstadoVipDoCliente {
    marcado: boolean;
    desde: string | null;
    /**
     * Existe DECISÃO HUMANA valendo. Com `marcado`, dá os três estados de NIVEIS §2.3:
     * marcado+manual = uma pessoa marcou e nenhum worker tira; não marcado+manual = uma pessoa
     * DESMARCOU e fica desmarcado mesmo que a regra bata; sem manual = quem manda é o automático.
     */
    manual: boolean;
    ate: string | null;
    motivo: string | null;
    /** Nome e cor da marca, para o selo não precisar de uma segunda chamada. */
    nome: string | null;
    cor: string | null;
}

export interface LinhaDeHistorico {
    /** "Degrau" ou "Vip": sem isto a linha não diz se fala da escada ou da marca. */
    tipo: string | null;
    de: string | null;
    para: string;
    motivo: string;
    automatico: boolean;
    por: string | null;
    em: string;
}

export interface NivelDoCliente {
    degrau: DegrauResumo | null;
    manual: OverrideDeDegrau | null;
    vip: EstadoVipDoCliente;
    /** Já resolvido pelo melhor-dos-dois; cada linha diz de onde veio (NIVEIS §2.4). */
    beneficios: BeneficioEfetivo[];
    metricas: Record<string, number | boolean | string | null>;
    score: number | null;
    calculadoEm: string | null;
    historico: LinhaDeHistorico[];
}

export interface MetricaDaPessoa {
    campo: string;
    rotulo: string;
    valor: number | boolean | string | null;
    alvo: number | null;
    faixa: FaixaDeMetrica | null;
    peso: number | null;
    /** A conta aberta de como o número saiu (NIVEIS §3.4). */
    conta: string | null;
}

export interface PessoaDaEquipe {
    userId: string;
    nome: string;
    papel: string | null;
    nivel: DegrauResumo | null;
    pontos: number | null;
    nivelDesde: string | null;
}

export interface NivelDaPessoa {
    nivel: DegrauResumo | null;
    pontos: number | null;
    nivelDesde: string | null;
    metricas: MetricaDaPessoa[];
    historico: LinhaDeHistorico[];
}

/**
 * Queda que o worker SUGERIU e que espera confirmação humana (NIVEIS §3.4; API §25.3).
 * A §25.3 não detalha o corpo desta rota — a leitura abaixo tolera campos ausentes e o relatório
 * registra a divergência.
 */
export interface QuedaPendente {
    userId: string;
    nome: string;
    de: DegrauResumo | null;
    para: DegrauResumo | null;
    motivo: string;
    sugeridaEm: string | null;
}

export interface FixarDegrauBody {
    degrauId: string;
    /** Obrigatório (API §25.2). */
    motivo: string;
    ate?: string | null;
}

export interface MarcarVipBody {
    /** `false` desmarca E mantém desmarcado, mesmo que a regra automática bata (NIVEIS §2.3). */
    marcar: boolean;
    motivo: string;
    ate?: string | null;
}

export interface NivelDaEquipePessoaBody {
    nivelId: string;
    motivo: string;
}

// ── Leitura tolerante ─────────────────────────────────────────────────────

type Bruto = Record<string, unknown>;

function obj(valor: unknown): Bruto {
    return valor && typeof valor === "object" && !Array.isArray(valor) ? (valor as Bruto) : {};
}

function lista(valor: unknown): unknown[] {
    return Array.isArray(valor) ? valor : [];
}

function texto(valor: unknown, padrao = ""): string {
    return typeof valor === "string" ? valor : padrao;
}

function textoOuNulo(valor: unknown): string | null {
    return typeof valor === "string" && valor !== "" ? valor : null;
}

function numero(valor: unknown, padrao = 0): number {
    const n = typeof valor === "string" ? Number(valor.replace(",", ".")) : valor;
    return typeof n === "number" && Number.isFinite(n) ? n : padrao;
}

function numeroOuNulo(valor: unknown): number | null {
    if (valor === null || valor === undefined || valor === "") return null;
    const n = typeof valor === "string" ? Number(valor.replace(",", ".")) : valor;
    return typeof n === "number" && Number.isFinite(n) ? n : null;
}

function booleano(valor: unknown, padrao = false): boolean {
    return typeof valor === "boolean" ? valor : padrao;
}

/** Texto, número ou booleano — o que o avaliador aceita como `valor` de condição. */
function valorSimples(valor: unknown): number | string | boolean | null {
    if (typeof valor === "number" || typeof valor === "string" || typeof valor === "boolean") return valor;
    return null;
}

function doFaixa(valor: unknown): FaixaDeMetrica | null {
    if (Array.isArray(valor)) {
        if (valor.length === 0) return null;
        return { de: numeroOuNulo(valor[0]), ate: numeroOuNulo(valor[1]) };
    }
    if (!valor || typeof valor !== "object") return null;
    const bruto = obj(valor);
    const de = numeroOuNulo(bruto.de ?? bruto.min ?? bruto.minimo);
    const ate = numeroOuNulo(bruto.ate ?? bruto.max ?? bruto.maximo);
    return de === null && ate === null ? null : { de, ate };
}

const TIPOS_DE_METRICA: TipoDeMetrica[] = ["numero", "dinheiro", "percentual", "booleano", "texto", "data"];

function doMetrica(valor: unknown): MetricaDeNivel {
    const bruto = obj(valor);
    const campo = texto(bruto.campo);
    const tipo = texto(bruto.tipo) as TipoDeMetrica;
    return {
        campo,
        // Rótulo vazio é o defeito que deixa a tela cheia de "undefined": cai no nome do campo.
        rotulo: texto(bruto.rotulo) || campo,
        tipo: TIPOS_DE_METRICA.includes(tipo) ? tipo : "numero",
        unidade: textoOuNulo(bruto.unidade),
        alvo: numeroOuNulo(bruto.alvo),
        faixa: doFaixa(bruto.faixa),
    };
}

/** Lê a regra guardada. `{}` e `null` viram `null` — "sem regra", que nunca bate. */
export function doRegra(valor: unknown): NoDeRegra | null {
    if (!valor || typeof valor !== "object") return null;
    const bruto = obj(valor);

    if (Array.isArray(bruto.condicoes)) {
        const condicoes = bruto.condicoes.map(doRegra).filter((n): n is NoDeRegra => n !== null);
        const modo: ModoDeRegra = texto(bruto.modo).toLowerCase() === "ou" ? "ou" : "e";
        return { modo, condicoes };
    }

    const campo = texto(bruto.campo);
    if (!campo) return null;
    const op = texto(bruto.op, "=") as OperadorDeRegra;
    return {
        campo,
        op: REGRA_OPERADORES.includes(op) ? op : "=",
        valor: valorSimples(bruto.valor),
    };
}

/** Conta as condições (sem os grupos) de uma regra — o limite do avaliador é sobre elas. */
export function contarCondicoes(regra: NoDeRegra | null | undefined): number {
    if (!regra) return 0;
    if (regra.condicoes) return regra.condicoes.reduce((total, filho) => total + contarCondicoes(filho), 0);
    return regra.campo ? 1 : 0;
}

/**
 * Aceita `{descontoPercentual: 10}` e `[{chave:"descontoPercentual", valor:10}]` (ver a nota 4 no
 * topo). Chave desconhecida é ignorada em silêncio: benefício novo no backend não pode derrubar a
 * tela antiga.
 */
export function beneficiosDaApi(valor: unknown): BeneficiosDeCliente {
    const bruto = Array.isArray(valor) ? Object.fromEntries(valor.map((item) => [texto(obj(item).chave), obj(item).valor])) : obj(valor);

    return {
        descontoPercentual: numeroOuNulo(bruto.descontoPercentual),
        prioridadeAgenda: numeroOuNulo(bruto.prioridadeAgenda),
        garantiaDias: numeroOuNulo(bruto.garantiaDias ?? bruto.garantiaDiasExtra),
        garantiaKm: numeroOuNulo(bruto.garantiaKm ?? bruto.garantiaKmExtra),
        cortesias: lista(bruto.cortesias)
            .map((c) => texto(c).trim())
            .filter((c) => c !== ""),
        pesoRadar: numeroOuNulo(bruto.pesoRadar),
        avisarSubida: booleano(bruto.avisarSubida),
        extras: sobras(bruto, BENEFICIO_CHAVES),
    };
}

/**
 * O que não é chave conhecida. Guardado para voltar IGUAL na gravação: a tela edita o que mostra e
 * não apaga o que não mostra. Hoje é o `modeloDeMensagemRadar` (NIVEIS §1.4), que o backend já
 * grava e esta tela ainda não edita — sem este desvio, salvar a régua o apagaria em silêncio.
 */
function sobras(bruto: Bruto, conhecidas: readonly string[]): Record<string, unknown> {
    const resto: Record<string, unknown> = {};
    for (const [chave, valor] of Object.entries(bruto)) {
        if (conhecidas.includes(chave) || chave === "garantiaDiasExtra" || chave === "garantiaKmExtra") continue;
        resto[chave] = valor;
    }
    return resto;
}

/** Único lugar que escolhe o formato enviado. Trocar aqui troca em toda a tela. */
export function beneficiosParaApi(b: BeneficiosDeCliente): Record<string, unknown> {
    return {
        // `extras` primeiro: as chaves conhecidas abaixo mandam, e o que a tela não edita sobrevive.
        ...b.extras,
        descontoPercentual: b.descontoPercentual,
        prioridadeAgenda: b.prioridadeAgenda,
        garantiaDias: b.garantiaDias,
        garantiaKm: b.garantiaKm,
        cortesias: b.cortesias,
        pesoRadar: b.pesoRadar,
        avisarSubida: b.avisarSubida,
    };
}

export function efeitosDaApi(valor: unknown): EfeitosDeNivel {
    const bruto = Array.isArray(valor) ? Object.fromEntries(valor.map((item) => [texto(obj(item).chave), obj(item).valor])) : obj(valor);

    return {
        comissaoPercentual: numeroOuNulo(bruto.comissaoPercentual),
        limiteDeDesconto: numeroOuNulo(bruto.limiteDeDesconto),
        podeMarcarProntoSemConferencia: booleano(bruto.podeMarcarProntoSemConferencia),
        pesoNaAtribuicao: numeroOuNulo(bruto.pesoNaAtribuicao),
        extras: sobras(bruto, EFEITO_CHAVES),
    };
}

export function efeitosParaApi(e: EfeitosDeNivel): Record<string, unknown> {
    return {
        ...e.extras,
        comissaoPercentual: e.comissaoPercentual,
        limiteDeDesconto: e.limiteDeDesconto,
        podeMarcarProntoSemConferencia: e.podeMarcarProntoSemConferencia,
        pesoNaAtribuicao: e.pesoNaAtribuicao,
    };
}

function doDegrauResumo(valor: unknown): DegrauResumo | null {
    if (!valor || typeof valor !== "object") return null;
    const bruto = obj(valor);
    const nome = texto(bruto.nome);
    if (!nome) return null;
    // `nivelId` porque o selo do nível da equipe vem com esse nome no DTO; `id` no do cliente.
    return { id: textoOuNulo(bruto.id ?? bruto.nivelId), nome, cor: textoOuNulo(bruto.cor), ordem: numero(bruto.ordem, 0) };
}

function doDegrau(valor: unknown, indice: number): DegrauDeCliente {
    const bruto = obj(valor);
    return {
        id: texto(bruto.id),
        nome: texto(bruto.nome) || `Degrau ${indice + 1}`,
        ordem: numero(bruto.ordem, indice + 1),
        cor: textoOuNulo(bruto.cor),
        regras: doRegra(bruto.regras),
        beneficios: beneficiosDaApi(bruto.beneficios),
        ativo: booleano(bruto.ativo, true),
        clientes: numero(bruto.clientes, 0),
        carenciaDias: numeroOuNulo(bruto.carenciaDias),
    };
}

function doVip(valor: unknown): MarcaVipConfig {
    const bruto = obj(valor);
    return {
        ligado: booleano(bruto.ligado),
        nome: texto(bruto.nome) || "Cliente+",
        cor: textoOuNulo(bruto.cor),
        automaticoLigado: booleano(bruto.automaticoLigado),
        regras: doRegra(bruto.regras),
        beneficios: beneficiosDaApi(bruto.beneficios),
        carenciaDias: numero(bruto.carenciaDias, 60),
        avisarCliente: booleano(bruto.avisarCliente),
        clientes: numero(bruto.clientes, 0),
    };
}

export function doClienteConfig(valor: unknown): ClienteConfig {
    const bruto = obj(valor);
    return {
        ligado: booleano(bruto.ligado, true),
        degraus: lista(bruto.degraus)
            .map(doDegrau)
            .sort((a, b) => a.ordem - b.ordem),
        vip: doVip(bruto.vip),
        metricas: lista(bruto.metricas).map(doMetrica),
        calculadoEm: textoOuNulo(bruto.calculadoEm),
    };
}

function doNivelDaEquipe(valor: unknown, indice: number): NivelDaEquipe {
    const bruto = obj(valor);
    return {
        id: texto(bruto.id),
        nome: texto(bruto.nome) || `Nível ${indice + 1}`,
        ordem: numero(bruto.ordem, indice + 1),
        cor: textoOuNulo(bruto.cor),
        requisitos: doRegra(bruto.requisitos),
        efeitos: efeitosDaApi(bruto.efeitos),
        ativo: booleano(bruto.ativo, true),
        pessoas: numero(bruto.pessoas, 0),
    };
}

export function doEquipeConfig(valor: unknown): EquipeConfig {
    const bruto = obj(valor);
    return {
        ligado: booleano(bruto.ligado, true),
        rankingPublico: booleano(bruto.rankingPublico),
        niveis: lista(bruto.niveis)
            .map(doNivelDaEquipe)
            .sort((a, b) => a.ordem - b.ordem),
        metricas: lista(bruto.metricas).map(doMetrica),
        calculadoEm: textoOuNulo(bruto.calculadoEm),
    };
}

export function doSimulacao(valor: unknown): Simulacao {
    const bruto = obj(valor);
    const vip = bruto.vip && typeof bruto.vip === "object" ? obj(bruto.vip) : null;
    return {
        degraus: lista(bruto.degraus)
            .map((item, indice) => {
                const d = obj(item);
                return {
                    nome: texto(d.nome) || `Degrau ${indice + 1}`,
                    ordem: numero(d.ordem, indice + 1),
                    clientes: numero(d.clientes, 0),
                    de: lista(d.de).map((o) => {
                        const origem = obj(o);
                        return { degrau: texto(origem.degrau) || "—", quantos: numero(origem.quantos, 0) };
                    }),
                };
            })
            .sort((a, b) => a.ordem - b.ordem),
        vip: vip ? { quantos: numero(vip.quantos, 0), ganham: numero(vip.ganham, 0), perdem: numero(vip.perdem, 0) } : null,
    };
}

function doBeneficioEfetivo(valor: unknown): BeneficioEfetivo {
    const bruto = obj(valor);
    const chave = texto(bruto.chave);
    const cru = bruto.valor;
    const valorLido: BeneficioEfetivo["valor"] = Array.isArray(cru) ? cru.map((c) => texto(c)) : valorSimples(cru);
    return {
        chave,
        rotulo: texto(bruto.rotulo) || chave,
        valor: valorLido,
        fonte: texto(bruto.fonte) === "vip" ? "vip" : "degrau",
    };
}

function doHistorico(valor: unknown): LinhaDeHistorico {
    const bruto = obj(valor);
    return {
        tipo: textoOuNulo(bruto.tipo),
        de: textoOuNulo(bruto.de),
        para: texto(bruto.para),
        motivo: texto(bruto.motivo),
        automatico: booleano(bruto.automatico),
        por: textoOuNulo(bruto.por),
        em: texto(bruto.em),
    };
}

export function doNivelDoCliente(valor: unknown): NivelDoCliente {
    const bruto = obj(valor);
    const manual = obj(bruto.manual);
    const vip = obj(bruto.vip);
    const metricas = obj(bruto.metricas);
    return {
        degrau: doDegrauResumo(bruto.degrau),
        manual: texto(manual.degrauId) ? { degrauId: texto(manual.degrauId), ate: textoOuNulo(manual.ate), motivo: texto(manual.motivo) } : null,
        vip: {
            marcado: booleano(vip.marcado),
            desde: textoOuNulo(vip.desde),
            manual: booleano(vip.manual),
            ate: textoOuNulo(vip.ate),
            motivo: textoOuNulo(vip.motivo),
            nome: textoOuNulo(vip.nome),
            cor: textoOuNulo(vip.cor),
        },
        beneficios: lista(bruto.beneficios).map(doBeneficioEfetivo),
        metricas: Object.fromEntries(Object.entries(metricas).map(([chave, v]) => [chave, valorSimples(v)])),
        score: numeroOuNulo(bruto.score),
        calculadoEm: textoOuNulo(bruto.calculadoEm),
        historico: lista(bruto.historico).map(doHistorico),
    };
}

export function doPessoaDaEquipe(valor: unknown): PessoaDaEquipe {
    const bruto = obj(valor);
    return {
        userId: texto(bruto.userId) || texto(bruto.id),
        nome: texto(bruto.nome) || "—",
        papel: textoOuNulo(bruto.papel),
        nivel: doDegrauResumo(bruto.nivel),
        pontos: numeroOuNulo(bruto.pontos),
        nivelDesde: textoOuNulo(bruto.nivelDesde),
    };
}

export function doNivelDaPessoa(valor: unknown): NivelDaPessoa {
    const bruto = obj(valor);
    return {
        nivel: doDegrauResumo(bruto.nivel),
        pontos: numeroOuNulo(bruto.pontos),
        nivelDesde: textoOuNulo(bruto.nivelDesde),
        metricas: lista(bruto.metricas).map((item) => {
            const m = obj(item);
            const campo = texto(m.campo);
            return {
                campo,
                rotulo: texto(m.rotulo) || campo,
                valor: valorSimples(m.valor),
                alvo: numeroOuNulo(m.alvo),
                faixa: doFaixa(m.faixa),
                peso: numeroOuNulo(m.peso),
                conta: textoOuNulo(m.conta),
            };
        }),
        historico: lista(bruto.historico).map(doHistorico),
    };
}

export function doQuedaPendente(valor: unknown): QuedaPendente {
    const bruto = obj(valor);
    const pessoa = obj(bruto.pessoa);
    // O nível de destino vem embrulhado com o motivo e a data da sugestão dentro dele; o contrato
    // não detalha a rota, então as duas formas são lidas.
    const para = obj(bruto.para ?? bruto.paraNivel);
    return {
        userId: texto(bruto.userId) || texto(pessoa.id),
        nome: texto(bruto.nome) || texto(pessoa.nome) || "—",
        de: doDegrauResumo(bruto.de ?? bruto.deNivel),
        para: doDegrauResumo(bruto.para ?? bruto.paraNivel),
        motivo: texto(bruto.motivo) || texto(para.motivo),
        sugeridaEm: textoOuNulo(bruto.sugeridaEm ?? bruto.sugeridoEm ?? bruto.em ?? para.sugeridoEm ?? para.sugeridaEm),
    };
}

/**
 * Lista de uma resposta que pode vir crua (`[...]`) ou embrulhada (`{items}` / `{itens}`). As três
 * formas aparecem no sistema, e a diferença entre elas é um `.map` em `undefined` — tela em branco.
 */
function itensDe(valor: unknown): unknown[] {
    if (Array.isArray(valor)) return valor;
    const bruto = obj(valor);
    return lista(bruto.items ?? bruto.itens);
}

// ── Melhor dos dois (NIVEIS §2.4) ─────────────────────────────────────────

/**
 * Resolve degrau + Cliente+ no benefício EFETIVO, benefício por benefício: **o melhor dos dois,
 * nunca a soma**. Somar daria 25% para quem é Ouro e Cliente+ sem ninguém ter decidido isso.
 *
 * Existe no front só para a PRÉVIA da tela de régua ("como fica para quem tem as duas marcas"),
 * sem ida ao servidor. Na ficha do cliente quem resolve é o backend (`ITierReader`), e o resultado
 * chega pronto em `GET /api/niveis/clientes/{id}` — o mesmo formato que esta função devolve, para a
 * mesma lista servir aos dois.
 *
 * Empate credita o DEGRAU: ele é a régua da casa; a marca só entra quando acrescenta algo.
 */
export function resolverBeneficios(
    degrau: BeneficiosDeCliente | null | undefined,
    vip: BeneficiosDeCliente | null | undefined,
    rotulos: Partial<Record<BeneficioChave, string>> = {},
): BeneficioEfetivo[] {
    const d = degrau ?? BENEFICIOS_VAZIOS;
    const v = vip ?? BENEFICIOS_VAZIOS;
    const saida: BeneficioEfetivo[] = [];

    const rotulo = (chave: BeneficioChave) => rotulos[chave] ?? chave;

    const maior = (chave: Exclude<BeneficioChave, "cortesias" | "avisarSubida">) => {
        const ladoDegrau = d[chave];
        const ladoVip = v[chave];
        if (ladoDegrau === null && ladoVip === null) return;
        const usaVip = ladoVip !== null && (ladoDegrau === null || ladoVip > ladoDegrau);
        saida.push({
            chave,
            rotulo: rotulo(chave),
            valor: usaVip ? ladoVip : ladoDegrau,
            fonte: usaVip ? "vip" : "degrau",
        });
    };

    maior("descontoPercentual");
    maior("prioridadeAgenda");
    // Dias e km cada um por si: a marca pode dar mais dias e o degrau mais km.
    maior("garantiaDias");
    maior("garantiaKm");
    maior("pesoRadar");

    // Cortesias: UNIÃO das duas listas, sem repetir.
    const cortesias = [...d.cortesias];
    for (const cortesia of v.cortesias) {
        if (!cortesias.some((c) => c.toLowerCase() === cortesia.toLowerCase())) cortesias.push(cortesia);
    }
    if (cortesias.length > 0) {
        saida.push({
            chave: "cortesias",
            rotulo: rotulo("cortesias"),
            valor: cortesias,
            // A união não tem fonte única; fica com o degrau quando ele contribuiu com algo.
            fonte: d.cortesias.length > 0 ? "degrau" : "vip",
        });
    }

    // Aviso ao cliente: basta um dos dois querer avisar.
    if (d.avisarSubida || v.avisarSubida) {
        saida.push({
            chave: "avisarSubida",
            rotulo: rotulo("avisarSubida"),
            valor: true,
            fonte: d.avisarSubida ? "degrau" : "vip",
        });
    }

    return saida;
}

/** `true` quando o erro é "o módulo está desligado" (409 `niveis_desligado`, NIV-10). */
export function moduloDesligado(erro: unknown): boolean {
    return erro instanceof ApiError && erro.code === "niveis_desligado";
}

// ── Chamadas ──────────────────────────────────────────────────────────────

export const niveisApi = {
    /** Régua do cliente (`niveis.editar`). */
    clienteConfig: () => request<unknown>("/niveis/cliente/config").then(doClienteConfig),

    /** Régua da equipe (`niveis.editar`). */
    equipeConfig: () => request<unknown>("/niveis/equipe/config").then(doEquipeConfig),

    salvarDegraus: (body: DegrausBody) => request<unknown>("/niveis/cliente/degraus", { method: "PUT", body }).then(doClienteConfig),

    salvarVip: (body: VipBody) => request<unknown>("/niveis/cliente/vip", { method: "PUT", body }).then(doClienteConfig),

    /** Simula SEM SALVAR (NIVEIS §5.7). */
    simular: (body: SimularBody) => request<unknown>("/niveis/cliente/simular", { method: "POST", body }).then(doSimulacao),

    salvarNiveisDaEquipe: (body: NiveisDaEquipeBody) => request<unknown>("/niveis/equipe/niveis", { method: "PUT", body }).then(doEquipeConfig),

    salvarRanking: (publico: boolean) => request<unknown>("/niveis/equipe/ranking", { method: "PUT", body: { publico } }).then(doEquipeConfig),

    /**
     * Roda o cálculo agora, sem esperar as 02:00. Idempotente. É a rota do contrato (API §25.1), que
     * roda OS DOIS lados.
     */
    recalcular: () => request<unknown>("/niveis/recalcular", { method: "POST" }),

    /**
     * Só o lado do cliente. Existe porque o módulo do backend registrou `/cliente/recalcular` (dois
     * módulos não podem mapear o mesmo caminho) e quem monta a rota geral do contrato é o
     * integrador — está no relatório. Enquanto a geral não existir, é por aqui que o recálculo do
     * cliente roda.
     */
    recalcularCliente: () => request<unknown>("/niveis/cliente/recalcular", { method: "POST" }),

    /** Nível, marca, benefícios efetivos e histórico de um cliente (`niveis.ver`). */
    cliente: (clienteId: string) => request<unknown>(`/niveis/clientes/${clienteId}`).then(doNivelDoCliente),

    fixarDegrau: (clienteId: string, body: FixarDegrauBody) =>
        request<unknown>(`/niveis/clientes/${clienteId}/degrau`, { method: "POST", body }).then(doNivelDoCliente),

    /** Devolve o cliente ao cálculo automático. */
    soltarDegrau: (clienteId: string) => request<void>(`/niveis/clientes/${clienteId}/degrau`, { method: "DELETE" }),

    /** `niveis.marcar_vip`. `marcar: false` grava a decisão humana de NÃO ser Cliente+. */
    marcarVip: (clienteId: string, body: MarcarVipBody) =>
        request<unknown>(`/niveis/clientes/${clienteId}/vip`, { method: "POST", body }).then(doNivelDoCliente),

    /** Lista da equipe (`niveis.equipe_ver`); papel em modo `p` recebe só a própria linha. */
    equipe: () => request<unknown>("/niveis/equipe").then((r) => itensDe(r).map(doPessoaDaEquipe)),

    equipePessoa: (userId: string) => request<unknown>(`/niveis/equipe/${userId}`).then(doNivelDaPessoa),

    /** Quedas sugeridas pelo worker, esperando o gerente (`niveis.editar`). */
    equipePendentes: () => request<unknown>("/niveis/equipe/pendentes").then((r) => itensDe(r).map(doQuedaPendente)),

    /** Aplica subida ou CONFIRMA queda. Motivo obrigatório, sempre auditado. */
    aplicarNivelDaEquipe: (userId: string, body: NivelDaEquipePessoaBody) =>
        request<unknown>(`/niveis/equipe/${userId}/nivel`, { method: "POST", body }).then(doNivelDaPessoa),
};

export const niveisKeys = {
    todos: (tenantId: string | null | undefined) => ["niveis", tenantId ?? null] as const,
    clienteConfig: (tenantId: string | null | undefined) => ["niveis", tenantId ?? null, "cliente", "config"] as const,
    equipeConfig: (tenantId: string | null | undefined) => ["niveis", tenantId ?? null, "equipe", "config"] as const,
    // "ficha" no meio de propósito: sem ele, um cliente de id "config" teria a mesma chave da régua.
    cliente: (tenantId: string | null | undefined, clienteId: string) => ["niveis", tenantId ?? null, "cliente", "ficha", clienteId] as const,
    equipe: (tenantId: string | null | undefined) => ["niveis", tenantId ?? null, "equipe"] as const,
    equipePessoa: (tenantId: string | null | undefined, userId: string) => ["niveis", tenantId ?? null, "equipe", "pessoa", userId] as const,
    equipePendentes: (tenantId: string | null | undefined) => ["niveis", tenantId ?? null, "equipe", "pendentes"] as const,
};

export default niveisApi;
