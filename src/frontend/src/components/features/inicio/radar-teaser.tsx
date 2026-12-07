// Cartão do Radar no Início (TELAS §3.2: "12 sugestões novas · 3 matches hoje" → /radar).
//
// O ESTADO QUE IMPORTA É O "NÃO SEI". Quando o módulo `radar` não respondeu, o cartão NÃO mostra
// zero: zero é um fato ("o Radar rodou hoje e não achou nada") e o dono tomaria decisão com ele.
// Mostra o convite "ligue o Radar para ver", que é a verdade. Quem decide isso é o servidor, no
// campo `disponivel` (API §20).
//
// É o único cartão com fundo de marca no Início, de propósito: o Radar é o que faz a oficina
// faturar sem esperar o cliente ligar, e é para onde o dono deve ir quando não há urgência.
import { ArrowRight, Target04 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import type { RadarNoInicio } from "@/lib/api/relatorios";
import { numeroDeRelatorio } from "@/lib/labels/relatorios";
import { cx } from "@/utils/cx";

export interface RadarTeaserProps {
    radar: RadarNoInicio;
    aviso?: string | null;
    className?: string;
}

export function RadarTeaser({ radar, aviso, className }: RadarTeaserProps) {
    const indisponivel = !radar.disponivel;

    return (
        <section
            aria-labelledby="radar-teaser-titulo"
            className={cx(
                "flex h-full flex-col gap-4 rounded-xl p-4 ring-1 ring-inset",
                indisponivel ? "bg-primary ring-secondary" : "bg-brand-primary ring-brand",
                className,
            )}
        >
            <div className="flex items-start gap-3">
                <FeaturedIcon icon={Target04} theme="modern" color={indisponivel ? "gray" : "brand"} size="md" className="shrink-0" />
                <div className="min-w-0">
                    <h2 id="radar-teaser-titulo" className="text-md font-semibold text-primary">
                        Radar
                    </h2>
                    <p className="text-sm text-tertiary">
                        {indisponivel
                            ? (aviso ?? radar.motivo ?? "Ligue o Radar para ver as oportunidades do dia.")
                            : "Oportunidades do histórico dos seus clientes."}
                    </p>
                </div>
            </div>

            {!indisponivel && (
                <dl className="flex flex-wrap gap-x-6 gap-y-2">
                    <div>
                        <dt className="text-xs text-tertiary">Novas hoje</dt>
                        <dd className="text-display-xs font-semibold text-brand-secondary tabular-nums">
                            {numeroDeRelatorio(radar.novasHoje)}
                        </dd>
                    </div>
                    <div>
                        <dt className="text-xs text-tertiary">Matches hoje</dt>
                        <dd className="text-display-xs font-semibold text-primary tabular-nums">{numeroDeRelatorio(radar.matchesHoje)}</dd>
                    </div>
                    <div>
                        <dt className="text-xs text-tertiary">Na fila</dt>
                        <dd className="text-display-xs font-semibold text-primary tabular-nums">{numeroDeRelatorio(radar.naFila)}</dd>
                    </div>
                </dl>
            )}

            {/* `mt-auto`: no desktop este cartão divide a grade com a Agenda, e o botão tem de ficar
                na mesma linha do botão do vizinho (CONTEXTO §5.4). */}
            <div className="mt-auto">
                <Button
                    color={indisponivel ? "secondary" : "primary"}
                    size="md"
                    href="/radar"
                    iconTrailing={ArrowRight}
                    className="min-h-11 w-full sm:w-auto"
                >
                    {indisponivel ? "Abrir o Radar" : "Ver sugestões"}
                </Button>
            </div>
        </section>
    );
}

/**
 * Funil da semana em miniatura (TELAS §3.2, Comercial): enviados → respondidos → agendados →
 * convertidos. Barras com divs e não com recharts de propósito — são quatro números, a biblioteca
 * de gráficos custaria mais de carregar do que o cartão inteiro, e isto precisa aparecer acima da
 * dobra no celular.
 */
export function FunilMini({ etapas, className }: { etapas: { chave: string; rotulo: string; quantidade: number }[]; className?: string }) {
    const maximo = Math.max(1, ...etapas.map((e) => e.quantidade));

    return (
        <section
            aria-labelledby="funil-mini-titulo"
            className={cx("flex h-full flex-col gap-3 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary ring-inset", className)}
        >
            <h2 id="funil-mini-titulo" className="text-md font-semibold text-primary">
                Funil do Radar · 7 dias
            </h2>
            <ul className="flex flex-col gap-2">
                {etapas.map((etapa) => (
                    <li key={etapa.chave} className="flex items-center gap-3">
                        <span className="w-24 shrink-0 text-xs text-tertiary">{etapa.rotulo}</span>
                        <span className="h-2 min-w-0 flex-1 overflow-hidden rounded-full bg-secondary">
                            <span
                                className="block h-full rounded-full bg-brand-solid"
                                style={{ width: `${Math.round((etapa.quantidade / maximo) * 100)}%` }}
                            />
                        </span>
                        <span className="w-8 shrink-0 text-right text-sm font-semibold text-primary tabular-nums">{etapa.quantidade}</span>
                    </li>
                ))}
            </ul>
            <div className="mt-auto">
                <Button color="link-color" size="md" href="/relatorios?cartao=radar" className="min-h-11">
                    Ver o funil completo
                </Button>
            </div>
        </section>
    );
}
