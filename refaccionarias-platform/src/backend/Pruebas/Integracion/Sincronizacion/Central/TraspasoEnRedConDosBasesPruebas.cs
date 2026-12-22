using System.Globalization;
using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-773 (SPEC-SYN-002 §8.8; SPEC-INV-003 §5.2 y §5.3): un traspaso entre sucursales baja por <c>GET /cambios</c> con DOS bases distintas: la de la sucursal B (real, enlazada) y la
/// del central. La sucursal A se simula con el arnés (<see cref="ArnesDeAplicacion.EnviarAsync"/>): publica sus eventos al central, que los aplica y registra un cambio para B; B hace
/// latido y <c>BajarCambios</c>. Lo de B (almacén, producto) llega al central por el envío real de B. De A solo se siembran en el central su almacén y su traspaso autorizado (con los
/// controles de llaves foráneas apagados en esa sentencia: A no tiene usuarios en el central). Literales propios (L4); cantidades y costos con decimales distintivos (L42). Datos ficticios.
/// </summary>
public sealed class TraspasoEnRedConDosBasesPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Enviado = "inv.traspaso.enviado";
    private const string Recibido = "inv.traspaso.recibido";
    private const string Cerrado = "inv.traspaso.cerrado";
    private const string Registrada = "inv.solicitud_red.registrada";
    private const string Cancelada = "inv.solicitud_red.cancelada";
    private static readonly Guid A = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid B = EscenarioDeSesion.SucursalId;
    private static readonly Guid Traspaso = Guid.Parse("00000000-0000-7000-8000-0000007730a1");
    private static readonly Guid Linea = Guid.Parse("00000000-0000-7000-8000-0000007730a2");
    private static readonly Guid AlmacenA = Guid.Parse("00000000-0000-7000-8000-0000007730a3");
    private static readonly Guid Solicitud = Guid.Parse("00000000-0000-7000-8000-0000007730a4");
    private static readonly Guid Usuario = Guid.Parse("00000000-0000-7000-8000-0000007730a5");
    private static readonly DateTimeOffset Ocurrio = new(2026, 12, 21, 10, 0, 0, TimeSpan.Zero);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Fecha(DateTimeOffset f) => f.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture);

    /// <summary>La sucursal B real, el central y la sucursal A simulada, con lo mínimo sembrado.</summary>
    private sealed class Red(SucursalEnlazada p, string admin, string almacenB, Guid producto, string tokenA, IDisposable servidorA) : IAsyncDisposable
    {
        private long _secuenciaA;

        public SucursalEnlazada P { get; } = p;

        public string Admin { get; } = admin;

        public string AlmacenB { get; } = almacenB;

        public Guid Producto { get; } = producto;

        /// <summary>A publica un evento al central (envío real al central, sin pasar por una base de A) y el central lo aplica.</summary>
        public async Task PublicarAAsync(string tipo, string datos)
        {
            _secuenciaA++;
            await ArnesDeAplicacion.EnviarAsync(P.Central, tokenA, A, _secuenciaA, [new(tipo, datos, ArnesDeAplicacion.G(_secuenciaA, 0xa73))]);
            var vuelta = await P.Central.AplicarAsync(A);
            Assert.True((vuelta.Aplicadas, vuelta.Detenidas) == (1, 0), "DIAG " + tipo + " " + await P.Central.EscalarAsync("SELECT GROUP_CONCAT(CONCAT_WS(':', estado, motivo, referencia_tipo, detalle) SEPARATOR ' | ') FROM syn_revision"));
        }

        /// <summary>Latido y bajada de cambios de B, en ese orden: lo que haría la tarea de la sucursal.</summary>
        public async Task<VueltaDeCambios> BajarAsync()
        {
            Assert.Equal(VueltaDelEnlace.Enviada, await P.LatidoAsync());
            return await P.EnAlcanceAsync(s => s.GetRequiredService<BajarCambios>().EjecutarAsync(CancellationToken.None));
        }

        public Task<long> CambiosAsync(Guid sucursal, string? tipo = null) =>
            P.EnCentralAsync($"SELECT COUNT(*) FROM syn_cambio WHERE sucursal_id = {Bin(sucursal)}" + (tipo is null ? string.Empty : $" AND tipo = '{tipo}'"));

        public Task<long> EnBAsync(string consulta) => P.EnSucursalAsync(consulta);

        public async ValueTask DisposeAsync()
        {
            servidorA.Dispose();
            await P.DisposeAsync();
        }
    }

    private static async Task<Red> PrepararAsync(MySqlDesechable mysql, string migraciones)
    {
        var p = await SucursalEnlazada.CrearAsync(mysql, migraciones);

        // El catálogo de una sucursal enlazada lo administra el central: B siembra su producto y su almacén con el enlace apartado un momento (solo en la prueba).
        await p.Sucursal.EjecutarAsync($"UPDATE syn_enlace SET estado = 'revocado' WHERE id = {Bin(p.EnlaceId)}");
        var admin = await p.Sucursal.AdminAsync();
        var producto = await p.Sucursal.ProductoAsync(admin, await p.Sucursal.UnidadAsync(admin), "TR-773");
        var almacen = await p.Sucursal.AlmacenAsync(admin, "MOSTRADOR");
        await p.Sucursal.SerieAsync(admin, "inv.traspaso");
        await p.Sucursal.SerieAsync(admin, "inv.ajuste");
        await p.Sucursal.EjecutarAsync($"UPDATE syn_enlace SET estado = 'enlazado' WHERE id = {Bin(p.EnlaceId)}");

        // Los usuarios también los lleva el central: el de B existe allí (sin contraseña real) para que las filas de B que lo citan se puedan guardar.
        var usuarioDeB = await p.Sucursal.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'admin'");
        _ = await p.Central.EjecutarSqlAsync(
            "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, estado, creado_en) VALUES "
            + $"(UUID_TO_BIN('{usuarioDeB}'), {Bin(EscenarioDeSesion.OrganizacionId)}, 'admin', 'Persona admin', 'sin-contrasena', 'activo', UTC_TIMESTAMP(3))");

        // El usuario de A que pide la solicitud: el central también lo conoce.
        _ = await p.Central.EjecutarSqlAsync(
            "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, estado, creado_en) VALUES "
            + $"({Bin(Usuario)}, {Bin(EscenarioDeSesion.OrganizacionId)}, 'usuario-a', 'Persona de A', 'sin-contrasena', 'activo', UTC_TIMESTAMP(3))");

        // El catálogo es del central: la unidad de B ya existe allí (no viaja por eventos de B). Lo demás de B llega por su envío real.
        var unidad = await p.Sucursal.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM cat_unidad_medida LIMIT 1");
        _ = await p.Central.EjecutarSqlAsync(
            "INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES "
            + $"(UUID_TO_BIN('{unidad}'), {Bin(EscenarioDeSesion.EmpresaId)}, 'PZA', 'Pieza ficticia', 1, UTC_TIMESTAMP(3))");
        Assert.Equal(VueltaDelEnlace.Enviada, await p.VueltaAsync());
        var deB = await p.Central.AplicarAsync(B);
        Assert.True(deB.Detenidas == 0, "DIAG " + await p.Central.EscalarAsync("SELECT GROUP_CONCAT(CONCAT(secuencia, ':', tipo, ':', estado) SEPARATOR ' | ') FROM syn_bandeja_entrada") + " // " + await p.Central.EscalarAsync("SELECT GROUP_CONCAT(CONCAT_WS(':', estado, motivo, referencia_tipo, detalle) SEPARATOR ' | ') FROM syn_revision"));
        Assert.True(deB.Aplicadas > 0);

        // A: su enlace con token, su almacén y su traspaso autorizado hacia B (lo que A ya habría publicado antes de enviarlo).
        var (_, tokenA, servidorA) = await p.Central.EnlaceConTokenAsync(A);
        var ahora = "UTC_TIMESTAMP(3)";
        _ = await p.Central.EjecutarSqlAsync(
            "SET FOREIGN_KEY_CHECKS = 0; "
            + $"INSERT INTO inv_almacen (id, empresa_id, sucursal_id, clave, nombre, tipo, activo, creado_en) VALUES ({Bin(AlmacenA)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(A)}, 'BODEGA-A', 'Bodega de A', 'vendible', 1, {ahora}); "
            + "INSERT INTO inv_traspaso (id, empresa_id, sucursal_id, folio, almacen_origen_id, almacen_destino_id, sucursal_destino_id, solicitud_id, estado, solicitado_por, solicitado_en, creado_en, version) VALUES "
            + $"({Bin(Traspaso)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(A)}, 'TR-773', {Bin(AlmacenA)}, NULL, {Bin(B)}, NULL, 'autorizado', {Bin(Usuario)}, {ahora}, {ahora}, 2); "
            + "INSERT INTO inv_traspaso_linea (id, empresa_id, sucursal_id, traspaso_id, concepto_id, cantidad_solicitada, creado_en) VALUES "
            + $"({Bin(Linea)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(A)}, {Bin(Traspaso)}, {Bin(Guid.Parse(producto))}, 5.3725, {ahora}); "
            + "SET FOREIGN_KEY_CHECKS = 1");
        return new Red(p, admin, almacen, Guid.Parse(producto), tokenA, servidorA);
    }

    private static string CuerpoEnviado(Red r, Guid destino) =>
        "{\"traspasoId\":\"" + Traspaso + "\",\"folio\":\"TR-773\",\"sucursalDestinoId\":\"" + destino + "\",\"solicitudId\":null,\"estado\":\"enviado\",\"motivo\":null,\"enviadoEn\":\""
        + Fecha(Ocurrio) + "\",\"lineas\":[{\"lineaId\":\"" + Linea + "\",\"conceptoId\":\"" + r.Producto + "\",\"cantidadSolicitada\":5.3725,\"cantidadEnviada\":4.1875,\"costoEnvio\":2417.63}]}";

    private static string CuerpoCerrado(Red r) =>
        "{\"traspasoId\":\"" + Traspaso + "\",\"sucursalDestinoId\":\"" + B + "\",\"solicitudId\":null,\"estado\":\"cerrado\",\"ajusteId\":null,\"cerradoEn\":\"" + Fecha(Ocurrio.AddHours(1))
        + "\",\"lineas\":[{\"lineaId\":\"" + Linea + "\",\"conceptoId\":\"" + r.Producto + "\",\"cantidadEnviada\":4.1875,\"cantidadRecibida\":0,\"cantidadDanada\":0,\"diferencia\":4.1875}]}";

    /// <summary>La solicitud de A a B (A es el destino de la mercancía: publica y B la recibe).</summary>
    private static string CuerpoSolicitud(Red r, string estado) =>
        "{\"solicitudId\":\"" + Solicitud + "\",\"folio\":\"SR-773\",\"sucursalOrigenId\":\"" + B + "\",\"sucursalDestinoId\":\"" + A + "\",\"almacenDestinoId\":\"" + AlmacenA
        + "\",\"estado\":\"" + estado + "\",\"motivo\":\"Cliente espera\",\"lineas\":[{\"conceptoId\":\"" + r.Producto + "\",\"cantidad\":2.3125}],\"actorId\":\"" + Usuario + "\",\"ocurrio\":\"" + Fecha(Ocurrio) + "\"}";

    private static Task<string> LecturaDeBAsync(Red r) =>
        r.P.Sucursal.ConsultarEscalarAsync<string>(
            "SELECT CONCAT_WS('|', (SELECT COUNT(*) FROM inv_traspaso_entrante), (SELECT COUNT(*) FROM inv_traspaso_entrante_linea), (SELECT COUNT(*) FROM inv_movimiento), "
            + "(SELECT COALESCE(GROUP_CONCAT(CONCAT_WS(',', estado, version) ORDER BY id), '') FROM inv_traspaso_entrante), (SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1))");

    [Fact(Timeout = 300_000)]
    public async Task IT773_1_SPEC_SYN_002_8_8_el_envio_de_A_baja_a_B_por_el_latido_y_queda_por_recibir_sin_entrada_de_inventario()
    {
        await using var r = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);

        await r.PublicarAAsync(Enviado, CuerpoEnviado(r, B));
        Assert.Equal(1, await r.CambiosAsync(B));
        Assert.Equal(0, await r.CambiosAsync(A));

        Assert.Equal(VueltaDeCambios.Aplicados, await r.BajarAsync());

        Assert.Equal(1, await r.EnBAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(0, await r.EnBAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND cambios_detenidos IS NOT NULL"));
        Assert.Equal(1, await r.EnBAsync($"SELECT COUNT(*) FROM inv_traspaso_entrante WHERE id = {Bin(Traspaso)} AND sucursal_id = {Bin(B)} AND sucursal_origen_id = {Bin(A)} AND estado = 'enviado' AND folio_origen = 'TR-773'"));
        Assert.Equal(1, await r.EnBAsync("SELECT COUNT(*) FROM inv_traspaso_entrante_linea"));
        Assert.Equal(1, await r.EnBAsync($"SELECT COUNT(*) FROM inv_traspaso_entrante_linea WHERE concepto_id = {Bin(r.Producto)} AND cantidad_enviada = 4.1875 AND costo_envio = 2417.63 AND cantidad_recibida = 0"));

        // BR-INV-001 y BR-INV-002: hasta la recepción no hay entrada de inventario en B.
        Assert.Equal(0, await r.EnBAsync("SELECT COUNT(*) FROM inv_movimiento"));
        Assert.Equal(0, await r.EnBAsync("SELECT COUNT(*) FROM inv_saldo WHERE existencia <> 0"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT773_2_SPEC_SYN_002_8_8_repetir_la_vuelta_no_duplica_nada_en_B()
    {
        await using var r = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        await r.PublicarAAsync(Enviado, CuerpoEnviado(r, B));
        Assert.Equal(VueltaDeCambios.Aplicados, await r.BajarAsync());
        var antes = await LecturaDeBAsync(r);

        // Otra bajada, otro latido y otra bajada: el cursor ya cubre el cambio, no hay nada que aplicar.
        Assert.Equal(VueltaDeCambios.AlDia, await r.P.EnAlcanceAsync(s => s.GetRequiredService<BajarCambios>().EjecutarAsync(CancellationToken.None)));
        Assert.Equal(VueltaDeCambios.AlDia, await r.BajarAsync());

        Assert.Equal(antes, await LecturaDeBAsync(r));
        Assert.Equal(1, await r.EnBAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(1, await r.EnBAsync("SELECT COUNT(*) FROM inv_traspaso_entrante"));
        Assert.Equal(1, await r.EnBAsync("SELECT COUNT(*) FROM inv_traspaso_entrante_linea"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT773_3_SPEC_SYN_002_8_8_la_recepcion_de_B_por_su_API_sube_al_central_y_el_cambio_es_solo_para_A()
    {
        await using var r = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        await r.PublicarAAsync(Enviado, CuerpoEnviado(r, B));
        Assert.Equal(VueltaDeCambios.Aplicados, await r.BajarAsync());

        // B recibe por su API real: 3.2500 buenas y 0.5000 dañadas de las 4.1875 enviadas, en su almacén.
        var entrante = await r.P.Sucursal.ObtenerAsync($"/api/v1/inv/traspasos-entrantes/{Traspaso}", r.Admin);
        Assert.Equal(HttpStatusCode.OK, entrante.Estado);
        var linea = entrante.Cuerpo.GetProperty("lineas")[0].GetProperty("id").GetString();
        var recibida = await r.P.Sucursal.PublicarAsync(
            $"/api/v1/inv/traspasos-entrantes/{Traspaso}/recibir", r.Admin,
            new { almacenId = r.AlmacenB, lineas = new[] { new { lineaId = linea, cantidadRecibida = 3.25m, cantidadDanada = 0.5m } }, version = 1 });
        Assert.True(recibida.Estado is HttpStatusCode.OK or HttpStatusCode.Created, recibida.Texto);

        // El envío real de B (no simulado) lleva el evento al central, que lo aplica y registra un cambio para A.
        Assert.Equal(VueltaDelEnlace.Enviada, await r.P.VueltaAsync());
        var vuelta = await r.P.Central.AplicarAsync(B);
        Assert.Equal(0, vuelta.Detenidas);
        Assert.True(vuelta.Aplicadas > 0);

        Assert.Equal(1, await r.CambiosAsync(A, Recibido));
        Assert.Equal(1, await r.P.EnCentralAsync($"SELECT COUNT(*) FROM syn_cambio WHERE tipo = '{Recibido}'")); // ni para B ni para otra
        Assert.Equal(1, await r.CambiosAsync(B)); // solo el envío de antes
        Assert.Equal(1, await r.P.EnCentralAsync(
            $"SELECT COUNT(*) FROM syn_cambio WHERE tipo = '{Recibido}' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.sucursalEmisoraId')) = '{B}'"));
        Assert.Equal(3.25m, Convert.ToDecimal(await r.P.Central.EscalarAsync($"SELECT cantidad_recibida FROM inv_traspaso_linea WHERE traspaso_id = {Bin(Traspaso)}"), CultureInfo.InvariantCulture));
        Assert.Equal("recibido_parcial", (await r.P.Central.EscalarAsync($"SELECT estado FROM inv_traspaso WHERE id = {Bin(Traspaso)}"))!.ToString());
    }

    [Fact(Timeout = 300_000)]
    public async Task IT773_4_SPEC_SYN_002_8_8_el_cierre_de_A_y_la_solicitud_de_A_con_su_cancelacion_llegan_a_B_en_orden()
    {
        await using var r = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        await r.PublicarAAsync(Enviado, CuerpoEnviado(r, B));
        Assert.Equal(VueltaDeCambios.Aplicados, await r.BajarAsync());

        await r.PublicarAAsync(Cerrado, CuerpoCerrado(r));
        Assert.Equal(VueltaDeCambios.Aplicados, await r.BajarAsync());
        Assert.Equal(1, await r.EnBAsync($"SELECT COUNT(*) FROM inv_traspaso_entrante WHERE id = {Bin(Traspaso)} AND estado = 'cerrado'"));
        Assert.Equal(2, await r.EnBAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));

        // La solicitud y su cancelación se publican seguidas: bajan juntas y en ese orden, así que al final está cancelada.
        await r.PublicarAAsync(Registrada, CuerpoSolicitud(r, "solicitada"));
        await r.PublicarAAsync(Cancelada, CuerpoSolicitud(r, "cancelada"));
        Assert.Equal(VueltaDeCambios.Aplicados, await r.BajarAsync());
        Assert.Equal(1, await r.EnBAsync($"SELECT COUNT(*) FROM inv_solicitud_red_recibida WHERE id = {Bin(Solicitud)} AND sucursal_id = {Bin(B)} AND estado = 'cancelada'"));
        Assert.Equal(1, await r.EnBAsync("SELECT COUNT(*) FROM inv_solicitud_red_recibida"));
        Assert.Equal(1, await r.EnBAsync("SELECT COUNT(*) FROM inv_solicitud_red_recibida_linea WHERE cantidad = 2.3125"));
        Assert.Equal(4, await r.EnBAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(0, await r.EnBAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND cambios_detenidos IS NOT NULL"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT773_5_SPEC_SYN_002_8_8_BR_CORE_001_el_traspaso_hacia_una_sucursal_de_otra_empresa_nunca_llega_a_B()
    {
        await using var r = await PrepararAsync(MySql, RutaDeMigracionesDelProducto);
        var ajena = EscenarioDeSesion.SucursalDeOtraEmpresaId;

        // La sucursal ajena tiene enlace en el central (no revocado): sin el filtro por empresa recibiría el cambio.
        _ = await r.P.Central.EjecutarSqlAsync(
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(ajena)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, 'X1', 'Sucursal Ajena', UTC_TIMESTAMP(3)); "
            + "INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, creado_en, actualizado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, {Bin(ajena)}, 'porEnlazar', 'adoptar', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        await r.PublicarAAsync(Enviado, CuerpoEnviado(r, ajena));

        Assert.Equal(0, await r.P.EnCentralAsync("SELECT COUNT(*) FROM syn_cambio"));
        Assert.Equal(VueltaDeCambios.AlDia, await r.BajarAsync());
        Assert.Equal(0, await r.EnBAsync("SELECT COALESCE(cursor_cambios, 0) FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(0, await r.EnBAsync("SELECT COUNT(*) FROM inv_traspaso_entrante"));
    }
}
