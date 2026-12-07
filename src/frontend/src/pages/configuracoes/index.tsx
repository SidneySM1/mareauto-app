// /configuracoes — a tela de Configurações (TELAS §3.29; CFG-01). Dono e Gerente; a aba Módulos só
// o Dono.
//
// Oito abas, um registro. Tudo o que as cinco primeiras abas mostram vem de UMA chamada
// (`GET /api/configuracoes`), e cada `PUT` devolve o estado novo inteiro — então salvar uma aba
// atualiza as outras sem segunda requisição.
//
// A CHAVE DO CACHE É A DA FUNDAÇÃO (`settingsQueryKey` = ["configuracoes", tenantId]): o
// `useSettings` do app inteiro lê a mesma resposta, e `setQueryData` depois de salvar faz o menu, o
// Radar e os campos escondidos reagirem na hora — sem recarregar a página.
//
// A aba vive na URL (`?aba=modulos`) para o deep link de `plan-table.tsx`
// (`/configuracoes?aba=manutencao`) e do alerta de regra do Radar cair na aba certa.
import { useCallback, useState } from "react";
import { useMutation, useQuery, useQueryClient } from "@tanstack/react-query";
import { useSearchParams } from "react-router";
import { ButtonTab, ButtonTabs } from "@/components/application/tabs/button-tabs";
import { LinkPublicoAtalho } from "@/components/features/agenda/link-publico-panel";
import { AbaIndisponivel } from "@/components/features/configuracoes/aba-indisponivel";
import { BaiasEHorariosPanel } from "@/components/features/configuracoes/baias-horarios-panel";
import { ChecklistsPanel } from "@/components/features/configuracoes/checklists-panel";
import { ChipsQueixaEditor } from "@/components/features/configuracoes/chips-queixa-editor";
import { ModulosPanel } from "@/components/features/configuracoes/modulos-panel";
import { OficinaForm } from "@/components/features/configuracoes/oficina-form";
import { ParametrosForm } from "@/components/features/configuracoes/parametros-form";
import { TermosEditor } from "@/components/features/configuracoes/termos-editor";
import { MaintenanceTypesPanel } from "@/components/features/manutencao/maintenance-types-panel";
import { ErrorState } from "@/components/shared/error-state";
import { SkeletonList } from "@/components/shared/skeleton-list";
import { errorMessage } from "@/lib/api";
import {
    type ChipsBody,
    type ConfiguracoesCompletas,
    type ModulosBody,
    type OficinaBody,
    type ParametrosBody,
    type SalvoResposta,
    type TermosBody,
    configuracoesApi,
    configuracoesKeys,
} from "@/lib/api/configuracoes";
import { useAuth } from "@/lib/auth";
import { type AbaDeConfiguracoes, CFG_ABAS } from "@/lib/labels/configuracoes";
import { notify } from "@/lib/notify";
import { NiveisAtalho } from "@/pages/niveis/routes";

/** Qual aba cada permissão exige. "modulos" é a única fora de `configuracoes.editar`. */
function abaPermitida(aba: AbaDeConfiguracoes, podeModulos: boolean) {
    return aba !== "modulos" || podeModulos;
}

export default function ConfiguracoesPage() {
    const { tenant, can } = useAuth();
    const tenantId = tenant?.id ?? null;
    const queryClient = useQueryClient();
    const [searchParams, setSearchParams] = useSearchParams();

    const podeEditar = can("configuracoes.editar");
    const podeModulos = can("configuracoes.modulos");

    const pedida = searchParams.get("aba");
    const aba: AbaDeConfiguracoes = CFG_ABAS.some((a) => a.id === pedida) ? (pedida as AbaDeConfiguracoes) : "oficina";

    /** Avisos e erro da última gravação, por aba (um erro na aba Módulos não polui a aba Termos). */
    const [avisos, setAvisos] = useState<string[]>([]);
    const [erro, setErro] = useState<unknown>(null);

    const consulta = useQuery<ConfiguracoesCompletas>({
        queryKey: configuracoesKeys.tudo(tenantId),
        queryFn: () => configuracoesApi.obter(),
        enabled: !!tenantId,
    });

    const trocarAba = useCallback(
        (proxima: string) => {
            setAvisos([]);
            setErro(null);
            setSearchParams({ aba: proxima }, { replace: true });
        },
        [setSearchParams],
    );

    /** Toda gravação segue o mesmo caminho: cache atualizado com a resposta + avisos na tela. */
    const aplicar = useCallback(
        (resposta: SalvoResposta, titulo: string) => {
            queryClient.setQueryData(configuracoesKeys.tudo(tenantId), resposta.configuracoes);
            setAvisos(resposta.avisos);
            setErro(null);
            notify.success(titulo, resposta.avisos[0]);
        },
        [queryClient, tenantId],
    );

    const aoFalhar = useCallback((titulo: string, e: unknown) => {
        setErro(e);
        notify.warning(titulo, errorMessage(e));
    }, []);

    const oficina = useMutation({
        mutationFn: (body: OficinaBody) => configuracoesApi.salvarOficina(body),
        onSuccess: (r) => aplicar(r, "Dados da oficina salvos"),
        onError: (e) => aoFalhar("Não deu para salvar", e),
    });

    const modulos = useMutation({
        mutationFn: (body: ModulosBody) => configuracoesApi.salvarModulos(body),
        onSuccess: (r) => aplicar(r, "Módulos atualizados"),
        onError: (e) => aoFalhar("Não deu para mudar os módulos", e),
    });

    const parametros = useMutation({
        mutationFn: (body: ParametrosBody) => configuracoesApi.salvarParametros(body),
        onSuccess: (r) => aplicar(r, "Parâmetros salvos"),
        onError: (e) => aoFalhar("Confira os campos", e),
    });

    const termos = useMutation({
        mutationFn: (body: TermosBody) => configuracoesApi.salvarTermos(body),
        onSuccess: (r) => aplicar(r, "Termos salvos"),
        onError: (e) => aoFalhar("Não deu para salvar os termos", e),
    });

    const chips = useMutation({
        mutationFn: (body: ChipsBody) => configuracoesApi.salvarChips(body),
        onSuccess: (r) => aplicar(r, "Chips de queixa salvos"),
        onError: (e) => aoFalhar("Não deu para salvar os chips", e),
    });

    const dados = consulta.data;

    return (
        <div className="flex flex-col gap-6 px-4 py-6 lg:px-8">
            <header className="flex flex-col gap-1">
                <h1 className="text-display-xs font-semibold text-primary">Configurações</h1>
                <p className="text-md text-tertiary">
                    Dados da oficina, módulos que ela usa, regras de atendimento, termos, baias, checklists e intervalos de manutenção.
                </p>
            </header>

            {/* 390 px: as abas rolam na horizontal; o `ButtonTabs` já faz isso. */}
            <ButtonTabs aria-label="Abas das configurações" selectedKey={aba} onSelectionChange={trocarAba} className="max-w-full">
                {CFG_ABAS.map((item) => (
                    <ButtonTab key={item.id} id={item.id} isDisabled={!abaPermitida(item.id, podeModulos)}>
                        {item.label}
                    </ButtonTab>
                ))}
            </ButtonTabs>

            {consulta.isLoading && <SkeletonList count={3} variant="row" />}

            {consulta.isError && <ErrorState error={consulta.error} onRetry={() => consulta.refetch()} isRetrying={consulta.isFetching} />}

            {dados && (
                <>
                    {aba === "oficina" && (
                        <OficinaForm
                            dados={dados}
                            podeEditar={podeEditar}
                            salvando={oficina.isPending}
                            avisos={avisos}
                            onSalvar={(body) => oficina.mutate(body)}
                        />
                    )}

                    {aba === "modulos" &&
                        (podeModulos ? (
                            <div className="flex flex-col gap-4">
                                <ModulosPanel
                                    dados={dados}
                                    podeEditar={dados.permissoes.modulos}
                                    salvando={modulos.isPending}
                                    avisos={avisos}
                                    erro={erro}
                                    onSalvar={(body) => modulos.mutate(body)}
                                />
                                {/* Ligar o módulo e não ter onde configurar a régua é meio caminho: o
                                    atalho aparece aqui, logo abaixo do toggle que acabou de ser ligado.
                                    A tela é do módulo `niveis`; daqui sai só o atalho. */}
                                {dados.modulos.niveis && (
                                    <section className="flex flex-col items-start gap-3 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary lg:p-5">
                                        <div className="flex flex-col gap-1">
                                            <h3 className="text-md font-semibold text-primary">Níveis e Cliente+</h3>
                                            <p className="text-sm text-tertiary">
                                                A régua do cliente e da equipe: quais degraus existem, a condição de cada um e a marca Cliente+.
                                            </p>
                                        </div>
                                        <NiveisAtalho />
                                    </section>
                                )}
                            </div>
                        ) : (
                            <ErrorState
                                title="Só o dono mexe nos módulos"
                                description="Ligar e desligar módulos muda o sistema para toda a equipe, então a ação é do dono da oficina."
                            />
                        ))}

                    {aba === "parametros" && (
                        <ParametrosForm
                            dados={dados}
                            podeEditar={podeEditar}
                            salvando={parametros.isPending}
                            avisos={avisos}
                            erro={erro}
                            onSalvar={(body) => parametros.mutate(body)}
                        />
                    )}

                    {aba === "termos" && (
                        <TermosEditor
                            dados={dados}
                            podeEditar={podeEditar}
                            salvando={termos.isPending}
                            avisos={avisos}
                            erro={erro}
                            onSalvar={(body) => termos.mutate(body)}
                        />
                    )}

                    {aba === "chips" && (
                        <ChipsQueixaEditor
                            dados={dados}
                            podeEditar={podeEditar}
                            salvando={chips.isPending}
                            avisos={avisos}
                            erro={erro}
                            onSalvar={(body) => chips.mutate(body)}
                        />
                    )}

                    {aba === "agenda" &&
                        (dados.disponibilidade.baias ? (
                            <div className="flex flex-col gap-4">
                                <BaiasEHorariosPanel podeEditar={podeEditar} />
                                {/* O link público (AGE-06) é configuração de agenda e a rota vive sob
                                    /configuracoes — quem abre esta aba procura por ele aqui. A tela é
                                    do módulo `agenda`; daqui sai só o atalho. */}
                                {podeEditar && (
                                    <section className="flex flex-col items-start gap-3 rounded-xl bg-primary p-4 shadow-xs ring-1 ring-secondary lg:p-5">
                                        <div className="flex flex-col gap-1">
                                            <h3 className="text-md font-semibold text-primary">Link de agendamento</h3>
                                            <p className="text-sm text-tertiary">
                                                O link que você divulga para o cliente marcar horário sozinho, sem precisar falar com a recepção.
                                            </p>
                                        </div>
                                        <LinkPublicoAtalho />
                                    </section>
                                )}
                            </div>
                        ) : (
                            <AbaIndisponivel aba="agenda" />
                        ))}

                    {aba === "checklists" &&
                        (dados.disponibilidade.checklists ? <ChecklistsPanel podeEditar={podeEditar} /> : <AbaIndisponivel aba="checklists" />)}

                    {/* Aba Manutenção: o painel é do módulo `manutencao` (PLANO §3.10) e fala com
                        `/api/manutencao/tipos`. Esta tela só o hospeda. */}
                    {aba === "manutencao" && (dados.disponibilidade.manutencao ? <MaintenanceTypesPanel /> : <AbaIndisponivel aba="manutencao" />)}
                </>
            )}
        </div>
    );
}
