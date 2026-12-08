using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Terceros;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;
using static Plataforma.Pruebas.Integracion.Fiscal.EscenarioFiscal;

namespace Plataforma.Pruebas.Integracion.Fiscal;

/// <summary>SPEC-FIS-001 §6.1 puntos 6 y 18 (IT-064): permisos de cada ruta, correcciones con versión, CP-FIS-79 (aislamiento) y la parte de configuración de CP-FIS-80.</summary>
public sealed class AislamientoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly (string Metodo, string Ruta, string? Permiso)[] Rutas =
    [
        ("GET", "/emisor", Emisor), ("PUT", "/emisor", Emisor), ("GET", "/sucursal", Emisor), ("PUT", "/sucursal", Emisor),
        ("PUT", "/emisor/proveedor", Emisor), ("POST", "/emisor/proveedor/probar", Emisor), ("GET", "/emisor/certificados", Emisor), ("POST", "/emisor/certificados", Emisor), ("POST", "/emisor/certificados/00000000-0000-7000-8000-000000000001/retirar", Emisor),
        ("GET", "/preparacion", null), ("GET", "/catalogos", null), ("GET", "/catalogos/c_Moneda", null),
        ("GET", "/claves-concepto", Claves), ("PUT", "/claves-concepto", Claves), ("GET", "/claves-concepto/faltantes", Claves),
        ("GET", "/unidades", Claves), ("PUT", "/unidades", Claves), ("GET", "/impuestos", Claves), ("PUT", "/impuestos", Claves), ("GET", "/formas-pago", Claves), ("PUT", "/formas-pago", Claves),
        ("GET", "/receptores/00000000-0000-7000-8000-000000000001", Facturar), ("PUT", "/receptores/00000000-0000-7000-8000-000000000001", Facturar),
    ];

    private Task<EscenarioFiscal> EscenarioAsync() => EscenarioFiscal.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    [Fact(Timeout = 180_000)]
    public async Task Punto6_cada_ruta_exige_sesion_y_su_permiso()
    {
        using var f = await EscenarioAsync();
        var nadie = await UsuarioAsync(f.E, "sinfiscal", "ter.tercero.consultar");
        var deOtros = new Dictionary<string, string>
        {
            [Emisor] = await UsuarioAsync(f.E, "noemisor", Claves, Facturar, Consultar),
            [Claves] = await UsuarioAsync(f.E, "noclaves", Emisor, Facturar, Consultar),
            [Facturar] = await UsuarioAsync(f.E, "nofacturar", Emisor, Claves, Consultar),
        };
        foreach (var (metodo, ruta, permiso) in Rutas)
        {
            var completa = "/api/v1/fis" + ruta;
            object? cuerpo = metodo == "GET" ? null : new { };
            Assert.Equal((completa, 401), (completa, (await f.E.EnviarAsync(new HttpMethod(metodo), completa, null, cuerpo)).Numero));
            Assert.Equal((metodo, completa, 403), (metodo, completa, (await f.E.EnviarAsync(new HttpMethod(metodo), completa, nadie, cuerpo)).Numero));
            if (permiso is not null)
            {
                Assert.Equal((metodo, completa, 403), (metodo, completa, (await f.E.EnviarAsync(new HttpMethod(metodo), completa, deOtros[permiso], cuerpo)).Numero));
            }
        }

        var consulta = await UsuarioAsync(f.E, "soloconsulta", Consultar);
        Assert.Equal(HttpStatusCode.OK, (await f.E.ObtenerAsync("/api/v1/fis/catalogos", consulta)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await f.E.ObtenerAsync("/api/v1/fis/preparacion", consulta)).Estado);
        Assert.Equal(0, await f.E.ContarAsync("fis_emisor"));
    }

    [Fact(Timeout = 180_000)]
    public async Task Punto6_capturar_corregir_con_version_y_dejar_bitacora()
    {
        using var f = await EscenarioAsync();
        var t = await f.E.TiendaAsync();
        var tercero = await f.E.TerceroOkAsync(t.Admin, "Receptor Inventado", roles: ["cliente"]);
        await f.EmisorOkAsync();
        Assert.Equal(HttpStatusCode.OK, (await f.GuardarEmisorAsync(version: 1)).Estado);
        var vieja = await f.GuardarEmisorAsync(version: 1);
        Assert.Equal((HttpStatusCode.Conflict, "core.version_obsoleta"), (vieja.Estado, vieja.Codigo));

        var escrituras = new (string Ruta, object Cuerpo, string Entidad)[]
        {
            ("/sucursal", new { codigoPostal = "00001", zonaHoraria = "UTC" }, "fis_sucursal"),
            ("/unidades", new { unidadClave = "PZA", claveUnidad = "UN-1" }, "fis_unidad"),
            ("/impuestos", new { impuestoClave = "IMP", tasa = 7.5m, impuestoSat = "I-1", tipoFactor = "Tasa", tasaOCuota = 0.075m }, "fis_impuesto"),
            ("/formas-pago", new { origen = "forma", formaClave = "efectivo", claveSat = "FP-1" }, "fis_forma_pago"),
            ($"/receptores/{tercero}", new { rfc = "BBB010101BBA", nombre = "receptor inventado", regimenFiscal = "R-PM", codigoPostal = "00001", usoHabitual = "U-01" }, "fis_receptor"),
        };
        foreach (var (ruta, cuerpo, entidad) in escrituras)
        {
            var clave = Guid.NewGuid().ToString();
            var primera = await f.E.EnviarAsync(HttpMethod.Put, "/api/v1/fis" + ruta, f.Admin, cuerpo, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", clave));
            Assert.True(primera.Estado == HttpStatusCode.OK, ruta + " " + primera.Texto);
            var repetida = await f.E.EnviarAsync(HttpMethod.Put, "/api/v1/fis" + ruta, f.Admin, cuerpo, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", clave));
            Assert.Equal((primera.Estado, primera.Texto), (repetida.Estado, repetida.Texto));
            Assert.Equal((entidad, 1L), (entidad, await f.E.ContarAsync(entidad)));
            Assert.Equal((entidad, 1L), (entidad, await f.E.ContarAsync("core_bitacora", $"entidad = '{entidad}'")));
            var sinVersion = await f.E.ReemplazarAsync("/api/v1/fis" + ruta, f.Admin, cuerpo);
            Assert.Equal((ruta, HttpStatusCode.UnprocessableEntity), (ruta, sinVersion.Estado));
        }

        var uso = await f.E.ReemplazarAsync($"/api/v1/fis/receptores/{tercero}", f.Admin, new { rfc = "BBB010101BBA", nombre = "x", regimenFiscal = "R-PM", codigoPostal = "00001", usoHabitual = "U-02", version = 1 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, uso.Estado);
        var generico = await f.E.ReemplazarAsync($"/api/v1/fis/receptores/{tercero}", f.Admin, new { rfc = "XAXX010101000", nombre = "x", regimenFiscal = "R-PM", codigoPostal = "00001", version = 1 });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, generico.Estado);
        Assert.Equal("RECEPTOR INVENTADO", (await f.E.ObtenerAsync($"/api/v1/fis/receptores/{tercero}", f.Admin)).Propiedad("nombre"));
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_79_lo_de_otra_empresa_u_otra_sucursal_no_existe_para_esta()
    {
        using var f = await EscenarioAsync();
        var otra = EscenarioDeSesion.OtraEmpresaId;
        var tercero = Guid.CreateVersion7();
        var certificado = Guid.CreateVersion7();
        var t = await f.E.TiendaAsync();
        var concepto = await f.E.ProductoAsync(t, "FIS-5", 100m);
        var categoria = await f.E.PublicarAsync("/api/v1/cat/categorias", t.Admin, new { clave = "AJENA", nombre = "Categoría ajena" });
        Assert.True(categoria.Estado == HttpStatusCode.Created, categoria.Texto);
        foreach (var sql in new[]
        {
            $"UPDATE cat_concepto SET empresa_id = UUID_TO_BIN('{otra}') WHERE id = UUID_TO_BIN('{concepto}')",
            $"UPDATE cat_categoria SET empresa_id = UUID_TO_BIN('{otra}') WHERE id = UUID_TO_BIN('{categoria.Propiedad("id")}')",
            $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en, version) VALUES (UUID_TO_BIN('{tercero}'), UUID_TO_BIN('{otra}'), 'moral', 'Tercero ajeno', 'tercero ajeno', UTC_TIMESTAMP(3), 1)",
            $"INSERT INTO fis_receptor (id, empresa_id, tercero_id, rfc, nombre, regimen_fiscal, codigo_postal, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{otra}'), UUID_TO_BIN('{tercero}'), 'CCC010101CCC', 'AJENO', 'R-PM', '00001', UTC_TIMESTAMP(3))",
            $"INSERT INTO fis_emisor (id, empresa_id, rfc, nombre, regimen_fiscal, ambiente, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{otra}'), 'CCC010101CCC', 'Emisor ajeno', 'R-PM', 'pruebas', UTC_TIMESTAMP(3))",
            $"INSERT INTO fis_sucursal (id, empresa_id, sucursal_id, codigo_postal, zona_horaria, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), '00001', 'UTC', UTC_TIMESTAMP(3))",
            $"INSERT INTO fis_certificado (id, empresa_id, numero, rfc, nombre, vigente_desde, vigente_hasta, certificado, version_llave, estado, creado_en) VALUES (UUID_TO_BIN('{certificado}'), UUID_TO_BIN('{otra}'), '30001000000500000009', 'CCC010101CCC', 'Ajeno', UTC_TIMESTAMP(3), DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 1 YEAR), x'00', 1, 'retirado', UTC_TIMESTAMP(3))",
        })
        {
            await f.E.EjecutarAsync(sql);
        }

        Assert.Equal(404, (await f.E.ObtenerAsync("/api/v1/fis/emisor", f.Admin)).Numero);
        Assert.Equal(404, (await f.E.ObtenerAsync("/api/v1/fis/sucursal", f.Admin)).Numero);
        Assert.Equal(404, (await f.E.ObtenerAsync($"/api/v1/fis/receptores/{tercero}", f.Admin)).Numero);
        Assert.Equal(404, (await f.E.ReemplazarAsync($"/api/v1/fis/receptores/{tercero}", f.Admin, new { rfc = "BBB010101BBA", nombre = "x", regimenFiscal = "R-PM", codigoPostal = "00001", version = 1 })).Numero);
        Assert.Equal(404, (await f.E.PublicarAsync($"/api/v1/fis/emisor/certificados/{certificado}/retirar", f.Admin, new { version = 1 })).Numero);
        Assert.Equal(404, (await f.E.ReemplazarAsync("/api/v1/fis/claves-concepto", f.Admin, new { alcance = "concepto", conceptoId = concepto, claveProducto = "PS-VIG" })).Numero);
        Assert.Equal(404, (await f.E.ReemplazarAsync("/api/v1/fis/claves-concepto", f.Admin, new { alcance = "categoria", categoriaId = categoria.Propiedad("id"), claveProducto = "PS-VIG" })).Numero);
        Assert.Equal(0, (await f.E.ObtenerAsync("/api/v1/fis/emisor/certificados", f.Admin)).Cuerpo.GetProperty("datos").GetArrayLength());

        // Capturar lo propio no toca lo ajeno; la sesión decide empresa y sucursal.
        await f.EmisorOkAsync();
        Assert.Equal(HttpStatusCode.OK, (await f.E.ReemplazarAsync("/api/v1/fis/sucursal", f.Admin, new { codigoPostal = "00001", zonaHoraria = "UTC" })).Estado);
        Assert.Equal(1, await f.E.ContarAsync("fis_emisor", $"empresa_id = UUID_TO_BIN('{otra}') AND nombre = 'Emisor ajeno' AND version = 1"));
        Assert.Equal(1, await f.E.ContarAsync("fis_sucursal", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') AND version = 1"));
        Assert.Equal(1, await f.E.ContarAsync("fis_certificado", $"id = UUID_TO_BIN('{certificado}') AND version = 1"));
        Assert.Equal(0, await f.E.ContarAsync("fis_clave_concepto"));
        var intruso = await f.E.ReemplazarAsync("/api/v1/fis/emisor", f.Admin, new { rfc = Rfc, nombre = "x", regimenFiscal = "R-PM", ambiente = "pruebas", empresaId = otra, version = 1 });
        Assert.Equal(400, intruso.Numero);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_80_con_FIS_deshabilitado_vender_cobrar_y_devolver_funcionan()
    {
        var m = await EscenarioCorrecciones.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        using var e = m.E;
        await DeshabilitarAsync(e);
        var cliente = await e.ClienteAsync(m.T, "Cliente Inventado");
        var producto = await e.ProductoAsync(m.T, "FIS-6", 100m, existencia: 5m);

        var documento = await m.VenderAsync([new LineaDePrueba(producto, 2m)], cliente);
        await m.CobrarAsync(documento, 200m);
        var linea = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM ven_documento_linea WHERE documento_id = UUID_TO_BIN('{documento}')");
        var pedida = await m.DevolverAsync(documento, await m.VersionAsync(documento), [EscenarioCorrecciones.Linea(linea, 1m)]);
        if (pedida.Estado == HttpStatusCode.PreconditionRequired)
        {
            pedida = await m.DevolverAsync(documento, await m.VersionAsync(documento), [EscenarioCorrecciones.Linea(linea, 1m)], autorizaciones: [await m.AprobarSolicitudAsync(pedida)]);
        }

        Assert.True(pedida.Estado == HttpStatusCode.Created, pedida.Texto);
        Assert.Equal("core.modulo.deshabilitado", (await e.ObtenerAsync("/api/v1/fis/preparacion", m.Cajero)).Codigo);
    }

    [Fact(Timeout = 180_000)]
    public async Task CP_FIS_80_con_FIS_deshabilitado_cobrar_en_caja_y_cortar_funcionan()
    {
        using var m = await MarcoDeCobro.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await DeshabilitarAsync(m.E);
        var turno = await m.TurnoAbiertoAsync(m.Cajero, m.Caja1);

        var venta = await m.VenderAsync(m.Cajero, EscenarioVentas.NuevoId(), 100m, [MarcoDeCobro.Pago("efectivo", 100m)]);
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        var version = await m.E.ConsultarEscalarAsync<int>($"SELECT version FROM pos_turno WHERE id = UUID_TO_BIN('{turno}')");
        var corte = await m.E.CorteAsync(m.Cajero, turno, version, 100m);

        Assert.True(corte.Estado is HttpStatusCode.OK or HttpStatusCode.Created, corte.Texto);
    }

    private static Task DeshabilitarAsync(EscenarioDeSesion e) => e.EjecutarAsync(
        $"INSERT INTO core_modulo_habilitado (id, empresa_id, modulo, habilitado, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'fis', 0, UTC_TIMESTAMP(3)) ON DUPLICATE KEY UPDATE habilitado = 0");
}
