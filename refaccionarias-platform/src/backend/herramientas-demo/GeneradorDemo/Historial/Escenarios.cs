using System.Globalization;
using MySqlConnector;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>Un escenario de SPEC-DEMO-001 §5 y lo que respondió el servidor. Los rechazos no dejan documentos.</summary>
public sealed record ResultadoDeEscenario(string Escenario, string Ruta, int EstadoEsperado, string? CodigoEsperado, int EstadoObtenido, string? CodigoObtenido, bool Cumple, string Nota);

/// <summary>
/// Los escenarios especiales (SPEC-DEMO-001 §5, encargo §8) que no salen solos del historial, el último día y por las rutas reales. Los que sí
/// salen del historial (varios métodos de pago, devolución parcial y total, compra parcial, diferencia en corte, cancelación) se documentan en
/// <c>docs/Demo-BD/escenarios.md</c>. Lo que se registra va a <c>rechazos-esperados.json</c>.
/// </summary>
public static class Escenarios
{
    /// <summary>Con la caja 1 abierta, a media tarde del último día.</summary>
    public static async Task DeCajaAsync(Jornada j, List<ResultadoDeEscenario> resultados)
    {
        var c = j.C;
        var e = j.E;
        var c1 = j.Turnos[0];
        var p = $"his.{j.Dia:D3}.esc";

        // Producto agotado: sin existencia no se vende (BR-INV-006).
        var agotado = e.Activos.FirstOrDefault(x => e.De(x.Id, e.Piso) <= 0 && e.De(x.Id, e.Bodega) <= 0);
        if (agotado is not null)
        {
            resultados.Add(await VentaRechazadaAsync(j, c1, p + ".agotado", "Producto agotado", agotado.Id, 422, "Venta rechazada sin existencia (BR-INV-006)"));
        }

        // Producto inactivo: no se vende.
        if (c.Productos.FirstOrDefault(x => x.Inactivo) is { } inactivo)
        {
            resultados.Add(await VentaRechazadaAsync(j, c1, p + ".inactivo", "Producto inactivo", inactivo.Id, 422, "Un concepto desactivado no se vende"));
        }

        // Descuento: dos reglas de producto superpuestas (10 % y 15 %): se aplica la mayor, nunca la suma.
        var conDescuento = e.Activos.First(x => e.De(x.Id, e.Piso) >= 1);
        var admin = e.Personal[Generador.AdminNombreAcceso];
        foreach (var (n, porcentaje) in new[] { (1, 10m), (2, 15m) })
        {
            await Personal.PostAsync(c, admin, $"{p}.descuento.regla{n}", "/ven/reglas-descuento", new
            {
                tipo = "producto",
                nombre = $"DEMO Promoción {n}",
                porcentaje,
                vigenteDesde = c.Reloj.Ahora,
                vigenteHasta = c.Reloj.Ahora.AddHours(2),
                conceptoId = conDescuento.Id,
            });
        }

        var calculo = await c.Api.EnviarAsync(HttpMethod.Post, p + ".descuento.calcular", "/ven/precios/calcular",
            new { lineas = new[] { new { lineaId = j.Id(p + ".descuento.l0"), conceptoId = conDescuento.Id, cantidad = 1m } }, incluirExistencia = false },
            await Personal.SesionAsync(c, c1.Persona, p + ".descuento"));
        var aplicado = Historia.Filas(calculo.Cuerpo, "lineas").Select(l => Historia.Numero(l, "descuento", "porcentaje")).FirstOrDefault();
        resultados.Add(new ResultadoDeEscenario("Descuento", "POST /ven/precios/calcular", 200, null, (int)calculo.Estado, null, aplicado == 15m,
            $"Reglas de 10 % y 15 %: se aplicó {aplicado.ToString(CultureInfo.InvariantCulture)} % (el mayor, nunca la suma)"));

        // Operación sin permiso: el cajero intenta un ajuste de inventario.
        var sinPermiso = await c.Api.EnviarAsync(HttpMethod.Post, p + ".sin-permiso", "/inv/ajustes", new
        {
            ajusteId = j.Id(p + ".sin-permiso"),
            clase = "ajuste",
            almacenId = e.Piso,
            motivoId = e.MotivoPorTipo["inventario"],
            lineas = new[] { new { conceptoId = conDescuento.Id, sentido = 1, cantidad = 1m } },
        }, await Personal.SesionAsync(c, c1.Persona, p + ".sin-permiso"), c.Api.ClaveDe(p + ".sin-permiso"), exigirExito: false);
        resultados.Add(Resultado("Operación sin permiso", "POST /inv/ajustes", 403, "core.permiso.denegado", sinPermiso, "El cajero no tiene inv.ajuste.solicitar; queda en bitácora"));

        // Duplicado por idempotencia: la misma venta con la misma clave devuelve la misma respuesta y no crea otro documento.
        var vendible = e.Activos.First(x => e.De(x.Id, e.Piso) >= 1);
        e.Mover(vendible.Id, e.Piso, -1m);
        var documento = j.Id(p + ".duplicado");
        var lineas = new[] { new { lineaId = j.Id(p + ".duplicado.l0"), conceptoId = vendible.Id, cantidad = 1m } };
        var precio = await c.Api.EnviarAsync(HttpMethod.Post, p + ".duplicado.calcular", "/ven/precios/calcular", new { lineas, incluirExistencia = false }, await Personal.SesionAsync(c, c1.Persona, p));
        var total = Historia.Numero(precio.Cuerpo, "totales", "total");
        var cuerpo = new { documentoId = documento, lineas, totalEsperado = total, pagos = new[] { new { pagoId = j.Id(p + ".duplicado.p1"), formaPagoId = "tarjeta", importe = total, referencia = "DEMO-DUP" } } };
        var primera = await Personal.PostAsync(c, c1.Persona, p + ".duplicado", "/pos/ventas", cuerpo);
        c1.Tarjeta += total;
        var segunda = await Personal.PostAsync(c, c1.Persona, p + ".duplicado", "/pos/ventas", cuerpo);
        var documentos = await ContarAsync(c, "SELECT COUNT(*) FROM ven_documento WHERE id = UUID_TO_BIN(@d)", documento);
        resultados.Add(new ResultadoDeEscenario("Duplicado por idempotencia", "POST /pos/ventas", (int)primera.Estado, null, (int)segunda.Estado, null,
            segunda.Estado == primera.Estado && segunda.Id == primera.Id && documentos == 1, "Misma clave y cuerpo: misma respuesta, un solo documento"));
    }

    /// <summary>Al final del último día, con los turnos cortados: usuario inactivo y dispositivo no autorizado (la PC del generador se suspende al terminar).</summary>
    public static async Task DeAccesoAsync(Jornada j, List<ResultadoDeEscenario> resultados)
    {
        var c = j.C;
        var p = $"his.{j.Dia:D3}.esc";
        var pc = c.Admin.Pc;
        var inactivo = await SesionAsync(c, p + ".usuario-inactivo", "demo.vendedor2", "Demo123", pc);
        resultados.Add(Resultado("Usuario inactivo", "POST /core/sesiones", 401, null, inactivo, "El vendedor desactivado no inicia sesión"));

        // Una PC no puede suspenderse desde su propia sesión: se da de alta y se activa «DEMO PC Suspendida» (llave solo en memoria), el
        // administrador la suspende desde la PC del generador y la PC suspendida intenta abrir sesión.
        var admin = j.E.Personal[Generador.AdminNombreAcceso];
        var sesion = await Personal.SesionAsync(c, admin, p + ".pc");
        const string nombre = "DEMO PC Suspendida";
        var alta = await c.Api.EnviarAsync(HttpMethod.Post, p + ".pc.alta", "/syn/dispositivos", new { nombre, tipo = "mostrador" }, sesion);
        var codigo = c.Secretos.Agregar((await c.Api.EnviarAsync(HttpMethod.Post, p + ".pc.codigo", $"/syn/dispositivos/{alta.Id}/codigo", new { }, sesion)).TextoDe("codigo")!);
        using var otra = new PcEnMemoria(alta.Id, nombre, PcEnMemoria.NuevaClave());
        await c.Api.EnviarAsync(HttpMethod.Post, p + ".pc.activacion", "/syn/activacion",
            new { codigo, clavePublica = new { kty = "EC", crv = "P-256", x = otra.X, y = otra.Y }, descripcion = new { nombre, navegador = "GeneradorDemo", sistema = "Generador" } });
        await c.Api.EnviarAsync(HttpMethod.Post, p + ".pc.suspender", $"/syn/dispositivos/{alta.Id}/suspender", new { }, sesion);
        var suspendida = await SesionAsync(c, p + ".dispositivo", Generador.AdminNombreAcceso, admin.Contrasena, otra);
        resultados.Add(Resultado("Dispositivo no autorizado", "POST /core/sesiones", 403, "core.sesion.dispositivo_no_autorizado", suspendida,
            "Una PC suspendida no abre sesión (la llave correcta no basta)"));
    }

    private static async Task<ResultadoDeEscenario> VentaRechazadaAsync(Jornada j, TurnoDelDia turno, string paso, string escenario, Guid concepto, int esperado, string nota)
    {
        var documento = j.Id(paso);
        var lineas = new[] { new { lineaId = j.Id(paso + ".l0"), conceptoId = concepto, cantidad = 1m } };

        // El total vigente primero: así el rechazo es por la regla del escenario y no por un total desactualizado.
        var calculo = await j.C.Api.EnviarAsync(HttpMethod.Post, paso + ".calcular", "/ven/precios/calcular", new { lineas, incluirExistencia = false },
            await Personal.SesionAsync(j.C, turno.Persona, paso), exigirExito: false);
        var total = Historia.Numero(calculo.Cuerpo, "totales", "total") is var t && t > 0 ? t : 100m;
        var r = await j.C.Api.EnviarAsync(HttpMethod.Post, paso, "/pos/ventas", new
        {
            documentoId = documento,
            lineas,
            totalEsperado = total,
            pagos = new[] { new { pagoId = j.Id(paso + ".p1"), formaPagoId = "efectivo", importe = Math.Ceiling(total / 10m) * 10m } },
        }, await Personal.SesionAsync(j.C, turno.Persona, paso), j.C.Api.ClaveDe(paso), exigirExito: false);
        var documentos = await ContarAsync(j.C, "SELECT COUNT(*) FROM ven_documento WHERE id = UUID_TO_BIN(@d)", documento);
        var resultado = Resultado(escenario, "POST /pos/ventas", esperado, null, r, nota);
        return resultado with { Cumple = resultado.Cumple && documentos == 0 && r.CodigoDeError != "ven.calculo.desactualizado" };
    }

    private static ResultadoDeEscenario Resultado(string escenario, string ruta, int estado, string? codigo, Respuesta r, string nota) =>
        new(escenario, ruta, estado, codigo, (int)r.Estado, r.CodigoDeError, (int)r.Estado == estado && (codigo is null || codigo == r.CodigoDeError), nota);

    /// <summary>Un inicio de sesión que se espera rechazado: desafío firmado y credenciales, sin exigir éxito.</summary>
    private static async Task<Respuesta> SesionAsync(ContextoDeGeneracion c, string paso, string acceso, string contrasena, PcEnMemoria pc)
    {
        var desafio = await c.Api.EnviarAsync(HttpMethod.Post, paso + ".desafio", "/syn/desafios", new { dispositivoId = pc.Id.ToString() }, dispositivo: pc.Id, exigirExito: false);
        if (!desafio.Correcta || desafio.TextoDe("desafio") is not { } texto)
        {
            return desafio;
        }

        return await c.Api.EnviarAsync(HttpMethod.Post, paso, "/core/sesiones",
            new { nombreAcceso = acceso, contrasena, dispositivo = new { id = pc.Id.ToString(), desafio = texto, firma = pc.Firmar(texto) } }, dispositivo: pc.Id, exigirExito: false);
    }

    private static async Task<long> ContarAsync(ContextoDeGeneracion c, string sql, Guid id)
    {
        await using var conexion = new MySqlConnection(c.Cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(sql, conexion);
        comando.Parameters.AddWithValue("@d", id.ToString());
        return Convert.ToInt64(await comando.ExecuteScalarAsync(), CultureInfo.InvariantCulture);
    }
}
