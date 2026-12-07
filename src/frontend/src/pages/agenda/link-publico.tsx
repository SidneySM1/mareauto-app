// /configuracoes/link-agendamento · Configurações › Link de agendamento (AGE-06).
//
// A seção vive numa rota própria (e não como oitava aba de /configuracoes) por dois motivos:
// o dono volta aqui direto pelo link do menu de Configurações para copiar a URL, e a tela de
// Configurações pertence a outro módulo — o painel fica em `features/agenda/` para a aba "Agenda"
// das Configurações poder renderizá-lo com um import, quando o integrador quiser.
import { ArrowLeft } from "@untitledui/icons";
import { Link } from "react-router";
import { Button } from "@/components/base/buttons/button";
import { LinkPublicoPanel } from "@/components/features/agenda/link-publico-panel";
import { useAuth } from "@/lib/auth";

export default function LinkPublicoPage() {
    const { can } = useAuth();

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-2">
                <Button size="sm" color="link-gray" iconLeading={ArrowLeft} href="/configuracoes" className="w-max">
                    Configurações
                </Button>
                <h1 className="text-display-xs font-semibold text-primary">Link de agendamento</h1>
                <p className="text-md text-tertiary">
                    Um link para o cliente marcar horário sozinho. Você escolhe o que pode ser agendado, quando, e para onde o pedido é avisado. Os horários
                    saem do{" "}
                    <Link to="/configuracoes?aba=agenda" className="font-semibold text-brand-secondary">
                        horário de funcionamento
                    </Link>{" "}
                    que já está cadastrado.
                </p>
            </header>

            <LinkPublicoPanel podeEditar={can("configuracoes.editar")} />
        </div>
    );
}
