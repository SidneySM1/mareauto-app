// Ações de uma linha de tabela ou de um item de lista, com UM padrão só.
//
// POR QUE ISTO VIROU COMPONENTE: cada tela inventou o seu. Em Garantias a mesma linha tinha três
// estilos de botão ao mesmo tempo (`link-gray` para abrir a OS, `secondary` para "Abrir retorno" e
// `link-destructive` para "Anular"); em Lembretes eram três botões iguais em peso, sendo que um
// deles cancela. O resultado é que o olho não consegue aprender a tabela: em cada linha ele tem de
// reler tudo para achar a ação principal, e a ação perigosa fica com o mesmo peso da inofensiva.
//
// A REGRA, e ela vale para toda tabela do sistema:
//   1. no máximo DUAS ações ficam na linha, como botão secundário do mesmo tamanho;
//   2. o resto vai para o menu de três pontos;
//   3. ação DESTRUTIVA vai SEMPRE para o menu, nunca na linha — a que apaga não pode estar a um
//      toque errado de distância da que só abre;
//   4. tudo alinhado à direita, com o mesmo espaçamento e alvo de 44 px.
import type { FC } from "react";
import { Button } from "@/components/base/buttons/button";
import { Dropdown } from "@/components/base/dropdown/dropdown";
import { cx } from "@/utils/cx";

export interface RowAction {
    chave: string;
    rotulo: string;
    icone?: FC<{ className?: string }>;
    onAction?: () => void;
    href?: string;
    /** Vai para o menu e aparece em vermelho. Nunca fica na linha. */
    destrutiva?: boolean;
    isDisabled?: boolean;
    /** Só vale para ação que ficou na linha; no menu o estado de carregando não cabe. */
    isLoading?: boolean;
    /** Força esta ação para o menu mesmo havendo vaga na linha. */
    soNoMenu?: boolean;
}

export interface RowActionsProps {
    acoes: RowAction[];
    /** Quantas cabem na linha antes de o resto ir para o menu. Padrão 2. */
    maxInline?: number;
    /** Rótulo acessível do menu — diga de QUAL linha ele é ("Mais ações da garantia de freio"). */
    menuLabel?: string;
    className?: string;
}

export function RowActions({ acoes, maxInline = 2, menuLabel = "Mais ações", className }: RowActionsProps) {
    const visiveis = acoes.filter((a) => !a.isDisabled || a.soNoMenu);
    const candidatasInline = visiveis.filter((a) => !a.destrutiva && !a.soNoMenu);
    const inline = candidatasInline.slice(0, maxInline);
    const noMenu = visiveis.filter((a) => !inline.includes(a));

    if (inline.length === 0 && noMenu.length === 0) return null;

    return (
        <div className={cx("flex shrink-0 items-center justify-end gap-1.5", className)}>
            {inline.map((a) => (
                <Button
                    key={a.chave}
                    size="sm"
                    color="secondary"
                    className="min-h-11"
                    iconLeading={a.icone}
                    href={a.href}
                    isDisabled={a.isDisabled}
                    isLoading={a.isLoading}
                    onClick={a.onAction}
                >
                    {a.rotulo}
                </Button>
            ))}

            {noMenu.length > 0 && (
                <Dropdown.Root>
                    <Dropdown.DotsButton aria-label={menuLabel} className="flex size-11 items-center justify-center" />
                    <Dropdown.Popover className="w-min">
                        <Dropdown.Menu
                            onAction={(key) => {
                                const acao = noMenu.find((a) => a.chave === key);
                                acao?.onAction?.();
                            }}
                        >
                            {noMenu.map((a) => (
                                <Dropdown.Item
                                    key={a.chave}
                                    id={a.chave}
                                    // Sem ícone de reserva: o item do menu já tem rótulo, e um ícone
                                    // genérico repetido em toda linha só acrescenta ruído.
                                    icon={a.icone}
                                    label={a.rotulo}
                                    href={a.href}
                                    isDisabled={a.isDisabled}
                                    // A destrutiva em vermelho dentro do menu: é o único lugar em que
                                    // ela aparece, então o aviso de cor tem de estar aqui. O rótulo do
                                    // item do Untitled UI já vem com `text-secondary` e com um
                                    // `group-hover:` próprio, então a cor precisa do modificador de
                                    // importância para valer nos dois estados.
                                    className={a.destrutiva ? "[&_span]:text-error-primary! [&_svg]:text-error-primary!" : undefined}
                                />
                            ))}
                        </Dropdown.Menu>
                    </Dropdown.Popover>
                </Dropdown.Root>
            )}
        </div>
    );
}
