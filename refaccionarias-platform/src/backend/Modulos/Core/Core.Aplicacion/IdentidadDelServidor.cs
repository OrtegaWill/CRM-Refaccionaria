using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Core.Aplicacion;

/// <summary>
/// Lee y fija la identidad de la base local (SPEC-SYN-002 §7.1, enmienda E-1, DEC-293). La sucursal propia es la clave <c>sucursal_local</c> de
/// <c>core_instalacion_marca</c> (tabla global de la base). Respaldo para bases ya instaladas sin clave: si hay exactamente una organización, una empresa
/// y una sucursal, esa; con hermanas y sin clave falla cerrado.
/// </summary>
public sealed class LectorDeIdentidadDelServidor(ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores) : IIdentidadDelServidor
{
    // La misma «entidad» instalación de la marca en la bitácora.
    private static readonly Guid EntidadInstalacion = new("00000000-0000-7000-8000-0000000000a1");

    public async Task<Resultado<IdentidadDelServidor?>> LeerAsync(CancellationToken cancelacion)
    {
        var organizaciones = await sql.ListarAsync("SELECT id FROM core_organizacion", l => l.GetGuid(0), cancelacion);
        if (await sql.EscalarAsync("SELECT valor FROM core_instalacion_marca WHERE clave = @c", cancelacion, ("@c", ValoresDeMarca.ClaveSucursalLocal)) is string clave)
        {
            if (!Guid.TryParse(clave, out var sucursalLocal))
            {
                return Resultado.Fallo<IdentidadDelServidor?>(NoEsUnica());
            }

            var filas = await sql.ListarAsync(
                "SELECT e.organizacion_id, s.empresa_id FROM core_sucursal s JOIN core_empresa e ON e.id = s.empresa_id WHERE s.id = @s",
                l => (Organizacion: l.GetGuid(0), Empresa: l.GetGuid(1)), cancelacion, ("@s", sucursalLocal));

            // Una sucursal «nueva» fija la clave al enlazarse y recibe su fila con la línea base: mientras no llega, solo se conoce su sucursal.
            return Resultado.Correcto<IdentidadDelServidor?>(
                filas.Count == 1
                    ? new IdentidadDelServidor(filas[0].Organizacion, filas[0].Empresa, sucursalLocal)
                    : new IdentidadDelServidor(null, null, sucursalLocal));
        }

        if (organizaciones.Count == 0)
        {
            return Resultado.Correcto<IdentidadDelServidor?>(null);
        }

        var empresas = await sql.ListarAsync("SELECT id FROM core_empresa", l => l.GetGuid(0), cancelacion);
        var sucursales = await sql.ListarAsync("SELECT id FROM core_sucursal", l => l.GetGuid(0), cancelacion);
        return organizaciones.Count != 1 || empresas.Count != 1 || sucursales.Count != 1
            ? Resultado.Fallo<IdentidadDelServidor?>(NoEsUnica())
            : Resultado.Correcto<IdentidadDelServidor?>(new IdentidadDelServidor(organizaciones[0], empresas[0], sucursales[0]));
    }

    public async Task<Resultado<bool>> FijarSucursalLocalAsync(Guid sucursalId, CancellationToken cancelacion)
    {
        var nueva = sucursalId.ToString();
        var actual = await sql.EscalarAsync(
            "SELECT valor FROM core_instalacion_marca WHERE clave = @c FOR UPDATE", cancelacion, ("@c", ValoresDeMarca.ClaveSucursalLocal)) as string;
        if (actual is not null)
        {
            return actual == nueva
                ? Resultado.Correcto(false)
                : Resultado.Fallo<bool>(new ErrorRegla(
                    CodigosDeIdentidad.SucursalLocalDistinta,
                    "Esta base ya tiene fijada otra sucursal como la suya; no se cambió nada (SPEC-SYN-002 §7.1, DEC-293)."));
        }

        var ahora = reloj.Ahora;
        _ = await sql.EjecutarAsync(
            "INSERT INTO core_instalacion_marca (clave, valor, version, actualizado_en) VALUES (@c, @v, 1, @a)", cancelacion,
            ("@c", ValoresDeMarca.ClaveSucursalLocal), ("@v", nueva), ("@a", ahora));
        _ = await sql.EjecutarAsync(
            "INSERT INTO core_bitacora (id, entidad, entidad_id, accion, valores_anteriores, valores_nuevos, correlacion, creado_en) "
            + "VALUES (@id, 'instalacion', @eid, 'marca_instalacion', NULL, CAST(@nue AS JSON), 'marca-instalacion', @a)", cancelacion,
            ("@id", identificadores.Nuevo()), ("@eid", EntidadInstalacion),
            ("@nue", JsonSerializer.Serialize(new Dictionary<string, string> { [ValoresDeMarca.ClaveSucursalLocal] = nueva })), ("@a", ahora));
        return Resultado.Correcto(true);
    }

    private static ErrorRegla NoEsUnica() => new(
        CodigosDeIdentidad.NoEsUnica,
        "Esta base tiene varias organizaciones, empresas o sucursales y no sabe cuál es la suya. Hoy no hay procedimiento para indicarlo: no se enlazó nada "
        + "(pendiente en docs/pendientes-por-construir.md; SPEC-SYN-002 §7.1).");
}
