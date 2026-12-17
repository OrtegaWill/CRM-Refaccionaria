using MySqlConnector;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// IT-719 (DEC-270, SPEC-DEMO-001 R4 y R8): los datos maestros de las pantallas que quedaban vacías, solo por rutas reales del producto: impuestos,
/// tipos de unidad, equivalencias, márgenes, conversiones de unidad, ubicaciones, segmentos, productos por proveedor y módulos habilitados.
/// Todo con claves de idempotencia deterministas, para que reanudar no duplique (CP-DEMO-204). Las listas de verificación del taller van aparte
/// (<c>ListasDeVerificacionAsync</c>): se crean cuando la recepción ya sabe contestarlas.
/// </summary>
public static class MaestrosDePantallas
{
    /// <summary>Productos con proveedor y ubicación: los primeros activos del plan.</summary>
    private const int ProductosConProveedor = 24;

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var datos = DatosDePantallas.Actual;
        foreach (var i in datos.Lista("impuestos"))
        {
            var clave = i.GetProperty("clave").GetString()!;
            await c.Api.PostAsync("pan.impuesto." + clave.ToLowerInvariant(), "/cat/impuestos", new { clave, nombre = i.GetProperty("nombre").GetString(), tasa = i.GetProperty("tasa").GetInt32() }, c.Admin);
            c.Contar("pan.impuestos");
        }

        foreach (var t in datos.Lista("tiposDeUnidad"))
        {
            var clave = t.GetProperty("clave").GetString()!;
            await c.Api.PostAsync("pan.tipo_unidad." + clave.ToLowerInvariant(), "/ter/tipos-unidad", new { clave, nombre = t.GetProperty("nombre").GetString(), medidaUso = t.GetProperty("medidaUso").GetString() }, c.Admin);
            c.Contar("pan.tipos_unidad");
        }

        await MargenesYConversionesAsync(c);
        await EquivalenciasAsync(c);
        await UbicacionesAsync(c);

        foreach (var (s, n) in datos.Lista("segmentos").Select((s, n) => (s, n)))
        {
            await c.Api.PostAsync($"pan.segmento.{n + 1}", "/crm/segmentos", new { nombre = s.GetProperty("nombre").GetString(), criterios = s.GetProperty("criterios") }, c.Admin);
            c.Contar("pan.segmentos");
        }

        await ProductosPorProveedorAsync(c);
        await CarteraAsync(c);
        await ModulosHabilitadosAsync(c);
        await ListasDeVerificacionAsync(c);
    }

    /// <summary>
    /// IT-719 tarea 5: las listas de verificación del taller (ingreso y calidad), generales (sin tipo de unidad) y activas, con puntos obligatorios. Se crean cuando el historial ya
    /// sabe contestarlas (recepción y calidad). Los identificadores de la lista y de sus puntos quedan en <c>Ids</c> (<c>pan.lista.ingreso</c>, <c>pan.lista.ingreso.p1</c>…); al reanudar,
    /// la misma clave de idempotencia devuelve lo ya creado.
    /// </summary>
    private static async Task ListasDeVerificacionAsync(ContextoDeGeneracion c)
    {
        foreach (var momento in new[] { "ingreso", "calidad" })
        {
            var lista = DatosDePantallas.Actual.Nodo("listas." + momento);
            var puntos = lista.GetProperty("puntos").EnumerateArray().ToList();
            var creada = await c.Api.PostAsync(
                "pan.lista." + momento, "/tal/listas-verificacion",
                new
                {
                    nombre = lista.GetProperty("nombre").GetString(),
                    momento,
                    activa = true,
                    puntos = puntos.Select(x => new { texto = x.GetProperty("texto").GetString(), tipoRespuesta = x.GetProperty("tipo").GetString(), obligatorio = x.GetProperty("obligatorio").GetBoolean() }).ToList(),
                }, c.Admin);
            c.Ids["pan.lista." + momento] = creada.Id;
            var guardados = creada.Cuerpo!.Value.GetProperty("puntos").EnumerateArray().OrderBy(x => x.GetProperty("numero").GetInt32()).ToList();
            for (var n = 0; n < guardados.Count; n++)
            {
                c.Ids[$"pan.lista.{momento}.p{n + 1}"] = guardados[n].IdDe();
            }

            c.Contar("pan.listas_verificacion");
        }
    }

    /// <summary>
    /// Pedir y autorizar la reversa de un saldo inicial exige dos personas distintas con permisos de FIN que solo trae el rol semilla «Administrador de empresa»: el administrador de la
    /// corrida pide y la administrativa autoriza con un rol propio de la demo, de solo esos dos permisos (la persona nunca recibe más que lo que la autorización necesita).
    /// </summary>
    private static async Task CarteraAsync(ContextoDeGeneracion c)
    {
        var datos = DatosDePantallas.Actual;
        var nombre = datos.Texto("cartera.rol");
        var roles = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "pan.cartera.roles", "/core/roles"), "nombre");
        if (!roles.TryGetValue(nombre, out var rol))
        {
            var creado = await c.Api.PostAsync(
                "pan.cartera.rol", "/core/roles",
                new { nombre, permisos = datos.Textos("cartera.permisos").Select(p => new { permiso = p, limite = (decimal?)null }).ToList() }, c.Admin);
            rol = creado.Cuerpo!.Value;
            c.Contar("pan.roles");
        }

        var usuarios = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "pan.cartera.usuarios", "/core/usuarios"), "nombreAcceso");
        var usuario = usuarios[DatosDeLaDemo.Actual.Acceso(datos.Texto("cartera.usuario"))].IdDe();
        var asignaciones = await Ayudas.ListarTodoAsync(c, "pan.cartera.asignaciones", $"/core/usuarios/{usuario}/asignaciones");
        if (!asignaciones.Any(a => a.IdDe("rolId") == rol.IdDe()))
        {
            await c.Api.PostAsync("pan.cartera.asignacion", $"/core/usuarios/{usuario}/asignaciones", new { rolId = rol.IdDe(), tipoAlcance = "empresa", alcanceId = c.EmpresaId }, c.Admin);
            c.Contar("pan.asignaciones");
        }
    }

    private static async Task MargenesYConversionesAsync(ContextoDeGeneracion c)
    {
        var datos = DatosDePantallas.Actual;
        var categorias = (await Ayudas.ListarTodoAsync(c, "pan.categorias", "/cat/categorias")).OrderBy(f => f.Cadena("clave"), StringComparer.Ordinal).Take(3).ToList();
        foreach (var (categoria, n) in categorias.Select((f, n) => (f, n)))
        {
            await c.Api.PutAsync($"pan.margen.{n + 1}", "/cat/margenes-minimos", new { categoriaId = categoria.IdDe(), porcentaje = datos.Numero("margenMinimo") }, c.Admin);
            c.Contar("pan.margenes");
        }

        foreach (var conversion in datos.Lista("conversiones"))
        {
            var desde = c.Unidades[conversion.GetProperty("desde").GetString()!].Id;
            var hacia = c.Unidades[conversion.GetProperty("hacia").GetString()!].Id;
            // La unidad se acaba de crear (versión 1): el cuerpo es el mismo al reanudar y la clave devuelve lo ya hecho.
            await c.Api.PutAsync(
                "pan.conversion." + conversion.GetProperty("desde").GetString()!.ToLowerInvariant(), $"/cat/unidades/{desde}",
                new { conversiones = new[] { new { haciaUnidadId = hacia, factor = conversion.GetProperty("factor").GetDecimal() } }, version = 1 }, c.Admin);
            c.Contar("pan.conversiones");
        }
    }

    /// <summary>Pares de productos de la misma familia (misma categoría), de los activos y en el orden del catálogo.</summary>
    private static async Task EquivalenciasAsync(ContextoDeGeneracion c)
    {
        var notas = DatosDePantallas.Actual.Textos("equivalencias");
        var activos = c.Productos.Where(p => !p.Inactivo).OrderBy(p => p.Indice).ToList();
        var salto = Math.Max(1, c.Volumen.Categorias);
        for (var n = 0; n < 6 && n + salto < activos.Count; n++)
        {
            var original = activos[n];
            var equivalente = activos.FirstOrDefault(p => p.Indice == original.Indice + salto);
            if (equivalente is null)
            {
                continue;
            }

            await c.Api.PostAsync(
                $"pan.equivalencia.{n + 1}", $"/cat/conceptos/{original.Id}/equivalencias",
                new { equivalenteId = equivalente.Id, direccion = n % 2 == 0 ? "bidireccional" : "direccional", nota = notas[n % notas.Length] }, c.Admin);
            c.Contar("pan.equivalencias");
        }
    }

    /// <summary>Ubicaciones por almacén (zona, pasillo, anaquel) y, para los primeros productos, su ubicación en el almacén donde está su existencia.</summary>
    private static async Task UbicacionesAsync(ContextoDeGeneracion c)
    {
        var porAlmacen = new Dictionary<string, Dictionary<string, Guid>>(StringComparer.Ordinal);
        foreach (var (almacen, ruta) in new[] { ("piso", "ubicaciones.piso"), ("bodega", "ubicaciones.bodega") })
        {
            var ids = porAlmacen[almacen] = new Dictionary<string, Guid>(StringComparer.Ordinal);
            foreach (var u in DatosDePantallas.Actual.Lista(ruta))
            {
                var clave = u.GetProperty("clave").GetString()!;
                var padre = u.GetProperty("padre").GetString();
                ids[clave] = (await c.Api.PostAsync(
                    "pan.ubicacion." + clave.ToLowerInvariant(), "/inv/ubicaciones",
                    new { almacenId = c.Ids["inv.almacen." + almacen], padreId = padre is null ? (Guid?)null : ids[padre], nivel = u.GetProperty("nivel").GetString(), clave, nombre = u.GetProperty("nombre").GetString() }, c.Admin)).Id;
                c.Contar("pan.ubicaciones");
            }
        }

        var anaqueles = porAlmacen.ToDictionary(k => k.Key, k => k.Value.Where(x => x.Key.StartsWith("AN-", StringComparison.Ordinal)).OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => x.Value).ToList());
        foreach (var p in c.Productos.Where(p => !p.Inactivo).Take(ProductosConProveedor))
        {
            var clave = p.Almacen == "bodega" ? "bodega" : "piso";
            var lista = anaqueles[clave];
            await c.Api.PutAsync(
                $"pan.minimo.ubicacion.{p.Indice + 1:D4}", "/inv/productos-almacen",
                new { conceptoId = p.Id, almacenId = c.Ids["inv.almacen." + clave], ubicacionId = lista[p.Indice % lista.Count], version = 1 }, c.Admin);
            c.Contar("pan.productos_ubicados");
        }
    }

    private static async Task ProductosPorProveedorAsync(ContextoDeGeneracion c)
    {
        var proveedores = c.Ids.Where(kv => kv.Key.StartsWith("ter.proveedor.", StringComparison.Ordinal) && !kv.Key.Contains("condiciones", StringComparison.Ordinal))
            .OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value).ToList();
        if (proveedores.Count == 0)
        {
            return;
        }

        foreach (var p in c.Productos.Where(p => !p.Inactivo).Take(ProductosConProveedor))
        {
            await c.Api.PostAsync(
                $"pan.producto_proveedor.{p.Indice + 1:D4}", "/com/productos-proveedor",
                new { proveedorId = proveedores[p.Indice % proveedores.Count], conceptoId = p.Id, codigoProveedor = "PV-" + p.Codigo, esPrincipal = true }, c.Admin);
            c.Contar("pan.productos_proveedor");
        }
    }

    /// <summary>
    /// <c>core_modulo_habilitado</c> solo recibe fila al habilitar o deshabilitar (sin fila, el módulo instalado está habilitado): se deshabilita y se vuelve
    /// a habilitar cada módulo opcional, dependientes primero, con el estado final igual al inicial (la demo opera con todos). CORE y SYN son obligatorios
    /// y la ruta no los deja deshabilitar: no tienen fila. Si ya hay filas (reanudación) no se repite.
    /// </summary>
    private static async Task ModulosHabilitadosAsync(ContextoDeGeneracion c)
    {
        var modulos = Ayudas.ListarTodoAsync(c, "pan.modulos", "/core/modulos");
        var filas = (await modulos).Where(m => m.GetProperty("obligatorio").ValueKind == System.Text.Json.JsonValueKind.False).ToList();
        var orden = new List<string>();
        var pendientes = filas.ToDictionary(m => m.Cadena("codigo")!, m => m.GetProperty("requiere").EnumerateArray().Select(r => r.GetString()!).Where(r => filas.Any(f => f.Cadena("codigo") == r)).ToList());
        while (pendientes.Count > 0)
        {
            var listos = pendientes.Where(p => p.Value.All(orden.Contains)).Select(p => p.Key).Order(StringComparer.Ordinal).ToList();
            if (listos.Count == 0)
            {
                throw new FallaDeRutaException("pan.modulos", "/core/modulos", System.Net.HttpStatusCode.PreconditionFailed, "dependencias circulares");
            }

            foreach (var l in listos)
            {
                orden.Add(l);
                pendientes.Remove(l);
            }
        }

        if (await ContarHabilitadosAsync(c) >= orden.Count)
        {
            return;
        }

        foreach (var codigo in Enumerable.Reverse(orden))
        {
            await c.Api.PostAsync("pan.modulo.off." + codigo, $"/core/modulos/{codigo}/deshabilitar", null, c.Admin);
        }

        foreach (var codigo in orden)
        {
            await c.Api.PostAsync("pan.modulo.on." + codigo, $"/core/modulos/{codigo}/habilitar", null, c.Admin);
            c.Contar("pan.modulos_habilitados");
        }
    }

    private static async Task<long> ContarHabilitadosAsync(ContextoDeGeneracion c)
    {
        await using var conexion = new MySqlConnection(c.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand("SELECT COUNT(*) FROM core_modulo_habilitado WHERE empresa_id = @e", conexion);
        comando.Parameters.AddWithValue("@e", c.EmpresaId.ToByteArray(bigEndian: true));
        return Convert.ToInt64(await comando.ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
    }
}
