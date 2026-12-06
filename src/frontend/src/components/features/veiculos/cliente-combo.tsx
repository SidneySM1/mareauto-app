// Seletor de cliente para o cadastro de veículo.
//
// PONTE TEMPORÁRIA: o componente oficial (`CustomerLookup`) pertence ao módulo `clientes`
// (PLANO §3.3). Para `/veiculos/novo` funcionar antes da integração, aqui há uma busca mínima por
// nome/telefone usando `veiculosApi.buscarClientes`. Quando `clientes` entrar, troca-se este
// componente pelo `CustomerLookup` — a página só precisa do `clienteId`.
import { useState } from "react";
import { useQuery } from "@tanstack/react-query";
import { SearchLg, UserPlus01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { veiculosApi, veiculosKeys } from "@/lib/api/veiculos";
import { useAuth } from "@/lib/auth";
import { cx } from "@/utils/cx";

export interface ClienteComboProps {
    value: { id: string; nome: string } | null;
    onChange: (cliente: { id: string; nome: string } | null) => void;
    error?: string | null;
    className?: string;
}

export function ClienteCombo({ value, onChange, error, className }: ClienteComboProps) {
    const { tenant } = useAuth();
    const tenantId = tenant?.id ?? null;
    const [busca, setBusca] = useState("");

    const clientes = useQuery({
        queryKey: veiculosKeys.clientes(tenantId, busca),
        queryFn: () => veiculosApi.buscarClientes(busca),
        enabled: busca.trim().length >= 2 && !value,
        staleTime: 30_000,
    });

    if (value) {
        return (
            <div className={cx("flex flex-col gap-1.5", className)}>
                <span className="text-sm font-medium text-secondary">Cliente</span>
                <div className="flex min-h-11 items-center justify-between gap-2 rounded-lg bg-secondary px-3 py-2">
                    <span className="truncate text-sm font-medium text-primary">{value.nome}</span>
                    <Button size="sm" color="link-gray" onClick={() => onChange(null)}>
                        Trocar
                    </Button>
                </div>
            </div>
        );
    }

    const itens = clientes.data?.items ?? [];

    return (
        <div className={cx("flex flex-col gap-2", className)}>
            <Input
                label="Cliente"
                placeholder="Nome ou telefone do cliente"
                value={busca}
                onChange={(v: string) => setBusca(v)}
                icon={SearchLg}
                size="md"
                isRequired
                isInvalid={!!error}
                hint={error ?? (busca.trim().length < 2 ? "Digite ao menos 2 letras para buscar." : undefined)}
            />

            {clientes.isLoading && <p className="text-sm text-tertiary">Buscando…</p>}

            {itens.length > 0 && (
                <ul className="divide-y divide-secondary overflow-hidden rounded-lg ring-1 ring-secondary ring-inset">
                    {itens.map((c) => (
                        <li key={c.id}>
                            <button
                                type="button"
                                onClick={() => onChange({ id: c.id, nome: c.nome })}
                                className="flex min-h-11 w-full items-center justify-between gap-2 px-3 py-2 text-left outline-focus-ring hover:bg-primary_hover focus-visible:outline-2 focus-visible:-outline-offset-2"
                            >
                                <span className="truncate text-sm font-medium text-primary">{c.nome}</span>
                                {c.telefoneMascarado && <span className="shrink-0 text-xs text-tertiary">{c.telefoneMascarado}</span>}
                            </button>
                        </li>
                    ))}
                </ul>
            )}

            {clientes.isSuccess && busca.trim().length >= 2 && itens.length === 0 && (
                <div className="flex flex-col items-start gap-1 rounded-lg bg-secondary p-3">
                    <p className="text-sm text-secondary">Nenhum cliente com esse nome.</p>
                    <Button size="sm" color="link-color" href="/clientes" iconLeading={UserPlus01}>
                        Cadastrar cliente
                    </Button>
                </div>
            )}
        </div>
    );
}
