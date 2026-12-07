// Cartão de seção e barra de salvar da tela de Níveis. Mesmo molde das Configurações
// (`features/configuracoes/secao.tsx`), copiado em vez de importado porque aquele arquivo é de
// outro dono no código e esta tela acrescenta uma coisa que lá não existe: a seção em DESTAQUE,
// usada pela marca Cliente+.
//
// A marca precisa de moldura própria porque ela NÃO é um degrau (NIVEIS §2.1). Desenhá-la como um
// cartão igual aos da escada ensinaria o contrário de tudo o que o documento decidiu: o olho lê
// "mais um degrau, o último". Com anel da marca, ícone e texto explicando a diferença, lê-se "outra
// coisa".
import type { ReactNode } from "react";
import { Button } from "@/components/base/buttons/button";
import { cx } from "@/utils/cx";

export interface SecaoProps {
    titulo: string;
    descricao?: ReactNode;
    /** Conteúdo no topo direito (selo, botão secundário, toggle). */
    acao?: ReactNode;
    /** Moldura destacada (a marca Cliente+). */
    destaque?: boolean;
    children: ReactNode;
    className?: string;
}

export function Secao({ titulo, descricao, acao, destaque, children, className }: SecaoProps) {
    return (
        <section
            className={cx(
                "flex flex-col gap-4 rounded-xl p-4 lg:p-5",
                destaque ? "bg-brand-primary ring-2 ring-brand" : "bg-primary shadow-xs ring-1 ring-secondary",
                className,
            )}
        >
            <header className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
                <div className="min-w-0">
                    <h2 className="text-md font-semibold text-primary">{titulo}</h2>
                    {descricao && <p className="mt-0.5 text-sm text-tertiary">{descricao}</p>}
                </div>
                {acao && <div className="shrink-0">{acao}</div>}
            </header>
            {children}
        </section>
    );
}

export interface BarraDeSalvarProps {
    sujo: boolean;
    salvando?: boolean;
    podeEditar: boolean;
    onSalvar: () => void;
    onDescartar?: () => void;
    rotulo?: string;
    /** Linha de aviso/erro acima dos botões. */
    aviso?: ReactNode;
    /** Botão extra à esquerda (é onde entra o "Simular"). */
    extra?: ReactNode;
    /**
     * Barra FORA de um cartão de seção. As margens negativas existem para a barra encostar na borda
     * da tela no celular; dentro de uma `Secao` elas precisam cancelar o padding do cartão
     * (`lg:-mx-5`), e soltas na página precisam cancelar só o do celular — senão, no desktop, a
     * barra fica 12 px para fora do conteúdo.
     */
    solta?: boolean;
}

/**
 * No celular a barra é `sticky bottom-0` (TELAS §0): a tela da régua é longa e o botão de salvar não
 * pode ficar depois de três degraus de rolagem.
 */
export function BarraDeSalvar({ sujo, salvando, podeEditar, onSalvar, onDescartar, rotulo = "Salvar", aviso, extra, solta }: BarraDeSalvarProps) {
    if (!podeEditar) {
        return <p className="text-sm text-tertiary">Você pode ver a régua dos níveis, mas não alterá-la. Peça ao dono ou ao gerente da oficina.</p>;
    }

    return (
        <div
            className={cx(
                "sticky bottom-0 z-10 -mx-4 flex flex-col gap-2 border-t border-secondary bg-primary px-4 py-3",
                solta ? "lg:mx-0 lg:px-0" : "lg:-mx-5 lg:px-5",
            )}
        >
            {aviso}
            <div className="flex flex-wrap items-center justify-end gap-3">
                {extra && <div className="mr-auto">{extra}</div>}
                {sujo && onDescartar && (
                    <Button size="md" color="link-gray" className="min-h-11" onClick={onDescartar} isDisabled={salvando}>
                        Descartar
                    </Button>
                )}
                <Button size="md" className="min-h-11 flex-1 sm:flex-none" isDisabled={!sujo || salvando} isLoading={salvando} onClick={onSalvar}>
                    {rotulo}
                </Button>
            </div>
        </div>
    );
}

/** Lista de avisos devolvidos pelo backend. */
export function Avisos({ itens }: { itens: readonly string[] }) {
    if (itens.length === 0) return null;
    return (
        <ul className="flex flex-col gap-1 rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
            {itens.map((aviso) => (
                <li key={aviso}>{aviso}</li>
            ))}
        </ul>
    );
}
