// Aba "Orçamento" do detalhe da OS (PLANO §3.23; TELAS §3.6). Registrada em `routes.tsx` por
// `registerOsTab({ key: "orcamento", order: 20 })` — o módulo `os` NUNCA importa este arquivo, e
// `pages/os/detalhe.tsx` só lê o registro.
//
// A aba não recebe props: o id da OS vem da própria rota (`/os/:id`), como as abas do próprio `os`.
// Isso mantém o contrato de `registerOsTab` simples (um ReactNode) e deixa a aba buscar o que é dela.
import { useParams } from "react-router";
import { EditorDeOrcamento } from "@/pages/orcamento/orcamento";

export function QuoteTab() {
    const { id = "" } = useParams();

    if (!id) return null;

    return <EditorDeOrcamento osId={id} compact />;
}

export default QuoteTab;
