using System.Diagnostics;
using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Catalogo.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>Un módulo que dice que todo concepto ya tiene movimientos (lo que haría INV), para probar que la unidad no cambia (DEC-116 punto 7).</summary>
internal sealed class OperacionesSiempre : IOperacionesDeConcepto
{
    public Task<bool> TieneOperacionesAsync(Guid empresaId, Guid conceptoId, CancellationToken cancelacion) => Task.FromResult(true);
}

/// <summary>Una extensión de búsqueda (lo que haría AUT): aporta un concepto por un texto que CAT no conoce.</summary>
internal sealed class FuenteDePrueba(Guid conceptoId) : IFuenteBusqueda
{
    public string Nombre => "extension";

    public Task<IReadOnlyList<CoincidenciaDeFuente>> BuscarAsync(Guid empresaId, string texto, int limite, CancellationToken cancelacion) =>
        Task.FromResult<IReadOnlyList<CoincidenciaDeFuente>>(texto == "motor-especial" ? [new CoincidenciaDeFuente(conceptoId, "aplicación")] : []);
}

/// <summary>SPEC-CAT-001 §5.1, §6, §7 y §10 (IT-023): conceptos, códigos, costo, desactivación, historial, idempotencia, aislamiento y búsqueda.</summary>
[Collection(ColeccionEstadoGlobal.Nombre)]
public sealed class ConceptosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" };

    private Task<EscenarioDeSesion> EscenarioAsync(Action<IServiceCollection>? servicios = null) =>
        EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, Ajustes, null, servicios);

    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_001_el_codigo_interno_y_los_codigos_de_barras_son_unicos_por_empresa()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var primero = await e.ConceptoAsync(admin, unidad, "AB-1", extra: new { codigos = new[] { new { codigo = "7501", tipo = "barras" } } });
        Assert.Equal(HttpStatusCode.Created, primero.Estado);

        var repetido = await e.ConceptoAsync(admin, unidad, "ab-1");
        var barras = await e.ConceptoAsync(admin, unidad, "AB-2", extra: new { codigos = new[] { new { codigo = "7501", tipo = "barras" } } });

        Assert.Equal("cat.concepto.codigo_repetido", repetido.Codigo);
        Assert.Equal(primero.Propiedad("id"), repetido.Cuerpo.GetProperty("existente").GetProperty("id").GetString());
        Assert.Equal("cat.codigo.repetido", barras.Codigo);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, barras.Estado);
        Assert.Equal(1, await e.ContarAsync("cat_concepto"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CAT_005_un_servicio_no_maneja_existencias_y_el_tipo_concepto_se_da_de_alta_sin_existencias()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);

        var servicio = await e.ConceptoAsync(admin, unidad, "SRV-1", "servicio", extra: new { manejaExistencias = true });
        var bueno = await e.ConceptoAsync(admin, unidad, "SRV-2", "servicio", extra: new { servicio = new { precioMinimo = 50m, duracionEstimada = 90 } });
        var concepto = await e.ConceptoAsync(admin, unidad, "CON-1", "concepto");

        Assert.Equal("cat.concepto.sin_existencias", servicio.Codigo);
        Assert.Equal(HttpStatusCode.Created, bueno.Estado);
        Assert.False(bueno.Cuerpo.GetProperty("manejaExistencias").GetBoolean());
        Assert.Equal(90, bueno.Cuerpo.GetProperty("servicio").GetProperty("duracionEstimada").GetInt32());
        Assert.Equal(HttpStatusCode.Created, concepto.Estado);
        Assert.Equal("concepto", concepto.Propiedad("tipo"));
        Assert.False(concepto.Cuerpo.GetProperty("manejaExistencias").GetBoolean());
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CAT_001_9_el_costo_solo_lo_ven_y_lo_escriben_quienes_tienen_cat_costo_consultar()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var vendedor = await e.UsuarioAsync("vendedor", PermisosDeCatalogo.ProductoConsultar, PermisosDeCatalogo.ProductoAdministrar);
        var unidad = await e.UnidadAsync(admin);
        var id = await e.ConceptoOkAsync(admin, unidad, "C-1", costo: 55.5m);

        var conCosto = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}", admin);
        var sinCosto = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}", vendedor);
        var escribe = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", vendedor, new { costoReferencia = 1m, version = 1 });
        var lista = await e.ObtenerAsync("/api/v1/cat/conceptos", vendedor);

        Assert.Equal(55.5m, conCosto.Importe("costoReferencia"));
        Assert.False(sinCosto.Cuerpo.TryGetProperty("costoReferencia", out _));
        Assert.DoesNotContain("55.5", lista.Texto, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.Forbidden, escribe.Estado);
        Assert.Equal("core.permiso.denegado", escribe.Codigo);
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CAT_001_9_costoReferencia_null_borra_el_costo_solo_con_cat_costo_consultar_y_sin_el_permiso_se_ignora()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var vendedor = await e.UsuarioAsync("vendedor", PermisosDeCatalogo.ProductoConsultar, PermisosDeCatalogo.ProductoAdministrar);
        var unidad = await e.UnidadAsync(admin);
        var id = await e.ConceptoOkAsync(admin, unidad, "C-NULL", costo: 55.5m);

        // Sin cat.costo.consultar, null no cambia el costo ni lo revela.
        var sinPermiso = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", vendedor, new { costoReferencia = (decimal?)null, version = 1 });
        Assert.Equal(HttpStatusCode.OK, sinPermiso.Estado);
        Assert.False(sinPermiso.Cuerpo.TryGetProperty("costoReferencia", out _));
        var tras = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}", admin);
        Assert.Equal(55.5m, tras.Importe("costoReferencia"));

        // Con el permiso, null borra el costo: la respuesta ya no lo trae.
        var version = tras.Cuerpo.GetProperty("version").GetInt32();
        var conPermiso = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { costoReferencia = (decimal?)null, version });
        Assert.Equal(HttpStatusCode.OK, conPermiso.Estado);
        Assert.False(conPermiso.Cuerpo.TryGetProperty("costoReferencia", out _));
        var final = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}", admin);
        Assert.False(final.Cuerpo.TryGetProperty("costoReferencia", out _));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_7_la_unidad_de_medida_no_cambia_si_el_concepto_tiene_movimientos()
    {
        using var e = await EscenarioAsync(s => s.AddScoped<IOperacionesDeConcepto, OperacionesSiempre>());
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var otra = await e.UnidadAsync(admin, "KG");
        var id = await e.ConceptoOkAsync(admin, unidad, "U-1");

        var cambio = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { unidadMedidaId = otra, version = 1 });
        var mismo = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { nombre = "Otro nombre", version = 1 });

        Assert.Equal("cat.concepto.cambio_unidad_con_operaciones", cambio.Codigo);
        Assert.Equal(HttpStatusCode.OK, mismo.Estado);
        Assert.Equal(1, await e.ContarAsync("cat_concepto", $"unidad_medida_id = UUID_TO_BIN('{unidad}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_115_4_el_codigo_y_el_tipo_no_cambian_y_desactivar_y_reactivar_dejan_bitacora_y_evento()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var id = await e.ConceptoOkAsync(admin, unidad, "D-1");

        var cambiaCodigo = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { codigo = "D-2", tipo = "servicio", nombre = "Nuevo", version = 1 });
        var sinMotivo = await e.PublicarAsync($"/api/v1/cat/conceptos/{id}/desactivar", admin, new { version = 2 });
        var baja = await e.PublicarAsync($"/api/v1/cat/conceptos/{id}/desactivar", admin, new { motivo = "Descontinuado por el proveedor", version = 2 });
        var otraVez = await e.PublicarAsync($"/api/v1/cat/conceptos/{id}/desactivar", admin, new { motivo = "x", version = 3 });
        var enLista = await e.ObtenerAsync("/api/v1/cat/conceptos", admin);
        var reactivado = await e.PublicarAsync($"/api/v1/cat/conceptos/{id}/reactivar", admin, new { version = 3 });

        Assert.Equal(HttpStatusCode.OK, cambiaCodigo.Estado);
        Assert.Equal("D-1", cambiaCodigo.Propiedad("codigo"));
        Assert.Equal("producto", cambiaCodigo.Propiedad("tipo"));
        Assert.Equal("cat.concepto.motivo_requerido", sinMotivo.Codigo);
        Assert.Equal("inactivo", baja.Propiedad("estado"));
        Assert.Equal("cat.concepto.transicion_invalida", otraVez.Codigo);
        Assert.Equal(HttpStatusCode.Conflict, otraVez.Estado);
        Assert.Equal(0, enLista.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal("activo", reactivado.Propiedad("estado"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'cat_concepto' AND accion = 'desactivar' AND valores_nuevos LIKE '%Descontinuado%'"));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", "entidad = 'cat_concepto' AND accion = 'alta'"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'cat.concepto.creado'"));
        Assert.Equal(3, await e.ContarAsync("syn_bandeja_salida", "tipo = 'cat.concepto.actualizado'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task IT_870_H3_sin_estado_salen_los_no_inactivos_con_inactivo_solo_el_inactivo_y_con_todos_los_tres()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        _ = await e.ConceptoOkAsync(admin, unidad, "EST-ACT");
        var descontinuado = await e.ConceptoOkAsync(admin, unidad, "EST-DES");
        var inactivo = await e.ConceptoOkAsync(admin, unidad, "EST-INA");
        await e.EjecutarAsync($"UPDATE cat_concepto SET estado = 'descontinuado' WHERE id = UUID_TO_BIN('{descontinuado}')");
        await e.EjecutarAsync($"UPDATE cat_concepto SET estado = 'inactivo' WHERE id = UUID_TO_BIN('{inactivo}')");

        async Task<string[]> Codigos(string consulta)
        {
            var r = await e.ObtenerAsync("/api/v1/cat/conceptos" + consulta, admin);
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            return r.Cuerpo.GetProperty("datos").EnumerateArray().Select(d => d.GetProperty("codigo").GetString()!).Order(StringComparer.Ordinal).ToArray();
        }

        Assert.Equal(new[] { "EST-ACT", "EST-DES" }, await Codigos(""));
        Assert.Equal(new[] { "EST-INA" }, await Codigos("?estado=inactivo"));
        Assert.Equal(new[] { "EST-ACT", "EST-DES", "EST-INA" }, await Codigos("?estado=todos"));
        var otro = await e.ObtenerAsync("/api/v1/cat/conceptos?estado=otro", admin);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, otro.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CAT_001_8_un_concepto_sustituido_trae_su_sustituto_y_no_forma_ciclos()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var viejo = await e.ConceptoOkAsync(admin, unidad, "V-1");
        var nuevo = await e.ConceptoOkAsync(admin, unidad, "V-2");

        var sinSustituto = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{viejo}", admin, new { estado = "sustituido", version = 1 });
        var sustituido = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{viejo}", admin, new { estado = "sustituido", sustitutoId = nuevo, version = 1 });
        var ciclo = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{nuevo}", admin, new { estado = "sustituido", sustitutoId = viejo, version = 1 });
        var ellaMisma = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{nuevo}", admin, new { estado = "sustituido", sustitutoId = nuevo, version = 1 });
        var lectura = await e.ObtenerAsync($"/api/v1/cat/conceptos/{viejo}", admin);

        Assert.Equal("cat.concepto.sustituto_requerido", sinSustituto.Codigo);
        Assert.Equal(HttpStatusCode.OK, sustituido.Estado);
        Assert.Equal("cat.concepto.sustituto_no_valido", ciclo.Codigo);
        Assert.Equal("cat.concepto.sustituto_no_valido", ellaMisma.Codigo);
        Assert.Equal("V-2", lectura.Cuerpo.GetProperty("sustituto").GetProperty("codigo").GetString());
    }

    [Theory(Timeout = 180_000)]
    [InlineData(false)]
    [InlineData(true)]
    public async Task H8_SPEC_CAT_001_5_1_dos_ediciones_a_la_vez_no_forman_un_ciclo_de_sustitutos(bool conClave)
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var a = await e.ConceptoOkAsync(admin, unidad, "CIC-A");
        var b = await e.ConceptoOkAsync(admin, unidad, "CIC-B");
        var c = await e.ConceptoOkAsync(admin, unidad, "CIC-C");
        var d = await e.ConceptoOkAsync(admin, unidad, "CIC-D");
        Task<RespuestaHttp> SustituirAsync(string viejo, string nuevo) => e.EnviarAsync(
            HttpMethod.Put, $"/api/v1/cat/conceptos/{viejo}", admin, new { estado = "sustituido", sustitutoId = nuevo, version = 1 },
            cabeceras: conClave ? [("Idempotency-Key", Guid.NewGuid().ToString())] : []);
        Assert.Equal(HttpStatusCode.OK, (await SustituirAsync(b, c)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await SustituirAsync(d, a)).Estado);

        // Una conexión ajena retiene el primer eslabón de cada cadena (B y D). Se suelta cuando las dos ediciones ya bloquearon su propia fila (A y C): desde ahí cada una
        // necesita la fila de la otra y la base siempre detecta el bloqueo mutuo, sin depender de cuál llega primero.
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        foreach (var id in new[] { b, d })
        {
            await using var retener = new MySqlCommand($"SELECT COUNT(*) FROM cat_concepto WHERE id = UUID_TO_BIN('{id}') FOR UPDATE", conexion, transaccion);
            _ = await retener.ExecuteScalarAsync();
        }

        var primera = SustituirAsync(a, b);
        var segunda = SustituirAsync(c, d);
        await EsperarBloqueadaAsync(e, a);
        await EsperarBloqueadaAsync(e, c);
        await transaccion.CommitAsync();
        var respuestas = await Task.WhenAll(primera, segunda).WaitAsync(TimeSpan.FromSeconds(90));

        _ = Assert.Single(respuestas, r => r.Estado == HttpStatusCode.OK);
        var perdedora = Assert.Single(respuestas, r => r.Estado != HttpStatusCode.OK);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, perdedora.Estado);
        Assert.Equal("cat.concepto.sustituto_no_valido", perdedora.Codigo);
        Assert.Equal(3, await e.ContarAsync("cat_concepto", "sustituto_id IS NOT NULL"));
    }

    /// <summary>Espera a que otra transacción tenga bloqueada la fila del concepto.</summary>
    private static async Task EsperarBloqueadaAsync(EscenarioDeSesion e, string id)
    {
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        for (var intento = 0; intento < 300; intento++)
        {
            try
            {
                await using var probar = new MySqlCommand($"SELECT COUNT(*) FROM cat_concepto WHERE id = UUID_TO_BIN('{id}') FOR UPDATE NOWAIT", conexion);
                _ = await probar.ExecuteScalarAsync();
            }
            catch (MySqlException)
            {
                return;
            }

            await Task.Delay(100);
        }

        Assert.Fail("La edición no llegó a bloquear su fila.");
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_CAT_001_5_1_una_version_vieja_responde_409_y_un_DELETE_responde_405()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var id = await e.ConceptoOkAsync(admin, unidad, "VER-1");
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { nombre = "A", version = 1 })).Estado);

        var vieja = await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { nombre = "B", version = 1 });
        var borrar = await e.EliminarAsync($"/api/v1/cat/conceptos/{id}", admin);

        Assert.Equal(HttpStatusCode.Conflict, vieja.Estado);
        Assert.Equal("core.version_obsoleta", vieja.Codigo);
        Assert.Equal(HttpStatusCode.MethodNotAllowed, borrar.Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task ADR_011_la_misma_clave_con_el_mismo_cuerpo_repite_la_respuesta_y_con_otro_cuerpo_responde_422()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var cuerpo = new { tipo = "producto", codigo = "I-1", nombre = "Uno", unidadMedidaId = unidad };

        var uno = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/cat/conceptos", admin, cuerpo, "clave-1");
        var dos = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/cat/conceptos", admin, cuerpo, "clave-1");
        var otro = await e.ConClaveAsync(HttpMethod.Post, "/api/v1/cat/conceptos", admin, new { tipo = "producto", codigo = "I-2", nombre = "Dos", unidadMedidaId = unidad }, "clave-1");

        Assert.Equal(HttpStatusCode.Created, uno.Estado);
        Assert.Equal(HttpStatusCode.Created, dos.Estado);
        Assert.Equal(uno.Propiedad("id"), dos.Propiedad("id"));
        Assert.Equal("core.idempotencia.cuerpo_distinto", otro.Codigo);
        Assert.Equal(1, await e.ContarAsync("cat_concepto"));
        Assert.Equal(1, await e.ContarAsync("syn_bandeja_salida", "tipo = 'cat.concepto.creado'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task BR_CORE_001_un_concepto_de_otra_empresa_responde_404_y_sin_permiso_403()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var sinPermiso = await e.UsuarioAsync("sin", PermisosDeCatalogo.PrecioConsultar);
        var unidad = await e.UnidadAsync(admin);
        var propio = await e.ConceptoOkAsync(admin, unidad, "P-1");
        await using (var alcance = e.Servicios.CreateAsyncScope())
        {
            var s = alcance.ServiceProvider;
            var ajeno = Guid.NewGuid();
            var unidadAjena = Guid.NewGuid();
            await e.EjecutarAsync(
                $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES (UUID_TO_BIN('{unidadAjena}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'X', 'Otra', UTC_TIMESTAMP(3))");
            await e.EjecutarAsync(
                "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
                + $"VALUES (UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'producto', 'AJENO', 'Ajeno', UUID_TO_BIN('{unidadAjena}'), 1, 'activo', UTC_TIMESTAMP(3))");

            Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/cat/conceptos/{ajeno}", admin)).Estado);
            Assert.Equal(HttpStatusCode.NotFound, (await e.ReemplazarAsync($"/api/v1/cat/conceptos/{ajeno}", admin, new { nombre = "x", version = 1 })).Estado);
            Assert.Equal(0, (await e.ObtenerAsync("/api/v1/cat/conceptos?q=AJENO", admin)).Cuerpo.GetProperty("total").GetInt32());
            var miCodigoEnOtra = await s.GetRequiredService<IConceptos>().BuscarPorCodigoAsync(EscenarioDeSesion.EmpresaId, "AJENO", default);
            Assert.Null(miCodigoEnOtra);
        }

        Assert.Equal(HttpStatusCode.OK, (await e.ObtenerAsync($"/api/v1/cat/conceptos/{propio}", admin)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.ObtenerAsync($"/api/v1/cat/conceptos/{propio}", sinPermiso)).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await e.PublicarAsync("/api/v1/cat/conceptos", sinPermiso, new { })).Estado);
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_CAT_014_el_historial_muestra_el_cambio_de_costo_y_de_precio_con_valor_anterior_y_nuevo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var sinCosto = await e.UsuarioAsync("vendedor", PermisosDeCatalogo.ProductoConsultar);
        var unidad = await e.UnidadAsync(admin);
        var id = await e.ConceptoOkAsync(admin, unidad, "H-1", costo: 10m);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync($"/api/v1/cat/conceptos/{id}", admin, new { costoReferencia = 12m, nombre = "Renombrado", version = 1 })).Estado);
        var lista = await e.ListaAsync(admin);
        _ = await e.PrecioAsync(admin, id, lista, 30m);

        var completo = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}/historial", admin);
        var parcial = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}/historial", sinCosto);
        var soloCosto = await e.ObtenerAsync($"/api/v1/cat/conceptos/{id}/historial?tipo=costo", admin);

        var filas = completo.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        var costo = filas.Single(f => f.GetProperty("tipo").GetString() == "costo");
        Assert.Equal("10.0", costo.GetProperty("valorAnterior").GetString());
        Assert.Equal("12.0", costo.GetProperty("valorNuevo").GetString());
        Assert.Contains(filas, f => f.GetProperty("tipo").GetString() == "precio" && f.GetProperty("valorNuevo").GetString() == "30");
        Assert.DoesNotContain("costo", parcial.Texto.Replace("costoReferencia", "x", StringComparison.Ordinal), StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"costoReferencia\"", parcial.Texto, StringComparison.Ordinal);
        Assert.Single(soloCosto.Cuerpo.GetProperty("datos").EnumerateArray());
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_10_la_importacion_simulada_no_aplica_y_la_real_es_todo_o_nada()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        _ = await e.ListaAsync(admin, "MOSTRADOR");
        var bueno = "codigo,nombre,tipo,unidad,costo_referencia,codigo_barras,lista,precio\nI-1,Balata,producto,PZA,40,7000001,MOSTRADOR,90\nI-2,Disco,producto,PZA,60,,MOSTRADOR,120\n";
        var malo = bueno + "I-1,Repetida,producto,PZA,,,,\nI-3,Sin unidad,producto,NOEXISTE,,,,\nI-4,Barras repetido,producto,PZA,,7000001,,\nI-5,Negativo,producto,PZA,,,MOSTRADOR,-5\n";

        var simulada = await Importar(e, admin, bueno, simular: true);
        Assert.True(simulada.Estado == HttpStatusCode.Created, simulada.Texto);
        Assert.Equal("simulada", simulada.Propiedad("estado"));
        Assert.Equal(2, simulada.Cuerpo.GetProperty("conceptosCreados").GetInt32());
        Assert.Equal(0, await e.ContarAsync("cat_concepto"));

        var sinHuella = await Importar(e, admin, bueno, simular: false);
        Assert.Equal("cat.importacion.simulacion_requerida", sinHuella.Codigo);
        var otraHuella = await Importar(e, admin, bueno, simular: false, huella: simulada.Propiedad("huella") + "x");
        Assert.Equal("cat.importacion.simulacion_obsoleta", otraHuella.Codigo);
        Assert.Equal(0, await e.ContarAsync("cat_concepto"));
        var huellaMala = (await Importar(e, admin, malo, simular: true)).Propiedad("huella");

        var conErrores = await Importar(e, admin, malo, simular: false, huella: huellaMala);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, conErrores.Estado);
        Assert.Equal("cat.importacion.con_errores", conErrores.Codigo);
        Assert.Equal(0, await e.ContarAsync("cat_concepto"));
        Assert.Equal(0, await e.ContarAsync("cat_precio"));
        var detalle = await e.ObtenerAsync($"/api/v1/cat/importaciones/{conErrores.Propiedad("importacionId")}", admin);
        var codigos = detalle.Cuerpo.GetProperty("errores").EnumerateArray().Select(x => x.GetProperty("codigo").GetString()).ToList();
        Assert.Contains("cat.importacion.fila_repetida", codigos);
        Assert.Contains("cat.concepto.referencia_no_valida", codigos);
        Assert.Contains("cat.codigo.repetido", codigos);
        Assert.Contains("cat.precio.negativo", codigos);

        var simuladaMala = await Importar(e, admin, malo, simular: true);
        Assert.Equal(HttpStatusCode.Created, simuladaMala.Estado);
        Assert.Equal(4, simuladaMala.Cuerpo.GetProperty("filasConError").GetInt32());

        var aplicada = await Importar(e, admin, bueno, simular: false, huella: simulada.Propiedad("huella"));
        Assert.Equal(HttpStatusCode.Created, aplicada.Estado);
        Assert.Equal("aplicada", aplicada.Propiedad("estado"));
        Assert.Equal(2, await e.ContarAsync("cat_concepto"));
        Assert.Equal(2, await e.ContarAsync("cat_precio"));
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var csvNuevo = bueno.Replace("90", "95", StringComparison.Ordinal);
        var huellaNueva = (await Importar(e, admin, csvNuevo, simular: true)).Propiedad("huella");
        var otraVez = await Importar(e, admin, csvNuevo, simular: false, huella: huellaNueva);
        Assert.True(otraVez.Estado == HttpStatusCode.Created, otraVez.Texto);
        Assert.Equal(0, otraVez.Cuerpo.GetProperty("conceptosCreados").GetInt32());
        Assert.Equal(2, otraVez.Cuerpo.GetProperty("conceptosActualizados").GetInt32());
        Assert.Equal(2, await e.ContarAsync("cat_concepto"));
        Assert.Equal(3, await e.ContarAsync("cat_precio"));
        Assert.Equal(7, await e.ContarAsync("cat_importacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_10_la_importacion_rechaza_un_archivo_que_no_es_la_plantilla()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");

        var columna = await Importar(e, admin, "codigo,cosa\nX,1\n", simular: true);
        var vacio = await Importar(e, admin, string.Empty, simular: true);
        var grande = await Importar(e, admin, "codigo\n" + string.Concat(Enumerable.Range(0, 50_001).Select(i => $"G-{i}\n")), simular: true);

        Assert.Equal("cat.importacion.archivo_no_valido", columna.Codigo);
        Assert.Equal("cat.importacion.archivo_no_valido", vacio.Codigo);
        Assert.Equal("cat.importacion.archivo_demasiado_grande", grande.Codigo);
    }

    private static async Task<RespuestaHttp> Importar(EscenarioDeSesion e, string token, string csv, bool simular, string? huella = null)
    {
        using var contenido = new MultipartFormDataContent
        {
            { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "archivo", "plantilla.csv" },
            { new StringContent(simular ? "true" : "false"), "simular" },
        };
        if (huella is not null)
        {
            contenido.Add(new StringContent(huella), "huella");
        }

        using var peticion = new HttpRequestMessage(HttpMethod.Post, "/api/v1/cat/importaciones") { Content = contenido };
        peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
        peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var respuesta = await e.Cliente.SendAsync(peticion);
        var texto = await respuesta.Content.ReadAsStringAsync();
        return new RespuestaHttp(respuesta.StatusCode, texto, texto.Length > 0 ? System.Text.Json.JsonElement.Parse(texto) : null, respuesta);
    }

    [Fact(Timeout = 120_000)]
    public async Task FR_CAT_016_la_busqueda_va_por_codigo_exacto_barras_texto_y_las_fuentes_de_las_extensiones()
    {
        var fuente = Guid.NewGuid();
        using var e = await EscenarioAsync(s => s.AddSingleton<IFuenteBusqueda>(new FuenteDePrueba(fuente)));
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        _ = await e.ConceptoAsync(admin, unidad, "BAL-DEL", nombre: "Balata delantera cerámica", extra: new { codigos = new[] { new { codigo = "7500001", tipo = "barras" }, new { codigo = "SEC-9", tipo = "secundario" } } });
        _ = await e.ConceptoAsync(admin, unidad, "DISCO-1", nombre: "Disco de freno ventilado");
        var porExtension = await e.ConceptoOkAsync(admin, unidad, "MOT-1", tipo: "producto");
        // La fuente aporta un concepto de la empresa por su identificador.
        await e.EjecutarAsync($"UPDATE cat_concepto SET id = UUID_TO_BIN('{fuente}') WHERE id = UUID_TO_BIN('{porExtension}')");

        async Task<(int Total, string? Coincidencia, string? Codigo)> Buscar(string q)
        {
            var r = await e.ObtenerAsync("/api/v1/cat/conceptos?q=" + Uri.EscapeDataString(q), admin);
            var datos = r.Cuerpo.GetProperty("datos");
            return (r.Cuerpo.GetProperty("total").GetInt32(), datos.GetArrayLength() > 0 && datos[0].TryGetProperty("coincidencia", out var c) ? c.GetString() : null,
                datos.GetArrayLength() > 0 ? datos[0].GetProperty("codigo").GetString() : null);
        }

        Assert.Equal((1, "codigoInterno", "BAL-DEL"), await Buscar("BAL-DEL"));
        Assert.Equal((1, "codigoBarras", "BAL-DEL"), await Buscar("7500001"));
        Assert.Equal((1, "codigoSecundario", "BAL-DEL"), await Buscar("SEC-9"));
        Assert.Equal((1, "texto", "BAL-DEL"), await Buscar("balata ceramica"));
        Assert.Equal((1, "texto", "DISCO-1"), await Buscar("vent"));
        Assert.Equal((1, "extension", "MOT-1"), await Buscar("motor-especial"));
        Assert.Equal(0, (await Buscar("llanta")).Total);
    }

    [Fact(Timeout = 600_000)]
    public async Task DEC_116_10_una_importacion_de_mas_de_5000_filas_se_aplica_en_segundo_plano_con_estado_y_sin_duplicar()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600", ["Plataforma:Catalogo:SegundosEntreImportaciones"] = "1" });
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        _ = await e.ListaAsync(admin, "MOSTRADOR");
        const int Filas = 5001;
        var csv = "codigo,nombre,tipo,unidad,lista,precio\n" + string.Concat(Enumerable.Range(1, Filas).Select(i => $"BG-{i},Concepto {i},producto,PZA,{(i % 100 == 0 ? "MOSTRADOR" : string.Empty)},{(i % 100 == 0 ? "50" : string.Empty)}\n"));

        var sinSimular = await Importar(e, admin, csv, simular: false);
        var simulada = await Importar(e, admin, csv, simular: true);
        var cola = await Importar(e, admin, csv, simular: false, huella: simulada.Propiedad("huella"));

        Assert.Equal("cat.importacion.simulacion_requerida", sinSimular.Codigo);
        Assert.Equal(HttpStatusCode.Created, simulada.Estado);
        Assert.Equal(Filas, simulada.Cuerpo.GetProperty("conceptosCreados").GetInt32());
        Assert.Equal(HttpStatusCode.Accepted, cola.Estado);
        Assert.Equal("procesando", cola.Propiedad("estado"));
        var id = cola.Propiedad("id");
        string? estado = "procesando";
        for (var i = 0; i < 280 && estado is "procesando"; i++)
        {
            await Task.Delay(1000);
            estado = (await e.ObtenerAsync($"/api/v1/cat/importaciones/{id}", admin)).Cuerpo.GetProperty("estado").GetString();
        }

        Assert.Equal("aplicada", estado);
        Assert.Equal(Filas, await e.ContarAsync("cat_concepto"));
        Assert.Equal(Filas / 100, await e.ContarAsync("cat_precio"));
        Assert.Equal(0, await e.ContarAsync("cat_importacion", $"id = UUID_TO_BIN('{id}') AND contenido IS NOT NULL"));
        Assert.Equal("cat.importacion.archivo_demasiado_grande", (await Importar(e, admin, "codigo\n" + string.Concat(Enumerable.Range(0, 50_001).Select(i => $"G-{i}\n")), simular: true)).Codigo);
    }

    [Fact(Timeout = 600_000)]
    public async Task DEC_116_10_una_importacion_en_cola_que_el_servidor_dejo_a_medias_se_retoma_y_no_duplica()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600", ["Plataforma:Catalogo:SegundosEntreImportaciones"] = "1", ["Plataforma:Catalogo:FilasInmediatas"] = "50" });
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin, "PZA");
        for (var i = 1; i <= 10; i++)
        {
            _ = await e.ConceptoOkAsync(admin, unidad, "RT-" + i); // ya estaban de una carga anterior a medias
        }

        var csv = "codigo,nombre,tipo,unidad\n" + string.Concat(Enumerable.Range(1, 120).Select(i => $"RT-{i},Concepto {i},producto,PZA\n"));
        var huella = (await Importar(e, admin, csv, simular: true)).Propiedad("huella");
        // Se simula un paro: la importación quedó «procesando» y ya había conceptos de la carga.
        var cola = await Importar(e, admin, csv, simular: false, huella: huella);
        var id = cola.Propiedad("id");
        await e.EjecutarAsync($"UPDATE cat_importacion SET estado = 'procesando', intentos = 1 WHERE id = UUID_TO_BIN('{id}')");

        string? estado = "procesando";
        for (var i = 0; i < 280 && estado is "procesando"; i++)
        {
            await Task.Delay(1000);
            estado = (await e.ObtenerAsync($"/api/v1/cat/importaciones/{id}", admin)).Cuerpo.GetProperty("estado").GetString();
        }

        Assert.Equal("aplicada", estado);
        Assert.Equal(120, await e.ContarAsync("cat_concepto"));
        Assert.Equal(120, await e.ContarAsync("cat_concepto", "codigo LIKE 'RT-%'"));
        Assert.Equal(10, (await e.ObtenerAsync($"/api/v1/cat/importaciones/{id}", admin)).Cuerpo.GetProperty("conceptosActualizados").GetInt32());
        Assert.Equal(100, (await e.ObtenerAsync($"/api/v1/cat/importaciones/{id}", admin)).Cuerpo.GetProperty("avance").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_116_6_un_precio_importado_bajo_el_costo_es_error_de_fila_porque_exige_autorizacion()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        _ = await e.UnidadAsync(admin, "PZA");
        _ = await e.ListaAsync(admin, "MOSTRADOR");
        var simulada = await Importar(e, admin, "codigo,nombre,tipo,unidad,costo_referencia,lista,precio\nC-1,Uno,producto,PZA,80,MOSTRADOR,70\n", simular: true);

        Assert.Equal(1, simulada.Cuerpo.GetProperty("filasConError").GetInt32());
        Assert.Equal("cat.precio.requiere_autorizacion", simulada.Cuerpo.GetProperty("errores")[0].GetProperty("codigo").GetString());
    }

    [Fact(Timeout = 120_000)]
    public async Task DEC_099_8_administrar_el_catalogo_y_los_precios_y_autorizar_un_precio_exigen_alcance_de_empresa()
    {
        using var e = await EscenarioAsync();
        var (_, rol) = await e.CrearUsuarioConRolAsync("dueno", [PermisosDeCatalogo.ProductoAdministrar, PermisosDeCatalogo.PrecioAdministrar, PermisosDeCatalogo.PrecioAutorizar]);
        var otro = await e.CrearUsuarioAsync("de-sucursal", alcance: null);
        var consulta = await e.CrearUsuarioConRolAsync("consulta", [PermisosDeCatalogo.ProductoConsultar, PermisosDeCatalogo.PrecioConsultar, PermisosDeCatalogo.CostoConsultar], Plataforma.Core.Dominio.TipoDeAlcance.Sucursal);

        var asignacion = await e.EnOperacionAsync(s => s.GetRequiredService<Plataforma.Core.Aplicacion.AsignarRol>().EjecutarAsync(
            EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, otro.Id, rol.Id, Plataforma.Core.Dominio.TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId,
            SolicitanteDePrueba.Con([PermisosDeCatalogo.ProductoAdministrar, PermisosDeCatalogo.PrecioAdministrar, PermisosDeCatalogo.PrecioAutorizar]), Plataforma.Core.Dominio.OrigenDelCambio.Anonimo, CancellationToken.None));

        Assert.Equal("core.asignacion.permiso_exige_alcance_de_empresa", asignacion.Error!.Codigo);
        Assert.Contains("cat.producto.administrar", asignacion.Error.Detalle[0].Mensaje, StringComparison.Ordinal);
        Assert.NotNull(consulta.Usuario);
    }

    [Fact(Timeout = 600_000)]
    public async Task NFR_CAT_rendimiento_la_busqueda_con_10000_conceptos_con_precio_responde_en_menos_de_un_segundo()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var lista = await e.ListaAsync(admin);
        const int Total = 10_000;
        await e.EjecutarAsync(
            "SET SESSION cte_max_recursion_depth = 20000; "
            + "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, descripcion, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {Total}) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'producto', CONCAT('P-', LPAD(i, 6, '0')), "
            + "CONCAT(ELT(1 + i % 5, 'Balata', 'Disco', 'Amortiguador', 'Filtro', 'Banda'), ' modelo ', i, ' ', ELT(1 + i % 3, 'delantero', 'trasero', 'universal')), 'descripción de prueba', "
            + $"UUID_TO_BIN('{unidad}'), 1, 'activo', UTC_TIMESTAMP(3) FROM n");
        await e.EjecutarAsync(
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, id, UUID_TO_BIN('{lista}'), 100 + (CAST(SUBSTRING(codigo, 3) AS UNSIGNED) % 50), '2026-01-01', 'activo', UTC_TIMESTAMP(3) FROM cat_concepto");
        Assert.Equal(Total, await e.ContarAsync("cat_precio"));

        _ = await e.ObtenerAsync("/api/v1/cat/conceptos?q=balata", admin);
        var tiempos = new List<long>();
        foreach (var q in new[] { "balata delantero", "P-004567", "amortiguador trasero 77", "filt" })
        {
            var reloj = Stopwatch.StartNew();
            var r = await e.ObtenerAsync("/api/v1/cat/conceptos?tamano=50&q=" + Uri.EscapeDataString(q), admin);
            reloj.Stop();
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            Assert.True(r.Cuerpo.GetProperty("total").GetInt32() > 0, q);
            tiempos.Add(reloj.ElapsedMilliseconds);
        }

        Assert.All(tiempos, t => Assert.True(t < 1000, "Tardó " + t + " ms: " + string.Join(", ", tiempos)));
        var porLista = await e.ObtenerAsync($"/api/v1/cat/precios?listaPrecioId={lista}&tamano=200", admin);
        Assert.Equal(Total, porLista.Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_COM_001_ObtenerVarios_trae_clave_y_nombre_de_la_unidad_en_la_misma_consulta()
    {
        using var e = await EscenarioAsync();
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin, "ZX9");
        var uno = await e.ConceptoOkAsync(admin, unidad, "U-1");
        var dos = await e.ConceptoOkAsync(admin, unidad, "U-2");
        await using var alcance = e.Servicios.CreateAsyncScope();

        var r = await alcance.ServiceProvider.GetRequiredService<IConceptos>().ObtenerVariosAsync(EscenarioDeSesion.EmpresaId, [Guid.Parse(uno), Guid.Parse(dos)], default);

        Assert.Equal(2, r.Count);
        Assert.All(r.Values, c => Assert.Equal("ZX9", c.UnidadClave));
        Assert.All(r.Values, c => Assert.Equal("Pieza ZX9", c.UnidadNombre));
        Assert.Equal("ZX9", (await alcance.ServiceProvider.GetRequiredService<IConceptos>().ObtenerAsync(EscenarioDeSesion.EmpresaId, Guid.Parse(uno), default))!.UnidadClave);
    }
}
