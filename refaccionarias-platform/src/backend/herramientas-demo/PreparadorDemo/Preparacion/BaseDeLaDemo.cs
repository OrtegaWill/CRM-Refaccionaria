using MySqlConnector;

namespace Plataforma.Herramientas.PreparadorDemo.Preparacion;

/// <summary>A quién se le asigna contraseña: la organización y la empresa de la sucursal del manifiesto, y el usuario.</summary>
public sealed record UsuarioPorPreparar(UsuarioDelManifiesto Usuario, Guid OrganizacionId, Guid EmpresaId, Guid UsuarioId);

/// <summary>
/// Comprueba que el manifiesto coincide con la base antes de cambiar nada (SPEC-DEMO-001 §6.4 punto 1). Solo lecturas (SELECT), como las del
/// generador; los cambios van por el caso de uso <c>RestablecerContrasena</c> (R1 b).
/// </summary>
public static class BaseDeLaDemo
{
    /// <summary>Los usuarios activos del manifiesto, con sus identificadores; o el motivo por el que el manifiesto no coincide con la base.</summary>
    public static async Task<(IReadOnlyList<UsuarioPorPreparar>? Usuarios, string? Discrepancia)> CotejarAsync(string cadena, ManifiestoDeLaDemo manifiesto, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(manifiesto);
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync(cancelacion);

        // IT-588 (DEC-270): la base es de demostración por su marca tipo=demo (DEC-257/258), no por «DEMO» en los nombres.
        await using (var marca = new MySqlCommand("SELECT valor FROM core_instalacion_marca WHERE clave = 'tipo'", conexion))
        {
            if (await marca.ExecuteScalarAsync(cancelacion) as string != "demo")
            {
                return (null, "La base no está marcada como demostración (tipo=demo).");
            }
        }

        Guid organizacionId, empresaId;
        await using (var comando = new MySqlCommand(
            "SELECT BIN_TO_UUID(o.id), BIN_TO_UUID(e.id) FROM core_organizacion o JOIN core_empresa e ON e.organizacion_id = o.id JOIN core_sucursal s ON s.empresa_id = e.id "
            + "WHERE o.nombre = @organizacion AND s.codigo = @codigo AND s.nombre = @sucursal",
            conexion))
        {
            comando.Parameters.AddWithValue("@organizacion", manifiesto.Organizacion);
            comando.Parameters.AddWithValue("@codigo", manifiesto.CodigoDeSucursal);
            comando.Parameters.AddWithValue("@sucursal", manifiesto.NombreDeSucursal);
            await using var lector = await comando.ExecuteReaderAsync(cancelacion);
            if (!await lector.ReadAsync(cancelacion))
            {
                return (null, "La organización o la sucursal del manifiesto no están en la base.");
            }

            organizacionId = Guid.Parse(lector.GetString(0));
            empresaId = Guid.Parse(lector.GetString(1));
            if (await lector.ReadAsync(cancelacion))
            {
                return (null, "La sucursal del manifiesto aparece más de una vez en la base.");
            }
        }

        var usuarios = new List<UsuarioPorPreparar>();
        foreach (var usuario in manifiesto.Usuarios.Where(u => u.Activo))
        {
            await using var comando = new MySqlCommand(
                "SELECT BIN_TO_UUID(id), estado FROM core_usuario WHERE organizacion_id = UUID_TO_BIN(@organizacion) AND nombre_acceso = @nombre", conexion);
            comando.Parameters.AddWithValue("@organizacion", organizacionId.ToString());
            comando.Parameters.AddWithValue("@nombre", usuario.NombreAcceso);
            await using var lector = await comando.ExecuteReaderAsync(cancelacion);
            if (!await lector.ReadAsync(cancelacion) || lector.GetString(1) != "activo")
            {
                return (null, $"El usuario {usuario.NombreAcceso} del manifiesto no está activo en la base.");
            }

            usuarios.Add(new UsuarioPorPreparar(usuario, organizacionId, empresaId, Guid.Parse(lector.GetString(0))));
        }

        return (usuarios, null);
    }
}
