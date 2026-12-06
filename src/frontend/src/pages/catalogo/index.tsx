// /catalogo (TELAS §3.18) · Abas Serviços | Peças | Kits | Fornecedores. A aba vive na URL
// (?aba=pecas) para o Estoque poder apontar direto para Fornecedores (/catalogo?aba=fornecedores) e
// para o link ser compartilhável. Tudo que a tela precisa saber sobre permissão, valor-hora e
// módulo Estoque vem de GET /api/catalogo/opcoes.
import { useSearchParams } from "react-router";
import { useQuery } from "@tanstack/react-query";
import { ButtonTab, ButtonTabs } from "@/components/application/tabs/button-tabs";
import { FornecedoresTab } from "@/components/features/catalogo/fornecedores-tab";
import { KitsTab } from "@/components/features/catalogo/kits-tab";
import { PecasTab } from "@/components/features/catalogo/pecas-tab";
import { ServicosTab } from "@/components/features/catalogo/servicos-tab";
import { catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";

const ABAS = [
    { id: "servicos", label: "Serviços" },
    { id: "pecas", label: "Peças" },
    { id: "kits", label: "Kits" },
    { id: "fornecedores", label: "Fornecedores" },
] as const;

type AbaId = (typeof ABAS)[number]["id"];

export default function CatalogoPage() {
    const { tenant } = useAuth();
    const [searchParams, setSearchParams] = useSearchParams();

    const pedida = searchParams.get("aba");
    const aba: AbaId = ABAS.some((a) => a.id === pedida) ? (pedida as AbaId) : "servicos";

    const { data: opcoes } = useQuery({
        queryKey: catalogoKeys.opcoes(tenant?.id),
        queryFn: () => catalogoApi.opcoes(),
        enabled: !!tenant?.id,
        staleTime: 5 * 60_000,
    });

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <h1 className="text-display-xs font-semibold text-primary">Catálogo</h1>
                <p className="text-md text-tertiary">Serviços, peças, kits e fornecedores que alimentam o orçamento.</p>
            </header>

            <ButtonTabs
                aria-label="Abas do catálogo"
                selectedKey={aba}
                onSelectionChange={(key) => setSearchParams({ aba: key }, { replace: true })}
            >
                {ABAS.map((item) => (
                    <ButtonTab key={item.id} id={item.id}>
                        {item.label}
                    </ButtonTab>
                ))}
            </ButtonTabs>

            {aba === "servicos" && <ServicosTab opcoes={opcoes} />}
            {aba === "pecas" && <PecasTab opcoes={opcoes} />}
            {aba === "kits" && <KitsTab opcoes={opcoes} />}
            {aba === "fornecedores" && <FornecedoresTab opcoes={opcoes} />}
        </div>
    );
}
