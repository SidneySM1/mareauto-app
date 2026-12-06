// /veiculos/novo · Novo veículo (TELAS §3.16). Três blocos na mesma página rolável (em 390px cada
// bloco ocupa a tela inteira, sem wizard de passos para não esconder o que falta):
//   1. placa  → busca no tenant + consulta de placa (atalho, nunca requisito)
//   2. modelo → cascata FIPE com PRÉVIA e BANDEIRA aparecendo durante a escolha (VEI-02)
//   3. cliente + dados técnicos
// Salvar exige apenas cliente + marca + modelo: o resto pode entrar depois (VEI-02, "nunca bloqueia
// salvar com dados parciais").
import { type ReactNode, useState } from "react";
import { useNavigate } from "react-router";
import { useMutation, useQueryClient } from "@tanstack/react-query";
import { ArrowLeft } from "@untitledui/icons";
import { Button } from "@/components/base/buttons/button";
import { Input } from "@/components/base/input/input";
import { ClienteCombo } from "@/components/features/veiculos/cliente-combo";
import { type DadosTecnicosValor, DadosTecnicosForm, dadosTecnicosVazios } from "@/components/features/veiculos/dados-tecnicos-form";
import { PlacaBusca } from "@/components/features/veiculos/placa-busca";
import { VehicleComboBox, type VehicleComboBoxValue } from "@/components/shared/vehicle-combo-box";
import { ApiError, errorMessage } from "@/lib/api";
import type { VehicleCategory } from "@/lib/api/types";
import { type FipeVeiculo, type LookupDePlaca, veiculosApi } from "@/lib/api/veiculos";
import { notify } from "@/lib/notify";

export default function VeiculoNovoPage() {
    const navigate = useNavigate();
    const queryClient = useQueryClient();

    const [placa, setPlaca] = useState("");
    const [semPlaca, setSemPlaca] = useState(false);

    const [categoria, setCategoria] = useState<VehicleCategory>("Car");
    const [codigos, setCodigos] = useState<VehicleComboBoxValue>({ brandCode: null, modelCode: null, yearCode: null });
    const [fipe, setFipe] = useState<FipeVeiculo | null>(null);

    // Marca/modelo livres: é o caminho quando a FIPE não responde ou o veículo não está na tabela.
    const [marcaLivre, setMarcaLivre] = useState("");
    const [modeloLivre, setModeloLivre] = useState("");
    const [familia, setFamilia] = useState("");

    const [cliente, setCliente] = useState<{ id: string; nome: string } | null>(null);
    const [tecnicos, setTecnicos] = useState<DadosTecnicosValor>(dadosTecnicosVazios);

    const [fieldErrors, setFieldErrors] = useState<Record<string, string>>({});
    const [erroGeral, setErroGeral] = useState<string | null>(null);

    const marca = fipe?.brandName ?? marcaLivre;
    const modelo = fipe?.modelName ?? modeloLivre;
    const familiaFinal = familia || fipe?.modelFamily || "";

    /** Aplica no formulário o que a consulta de placa trouxe (chip "Dados da placa"). */
    function aplicarLookup(dados: LookupDePlaca) {
        if (dados.brand) setMarcaLivre(dados.brand);
        if (dados.model) setModeloLivre(dados.model);
        if (dados.modelFamily) setFamilia(dados.modelFamily);
        setTecnicos((t) => ({
            ...t,
            chassi: dados.chassis ?? t.chassi,
            renavam: dados.renavam ?? t.renavam,
            cor: dados.color ?? t.cor,
            versao: dados.version ?? t.versao,
            anoModelo: dados.modelYear ? String(dados.modelYear) : t.anoModelo,
            anoFabricacao: dados.manufactureYear ? String(dados.manufactureYear) : t.anoFabricacao,
            combustivel: dados.fuel ?? t.combustivel,
        }));
        notify.success("Dados da placa aplicados", "Confira e ajuste o que precisar.");
    }

    const criar = useMutation({
        mutationFn: () =>
            veiculosApi.criar({
                clienteId: cliente!.id,
                categoria,
                marca: marca.trim(),
                modelo: modelo.trim(),
                familia: familiaFinal || undefined,
                placa: semPlaca ? null : placa || null,
                anoModelo: numero(tecnicos.anoModelo) ?? fipe?.modelYear ?? null,
                anoFabricacao: numero(tecnicos.anoFabricacao) ?? null,
                cor: tecnicos.cor || null,
                combustivel: tecnicos.combustivel,
                cambio: tecnicos.cambio,
                motor: tecnicos.motor || null,
                kmAtual: tecnicos.kmAtual,
                temCorreiaDentada: tecnicos.temCorreiaDentada,
                chassi: tecnicos.chassi || null,
                renavam: tecnicos.renavam || null,
                versao: tecnicos.versao || null,
                observacoes: tecnicos.observacoes || null,
                fipe: fipe
                    ? {
                          codigo: fipe.codeFipe,
                          valor: fipe.price,
                          mesReferencia: fipe.referenceMonth,
                          marcaCodigo: fipe.brandCode,
                          modeloCodigo: fipe.modelCode,
                          anoCodigo: fipe.yearCode,
                      }
                    : null,
            }),
        onSuccess: (veiculo) => {
            queryClient.invalidateQueries({ queryKey: ["veiculos"] });
            notify.success("Veículo cadastrado", veiculo.placaFormatada ?? `${veiculo.marca} ${veiculo.familia}`);
            navigate(`/veiculos/${veiculo.id}`);
        },
        onError: (e) => {
            if (e instanceof ApiError) {
                setFieldErrors(e.fields ?? {});
                if (e.code === "placa_duplicada") {
                    const id = (e.data as { veiculoId?: string } | undefined)?.veiculoId;
                    setErroGeral(e.message);
                    if (id) notify.warning(e.message, "Abra o veículo existente em vez de cadastrar de novo.");
                    return;
                }
            }
            setErroGeral(errorMessage(e, "Não deu para cadastrar o veículo agora."));
        },
    });

    const faltando: string[] = [];
    if (!cliente) faltando.push("cliente");
    if (!marca.trim()) faltando.push("marca");
    if (!modelo.trim()) faltando.push("modelo");
    const podeSalvar = faltando.length === 0;

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <Button size="sm" color="link-gray" iconLeading={ArrowLeft} href="/veiculos" className="self-start">
                    Veículos
                </Button>
                <h1 className="text-display-xs font-semibold text-primary">Novo veículo</h1>
                <p className="text-md text-tertiary">Comece pela placa. Se a consulta não trouxer nada, use a tabela FIPE.</p>
            </header>

            <div className="flex flex-col gap-6 lg:flex-row lg:items-start">
                <div className="flex min-w-0 flex-1 flex-col gap-6">
                    <Bloco titulo="1. Placa" descricao="Aceita Mercosul, antiga, estrangeira — ou nenhuma (zero km).">
                        <PlacaBusca
                            placa={placa}
                            onPlacaChange={(p) => {
                                setPlaca(p);
                                setFieldErrors(({ placa: _placa, ...resto }) => resto);
                                setErroGeral(null);
                            }}
                            semPlaca={semPlaca}
                            onSemPlacaChange={setSemPlaca}
                            onLookup={aplicarLookup}
                        />
                        {fieldErrors.placa && <p className="text-sm text-error-primary">{fieldErrors.placa}</p>}
                    </Bloco>

                    <Bloco titulo="2. Modelo" descricao="A foto do modelo e a bandeira da marca aparecem enquanto você escolhe.">
                        <VehicleComboBox
                            category={categoria}
                            onCategoryChange={setCategoria}
                            value={codigos}
                            onValueChange={setCodigos}
                            onChange={(v) => {
                                setFipe(v);
                                if (v) {
                                    setFamilia(v.modelFamily);
                                    setTecnicos((t) => ({
                                        ...t,
                                        anoModelo: v.modelYear ? String(v.modelYear) : t.anoModelo,
                                        combustivel: v.fuel ?? t.combustivel,
                                    }));
                                }
                            }}
                        />

                        {/* Caminho manual: sempre visível, para ninguém ficar preso quando a FIPE falha. */}
                        <details className="rounded-lg bg-secondary p-3">
                            <summary className="min-h-11 cursor-pointer content-center text-sm font-semibold text-brand-secondary">
                                Não achei na FIPE — digitar marca e modelo
                            </summary>
                            <div className="mt-3 grid gap-3 sm:grid-cols-2">
                                <Input
                                    label="Marca"
                                    placeholder="Ex.: Honda"
                                    value={marcaLivre}
                                    onChange={(v: string) => setMarcaLivre(v)}
                                    size="md"
                                    isInvalid={!!fieldErrors.marca}
                                    hint={fieldErrors.marca}
                                />
                                <Input
                                    label="Modelo"
                                    placeholder="Ex.: Civic LXL 1.8"
                                    value={modeloLivre}
                                    onChange={(v: string) => setModeloLivre(v)}
                                    size="md"
                                    isInvalid={!!fieldErrors.modelo}
                                    hint={fieldErrors.modelo}
                                />
                                <Input
                                    label="Nome curto (aparece nos cards)"
                                    placeholder="Ex.: Civic"
                                    value={familia}
                                    onChange={(v: string) => setFamilia(v)}
                                    size="md"
                                    maxLength={40}
                                    hint="Derivado do modelo, mas você pode ajustar."
                                />
                            </div>
                        </details>
                    </Bloco>

                    <Bloco titulo="3. Cliente e dados" descricao="Só o cliente é obrigatório aqui; o resto pode vir depois.">
                        <ClienteCombo value={cliente} onChange={setCliente} error={fieldErrors.clienteId} />
                        <DadosTecnicosForm value={tecnicos} onChange={setTecnicos} fieldErrors={fieldErrors} />
                    </Bloco>
                </div>
            </div>

            {erroGeral && (
                <p role="alert" className="rounded-lg bg-error-primary px-3 py-2 text-sm text-error-primary">
                    {erroGeral}
                </p>
            )}

            {/* Ação principal fixa no rodapé do celular (TELAS §0). */}
            <div className="sticky bottom-0 -mx-4 flex flex-col gap-2 border-t border-secondary bg-primary px-4 py-3 pb-[max(0.75rem,env(safe-area-inset-bottom))] sm:flex-row-reverse lg:-mx-8 lg:px-8">
                <Button
                    size="lg"
                    className="min-h-12 sm:w-56"
                    isDisabled={!podeSalvar}
                    isLoading={criar.isPending}
                    showTextWhileLoading
                    onClick={() => {
                        setErroGeral(null);
                        criar.mutate();
                    }}
                >
                    Cadastrar veículo
                </Button>
                <Button size="lg" color="secondary" className="min-h-12 sm:w-40" href="/veiculos">
                    Cancelar
                </Button>
                {!podeSalvar && (
                    <p className="flex-1 content-center text-sm text-tertiary">
                        Falta informar: {faltando.join(", ")}.
                    </p>
                )}
            </div>
        </div>
    );
}

function Bloco({ titulo, descricao, children }: { titulo: string; descricao?: string; children: ReactNode }) {
    return (
        <section className="flex flex-col gap-4 rounded-xl bg-primary p-4 ring-1 ring-secondary ring-inset">
            <div className="flex flex-col gap-0.5">
                <h2 className="text-md font-semibold text-primary">{titulo}</h2>
                {descricao && <p className="text-sm text-tertiary">{descricao}</p>}
            </div>
            {children}
        </section>
    );
}

const numero = (v: string) => {
    const n = Number.parseInt(v, 10);
    return Number.isFinite(n) && n > 1900 && n < 2100 ? n : null;
};
