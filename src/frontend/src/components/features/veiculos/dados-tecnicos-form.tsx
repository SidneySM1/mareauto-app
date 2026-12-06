// Dados técnicos do veículo (VEI-05): chassi, RENAVAM, versão, anos, cor, combustível, câmbio,
// motor, correia dentada e km. Tudo OPCIONAL exceto o km inicial — o cadastro precisa caber em um
// atendimento de balcão. A correia dentada tem três estados (sim/não/não sei) porque `null` filtra
// os tipos de manutenção que dependem dela (RN-30).
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { ChipGroup } from "@/components/shared/chip-group";
import { KmInput } from "@/components/shared/km-input";
import type { FuelType, Transmission } from "@/lib/api/types";
import { cambioItems, combustivelItems } from "@/lib/labels/veiculos";

/**
 * VIN: 17 posições, sem as letras I, O e Q (RN-04). Fica aqui porque `utils/document.ts` é da
 * fundação (CPF/CNPJ) e este é o único lugar do front que valida chassi.
 */
export const isValidVin = (valor: string) => /^[A-HJ-NPR-Z0-9]{17}$/.test(valor.trim().toUpperCase());

export interface DadosTecnicosValor {
    chassi: string;
    renavam: string;
    versao: string;
    anoModelo: string;
    anoFabricacao: string;
    cor: string;
    combustivel: FuelType;
    cambio: Transmission | null;
    motor: string;
    temCorreiaDentada: boolean | null;
    kmAtual: number | null;
    observacoes: string;
}

export const dadosTecnicosVazios: DadosTecnicosValor = {
    chassi: "",
    renavam: "",
    versao: "",
    anoModelo: "",
    anoFabricacao: "",
    cor: "",
    combustivel: "Flex",
    cambio: null,
    motor: "",
    temCorreiaDentada: null,
    kmAtual: null,
    observacoes: "",
};

export interface DadosTecnicosFormProps {
    value: DadosTecnicosValor;
    onChange: (valor: DadosTecnicosValor) => void;
    /** Erros por campo vindos do `400 validacao` da API. */
    fieldErrors?: Record<string, string>;
    /** Esconde o campo de km (o wizard de entrada da OS pede o km em outro passo). */
    hideKm?: boolean;
}

const CORREIA_OPCOES = [
    { id: "sim", label: "Tem correia" },
    { id: "nao", label: "Não tem" },
    { id: "nao-sei", label: "Não sei" },
];

export function DadosTecnicosForm({ value, onChange, fieldErrors, hideKm }: DadosTecnicosFormProps) {
    const set = <K extends keyof DadosTecnicosValor>(campo: K, v: DadosTecnicosValor[K]) => onChange({ ...value, [campo]: v });

    const chassiInvalido = value.chassi.trim().length > 0 && !isValidVin(value.chassi);

    return (
        <div className="flex flex-col gap-4">
            {!hideKm && (
                <KmInput
                    value={value.kmAtual}
                    onChange={(km) => set("kmAtual", km)}
                    label="Quilometragem atual"
                    hint="O que está no painel agora. Dá para corrigir depois."
                    size="lg"
                    error={fieldErrors?.km}
                />
            )}

            <div className="grid gap-4 sm:grid-cols-2">
                <Input
                    label="Cor"
                    placeholder="Prata"
                    value={value.cor}
                    onChange={(v: string) => set("cor", v)}
                    size="md"
                    maxLength={40}
                />
                <Select
                    label="Combustível"
                    options={combustivelItems}
                    value={value.combustivel}
                    onChange={(v) => set("combustivel", v as FuelType)}
                />
                <Input
                    label="Ano do modelo"
                    placeholder="2019"
                    value={value.anoModelo}
                    onChange={(v: string) => set("anoModelo", v.replace(/\D/g, "").slice(0, 4))}
                    size="md"
                    inputMode="numeric"
                />
                <Input
                    label="Ano de fabricação"
                    placeholder="2018"
                    value={value.anoFabricacao}
                    onChange={(v: string) => set("anoFabricacao", v.replace(/\D/g, "").slice(0, 4))}
                    size="md"
                    inputMode="numeric"
                />
                <Select
                    label="Câmbio"
                    placeholder="Não informado"
                    options={cambioItems}
                    value={value.cambio}
                    onChange={(v) => set("cambio", v as Transmission)}
                />
                <Input
                    label="Motor"
                    placeholder="1.0 12V"
                    value={value.motor}
                    onChange={(v: string) => set("motor", v)}
                    size="md"
                    maxLength={60}
                />
            </div>

            <div className="flex flex-col gap-1.5">
                <span className="text-sm font-medium text-secondary">Correia dentada</span>
                <ChipGroup
                    aria-label="Correia dentada"
                    allowEmpty={false}
                    options={CORREIA_OPCOES}
                    value={value.temCorreiaDentada === null ? "nao-sei" : value.temCorreiaDentada ? "sim" : "nao"}
                    onChange={(id) => set("temCorreiaDentada", id === "sim" ? true : id === "nao" ? false : null)}
                />
                <p className="text-xs text-quaternary">
                    "Não sei" é aceito: o plano preventivo só sugere troca de correia quando a resposta é "tem".
                </p>
            </div>

            <div className="grid gap-4 sm:grid-cols-2">
                <Input
                    label="Chassi (VIN)"
                    placeholder="17 caracteres"
                    value={value.chassi}
                    onChange={(v: string) => set("chassi", v.toUpperCase().replace(/[^A-Z0-9]/g, "").slice(0, 17))}
                    size="md"
                    isInvalid={chassiInvalido || !!fieldErrors?.chassi}
                    hint={
                        fieldErrors?.chassi ??
                        (chassiInvalido ? "São 17 caracteres, sem as letras I, O e Q." : "Opcional — ajuda a comprar a peça certa.")
                    }
                    inputClassName="uppercase tracking-wide"
                />
                <Input
                    label="RENAVAM"
                    placeholder="11 dígitos"
                    value={value.renavam}
                    onChange={(v: string) => set("renavam", v.replace(/\D/g, "").slice(0, 11))}
                    size="md"
                    inputMode="numeric"
                    isInvalid={!!fieldErrors?.renavam}
                    hint={fieldErrors?.renavam ?? "Opcional."}
                />
            </div>

            <Input
                label="Versão"
                placeholder="Como está no documento"
                value={value.versao}
                onChange={(v: string) => set("versao", v)}
                size="md"
                maxLength={120}
            />

            <Input
                label="Observações"
                placeholder="Ex.: rodas aftermarket, roda sobressalente no porta-malas"
                value={value.observacoes}
                onChange={(v: string) => set("observacoes", v)}
                size="md"
            />
        </div>
    );
}
