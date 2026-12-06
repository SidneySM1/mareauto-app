// Criar/editar kit (TELAS §3.18; CAT-03): monta o conjunto buscando serviços e peças no próprio
// catálogo (CatalogSearch) e ajustando a quantidade. No orçamento o kit EXPLODE em itens
// independentes, então o total aqui é só a soma — serve para a pessoa conferir.
import { type FormEvent, useEffect, useState } from "react";
import { Trash01 } from "@untitledui/icons";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { Badge } from "@/components/base/badges/badges";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { BottomSheet } from "@/components/shared/bottom-sheet";
import { CatalogSearch } from "@/components/shared/catalog-search";
import { QuantityStepper } from "@/components/shared/quantity-stepper";
import { ApiError, errorMessage } from "@/lib/api";
import { type Kit, type KitInput, catalogoApi, catalogoKeys } from "@/lib/api/catalogo";
import { useAuth } from "@/lib/auth";
import { CATALOG_KIND_COLORS, CATALOG_KIND_LABELS, tempoLabel } from "@/lib/labels/catalogo";
import { notify } from "@/lib/notify";
import { formatMoney } from "@/utils/money";

export interface KitSheetProps {
    open: boolean;
    onClose: () => void;
    kit?: Kit | null;
}

interface Linha {
    chave: string;
    tipo: "servico" | "peca";
    servicoId: string | null;
    pecaId: string | null;
    codigo: string;
    nome: string;
    quantidade: number;
    precoUnitario: number;
    minutos: number | null;
    unidade: string | null;
}

export function KitSheet({ open, onClose, kit }: KitSheetProps) {
    const { tenant } = useAuth();
    const queryClient = useQueryClient();
    const [codigo, setCodigo] = useState("");
    const [nome, setNome] = useState("");
    const [descricao, setDescricao] = useState("");
    const [ativo, setAtivo] = useState(true);
    const [linhas, setLinhas] = useState<Linha[]>([]);
    const [erros, setErros] = useState<Record<string, string>>({});

    useEffect(() => {
        if (!open) return;
        setCodigo(kit?.codigo ?? "");
        setNome(kit?.nome ?? "");
        setDescricao(kit?.descricao ?? "");
        setAtivo(kit?.ativo ?? true);
        setLinhas(
            (kit?.itens ?? []).map((item, i) => ({
                chave: item.kitItemId ?? `${item.tipo}-${i}`,
                tipo: item.tipo === "peca" ? "peca" : "servico",
                servicoId: item.servicoId,
                pecaId: item.pecaId,
                codigo: item.codigo,
                nome: item.nome,
                quantidade: item.quantidade,
                precoUnitario: item.precoUnitario,
                minutos: item.minutos,
                unidade: item.unidade,
            })),
        );
        setErros({});
    }, [open, kit]);

    const total = linhas.reduce((soma, l) => soma + l.precoUnitario * l.quantidade, 0);
    const minutosTotais = linhas.reduce((soma, l) => soma + (l.minutos ?? 0) * l.quantidade, 0);

    const salvar = useMutation({
        mutationFn: (body: KitInput) => (kit ? catalogoApi.kits.atualizar(kit.id, body) : catalogoApi.kits.criar(body)),
        onSuccess: (salvo) => {
            queryClient.invalidateQueries({ queryKey: catalogoKeys.todos(tenant?.id) });
            notify.success(kit ? "Kit atualizado" : "Kit criado", salvo.nome);
            onClose();
        },
        onError: (erro) => {
            if (erro instanceof ApiError && erro.fields) {
                setErros(erro.fields);
                notify.warning("Confira os campos destacados", erro.message);
                return;
            }
            notify.warning("Não deu para salvar", errorMessage(erro));
        },
    });

    const enviar = (e: FormEvent) => {
        e.preventDefault();
        setErros({});
        if (linhas.length === 0) {
            setErros({ itens: "Adicione ao menos um serviço ou peça ao kit." });
            return;
        }
        salvar.mutate({
            codigo,
            nome,
            descricao: descricao || null,
            ativo,
            itens: linhas.map((l) => ({ servicoId: l.servicoId, pecaId: l.pecaId, quantidade: l.quantidade })),
        });
    };

    return (
        <BottomSheet
            open={open}
            onClose={onClose}
            isDismissable={!salvar.isPending}
            title={kit ? "Editar kit" : "Novo kit"}
            description="Conjunto que entra no orçamento em um clique."
            size="tall"
            desktopWidthClassName="sm:max-w-[640px]"
            footer={
                <div className="flex flex-col gap-3">
                    <div className="flex items-center justify-between text-sm">
                        <span className="text-tertiary">
                            {linhas.length} {linhas.length === 1 ? "item" : "itens"}
                            {minutosTotais > 0 && ` · ${tempoLabel(minutosTotais)}`}
                        </span>
                        <span className="font-semibold text-primary tabular-nums">{formatMoney(total)}</span>
                    </div>
                    <div className="flex flex-col gap-2 sm:flex-row sm:justify-end">
                        <Button color="secondary" size="lg" onClick={onClose} isDisabled={salvar.isPending} className="min-h-11 sm:min-w-32">
                            Cancelar
                        </Button>
                        <Button type="submit" form="form-kit" size="lg" isLoading={salvar.isPending} showTextWhileLoading className="min-h-11 sm:min-w-32">
                            Salvar
                        </Button>
                    </div>
                </div>
            }
        >
            <form id="form-kit" onSubmit={enviar} noValidate className="flex flex-col gap-4 pb-2">
                <div className="grid gap-4 sm:grid-cols-[180px_1fr]">
                    <Input
                        label="Código"
                        value={codigo}
                        onChange={(v) => setCodigo(v.toUpperCase())}
                        placeholder="KIT-OLEO"
                        isRequired
                        isInvalid={!!erros.codigo}
                        hint={erros.codigo}
                    />
                    <Input
                        label="Nome"
                        value={nome}
                        onChange={setNome}
                        placeholder="Troca de óleo completa"
                        isRequired
                        isInvalid={!!erros.nome}
                        hint={erros.nome}
                    />
                </div>

                <Input label="Descrição" value={descricao} onChange={setDescricao} placeholder="O que está incluído no kit" />

                <div className="flex flex-col gap-2">
                    <h3 className="text-sm font-medium text-secondary">Itens do kit</h3>
                    <CatalogSearch
                        types={["servico", "peca"]}
                        label="Buscar serviço ou peça para o kit"
                        placeholder="Buscar serviço ou peça"
                        onPick={(item) =>
                            setLinhas((atuais) => {
                                const chave = `${item.tipo}-${item.id}`;
                                const existente = atuais.find((l) => l.chave === chave);
                                if (existente) {
                                    return atuais.map((l) => (l.chave === chave ? { ...l, quantidade: l.quantidade + 1 } : l));
                                }
                                return [
                                    ...atuais,
                                    {
                                        chave,
                                        tipo: item.tipo === "peca" ? "peca" : "servico",
                                        servicoId: item.tipo === "servico" ? item.id : null,
                                        pecaId: item.tipo === "peca" ? item.id : null,
                                        codigo: item.codigo,
                                        nome: item.nome,
                                        quantidade: 1,
                                        precoUnitario: item.preco,
                                        minutos: item.minutos,
                                        unidade: item.unidade,
                                    },
                                ];
                            })
                        }
                    />

                    {erros.itens && (
                        <p role="alert" className="text-sm text-error-primary">
                            {erros.itens}
                        </p>
                    )}

                    {linhas.length === 0 ? (
                        <p className="rounded-lg bg-secondary p-4 text-sm text-tertiary">
                            Nenhum item ainda. Busque acima para montar o kit.
                        </p>
                    ) : (
                        <ul className="divide-y divide-secondary rounded-lg ring-1 ring-secondary ring-inset">
                            {linhas.map((linha) => (
                                <li key={linha.chave} className="flex flex-wrap items-center gap-3 p-3">
                                    <div className="min-w-0 flex-1">
                                        <div className="flex items-center gap-2">
                                            <span className="truncate text-sm font-medium text-primary">{linha.nome}</span>
                                            <Badge size="sm" color={CATALOG_KIND_COLORS[linha.tipo]} type="pill-color">
                                                {CATALOG_KIND_LABELS[linha.tipo]}
                                            </Badge>
                                        </div>
                                        <p className="text-xs text-tertiary">
                                            <span className="font-mono">{linha.codigo}</span> · {formatMoney(linha.precoUnitario)}
                                            {linha.unidade ? ` / ${linha.unidade}` : ""}
                                        </p>
                                    </div>
                                    <QuantityStepper
                                        value={linha.quantidade}
                                        onChange={(q) => setLinhas((atuais) => atuais.map((l) => (l.chave === linha.chave ? { ...l, quantidade: q } : l)))}
                                        unit={linha.unidade}
                                        size="sm"
                                        aria-label={`Quantidade de ${linha.nome}`}
                                    />
                                    <span className="w-24 shrink-0 text-right text-sm font-semibold text-primary tabular-nums">
                                        {formatMoney(linha.precoUnitario * linha.quantidade)}
                                    </span>
                                    <button
                                        type="button"
                                        aria-label={`Remover ${linha.nome}`}
                                        onClick={() => setLinhas((atuais) => atuais.filter((l) => l.chave !== linha.chave))}
                                        className="flex size-11 shrink-0 items-center justify-center rounded-lg text-fg-quaternary outline-focus-ring hover:bg-primary_hover hover:text-fg-error-primary focus-visible:outline-2"
                                    >
                                        <Trash01 className="size-4" />
                                    </button>
                                </li>
                            ))}
                        </ul>
                    )}
                </div>

                <Toggle label="Kit ativo" isSelected={ativo} onChange={setAtivo} size="md" switchFirst />
            </form>
        </BottomSheet>
    );
}
