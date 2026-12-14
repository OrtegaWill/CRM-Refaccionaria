using System.Text.Json;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>Usuarios con roles copiados de las semillas, motivos y series de CORE (SPEC-DEMO-001 §4).</summary>
public static class MaestrosDeCore
{
    /// <summary>Usuario, nombre, rol semilla que se copia y si queda desactivado (§4: 9 usuarios, uno desactivado; §2 bis: asesor, jefe de taller y dos mecánicos).</summary>
    private static readonly (string Acceso, string Nombre, string Rol, bool Desactivado)[] Usuarios =
    [
        ("demo.gerente", "demo.gerente", "Gerente de sucursal", false),
        ("demo.cajero1", "demo.cajero1", "Cajero", false),
        ("demo.cajero2", "demo.cajero2", "Cajero", false),
        ("demo.vendedor", "demo.vendedor", "Vendedor", false),
        ("demo.almacenista", "demo.almacenista", "Almacenista", false),
        ("demo.comprador", "demo.comprador", "Comprador", false),
        ("demo.administrativo", "demo.administrativo", "Administrativo", false),
        ("demo.asesor", "demo.asesor", "Asesor de servicio", false),
        ("demo.jefetaller", "demo.jefetaller", "Jefe de taller", false),
        ("demo.mecanico1", "demo.mecanico1", "Mecánico", false),
        ("demo.mecanico2", "demo.mecanico2", "Mecánico", false),
        ("demo.vendedor2", "demo.vendedor2", "Vendedor", true),
    ];

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        await CargarUsuariosAsync(c);
        await CargarMotivosAsync(c);
        await CargarParametrosBasicosAsync(c);
        c.Contar("core.series", (await Ayudas.ListarTodoAsync(c, "core.series", "/core/series")).Count);
        c.Contar("core.formas_pago", (await Ayudas.ListarTodoAsync(c, "core.formas_pago", "/core/catalogos/formas-pago")).Count);
    }

    private static async Task CargarUsuariosAsync(ContextoDeGeneracion c)
    {
        var roles = await Ayudas.ListarTodoAsync(c, "core.roles.listar", "/core/roles");
        var rolesPorNombre = Ayudas.PorPropiedad(roles.Where(r => r.TryGetProperty("esSemilla", out var s) && !s.GetBoolean()), "nombre");
        var semillas = Ayudas.PorPropiedad(roles.Where(r => r.TryGetProperty("esSemilla", out var s) && s.GetBoolean()), "nombre");
        var existentes = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "core.usuarios.listar", "/core/usuarios"), "nombreAcceso");

        foreach (var (acceso, _, rolSemilla, desactivado) in Usuarios)
        {
            if (!rolesPorNombre.TryGetValue(rolSemilla, out var rol))
            {
                var semilla = semillas[rolSemilla];
                var copia = await c.Api.EnviarAsync(HttpMethod.Post, "core.rol." + rolSemilla, $"/core/roles/{semilla.IdDe()}/copiar", new { nombre = rolSemilla }, c.Admin);
                rol = copia.Cuerpo!.Value;
                rolesPorNombre[rolSemilla] = rol;
                c.Contar("core.roles");
            }

            Guid id;
            var yaExistia = existentes.TryGetValue(acceso, out var existente);
            if (yaExistia)
            {
                id = existente.IdDe();
            }
            else
            {
                var alta = await c.Api.EnviarAsync(HttpMethod.Post, "core.usuario." + acceso, "/core/usuarios", new { nombreAcceso = acceso, nombre = DatosDeLaDemo.Actual.Persona(acceso) }, c.Admin);
                if (alta.TextoDe("contrasenaTemporal") is { } temporal)
                {
                    c.TemporalesDeUsuarios[acceso] = c.Secretos.Agregar(temporal);
                }

                id = alta.Id;
            }

            // Sin asignación (alta interrumpida en una corrida anterior): se asigna. Un rol con permisos de empresa exige alcance de empresa.
            var asignaciones = await Ayudas.ListarTodoAsync(c, "core.asignaciones.listar." + acceso, $"/core/usuarios/{id}/asignaciones");
            if (asignaciones.Count == 0)
            {
                var cuerpoSucursal = new { rolId = rol.IdDe(), tipoAlcance = "sucursal", alcanceId = c.SucursalId };
                var intento = await c.Api.EnviarAsync(HttpMethod.Post, "core.asignacion." + acceso, $"/core/usuarios/{id}/asignaciones", cuerpoSucursal, c.Admin, exigirExito: false);
                if (intento.CodigoDeError == "core.asignacion.permiso_exige_alcance_de_empresa")
                {
                    await c.Api.EnviarAsync(HttpMethod.Post, "core.asignacion.empresa." + acceso, $"/core/usuarios/{id}/asignaciones", new { rolId = rol.IdDe(), tipoAlcance = "empresa", alcanceId = c.EmpresaId }, c.Admin);
                }
                else if (!intento.Correcta)
                {
                    throw new FallaDeRutaException("core.asignacion." + acceso, "POST /core/usuarios/{id}/asignaciones", intento.Estado, intento.CodigoDeError);
                }
            }

            if (yaExistia)
            {
                continue;
            }

            if (desactivado)
            {
                var actual = await c.Api.GetAsync("core.usuario.leer." + acceso, $"/core/usuarios/{id}", c.Admin);
                await c.Api.EnviarAsync(HttpMethod.Post, "core.desactivar." + acceso, $"/core/usuarios/{id}/desactivar", new { version = actual.Cuerpo!.Value.Version() }, c.Admin);
            }

            c.Contar("core.usuarios");
        }

        c.Contar("core.usuarios.total", (await Ayudas.ListarTodoAsync(c, "core.usuarios.contar", "/core/usuarios")).Count);
    }

    /// <summary>Dos motivos por cada tipo de motivo que declaran los módulos (ajustes, retiros, cancelaciones, devoluciones, pérdidas…).</summary>
    private static async Task CargarMotivosAsync(ContextoDeGeneracion c)
    {
        var tipos = await c.Api.GetAsync("core.tipos_motivo", "/core/tipos-de-motivo", c.Admin);
        var existentes = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "core.motivos.listar", "/core/catalogos/motivos"), "clave");
        if (tipos.Cuerpo is not { } cuerpo || !cuerpo.TryGetProperty("datos", out var datos))
        {
            return;
        }

        var numeroDeTipo = 0;
        foreach (var tipo in datos.EnumerateArray())
        {
            numeroDeTipo++;
            var clave = tipo.Cadena("clave");
            if (clave is null)
            {
                continue;
            }

            for (var n = 1; n <= 2; n++)
            {
                var claveMotivo = $"MT{numeroDeTipo:D2}-{n}";
                if (existentes.ContainsKey(claveMotivo))
                {
                    continue;
                }

                await c.Api.PostAsync("core.motivo." + claveMotivo, "/core/catalogos/motivos", new { clave = claveMotivo, descripcion = DatosDeLaDemo.Actual.MotivosDe(clave)[(n - 1) % 2], tipo = clave }, c.Admin);
                c.Contar("core.motivos");
            }
        }
    }

    private static async Task CargarParametrosBasicosAsync(ContextoDeGeneracion c)
    {
        // Valores de la demostración declarados en docs/Demo-BD/generacion.md: no son datos del negocio.
        await Parametro(c, "ven.cancelacion_dias", "empresa", "3");
        await Parametro(c, "ven.devolucion_dias", "empresa", "30");
        await Parametro(c, "pos.tolerancia_diferencia", "sucursal", 5m);
    }

    public static async Task Parametro(ContextoDeGeneracion c, string codigo, string nivel, object valor)
    {
        var actual = await c.Api.GetAsync("core.parametro.leer." + codigo, "/core/parametros", c.Admin);
        var deseado = Convert.ToString(valor, System.Globalization.CultureInfo.InvariantCulture);
        if (actual.Cuerpo is { } cuerpo)
        {
            var filas = cuerpo.ValueKind == JsonValueKind.Array ? cuerpo : cuerpo.TryGetProperty("datos", out var d) ? d : default;
            if (filas.ValueKind == JsonValueKind.Array)
            {
                foreach (var fila in filas.EnumerateArray().Where(f => f.Cadena("codigo") == codigo))
                {
                    if (fila.TryGetProperty("valores", out var valores) && valores.ValueKind == JsonValueKind.Array
                        && valores.EnumerateArray().Any(v => v.Cadena("nivel") == nivel && v.TryGetProperty("valor", out var existente) && Convert.ToString(existente.ValueKind == JsonValueKind.String ? existente.GetString() : existente.GetRawText(), System.Globalization.CultureInfo.InvariantCulture) == deseado))
                    {
                        return; // ya vale lo que se quiere: repetir no cambia nada
                    }
                }
            }
        }

        await c.Api.PutAsync("core.parametro." + codigo, "/core/parametros/" + codigo, new { nivel, valor, version = (int?)null }, c.Admin);
        c.Contar("core.parametros");
    }
}
