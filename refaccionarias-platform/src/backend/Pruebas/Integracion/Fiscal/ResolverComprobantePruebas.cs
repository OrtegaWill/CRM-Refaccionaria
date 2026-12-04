using System.Net;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Simulador;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>
/// SPEC-FIS-001 §6.1 punto 8, <c>POST /comprobantes/{id}/resolver</c> (caso 4): la única puerta manual. Permiso <c>fis.factura.cancelar</c>, observaciones, versión, bitácora e idempotencia.
/// Rutas, estados y códigos escritos aquí (L4).
/// </summary>
public sealed class ResolverComprobantePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Cancelar = "fis.factura.cancelar";

    private static string Donde(Guid id) => $"comprobante_id = UUID_TO_BIN('{id}')";

    private static Task<int> VersionAsync(MundoDeTimbrado m, Guid id) =>
        m.E.ConsultarEscalarAsync<int>($"SELECT version FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");

    private static Task<int> AtencionAsync(MundoDeTimbrado m, Guid id) =>
        m.E.ConsultarEscalarAsync<int>($"SELECT requiere_atencion FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')");

    private static Task<RespuestaHttp> ResolverAsync(MundoDeTimbrado m, Guid id, string quien, object cuerpo, string? clave = null) =>
        m.E.ConClaveAsync(HttpMethod.Post, $"/api/v1/fis/comprobantes/{id}/resolver", quien, cuerpo, clave ?? Guid.NewGuid().ToString());

    /// <summary>Envío incierto, 80 horas sin prueba: por confirmar con atención (caso 4). Si <paramref name="timbradoPorFuera"/>, el proveedor sí lo timbró; devuelve su folio fiscal.</summary>
    private static async Task<(Guid Id, string? Uuid)> CasoCuatroAsync(MundoDeTimbrado m, bool timbradoPorFuera)
    {
        var id = await m.ComprobanteAsync();
        m.Simulador.Programar(MundoDeTimbrado.Referencia(id), GuionDeTimbrado.CodigoDesconocido);
        Assert.Equal(VueltaDeCola.Siguiente, await m.VueltaAsync());
        string? uuid = null;
        if (timbradoPorFuera)
        {
            await m.TimbrarPorFueraAsync(id);
            uuid = await m.UuidDelProveedorAsync(id);
        }

        m.Simulador.ConsultaPorReferencia = false;
        m.E.Reloj.Avanzar(TimeSpan.FromHours(80));
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal(1, await AtencionAsync(m, id));
        return (id, uuid);
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto8_resolver_timbrado_con_el_folio_del_proveedor_queda_timbrado_con_bitacora_evento_e_idempotencia()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (id, uuid) = await CasoCuatroAsync(m, timbradoPorFuera: true);
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "resuelve", Cancelar);
        var bitacoraAntes = await m.E.ContarAsync("core_bitacora", "entidad = 'fis_comprobante'");
        var cuerpo = new { resultado = "timbrado", uuid, observaciones = "Visto en el portal del proveedor.", version = await VersionAsync(m, id) };

        var r = await ResolverAsync(m, id, quien, cuerpo, "clave-resolver-1");

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("timbrado", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(uuid, await m.UuidAsync(id));
        Assert.Equal("terminada", await m.ColaAsync(id));
        Assert.Equal(0, await AtencionAsync(m, id));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_xml", $"{Donde(id)} AND tipo = 'timbrado'"));
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'resolver' AND resultado = 'timbrado' AND creado_por IS NOT NULL AND mensaje = 'Visto en el portal del proveedor.'"));
        Assert.Equal(bitacoraAntes + 1, await m.E.ContarAsync("core_bitacora", "entidad = 'fis_comprobante'"));
        Assert.Equal(1, await m.E.ContarAsync("syn_bandeja_salida", "tipo = 'fis.comprobante.timbrado'"));
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));

        // La misma clave devuelve la misma respuesta y no repite nada.
        var otra = await ResolverAsync(m, id, quien, cuerpo, "clave-resolver-1");
        Assert.Equal(HttpStatusCode.OK, otra.Estado);
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'resolver'"));
        Assert.Equal(bitacoraAntes + 1, await m.E.ContarAsync("core_bitacora", "entidad = 'fis_comprobante'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto8_resolver_no_timbrado_vuelve_a_armar_y_la_cola_lo_timbra_una_sola_vez()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (id, _) = await CasoCuatroAsync(m, timbradoPorFuera: false);
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "resuelve", Cancelar);

        var r = await ResolverAsync(m, id, quien, new { resultado = "noTimbrado", observaciones = "No aparece en el portal del SAT.", version = await VersionAsync(m, id) });

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("pendiente", r.Cuerpo.GetProperty("estado").GetString());
        Assert.Equal(2, await m.E.ConsultarEscalarAsync<int>($"SELECT armado_numero FROM fis_comprobante WHERE id = UUID_TO_BIN('{id}')"));
        Assert.Equal(0, await AtencionAsync(m, id));
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'resolver' AND resultado = 'noTimbrado' AND creado_por IS NOT NULL"));

        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        Assert.Equal("timbrado", await m.EstadoAsync(id));
        Assert.Equal(2, m.Espia.Enviadas.Count);
        Assert.Equal(1, m.Simulador.VecesTimbrado(MundoDeTimbrado.Referencia(id)));
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto8_resolver_con_el_folio_de_otro_comprobante_no_lo_timbra_y_queda_con_atencion()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (id, _) = await CasoCuatroAsync(m, timbradoPorFuera: false);
        m.Simulador.ConsultaPorReferencia = true;
        var ajeno = await m.ComprobanteAsync();
        Assert.Equal(VueltaDeCola.Nada, await m.ProcesarAsync());
        var uuidAjeno = await m.UuidAsync(ajeno);
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "resuelve", Cancelar);

        var r = await ResolverAsync(m, id, quien, new { resultado = "timbrado", uuid = uuidAjeno, observaciones = "Folio equivocado.", version = await VersionAsync(m, id) });

        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal(1, await AtencionAsync(m, id));
        Assert.Equal(1, await m.E.ContarAsync("fis_comprobante_xml", $"{Donde(id)} AND tipo = 'noReconocido'"));
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante_xml", $"{Donde(id)} AND tipo = 'timbrado'"));
        Assert.Equal(1, await m.E.ContarAsync("fis_bitacora", $"{Donde(id)} AND operacion = 'resolver' AND resultado = 'noReconocido'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task Punto8_resolver_exige_permiso_datos_version_estado_y_folio_existente_sin_cambiar_nada()
    {
        using var m = await MundoDeTimbrado.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (id, _) = await CasoCuatroAsync(m, timbradoPorFuera: false);
        var quien = await EscenarioFiscal.UsuarioAsync(m.E, "resuelve", Cancelar);
        var version = await VersionAsync(m, id);
        var bien = new { resultado = "noTimbrado", observaciones = "Revisado.", version };

        // Facturar no basta: hace falta fis.factura.cancelar.
        Assert.Equal(HttpStatusCode.Forbidden, (await ResolverAsync(m, id, m.F.Admin, bien)).Estado);

        var sinObservaciones = await ResolverAsync(m, id, quien, new { resultado = "noTimbrado", observaciones = "  ", version });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (sinObservaciones.Estado, sinObservaciones.Codigo));
        var sinUuid = await ResolverAsync(m, id, quien, new { resultado = "timbrado", observaciones = "Revisado.", version });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (sinUuid.Estado, sinUuid.Codigo));
        var otroResultado = await ResolverAsync(m, id, quien, new { resultado = "cancelado", observaciones = "Revisado.", version });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (otroResultado.Estado, otroResultado.Codigo));

        var vieja = await ResolverAsync(m, id, quien, new { resultado = "noTimbrado", observaciones = "Revisado.", version = version - 1 });
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));

        var noExiste = await ResolverAsync(m, id, quien, new { resultado = "timbrado", uuid = "AAAAAAAA-BBBB-4CCC-8DDD-EEEEEEEEEEEE", observaciones = "Revisado.", version });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "fis.comprobante.no_descargado"), (noExiste.Estado, noExiste.Codigo));

        Assert.Equal(HttpStatusCode.NotFound, (await ResolverAsync(m, Guid.CreateVersion7(), quien, bien)).Estado);

        // Un comprobante pendiente (sin atención) no se resuelve a mano.
        m.Simulador.ConsultaPorReferencia = true;
        var pendiente = await m.ComprobanteAsync();
        var otro = await ResolverAsync(m, pendiente, quien, new { resultado = "noTimbrado", observaciones = "Revisado.", version = await VersionAsync(m, pendiente) });
        Assert.Equal((HttpStatusCode.Conflict, "fis.comprobante.transicion_no_valida"), (otro.Estado, otro.Codigo));

        Assert.Equal("porConfirmar", await m.EstadoAsync(id));
        Assert.Equal(version, await VersionAsync(m, id));
        Assert.Equal(0, await m.E.ContarAsync("fis_bitacora", "operacion = 'resolver'"));
        Assert.Equal(0, await m.E.ContarAsync("fis_comprobante_xml", $"{Donde(id)} AND tipo = 'noReconocido'"));
    }
}
