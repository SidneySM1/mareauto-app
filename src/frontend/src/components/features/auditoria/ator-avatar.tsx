// Autor da ação com avatar de iniciais (TELAS §3.30: "autor com avatar/iniciais"). As iniciais vêm
// prontas do backend para a tabela e o CSV nunca divergirem. "Sistema" (worker) e "Cliente" (link
// público) não são usuários: ganham ícone em vez de iniciais, para o leitor não procurar essa pessoa
// na equipe.
import { Monitor01, User01 } from "@untitledui/icons";
import { Avatar } from "@/components/base/avatar/avatar";
import type { AuditoriaAtor } from "@/lib/api/auditoria";
import { cx } from "@/utils/cx";

export interface AtorAvatarProps {
    ator: AuditoriaAtor;
    size?: "xs" | "sm" | "md";
    /** Mostra o nome ao lado do avatar. */
    comNome?: boolean;
    className?: string;
}

export function AtorAvatar({ ator, size = "sm", comNome = true, className }: AtorAvatarProps) {
    const naoEhPessoa = ator.id === null;

    return (
        <span className={cx("flex min-w-0 items-center gap-2", className)}>
            <Avatar
                size={size}
                alt={ator.nome}
                initials={naoEhPessoa ? undefined : ator.iniciais}
                placeholderIcon={naoEhPessoa ? (ator.nome === "Cliente" ? User01 : Monitor01) : undefined}
            />
            {comNome && <span className="truncate text-sm font-medium text-primary">{ator.nome}</span>}
        </span>
    );
}
