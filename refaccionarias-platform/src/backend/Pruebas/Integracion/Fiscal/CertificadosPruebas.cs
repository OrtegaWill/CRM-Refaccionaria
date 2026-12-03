using System.Net;
using System.Text;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using static Plataforma.Pruebas.Integracion.Fiscal.EscenarioFiscal;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 punto 14 (IT-064): CP-FIS-75, CP-FIS-76 y el envío de archivos con clave de idempotencia. Certificados generados en la prueba.</summary>
public sealed class CertificadosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Credencial = "credencial-inventada-del-proveedor-5820";

    private Task<EscenarioFiscal> EscenarioAsync(bool conLlaveMaestra = true) => EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto, conLlaveMaestra);

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_75_la_llave_su_contrasena_y_las_credenciales_no_salen_en_ningun_lado()
    {
        using var f = await EscenarioAsync();
        await f.EmisorOkAsync();
        var par = Par();
        f.E.Registro.Limpiar();
        var respuestas = new List<string>
        {
            (await f.SubirAsync(par, contrasena: ContrasenaDeLlave + "-mala", clave: Guid.NewGuid().ToString())).Texto,
            (await f.SubirAsync(Par("BBB010101BBB"))).Texto,
        };
        var alta = await f.SubirAsync(par, clave: Guid.NewGuid().ToString());
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        respuestas.Add(alta.Texto);
        respuestas.Add((await f.SubirAsync(par)).Texto); // ya registrado
        var sesion = EscenarioDeSesion.SesionDe(await UsuarioIdAsync(f));
        var guardada = await f.E.EnOperacionAsync(s => s.GetRequiredService<AdministrarCredenciales>().GuardarAsync(sesion, "proveedor-inventado", "pruebas", Encoding.UTF8.GetBytes(Credencial), CancellationToken.None));
        Assert.True(guardada.EsCorrecto, guardada.Error?.Mensaje);
        var leida = await f.E.EnOperacionAsync(s => s.GetRequiredService<AdministrarCredenciales>().LeerAsync(EscenarioDeSesion.EmpresaId, "proveedor-inventado", "pruebas", CancellationToken.None));
        Assert.Equal(Credencial, Encoding.UTF8.GetString(leida!));
        Assert.Null(await f.E.EnOperacionAsync(s => s.GetRequiredService<AdministrarCredenciales>().LeerAsync(EscenarioDeSesion.OtraEmpresaId, "proveedor-inventado", "pruebas", CancellationToken.None)));
        foreach (var ruta in new[] { "/api/v1/fis/emisor", "/api/v1/fis/emisor/certificados", "/api/v1/fis/preparacion" })
        {
            var r = await f.E.ObtenerAsync(ruta, f.Admin);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            Assert.Equal("no-store", r.Original.Headers.CacheControl?.ToString());
            respuestas.Add(r.Texto);
        }

        var activo = (await f.E.ObtenerAsync("/api/v1/fis/emisor/certificados", f.Admin)).Cuerpo.GetProperty("datos")[0];
        var retiro = await f.E.PublicarAsync($"/api/v1/fis/emisor/certificados/{activo.GetProperty("id").GetString()}/retirar", f.Admin, new { version = activo.GetProperty("version").GetInt32() });
        Assert.True(retiro.Estado == HttpStatusCode.OK, retiro.Texto);
        respuestas.Add(retiro.Texto);
        Assert.Equal(1, await f.E.ContarAsync("fis_certificado", "estado = 'retirado' AND llave_cifrada IS NULL AND nonce IS NULL AND etiqueta IS NULL"));
        var segundo = await f.SubirAsync(Par(numero: "30001000000500000002")); // queda una llave cifrada en la base al volcarla
        Assert.True(segundo.Estado == HttpStatusCode.Created, segundo.Texto);
        respuestas.Add(segundo.Texto);

        var tablas = new List<string>();
        await using (var conexion = new MySqlConnector.MySqlConnection(f.E.Cadena))
        {
            await conexion.OpenAsync();
            await using var lector = await new MySqlConnector.MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE'", conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                tablas.Add(lector.GetString(0));
            }
        }

        Assert.Contains("core_idempotencia", tablas);
        Assert.Contains("core_bitacora", tablas);
        Assert.True(await f.E.ContarAsync("core_idempotencia") > 0);
        Assert.True(await f.E.ContarAsync("core_bitacora", "entidad IN ('fis_certificado', 'fis_credencial')") >= 4);
        var volcado = new StringBuilder();
        foreach (var tabla in tablas)
        {
            _ = volcado.Append(await f.E.VolcarAsync($"`{tabla}`"));
        }

        var registro = string.Join('\n', f.E.Registro.Lineas.Select(l => l.Mensaje + " " + string.Join(' ', l.Propiedades.Values) + " " + l.Excepcion));
        var maestra = await File.ReadAllBytesAsync(f.LlaveMaestra!);
        var prohibidos = new List<string>
        {
            ContrasenaDeLlave, Credencial, Convert.ToBase64String(Encoding.UTF8.GetBytes(Credencial)), Hex(Encoding.UTF8.GetBytes(Credencial)),
            Hex(maestra), Convert.ToBase64String(maestra),
            Hex(par.ExponentePrivado[..32]), Hex(par.LlaveEnClaro[^64..]),
        };
        // En base64 una porción cae en cualquiera de tres alineaciones.
        prohibidos.AddRange(Enumerable.Range(0, 3).Select(i => Convert.ToBase64String(par.ExponentePrivado, i, 30)));
        foreach (var (lugar, texto) in new[] { ("respuestas", string.Join('\n', respuestas)), ("registro", registro), ("volcado", volcado.ToString()) })
        {
            foreach (var secreto in prohibidos)
            {
                Assert.False(texto.Contains(secreto, StringComparison.OrdinalIgnoreCase), $"Un secreto aparece en {lugar} (posición {prohibidos.IndexOf(secreto)}).");
            }
        }

        // Ni la llave cifrada, ni el nonce, ni la etiqueta salen de la tabla.
        var cifrada = await f.E.ConsultarEscalarAsync<string>("SELECT HEX(llave_cifrada) FROM fis_certificado WHERE estado = 'activo'");
        var nonce = await f.E.ConsultarEscalarAsync<string>("SELECT HEX(nonce) FROM fis_certificado WHERE estado = 'activo'");
        var fuera = string.Join('\n', respuestas) + registro + await f.E.VolcarAsync("core_bitacora") + await f.E.VolcarAsync("core_idempotencia") + await f.E.VolcarAsync("syn_bandeja_salida");
        foreach (var dato in new[] { cifrada[..64], nonce, Convert.ToBase64String(Convert.FromHexString(nonce)), "llaveCifrada", "\"contrasena\"" })
        {
            Assert.DoesNotContain(dato, fuera, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_76_una_llave_cifrada_copiada_a_otra_empresa_no_abre()
    {
        using var f = await EscenarioAsync();
        await f.EmisorOkAsync();
        var par = Par();
        Assert.Equal(HttpStatusCode.Created, (await f.SubirAsync(par)).Estado);
        await f.E.EjecutarAsync(
            "INSERT INTO fis_certificado (id, empresa_id, numero, rfc, nombre, vigente_desde, vigente_hasta, certificado, llave_cifrada, nonce, etiqueta, version_llave, estado, creado_en, version) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), numero, rfc, nombre, vigente_desde, vigente_hasta, certificado, llave_cifrada, nonce, etiqueta, version_llave, estado, creado_en, 1 FROM fis_certificado");

        var propia = await f.E.EnOperacionAsync(s => s.GetRequiredService<AdministrarCertificados>().LlaveActivaAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));
        var copiada = await f.E.EnOperacionAsync(s => s.GetRequiredService<AdministrarCertificados>().LlaveActivaAsync(EscenarioDeSesion.OtraEmpresaId, CancellationToken.None));

        Assert.True(propia.EsCorrecto, propia.Error?.Mensaje);
        Assert.Equal(par.LlaveEnClaro, propia.Valor);
        Assert.False(copiada.EsCorrecto);
        Assert.Equal("fis.certificado.no_disponible", copiada.Error!.Codigo);

        // Si la llave maestra desaparece, ni la propia abre; y la consulta sigue respondiendo.
        File.Delete(f.LlaveMaestra!);
        var sinMaestra = await f.E.EnOperacionAsync(s => s.GetRequiredService<AdministrarCertificados>().LlaveActivaAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None));
        Assert.Equal("fis.certificado.no_disponible", sinMaestra.Error?.Codigo);
        var preparacion = await f.E.ObtenerAsync("/api/v1/fis/preparacion", f.Admin);
        Assert.Contains(preparacion.Cuerpo.GetProperty("faltantes").EnumerateArray(), x => x.GetProperty("codigo").GetString() == "certificado");
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_76_sin_archivo_maestro_no_se_guarda_el_certificado_y_vender_funciona()
    {
        using var f = await EscenarioAsync(conLlaveMaestra: false);
        await f.EmisorOkAsync();

        var r = await f.SubirAsync(Par());

        Assert.Equal("fis.certificado.no_disponible", r.Codigo);
        Assert.False(r.Estado == HttpStatusCode.Created);
        Assert.Equal(0, await f.E.ContarAsync("fis_certificado"));
        var t = await f.E.TiendaAsync();
        var producto = await f.E.ProductoAsync(t, "FIS-1", 100m, existencia: 5m);
        var venta = await f.E.CalcularYVenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new LineaDePrueba(producto, 1m)]);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
    }

    [Fact(Timeout = 180_000)]
    public async Task Punto14_repetir_el_envio_de_archivos_con_la_misma_clave_no_repite_y_activar_otro_borra_la_llave_anterior()
    {
        using var f = await EscenarioAsync();
        await f.EmisorOkAsync();
        var par = Par();
        var clave = Guid.NewGuid().ToString();

        var primera = await f.SubirAsync(par, clave: clave);
        var repetida = await f.SubirAsync(par, clave: clave);

        Assert.True(primera.Estado == HttpStatusCode.Created, primera.Texto);
        Assert.Equal((primera.Estado, primera.Texto), (repetida.Estado, repetida.Texto));
        Assert.Equal(1, await f.E.ContarAsync("fis_certificado"));
        Assert.Equal(1, await f.E.ContarAsync("core_bitacora", "entidad = 'fis_certificado'"));

        var otro = Par(numero: "30001000000500000002");
        var conLaMismaClave = await f.SubirAsync(otro, clave: clave);
        Assert.False(conLaMismaClave.Estado == HttpStatusCode.Created, conLaMismaClave.Texto);
        Assert.Equal(1, await f.E.ContarAsync("fis_certificado"));

        Assert.Equal(HttpStatusCode.Created, (await f.SubirAsync(otro)).Estado);
        Assert.Equal(1, await f.E.ContarAsync("fis_certificado", "estado = 'activo' AND llave_cifrada IS NOT NULL"));
        Assert.Equal(1, await f.E.ContarAsync("fis_certificado", "estado = 'retirado' AND llave_cifrada IS NULL AND certificado IS NOT NULL"));

        var grande = new ParDePrueba(new byte[(64 * 1024) + 1], par.Key, [], [], string.Empty);
        var rechazado = await f.SubirAsync(grande);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (rechazado.Estado, rechazado.Codigo));
        Assert.Equal(2, await f.E.ContarAsync("fis_certificado"));
    }

    private static async Task<Guid> UsuarioIdAsync(EscenarioFiscal f) =>
        Guid.Parse(await f.E.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'fiscal'"));
}
