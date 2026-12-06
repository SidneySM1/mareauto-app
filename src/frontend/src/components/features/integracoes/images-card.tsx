// Corpo do card Imagens e logos de veículo (INT-05; INTEGRACOES §5–6).
// Liga/desliga a prévia pela Wikipedia, idiomas, tamanho do thumbnail, cache e o User-Agent que a
// Wikimedia exige. "Testar com marca/modelo" e "Limpar cache" são do módulo `veiculos`.
import { Input } from "@/components/base/input/input";
import { Toggle } from "@/components/base/toggle/toggle";
import { ChipGroup } from "@/components/shared/chip-group";
import { type IntegrationFormProps, booleano, numero, texto } from "./form-contract";
import type { IntegracaoConfig } from "@/lib/api/integracoes";

const IDIOMAS = [
    { id: "pt", label: "Português" },
    { id: "en", label: "Inglês" },
    { id: "es", label: "Espanhol" },
];

function idiomas(config: IntegracaoConfig): string[] {
    const valor = config.idiomas;
    if (!Array.isArray(valor)) return ["pt", "en"];
    return valor.filter((v): v is string => typeof v === "string");
}

export function ImagesCard({ config, onConfig, isSaving }: IntegrationFormProps) {
    const selecionados = idiomas(config);

    return (
        <div className="flex flex-col gap-5">
            <p className="rounded-lg bg-secondary px-3 py-2 text-sm text-secondary">
                A prévia do modelo vem da Wikipedia e é baixada para o servidor: o navegador nunca chama um site de terceiro. A bandeira da
                marca tem três tentativas e, se nenhuma funcionar, o sistema desenha as iniciais — nunca fica sem imagem.
            </p>

            <Toggle
                size="sm"
                label="Buscar prévia do modelo na Wikipedia"
                hint="Desligado, os cards mostram a silhueta por categoria com a bandeira da marca."
                isSelected={booleano(config, "enabled", true)}
                isDisabled={isSaving}
                onChange={(v) => onConfig("enabled", v)}
            />

            <div className="flex flex-col gap-1.5">
                <span className="text-sm font-medium text-secondary">Idiomas da busca</span>
                <ChipGroup
                    aria-label="Idiomas da busca de imagens"
                    options={IDIOMAS.map((i) => ({ ...i, isDisabled: isSaving }))}
                    value={selecionados}
                    onChange={(ids) => onConfig("idiomas", ids.length > 0 ? ids : ["pt"])}
                    multiple
                    allowEmpty={false}
                />
                <span className="text-xs text-tertiary">Português primeiro; inglês ajuda a achar a geração certa do modelo.</span>
            </div>

            <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                <Input
                    label="Largura da imagem (px)"
                    type="number"
                    value={String(numero(config, "thumbSize", 800))}
                    onChange={(v) => onConfig("thumbSize", Number(v) || 800)}
                    isDisabled={isSaving}
                />
                <Input
                    label="Guardar por (dias)"
                    type="number"
                    value={String(numero(config, "cacheDias", 30))}
                    onChange={(v) => onConfig("cacheDias", Number(v) || 30)}
                    isDisabled={isSaving}
                />
            </div>

            <Input
                label="Identificação enviada à Wikimedia"
                value={texto(config, "userAgent") || "MareAuto/1.0 (contato@mareauto.local)"}
                onChange={(v) => onConfig("userAgent", v)}
                isDisabled={isSaving}
                hint="A Wikimedia exige uma identificação com contato; sem ela pode recusar as consultas."
            />

            <p className="text-xs text-tertiary">Para testar com uma marca/modelo e limpar o cache de imagens, use a tela de Veículos.</p>
        </div>
    );
}
