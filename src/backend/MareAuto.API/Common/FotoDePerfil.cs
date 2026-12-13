using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;
using MareAuto.Infrastructure.Services.Storage;

namespace MareAuto.API.Common;

/// <summary>
/// A URL da foto de perfil de quem trabalha na oficina, <b>assinada na leitura</b> — o irmão de
/// <see cref="ImagemDoCarro"/> para <c>AppUser.AvatarUrl</c>.
///
/// <para>
/// Por que não dá para devolver o que está no banco: o banco guarda a CHAVE
/// (<see cref="EnderecoDeArquivo"/>), e chave crua num <c>&lt;img src&gt;</c> volta 404. Por que
/// não dá para devolver a rota estável do sistema: <c>usuarios</c> e <c>uploads</c> NÃO são escopos
/// públicos no catálogo (<see cref="EscoposDeArquivo"/>) — foto de pessoa não vira arquivo aberto a
/// quem souber a URL —, então a rota exige <c>Authorization</c>, e <c>&lt;img&gt;</c> não manda
/// cabeçalho nenhum. Sobra a URL assinada, emitida a cada leitura.
/// </para>
///
/// <para>
/// E por que ela NÃO pode ser gravada: gravada, ela vence na linha do banco e a foto desaparece
/// sozinha — o defeito que <see cref="EnderecoDeArquivo"/> documenta. Aqui ela nasce a cada
/// resposta, com a validade abaixo.
/// </para>
/// </summary>
public static class FotoDePerfil
{
    /// <summary>
    /// Sete dias, e não a hora padrão do provedor: a aba do app fica aberta o dia inteiro na
    /// oficina, e a lista da equipe é desenhada uma vez. Com uma hora, o avatar some da tela de
    /// quem não recarregou — sem erro, sem aviso, só o círculo com as iniciais no lugar. É a mesma
    /// validade que a capa da vitrine e a mídia que vai para o WhatsApp já usam.
    /// </summary>
    public static readonly TimeSpan Validade = TimeSpan.FromDays(7);

    /// <summary>A foto do usuário assinada, ou <c>null</c> quando ele não tem foto.</summary>
    public static string? Url(IFileStorage storage, AppUser? u) => Url(storage, u?.AvatarUrl);

    /// <summary>Mesma assinatura para o valor solto, que é como ele chega dos serviços de níveis.</summary>
    public static string? Url(IFileStorage storage, string? gravado) =>
        EnderecoDeArquivo.Assinada(storage, gravado, Validade);
}
