using System.Globalization;
using System.Net;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// PS-33 y NFR-AUD-03 (IT-1021; BR-INV-003), sin Fiscal: de un movimiento de inventario, un pago y un comprobante se llega al documento, y de este al usuario y la terminal
/// de la sesión, de ida y de vuelta. Dos ventas con usuarios y PC distintos para que nada coincida por azar. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class CadenaDeTrazabilidadDeLaOperacionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string TerminalA = "terminal-de-venta-a-ficticia";
    private const string TerminalB = "terminal-de-venta-b-ficticia";

    /// <summary>Quien vende, con la sesión abierta desde su propia PC.</summary>
    private sealed record Sesion(string Usuario, string Pc, string Terminal, string Token, string Turno, string Caja);

    private sealed record Venta(string Documento, string Linea, string Folio, string Pago, int Version, Sesion Quien, decimal Total, decimal Cantidad);

    private sealed record Mundo(MarcoDeCobro M, Sesion A, Sesion B, Venta VentaA, Venta VentaB) : IDisposable
    {
        public void Dispose() => M.Dispose();
    }

    [Fact(Timeout = 300_000)]
    public async Task PS_33_NFR_AUD_03_de_movimiento_pago_y_comprobante_al_documento_al_usuario_y_a_la_terminal()
    {
        using var w = await PrepararAsync();
        var e = w.M.E;
        Assert.NotEqual(w.A.Usuario, w.B.Usuario);
        Assert.NotEqual(w.A.Pc, w.B.Pc);
        Assert.NotEqual(w.VentaA.Documento, w.VentaB.Documento);
        Assert.NotEqual(w.VentaA.Folio, w.VentaB.Folio);

        foreach (var v in new[] { w.VentaA, w.VentaB })
        {
            // Del documento a los tres eslabones: exactamente un movimiento, un pago y un folio, con el usuario y la terminal de la sesión.
            Assert.Equal(
                $"{v.Folio}|{v.Quien.Usuario}|{v.Quien.Usuario}|{v.Quien.Pc}|{v.Quien.Turno}",
                await FilasAsync(e, $"SELECT CONCAT_WS('|', folio, {Id("creado_por")}, {Id("vendedor_id")}, {Id("dispositivo_id")}, {Id("turno_id")}) FROM ven_documento WHERE id = {Bin(v.Documento)}"));
            Assert.Equal(
                $"salida_venta|ven.documento_linea|{v.Documento}|{v.Linea}|{Cantidad(v.Cantidad)}|{v.Quien.Usuario}|{v.Quien.Pc}",
                await FilasAsync(e, $"SELECT CONCAT_WS('|', tipo, origen_tipo, {Id("origen_id")}, {Id("origen_linea_id")}, cantidad, {Id("creado_por")}, {Id("dispositivo_id")}) FROM inv_movimiento WHERE origen_id = {Bin(v.Documento)}"));
            Assert.Equal(
                $"{v.Pago}|ven.documento|{v.Documento}|{Importe(v.Total)}|{v.Quien.Turno}|{v.Quien.Usuario}|{v.Quien.Pc}",
                await FilasAsync(e, $"SELECT CONCAT_WS('|', {Id("id")}, pagado_tipo, {Id("pagado_id")}, importe, {Id("turno_id")}, {Id("creado_por")}, {Id("dispositivo_id")}) FROM pos_pago WHERE pagado_id = {Bin(v.Documento)}"));

            // De vuelta: desde cada eslabón, por su llave, se llega a este documento y a ningún otro.
            Assert.Equal(
                v.Documento,
                await FilasAsync(e, $"SELECT {Id("d.id")} FROM inv_movimiento m JOIN ven_documento_linea l ON l.id = m.origen_linea_id AND l.documento_id = m.origen_id JOIN ven_documento d ON d.id = l.documento_id WHERE m.origen_linea_id = {Bin(v.Linea)}"));
            Assert.Equal(v.Documento, await FilasAsync(e, $"SELECT {Id("d.id")} FROM pos_pago p JOIN ven_documento d ON d.id = p.pagado_id WHERE p.id = {Bin(v.Pago)}"));

            // Lo mismo por HTTP: el pago dice su documento, el documento su folio, y el comprobante el folio, el cajero y la caja.
            var pago = await OkAsync(e, v.Quien, $"/api/v1/pos/pagos/{v.Pago}");
            Assert.Equal(("ven.documento", v.Documento), (pago.GetProperty("documentoTipo").GetString(), pago.GetProperty("documentoId").GetString()));
            var documento = await OkAsync(e, v.Quien, $"/api/v1/ven/documentos/{v.Documento}");
            Assert.Equal((v.Documento, v.Folio), (documento.GetProperty("id").GetString(), documento.GetProperty("folio").GetString()));
            var comprobante = await OkAsync(e, v.Quien, $"/api/v1/pos/comprobantes/{v.Documento}");
            Assert.Equal(v.Folio, comprobante.GetProperty("documento").GetProperty("folio").GetString());
            Assert.Equal(v.Total, comprobante.GetProperty("documento").GetProperty("total").GetDecimal());
            Assert.Equal(v.Total, Assert.Single(comprobante.GetProperty("pagos").EnumerateArray().ToList()).GetProperty("importe").GetDecimal());
            Assert.Equal(v.Quien.Usuario, comprobante.GetProperty("cajero").GetProperty("id").GetString());
            Assert.Equal(v.Quien.Caja, comprobante.GetProperty("caja").GetProperty("clave").GetString());
            Assert.Equal(
                v.Documento,
                await FilasAsync(e, $"SELECT {Id("id")} FROM ven_documento WHERE folio = '{comprobante.GetProperty("documento").GetProperty("folio").GetString()}'"));
        }

        // El kárdex (lo que consulta quien audita) da el mismo origen y el mismo usuario para cada salida.
        var kardex = await KardexAsync(w);
        foreach (var v in new[] { w.VentaA, w.VentaB })
        {
            var salida = Assert.Single(kardex, m => m.GetProperty("tipo").GetString() == "salida_venta" && m.GetProperty("origen").GetProperty("id").GetString() == v.Documento);
            Assert.Equal(("ven.documento_linea", v.Linea), (salida.GetProperty("origen").GetProperty("tipo").GetString(), salida.GetProperty("origen").GetProperty("lineaId").GetString()));
            Assert.Equal(v.Quien.Usuario, salida.GetProperty("usuario").GetProperty("id").GetString());
            Assert.Equal((v.Cantidad, -1), (salida.GetProperty("cantidad").GetDecimal(), salida.GetProperty("sentido").GetInt32()));
        }

        await ExigirNadaSinDocumentoAsync(e, salidas: 2, devoluciones: 0, pagos: 2);

        // Devolución de la venta A atendida desde la sesión B: su nota lleva a la venta A y guarda el usuario y la terminal de B.
        var reembolso = await DevolverAsync(w, w.VentaA, w.B);
        var nota = await FilasAsync(e, $"SELECT {Id("id")} FROM ven_devolucion WHERE documento_id = {Bin(w.VentaA.Documento)}");
        Assert.True(Guid.TryParse(nota, out _), "Debe haber exactamente una devolución de la venta A: " + nota);
        Assert.Equal(
            $"{w.VentaA.Documento}|{w.B.Usuario}|{w.B.Pc}",
            await FilasAsync(e, $"SELECT CONCAT_WS('|', {Id("documento_id")}, {Id("creado_por")}, {Id("dispositivo_id")}) FROM ven_devolucion WHERE id = {Bin(nota)}"));

        var salidaDeA = await FilasAsync(e, $"SELECT {Id("id")} FROM inv_movimiento WHERE origen_id = {Bin(w.VentaA.Documento)}");
        Assert.Equal(
            $"entrada_devolucion_cliente|1|{Cantidad(w.VentaA.Cantidad)}|ven.devolucion_linea|{nota}|{w.VentaA.Linea}|{salidaDeA}|{w.B.Usuario}|{w.B.Pc}",
            await FilasAsync(e, $"SELECT CONCAT_WS('|', tipo, sentido, cantidad, origen_tipo, {Id("origen_id")}, {Id("origen_linea_id")}, {Id("compensa_a_id")}, {Id("creado_por")}, {Id("dispositivo_id")}) FROM inv_movimiento WHERE origen_id = {Bin(nota)}"));
        Assert.Equal(
            $"ven.documento|{w.VentaA.Documento}|-100.00|{w.VentaA.Pago}|{w.B.Turno}|{w.B.Usuario}|{w.B.Pc}",
            await FilasAsync(e, $"SELECT CONCAT_WS('|', pagado_tipo, {Id("pagado_id")}, importe, {Id("compensa_a_id")}, {Id("turno_id")}, {Id("creado_por")}, {Id("dispositivo_id")}) FROM pos_pago WHERE id = {Bin(reembolso)}"));

        var conReembolso = await OkAsync(e, w.A, $"/api/v1/pos/comprobantes/{w.VentaA.Documento}?reembolso={reembolso}");
        Assert.Equal(w.VentaA.Folio, conReembolso.GetProperty("documento").GetProperty("folio").GetString());
        Assert.Equal(-100m, Assert.Single(conReembolso.GetProperty("reembolsos").EnumerateArray().ToList()).GetProperty("importe").GetDecimal());

        var entrada = Assert.Single(await KardexAsync(w), m => m.GetProperty("tipo").GetString() == "entrada_devolucion_cliente");
        Assert.Equal(("ven.devolucion_linea", nota), (entrada.GetProperty("origen").GetProperty("tipo").GetString(), entrada.GetProperty("origen").GetProperty("id").GetString()));
        Assert.Equal(salidaDeA, entrada.GetProperty("compensaAId").GetString());
        Assert.Equal((w.VentaA.Cantidad, 1), (entrada.GetProperty("cantidad").GetDecimal(), entrada.GetProperty("sentido").GetInt32()));
        Assert.Equal(w.B.Usuario, entrada.GetProperty("usuario").GetProperty("id").GetString());

        // La venta A conserva su propio usuario y terminal; la venta B no cambia.
        foreach (var v in new[] { w.VentaA, w.VentaB })
        {
            Assert.Equal(
                $"{v.Quien.Usuario}|{v.Quien.Pc}",
                await FilasAsync(e, $"SELECT CONCAT_WS('|', {Id("creado_por")}, {Id("dispositivo_id")}) FROM ven_documento WHERE id = {Bin(v.Documento)}"));
        }

        await ExigirNadaSinDocumentoAsync(e, salidas: 2, devoluciones: 1, pagos: 3);
    }

    [Fact(Timeout = 300_000)]
    public async Task BR_CORE_001_BR_CORE_002_el_comprobante_y_el_documento_de_otra_empresa_o_sucursal_no_existen_y_no_dejan_efecto()
    {
        using var w = await PrepararAsync();
        var e = w.M.E;
        var documento = w.VentaA.Documento;
        string[] rutas = [$"/api/v1/pos/comprobantes/{documento}", $"/api/v1/ven/documentos/{documento}"];

        // El documento es real; se mueve primero solo de empresa (misma sucursal) y después solo de sucursal (misma empresa).
        foreach (var (columna, ajeno, propio) in new[]
        {
            ("empresa_id", EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.EmpresaId),
            ("sucursal_id", EscenarioDeSesion.OtraSucursalId, EscenarioDeSesion.SucursalId),
        })
        {
            await MoverDocumentoAsync(e, documento, columna, ajeno);
            var antes = await FotoDeTablasAsync(e);
            foreach (var ruta in rutas)
            {
                var r = await PedirAsync(e, w.A, ruta);
                Assert.True(r.Estado == HttpStatusCode.NotFound, $"{columna} {ruta}: {r.Numero} {r.Texto}");
                Assert.Equal("core.no_existe", r.Codigo);
            }

            Assert.Equal(antes, await FotoDeTablasAsync(e));
            await MoverDocumentoAsync(e, documento, columna, propio);
            foreach (var ruta in rutas)
            {
                _ = await OkAsync(e, w.A, ruta);
            }
        }
    }

    private async Task<Mundo> PrepararAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var a = await SesionAsync(m, "vende-a", TerminalA, m.Caja1, "C1", MarcoDeCobro.PermisosDeCobrador);
        var b = await SesionAsync(
            m, "vende-b", TerminalB, m.Caja2, "C2",
            [.. EscenarioVentas.Todos.Concat(MarcoDeCobro.PermisosDeCobrador).Concat(["ven.devolucion.registrar"]).Distinct()]);
        var ventaA = await VenderAsync(m, a, 1m);
        var ventaB = await VenderAsync(m, b, 2m);
        return new Mundo(m, a, b, ventaA, ventaB);
    }

    private static async Task<Sesion> SesionAsync(MarcoDeCobro m, string nombre, string terminal, string caja, string claveDeCaja, string[] permisos)
    {
        var e = m.E;
        var pc = await e.PcAsync();
        e.Verificador.Conocer(terminal, new(pc, EscenarioDeSesion.SucursalId, EstadoDeDispositivo.Activo));
        var (usuario, _) = await e.CrearUsuarioConRolAsync(nombre, permisos);
        var inicio = await e.IniciarAsync(nombre, dispositivo: terminal);
        Assert.True(inicio.EsCorrecto && inicio.Valor.Sesion is not null, "No inició sesión desde su PC: " + nombre);
        var token = inicio.Valor.Sesion!.Tokens.TokenAcceso;
        var turno = await e.EnviarAsync(HttpMethod.Post, "/api/v1/pos/turnos", token, new { cajaId = caja, fondoInicial = 0m }, terminal);
        Assert.True(turno.Estado == HttpStatusCode.Created, turno.Texto);
        return new Sesion(usuario.Id.ToString(), pc.ToString(), terminal, token, turno.Propiedad("id")!, claveDeCaja);
    }

    /// <summary>Venta con cobro en efectivo. El identificador de la línea es distinto del documento para que no se confundan.</summary>
    private static async Task<Venta> VenderAsync(MarcoDeCobro m, Sesion quien, decimal cantidad)
    {
        var documento = Guid.CreateVersion7().ToString();
        var linea = Guid.CreateVersion7().ToString();
        var pago = Guid.CreateVersion7();
        var total = 100m * cantidad;
        var cuerpo = new
        {
            documentoId = documento,
            lineas = new[] { new { lineaId = linea, conceptoId = m.Producto, cantidad } },
            totalEsperado = total,
            aCredito = false,
            pagos = new[] { MarcoDeCobro.Pago("efectivo", total, id: pago) },
        };
        var r = await EnviarConClaveAsync(m.E, quien, "/api/v1/pos/ventas", cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return new Venta(documento, linea, r.Propiedad("folio")!, pago.ToString(), r.Cuerpo.GetProperty("version").GetInt32(), quien, total, cantidad);
    }

    /// <summary>Devuelve la venta completa con reembolso en efectivo: pide (428), el gerente aprueba y se reenvía. Devuelve el identificador del pago compensatorio.</summary>
    private static async Task<string> DevolverAsync(Mundo w, Venta venta, Sesion quien)
    {
        var e = w.M.E;
        var gerente = await e.ConPermisosAsync("gerente", "ven.devolucion.autorizar", "ven.devolucion.autorizar_fuera_de_plazo");
        await e.SerieAsync(w.M.T.Admin, "ven.devolucion");
        var motivo = Guid.CreateVersion7().ToString();
        await e.EjecutarAsync(
            "INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) VALUES "
            + $"({Bin(motivo)}, {Bin(EscenarioDeSesion.EmpresaId.ToString())}, 'DEV1021', 'Motivo de prueba', 'devolucionVenta', 1, UTC_TIMESTAMP(3))");
        var operacion = Guid.CreateVersion7().ToString();
        var pago = Guid.CreateVersion7();
        object Cuerpo(string[]? autorizaciones) => new
        {
            tipo = "devolucion",
            operacionId = operacion,
            documentoId = venta.Documento,
            motivoId = motivo,
            observaciones = "Prueba",
            version = venta.Version,
            lineas = new[] { new { lineaId = venta.Linea, cantidad = venta.Cantidad, destino = "vendible" } },
            reembolsos = new[] { new { pagoId = pago, compensaAPagoId = venta.Pago, formaPagoId = "efectivo", importe = venta.Total } },
            autorizacionIds = autorizaciones,
        };
        var pedida = await EnviarConClaveAsync(e, quien, "/api/v1/pos/reembolsos", Cuerpo(null));
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        var aprobada = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", gerente, new { motivo = "Autorizado en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var hecha = await EnviarConClaveAsync(e, quien, "/api/v1/pos/reembolsos", Cuerpo([solicitud]));
        Assert.True(hecha.Estado == HttpStatusCode.Created, hecha.Texto);
        return pago.ToString();
    }

    /// <summary>Ningún movimiento de venta o devolución ni pago sin su documento, y ni uno más de los esperados.</summary>
    private static async Task ExigirNadaSinDocumentoAsync(EscenarioDeSesion e, int salidas, int devoluciones, int pagos)
    {
        Assert.Equal(salidas, await e.ContarAsync("inv_movimiento", "tipo = 'salida_venta'"));
        Assert.Equal(devoluciones, await e.ContarAsync("inv_movimiento", "tipo = 'entrada_devolucion_cliente'"));
        Assert.Equal(pagos, await e.ContarAsync("pos_pago"));
        Assert.Equal(
            0,
            await e.ContarAsync("inv_movimiento m LEFT JOIN ven_documento d ON d.id = m.origen_id AND d.empresa_id = m.empresa_id AND d.sucursal_id = m.sucursal_id", "m.tipo = 'salida_venta' AND d.id IS NULL"));
        Assert.Equal(
            0,
            await e.ContarAsync("inv_movimiento m LEFT JOIN ven_devolucion d ON d.id = m.origen_id AND d.empresa_id = m.empresa_id AND d.sucursal_id = m.sucursal_id", "m.tipo = 'entrada_devolucion_cliente' AND d.id IS NULL"));
        Assert.Equal(
            0,
            await e.ContarAsync("pos_pago p LEFT JOIN ven_documento d ON d.id = p.pagado_id AND d.empresa_id = p.empresa_id AND d.sucursal_id = p.sucursal_id", "d.id IS NULL"));
    }

    private static async Task<List<JsonElement>> KardexAsync(Mundo w)
    {
        var r = await w.M.E.ObtenerAsync($"/api/v1/inv/movimientos?conceptoId={w.M.Producto}&almacenId={w.M.T.Almacen}", w.M.T.Admin);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("datos").EnumerateArray()];
    }

    private static Task<RespuestaHttp> PedirAsync(EscenarioDeSesion e, Sesion quien, string ruta) => e.EnviarAsync(HttpMethod.Get, ruta, quien.Token, null, quien.Terminal);

    private static async Task<JsonElement> OkAsync(EscenarioDeSesion e, Sesion quien, string ruta)
    {
        var r = await PedirAsync(e, quien, ruta);
        Assert.True(r.Estado == HttpStatusCode.OK, ruta + " " + r.Numero + " " + r.Texto);
        return r.Cuerpo;
    }

    private static Task<RespuestaHttp> EnviarConClaveAsync(EscenarioDeSesion e, Sesion quien, string ruta, object cuerpo) =>
        e.EnviarAsync(HttpMethod.Post, ruta, quien.Token, cuerpo, quien.Terminal, ("Idempotency-Key", Guid.NewGuid().ToString()));

    private static async Task MoverDocumentoAsync(EscenarioDeSesion e, string documento, string columna, Guid destino)
    {
        await e.EjecutarAsync($"UPDATE ven_documento SET {columna} = {Bin(destino.ToString())} WHERE id = {Bin(documento)}");
        await e.EjecutarAsync($"UPDATE ven_documento_linea SET {columna} = {Bin(destino.ToString())} WHERE documento_id = {Bin(documento)}");
    }

    /// <summary>Conteo y suma de comprobación de cada tabla, de todas las empresas, menos el registro de la petición.</summary>
    private static async Task<Dictionary<string, long>> FotoDeTablasAsync(EscenarioDeSesion e)
    {
        var tablas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using (var lector = await new MySqlCommand(
            "SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' AND table_name <> 'core_idempotencia'", conexion).ExecuteReaderAsync())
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

    /// <summary>Todas las filas de la consulta (una columna de texto) unidas; vacío si no hay ninguna, para que la falta falle por aserción.</summary>
    private static async Task<string> FilasAsync(EscenarioDeSesion e, string consulta)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(consulta, conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            filas.Add(lector.IsDBNull(0) ? "(nulo)" : lector.GetString(0));
        }

        return string.Join("\n", filas);
    }

    /// <summary>Un identificador como texto; el nulo se ve como «-» para que no desaparezca del renglón.</summary>
    private static string Id(string columna) => $"COALESCE(BIN_TO_UUID({columna}), '-')";

    private static string Bin(string id) => $"UUID_TO_BIN('{id}')";

    private static string Cantidad(decimal valor) => valor.ToString("0.0000", CultureInfo.InvariantCulture);

    private static string Importe(decimal valor) => valor.ToString("0.00", CultureInfo.InvariantCulture);
}
