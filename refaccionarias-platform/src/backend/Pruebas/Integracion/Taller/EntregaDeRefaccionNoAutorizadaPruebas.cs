using System.Globalization;
using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1022 (PS-29, BR-TAL-003; acta de cobertura de PS fila 29): entregar por HTTP una refacción cuya línea está <c>propuesta</c>, <c>rechazada</c> o <c>cancelada</c> (no autorizada), o la línea de otra orden con el id de la
/// orden propia, no mueve inventario ni cierra reserva ni escribe nada; con la línea autorizada se entrega (201) y sale un solo movimiento. «Sin efecto»: filas y valores (CHECKSUM) de todas las tablas salvo
/// core_idempotencia. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class EntregaDeRefaccionNoAutorizadaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string Almacenista, string Orden, string TecnicoId);

    private static readonly string[] PermisosDelJefe =
    [
        .. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.refaccion.solicitar",
    ];

    private static readonly string[] PermisosDelAlmacenista = ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.refaccion.entregar", "tal.refaccion.devolver"];

    private static string Orden(string orden) => $"{EscenarioTaller.Ruta}/{orden}";

    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync("jefe", PermisosDelJefe);
        var almacenista = await e.UsuarioConLimitesAsync("almacenista", PermisosDelAlmacenista);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar", "tal.refaccion.solicitar"]);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var orden = (await m.AbiertaAsync()).Propiedad("id")!;
        var x = new Marco(e, t, m, jefe, almacenista, orden, tecnico.Propiedad("id")!);
        await AceptarAsync(x, orden);
        return x;
    }

    private static async Task<int> VersionAsync(Marco x, string orden)
    {
        var r = await x.E.ObtenerAsync(Orden(orden), x.M.Asesor);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    private static async Task AceptarAsync(Marco x, string orden)
    {
        var motivo = await x.E.PublicarAsync($"{Orden(orden)}/recepcion/aceptacion", x.M.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x, orden) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
    }

    /// <summary>Presupuesta, envía y autoriza (total o parcial) las líneas de refacción dadas y deja al técnico como responsable. Devuelve los identificadores de las líneas, en el orden dado.</summary>
    private static async Task<string[]> AutorizadaAsync(Marco x, string orden, string[] piezas, int cuantasAutoriza)
    {
        var crear = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(orden)}/presupuestos", x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var version = crear.Cuerpo.GetProperty("version").GetInt32();
        foreach (var pieza in piezas)
        {
            var l = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{Orden(orden)}/lineas", x.Jefe,
                new { lineaId = EscenarioTaller.NuevoId(), tipo = "refaccion", conceptoId = pieza, cantidad = 2m, version = await VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var borrador = await x.E.ObtenerAsync($"{Orden(orden)}/presupuestos/{version}", x.Jefe);
        var enviado = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(orden)}/presupuestos/{version}/enviar", x.Jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x, orden) },
            EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        string[] ids = [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)];
        var autorizada = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(orden)}/autorizaciones", x.Jefe,
            new
            {
                autorizacionId = EscenarioTaller.NuevoId(),
                presupuestoVersion = version,
                presupuestoHuella = enviado.Propiedad("huella"),
                resultado = cuantasAutoriza == ids.Length ? "total" : "parcial",
                lineasAutorizadas = ids.Take(cuantasAutoriza).ToArray(),
                lineasRechazadas = ids.Skip(cuantasAutoriza).ToArray(),
                autorizo = "Chofer Ficticio",
                medio = "telefono",
                observaciones = "Autoriza por llamada",
                version = await VersionAsync(x, orden),
            }, EscenarioTaller.NuevoId());
        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        var asignada = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(orden)}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "responsable", tecnicoId = x.TecnicoId, version = await VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);
        return ids;
    }

    private static Task<RespuestaHttp> EntregarAsync(Marco x, string orden, string linea, decimal cantidad) =>
        x.E.ConClaveAsync(
            HttpMethod.Post, $"{Orden(orden)}/lineas/{linea}/entregas", x.Almacenista, new { entregaId = EscenarioTaller.NuevoId(), cantidad, tecnicoId = x.TecnicoId, almacenId = (string?)null },
            EscenarioTaller.NuevoId());

    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", conexion).ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        var foto = new Dictionary<string, long>();
        foreach (var tabla in tablas)
        {
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    /// <summary>La llamada no cambia nada: filas y valores de todas las tablas, salvo core_idempotencia (el registro de la petición, no un efecto sobre inventario ni orden).</summary>
    private static async Task<RespuestaHttp> SinEfectoAsync(EscenarioDeSesion e, Func<Task<RespuestaHttp>> llamada)
    {
        var antes = await FotoDeTablasAsync(e);
        var r = await llamada();
        var despues = await FotoDeTablasAsync(e);
        var cambios = antes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && despues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {despues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "La entrega rechazada no puede escribir nada: " + string.Join("; ", cambios));
        return r;
    }

    [Fact(Timeout = 300_000)]
    public async Task PS_29_BR_TAL_003_una_refaccion_propuesta_rechazada_o_cancelada_responde_422_sin_efecto_y_la_autorizada_si_se_entrega()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var piezaA = await e.ProductoAsync(x.T, "TAL-NA-A", 45.19m, existencia: 10m);
        var piezaB = await e.ProductoAsync(x.T, "TAL-NA-B", 52.31m, existencia: 10m);
        var piezaC = await e.ProductoAsync(x.T, "TAL-NA-C", 61.47m, existencia: 10m);
        var piezaD = await e.ProductoAsync(x.T, "TAL-NA-D2", 73.29m, existencia: 10m);
        var ids = await AutorizadaAsync(x, x.Orden, [piezaA, piezaD, piezaB], cuantasAutoriza: 2);
        var autorizada = ids[0];
        var cancelada = ids[1];
        var rechazada = ids[2];
        // Una línea cancelada: el dato real que deja la cancelación de la línea (estado y motivo), puesto por SQL porque la ruta de cancelar solo admite mano de obra.
        await e.EjecutarAsync($"UPDATE tal_orden_linea SET estado = 'cancelada', motivo_cancelacion = 'El cliente la retiró' WHERE id = UUID_TO_BIN('{cancelada}') AND estado = 'autorizada'");
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "estado = 'cancelada'"));

        // Una línea propuesta: un presupuesto complementario con una refacción que el cliente aún no autoriza.
        var complementario = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x.Orden)}/presupuestos", x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = true, version = await VersionAsync(x, x.Orden) }, EscenarioTaller.NuevoId());
        Assert.True(complementario.Estado == HttpStatusCode.Created, complementario.Texto);
        var nueva = await e.ConClaveAsync(
            HttpMethod.Post, $"{Orden(x.Orden)}/lineas", x.Jefe,
            new { lineaId = EscenarioTaller.NuevoId(), tipo = "refaccion", conceptoId = piezaC, cantidad = 1m, version = await VersionAsync(x, x.Orden) }, EscenarioTaller.NuevoId());
        Assert.True(nueva.Estado == HttpStatusCode.Created, nueva.Texto);
        var propuesta = nueva.Cuerpo.GetProperty("lineas").EnumerateArray().Single(l => l.GetProperty("estado").GetString() == "propuesta").GetProperty("id").GetString()!;
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "estado = 'rechazada'"));
        Assert.Equal(1, await e.ContarAsync("tal_orden_linea", "estado = 'propuesta'"));

        // Las dos no autorizadas: 422 con el código de regla exacto y ningún efecto (ni movimiento, ni reserva, ni evento).
        var deLaPropuesta = await SinEfectoAsync(e, () => EntregarAsync(x, x.Orden, propuesta, 1m));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-003"), (deLaPropuesta.Estado, deLaPropuesta.Codigo));
        var deLaRechazada = await SinEfectoAsync(e, () => EntregarAsync(x, x.Orden, rechazada, 1m));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-003"), (deLaRechazada.Estado, deLaRechazada.Codigo));
        var deLaCancelada = await SinEfectoAsync(e, () => EntregarAsync(x, x.Orden, cancelada, 1m));
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "BR-TAL-003"), (deLaCancelada.Estado, deLaCancelada.Codigo));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(0, await e.ContarAsync("tal_entrega_refaccion"));

        // Control: la línea autorizada se entrega (201) y sale exactamente un movimiento.
        var control = await EntregarAsync(x, x.Orden, autorizada, 1m);
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
        Assert.Equal(1, await e.ContarAsync("tal_entrega_refaccion"));
    }

    [Fact(Timeout = 300_000)]
    public async Task PS_29_una_linea_de_otra_orden_con_el_id_de_la_orden_propia_responde_404_sin_efecto_y_su_orden_si_la_entrega()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-NA-D", 45.19m, existencia: 10m);
        var deLaOtra = (await AutorizadaAsync(x, x.Orden, [pieza], cuantasAutoriza: 1))[0];
        var (_, unidad2) = await x.M.OtraUnidadAsync("ECO-2");
        var propia = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad2))).Propiedad("id")!;
        await AceptarAsync(x, propia);
        _ = await AutorizadaAsync(x, propia, [pieza], cuantasAutoriza: 1); // la orden propia sí admite surtir: el 404 viene de la línea ajena

        // Manipular el identificador: la ruta de la orden propia con la línea de la otra.
        var cruzada = await SinEfectoAsync(e, () => EntregarAsync(x, propia, deLaOtra, 1m));
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (cruzada.Estado, cruzada.Codigo));
        Assert.Equal(0, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));

        // Control: por su propia orden esa misma línea se entrega (201), un solo movimiento.
        var control = await EntregarAsync(x, x.Orden, deLaOtra, 1m);
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
    }
}
