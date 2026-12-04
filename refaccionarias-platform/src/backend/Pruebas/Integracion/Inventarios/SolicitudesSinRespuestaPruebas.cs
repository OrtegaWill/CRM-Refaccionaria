using System.Net;
using MySqlConnector;
using Plataforma.Catalogo.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Inventarios;

/// <summary>
/// Ajustes y traspasos que se enviaron y no tuvieron respuesta (IT-167, H2; reglas duras 4 y 11): la terminal manda el identificador del documento, el reenvío con otra clave
/// de idempotencia no crea otro y la consulta por identificador dice si quedó registrado, sin revelar nada de otra empresa o sucursal.
/// </summary>
public sealed class SolicitudesSinRespuestaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private sealed record Marco(EscenarioDeSesion E, string Admin, string Solicita, string Almacen, string Destino, string Producto, string Motivo);

    /// <summary>Lo propio de cada documento, con literales (L4).</summary>
    private sealed record Documento(string Ruta, string Campo, string Tabla, string Serie, string Evento, string CodigoRepetido, string SegundoFolio);

    private static Documento De(string cual) => cual == "ajuste"
        ? new("/api/v1/inv/ajustes", "ajusteId", "inv_ajuste", "inv.ajuste", "inv.ajuste.solicitado", "inv.ajuste.ya_registrado", "AJ-00002")
        : new("/api/v1/inv/traspasos", "traspasoId", "inv_traspaso", "inv.traspaso", "inv.traspaso.solicitado", "inv.traspaso.ya_registrado", "TR-00002");

    private async Task<Marco> PrepararAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes);
        var admin = await e.AdminAsync();
        var solicita = await e.UsuarioConLimiteAsync("solicita", [PermisosDeInventarios.AjusteSolicitar, PermisosDeInventarios.TraspasoSolicitar], null);
        await e.SerieAsync(admin, "inv.ajuste");
        await e.SerieAsync(admin, "inv.traspaso");
        var almacen = await e.AlmacenAsync(admin, "BODEGA");
        var destino = await e.AlmacenAsync(admin, "MOSTRADOR");
        var producto = await e.ProductoAsync(admin, await e.UnidadAsync(admin), "SSR-1");
        var motivo = await e.MotivoAsync(admin);
        Assert.True((await e.EntradaAsync(admin, producto, almacen, 10m, 6m)).EsCorrecto);
        return new Marco(e, admin, solicita, almacen, destino, producto, motivo);
    }

    private static Dictionary<string, object?> Cuerpo(Marco m, Documento d, Guid? id, decimal cantidad = 2m)
    {
        var cuerpo = d.Campo == "ajusteId"
            ? new Dictionary<string, object?> { ["clase"] = "merma", ["almacenId"] = m.Almacen, ["motivoId"] = m.Motivo, ["lineas"] = new[] { new { conceptoId = m.Producto, sentido = -1, cantidad } } }
            : new Dictionary<string, object?> { ["almacenOrigenId"] = m.Almacen, ["almacenDestinoId"] = m.Destino, ["lineas"] = new[] { new { conceptoId = m.Producto, cantidad } } };
        if (id is not null)
        {
            cuerpo[d.Campo] = id;
        }

        return cuerpo;
    }

    private static Task<RespuestaHttp> EnviarAsync(Marco m, Documento d, object cuerpo, string? clave, string? token = null) =>
        clave is null
            ? m.E.PublicarAsync(d.Ruta, token ?? m.Solicita, cuerpo)
            : m.E.EnviarAsync(HttpMethod.Post, d.Ruta, token ?? m.Solicita, cuerpo, cabeceras: ("Idempotency-Key", clave));

    /// <summary>Documentos, líneas, eventos, bitácora, movimientos, existencia y siguiente folio: nada de esto cambia con un envío rechazado.</summary>
    private static async Task<(long, long, long, long, long, decimal, long)> HuellaAsync(Marco m, Documento d) => (
        await m.E.ContarAsync(d.Tabla),
        await m.E.ContarAsync(d.Tabla + "_linea"),
        await m.E.ContarAsync("syn_bandeja_salida"),
        await m.E.ContarAsync("core_bitacora", $"entidad = '{d.Tabla}'"),
        await m.E.ContarAsync("inv_movimiento"),
        await m.E.ExistenciaAsync(m.Producto, m.Almacen),
        await m.E.ConsultarEscalarAsync<long>($"SELECT siguiente FROM core_serie_folio WHERE tipo_documento = '{d.Serie}'"));

    [Theory(Timeout = 240_000)]
    [InlineData("ajuste")]
    [InlineData("traspaso")]
    public async Task BR_INV_009_H2_el_reenvio_con_otra_clave_no_duplica_el_documento_ni_mueve_nada(string cual)
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var d = De(cual);
        var id = Guid.CreateVersion7();
        var cuerpo = Cuerpo(m, d, id);

        // Todavía no está: la consulta lo dice.
        var antes = await e.ObtenerAsync($"{d.Ruta}/{id}", m.Solicita);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (antes.Estado, antes.Codigo));

        var primero = await EnviarAsync(m, d, cuerpo, "clave-1");
        Assert.True(primero.Estado == HttpStatusCode.Created, primero.Texto);
        Assert.Equal(id.ToString(), primero.Propiedad("id"));
        Assert.Equal($"{d.Ruta}/{id}", primero.Original.Headers.Location?.ToString());
        var huella = await HuellaAsync(m, d);
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", $"tipo = '{d.Evento}'"));

        // La respuesta se perdió y la terminal pregunta: quedó registrado.
        var consulta = await e.ObtenerAsync($"{d.Ruta}/{id}", m.Solicita);
        Assert.Equal((HttpStatusCode.OK, primero.Propiedad("folio")), (consulta.Estado, consulta.Propiedad("folio")));

        // Misma clave y cuerpo: la repetición idempotente de siempre.
        var repetido = await EnviarAsync(m, d, cuerpo, "clave-1");
        Assert.Equal((HttpStatusCode.Created, primero.Texto), (repetido.Estado, repetido.Texto));

        // Otra clave, o ninguna: ya registrado. También si lo que valía al primer envío ya no vale (otro almacén en el cuerpo).
        var cambiado = Cuerpo(m, d, id, 3m);
        cambiado[d.Campo == "ajusteId" ? "almacenId" : "almacenOrigenId"] = Guid.CreateVersion7();
        foreach (var (envio, clave) in new[] { (cuerpo, "clave-2"), (cuerpo, (string?)null), (cambiado, "clave-3") })
        {
            var otro = await EnviarAsync(m, d, envio, clave);
            Assert.True(otro.Estado == HttpStatusCode.Conflict, otro.Texto);
            Assert.Equal(d.CodigoRepetido, otro.Codigo);
        }

        Assert.Equal(huella, await HuellaAsync(m, d));

        // Sin identificador todo sigue como antes, y el folio de los rechazados no se gastó.
        var libre = await EnviarAsync(m, d, Cuerpo(m, d, null), "clave-4");
        Assert.True(libre.Estado == HttpStatusCode.Created, libre.Texto);
        Assert.NotEqual(id.ToString(), libre.Propiedad("id"));
        Assert.Equal(d.SegundoFolio, libre.Propiedad("folio"));
        await e.AssertSaldosIgualesALosMovimientosAsync();
    }

    [Theory(Timeout = 240_000)]
    [InlineData("ajuste")]
    [InlineData("traspaso")]
    public async Task H2_si_el_envio_no_quedo_la_consulta_dice_404_y_se_puede_reenviar_con_el_mismo_identificador(string cual)
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var d = De(cual);
        var id = Guid.CreateVersion7();

        var fallido = await EnviarAsync(m, d, Cuerpo(m, d, id, 0m), "clave-1");
        Assert.Equal("core.datos_invalidos", fallido.Codigo);
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"{d.Ruta}/{id}", m.Solicita)).Estado);

        var bueno = await EnviarAsync(m, d, Cuerpo(m, d, id), "clave-2");
        Assert.True(bueno.Estado == HttpStatusCode.Created, bueno.Texto);
        Assert.Equal(id.ToString(), bueno.Propiedad("id"));
        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"{d.Ruta}/{id}", m.Solicita)).Estado);

        var vacio = await EnviarAsync(m, d, Cuerpo(m, d, Guid.Empty), "clave-3");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (vacio.Estado, vacio.Codigo));
        Assert.Equal(d.Campo, vacio.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString());
        Assert.Equal(1, await e.ContarAsync(d.Tabla));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("ajuste")]
    [InlineData("traspaso")]
    public async Task H2_dos_envios_a_la_vez_con_el_mismo_identificador_crean_uno_y_el_otro_recibe_409(string cual)
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var d = De(cual);
        var id = Guid.CreateVersion7();

        Task<RespuestaHttp>[] pendientes;
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            // Con la serie retenida, los dos ya pasaron la revisión del identificador y chocan al insertar.
            await conexion.OpenAsync();
            await using var tx = await conexion.BeginTransactionAsync();
            await using (var cmd = new MySqlCommand($"SELECT id FROM core_serie_folio WHERE tipo_documento = '{d.Serie}' FOR UPDATE", conexion, tx))
            {
                _ = await cmd.ExecuteScalarAsync();
            }

            pendientes = [EnviarAsync(m, d, Cuerpo(m, d, id), "clave-a"), EnviarAsync(m, d, Cuerpo(m, d, id), "clave-b")];
            await Task.Delay(1500);
            Assert.All(pendientes, t => Assert.False(t.IsCompleted, "El envío debe esperar el candado de la serie."));
            await tx.CommitAsync();
        }

        var respuestas = await Task.WhenAll(pendientes);
        _ = Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Created);
        var otro = Assert.Single(respuestas, r => r.Estado == HttpStatusCode.Conflict);
        Assert.Equal(d.CodigoRepetido, otro.Codigo);
        Assert.Equal(1, await e.ContarAsync(d.Tabla));
        Assert.Equal(1, await e.ContarAsync(d.Tabla + "_linea"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", $"tipo = '{d.Evento}'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = '{d.Tabla}'"));
        Assert.Equal(2, await e.ConsultarEscalarAsync<long>($"SELECT siguiente FROM core_serie_folio WHERE tipo_documento = '{d.Serie}'"));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("ajuste", false)]
    [InlineData("ajuste", true)]
    [InlineData("traspaso", false)]
    [InlineData("traspaso", true)]
    public async Task BR_CORE_001_un_identificador_de_otra_empresa_o_sucursal_no_revela_nada_ni_crea_nada(string cual, bool otraEmpresa)
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var d = De(cual);
        var id = Guid.CreateVersion7();
        var primero = await EnviarAsync(m, d, Cuerpo(m, d, id), "clave-1");
        Assert.True(primero.Estado == HttpStatusCode.Created, primero.Texto);
        var folio = primero.Propiedad("folio")!;

        // El documento pasa a ser de otra sucursal (o de otra empresa): para la sesión ya no existe.
        var empresa = otraEmpresa ? EscenarioDeSesion.OtraEmpresaId : EscenarioDeSesion.EmpresaId;
        var sucursal = otraEmpresa ? EscenarioDeSesion.SucursalDeOtraEmpresaId : EscenarioDeSesion.OtraSucursalId;
        await e.EjecutarAsync($"UPDATE {d.Tabla} SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}') WHERE id = UUID_TO_BIN('{id}')");
        var huella = await HuellaAsync(m, d);

        var consulta = await e.ObtenerAsync($"{d.Ruta}/{id}", m.Admin);
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (consulta.Estado, consulta.Codigo));

        var envio = await EnviarAsync(m, d, Cuerpo(m, d, id), "clave-2");
        Assert.True(envio.Estado == HttpStatusCode.UnprocessableEntity, envio.Texto);
        Assert.Equal("core.datos_invalidos", envio.Codigo);
        Assert.Equal(d.Campo, envio.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString());
        Assert.DoesNotContain(folio, envio.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("ya_registrado", envio.Texto, StringComparison.Ordinal);
        Assert.Equal(huella, await HuellaAsync(m, d));
    }

    [Theory(Timeout = 240_000)]
    [InlineData("ajuste")]
    [InlineData("traspaso")]
    public async Task BR_CORE_003_sin_sesion_o_sin_permiso_no_se_envia_ni_se_consulta(string cual)
    {
        var m = await PrepararAsync();
        using var e = m.E;
        var d = De(cual);
        var id = Guid.CreateVersion7();
        Assert.Equal(HttpStatusCode.Created, (await EnviarAsync(m, d, Cuerpo(m, d, id), "clave-1")).Estado);
        var ajeno = await e.UsuarioConLimiteAsync("ajeno", [PermisosDeCatalogo.ProductoConsultar], null);
        var huella = await HuellaAsync(m, d);

        Assert.Equal(HttpStatusCode.Forbidden, (await EnviarAsync(m, d, Cuerpo(m, d, id), "clave-2", ajeno)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"{d.Ruta}/{id}", ajeno)).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.PublicarAsync(d.Ruta, null, Cuerpo(m, d, id))).Estado);
        Assert.Equal(HttpStatusCode.Unauthorized, (await e.ObtenerAsync($"{d.Ruta}/{id}", null)).Estado);
        Assert.Equal(huella, await HuellaAsync(m, d));
    }
}
