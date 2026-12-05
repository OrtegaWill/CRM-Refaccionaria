using System.Net;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Arranque;
using Plataforma.Caja.Contratos;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using ModulosApagados = Plataforma.Pruebas.Integracion.Transversales.ModulosApagados;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// Lecturas históricas de POS con el módulo apagado de verdad por la API (SPEC-CORE-002, D-12; DEC-212, N-13 con P1 a P9; plan C2 §4; IT-260).
/// Las 5 rutas «Sí» responden a quien puede leerlas, sin mostrar lo de otra sucursal ni de otra empresa; todo lo demás de POS (también las cajas, P5)
/// sigue en 403 <c>core.modulo.deshabilitado</c>, y la reimpresión sigue quedando en bitácora (H2, P3). Rutas y códigos con literales propios (L4).
/// Datos ficticios.
/// </summary>
public sealed class LecturaHistoricaCajaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    /// <summary>La lista aprobada de POS (DEC-212): ni una más, ni una menos.</summary>
    private static readonly string[] Aprobadas =
    [
        "/api/v1/pos/comprobantes/{documentoId:guid}",
        "/api/v1/pos/pagos/{pagoId:guid}",
        "/api/v1/pos/turnos",
        "/api/v1/pos/turnos/{id:guid}",
        "/api/v1/pos/turnos/{id:guid}/movimientos",
    ];

    private sealed record Registros(string Turno, string Documento, string Pago, string Movimiento);

    /// <summary>Un turno cerrado del lector, con una venta cobrada en efectivo y una entrada de caja.</summary>
    private static async Task<Registros> RegistrarAsync(MarcoDeCobro m, string lector, string motivo)
    {
        var e = m.E;
        var turno = await m.TurnoAbiertoAsync(lector, m.Caja1);
        var documento = EscenarioVentas.NuevoId();
        var pago = Guid.CreateVersion7();
        var vendida = await m.VenderAsync(lector, documento, 100m, [MarcoDeCobro.Pago("efectivo", 100m, id: pago)]);
        Assert.True(vendida.Estado == HttpStatusCode.Created, vendida.Texto);
        var movimiento = Guid.CreateVersion7();
        var movida = await e.MovimientoAsync(lector, turno, "entrada", 7.31m, motivo, movimiento);
        Assert.True(movida.Estado == HttpStatusCode.Created, movida.Texto);
        var version = (await e.ObtenerAsync($"/api/v1/pos/turnos/{turno}", lector)).Cuerpo.GetProperty("version").GetInt32();
        var corte = await e.CorteAsync(lector, turno, version, 107.31m);
        Assert.True(corte.Estado == HttpStatusCode.Created, corte.Texto);
        return new Registros(turno, documento, pago.ToString(), movimiento.ToString());
    }

    private static Task MoverAsync(EscenarioDeSesion e, Registros r, Guid empresa, Guid sucursal)
    {
        var destino = $"SET empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}')";
        return e.EjecutarAsync(
            $"SET foreign_key_checks = 0; UPDATE pos_turno {destino} WHERE id = UUID_TO_BIN('{r.Turno}'); UPDATE pos_pago {destino} WHERE turno_id = UUID_TO_BIN('{r.Turno}'); "
            + $"UPDATE pos_movimiento_caja {destino} WHERE turno_id = UUID_TO_BIN('{r.Turno}'); UPDATE ven_documento {destino} WHERE id = UUID_TO_BIN('{r.Documento}'); SET foreign_key_checks = 1");
    }

    private static string[] ConPermisoEnLaRuta(Registros r) => [$"/api/v1/pos/pagos/{r.Pago}", $"/api/v1/pos/comprobantes/{r.Documento}"];

    private static string[] DeUnTurno(Registros r) => [$"/api/v1/pos/turnos/{r.Turno}", $"/api/v1/pos/turnos/{r.Turno}/movimientos"];

    [Fact(Timeout = 300_000)]
    public async Task DEC_212_D_12_con_POS_apagado_las_cinco_lecturas_responden_a_quien_puede_sin_datos_ajenos_y_la_reimpresion_queda_en_bitacora()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var e = m.E;
        var lector = await e.ConPermisosAsync("lectorpos", [.. MarcoDeCobro.PermisosDeCobrador, PermisosDeCaja.CorteAutorizarDiferencia]);
        var (_, sinPermisos) = await e.UsuarioSinPermisosConSesionAsync();
        var motivo = await e.MotivoAsync(m.Admin);
        var propios = await RegistrarAsync(m, lector, motivo);
        var deOtraSucursal = await RegistrarAsync(m, lector, motivo);
        var deOtraEmpresa = await RegistrarAsync(m, lector, motivo);
        await MoverAsync(e, deOtraSucursal, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId);
        await MoverAsync(e, deOtraEmpresa, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);

        // Apagado de verdad (H4).
        await ModulosApagados.DeshabilitarAsync(e, "pos");
        Assert.Equal(1, await e.ContarAsync("core_modulo_habilitado", "modulo = 'pos' AND habilitado = 0"));

        foreach (var ruta in ConPermisoEnLaRuta(propios).Concat(DeUnTurno(propios)).Append("/api/v1/pos/turnos"))
        {
            var leida = await e.ObtenerAsync(ruta, lector);
            Assert.True(leida.Estado == HttpStatusCode.OK, $"{ruta}: {leida.Numero} {leida.Texto}");
        }

        foreach (var ruta in ConPermisoEnLaRuta(propios))
        {
            var negada = await e.ObtenerAsync(ruta, sinPermisos);
            Assert.True(negada.Estado == HttpStatusCode.Forbidden && negada.Codigo == "core.permiso.denegado", $"{ruta} sin permiso: {negada.Numero} {negada.Texto}");
        }

        // Las rutas de turnos solo piden sesión: quien no tiene permisos ve únicamente los suyos, y aquí no tiene ninguno.
        var ajenasPorPersona = await e.ObtenerAsync("/api/v1/pos/turnos", sinPermisos);
        Assert.True(ajenasPorPersona.Estado == HttpStatusCode.OK, ajenasPorPersona.Texto);
        Assert.Equal(0, ajenasPorPersona.Cuerpo.GetProperty("total").GetInt32());
        foreach (var ruta in DeUnTurno(propios))
        {
            var negada = await e.ObtenerAsync(ruta, sinPermisos);
            Assert.True(negada.Estado == HttpStatusCode.NotFound, $"{ruta} sin permiso: {negada.Numero} {negada.Texto}");
        }

        // La lista y los movimientos traen lo propio y nada de otra sucursal ni de otra empresa; el detalle ajeno es 404.
        var turnos = await e.ObtenerAsync("/api/v1/pos/turnos", lector);
        Assert.Equal(1, turnos.Cuerpo.GetProperty("total").GetInt32());
        Assert.Contains(propios.Turno, turnos.Texto, StringComparison.Ordinal);
        Assert.Contains(propios.Movimiento, (await e.ObtenerAsync($"/api/v1/pos/turnos/{propios.Turno}/movimientos", lector)).Texto, StringComparison.Ordinal);
        foreach (var ajenos in new[] { deOtraSucursal, deOtraEmpresa })
        {
            Assert.DoesNotContain(ajenos.Turno, turnos.Texto, StringComparison.Ordinal);
            foreach (var ruta in ConPermisoEnLaRuta(ajenos).Concat(DeUnTurno(ajenos)))
            {
                var ajena = await e.ObtenerAsync(ruta, lector);
                Assert.True(ajena.Estado == HttpStatusCode.NotFound, $"{ruta}: {ajena.Numero} {ajena.Texto}");
            }
        }

        // La reimpresión con el módulo apagado deja su registro, como siempre (H2, P3); leer sin copia no.
        Assert.Equal(0, await e.ContarAsync("core_bitacora", "accion = 'pos.comprobante.reimpreso'"));
        var copia = await e.ObtenerAsync($"/api/v1/pos/comprobantes/{propios.Documento}?copia=true", lector);
        Assert.True(copia.Estado == HttpStatusCode.OK && copia.Cuerpo.GetProperty("esCopia").GetBoolean(), $"{copia.Numero} {copia.Texto}");
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"accion = 'pos.comprobante.reimpreso' AND entidad_id = UUID_TO_BIN('{propios.Documento}')"));

        // Todo lo demás de POS (escrituras, aunque compartan permiso con una lectura (H1); cajas (P5); turno actual, pendientes, reembolsables y ventas en espera) sigue negado.
        Assert.Equal(19, await ModulosApagados.ExigirRutasNegadasAsync(e, lector, "pos"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "accion = 'pos.comprobante.reimpreso'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_212_las_rutas_marcadas_de_POS_son_exactamente_las_cinco_aprobadas()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

        var marcadas = e.Servicios.GetRequiredService<FuenteDeRutas>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => r.Metadata.GetMetadata<MetadatoLecturaHistorica>() is not null)
            .Select(r => "/" + r.RoutePattern.RawText!.TrimStart('/'))
            .Where(r => r.StartsWith("/api/v1/pos/", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

        Assert.Equal(Aprobadas.Order(StringComparer.Ordinal), marcadas);
    }
}
