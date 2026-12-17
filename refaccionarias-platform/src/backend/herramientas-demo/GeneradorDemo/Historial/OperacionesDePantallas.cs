using Microsoft.Extensions.DependencyInjection;
using Plataforma.Crm.Aplicacion;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>
/// IT-719 (DEC-270): lo que dejaban vacío las pantallas de caja, inventarios y administración, solo por rutas reales. Una venta en espera (el carrito no toca el inventario),
/// una venta de una pieza agotada con la decisión «autorizar negativo» (autoriza el gerente: queda un negativo pendiente que la siguiente compra regulariza) y, al final del historial,
/// la revisión de tareas del CRM que publica los avisos de tareas vencidas (que el vendedor lee por <c>/core/avisos</c>). Todo ocurre en los primeros días y se repite después.
/// </summary>
public static class OperacionesDePantallas
{
    public static bool HayVentaEnEspera(int dia) => dia % 7 == 1;

    public static bool HayVentaConNegativo(int dia) => dia == 2 || (dia >= 6 && dia % 15 == 2);

    public static async Task DelDiaAsync(Jornada j)
    {
        ArgumentNullException.ThrowIfNull(j);
        if (HayVentaEnEspera(j.Dia))
        {
            await VentaEnEsperaAsync(j);
        }

        if (HayVentaConNegativo(j.Dia))
        {
            await VentaConNegativoAsync(j);
        }
    }

    /// <summary>El carrito de un cliente que se fue por efectivo: dos productos con existencia, sin precios y sin efecto en el inventario.</summary>
    private static async Task VentaEnEsperaAsync(Jornada j)
    {
        var e = j.E;
        var elegidos = e.Activos.Where(p => e.De(p.Id, e.Piso) >= 2m).Skip(j.Dia % 7).Take(2).ToList();
        j.C.Contar("historial.ventas_en_espera");
        if (elegidos.Count == 0 || !j.Actuar)
        {
            return;
        }

        var etiquetas = DatosDePantallas.Actual.Textos("espera.etiquetas");
        var paso = $"his.{j.Dia:D3}.espera";
        await Personal.PostAsync(j.C, j.Turnos[0].Persona, paso, "/pos/ventas-espera", new
        {
            id = j.Id(paso),
            etiqueta = etiquetas[j.Dia % etiquetas.Length],
            lineas = elegidos.Select((p, i) => new { lineaId = j.Id($"{paso}.l{i}"), conceptoId = p.Id, cantidad = 1m }).ToList(),
        });
    }

    /// <summary>
    /// Una venta de contado de una pieza barata de la que el piso tiene menos de lo que se pide, con la decisión de autorizar el negativo (BR-INV-006 con permiso y registro): INV deja
    /// el negativo pendiente de lo que falta, con su autorización. Se pide una pieza más de las que hay; la siguiente compra la regulariza.
    /// </summary>
    private static async Task VentaConNegativoAsync(Jornada j)
    {
        var e = j.E;
        var producto = e.Activos.Where(p => p.PrecioMostrador <= 3000m && e.De(p.Id, e.Piso) is >= 1m and <= 3m).OrderBy(p => e.De(p.Id, e.Piso)).ThenBy(p => p.Indice).FirstOrDefault();
        if (producto is null)
        {
            return;
        }

        var cantidad = e.De(producto.Id, e.Piso) + 1m;
        e.Mover(producto.Id, e.Piso, -cantidad);
        j.C.Contar("historial.ventas_con_negativo");
        if (!j.Actuar)
        {
            return;
        }

        var turno = j.Turnos[0];
        var paso = $"his.{j.Dia:D3}.negativo";
        var documentoId = j.Id(paso);
        // BR-INV-006: la excepción está apagada de origen. Se enciende (parámetro de la sucursal) solo mientras dura esta venta, para no cambiar el comportamiento del resto de la demo.
        await ParametroAsync(j, paso + ".param.on", true);
        try
        {
            var lineas = new[] { new { lineaId = j.Id(paso + ".l0"), conceptoId = producto.Id, cantidad, faltante = "autorizarNegativo" } };
            var calculo = await j.C.Api.EnviarAsync(
                HttpMethod.Post, paso + ".calcular", "/ven/precios/calcular",
                new { clienteId = (Guid?)null, lineas = lineas.Select(l => new { l.lineaId, l.conceptoId, l.cantidad }).ToList(), incluirExistencia = false }, await Personal.SesionAsync(j.C, turno.Persona, paso));
            var total = Historia.Numero(calculo.Cuerpo, "totales", "total") is var t && t > 0 ? t : Historia.Numero(calculo.Cuerpo, "total");
            var pagos = new[] { new { pagoId = j.Id(paso + ".p1"), formaPagoId = "efectivo", importe = Math.Ceiling(total / 10m) * 10m } };
            await Personal.ConAutorizacionAsync(j.C, turno.Persona, e.Personal["demo.gerente"], paso, "/pos/ventas", ids => new
            {
                documentoId,
                lineas,
                totalEsperado = total,
                pagos,
                autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null,
            }, DatosDePantallas.Actual.Texto("negativo.autorizacion"));
            turno.Efectivo += total;
        }
        finally
        {
            // Pase lo que pase (422, 428, red) la excepción de BR-INV-006 no queda encendida.
            await ParametroAsync(j, paso + ".param.off", false);
        }
    }

    /// <summary>
    /// <c>inv.negativo_permitido</c> en la sucursal. La versión actual entra en la clave del paso: repetir un paso (reanudación) con otro estado no choca con la clave de una vez anterior.
    /// </summary>
    private static async Task ParametroAsync(Jornada j, string paso, bool valor)
    {
        const string Codigo = "inv.negativo_permitido";
        var admin = await Personal.SesionAsync(j.C, j.E.Personal[Generador.AdminNombreAcceso], paso);
        var actual = await j.C.Api.GetAsync(paso + ".leer", "/core/parametros?tamano=200", admin);
        var fila = Historia.Filas(actual.Cuerpo).FirstOrDefault(f => f.Cadena("codigo") == Codigo);
        int? version = null;
        var vigente = false;
        if (fila.ValueKind == System.Text.Json.JsonValueKind.Object && fila.TryGetProperty("valores", out var valores) && valores.ValueKind == System.Text.Json.JsonValueKind.Array)
        {
            foreach (var v in valores.EnumerateArray().Where(v => v.Cadena("nivel") == "sucursal"))
            {
                version = v.Version();
                vigente = v.TryGetProperty("valor", out var x) && x.ValueKind == (valor ? System.Text.Json.JsonValueKind.True : System.Text.Json.JsonValueKind.False);
            }
        }

        if (!vigente)
        {
            await j.C.Api.PutAsync($"{paso}.v{version ?? 0}", "/core/parametros/" + Codigo, new { nivel = "sucursal", valor, version }, admin);
        }
    }

    /// <summary>
    /// Los avisos: corre una vez, al final del historial y con el reloj del generador, la tarea <c>crm.tareas.revisar</c> (apagada en el anfitrión, que no es un servidor en marcha),
    /// que publica el aviso de cada tarea vencida; el vendedor lee el primero por <c>POST /core/avisos/{id}/leer</c>.
    /// </summary>
    public static async Task AvisosAsync(ContextoDeGeneracion c, EstadoDelHistorial e)
    {
        ArgumentNullException.ThrowIfNull(c);
        ArgumentNullException.ThrowIfNull(e);
        await using (var alcance = c.Servicios.CreateAsyncScope())
        {
            var detalle = await alcance.ServiceProvider.GetRequiredService<RevisarTareasDeCrm>().EjecutarAsync(CancellationToken.None);
            c.Registro.Escribir("his.fin.avisos.revisar", "crm.tareas.revisar", "ok", 0, detalle);
        }

        var vendedor = e.Personal["demo.vendedor"];
        var avisos = await Personal.GetAsync(c, vendedor, "his.fin.avisos.listar", "/core/avisos?tamano=50");
        c.Contar("historial.avisos");
        var primero = Historia.Filas(avisos.Cuerpo).FirstOrDefault(a => !(a.TryGetProperty("leido", out var l) && l.ValueKind == System.Text.Json.JsonValueKind.True));
        if (primero.ValueKind == System.Text.Json.JsonValueKind.Undefined)
        {
            return;
        }

        await Personal.PostAsync(c, vendedor, "his.fin.avisos.leer", $"/core/avisos/{primero.IdDe()}/leer", new { });
        c.Contar("historial.avisos_leidos");
    }
}
