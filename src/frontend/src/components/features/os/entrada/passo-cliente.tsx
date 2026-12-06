// Passo 2 da Nova entrada: cliente (TELAS §3.5). O telefone é a chave — ao completar 10/11 dígitos o
// `CustomerLookup` (módulo clientes) consulta `GET /api/clientes/por-telefone`. Achou: 1 toque e segue.
// Não achou: só NOME + toggle de WhatsApp. "Completar cadastro depois" existe porque o resto entra no
// check-in, e aqui a meta é 60 segundos.
import { CheckCircle, UserPlus01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { CustomerLookup } from "@/components/features/clientes/customer-lookup";
import type { EntradaEstado } from "./estado";

export interface PassoClienteProps {
    estado: EntradaEstado;
    aplicar: (patch: Partial<EntradaEstado>) => void;
    /** Cliente escolhido com 1 toque: a página avança sozinha para a queixa. */
    onEscolhido?: () => void;
}

export function PassoCliente({ estado, aplicar, onEscolhido }: PassoClienteProps) {
    // Cliente já definido (veio do veículo existente, de ?cliente= ou do lookup).
    if (estado.clienteId) {
        return (
            <div className="flex flex-col gap-4">
                <div className="flex items-start gap-3 rounded-xl bg-success-primary p-4">
                    <CheckCircle className="mt-0.5 size-5 shrink-0 text-fg-success-primary" />
                    <div className="flex min-w-0 flex-col">
                        <p className="truncate text-md font-semibold text-primary">{estado.clienteNome || "Cliente do veículo"}</p>
                        {estado.clienteTelefone && <p className="text-sm text-tertiary tabular-nums">{estado.clienteTelefone}</p>}
                        <p className="text-sm text-tertiary">Cadastro já existe — nada a preencher aqui.</p>
                    </div>
                </div>
                <Button
                    size="lg"
                    color="link-gray"
                    iconLeading={UserPlus01}
                    className="self-start"
                    onClick={() => aplicar({ clienteId: null, clienteNome: "", clienteTelefone: "" })}
                >
                    É outro cliente
                </Button>
            </div>
        );
    }

    return (
        <CustomerLookup
            autoFocus
            telefoneInicial={estado.clienteTelefone || null}
            label="Telefone do cliente"
            onSelect={(cliente) => {
                // O CustomerLookup é o dono do "achar ou cadastrar por telefone" (módulo clientes) e já
                // devolve id nos dois casos — então a entrada manda `cliente.id` e nunca duplica cadastro.
                aplicar({
                    clienteId: cliente.id,
                    clienteNome: cliente.nome,
                    clienteTelefone: cliente.telefone ?? "",
                    clienteTemWhatsApp: cliente.temWhatsApp,
                });
                onEscolhido?.();
            }}
        />
    );
}
