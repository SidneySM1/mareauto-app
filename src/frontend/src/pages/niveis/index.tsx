// /configuracoes/niveis · Configurações › Níveis (TELAS §3.29; NIVEIS.md).
//
// A rota vive sob /configuracoes porque é lá que o dono procura — como o link de agendamento
// (AGE-06) —, mas a tela e as regras são do módulo `niveis`. A tela de Configurações só precisa de
// um atalho para cá (`NiveisAtalho`, em `routes.tsx`).
//
// DUAS ABAS, e não uma tela só: `GET /api/niveis/cliente/config` e `GET /api/niveis/equipe/config`
// são dois contratos, com flags separadas (`CustomerTiersEnabled`, `TeamLevelsEnabled`) e permissões
// diferentes (`niveis.editar` nos dois, mais `niveis.equipe_ver` para enxergar o número da equipe).
// A aba vive na URL (`?aba=equipe`) para o deep link de uma notificação de queda pendente cair na
// aba certa.
//
// COM O MÓDULO DESLIGADO a tela não promete nada: toda rota de `/api/niveis` responde
// `409 niveis_desligado` (NIV-10) e cada aba troca o formulário pela explicação de onde ligar. Sem
// isso, a oficina configuraria uma régua inteira que não vale para nada.
import { ArrowLeft } from "@untitledui/icons";
import { Link, useSearchParams } from "react-router";
import { ButtonTab, ButtonTabs } from "@/components/application/tabs/button-tabs";
import { Button } from "@/components/base/buttons/button";
import { NiveisClientePanel } from "@/components/features/niveis/niveis-cliente-panel";
import { NiveisEquipePanel } from "@/components/features/niveis/niveis-equipe-panel";
import { ErrorState } from "@/components/shared/error-state";
import { useAuth } from "@/lib/auth";
import { type AbaDeNiveis, NIV_ABAS, NIV_SEM_PERMISSAO_TEXTO, NIV_SEM_PERMISSAO_TITULO } from "@/lib/labels/niveis";

export default function NiveisPage() {
    const { can } = useAuth();
    const [searchParams, setSearchParams] = useSearchParams();

    const podeEditar = can("niveis.editar");
    const podeMarcarNaMao = can("niveis.marcar_vip");
    const podeVerEquipe = can("niveis.equipe_ver");

    const pedida = searchParams.get("aba");
    const aba: AbaDeNiveis = NIV_ABAS.some((a) => a.id === pedida) ? (pedida as AbaDeNiveis) : "cliente";

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-2">
                <Button size="sm" color="link-gray" iconLeading={ArrowLeft} href="/configuracoes" className="w-max">
                    Configurações
                </Button>
                <h1 className="text-display-xs font-semibold text-primary">Níveis</h1>
                <p className="text-md text-tertiary">
                    O nível do cliente é a leitura do que o sistema já mede — quantas ordens entregou, quanto gastou, quanto tempo é de casa — e não um favor
                    dado no balcão. A marca <strong>Cliente+</strong> é outra coisa: fica fora da escada, é relação, e convive com qualquer degrau. Os níveis da
                    equipe ficam na aba{" "}
                    <Link to="/configuracoes/niveis?aba=equipe" className="font-semibold text-brand-secondary">
                        Equipe
                    </Link>
                    .
                </p>
            </header>

            {/* 390 px: as abas rolam na horizontal; o `ButtonTabs` já faz isso. */}
            <ButtonTabs
                aria-label="Abas dos níveis"
                selectedKey={aba}
                onSelectionChange={(proxima) => setSearchParams({ aba: proxima }, { replace: true })}
                className="max-w-full"
            >
                {NIV_ABAS.map((item) => (
                    <ButtonTab key={item.id} id={item.id} isDisabled={item.id === "equipe" && !podeVerEquipe}>
                        {item.label}
                    </ButtonTab>
                ))}
            </ButtonTabs>

            {!podeEditar ? (
                // A rota já exige `niveis.editar`; isto é a rede de baixo, para a tela nunca abrir
                // um formulário cujo `PUT` vai responder 403 — e nunca abrir em branco.
                <ErrorState title={NIV_SEM_PERMISSAO_TITULO} description={NIV_SEM_PERMISSAO_TEXTO} />
            ) : aba === "equipe" ? (
                podeVerEquipe ? (
                    <NiveisEquipePanel podeEditar={podeEditar} />
                ) : (
                    <ErrorState
                        title="Você não vê os números da equipe"
                        description="Cada pessoa sempre vê o próprio número, com a conta aberta de como ele saiu. O número do colega é do dono e do gerente — ou de todos, quando a oficina liga o mural."
                    />
                )
            ) : (
                <NiveisClientePanel podeEditar={podeEditar} podeMarcarNaMao={podeMarcarNaMao} />
            )}
        </div>
    );
}
