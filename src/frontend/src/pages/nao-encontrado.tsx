// 404 amigável com busca (TELAS §3.33).
import { SearchLg } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { commandPalette } from "@/components/shared/command-palette";
import { EmptyState } from "@/components/shared/empty-state";

export default function NaoEncontradoPage() {
    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <EmptyState
                title="Página não encontrada"
                description="O endereço pode ter mudado ou a OS, o cliente ou o veículo que você procura não existe mais. Tente a busca."
                action={{ label: "Voltar ao início", href: "/" }}
                secondary={
                    <Button color="secondary" size="md" iconLeading={SearchLg} onClick={() => commandPalette.open()} className="min-h-11">
                        Buscar
                    </Button>
                }
            />
        </div>
    );
}
