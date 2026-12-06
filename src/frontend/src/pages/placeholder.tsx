// Página provisória das rotas que os módulos da Fase 1 vão entregar: cabeçalho padrão + EmptyState "Em construção".
// O integrador troca cada placeholder pela página real em main.tsx.
import { Tool02 } from "@untitledui/icons";
import { BrandLogo } from "@/components/features/navigation/app-sidebar";
import { EmptyState } from "@/components/shared/empty-state";

interface PlaceholderPageProps {
    title: string;
    description?: string;
}

export default function PlaceholderPage({ title, description }: PlaceholderPageProps) {
    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header>
                <h1 className="text-display-xs font-semibold text-primary">{title}</h1>
                <p className="text-md text-tertiary">{description ?? "Esta tela faz parte da próxima entrega."}</p>
            </header>
            <EmptyState
                icon={Tool02}
                title="Em construção"
                description={`A tela "${title}" ainda está sendo preparada. Volte em breve.`}
                action={{ label: "Voltar ao início", href: "/" }}
            />
        </div>
    );
}

/** Placeholder das páginas públicas (/p/*): sem layout, logo no topo, funciona no WebView do WhatsApp. */
export function PublicPlaceholderPage({ title }: { title: string }) {
    return (
        <div className="flex min-h-dvh flex-col items-center bg-primary px-4 py-8">
            <BrandLogo className="mb-8" />
            <div className="w-full max-w-[480px]">
                <EmptyState icon={Tool02} title={title} description="Esta página ainda está sendo preparada. Se precisar, fale com a oficina." />
            </div>
        </div>
    );
}
