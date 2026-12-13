namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// FIS (IT-588, DEC-270): datos fiscales genéricos para que los productos queden facturables, sin timbrado ni PAC (R9): emisor y receptores con RFC de
/// prueba publicados por el SAT (<c>Datos/terceros.json</c>), lugar de expedición, unidades, impuesto, formas de pago y la clave del SAT de cada
/// concepto. Toda clave sale del catálogo cargado en la base (el servidor la valida contra él: una que no exista detiene la generación).
/// </summary>
public static class MaestrosDeFiscal
{
    /// <summary>Formas de pago de CORE con su clave de <c>c_FormaPago</c>, por palabra de la clave de CORE (las demás quedan para el contador).</summary>
    private static readonly (string Palabra, string ClaveSat)[] FormasDePago =
        [("efectivo", "01"), ("cheque", "02"), ("transferencia", "03"), ("debito", "28"), ("tarjeta", "04")];

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var fiscal = DatosDeLaDemo.Actual.Terceros.GetProperty("fiscal");
        var emisor = fiscal.GetProperty("emisor");
        // Reanudación: si ya están, no se vuelven a escribir (la clave repetida con otra versión daría 422).
        var actual = await c.Api.GetAsync("fis.emisor.leer", "/fis/emisor", c.Admin, exigirExito: false);
        if (!(actual.Correcta && actual.Cuerpo is { } e && e.Cadena("rfc") is not null))
        {
            await c.Api.PutAsync("fis.emisor", "/fis/emisor", new
            {
                rfc = emisor.GetProperty("rfc").GetString(),
                nombre = emisor.GetProperty("nombre").GetString(),
                regimenFiscal = emisor.GetProperty("regimen").GetString(),
                ambiente = "pruebas",
                version = (int?)null,
            }, c.Admin);
        }

        var sucursal = await c.Api.GetAsync("fis.sucursal.leer", "/fis/sucursal", c.Admin, exigirExito: false);
        if (!(sucursal.Correcta && sucursal.Cuerpo is { } s && s.Cadena("codigoPostal") is not null))
        {
            await c.Api.PutAsync("fis.sucursal", "/fis/sucursal", new { codigoPostal = emisor.GetProperty("codigoPostal").GetString(), zonaHoraria = "America/Mexico_City", version = (int?)null }, c.Admin);
        }

        foreach (var (clave, unidad) in c.Unidades)
        {
            await c.Api.PutAsync("fis.unidad." + clave.ToLowerInvariant(), "/fis/unidades", new { unidadClave = clave, claveUnidad = unidad.ClaveSat, version = (int?)null }, c.Admin);
        }

        var impuesto = DatosDeLaDemo.Actual.Catalogo.GetProperty("impuesto");
        await c.Api.PutAsync("fis.impuesto.iva", "/fis/impuestos", new
        {
            impuestoClave = impuesto.GetProperty("clave").GetString(),
            tasa = impuesto.GetProperty("tasa").GetDecimal(),
            impuestoSat = "002",
            tipoFactor = "Tasa",
            tasaOCuota = impuesto.GetProperty("tasa").GetDecimal() / 100m,
            version = (int?)null,
        }, c.Admin);

        foreach (var forma in await Ayudas.ListarTodoAsync(c, "fis.formas.core", "/core/catalogos/formas-pago"))
        {
            var clave = forma.Cadena("clave") ?? forma.Cadena("id");
            var sat = clave is null ? null : FormasDePago.FirstOrDefault(f => clave.Contains(f.Palabra, StringComparison.OrdinalIgnoreCase)).ClaveSat;
            if (sat is not null)
            {
                await c.Api.PutAsync("fis.forma." + clave, "/fis/formas-pago", new { origen = "forma", formaClave = clave, claveSat = sat, version = (int?)null }, c.Admin);
                c.Contar("fis.formas_pago");
            }
        }

        var n = 0;
        foreach (var (concepto, claveSat) in c.ClavesSatDeConceptos.OrderBy(x => x.Key))
        {
            await c.Api.PutAsync($"fis.clave.{concepto:N}", "/fis/claves-concepto", new { alcance = "concepto", conceptoId = concepto, claveProducto = claveSat, objetoImpuesto = "02", version = (int?)null }, c.Admin);
            n++;
        }

        c.Contar("fis.claves_concepto", n);
        var receptores = fiscal.GetProperty("receptores").EnumerateArray().ToList();
        for (var i = 0; i < receptores.Count; i++)
        {
            if (!c.Ids.TryGetValue($"ter.cliente.fiscal.{i + 1}", out var tercero))
            {
                continue;
            }

            var r = receptores[i];
            await c.Api.PutAsync($"fis.receptor.{i + 1}", $"/fis/receptores/{tercero}", new
            {
                rfc = r.GetProperty("rfc").GetString(),
                nombre = r.GetProperty("nombre").GetString(),
                regimenFiscal = r.GetProperty("regimen").GetString(),
                codigoPostal = r.GetProperty("codigoPostal").GetString(),
                usoHabitual = r.GetProperty("uso").GetString(),
                correo = $"facturacion{i + 1}@example.com",
                version = (int?)null,
            }, c.Admin);
            c.Contar("fis.receptores");
        }
    }
}
