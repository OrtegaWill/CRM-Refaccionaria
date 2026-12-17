using System.Globalization;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// TER y FIN: clasificaciones, clientes, proveedores, contactos, direcciones, condiciones y líneas de crédito (SPEC-DEMO-001 §4). Nombres inventados de
/// <c>Datos/terceros.json</c> (IT-588, DEC-270); RFC y teléfonos inventados e inalcanzables de <see cref="DatosVerosimiles"/> (IT-720, DEC-291) y correos
/// en <c>example.com</c>. El RFC genérico del SAT queda solo para el público en general (mostrador).
/// </summary>
public static class MaestrosDeTerceros
{
    private static readonly string[] RolCliente = ["cliente"];
    private static readonly string[] RolProveedor = ["proveedor"];

    private static (string Clave, string Nombre)[] Clasificaciones =>
        [.. DatosDeLaDemo.Actual.Terceros.GetProperty("clasificaciones").EnumerateArray().Select(x => (x.GetProperty("clave").GetString()!, x.GetProperty("nombre").GetString()!))];

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        var v = c.Volumen;
        var clasif = new List<Guid>();
        var datos = DatosDeLaDemo.Actual;
        var empresas = datos.ListaDeTerceros("clientesMorales");
        foreach (var (clave, nombre) in Clasificaciones)
        {
            clasif.Add((await c.Api.PostAsync("ter.clasificacion." + clave, "/ter/clasificaciones", new { clave, nombre }, c.Admin)).Id);
        }

        c.Contar("ter.clasificaciones", clasif.Count);

        var clientes = new List<(Guid Id, int Indice)>();
        for (var i = 0; i < v.Clientes; i++)
        {
            var grupo = i % clasif.Count;
            var nombreDelCliente = NombreDeCliente(c, i, grupo, empresas);
            var respuesta = await c.Api.PostAsync(
                $"ter.cliente.{i + 1:D3}",
                "/ter/terceros",
                new
                {
                    tipoPersona = grupo >= 2 ? "moral" : "fisica",
                    nombre = nombreDelCliente,
                    identificadorFiscal = DatosVerosimiles.Rfc(grupo >= 2, i, c.Opciones.Semilla),
                    clasificacionId = clasif[grupo],
                    roles = RolCliente,
                    telefono = DatosVerosimiles.Telefono(i, c.Opciones.Semilla),
                    confirmaDistinto = true,
                },
                c.Admin);
            clientes.Add((respuesta.Id, i));
            if (grupo >= 2)
            {
                await c.Api.PutAsync($"ter.cliente.condiciones.{i + 1:D3}", $"/ter/terceros/{respuesta.Id}/condiciones", new { cliente = new { listaPrecioId = c.Ids["cat.lista.mayoreo"] }, motivo = datos.Texto("textos.condicionCliente") }, c.Admin);
                await ContactoYDireccionAsync(c, $"ter.cliente.{i + 1:D3}", respuesta.Id, i, nombreDelCliente);
            }
        }

        c.Contar("ter.clientes", clientes.Count);

        var proveedores = datos.Terceros.GetProperty("proveedores").EnumerateArray().ToList();
        for (var i = 0; i < v.Proveedores; i++)
        {
            var proveedor = proveedores[i % proveedores.Count];
            var nombreDelProveedor = proveedor.GetProperty("nombre").GetString() + (i >= proveedores.Count ? " " + (i / proveedores.Count + 1).ToString(CultureInfo.InvariantCulture) : string.Empty);
            var respuesta = await c.Api.PostAsync(
                $"ter.proveedor.{i + 1:D2}",
                "/ter/terceros",
                new
                {
                    tipoPersona = "moral",
                    nombre = nombreDelProveedor,
                    identificadorFiscal = DatosVerosimiles.Rfc(true, 1000 + i, c.Opciones.Semilla),
                    roles = RolProveedor,
                    telefono = DatosVerosimiles.Telefono(500 + i, c.Opciones.Semilla),
                    confirmaDistinto = true,
                },
                c.Admin);
            c.Ids[$"ter.proveedor.{i + 1:D2}"] = respuesta.Id;
            await c.Api.PutAsync($"ter.proveedor.condiciones.{i + 1:D2}", $"/ter/terceros/{respuesta.Id}/condiciones", new { proveedor = new { condicionesPago = proveedor.GetProperty("condiciones").GetString(), plazoEntregaDias = 2 + (i % 5) }, motivo = "Condiciones pactadas con el proveedor" }, c.Admin);
            await ContactoYDireccionAsync(c, $"ter.proveedor.{i + 1:D2}", respuesta.Id, 100 + i, nombreDelProveedor);
        }

        c.Contar("ter.proveedores", v.Proveedores);

        // Líneas de crédito a los primeros clientes de empresas y talleres (FIN); los últimos clientes quedan inactivos (TER).
        var conCredito = clientes.Where(x => x.Indice % clasif.Count >= 2).Take(v.ClientesConCredito).ToList();
        foreach (var (id, indice) in conCredito)
        {
            await c.Api.PutAsync($"fin.credito.{indice + 1:D3}", $"/fin/creditos/{id}", new { limite = 10000 + 5000 * (indice % 4), diasPlazo = 30, estado = "activa" }, c.Admin);
            c.Ids[$"fin.credito.{indice + 1:D3}"] = id;
        }

        c.Contar("fin.lineas_credito", conCredito.Count);

        foreach (var (id, indice) in clientes.TakeLast(v.ClientesInactivos))
        {
            var actual = await c.Api.GetAsync($"ter.cliente.leer.{indice + 1:D3}", $"/ter/terceros/{id}", c.Admin);
            if (actual.TextoDe("estado") == "inactivo")
            {
                continue;
            }

            await c.Api.PostAsync($"ter.cliente.inactivar.{indice + 1:D3}", $"/ter/terceros/{id}/inactivar", new { motivo = datos.Texto("textos.clienteInactivo"), version = actual.Cuerpo!.Value.Version() }, c.Admin);
        }

        c.Contar("ter.clientes_inactivos", v.ClientesInactivos);

        // FIS (IT-588): clientes con datos fiscales de prueba del SAT; MaestrosDeFiscal les guarda el receptor.
        var receptores = datos.Terceros.GetProperty("fiscal").GetProperty("receptores").EnumerateArray().ToList();
        for (var n = 0; n < receptores.Count; n++)
        {
            var r = receptores[n];
            var respuesta = await c.Api.PostAsync($"ter.cliente.fiscal.{n + 1}", "/ter/terceros", new
            {
                tipoPersona = r.GetProperty("rfc").GetString()!.Length == 12 ? "moral" : "fisica",
                nombre = r.GetProperty("nombre").GetString(),
                identificadorFiscal = r.GetProperty("rfc").GetString(),
                clasificacionId = clasif[^1],
                roles = RolCliente,
                telefono = DatosVerosimiles.Telefono(800 + n, c.Opciones.Semilla),
                confirmaDistinto = true,
            }, c.Admin);
            c.Ids[$"ter.cliente.fiscal.{n + 1}"] = respuesta.Id;
            await ContactoYDireccionAsync(c, $"ter.cliente.fiscal.{n + 1}", respuesta.Id, 200 + n, r.GetProperty("nombre").GetString()!);
        }

        c.Contar("ter.clientes_con_datos_fiscales", receptores.Count);
    }

    /// <summary>
    /// IT-718 (D6): el nombre completo de la persona número <paramref name="n"/>, combinado con la semilla a partir de <c>nombresDePila</c> y <c>apellidos</c>
    /// (dos apellidos distintos). Una permutación del espacio nombre x apellido x apellido: mientras <paramref name="n"/> sea menor que ese espacio, no se
    /// repite un nombre completo. Clientes, prospectos y contactos usan rangos distintos de <paramref name="n"/>.
    /// </summary>
    public static string NombreDePersona(int n, int semilla)
    {
        var t = DatosDeLaDemo.Actual;
        var pilas = t.ListaDeTerceros("nombresDePila");
        var apellidos = t.ListaDeTerceros("apellidos");
        long total = (long)pilas.Length * apellidos.Length * (apellidos.Length - 1);
        var m = (((long)n * 7919) + ((long)semilla * 104_729)) % total;
        var pila = (int)(m % pilas.Length);
        var resto = m / pilas.Length;
        var primero = (int)(resto % apellidos.Length);
        var segundo = (primero + 1 + (int)(resto / apellidos.Length)) % apellidos.Length;
        return $"{pilas[pila]} {apellidos[primero]} {apellidos[segundo]}";
    }

    /// <summary>Un cliente de mostrador o frecuente es una persona; uno de taller o flotilla, una empresa de la lista (con número si se acaba).</summary>
    private static string NombreDeCliente(ContextoDeGeneracion c, int i, int grupo, string[] empresas)
    {
        if (grupo < 2)
        {
            return NombreDePersona(i, c.Opciones.Semilla);
        }

        var j = (i / 4 * 2) + (grupo - 2);
        return empresas[j % empresas.Length] + (j >= empresas.Length ? " " + (j / empresas.Length + 1).ToString(CultureInfo.InvariantCulture) : string.Empty);
    }

    /// <summary>Un contacto (persona inventada, correo en example.com) y una dirección de entrega con una localidad real.</summary>
    private static async Task ContactoYDireccionAsync(ContextoDeGeneracion c, string paso, Guid tercero, int n, string nombreDelTercero)
    {
        // IT-718 (D5): al dar de alta el tercero con teléfono, TER crea un contacto con el nombre del tercero; en una empresa se vuelve el de una persona.
        var lectura = await c.Api.GetAsync(paso + ".contacto.leer", $"/ter/terceros/{tercero}/contactos", c.Admin);
        var filas = lectura.Cuerpo is { ValueKind: System.Text.Json.JsonValueKind.Array } arreglo ? arreglo : lectura.Cuerpo!.Value.GetProperty("datos");
        foreach (var automatico in filas.EnumerateArray().Where(x => x.Cadena("nombre") == nombreDelTercero))
        {
            await c.Api.PutAsync(paso + ".contacto.persona", $"/ter/terceros/{tercero}/contactos/{automatico.IdDe()}",
                new { nombre = NombreDePersona(3000 + n, c.Opciones.Semilla), puesto = DatosDeLaDemo.Actual.ListaDeTerceros("puestos")[(n + 3) % DatosDeLaDemo.Actual.ListaDeTerceros("puestos").Length], version = automatico.Version() }, c.Admin);
        }

        var t = DatosDeLaDemo.Actual;
        var puestos = t.ListaDeTerceros("puestos");
        var localidades = t.Terceros.GetProperty("localidades").EnumerateArray().ToList();
        var calles = t.ListaDeTerceros("calles");
        var colonias = t.ListaDeTerceros("colonias");
        var nombre = NombreDePersona(1000 + n, c.Opciones.Semilla);
        var correo = new string([.. nombre.ToLowerInvariant().Normalize(System.Text.NormalizationForm.FormD).Where(ch => ch is >= 'a' and <= 'z' or ' ')]).Replace(' ', '.') + "@example.com";
        await c.Api.PostAsync(paso + ".contacto", $"/ter/terceros/{tercero}/contactos", new
        {
            nombre,
            puesto = puestos[n % puestos.Length],
            telefono = DatosVerosimiles.Telefono(2000 + n, c.Opciones.Semilla),
            correo,
            preferenciaContacto = "telefono",
            esPrincipal = true,
            consentimientoComunicaciones = false,
        }, c.Admin);
        var localidad = localidades[n % localidades.Count];
        await c.Api.PostAsync(paso + ".direccion", $"/ter/terceros/{tercero}/direcciones", new
        {
            tipo = "entrega",
            calle = calles[n % calles.Length],
            numeroExterior = (100 + (n * 37 % 900)).ToString(CultureInfo.InvariantCulture),
            colonia = colonias[n % colonias.Length],
            municipio = localidad.GetProperty("municipio").GetString(),
            estado = localidad.GetProperty("estado").GetString(),
            codigoPostal = localidad.GetProperty("cp").GetString(),
            pais = "MEX",
        }, c.Admin);
        c.Contar("ter.contactos");
        c.Contar("ter.direcciones");
    }
}
