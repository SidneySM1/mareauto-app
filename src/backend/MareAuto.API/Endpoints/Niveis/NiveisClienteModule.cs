using MareAuto.Domain.Abstractions;
using MareAuto.Infrastructure.Services.Niveis;
using MareAuto.Infrastructure.Services.Niveis.Jobs;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace MareAuto.API.Endpoints.Niveis;

/// <summary>
/// Registro de DI do LADO CLIENTE do módulo <c>niveis</c> (PLANO §3: cada módulo expõe
/// <c>Add&lt;Modulo&gt;()</c>; o integrador chama em <c>Program.cs</c>).
///
/// Tudo com escopo: nada de singleton resolvendo <c>AppDbContext</c>, que compila e explode na
/// primeira chamada (armadilha paga na Onda 1).
///
/// <b>O <see cref="ITierReader"/> entra com <c>TryAddScoped</c> e a implementação REAL vence.</b>
/// A fundação registra a neutra (<see cref="TierReaderNeutro"/>) para o sistema funcionar com o
/// módulo desligado; esta linha troca pela real quando o módulo está no ar. Como é <c>TryAdd</c>, a
/// ORDEM em <c>Program.cs</c> decide: <c>AddNiveisCliente()</c> tem de vir ANTES do registro da
/// neutra, ou a neutra fica e nenhuma tela mostra selo — e o sintoma seria "o módulo não faz nada",
/// sem erro nenhum. Se a fundação já registrar a neutra antes, use
/// <c>services.Replace(ServiceDescriptor.Scoped&lt;ITierReader, TierReader&gt;())</c>.
///
/// <b>Não há worker próprio</b>: o <see cref="NiveisClienteJob"/> é um <see cref="IScheduledJob"/>, e
/// quem executa é o <c>SchedulerWorker</c> da fundação.
///
/// <b>Não há hook de seed aqui</b>: <c>SeedData*.cs</c> é de outro dono. O serviço faz
/// "pega-ou-cria" da escada e da marca Cliente+ (como <c>PublicBookingSettingsService</c>), então o
/// módulo funciona sem seed; o que o seed de demonstração precisa está no relatório de entrega.
///
/// As rotas não precisam de nada aqui: o <c>MapeamentoDeModulos</c> da fundação varre o assembly e
/// mapeia todo <c>IEndpointModule</c>.
/// </summary>
public static class NiveisClienteModule
{
    public static IServiceCollection AddNiveisCliente(this IServiceCollection services)
    {
        services.AddScoped<CalculadoraDeMetricas>();
        services.AddScoped<INiveisClienteService, NiveisClienteService>();

        // A porta de leitura que orcamento, agenda, radar, garantia, clientes, os e busca consomem.
        //
        // `Replace`, e NÃO `TryAdd`: com `TryAdd` a porta REAL só vencia se este `Add` rodasse antes
        // de qualquer `AddNiveisClienteNeutro()`. No `Program.cs` ele roda DEPOIS dos consumidores
        // (linha 123, contra 93–114), então bastaria um módulo registrar a neutra no próprio
        // `Add<Modulo>()` — que é o que o resumo desta classe sugere fazer — para o lado cliente
        // inteiro (selo, desconto, prioridade na agenda, peso no Radar) desligar **sem erro, sem log
        // e sem nenhum teste falhando**. `Replace` não depende de ordem, que é a única garantia que
        // sobrevive a alguém mexer no `Program.cs` daqui a seis meses.
        services.Replace(ServiceDescriptor.Scoped<ITierReader, TierReader>());

        // Recálculo diário às 02:00 do fuso da oficina (NIVEIS §4).
        services.AddScoped<IScheduledJob, NiveisClienteJob>();

        return services;
    }

    /// <summary>
    /// Só a porta NEUTRA, para a fundação registrar quando o módulo <c>niveis</c> não é ligado neste
    /// processo (NIVEIS §4). Com <c>TryAddScoped</c> também, para a ordem em <c>Program.cs</c> não
    /// virar armadilha: quem chamar <see cref="AddNiveisCliente"/> antes mantém a real.
    ///
    /// Chamar as duas é seguro e é o uso esperado — <see cref="AddNiveisCliente"/> primeiro.
    /// </summary>
    public static IServiceCollection AddNiveisClienteNeutro(this IServiceCollection services)
    {
        services.TryAddScoped<ITierReader, TierReaderNeutro>();
        return services;
    }
}
