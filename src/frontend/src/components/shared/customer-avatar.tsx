// Avatar de cliente: iniciais para pessoa, prédio para empresa.
//
// POR QUE INICIAIS E NÃO UM ÍCONE DE PESSOA PARA TODO MUNDO: numa lista de trinta clientes, trinta
// bonequinhos iguais não ajudam ninguém a achar nada — viram ruído com formato de informação. As
// iniciais mudam linha a linha, então o olho aprende a posição do cliente que ele procura e para de
// reler a coluna inteira. Empresa fica com o prédio porque "Dunas Engenharia" não tem iniciais de
// gente, e o ícone diz de cara que ali não existe uma pessoa para chamar pelo primeiro nome.
import { Building02 } from "@untitledui/icons";
import { Avatar } from "@/components/base/avatar/avatar";
import type { CustomerType } from "@/lib/api/types";

export interface CustomerAvatarProps {
    nome: string | null | undefined;
    tipo: CustomerType;
    size?: "xs" | "sm" | "md" | "lg";
    className?: string;
}

/** "Sidney Mota" → "SM"; "João" → "J"; vazio → "?" (nunca uma bolha sem nada dentro). */
export function iniciaisDoNome(nome: string | null | undefined): string {
    const partes = (nome ?? "")
        .trim()
        .split(/\s+/)
        .filter((p) => p.length > 0);
    if (partes.length === 0) return "?";
    if (partes.length === 1) return partes[0]!.charAt(0).toUpperCase();
    // Primeiro e ÚLTIMO, não os dois primeiros: "Ana Beatriz Lima" é AL, e não AB — é pelo
    // sobrenome que a recepção chama o cliente de volta.
    // Índice na mão em vez de `at(-1)`: a lib de destino do TypeScript aqui não tem `Array.at`.
    return `${partes[0]!.charAt(0)}${partes[partes.length - 1]!.charAt(0)}`.toUpperCase();
}

export function CustomerAvatar({ nome, tipo, size = "sm", className }: CustomerAvatarProps) {
    const empresa = tipo === "Company";
    return (
        <Avatar
            size={size}
            alt=""
            initials={empresa ? undefined : iniciaisDoNome(nome)}
            placeholderIcon={empresa ? Building02 : undefined}
            className={className}
        />
    );
}
