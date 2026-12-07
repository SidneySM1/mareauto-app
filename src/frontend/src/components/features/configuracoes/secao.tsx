// Peças de layout que as oito abas de Configurações repetem: o cartão de seção e a barra de salvar.
// Num só lugar porque a tela toda precisa parecer a mesma tela — e porque a barra de salvar tem uma
// regra fácil de errar: no celular ela é `sticky bottom-0` (TELAS §0), senão o botão primário fica
// abaixo da dobra depois de três campos.
import type { ReactNode } from "react";
import { Button } from "@/components/base/buttons/button";
import { cx } from "@/utils/cx";

export interface SecaoProps {
    titulo: string;
    descricao?: string;
    /** Conteúdo no topo direito (botão secundário, selo). */
    acao?: ReactNode;
    children: ReactNode;
    className?: string;
}

export function Secao({ titulo, descricao, acao, children, className }: SecaoProps) {
    return (
        <section className={cx("flex flex-col gap-4 rounded-xl bg-primary p-4 ring-1 ring-secondary lg:p-5", className)}>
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

/** Grade de campos: 1 coluna no celular, 2 a partir de `sm`. */
export function Campos({ children, className }: { children: ReactNode; className?: string }) {
    return <div className={cx("grid grid-cols-1 gap-4 sm:grid-cols-2", className)}>{children}</div>;
}

export interface BarraDeSalvarProps {
    /** Há mudança não salva? Sem isso o botão fica desabilitado e a barra discreta. */
    sujo: boolean;
    salvando?: boolean;
    podeEditar: boolean;
    onSalvar: () => void;
    onDescartar?: () => void;
    /** Texto do botão primário (padrão "Salvar"). */
    rotulo?: string;
    /** Linha de aviso/erro acima dos botões. */
    aviso?: ReactNode;
}

export function BarraDeSalvar({ sujo, salvando, podeEditar, onSalvar, onDescartar, rotulo = "Salvar", aviso }: BarraDeSalvarProps) {
    if (!podeEditar) {
        return (
            <p className="text-sm text-tertiary">
                Você pode ver estas configurações, mas não alterá-las. Peça ao dono ou ao gerente da oficina.
            </p>
        );
    }

    return (
        <div className="sticky bottom-0 z-10 -mx-4 flex flex-col gap-2 border-t border-secondary bg-primary px-4 py-3 lg:-mx-5 lg:px-5">
            {aviso}
            <div className="flex items-center justify-end gap-3">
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

/** Lista de avisos devolvidos pelo backend ("Nada foi apagado…", "O Radar passa a sugerir…"). */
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
