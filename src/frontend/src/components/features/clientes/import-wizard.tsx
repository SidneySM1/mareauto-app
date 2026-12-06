// Importação por planilha (CLI-06) — Onda 2. Esta tela existe hoje em estado "em breve" de propósito:
// o modelo de CSV já pode ser baixado (a oficina começa a organizar a lista agora) e o endpoint de
// carga responde 501 `importacao_em_breve`, então não há caminho que pareça funcionar e não funcione.
import { Download01, FileCheck02 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { EmptyState } from "@/components/shared/empty-state";
import { errorMessage } from "@/lib/api";
import { clientesApi } from "@/lib/api/clientes";
import { notify } from "@/lib/notify";

export interface ImportWizardProps {
    open: boolean;
    onClose: () => void;
}

async function baixarModelo() {
    try {
        const { blob, filename } = await clientesApi.modeloImportacao();
        const url = URL.createObjectURL(blob);
        const link = document.createElement("a");
        link.href = url;
        link.download = filename ?? "modelo-clientes.csv";
        link.click();
        URL.revokeObjectURL(url);
    } catch (erro) {
        notify.error("Não deu para baixar o modelo", errorMessage(erro));
    }
}

export function ImportWizard({ open, onClose }: ImportWizardProps) {
    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            title="Importar clientes de planilha"
            description="Em breve. Enquanto isso, você já pode preparar a planilha no formato certo."
            footer={
                <Button color="secondary" size="lg" className="min-h-11 w-full sm:w-auto" onClick={onClose}>
                    Fechar
                </Button>
            }
        >
            <EmptyState
                compact
                icon={FileCheck02}
                title="A importação está a caminho"
                description="Baixe o modelo, preencha com nome, telefone, placa, marca, modelo, ano e último km. Quando a importação ligar, é só enviar o arquivo."
                action={{ label: "Baixar modelo (CSV)", onClick: baixarModelo, icon: Download01 }}
            />
            <p className="pb-4 text-center text-xs text-quaternary">
                Cadastrar na mão continua disponível: nome e telefone já criam o cliente.
            </p>
        </BottomSheet>
    );
}
