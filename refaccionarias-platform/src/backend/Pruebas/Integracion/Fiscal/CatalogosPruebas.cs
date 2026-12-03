using System.Net;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using static Plataforma.Pruebas.Integracion.Fiscal.EscenarioFiscal;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 puntos 6 y 15 (IT-064): CP-FIS-78 (carga repetida, interrumpida y clave vencida) y la mutación 13. Catálogos inventados.</summary>
public sealed class CatalogosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioFiscal> EscenarioAsync(bool conCatalogos = true) => EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conCatalogos: conCatalogos);

    private static Task<string> VigenteAsync(EscenarioFiscal f) => f.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM fis_catalogo_version WHERE estado = 'vigente'");

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_el_comando_cargar_catalogos_fiscales_carga_repite_sin_cambios_y_un_archivo_danado_no_cambia_la_vigente()
    {
        using var f = await EscenarioAsync(conCatalogos: false);
        var carpeta = Directory.CreateTempSubdirectory("fis-comando").FullName;
        try
        {
            var bueno = Path.Combine(carpeta, "bueno.zip");
            await File.WriteAllBytesAsync(bueno, Zip("original-del-comando"));
            var danado = Path.Combine(carpeta, "danado.zip");
            await File.WriteAllBytesAsync(danado, Zip("original-danado-del-comando", dañarSha: true));

            var primera = await ComandoAsync(f, "cargar-catalogos-fiscales", bueno);
            var vigente = await VigenteAsync(f);
            var repetida = await ComandoAsync(f, "cargar-catalogos-fiscales", bueno);
            var mala = await ComandoAsync(f, "cargar-catalogos-fiscales", danado);
            var sinArchivo = await ComandoAsync(f, "cargar-catalogos-fiscales", Path.Combine(carpeta, "no-existe.zip"));
            var sinRuta = await ComandoAsync(f, "cargar-catalogos-fiscales");

            Assert.True(primera.Codigo == 0 && primera.Texto.Contains("Catálogos cargados", StringComparison.Ordinal), primera.Texto);
            Assert.True(repetida.Codigo == 0 && repetida.Texto.Contains("ya estaban", StringComparison.Ordinal), repetida.Texto);
            Assert.True(mala.Codigo == 1 && mala.Texto.Contains("fis.catalogo.archivo_no_valido", StringComparison.Ordinal), mala.Texto);
            Assert.Equal(1, sinArchivo.Codigo);
            Assert.True(sinRuta.Codigo == 2 && sinRuta.Texto.Contains("Uso: cargar-catalogos-fiscales <zip>", StringComparison.Ordinal), sinRuta.Texto);
            Assert.Equal(vigente, await VigenteAsync(f));
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    private static async Task<(int Codigo, string Texto)> ComandoAsync(EscenarioFiscal f, params string[] args)
    {
        var texto = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(args, texto, texto, c =>
        {
            c.Environment.EnvironmentName = "Production";
            _ = c.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Plataforma:BaseDatos:CadenaConexion"] = f.E.Cadena,
                ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
                ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            });
        });
        return (codigo, texto.ToString());
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_sin_catalogos_la_configuracion_dice_que_falta()
    {
        using var f = await EscenarioAsync(conCatalogos: false);

        var emisor = await f.GuardarEmisorAsync();
        var resumen = await f.E.ObtenerAsync("/api/v1/fis/catalogos", f.Admin);

        Assert.Equal("fis.catalogo.no_cargado", emisor.Codigo);
        Assert.Equal("fis.catalogo.no_cargado", resumen.Codigo);
        Assert.Equal(0, await f.E.ContarAsync("fis_emisor"));
        var preparacion = await f.E.ObtenerAsync("/api/v1/fis/preparacion", f.Admin);
        Assert.False(preparacion.Cuerpo.GetProperty("lista").GetBoolean());
        Assert.Equal(
            ["catalogos", "certificado", "emisor", "formasPago", "impuestos", "lugarExpedicion", "proveedor"],
            preparacion.Cuerpo.GetProperty("faltantes").EnumerateArray().Select(x => x.GetProperty("codigo").GetString()!).Order(StringComparer.Ordinal));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_repetir_el_mismo_archivo_no_hace_nada_y_uno_danado_no_cambia_la_vigente()
    {
        using var f = await EscenarioAsync();
        var vigente = await VigenteAsync(f);
        var filas = await f.E.ContarAsync("fis_catalogo_valor");

        var repetida = await f.CargarAsync(Zip("original-uno"));
        var danada = await f.CargarAsync(Zip("original-dañado", dañarSha: true));
        var incompleta = await f.CargarAsync(Zip("original-incompleto", c => c.Remove("c_Moneda")));

        Assert.True(repetida.EsCorrecto && repetida.Valor.SinCambios, repetida.Error?.Mensaje);
        Assert.Equal("fis.catalogo.archivo_no_valido", danada.Error?.Codigo);
        Assert.Equal("fis.catalogo.archivo_no_valido", incompleta.Error?.Codigo);
        Assert.Equal(vigente, await VigenteAsync(f));
        Assert.Equal((1L, filas), (await f.E.ContarAsync("fis_catalogo_version"), await f.E.ContarAsync("fis_catalogo_valor")));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_una_carga_interrumpida_deja_la_anterior_vigente_y_se_completa_al_repetirla()
    {
        using var f = await EscenarioAsync();
        var anterior = await VigenteAsync(f);
        var filasAntes = await f.E.ContarAsync("fis_catalogo_valor");
        var nuevo = Zip("original-dos", c => c["c_CodigoPostal"].Filas.AddRange(Enumerable.Range(10_000, 1_200).Select(n => new FilaDePrueba(n.ToString(System.Globalization.CultureInfo.InvariantCulture), "Inventado"))));

        // Un fallo a mitad de la carga.
        var fallida = await f.CargarAsync(nuevo, lote => { if (lote == 5) { throw new InvalidOperationException("corte inventado"); } });
        Assert.Equal("fis.catalogo.archivo_no_valido", fallida.Error?.Codigo);
        Assert.Equal(anterior, await VigenteAsync(f));
        Assert.Equal(1, await f.E.ContarAsync("fis_catalogo_version", "estado = 'fallida'"));
        Assert.Equal(filasAntes, await f.E.ContarAsync("fis_catalogo_valor"));

        // Un corte a mitad (lo que no pasa por el manejo del fallo): se revierte completo y la anterior sigue vigente.
        _ = await Assert.ThrowsAsync<OperationCanceledException>(() => f.CargarAsync(nuevo, lote => { if (lote == 7) { throw new OperationCanceledException(); } }));
        Assert.Equal(anterior, await VigenteAsync(f));
        Assert.Equal(0, await f.E.ContarAsync("fis_catalogo_version", "estado = 'cargando'"));
        Assert.Equal(filasAntes, await f.E.ContarAsync("fis_catalogo_valor"));

        var completa = await f.CargarAsync(nuevo);

        Assert.True(completa.EsCorrecto, completa.Error?.Mensaje);
        Assert.False(completa.Valor.SinCambios);
        Assert.NotEqual(anterior, await VigenteAsync(f));
        Assert.Equal(1, await f.E.ContarAsync("fis_catalogo_version", "estado = 'vigente'"));
        Assert.Equal(1, await f.E.ContarAsync("fis_catalogo_version", "estado = 'reemplazada'"));
        Assert.Equal(1_201, await f.E.ContarAsync("fis_catalogo_valor", $"version_id = UUID_TO_BIN('{await VigenteAsync(f)}') AND catalogo = 'c_CodigoPostal'"));
        var pagina = await f.E.ObtenerAsync("/api/v1/fis/catalogos/c_CodigoPostal?q=1000&tamano=5", f.Admin);
        Assert.True(pagina.Estado == HttpStatusCode.OK, pagina.Texto);
        Assert.Equal(11, pagina.Cuerpo.GetProperty("total").GetInt32());
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_un_zip_corregido_del_mismo_original_entra_y_la_version_reemplazada_se_reactiva_solo_si_se_pide()
    {
        using var f = await EscenarioAsync(conCatalogos: false);
        var primero = Zip("original-corregido");
        var corregido = Zip("original-corregido", c => c["c_CodigoPostal"].Filas[0] = new FilaDePrueba("00001", "Descripción corregida"));
        var carga = await f.CargarAsync(primero);
        Assert.True(carga.EsCorrecto, carga.Error?.Mensaje);
        var vigente = await VigenteAsync(f);

        var correccion = await f.CargarAsync(corregido);

        Assert.True(correccion.EsCorrecto && !correccion.Valor.SinCambios, correccion.Error?.Mensaje);
        var vigenteCorregida = await VigenteAsync(f);
        Assert.NotEqual(vigente, vigenteCorregida);
        Assert.Equal("Descripción corregida", await DescripcionVigenteAsync(f));
        var filas = await f.E.ContarAsync("fis_catalogo_valor");

        // El arranque, con el ZIP viejo todavía configurado, no deshace la corrección.
        var alArrancar = await f.E.EnOperacionAsync(s => s.GetRequiredService<CargadorDeCatalogos>().CargarSinReactivarAsync(new MemoryStream(primero), CancellationToken.None));
        Assert.True(alArrancar.EsCorrecto && alArrancar.Valor.SinCambios, alArrancar.Error?.Mensaje);
        Assert.Equal("reemplazada", alArrancar.Valor.Estado);
        Assert.Equal(vigenteCorregida, await VigenteAsync(f));

        // Pedirlo sí la reactiva, sin volver a insertar sus filas.
        var reactivada = await f.CargarAsync(primero);

        Assert.True(reactivada.EsCorrecto && !reactivada.Valor.SinCambios, reactivada.Error?.Mensaje);
        Assert.Equal(vigente, await VigenteAsync(f));
        Assert.Equal("Código inventado", await DescripcionVigenteAsync(f));
        Assert.Equal((2L, filas), (await f.E.ContarAsync("fis_catalogo_version"), await f.E.ContarAsync("fis_catalogo_valor")));
        Assert.Equal(1, await f.E.ContarAsync("fis_catalogo_version", "estado = 'reemplazada'"));
    }

    private static Task<string> DescripcionVigenteAsync(EscenarioFiscal f) => f.E.ConsultarEscalarAsync<string>(
        "SELECT d.descripcion FROM fis_catalogo_valor d JOIN fis_catalogo_version v ON v.id = d.version_id WHERE v.estado = 'vigente' AND d.catalogo = 'c_CodigoPostal' AND d.clave = '00001'");

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_con_el_zip_en_la_configuracion_el_servidor_lo_carga_al_arrancar()
    {
        var carpeta = Directory.CreateTempSubdirectory("fis-arranque").FullName;
        try
        {
            var zip = Path.Combine(carpeta, "catalogos.zip");
            await File.WriteAllBytesAsync(zip, Zip("original-del-arranque"));

            using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Fiscal:CatalogosZip"] = zip });

            var vigentes = 0L;
            for (var i = 0; i < 600 && vigentes == 0; i++)
            {
                await Task.Delay(100);
                vigentes = await e.ContarAsync("fis_catalogo_version", "estado = 'vigente'");
            }

            Assert.Equal(1, vigentes);
        }
        finally
        {
            Directory.Delete(carpeta, recursive: true);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_Mutacion13_una_clave_vencida_o_futura_no_se_acepta_y_la_que_vence_hoy_si()
    {
        using var f = await EscenarioAsync();
        var t = await f.E.TiendaAsync();
        var concepto = await f.E.ProductoAsync(t, "FIS-2", 100m);

        foreach (var (clave, motivo) in new[] { ("PS-VENC", "vencida"), ("PS-FUT", "vencida"), ("PS-NADA", "no existe") })
        {
            var r = await ClaveAsync(f, concepto, clave);
            Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (r.Estado, r.Codigo));
            Assert.Contains(motivo, r.Cuerpo.GetProperty("detalle")[0].GetProperty("mensaje").GetString(), StringComparison.Ordinal);
        }

        Assert.Equal(0, await f.E.ContarAsync("fis_clave_concepto"));
        var hoy = await ClaveAsync(f, concepto, "PS-HOY");
        Assert.True(hoy.Estado == HttpStatusCode.OK, hoy.Texto);
        var vencidas = await f.E.ObtenerAsync("/api/v1/fis/catalogos/c_ClaveProdServ?vigenteEn=2026-11-30", f.Admin);
        Assert.Equal(["PS-CAT", "PS-HOY", "PS-VIG"], vencidas.Cuerpo.GetProperty("datos").EnumerateArray().Select(x => x.GetProperty("clave").GetString()!).Order(StringComparer.Ordinal));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_78_al_cambiar_de_version_las_claves_propias_vencidas_o_desaparecidas_se_listan()
    {
        using var f = await EscenarioAsync();
        var t = await f.E.TiendaAsync();
        var uno = await f.E.ProductoAsync(t, "FIS-3", 100m);
        var dos = await f.E.ProductoAsync(t, "FIS-4", 100m);
        Assert.Equal(HttpStatusCode.OK, (await ClaveAsync(f, uno, "PS-VIG")).Estado);
        Assert.Equal(HttpStatusCode.OK, (await ClaveAsync(f, dos, "PS-CAT")).Estado);
        Assert.Equal(0, (await f.E.ObtenerAsync("/api/v1/fis/claves-concepto/faltantes", f.Admin)).Cuerpo.GetProperty("faltantes").GetArrayLength());

        var carga = await f.CargarAsync(Zip("original-tres", c =>
        {
            _ = c["c_ClaveProdServ"].Filas.RemoveAll(x => x.Clave is "PS-VIG" or "PS-CAT");
            c["c_ClaveProdServ"].Filas.Add(new FilaDePrueba("PS-VIG", "Ya vencida", "2022-01-01", "2026-01-31"));
        }));
        Assert.True(carga.EsCorrecto, carga.Error?.Mensaje);

        var faltantes = (await f.E.ObtenerAsync("/api/v1/fis/claves-concepto/faltantes", f.Admin)).Cuerpo.GetProperty("faltantes").EnumerateArray()
            .Select(x => (x.GetProperty("clave").GetString()!, x.GetProperty("motivo").GetString()!)).OrderBy(x => x.Item1, StringComparer.Ordinal);
        Assert.Equal([("PS-CAT", "no_existe"), ("PS-VIG", "vencida")], faltantes);
    }

    private static Task<RespuestaHttp> ClaveAsync(EscenarioFiscal f, string concepto, string clave, int? version = null) =>
        f.E.ReemplazarAsync("/api/v1/fis/claves-concepto", f.Admin, new { alcance = "concepto", conceptoId = concepto, claveProducto = clave, claveUnidad = "UN-1", objetoImpuesto = "O-1", version });
}
