// Formulário do card Armazenamento (INT-07; INTEGRACOES §8).
// Local (disco do servidor, servido com link assinado de 1 h) ou bucket compatível com S3
// (MinIO, R2, Backblaze). As chaves do bucket são segredo.
import { Input } from "@/components/base/input/input";
import { Select } from "@/components/base/select/select";
import { STORAGE_PROVIDER_LABELS } from "@/lib/labels/integracoes";
import { type IntegrationFormProps, extraTexto, numero, texto } from "./form-contract";
import { SecretInput } from "./secret-input";

const PROVEDORES = [
    { id: "Local", label: STORAGE_PROVIDER_LABELS.Local, supportingText: "Fotos no disco do servidor" },
    { id: "S3", label: STORAGE_PROVIDER_LABELS.S3, supportingText: "MinIO, Cloudflare R2, Backblaze, AWS" },
];

export function StorageForm({ detalhe, config, segredos, limpar, onConfig, onSegredo, onLimpar, isSaving }: IntegrationFormProps) {
    const provider = texto(config, "provider") || "Local";
    const ehS3 = provider.toUpperCase() === "S3";
    const ativoNoServidor = extraTexto(detalhe, "provedorAtivo");

    return (
        <div className="flex flex-col gap-5">
            {ativoNoServidor && ativoNoServidor.toUpperCase() !== provider.toUpperCase() && (
                <p className="rounded-lg bg-warning-primary px-3 py-2 text-sm text-warning-primary">
                    O servidor está usando <strong>{ativoNoServidor}</strong> agora. A troca de provedor vale no próximo reinício da
                    aplicação — e os arquivos já gravados não são movidos automaticamente.
                </p>
            )}

            <Select
                label="Onde guardar as fotos e documentos"
                options={PROVEDORES}
                value={ehS3 ? "S3" : "Local"}
                onChange={(v) => onConfig("provider", v)}
                isDisabled={isSaving}
            />

            <Input
                label="Tamanho máximo por arquivo (MB)"
                type="number"
                value={String(numero(config, "maxUploadMb", 10))}
                onChange={(v) => onConfig("maxUploadMb", Number(v) || 10)}
                isDisabled={isSaving}
                hint="As fotos já são reduzidas no celular antes de subir."
            />

            {ehS3 && (
                <>
                    <Input
                        label="Bucket"
                        value={texto(config, "bucket")}
                        onChange={(v) => onConfig("bucket", v)}
                        isDisabled={isSaving}
                        isRequired
                    />
                    <Input
                        label="Endpoint"
                        placeholder="https://s3.sua-regiao.provedor.com"
                        value={texto(config, "endpoint")}
                        onChange={(v) => onConfig("endpoint", v)}
                        isDisabled={isSaving}
                        isRequired
                        hint="Endereço https do serviço. Precisa ser público."
                    />
                    <div className="grid grid-cols-1 gap-3 sm:grid-cols-2">
                        <Input
                            label="Região"
                            placeholder="us-east-1"
                            value={texto(config, "region")}
                            onChange={(v) => onConfig("region", v)}
                            isDisabled={isSaving}
                        />
                        <Input
                            label="URL pública (opcional)"
                            placeholder="https://arquivos.minhaoficina.com"
                            value={texto(config, "publicBaseUrl")}
                            onChange={(v) => onConfig("publicBaseUrl", v)}
                            isDisabled={isSaving}
                        />
                    </div>

                    <SecretInput
                        label="Access key"
                        campo="accessKey"
                        resumo={detalhe.segredos.accessKey}
                        valor={segredos.accessKey ?? ""}
                        marcadoParaLimpar={limpar.includes("accessKey")}
                        onChange={(v) => onSegredo("accessKey", v)}
                        onLimpar={(v) => onLimpar("accessKey", v)}
                        isDisabled={isSaving}
                    />
                    <SecretInput
                        label="Secret key"
                        campo="secretKey"
                        resumo={detalhe.segredos.secretKey}
                        valor={segredos.secretKey ?? ""}
                        marcadoParaLimpar={limpar.includes("secretKey")}
                        onChange={(v) => onSegredo("secretKey", v)}
                        onLimpar={(v) => onLimpar("secretKey", v)}
                        isDisabled={isSaving}
                    />
                </>
            )}

            {!ehS3 && (
                <p className="rounded-lg bg-secondary px-3 py-2 text-xs text-tertiary">
                    No modo Local os arquivos ficam no volume do servidor e são servidos com um link assinado que vale 1 hora. Garanta que
                    esse volume entra no backup.
                </p>
            )}
        </div>
    );
}
