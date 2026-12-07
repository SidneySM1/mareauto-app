// Os dois selos (NIVEIS §2.5). São os componentes que os OUTROS módulos colocam na ficha do
// cliente, no cabeçalho da OS, no card do Radar, no resultado da busca e no card do cliente.
//
// A REGRA QUE ESTE ARQUIVO EXISTE PARA GUARDAR: **degrau e Cliente+ são coisas diferentes, não dois
// pontos de uma mesma escada.** Degrau é histórico (quantas ordens, quanto gastou, quanto tempo de
// casa); Cliente+ é relação (o amigo do dono, a frota, quem indicou meia oficina). Convivem no
// mesmo cliente: dá para ser base e Cliente+, ou Ouro sem ser Cliente+. Por isso são dois
// componentes, e por isso o de VIP é **visualmente distinto** — não "um degrau acima":
//
//   · degrau  → pílula redonda, cor suave, com o pontinho da cor escolhida;
//   · Cliente+ → selo de canto reto, com estrela e nome em negrito.
//
// Forma + ícone diferentes resolvem isso sem depender de cor, que é o que o olho compara primeiro
// numa lista e o que um cliente com daltonismo não compara.
//
// Nenhum dos dois aparece em página pública (`/p/*`): nível é leitura interna (NIV-08). Quem usa
// estes componentes só os monta em tela de login.
import { Star01 } from "@untitledui/icons";
import type { Sizes } from "@/components/base/badges/badge-types";
import { BadgeWithIcon } from "@/components/base/badges/badges";
import type { DegrauResumo } from "@/lib/api/niveis";
import { nivCorBadge, nivCorCrua } from "@/lib/labels/niveis";
import { cx } from "@/utils/cx";

/** O degrau como qualquer DTO o entrega embutido: `{nome, cor, ordem}` (API §25, NIV-09). */
export type DegrauDoSelo = Pick<DegrauResumo, "nome"> & Partial<Omit<DegrauResumo, "nome">>;

/**
 * O selo embutido no DTO do outro módulo. Propositalmente FROUXO: o contrato diz
 * `{degrau:{nome,cor,ordem}, vip:bool}` — sem `id` —, então exigir `DegrauResumo` completo obrigaria
 * a lista de OS a inventar um `id` só para montar o selo. `SeloDoCliente` (de `lib/api/niveis`)
 * encaixa aqui sem conversão.
 */
export interface SeloEmbutido {
    degrau?: DegrauDoSelo | null;
    vip?: boolean | null;
}

export interface SeloDeNivelProps {
    /** `null`/`undefined` → não renderiza nada (cliente sem degrau, módulo desligado). */
    degrau: DegrauDoSelo | null | undefined;
    size?: Sizes;
    /** Em lista apertada, só o pontinho com o nome no `title`. */
    soCor?: boolean;
    className?: string;
}

/**
 * Selo do degrau da escada (Cliente, Prata, Ouro…). Pílula redonda com o pontinho da cor.
 *
 * Devolve `null` sem degrau — a lista não precisa de `{cliente.degrau && <SeloDeNivel .../>}`, e com
 * o módulo desligado o DTO simplesmente não traz o campo.
 */
export function SeloDeNivel({ degrau, size = "sm", soCor, className }: SeloDeNivelProps) {
    if (!degrau?.nome) return null;

    const cor = nivCorBadge(degrau.cor);
    const crua = nivCorCrua(degrau.cor);
    const titulo = degrau.ordem ? `Nível ${degrau.ordem}: ${degrau.nome}` : `Nível: ${degrau.nome}`;

    if (soCor) {
        return (
            <span
                title={titulo}
                aria-label={titulo}
                style={crua ? { backgroundColor: crua } : undefined}
                className={cx("inline-block size-2 shrink-0 rounded-full", !crua && CLASSES_DE_PONTO[cor], className)}
            />
        );
    }

    return (
        <span
            title={titulo}
            className={cx(
                "inline-flex max-w-full shrink-0 items-center gap-1.5 rounded-full ring-1 ring-inset",
                CLASSES_DE_PILULA[cor],
                size === "lg" ? "px-3 py-1 text-sm" : size === "md" ? "px-2.5 py-0.5 text-sm" : "px-2 py-0.5 text-xs",
                className,
            )}
        >
            <span
                aria-hidden="true"
                style={crua ? { backgroundColor: crua } : undefined}
                className={cx("size-1.5 shrink-0 rounded-full", !crua && CLASSES_DE_PONTO[cor])}
            />
            <span className="truncate font-medium">{degrau.nome}</span>
        </span>
    );
}

export interface SeloVipProps {
    /** `false`/`undefined` → não renderiza nada. */
    vip: boolean | null | undefined;
    /** Nome configurado pela oficina ("Cliente+", "VIP", "Parceiro"). */
    nome?: string | null;
    cor?: string | null;
    size?: Sizes;
    className?: string;
}

/**
 * Selo da marca Cliente+ (VIP). Canto reto e estrela: é OUTRA coisa, não um degrau mais alto.
 * O nome vem da oficina (`CustomerVipSettings.Name`); sem ele, "Cliente+".
 */
export function SeloVip({ vip, nome, cor, size = "sm", className }: SeloVipProps) {
    if (!vip) return null;

    const rotulo = nome?.trim() || "Cliente+";
    return (
        <BadgeWithIcon
            // `type="color"` é o selo de canto RETO da Untitled UI (o `pill-color` é o redondo do
            // degrau). A diferença de forma é o que separa a marca do degrau sem depender de cor.
            type="color"
            size={size}
            color={nivCorBadge(cor, "brand")}
            iconLeading={Star01}
            className={cx("shrink-0 font-semibold", className)}
        >
            {rotulo}
        </BadgeWithIcon>
    );
}

export interface SelosDoClienteProps {
    /** O que o DTO do outro módulo traz embutido: `{degrau, vip}`. */
    selo: SeloEmbutido | null | undefined;
    /** Nome e cor da marca, de `GET /api/niveis/cliente/config` (quando a tela já os tem). */
    nomeVip?: string | null;
    corVip?: string | null;
    size?: Sizes;
    className?: string;
}

/**
 * Os dois selos lado a lado, na ordem degrau → Cliente+ (NIVEIS §2.5). É isto que a ficha do
 * cliente, o cabeçalho da OS, o card do Radar e o resultado da busca montam — um componente só,
 * para a ordem e o espaçamento não serem decididos de novo em cada tela.
 *
 * Sem degrau e sem marca não renderiza nada (nem o `<span>` vazio, que viraria um buraco no flex).
 */
export function SelosDoCliente({ selo, nomeVip, corVip, size = "sm", className }: SelosDoClienteProps) {
    const temDegrau = !!selo?.degrau?.nome;
    const temVip = !!selo?.vip;
    if (!temDegrau && !temVip) return null;

    return (
        <span className={cx("inline-flex flex-wrap items-center gap-1.5", className)}>
            <SeloDeNivel degrau={selo?.degrau} size={size} />
            <SeloVip vip={temVip} nome={nomeVip} cor={corVip} size={size} />
        </span>
    );
}

// As classes ficam em mapa (e não montadas por template string) porque o Tailwind v4 varre o código
// em busca de classes literais: `bg-utility-${cor}-50` não existiria no CSS final.
const CLASSES_DE_PILULA = {
    gray: "bg-utility-neutral-50 text-utility-neutral-700 ring-utility-neutral-200",
    brand: "bg-utility-brand-50 text-utility-brand-700 ring-utility-brand-200",
    error: "bg-utility-red-50 text-utility-red-700 ring-utility-red-200",
    warning: "bg-utility-yellow-50 text-utility-yellow-700 ring-utility-yellow-200",
    success: "bg-utility-green-50 text-utility-green-700 ring-utility-green-200",
    slate: "bg-utility-slate-50 text-utility-slate-700 ring-utility-slate-200",
    sky: "bg-utility-sky-50 text-utility-sky-700 ring-utility-sky-200",
    blue: "bg-utility-blue-50 text-utility-blue-700 ring-utility-blue-200",
    indigo: "bg-utility-indigo-50 text-utility-indigo-700 ring-utility-indigo-200",
    purple: "bg-utility-purple-50 text-utility-purple-700 ring-utility-purple-200",
    pink: "bg-utility-pink-50 text-utility-pink-700 ring-utility-pink-200",
    orange: "bg-utility-orange-50 text-utility-orange-700 ring-utility-orange-200",
} as const;

const CLASSES_DE_PONTO = {
    gray: "bg-utility-neutral-500",
    brand: "bg-utility-brand-500",
    error: "bg-utility-red-500",
    warning: "bg-utility-yellow-500",
    success: "bg-utility-green-500",
    slate: "bg-utility-slate-500",
    sky: "bg-utility-sky-500",
    blue: "bg-utility-blue-500",
    indigo: "bg-utility-indigo-500",
    purple: "bg-utility-purple-500",
    pink: "bg-utility-pink-500",
    orange: "bg-utility-orange-500",
} as const;
