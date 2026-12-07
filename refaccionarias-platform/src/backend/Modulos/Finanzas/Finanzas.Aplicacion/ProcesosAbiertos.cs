using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

/// <summary>
/// <see cref="IProcesosAbiertos"/> de FIN (SPEC-CORE-002 §6.4, BR-CORE-008; arquitectura-modular §6; IT-224, CM-1): con documentos por cobrar o por pagar con saldo, o saldos a favor (de clientes o de proveedores) con saldo, FIN no se
/// deshabilita (SPEC-FIN-002 §12 T7, IT-407). Deshabilitar es de la empresa: se cuentan todas sus sucursales. Solo lectura.
/// </summary>
public sealed class ProcesosDeFinanzasAbiertos(ComandosSql sql) : IProcesosAbiertos
{
    public string Modulo => DeclaracionFinanzas.Codigo;

    public async Task<IReadOnlyList<string>> DescribirAsync(Guid empresaId, CancellationToken cancelacion)
    {
        var abiertos = new List<string>();
        await AgregarAsync("SELECT COUNT(*) FROM fin_documento_cobrar WHERE empresa_id = @e AND estado <> 'cancelado' AND saldo > 0", "documento(s) por cobrar con saldo.");
        await AgregarAsync("SELECT COUNT(*) FROM fin_saldo_favor WHERE empresa_id = @e AND saldo > 0", "saldo(s) a favor de clientes sin usar.");
        await AgregarAsync("SELECT COUNT(*) FROM fin_documento_pagar WHERE empresa_id = @e AND estado = 'abierto' AND saldo > 0", "documento(s) por pagar con saldo.");
        await AgregarAsync("SELECT COUNT(*) FROM fin_saldo_favor_proveedor WHERE empresa_id = @e AND estado = 'vigente' AND saldo > 0", "saldo(s) a favor de proveedores sin usar.");
        return abiertos;

        async Task AgregarAsync(string consulta, string descripcion)
        {
            var cuantos = await sql.ContarAsync(consulta, cancelacion, ("@e", empresaId));
            if (cuantos > 0)
            {
                abiertos.Add($"{cuantos} {descripcion}");
            }
        }
    }
}
