using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Ventas.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// IT-1362, AC-VEN-T10 (SPEC-VEN-001 §6.1; DEC-351 (2) y la precisión del 2026-12-30): la lista sin <c>rep.ventas.consultar</c> trae solo lo propio, el folio exacto sigue abierto a quien
/// vende y el detalle de una venta de otro vendedor exige consultar, cobrar, devolver o cancelar. Cada caso lleva el número de la ficha. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class VisibilidadDeVentasPorVendedorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Documentos = "/api/v1/ven/documentos";
    private const decimal Precio = 2417.63m;

    private sealed record Venta(string Id, string Folio, string Linea);

    private sealed record Mundo(MarcoDeCobro M, string VendedorB, string Cliente, string Producto) : IDisposable
    {
        public EscenarioDeSesion E => M.E;

        public void Dispose() => M.Dispose();
    }

    private async Task<Mundo> CrearAsync()
    {
        var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var producto = await m.E.ProductoAsync(m.T, "VIS-B", Precio, existencia: 20m);
        var b = await m.E.UsuarioAsync("vendedor-b", "ven.venta.crear");
        var cliente = await m.E.ClienteAsync(m.T, "Cliente de visibilidad");
        return new Mundo(m, b, cliente, producto);
    }

    /// <summary>Una venta confirmada por quien tiene el token; queda pendiente de cobro salvo que se pida cobrada.</summary>
    private static async Task<Venta> SembrarAsync(Mundo w, string token, bool cobrada = false)
    {
        var id = EscenarioVentas.NuevoId();
        var linea = new LineaDePrueba(w.Producto, 1m);
        var r = await w.E.VenderAsync(token, id, [linea], Precio, w.Cliente);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        if (cobrada)
        {
            var pago = await w.E.EnProcesoAsync(token, s => s.GetRequiredService<IPagosDeDocumento>().AplicarAsync(Guid.Parse(id), Guid.CreateVersion7(), Precio, CancellationToken.None));
            Assert.True(pago.EsCorrecto, pago.Error?.Codigo);
        }

        return new Venta(id, r.Propiedad("folio")!, linea.Id);
    }

    private static Task<RespuestaHttp> DetalleAsync(Mundo w, string token, string id) => w.E.ObtenerAsync($"{Documentos}/{id}", token);

    private static async Task<RespuestaHttp> DetallePermitidoAsync(Mundo w, string token, string id)
    {
        var r = await DetalleAsync(w, token, id);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(id, r.Propiedad("id"));
        return r;
    }

    private static async Task<string[]> ListaAsync(Mundo w, string token, string consulta = "")
    {
        var r = await w.E.ObtenerAsync(Documentos + consulta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("id").GetString()!).Order(StringComparer.Ordinal)];
    }

    private static string[] Ids(params Venta[] ventas) => [.. ventas.Select(v => v.Id).Order(StringComparer.Ordinal)];

    /// <summary>Como la pantalla de devoluciones: busca por folio exacto y abre lo que encontró.</summary>
    private static async Task<RespuestaHttp> AbrirPorFolioAsync(Mundo w, string token, Venta venta)
    {
        Assert.Equal(Ids(venta), await ListaAsync(w, token, "?folio=" + venta.Folio));
        return await DetallePermitidoAsync(w, token, venta.Id);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_T10_casos_1_a_6_lista_propia_folio_exacto_y_detalle_ajeno_solo_con_permiso()
    {
        using var w = await CrearAsync();
        var a = await w.E.UsuarioAsync("vendedor-a", "ven.venta.crear");
        var c = await w.E.UsuarioAsync("consulta-c", "rep.ventas.consultar");
        var deA = await SembrarAsync(w, a, cobrada: true);
        var deB = await SembrarAsync(w, w.VendedorB, cobrada: true);
        var pendienteDeB = await SembrarAsync(w, w.VendedorB);

        // 1 y 2: la lista trae solo lo propio; por folio exacto, también lo ajeno.
        Assert.Equal(Ids(deA), await ListaAsync(w, a));
        Assert.Equal(Ids(deB), await ListaAsync(w, a, "?folio=" + deB.Folio));

        // 3: lo propio se abre.
        await DetallePermitidoAsync(w, a, deA.Id);

        // 4: lo ajeno, cobrado o pendiente, es 403 con el permiso y sin ningún dato de la venta.
        foreach (var ajena in new[] { deB, pendienteDeB })
        {
            var r = await DetalleAsync(w, a, ajena.Id);
            Assert.True(r.Estado == HttpStatusCode.Forbidden, r.Texto);
            Assert.Equal("core.permiso.denegado", r.Codigo);
            Assert.Contains("rep.ventas.consultar", r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain("2417.63", r.Texto, StringComparison.Ordinal);
            Assert.DoesNotContain(ajena.Folio, r.Texto, StringComparison.Ordinal);
        }

        // 5: quien consulta las ventas ve las de todos.
        Assert.Equal(Ids(deA, deB, pendienteDeB), await ListaAsync(w, c));
        await DetallePermitidoAsync(w, c, deB.Id);

        // 6: lo que no existe, o es de otra sucursal o empresa, es 404 antes de mirar el vendedor (BR-CORE-001).
        await w.E.EjecutarAsync($"UPDATE ven_documento SET sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') WHERE id = UUID_TO_BIN('{deB.Id}')");
        await w.E.EjecutarAsync($"UPDATE ven_documento SET empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') WHERE id = UUID_TO_BIN('{pendienteDeB.Id}')");
        foreach (var id in new[] { EscenarioVentas.NuevoId(), deB.Id, pendienteDeB.Id })
        {
            var r = await DetalleAsync(w, a, id);
            Assert.True(r.Estado == HttpStatusCode.NotFound, r.Texto);
            Assert.Equal("core.no_existe", r.Codigo);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_T10_caso_7_con_pos_cobro_registrar_abre_la_pendiente_ajena_y_la_cobra()
    {
        using var w = await CrearAsync();
        var pendiente = await SembrarAsync(w, w.VendedorB);
        var cajero = await w.E.UsuarioAsync("solo-cobra", "ven.venta.crear", "pos.cobro.registrar", "pos.turno.abrir");
        await w.M.TurnoAbiertoAsync(cajero, w.M.Caja1);

        await DetallePermitidoAsync(w, cajero, pendiente.Id);

        await CobrarEnCajaAsync(w, cajero, pendiente);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_T10_caso_8_con_ven_devolucion_registrar_abre_por_folio_la_ajena_y_la_devuelve()
    {
        using var w = await CrearAsync();
        var deB = await SembrarAsync(w, w.VendedorB, cobrada: true);
        var vendedorA = await w.E.UsuarioAsync("solo-devuelve", "ven.venta.crear", "ven.devolucion.registrar");
        var correcciones = await PrepararCorreccionesAsync(w);

        var detalle = await AbrirPorFolioAsync(w, vendedorA, deB);

        await DevolverAsync(w, correcciones, vendedorA, deB, detalle);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_T10_caso_9_con_ven_venta_cancelar_abre_por_folio_la_ajena()
    {
        using var w = await CrearAsync();
        var deB = await SembrarAsync(w, w.VendedorB, cobrada: true);
        var vendedorA = await w.E.UsuarioAsync("solo-cancela", "ven.venta.crear", "ven.venta.cancelar");

        await AbrirPorFolioAsync(w, vendedorA, deB);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_VEN_T10_caso_10_los_roles_sembrados_de_cajero_y_vendedor_siguen_cobrando_devolviendo_y_solicitando_la_cancelacion()
    {
        using var w = await CrearAsync();
        var pendiente = await SembrarAsync(w, w.VendedorB);
        var porDevolver = await SembrarAsync(w, w.VendedorB, cobrada: true);
        var porCancelar = await SembrarAsync(w, w.VendedorB); // sin cobrar: la cobrada se cancela por la caja (ven.operacion.requiere_caja)
        var correcciones = await PrepararCorreccionesAsync(w);
        var cajero = await ConRolDeOrigenAsync(w.E, "cajero-sembrado", "Cajero");
        var vendedor = await ConRolDeOrigenAsync(w.E, "vendedor-sembrado", "Vendedor");
        await w.M.TurnoAbiertoAsync(cajero, w.M.Caja1);

        // Ninguno de los dos consulta las ventas de todos: su lista no trae las de B.
        Assert.Empty(await ListaAsync(w, cajero));
        Assert.Empty(await ListaAsync(w, vendedor));

        await DetallePermitidoAsync(w, cajero, pendiente.Id);
        await CobrarEnCajaAsync(w, cajero, pendiente);
        await DevolverAsync(w, correcciones, cajero, porDevolver, await AbrirPorFolioAsync(w, cajero, porDevolver));

        var detalle = await AbrirPorFolioAsync(w, vendedor, porCancelar);
        var pedida = await w.E.ConClaveAsync(
            HttpMethod.Post, $"{Documentos}/{porCancelar.Id}/cancelar", vendedor,
            new { cancelacionId = EscenarioVentas.NuevoId(), motivoId = correcciones.MotivoCancelar, observaciones = "Prueba", version = detalle.Cuerpo.GetProperty("version").GetInt32() }, null);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        Assert.False(string.IsNullOrEmpty(pedida.Propiedad("solicitudId")), pedida.Texto);
    }

    private static async Task CobrarEnCajaAsync(Mundo w, string token, Venta venta)
    {
        var cobro = await w.M.CobrarAsync(token, venta.Id, [MarcoDeCobro.Pago("efectivo", Precio)]);
        Assert.True(cobro.Estado == HttpStatusCode.Created, cobro.Texto);
        Assert.Equal(1, await w.E.ContarAsync("ven_documento", $"id = UUID_TO_BIN('{venta.Id}') AND saldo_por_pagar = 0"));
    }

    private sealed record Correcciones(string Gerente, string MotivoCancelar, string MotivoDevolver);

    private static async Task<Correcciones> PrepararCorreccionesAsync(Mundo w)
    {
        await w.E.SerieAsync(w.M.T.Admin, "ven.devolucion");
        var gerente = await w.E.UsuarioAsync("gerente-t10", "ven.devolucion.autorizar");
        var cancelar = EscenarioVentas.NuevoId();
        var devolver = EscenarioVentas.NuevoId();
        foreach (var (id, clave, tipo) in new[] { (cancelar, "CANCEL", "cancelacionVenta"), (devolver, "DEVOL", "devolucionVenta") })
        {
            await w.E.EjecutarAsync(
                "INSERT INTO core_motivo (id, empresa_id, clave, descripcion, tipo, activo, creado_en) "
                + $"VALUES (UUID_TO_BIN('{id}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{clave}', 'Motivo {clave}', '{tipo}', 1, UTC_TIMESTAMP(3))");
        }

        return new Correcciones(gerente, cancelar, devolver);
    }

    /// <summary>Devuelve como la pantalla: pide (428), otra persona aprueba y se reenvía.</summary>
    private static async Task DevolverAsync(Mundo w, Correcciones c, string token, Venta venta, RespuestaHttp detalle)
    {
        var devolucionId = EscenarioVentas.NuevoId();
        Task<RespuestaHttp> Enviar(string[]? autorizaciones) => w.E.ConClaveAsync(
            HttpMethod.Post, "/api/v1/ven/devoluciones", token,
            new
            {
                devolucionId,
                documentoId = venta.Id,
                lineas = new[] { new { lineaId = venta.Linea, cantidad = 1m, destino = "vendible" } },
                resolucion = "saldoFavor",
                motivoId = c.MotivoDevolver,
                observaciones = "Prueba",
                autorizacionIds = autorizaciones,
                version = detalle.Cuerpo.GetProperty("version").GetInt32(),
            },
            null);

        var pedida = await Enviar(null);
        Assert.True(pedida.Estado == HttpStatusCode.PreconditionRequired, pedida.Texto);
        var solicitud = pedida.Propiedad("solicitudId")!;
        var aprobada = await w.E.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", c.Gerente, new { motivo = "Autorizado en la prueba" });
        Assert.True(aprobada.Estado == HttpStatusCode.OK, aprobada.Texto);
        var registrada = await Enviar([solicitud]);
        Assert.True(registrada.Estado == HttpStatusCode.Created, registrada.Texto);
        Assert.Equal(1, await w.E.ContarAsync("ven_devolucion", $"documento_id = UUID_TO_BIN('{venta.Id}')"));
    }

    /// <summary>Un usuario de la sucursal con una copia del rol de origen que siembra la matriz (<c>permisos.md</c> §3).</summary>
    private static async Task<string> ConRolDeOrigenAsync(EscenarioDeSesion e, string usuario, string rol)
    {
        var copia = Guid.CreateVersion7();
        await e.EjecutarAsync(
            $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) SELECT UUID_TO_BIN('{copia}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '{rol} de {usuario}', 0, UTC_TIMESTAMP(3) FROM core_rol WHERE es_semilla = 1 AND nombre = '{rol}'");
        await e.EjecutarAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{copia}'), rp.permiso_id, rp.limite, UTC_TIMESTAMP(3) FROM core_rol_permiso rp JOIN core_rol r ON r.id = rp.rol_id WHERE r.es_semilla = 1 AND r.nombre = '{rol}'");
        var alta = await e.CrearUsuarioAsync(usuario);
        await e.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{alta.Id}'), UUID_TO_BIN('{copia}'), 'sucursal', UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UTC_TIMESTAMP(3))");
        await e.LiberarDelCambioDeContrasenaAsync(alta.Id);
        return await e.TokenDeAsync(usuario);
    }
}
