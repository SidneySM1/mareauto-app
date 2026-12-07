// Banner de integração em erro no Início (TELAS §3.2, Dono/Gerente).
//
// POR QUE É UM BANNER E NÃO UM CARTÃO NA LISTA: WhatsApp fora do ar não é "mais um item para
// resolver hoje" — é a oficina deixando de falar com o cliente enquanto a tela parece normal. Fica
// acima de tudo, em vermelho, com o caminho para o conserto a um toque.
import { AlertTriangle, ArrowRight } from "@untitledui/icons";
import { Link } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { FeaturedIcon } from "@/components/foundations/featured-icon/featured-icon";
import type { IntegracaoComErro } from "@/lib/api/relatorios";
import { cx } from "@/utils/cx";

export interface IntegrationBannerProps {
    integracoes: IntegracaoComErro[];
    className?: string;
}

/** "há 2 h", "há 3 dias" — quanto tempo a integração está fora. */
function desde(iso: string | null): string | null {
    if (!iso) return null;
    const quando = new Date(iso);
    if (Number.isNaN(quando.getTime())) return null;
    const minutos = Math.floor((Date.now() - quando.getTime()) / 60_000);
    if (minutos < 60) return `há ${Math.max(1, minutos)} min`;
    const horas = Math.floor(minutos / 60);
    if (horas < 24) return `há ${horas} h`;
    const dias = Math.floor(horas / 24);
    return `há ${dias} ${dias === 1 ? "dia" : "dias"}`;
}

export function IntegrationBanner({ integracoes, className }: IntegrationBannerProps) {
    if (integracoes.length === 0) return null;

    const primeira = integracoes[0];
    const outras = integracoes.length - 1;
    const tempo = desde(primeira.desdeQuando);

    return (
        <div
            role="alert"
            className={cx("flex flex-col gap-3 rounded-xl bg-error-primary p-4 ring-1 ring-error_subtle ring-inset sm:flex-row sm:items-center", className)}
        >
            <FeaturedIcon icon={AlertTriangle} theme="modern" color="error" size="md" className="shrink-0" />
            <div className="min-w-0 flex-1">
                <p className="text-sm font-semibold text-primary">
                    {primeira.nome} com problema{outras > 0 ? ` e mais ${outras} integração${outras > 1 ? "ões" : ""}` : ""}
                </p>
                <p className="text-sm text-tertiary">
                    {primeira.detalhe ?? "O serviço não está respondendo."}
                    {tempo ? ` · ${tempo}` : ""}
                </p>
            </div>
            {/* `sm:mt-0 mt-auto` não cabe aqui (não é card de grade), mas o botão fica em bloco no
                celular para o alvo de 44 px pegar a largura inteira. */}
            <Button color="secondary" size="md" href="/integracoes" iconTrailing={ArrowRight} className="min-h-11 shrink-0 max-sm:w-full">
                Abrir Integrações
            </Button>
        </div>
    );
}

/** Versão de uma linha, para o topo de telas que não são o Início. */
export function IntegrationBannerCompacto({ integracoes }: { integracoes: IntegracaoComErro[] }) {
    if (integracoes.length === 0) return null;
    return (
        <Link to="/integracoes" className="flex min-h-11 items-center gap-2 rounded-lg bg-error-primary px-3 text-sm text-primary">
            <AlertTriangle className="size-4 shrink-0 text-error-primary" aria-hidden="true" />
            <span className="truncate">{integracoes[0].nome} com problema</span>
        </Link>
    );
}
