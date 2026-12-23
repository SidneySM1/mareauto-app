using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MareAuto.Infrastructure.Data.Migrations
{
    /// <summary>
    /// AS 20 CATEGORIAS DE DESPESA NAS OFICINAS QUE JA EXISTEM (FIN-05a).
    ///
    /// <para>
    /// O hook <c>PorTenant</c> semeia as categorias quando uma oficina NASCE, e a reexecucao para
    /// as que ja existiam vive dentro de <c>SeedDemoAsync</c> - que so roda com
    /// <c>Seed:Demo=true</c>. Desde 22/12/2026 essa chave e <c>false</c> em producao, de proposito
    /// (o seed de demonstracao tinha acabado de criar 91 OS fantasmas numa oficina em operacao).
    /// </para>
    ///
    /// <para>
    /// Sem esta migration, a oficina do Rubens subiria com as tabelas de contas a pagar vazias de
    /// categoria: a gaveta "Nova conta" abriria sem nada para escolher e as contas automaticas nao
    /// nasceriam - <b>caladas</b>, porque o codigo cai fora quando nao acha a categoria. Tela que
    /// promete e nao entrega.
    /// </para>
    ///
    /// <para>
    /// E IDEMPOTENTE pelo <c>WHERE NOT EXISTS</c> por <c>(tenant, code)</c>: repetir nao duplica
    /// nem sobrescreve nome que a oficina editou. Os 20 valores abaixo foram GERADOS da mesma
    /// lista de <c>ExpenseCategorySeedDefaults</c>, para as duas nunca divergirem.
    /// </para>
    /// </summary>
    public partial class CategoriasNasOficinasQueJaExistem : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(@"
INSERT INTO auto.expense_categories (id, tenant_id, code, name, kind, is_system_default, is_active, sort_order, created_at)
SELECT gen_random_uuid(), t.id, p.code, p.name, p.kind, true, true, p.sort_order, now()
  FROM auto.tenants t
 CROSS JOIN (VALUES
      ('Parts', 'Peças e insumos', 'Variable', 10),
      ('ThirdParty', 'Serviços terceirizados', 'Variable', 20),
      ('Consumables', 'Materiais de consumo', 'Variable', 30),
      ('Rent', 'Aluguel', 'Fixed', 40),
      ('Electricity', 'Energia elétrica', 'Variable', 50),
      ('WaterSewage', 'Água e esgoto', 'Variable', 60),
      ('Internet', 'Internet e telefone', 'Fixed', 70),
      ('Payroll', 'Salários e pró-labore', 'People', 80),
      ('PayrollCharges', 'Encargos, FGTS e INSS', 'People', 90),
      ('Commissions', 'Comissões da equipe', 'People', 100),
      ('Taxes', 'Impostos e Simples', 'Taxes', 110),
      ('Accounting', 'Contador', 'Fixed', 120),
      ('CardFees', 'Taxas de maquininha e banco', 'Variable', 130),
      ('Tools', 'Ferramentas e equipamentos', 'Variable', 140),
      ('FacilityMaintenance', 'Manutenção predial', 'Variable', 150),
      ('Software', 'Sistemas e assinaturas', 'Fixed', 160),
      ('Insurance', 'Seguros', 'Fixed', 170),
      ('Marketing', 'Marketing e divulgação', 'Variable', 180),
      ('WasteDisposal', 'Descarte de resíduos', 'Variable', 190),
      ('Other', 'Outras despesas', 'Variable', 200)
 ) AS p(code, name, kind, sort_order)
 WHERE NOT EXISTS (
     SELECT 1 FROM auto.expense_categories c
      WHERE c.tenant_id = t.id AND c.code = p.code
 );
");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // So o que ESTA migration pos, e so o que ninguem usou: categoria em uso e barrada pela
            // chave estrangeira `Restrict` de `payables`, que e o certo - desfazer nao pode levar
            // junto a classificacao de uma conta que alguem lancou.
            migrationBuilder.Sql(@"
DELETE FROM auto.expense_categories
 WHERE is_system_default = true
   AND NOT EXISTS (SELECT 1 FROM auto.payables p WHERE p.expense_category_id = expense_categories.id)
   AND NOT EXISTS (SELECT 1 FROM auto.payable_schedules s WHERE s.expense_category_id = expense_categories.id);
");
        }
    }
}
