// A marca Cliente+ (NIVEIS §2). NÃO é um degrau da escada, e a tela tem de dizer isso antes de
// qualquer campo.
//
// Por que o bloco é separado e tem moldura própria: nível é HISTÓRICO (quantas ordens, quanto
// gastou, quanto tempo de casa); Cliente+ é RELAÇÃO (o amigo do dono, a frota que traz oito carros,
// quem indicou meia oficina). Misturar os dois na mesma escada obrigaria o melhor amigo do dono,
// cliente novo, a "merecer" o degrau 2 para ser tratado como VIP — e deixaria VIP por inércia o
// cliente de dez anos que sumiu. As duas marcas convivem: dá para ser base e Cliente+, ou Ouro sem
// ser Cliente+.
//
// O automático NASCE DESLIGADO (§2.2) e a tela defende isso: o padrão é marca na mão, e a condição
// automática só aparece quando alguém liga o automático de propósito. Marca posta na mão nenhum
// worker tira (§2.3) — está escrito na tela, porque é a promessa que faz o dono confiar no botão.
import { Star01 } from "@untitledui/icons";
import { Input } from "@/components/base/input/input";
import { Select, type SelectOption } from "@/components/base/select/select";
import { Toggle } from "@/components/base/toggle/toggle";
import type { BeneficiosDeCliente, MetricaDeNivel, NoDeRegra } from "@/lib/api/niveis";
import { COR_PADRAO_DA_MARCA, NIV_CARENCIA_DIAS, NIV_MAX_TAMANHO_NOME, nivOpcoesDeCor } from "@/lib/labels/niveis";
import { EditorDeBeneficios } from "./editor-de-beneficios";
import { EditorDeRegra } from "./editor-de-regra";
import { SeloVip } from "./selo-de-nivel";

/** Estado da marca no formulário (espelha `MarcaVipConfig`, sem a contagem). */
export interface VipEmEdicao {
    ligado: boolean;
    nome: string;
    cor: string | null;
    automaticoLigado: boolean;
    regras: NoDeRegra | null;
    beneficios: BeneficiosDeCliente;
    carenciaDias: number;
    avisarCliente: boolean;
}

export interface MarcaVipProps {
    vip: VipEmEdicao;
    /** Quantos clientes têm a marca hoje. */
    clientes: number;
    metricas: MetricaDeNivel[];
    onChange: (vip: VipEmEdicao) => void;
    podeEditar: boolean;
    /** `niveis.marcar_vip`: quem pode pôr a marca na mão, na ficha do cliente. */
    podeMarcarNaMao: boolean;
    salvando?: boolean;
}

export function MarcaVip({ vip, clientes, metricas, onChange, podeEditar, podeMarcarNaMao, salvando }: MarcaVipProps) {
    const travado = !podeEditar || !!salvando;
    const nome = vip.nome.trim() || "Cliente+";
    const mudar = <C extends keyof VipEmEdicao>(campo: C, valor: VipEmEdicao[C]) => onChange({ ...vip, [campo]: valor });

    return (
        <div className="flex flex-col gap-4">
            {/* O texto que explica a diferença vem ANTES dos campos: quem abre esta tela pela
                primeira vez precisa entender que não está olhando o último degrau. */}
            <div className="flex flex-col gap-2 rounded-lg bg-primary p-3 ring-1 ring-secondary lg:p-4">
                <div className="flex flex-wrap items-center gap-2">
                    <SeloVip vip nome={nome} cor={vip.cor} size="md" />
                    <span className="text-sm text-tertiary">
                        {clientes} {clientes === 1 ? "cliente com a marca" : "clientes com a marca"}
                    </span>
                </div>
                <p className="text-sm text-secondary">
                    A marca <strong>não é um degrau</strong>. Degrau sai da conta do histórico (quantas ordens, quanto gastou, quanto tempo de casa); a marca é
                    relação — o amigo do dono, a frota, quem indica. As duas convivem no mesmo cliente: dá para ser <em>Cliente</em> e {nome}, ou{" "}
                    <em>Cliente Ouro</em> sem ser {nome}.
                </p>
                <p className="text-sm text-tertiary">
                    Quando as duas dão o mesmo benefício, vale <strong>o melhor dos dois</strong>, benefício por benefício — nunca a soma.
                </p>
            </div>

            <Toggle
                size="md"
                label={vip.ligado ? `${nome} está ligada` : `${nome} está desligada`}
                hint={
                    vip.ligado
                        ? "O selo aparece na ficha do cliente, no cabeçalho da OS, no Radar e na busca — nunca nas páginas que o cliente abre."
                        : "Desligada, a oficina nunca vê a palavra. Nenhum benefício da marca é aplicado."
                }
                isSelected={vip.ligado}
                isDisabled={travado}
                onChange={(v) => mudar("ligado", v)}
            />

            {vip.ligado && (
                <>
                    <div className="grid grid-cols-1 gap-4 sm:grid-cols-2">
                        <Input
                            label="Como a oficina chama a marca"
                            hint="“Cliente+”, “VIP”, “Parceiro”, “Cliente Especial”."
                            placeholder="Cliente+"
                            maxLength={NIV_MAX_TAMANHO_NOME}
                            isDisabled={travado}
                            value={vip.nome}
                            onChange={(v) => mudar("nome", v)}
                        />
                        <Select
                            label="Cor do selo"
                            hint="O selo da marca é diferente do selo do degrau de propósito."
                            isDisabled={travado}
                            value={vip.cor ?? COR_PADRAO_DA_MARCA}
                            onChange={(v) => mudar("cor", v)}
                            options={nivOpcoesDeCor(vip.cor)}
                        />
                    </div>

                    {/* ── O automático ──────────────────────────────────── */}
                    <div className="flex flex-col gap-3 rounded-lg bg-primary p-3 ring-1 ring-secondary lg:p-4">
                        <Toggle
                            size="md"
                            label="Marcar automaticamente por uma condição"
                            hint={
                                vip.automaticoLigado
                                    ? "O cálculo diário passa a marcar quem bate a condição abaixo. Quem foi marcado na mão continua marcado de qualquer jeito."
                                    : "Desligado — e é o padrão. A marca é posta na mão, cliente por cliente, porque é relação e não conta."
                            }
                            isSelected={vip.automaticoLigado}
                            isDisabled={travado}
                            onChange={(v) => mudar("automaticoLigado", v)}
                        />

                        {vip.automaticoLigado ? (
                            <div className="flex flex-col gap-4 border-t border-secondary pt-3">
                                <div className="flex flex-col gap-2">
                                    <h3 className="text-sm font-semibold text-secondary">Condição para ganhar a marca</h3>
                                    <EditorDeRegra
                                        regra={vip.regras}
                                        metricas={metricas}
                                        isDisabled={travado}
                                        contexto={nome}
                                        textoVazio={`Sem condição, o cálculo não marca ninguém — ${nome} fica só na mão, mesmo com o automático ligado.`}
                                        onChange={(regra) => mudar("regras", regra)}
                                    />
                                </div>

                                <Select
                                    label="Carência para perder a marca"
                                    hint="Tempo fora da condição antes de o cálculo tirar a marca automática. Marca posta na mão não sai por aqui."
                                    isDisabled={travado}
                                    value={String(vip.carenciaDias)}
                                    onChange={(v) => mudar("carenciaDias", Number(v))}
                                    options={opcoesDeCarencia(vip.carenciaDias)}
                                    className="max-w-sm"
                                />
                            </div>
                        ) : (
                            <p className="flex items-start gap-2 border-t border-secondary pt-3 text-sm text-tertiary">
                                <Star01 className="mt-0.5 size-4 shrink-0 text-fg-brand-primary" aria-hidden="true" />
                                <span>
                                    {podeMarcarNaMao
                                        ? `Para marcar alguém, abra a ficha do cliente e use “Marcar como ${nome}”. O motivo é obrigatório e fica no histórico.`
                                        : `Quem marca alguém como ${nome} é o dono ou o gerente, na ficha do cliente.`}
                                </span>
                            </p>
                        )}
                    </div>

                    <Toggle
                        size="md"
                        label="Avisar o cliente quando ganhar a marca"
                        hint="Mensagem comemorativa, só para quem aceitou receber mensagens de relacionamento. Perder a marca nunca é comunicado."
                        isSelected={vip.avisarCliente}
                        isDisabled={travado}
                        onChange={(v) => mudar("avisarCliente", v)}
                    />

                    <div className="flex flex-col gap-2 border-t border-secondary pt-4">
                        <h3 className="text-sm font-semibold text-secondary">O que a marca dá, por conta dela</h3>
                        <p className="text-sm text-tertiary">
                            Benefícios próprios, independentes do degrau. Quem tem as duas marcas recebe o melhor de cada benefício.
                        </p>
                        <EditorDeBeneficios
                            beneficios={vip.beneficios}
                            isDisabled={travado}
                            contexto={nome}
                            onChange={(beneficios) => mudar("beneficios", beneficios)}
                        />
                    </div>
                </>
            )}
        </div>
    );
}

/** Carência gravada fora da lista (o backend pode ter outro padrão) entra como opção. */
function opcoesDeCarencia(dias: number): SelectOption[] {
    const opcoes: SelectOption[] = NIV_CARENCIA_DIAS.map((o) => ({ id: o.id, label: o.label }));
    if (!opcoes.some((o) => o.id === String(dias))) opcoes.unshift({ id: String(dias), label: `${dias} dias` });
    return opcoes;
}

export default MarcaVip;
