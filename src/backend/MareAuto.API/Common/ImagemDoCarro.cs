using MareAuto.Domain.Abstractions;
using MareAuto.Domain.Entities;

namespace MareAuto.API.Common;

/// <summary>
/// A URL da foto REAL do carro (VEI-09), <b>assinada</b>.
///
/// Por que não dá para montar <c>/api/arquivos/{chave}</c> e pronto: <c>GET /api/arquivos</c>
/// autoriza por token assinado na query OU por usuário autenticado do mesmo tenant — e um
/// <c>&lt;img src&gt;</c> não manda <c>Authorization</c>. A sessão desta aplicação é JWT em
/// memória, não cookie, então a imagem sai da página como requisição ANÔNIMA e volta 404. Só
/// se descobre isso abrindo a tela: a API responde certo, o DTO vem certo, e o navegador mostra
/// a silhueta do fallback como se não houvesse foto.
///
/// Por isso toda URL de foto de carro passa por aqui, e por isso o mapeador recebe
/// <see cref="IFileStorage"/> em vez de uma propriedade calculada na entidade: propriedade não
/// tem como assinar, e uma que devolvesse a URL crua seria uma armadilha — compila, parece certa
/// e quebra só no olho de quem abre a tela.
///
/// A página PÚBLICA não usa isto: lá a foto sai por <c>/api/public/os/{token}/anexos/{id}</c>,
/// que já é a rota por token do próprio link do cliente.
/// </summary>
public static class ImagemDoCarro
{
    /// <summary>A foto do carro assinada, ou <c>null</c> quando só existe a imagem do modelo.</summary>
    public static string? Url(IFileStorage storage, Vehicle? v) =>
        string.IsNullOrEmpty(v?.PhotoStorageKey) ? null : storage.GetUrl(v.PhotoStorageKey);

    /// <summary>Mesma assinatura para uma chave solta (as fotos da galeria da ficha).</summary>
    public static string Url(IFileStorage storage, string chave) => storage.GetUrl(chave);
}
