// /sem-acesso (TELAS §3.33): destino do RoleGate. Explica o motivo (permissão do papel ou módulo desligado) e
// oferece "Voltar ao início" e "Voltar".
import { Lock01 } from "@untitledui/icons";
import { useLocation, useNavigate } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { EmptyState } from "@/components/shared/empty-state";
import { useAuth } from "@/lib/auth";
import { moduleLabel, roleLabel } from "@/lib/labels";
import type { ModuleKey } from "@/lib/settings";

interface SemAcessoState {
    from?: string;
    reason?: "permission" | "module" | "role" | null;
    module?: ModuleKey | null;
}

export default function SemAcessoPage() {
    const navigate = useNavigate();
    const { role } = useAuth();
    const state = (useLocation().state as SemAcessoState | null) ?? {};

    const description =
        state.reason === "module" && state.module
            ? `O módulo ${moduleLabel(state.module)} está desligado nesta oficina. Quem liga é o dono, em Configurações › Módulos.`
            : role
              ? `Seu papel (${roleLabel(role)}) não tem acesso a esta área. Se precisar dela, fale com o gerente.`
              : "Esta área não está disponível para o seu usuário.";

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <EmptyState
                icon={Lock01}
                title="Você não tem acesso a esta área"
                description={description}
                action={{ label: "Voltar ao início", href: "/" }}
                secondary={
                    <Button color="link-color" size="md" onClick={() => navigate(-1)}>
                        Voltar
                    </Button>
                }
            />
        </div>
    );
}
