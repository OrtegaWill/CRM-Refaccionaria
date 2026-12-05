using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>
/// <see cref="IProcesosAbiertos"/> de INV (SPEC-CORE-002 §6.4, BR-CORE-008; arquitectura-modular §6; IT-224, CM-1): con traspasos, conteos, reservas, ajustes o negativos abiertos INV no se deshabilita (DEC-212, N-08).
/// Un traspaso está abierto mientras no llegue a un estado final (<c>rechazado</c> o <c>cerrado</c>; procesos-inventario §4); un conteo, mientras no se autorice o cancele; una reserva,
/// mientras siga <c>activa</c>; un ajuste (también el de un traspaso cerrado con
/// diferencia), mientras siga <c>solicitado</c>; una existencia negativa, mientras siga <c>pendiente</c> de regularizar. Deshabilitar es de la empresa: se cuentan todas sus sucursales. Solo lectura.
/// </summary>
public sealed class ProcesosDeInventariosAbiertos(ComandosSql sql) : IProcesosAbiertos
{
    public string Modulo => DeclaracionInventarios.Codigo;

    public async Task<IReadOnlyList<string>> DescribirAsync(Guid empresaId, CancellationToken cancelacion)
    {
        var abiertos = new List<string>();
        await AgregarAsync(
            "SELECT COUNT(*) FROM inv_traspaso WHERE empresa_id = @e AND estado IN ('solicitado', 'autorizado', 'enviado', 'recibido_parcial', 'recibido')",
            "traspaso(s) de inventario sin cerrar.");
        await AgregarAsync("SELECT COUNT(*) FROM inv_conteo WHERE empresa_id = @e AND estado IN ('abierto', 'cerrado')", "conteo(s) de inventario sin autorizar ni cancelar.");
        await AgregarAsync("SELECT COUNT(*) FROM inv_reserva WHERE empresa_id = @e AND estado = 'activa'", "reserva(s) de inventario activa(s).");
        await AgregarAsync("SELECT COUNT(*) FROM inv_ajuste WHERE empresa_id = @e AND estado = 'solicitado'", "ajuste(s) de inventario sin autorizar ni rechazar.");
        await AgregarAsync("SELECT COUNT(*) FROM inv_negativo_pendiente WHERE empresa_id = @e AND estado = 'pendiente'", "existencia(s) negativa(s) pendiente(s) de regularizar.");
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
