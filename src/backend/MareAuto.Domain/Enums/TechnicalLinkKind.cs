namespace MareAuto.Domain.Enums;

/// <summary>
/// O que o link aponta (API §26). A lista é fechada e curta de propósito: é um seletor de uma linha
/// no celular, e cada opção precisa ser reconhecível por quem está na baia com a mão suja.
///
/// Os nomes aqui são C# (<c>VistaExplodida</c>); o CONTRATO da API usa snake_case
/// (<c>vista_explodida</c>), e a conversão mora num lugar só, em
/// <c>MareAuto.API.Endpoints.Tecnico.TiposDeLink</c>. A coluna do banco guarda o nome C#, como toda
/// outra coluna de enum do sistema (CONTEXTO §4.2) — a tradução é da borda HTTP, não do banco.
///
/// <see cref="ProcedimentoProprio"/> é o único que a oficina de fato PRODUZ (o jeito da casa de
/// trocar a correia daquele motor, a foto da página do manual que alguém anotou à mão). Com o tempo
/// é o que vira o acervo que nenhum fornecedor vende.
/// </summary>
public enum TechnicalLinkKind
{
    /// <summary>Manual de serviço ou do proprietário.</summary>
    Manual,

    /// <summary>Diagrama / esquema elétrico. É imagem, e é o mais procurado.</summary>
    Diagrama,

    /// <summary>Vista explodida de peça (catálogo da montadora).</summary>
    VistaExplodida,

    /// <summary>Tabela de torque.</summary>
    Torque,

    /// <summary>Boletim técnico / recall / nota da montadora.</summary>
    Boletim,

    /// <summary>Procedimento próprio da oficina — o acervo da casa.</summary>
    ProcedimentoProprio,

    /// <summary>Vídeo do procedimento.</summary>
    Video,

    /// <summary>Qualquer outra coisa útil que não cabe acima.</summary>
    Outro,
}
