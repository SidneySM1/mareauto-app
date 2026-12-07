// O benefício EFETIVO, com a FONTE de cada linha (NIVEIS §2.4; API §25.2).
//
// A fonte não é detalhe de implementação exposto por preguiça: é a resposta para a pergunta que a
// recepção faz na frente do cliente — "por que o desconto está 15% e não 10%?". Resposta: 10% é do
// degrau Ouro, 15% é da marca Cliente+, e **vale o melhor dos dois, nunca a soma**. Sem a coluna da
// fonte, essa conversa acaba em "o sistema deu 15%".
//
// Dois usos, um componente:
//   · na ficha do cliente, com `beneficios` vindo pronto de `GET /api/niveis/clientes/{id}`
//     (quem resolve é o servidor, pela porta `ITierReader`);
//   · na tela da régua, com `beneficios` vindo de `resolverBeneficios(degrau, vip)` — a prévia de
//     "como fica para quem tem as duas marcas", sem ida ao servidor e sem salvar nada.
import { Badge } from "@/components/base/badges/badges";
import type { BeneficioEfetivo } from "@/lib/api/niveis";
import { NIV_FONTE_BADGE, nivBeneficioLabel, nivFonteLabel, nivFormatarBeneficio } from "@/lib/labels/niveis";

export interface BeneficiosEfetivosProps {
    beneficios: BeneficioEfetivo[];
    /** Nome que a oficina deu à marca ("Cliente+", "VIP", "Parceiro"). */
    nomeVip?: string | null;
    /** O que dizer quando não há benefício algum. */
    textoVazio?: string;
    className?: string;
}

export function BeneficiosEfetivos({ beneficios, nomeVip, textoVazio, className }: BeneficiosEfetivosProps) {
    if (beneficios.length === 0) {
        return <p className="text-sm text-tertiary">{textoVazio ?? "Nenhum benefício ligado — o cliente é atendido pelas regras normais da oficina."}</p>;
    }

    const nome = nomeVip?.trim() || "Cliente+";

    return (
        <ul className={className}>
            {beneficios.map((b) => (
                <li key={`${b.chave}-${b.fonte}`} className="flex flex-wrap items-center justify-between gap-2 border-b border-secondary py-2 last:border-0">
                    <span className="min-w-0 text-sm text-secondary">{b.rotulo || nivBeneficioLabel(b.chave)}</span>
                    <span className="flex shrink-0 items-center gap-2">
                        <span className="text-sm font-semibold text-primary">{nivFormatarBeneficio(b.chave, b.valor)}</span>
                        {/* O selo da fonte: cinza para o degrau, cor da marca para o VIP. */}
                        <Badge size="sm" color={NIV_FONTE_BADGE[b.fonte]}>
                            {nivFonteLabel(b.fonte, nome)}
                        </Badge>
                    </span>
                </li>
            ))}
        </ul>
    );
}

export default BeneficiosEfetivos;
