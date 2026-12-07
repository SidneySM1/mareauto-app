// /estoque · Estoque · Dono, Gerente, Estoquista (TELAS §3.19; API §17; módulo opcional).
//
// Quatro abas na URL (`?aba=`) e uma QUINTA que é ATALHO: Fornecedores leva para
// `/catalogo?aba=fornecedores`, porque a entidade `Supplier` é do catálogo (CAT-06) e a tela completa
// já existe lá. Criar uma segunda tela de fornecedor aqui daria dois cadastros com duas validações
// para divergir — e a aba continua no mesmo lugar para quem procura.
//
// A aba vive na URL por dois motivos concretos: o sino do `stock.below_minimum` aponta para
// `/estoque?aba=saldos&abaixoDoMinimo=true`, e o "Histórico" da linha de saldo aponta para
// `/estoque?aba=movimentos&pecaId=…`. Estado de aba em `useState` não sobreviveria a nenhum dos dois.
import { useSearchParams } from "react-router";
import { Package, ShoppingCart01, Tag01 } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { ButtonTab, ButtonTabs } from "@/components/application/tabs/button-tabs";
import { MovimentosTab } from "@/components/features/estoque/movimentos-tab";
import { PedidosTab } from "@/components/features/estoque/pedidos-tab";
import { ReposicaoTab } from "@/components/features/estoque/reposicao-tab";
import { SaldosTab } from "@/components/features/estoque/saldos-tab";
import { CompraSheet } from "@/components/features/estoque/compra-sheet";
import { InventarioSheet } from "@/components/features/estoque/inventario-sheet";
import { MovimentoSheet } from "@/components/features/estoque/movimento-sheet";
import { useState } from "react";
import type { ReposicaoItem, SaldoItem } from "@/lib/api/estoque";
import { ABAS_DO_ESTOQUE, type AbaDoEstoque, ESTOQUE_FORNECEDORES_HREF } from "@/lib/labels/estoque";

export default function EstoquePage() {
    const [params, setParams] = useSearchParams();

    const pedida = params.get("aba");
    // Pedidos de peça é a aba padrão: quem abre esta tela no celular está andando pelo pátio com um
    // carro esperando peça, não com uma dúvida de saldo (TELAS §3.19).
    const aba: AbaDoEstoque = ABAS_DO_ESTOQUE.some((a) => a.id === pedida) ? (pedida as AbaDoEstoque) : "pedidos";

    const abaixoDoMinimo = params.get("abaixoDoMinimo") === "true";
    const pecaId = params.get("pecaId");

    const [movimentando, setMovimentando] = useState<SaldoItem | null>(null);
    const [inventariando, setInventariando] = useState<{ peca?: SaldoItem } | null>(null);
    const [comprando, setComprando] = useState<ReposicaoItem[] | null>(null);

    function trocarAba(id: string) {
        const proximo = new URLSearchParams(params);
        if (id === "pedidos") proximo.delete("aba");
        else proximo.set("aba", id);
        // Filtros são de uma aba só: levá-los para outra mostraria uma lista recortada sem explicação.
        proximo.delete("abaixoDoMinimo");
        proximo.delete("pecaId");
        setParams(proximo, { replace: true });
    }

    function definir(chave: string, valor: string | null) {
        const proximo = new URLSearchParams(params);
        if (valor === null) proximo.delete(chave);
        else proximo.set(chave, valor);
        setParams(proximo, { replace: true });
    }

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-3 sm:flex-row sm:items-start sm:justify-between">
                <div className="flex flex-col gap-1">
                    <h1 className="text-display-xs font-semibold text-primary">Estoque</h1>
                    <p className="text-md text-tertiary">
                        A fila de peças do pátio, o que tem na prateleira e o que precisa comprar.
                    </p>
                </div>
                <div className="flex flex-wrap items-center gap-2">
                    <Button size="md" color="secondary" iconLeading={ShoppingCart01} href="/estoque/compras" className="min-h-11">
                        Compras
                    </Button>
                </div>
            </header>

            <ButtonTabs aria-label="Abas do estoque" selectedKey={aba} onSelectionChange={(key) => trocarAba(String(key))}>
                {ABAS_DO_ESTOQUE.map((item) => (
                    <ButtonTab key={item.id} id={item.id}>
                        {item.label}
                    </ButtonTab>
                ))}
            </ButtonTabs>

            {/* Fornecedores é ATALHO, não aba (TELAS §3.19): o `href` deixa claro que sai desta tela. */}
            <div className="flex flex-wrap items-center gap-2">
                <Button size="sm" color="link-color" iconLeading={Tag01} href={ESTOQUE_FORNECEDORES_HREF} className="min-h-11">
                    Fornecedores no catálogo
                </Button>
                <Button size="sm" color="link-gray" iconLeading={Package} href="/catalogo?aba=pecas" className="min-h-11">
                    Cadastro de peças
                </Button>
            </div>

            {aba === "pedidos" && <PedidosTab />}

            {aba === "saldos" && (
                <SaldosTab
                    abaixoDoMinimo={abaixoDoMinimo}
                    onAbaixoDoMinimo={(v) => definir("abaixoDoMinimo", v ? "true" : null)}
                    onMovimentar={setMovimentando}
                    onInventariar={(peca) => setInventariando({ peca })}
                />
            )}

            {aba === "movimentos" && <MovimentosTab pecaId={pecaId} onLimparPeca={() => definir("pecaId", null)} />}

            {aba === "reposicao" && <ReposicaoTab onComprar={setComprando} />}

            <MovimentoSheet open={!!movimentando} onClose={() => setMovimentando(null)} peca={movimentando} />

            <InventarioSheet open={!!inventariando} onClose={() => setInventariando(null)} peca={inventariando?.peca ?? null} />

            <CompraSheet open={!!comprando} onClose={() => setComprando(null)} sugestoes={comprando ?? undefined} />
        </div>
    );
}
