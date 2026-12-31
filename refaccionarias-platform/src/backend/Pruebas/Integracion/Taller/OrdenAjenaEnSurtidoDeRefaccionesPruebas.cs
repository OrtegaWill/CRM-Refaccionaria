using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Taller;

/// <summary>
/// IT-1009 (acta IT-1006, filas TAL 58 y 61 a 65; SPEC-TAL-001 §6; BR-CORE-001, BR-INV-001, BR-INV-002, BR-INV-004, BR-TAL-006 a BR-TAL-012): solicitar surtido, entregar, devolver, ajustar lo
/// requerido, sustituir y completar reservas responden 404 core.no_existe y sin efecto cuando la orden es de otra sucursal o de otra empresa (misma sucursal), y ni la línea de otra orden ni la
/// de otra empresa entran por el identificador propio.
/// Cada llamada se prueba primero ajena (con datos con los que la operación sí procedería) y después como control con la orden propia. Sin efecto: filas y valores de todas las tablas, saldo,
/// reservado, movimientos y reservas de inventario, y estado y versión de la orden. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class OrdenAjenaEnSurtidoDeRefaccionesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string OrdenNoExiste = "La orden no existe.";
    private const string LineaNoExiste = "La línea no existe.";

    /// <summary>Qué se vuelve ajeno antes de la llamada.</summary>
    public enum Ajeno
    {
        Nada,
        OtraSucursal,
        OtraEmpresa,
        SoloLaOrdenDeOtraEmpresa,
        SoloLasLineasDeOtraEmpresa,
    }

    private sealed record Marco(EscenarioDeSesion E, Tienda T, MundoDeTaller M, string Jefe, string Almacenista, string Orden, string TecnicoId);

    private static string Ruta(string orden) => $"{EscenarioTaller.Ruta}/{orden}";

    private static string RutaDeLinea(string orden, string linea, string accion) => $"{Ruta(orden)}/lineas/{linea}/{accion}";

    private async Task<Marco> MarcoAsync()
    {
        var e = await EscenarioTaller.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var m = await EscenarioTaller.MundoAsync(e);
        var jefe = await e.UsuarioConLimitesAsync(
            "jefe", [.. EscenarioTaller.PermisosDelAsesor, "tal.presupuesto.elaborar", "tal.presupuesto.registrar_autorizacion", "tal.importe.consultar", "tal.refaccion.solicitar"]);
        var almacenista = await e.UsuarioConLimitesAsync("almacenista", ["tal.orden.consultar", "tal.orden.consultar_todas", "tal.refaccion.entregar", "tal.refaccion.devolver"]);
        var (mecanico, _) = await e.CrearUsuarioConRolAsync("mecanico", ["tal.orden.consultar"]);
        var tecnico = await e.PublicarAsync("/api/v1/tal/tecnicos", m.Asesor, new { usuarioId = mecanico.Id, especialidades = "Frenos" });
        Assert.True(tecnico.Estado == HttpStatusCode.Created, tecnico.Texto);
        await e.ParametroAsync(t.Admin, "tal.presupuesto_vigencia_dias", "empresa", "15");
        var x = new Marco(e, t, m, jefe, almacenista, string.Empty, tecnico.Propiedad("id")!);
        return x with { Orden = await AbrirAsync(x, m.Unidad) };
    }

    private static async Task<string> AbrirAsync(Marco x, string unidad)
    {
        var orden = (await x.M.AbiertaAsync(EscenarioTaller.Apertura(x.M.Cliente, unidad))).Propiedad("id")!;
        var motivo = await x.E.PublicarAsync($"{Ruta(orden)}/recepcion/aceptacion", x.M.Asesor, new { sinAceptacionMotivo = "Lo dejó el chofer", version = await VersionAsync(x, orden) });
        Assert.True(motivo.Estado == HttpStatusCode.OK, motivo.Texto);
        return orden;
    }

    private static async Task<int> VersionAsync(Marco x, string orden)
    {
        var r = await x.E.ObtenerAsync(Ruta(orden), x.M.Asesor);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Cuerpo.GetProperty("version").GetInt32();
    }

    /// <summary>Presupuesta, envía, autoriza todo y asigna al técnico como responsable. Devuelve los identificadores de las líneas.</summary>
    private static async Task<string[]> AutorizadaAsync(Marco x, string orden, params (string Concepto, decimal Cantidad)[] lineas)
    {
        var crear = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(orden)}/presupuestos", x.Jefe, new { presupuestoId = EscenarioTaller.NuevoId(), esComplementario = false, version = await VersionAsync(x, orden) },
            EscenarioTaller.NuevoId());
        Assert.True(crear.Estado == HttpStatusCode.Created, crear.Texto);
        var version = crear.Cuerpo.GetProperty("version").GetInt32();
        foreach (var (concepto, cantidad) in lineas)
        {
            var l = await x.E.ConClaveAsync(
                HttpMethod.Post, $"{Ruta(orden)}/lineas", x.Jefe, new { lineaId = EscenarioTaller.NuevoId(), tipo = "refaccion", conceptoId = concepto, cantidad, version = await VersionAsync(x, orden) },
                EscenarioTaller.NuevoId());
            Assert.True(l.Estado == HttpStatusCode.Created, l.Texto);
        }

        var borrador = await x.E.ObtenerAsync($"{Ruta(orden)}/presupuestos/{version}", x.Jefe);
        var enviado = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(orden)}/presupuestos/{version}/enviar", x.Jefe, new { totalEsperado = borrador.Cuerpo.GetProperty("total").GetDecimal(), version = await VersionAsync(x, orden) },
            EscenarioTaller.NuevoId());
        Assert.True(enviado.Estado == HttpStatusCode.OK, enviado.Texto);
        string[] ids = [.. enviado.Cuerpo.GetProperty("lineas").EnumerateArray().Select(l => l.GetProperty("id").GetString()!)];
        var autorizada = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(orden)}/autorizaciones", x.Jefe,
            new
            {
                autorizacionId = EscenarioTaller.NuevoId(),
                presupuestoVersion = version,
                presupuestoHuella = enviado.Propiedad("huella"),
                resultado = "total",
                lineasAutorizadas = ids,
                lineasRechazadas = Array.Empty<string>(),
                autorizo = "Chofer Ficticio",
                medio = "telefono",
                observaciones = "Por llamada",
                version = await VersionAsync(x, orden),
            },
            EscenarioTaller.NuevoId());
        Assert.True(autorizada.Estado == HttpStatusCode.Created, autorizada.Texto);
        var asignada = await x.E.ConClaveAsync(
            HttpMethod.Post, $"{Ruta(orden)}/asignaciones", x.M.Asesor,
            new { asignacionId = EscenarioTaller.NuevoId(), papel = "responsable", tecnicoId = x.TecnicoId, version = await VersionAsync(x, orden) }, EscenarioTaller.NuevoId());
        Assert.True(asignada.Estado == HttpStatusCode.Created, asignada.Texto);
        return ids;
    }

    private static Task<RespuestaHttp> PostAsync(Marco x, string ruta, string token, object cuerpo) => x.E.ConClaveAsync(HttpMethod.Post, ruta, token, cuerpo, EscenarioTaller.NuevoId());

    private static Task<RespuestaHttp> EntregarAsync(Marco x, string orden, string linea, decimal cantidad) =>
        PostAsync(x, RutaDeLinea(orden, linea, "entregas"), x.Almacenista, new { entregaId = EscenarioTaller.NuevoId(), cantidad, tecnicoId = x.TecnicoId });

    private static Task<RespuestaHttp> DevolverAsync(Marco x, string orden, string linea, string entrega, decimal cantidad) =>
        PostAsync(
            x, RutaDeLinea(orden, linea, "devoluciones"), x.Almacenista,
            new { devolucionId = EscenarioTaller.NuevoId(), entregaOriginalId = entrega, cantidad, motivo = "sobrante", condicion = "vendible", reponer = false, tecnicoId = x.TecnicoId });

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
            foto[tabla] = Convert.ToInt64(await new MySqlCommand($"SELECT COUNT(*) FROM `{tabla}`", conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture);
            await using var suma = await new MySqlCommand($"CHECKSUM TABLE `{tabla}`", conexion).ExecuteReaderAsync();
            _ = await suma.ReadAsync();
            foto[tabla + "#valores"] = suma.IsDBNull(1) ? 0 : suma.GetInt64(1);
        }

        return foto;
    }

    private static async Task<List<string>> TablasDeTallerConAsync(EscenarioDeSesion e, string columna)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            $"SELECT table_name FROM information_schema.columns WHERE table_schema = DATABASE() AND column_name = '{columna}' AND table_name LIKE 'tal\\_%'", conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            tablas.Add(lector.GetString(0));
        }

        return tablas;
    }

    /// <summary>Vuelve ajeno lo que dice <paramref name="ajeno"/>; con <paramref name="deRegreso"/> lo devuelve a la empresa y sucursal de la sesión.</summary>
    private static async Task MoverAsync(EscenarioDeSesion e, string orden, Ajeno ajeno, bool deRegreso)
    {
        var (desde, hacia) = deRegreso ? (EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.EmpresaId) : (EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraEmpresaId);
        var deEmpresa = $"SET empresa_id = UUID_TO_BIN('{hacia}') WHERE empresa_id = UUID_TO_BIN('{desde}')";
        switch (ajeno)
        {
            case Ajeno.OtraSucursal:
                // Toda la orden y sus hijos: cada tabla de TAL que tenga sucursal.
                var sucursal = deRegreso ? EscenarioDeSesion.SucursalId : EscenarioDeSesion.OtraSucursalId;
                foreach (var tabla in await TablasDeTallerConAsync(e, "sucursal_id"))
                {
                    await e.EjecutarAsync($"UPDATE {tabla} SET sucursal_id = UUID_TO_BIN('{sucursal}')");
                }

                break;
            case Ajeno.OtraEmpresa:
                // Lo mismo por empresa, sin tocar la sucursal.
                foreach (var tabla in await TablasDeTallerConAsync(e, "empresa_id"))
                {
                    await e.EjecutarAsync($"UPDATE {tabla} {deEmpresa}");
                }

                break;
            case Ajeno.SoloLaOrdenDeOtraEmpresa:
                await e.EjecutarAsync($"UPDATE tal_orden {deEmpresa} AND id = UUID_TO_BIN('{orden}')");
                break;
            case Ajeno.SoloLasLineasDeOtraEmpresa:
                await e.EjecutarAsync($"UPDATE tal_orden_linea {deEmpresa} AND orden_id = UUID_TO_BIN('{orden}')");
                break;
        }
    }

    /// <summary>Saldo, reservado vivo, movimientos y reservas de inventario (BR-INV-002 y BR-INV-004).</summary>
    private static Task<string> InventarioAsync(EscenarioDeSesion e) => e.ConsultarEscalarAsync<string>(
        "SELECT CONCAT_WS('/', (SELECT COALESCE(SUM(existencia), 0) FROM inv_saldo), (SELECT COALESCE(SUM(cantidad - cantidad_consumida), 0) FROM inv_reserva WHERE estado = 'activa'), "
        + "(SELECT COUNT(*) FROM inv_movimiento), (SELECT COUNT(*) FROM inv_reserva))");

    private static Task<string> EstadoYVersionAsync(EscenarioDeSesion e, string orden) =>
        e.ConsultarEscalarAsync<string>($"SELECT CONCAT(estado, '/', version) FROM tal_orden WHERE id = UUID_TO_BIN('{orden}')");

    /// <summary>
    /// Vuelve ajeno lo que dice <paramref name="ajeno"/>, hace la llamada y exige 404 core.no_existe, con el mensaje de lo que no existe, sin cambio alguno; después lo devuelve. El mensaje
    /// distingue la barrera de la orden de la de la línea: con la orden ajena debe cortar la primera.
    /// </summary>
    private static async Task ExigirNoExisteSinEfectoAsync(Marco x, string orden, Ajeno ajeno, Func<Task<RespuestaHttp>> llamada, string mensaje = OrdenNoExiste)
    {
        var e = x.E;
        var fotoAntes = await FotoDeTablasAsync(e);
        var inventarioAntes = await InventarioAsync(e);
        var estadoAntes = await EstadoYVersionAsync(e, orden);
        await MoverAsync(e, orden, ajeno, deRegreso: false);
        if (ajeno is Ajeno.OtraSucursal or Ajeno.OtraEmpresa or Ajeno.SoloLaOrdenDeOtraEmpresa)
        {
            // Es de verdad ajena: la orden ya no está en la empresa y sucursal de la sesión.
            Assert.Equal(0, await e.ContarAsync(
                "tal_orden", $"id = UUID_TO_BIN('{orden}') AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
        }

        RespuestaHttp r;
        try
        {
            r = await llamada();
        }
        finally
        {
            await MoverAsync(e, orden, ajeno, deRegreso: true);
        }

        Assert.True(r.Estado == HttpStatusCode.NotFound, "BR-CORE-001: lo ajeno debe responder 404, no " + r.Estado + " " + r.Texto);
        Assert.Equal("core.no_existe", r.Codigo);
        Assert.Equal(mensaje, r.Propiedad("mensaje"));
        Assert.Equal(inventarioAntes, await InventarioAsync(e));
        var fotoDespues = await FotoDeTablasAsync(e);
        // core_idempotencia guarda la respuesta de toda escritura con clave (también el 404): es el registro de la petición, no un efecto sobre la orden.
        var cambios = fotoAntes.Where(p => !p.Key.StartsWith("core_idempotencia", StringComparison.Ordinal) && fotoDespues[p.Key] != p.Value).Select(p => $"{p.Key}: {p.Value} -> {fotoDespues[p.Key]}").ToList();
        Assert.True(cambios.Count == 0, "BR-CORE-001: la petición rechazada no puede escribir nada: " + string.Join("; ", cambios));
        Assert.Equal(estadoAntes, await EstadoYVersionAsync(e, orden));
    }

    [Theory(Timeout = 300_000)]
    [InlineData(Ajeno.OtraSucursal)]
    [InlineData(Ajeno.OtraEmpresa)]
    [InlineData(Ajeno.SoloLaOrdenDeOtraEmpresa)]
    public async Task BR_CORE_001_fila_58_solicitar_surtido_con_orden_ajena_responde_404_sin_efecto(Ajeno ajeno)
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-AJS-SOL", 812.37m, existencia: 5m);
        _ = await AutorizadaAsync(x, x.Orden, (pieza, 2m));
        Task<RespuestaHttp> Solicitar() => PostAsync(x, $"{Ruta(x.Orden)}/solicitudes-surtido", x.Jefe, new { nota = "Urge" });

        await ExigirNoExisteSinEfectoAsync(x, x.Orden, ajeno, Solicitar);

        var control = await Solicitar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(1, await e.ContarAsync("tal_linea_surtido", "solicitada_en IS NOT NULL"));
    }

    [Theory(Timeout = 300_000)]
    [InlineData(Ajeno.OtraSucursal)]
    [InlineData(Ajeno.OtraEmpresa)]
    [InlineData(Ajeno.SoloLaOrdenDeOtraEmpresa)]
    public async Task BR_CORE_001_fila_61_entregar_refaccion_con_orden_ajena_responde_404_sin_salida(Ajeno ajeno)
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-AJS-ENT", 318.73m, existencia: 5m);
        var linea = (await AutorizadaAsync(x, x.Orden, (pieza, 2m)))[0];

        await ExigirNoExisteSinEfectoAsync(x, x.Orden, ajeno, () => EntregarAsync(x, x.Orden, linea, 1m));

        var control = await EntregarAsync(x, x.Orden, linea, 1m);
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'salida_consumo_orden'"));
    }

    [Theory(Timeout = 300_000)]
    [InlineData(Ajeno.OtraSucursal)]
    [InlineData(Ajeno.OtraEmpresa)]
    [InlineData(Ajeno.SoloLaOrdenDeOtraEmpresa)]
    public async Task BR_CORE_001_fila_62_devolver_refaccion_con_orden_ajena_responde_404_sin_entrada(Ajeno ajeno)
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-AJS-DEV", 251.37m, existencia: 5m, costo: 150m);
        var linea = (await AutorizadaAsync(x, x.Orden, (pieza, 3m)))[0];
        var entrega = await EntregarAsync(x, x.Orden, linea, 2m);
        Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
        var entregaId = entrega.Propiedad("entregaId")!;

        await ExigirNoExisteSinEfectoAsync(x, x.Orden, ajeno, () => DevolverAsync(x, x.Orden, linea, entregaId, 1m));

        var control = await DevolverAsync(x, x.Orden, linea, entregaId, 1m);
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.Equal(1, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_taller'"));
    }

    [Theory(Timeout = 300_000)]
    [InlineData(Ajeno.OtraSucursal)]
    [InlineData(Ajeno.OtraEmpresa)]
    [InlineData(Ajeno.SoloLaOrdenDeOtraEmpresa)]
    public async Task BR_CORE_001_fila_63_ajustar_requerido_con_orden_ajena_responde_404_sin_liberar_reserva(Ajeno ajeno)
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-AJS-AJU", 77.19m, existencia: 5m);
        var linea = (await AutorizadaAsync(x, x.Orden, (pieza, 3m)))[0];
        var cuerpo = new { cantidadNoRequerida = 1m, motivo = "Ya no hace falta", version = await VersionAsync(x, x.Orden) };
        Task<RespuestaHttp> Ajustar() => PostAsync(x, RutaDeLinea(x.Orden, linea, "ajustar-requerido"), x.Jefe, cuerpo);

        await ExigirNoExisteSinEfectoAsync(x, x.Orden, ajeno, Ajustar);

        var control = await Ajustar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(2m, control.Cuerpo.GetProperty("linea").GetProperty("reservada").GetDecimal());
    }

    [Theory(Timeout = 300_000)]
    [InlineData(Ajeno.OtraSucursal)]
    [InlineData(Ajeno.OtraEmpresa)]
    [InlineData(Ajeno.SoloLaOrdenDeOtraEmpresa)]
    public async Task BR_CORE_001_fila_64_sustituir_con_orden_ajena_responde_404_sin_mover_reservas(Ajeno ajeno)
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-AJS-SUS", 812.37m, existencia: 5m, costo: 400m);
        var equivalente = await e.ProductoAsync(x.T, "TAL-AJS-EQV", 799.41m, existencia: 5m, costo: 390m);
        var registrada = await e.PublicarAsync($"/api/v1/cat/conceptos/{pieza}/equivalencias", x.T.Admin, new { equivalenteId = equivalente, direccion = "bidireccional" });
        Assert.True(registrada.Estado == HttpStatusCode.Created, registrada.Texto);
        var linea = (await AutorizadaAsync(x, x.Orden, (pieza, 2m)))[0];
        var version = await VersionAsync(x, x.Orden);
        Task<RespuestaHttp> Sustituir() => PostAsync(
            x, RutaDeLinea(x.Orden, linea, "sustituir"), x.Jefe,
            new { sustitucionId = EscenarioTaller.NuevoId(), lineaNuevaId = EscenarioTaller.NuevoId(), conceptoId = equivalente, cantidad = 2m, motivo = "Llegó otra marca", version });

        await ExigirNoExisteSinEfectoAsync(x, x.Orden, ajeno, Sustituir);

        var control = await Sustituir();
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
        Assert.True(control.Cuerpo.GetProperty("heredaAutorizacion").GetBoolean());
    }

    [Theory(Timeout = 300_000)]
    [InlineData(Ajeno.OtraSucursal)]
    [InlineData(Ajeno.OtraEmpresa)]
    [InlineData(Ajeno.SoloLaOrdenDeOtraEmpresa)]
    public async Task BR_CORE_001_fila_65_completar_reservas_con_orden_ajena_responde_404_sin_reservar(Ajeno ajeno)
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-AJS-COM", 45.19m, existencia: 1m, costo: 20m);
        _ = await AutorizadaAsync(x, x.Orden, (pieza, 3m));
        Task<decimal> ReservadoAsync() => e.ConsultarEscalarAsync<decimal>("SELECT SUM(cantidad - cantidad_consumida) FROM inv_reserva WHERE estado = 'activa'");

        // Llega la existencia que faltaba: completar sí reservaría dos más (hay una reservada de tres, y la tarea tal.completar_reservas está apagada).
        Assert.True((await e.EntradaAsync(x.T.Admin, pieza, x.T.Almacen, 5m, 20m)).EsCorrecto);
        Assert.Equal(1m, await ReservadoAsync());
        Task<RespuestaHttp> Completar() => PostAsync(x, $"{Ruta(x.Orden)}/completar-reservas", x.Jefe, new { });

        await ExigirNoExisteSinEfectoAsync(x, x.Orden, ajeno, Completar);

        var control = await Completar();
        Assert.True(control.Estado == HttpStatusCode.OK, control.Texto);
        Assert.Equal(3m, await ReservadoAsync());
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_la_linea_de_otra_orden_con_el_identificador_propio_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-AJS-HIJ", 33.71m, existencia: 20m, costo: 10m);
        var otroConcepto = await e.ProductoAsync(x.T, "TAL-AJS-HI2", 31.73m, existencia: 20m, costo: 9m);
        _ = await AutorizadaAsync(x, x.Orden, (pieza, 2m));
        var (_, unidad) = await x.M.OtraUnidadAsync("ECO-AJENA");
        var otra = await AbrirAsync(x, unidad);
        var lineaAjena = (await AutorizadaAsync(x, otra, (pieza, 3m)))[0];
        var entrega = await EntregarAsync(x, otra, lineaAjena, 1m);
        Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
        var entregaId = entrega.Propiedad("entregaId")!;
        var version = await VersionAsync(x, x.Orden);

        await ExigirNoExisteSinEfectoAsync(x, x.Orden, Ajeno.Nada, () => EntregarAsync(x, x.Orden, lineaAjena, 1m), LineaNoExiste);
        await ExigirNoExisteSinEfectoAsync(x, x.Orden, Ajeno.Nada, () => DevolverAsync(x, x.Orden, lineaAjena, entregaId, 1m), LineaNoExiste);
        await ExigirNoExisteSinEfectoAsync(
            x, x.Orden, Ajeno.Nada, () => PostAsync(x, RutaDeLinea(x.Orden, lineaAjena, "ajustar-requerido"), x.Jefe, new { cantidadNoRequerida = 1m, motivo = "Ya no hace falta", version }), LineaNoExiste);
        await ExigirNoExisteSinEfectoAsync(
            x, x.Orden, Ajeno.Nada,
            () => PostAsync(
                x, RutaDeLinea(x.Orden, lineaAjena, "sustituir"), x.Jefe,
                new { sustitucionId = EscenarioTaller.NuevoId(), lineaNuevaId = EscenarioTaller.NuevoId(), conceptoId = otroConcepto, cantidad = 1m, motivo = "Llegó otra marca", version }),
            LineaNoExiste);

        // Control: la misma línea, por su propia orden, sí se entrega.
        var control = await EntregarAsync(x, otra, lineaAjena, 1m);
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_la_linea_de_otra_empresa_bajo_la_orden_propia_responde_404_sin_efecto()
    {
        var x = await MarcoAsync();
        using var e = x.E;
        var pieza = await e.ProductoAsync(x.T, "TAL-AJS-LEM", 33.71m, existencia: 20m, costo: 10m);
        var otroConcepto = await e.ProductoAsync(x.T, "TAL-AJS-LE2", 31.73m, existencia: 20m, costo: 9m);
        var linea = (await AutorizadaAsync(x, x.Orden, (pieza, 3m)))[0];
        var entrega = await EntregarAsync(x, x.Orden, linea, 1m);
        Assert.True(entrega.Estado == HttpStatusCode.Created, entrega.Texto);
        var entregaId = entrega.Propiedad("entregaId")!;
        var version = await VersionAsync(x, x.Orden);

        Task Exigir(Func<Task<RespuestaHttp>> llamada) => ExigirNoExisteSinEfectoAsync(x, x.Orden, Ajeno.SoloLasLineasDeOtraEmpresa, llamada, LineaNoExiste);
        await Exigir(() => EntregarAsync(x, x.Orden, linea, 1m));
        await Exigir(() => DevolverAsync(x, x.Orden, linea, entregaId, 1m));
        await Exigir(() => PostAsync(x, RutaDeLinea(x.Orden, linea, "ajustar-requerido"), x.Jefe, new { cantidadNoRequerida = 1m, motivo = "Ya no hace falta", version }));
        await Exigir(() => PostAsync(
            x, RutaDeLinea(x.Orden, linea, "sustituir"), x.Jefe,
            new { sustitucionId = EscenarioTaller.NuevoId(), lineaNuevaId = EscenarioTaller.NuevoId(), conceptoId = otroConcepto, cantidad = 1m, motivo = "Llegó otra marca", version }));

        // Control: con la línea de vuelta, se entrega.
        var control = await EntregarAsync(x, x.Orden, linea, 1m);
        Assert.True(control.Estado == HttpStatusCode.Created, control.Texto);
    }
}
