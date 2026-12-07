using MareAuto.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace MareAuto.Infrastructure.Data;

/// <summary>
/// DbSet do módulo <c>tecnico</c> (biblioteca técnica, API §26). Partial: o <c>AppDbContext.cs</c> é
/// da fundação e não é editado por módulo nenhum (CONTEXTO §4.2).
///
/// Uma tabela só, e de propósito: o módulo não hospeda arquivo, não guarda conteúdo e não tem
/// configuração por tenant — só o endereço do que a oficina achou.
/// </summary>
public partial class AppDbContext
{
    public DbSet<TechnicalLink> TechnicalLinks => Set<TechnicalLink>();
}
