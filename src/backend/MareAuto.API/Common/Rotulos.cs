using MareAuto.Domain.Enums;

namespace MareAuto.API.Common;

/// <summary>
/// Rótulos pt-BR do backend (CONTEXTO §6; DOMINIO §7) — fonte única do lado do servidor, espelhada
/// em <c>src/lib/labels.ts</c>. Partial: cada módulo acrescenta os seus em <c>Rotulos.&lt;Modulo&gt;.cs</c>.
/// Aqui ficam status da OS, papéis e módulos, que a fundação já precisa (login, /me, menus).
/// </summary>
public static partial class Rotulos
{
    public static string Status(ServiceOrderStatus status) => status switch
    {
        ServiceOrderStatus.Contact => "Contato",
        ServiceOrderStatus.Scheduled => "Agendado",
        ServiceOrderStatus.CheckedIn => "Recebido",
        ServiceOrderStatus.Diagnosing => "Em diagnóstico",
        ServiceOrderStatus.QuoteSent => "Orçamento enviado",
        ServiceOrderStatus.Approved => "Aprovado",
        ServiceOrderStatus.InProgress => "Em execução",
        ServiceOrderStatus.WaitingParts => "Aguardando peças",
        ServiceOrderStatus.Ready => "Pronto",
        ServiceOrderStatus.Delivered => "Entregue",
        ServiceOrderStatus.Cancelled => "Cancelado",
        _ => status.ToString(),
    };

    public static string Papel(UserRole papel) => papel switch
    {
        UserRole.Owner => "Dono",
        UserRole.Manager => "Gerente",
        UserRole.Receptionist => "Recepção",
        UserRole.Sales => "Comercial",
        UserRole.Mechanic => "Mecânico",
        UserRole.MechanicAssistant => "Auxiliar",
        UserRole.Finance => "Financeiro",
        UserRole.Stock => "Estoquista",
        _ => papel.ToString(),
    };

    /// <summary>
    /// O papel como a EQUIPE lê: <c>"Dono · Mecânico"</c> quando a pessoa também atende no pátio.
    ///
    /// <para>
    /// É rótulo INTERNO. O cliente não vê cargo em lugar nenhum — conferido em 21/12/2026 nas três
    /// telas públicas (acompanhamento, orçamento, pesquisa), no termo de entrega e nos 27 modelos
    /// de mensagem ao cliente: nenhum cita <c>{{mecanico.nome}}</c> nem papel. A trava está em
    /// <c>CargoVisivelAoClienteTests</c>, para continuar assim.
    /// </para>
    ///
    /// <para>
    /// O separador é "·" e não "/": "Dono/Mecânico" se lê como um cargo só, inventado. O ponto
    /// médio diz que são duas coisas verdadeiras ao mesmo tempo — que é o caso do sócio que põe a
    /// mão no carro.
    /// </para>
    /// </summary>
    public static string PapelCompleto(UserRole papel, bool atendeNoPatio) =>
        atendeNoPatio && UserRoles.AceitaAtenderNoPatio(papel)
            ? $"{Papel(papel)} · {Papel(UserRole.Mechanic)}"
            : Papel(papel);

    public static string Papel(string? papel) =>
        UserRoles.TryParse(papel, out var p) ? Papel(p) : papel ?? string.Empty;

    /// <summary>Nome do módulo pela chave de REQUISITOS §1 (<c>os</c> → "Ordens de serviço").</summary>
    public static string Modulo(string chave) => chave switch
    {
        "fundacao" => "Fundação",
        "equipe" => "Equipe",
        "clientes" => "Clientes",
        "veiculos" => "Veículos",
        "catalogo" => "Catálogo",
        "os" => "Ordens de serviço",
        "orcamento" => "Orçamento",
        "execucao" => "Pátio",
        "agenda" => "Agenda",
        "manutencao" => "Manutenção preventiva",
        "garantia" => "Garantias",
        "lembretes" => "Lembretes",
        "radar" => "Radar",
        "mensagens" => "Mensagens",
        "integracoes" => "Integrações",
        "estoque" => "Estoque",
        "financeiro" => "Financeiro",
        "comissao" => "Comissão",
        "pesquisa" => "Satisfação",
        "relatorios" => "Relatórios",
        "busca" => "Busca",
        "configuracoes" => "Configurações",
        "auditoria" => "Auditoria",
        "filiais" => "Filiais",
        _ => chave,
    };
}
