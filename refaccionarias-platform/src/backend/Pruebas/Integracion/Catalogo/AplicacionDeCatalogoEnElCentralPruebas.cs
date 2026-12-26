using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-546 (SPEC-CAT-003 §6 y §8, CP-8 y CP-9; SPEC-SYN-002 §7.3, §8.3 (3 y 6) y §13.3; BR-CORE-001): el central aplica el alta urgente y la versión espera mientras
/// haya códigos repetidos. Tipos de evento, campos y códigos de error con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class AplicacionDeCatalogoEnElCentralPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Creado = "cat.concepto.creado";
    private const string Cambiado = "cat.precio.cambiado";
    private const string Barras = "7500000005461";

    private static readonly string[] Consultas =
    [
        "SELECT id, empresa_id, tipo, codigo, nombre, descripcion, categoria_id, marca_id, unidad_medida_id, maneja_existencias, costo_referencia, estado, sustituto_id, revision_estado, alta_sucursal_id, creado_en, version, revision_motivo FROM cat_concepto ORDER BY id",
        "SELECT id, empresa_id, concepto_id, valor, tipo, revision_motivo FROM cat_codigo ORDER BY id",
        "SELECT id, empresa_id, concepto_id, impuesto_id FROM cat_concepto_impuesto ORDER BY id",
        "SELECT id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, vigente_hasta, estado, motivo, creado_en, version FROM cat_precio ORDER BY id",
    ];

    private static async Task<List<string>> FotoAsync(EscenarioDeSesion e)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var consulta in Consultas)
        {
            await using var lector = await new MySqlCommand(consulta, conexion).ExecuteReaderAsync();
            while (await lector.ReadAsync())
            {
                filas.Add(string.Join("|", Enumerable.Range(0, lector.FieldCount).Select(i => lector.IsDBNull(i)
                    ? "NULL"
                    : lector.GetValue(i) switch
                    {
                        byte[] b => Convert.ToHexString(b),
                        DateTime f => f.ToString("O", CultureInfo.InvariantCulture),
                        var v => Convert.ToString(v, CultureInfo.InvariantCulture)!,
                    })));
            }
        }

        return filas;
    }

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            "SELECT id, tipo, version_tipo, empresa_id, sucursal_id, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida "
            + $"WHERE tipo IN ('{Creado}', '{Cambiado}') ORDER BY secuencia",
            conexion).ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            sobres.Add(new SobreDeEvento(
                lector.GetGuid(0), lector.GetString(1), lector.GetInt32(2), Guid.Empty, lector.GetGuid(3), lector.GetGuid(4), null, null, Guid.NewGuid(), 1, lector.GetInt64(5),
                new DateTimeOffset(DateTime.SpecifyKind(lector.GetDateTime(6), DateTimeKind.Utc)), lector.GetString(7)));
        }

        return sobres;
    }

    /// <summary>Como SYN: el evento corre en una transacción que solo se confirma si quedó aplicado.</summary>
    private static async Task<ResultadoDeAplicacion> AplicarAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        ResultadoDeAplicacion? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var aplicador = s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo));
                resultado = await aplicador.AplicarAsync(sobre, ct);
                return resultado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None));
        return resultado!;
    }

    private static async Task EsperaAsync(EscenarioDeSesion e, TipoDeAplicacion esperado, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == esperado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        _ = cuerpo.AsObject().Remove("filas");
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static string Nuevo() => Guid.CreateVersion7().ToString();

    /// <summary>El alta urgente de otra pieza: los mismos datos con identificadores, código y código de barras propios.</summary>
    private static SobreDeEvento Otra(SobreDeEvento sobre, string codigo, string barras) => Con(sobre, c =>
    {
        c["id"] = Nuevo();
        c["codigo"] = codigo;
        c["codigos"]![0]!["id"] = Nuevo();
        c["codigos"]![0]!["codigo"] = barras;
        c["impuestos"]![0]!["id"] = Nuevo();
    });

    /// <summary>Una sucursal enlazada que da de alta una pieza urgente con costo y código de barras.</summary>
    private async Task<(EscenarioDeSesion E, SobreDeEvento Concepto, SobreDeEvento Precio)> AltaEnLaSucursalAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin");
        var mostrador = await e.UsuarioAsync("mostrador", "cat.producto.alta_urgente", "cat.costo.consultar");
        var unidad = await e.UnidadAsync(admin);
        var categoria = (await e.PublicarAsync("/api/v1/cat/categorias", admin, new { clave = "URG", nombre = "Categoría ficticia" })).Propiedad("id")!;
        var impuesto = (await e.PublicarAsync("/api/v1/cat/impuestos", admin, new { clave = "IMP", nombre = "Impuesto ficticio", tasa = 16 })).Propiedad("id")!;
        var lista = await e.ListaAsync(admin);
        await e.EjecutarAsync(
            "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, estado, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), 'https://central.prueba.invalid', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'adoptar', UNHEX(SHA2('prueba-546', 256)), 1, 'enlazado', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");

        var alta = await e.PublicarAsync("/api/v1/cat/conceptos/alta-urgente", mostrador, new
        {
            codigo = "URG-546",
            nombre = "Pieza urgente ficticia",
            unidadMedidaId = unidad,
            categoriaId = categoria,
            impuestoIds = new[] { impuesto },
            codigos = new[] { new { codigo = Barras, tipo = "barras" } },
            precio = new { listaPrecioId = lista, importe = 231.47m },
            costoReferencia = 147.3125m,
            nota = "Llegó de proveedor ficticio",
        });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var sobres = await BandejaAsync(e);
        return (e, sobres.Single(s => s.Tipo == Creado), sobres.Single(s => s.Tipo == Cambiado));
    }

    /// <summary>Hace de central la misma base, sin el concepto: la unidad, la categoría, el impuesto y la lista ya están, como en el central.</summary>
    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync("SET FOREIGN_KEY_CHECKS = 0; DELETE FROM cat_precio; DELETE FROM cat_concepto_impuesto; DELETE FROM cat_codigo; DELETE FROM cat_concepto; SET FOREIGN_KEY_CHECKS = 1;");

    [Fact(Timeout = 240_000)]
    public async Task CP_8_el_central_copia_el_alta_urgente_y_aplicarla_dos_veces_no_cambia_nada()
    {
        var (e, concepto, precio) = await AltaEnLaSucursalAsync();
        using var _ = e;
        var enLaSucursal = await FotoAsync(e);
        await VaciarAsync(e);

        // El precio antes que su producto espera (§8.3 punto 4).
        await EsperaAsync(e, TipoDeAplicacion.Falta, precio);
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, concepto);
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, precio);
        Assert.Equal(enLaSucursal, await FotoAsync(e));

        await EsperaAsync(e, TipoDeAplicacion.Aplicado, concepto);
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, precio);
        Assert.Equal(enLaSucursal, await FotoAsync(e));

        // Los dos declaran el concepto, para aplicarse en orden.
        var claves = await e.EnOperacionAsync(s => Task.FromResult(
            new[] { concepto, precio }.Select(x => s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(x.Tipo)).Claves(x).Single()).ToList()));
        Assert.All(claves, c => Assert.Equal(("cat.concepto", Guid.Parse((string)JsonNode.Parse(concepto.Datos)!["id"]!)), (c.Tipo, c.Id)));

        // Un precio nuevo del mismo concepto cierra al anterior, como en la sucursal; con el mismo inicio no se pisa: va a revisión.
        var desde = new DateTimeOffset(2027, 1, 15, 8, 0, 0, TimeSpan.Zero); // con milisegundos, como en los eventos
        var siguiente = Con(precio, p =>
        {
            p["id"] = Nuevo();
            p["importe"] = 250.19m;
            p["vigenteDesde"] = desde.ToString("O", CultureInfo.InvariantCulture);
        });
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, siguiente);
        Assert.Equal(1, await e.ContarAsync("cat_precio", "abierto = 1 AND importe = 250.19"));
        Assert.Equal(1, await e.ContarAsync("cat_precio", "vigente_hasta IS NOT NULL AND importe = 231.47"));
        await EsperaAsync(e, TipoDeAplicacion.Error, Con(siguiente, p => p["id"] = Nuevo()));
        Assert.Equal(2, await e.ContarAsync("cat_precio"));

        // La cancelación avanza la versión; una versión vieja que llega tarde no la deshace ni cambia el importe.
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, Con(siguiente, p =>
        {
            p["estado"] = "cancelado";
            p["version"] = 2;
            p["canceladoEn"] = DateTimeOffset.UtcNow.ToString("O", CultureInfo.InvariantCulture);
        }));
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, siguiente);
        Assert.Equal(1, await e.ContarAsync("cat_precio", "estado = 'cancelado' AND importe = 250.19 AND version = 2"));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_lo_de_otra_empresa_va_a_revision_y_lo_que_no_ha_llegado_espera()
    {
        var (e, concepto, precio) = await AltaEnLaSucursalAsync();
        using var _ = e;
        await VaciarAsync(e);
        var otra = EscenarioDeSesion.OtraEmpresaId;
        var categoria = Guid.CreateVersion7();
        var ajeno = Guid.CreateVersion7();
        await e.EjecutarAsync($"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, activo, creado_en) VALUES (UUID_TO_BIN('{categoria}'), UUID_TO_BIN('{otra}'), 'AJ', 'Ajena', 1, UTC_TIMESTAMP(3))");
        await e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"SELECT UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{otra}'), 'producto', 'AJ-1', 'Ajeno', id, 1, 'activo', UTC_TIMESTAMP(3) FROM cat_unidad_medida LIMIT 1");

        await EsperaAsync(e, TipoDeAplicacion.OtraEmpresa, concepto with { EmpresaId = otra });
        await EsperaAsync(e, TipoDeAplicacion.OtraEmpresa, Con(concepto, c => c["categoriaId"] = categoria.ToString()));
        await EsperaAsync(e, TipoDeAplicacion.OtraEmpresa, Con(concepto, c => c["id"] = ajeno.ToString()));
        await EsperaAsync(e, TipoDeAplicacion.OtraEmpresa, Con(precio, p => p["conceptoId"] = ajeno.ToString()));
        await EsperaAsync(e, TipoDeAplicacion.Falta, Con(concepto, c => c["categoriaId"] = Nuevo()));
        await EsperaAsync(e, TipoDeAplicacion.Error, Con(concepto, c => c["revisionEstado"] = "adoptado"));
        await EsperaAsync(e, TipoDeAplicacion.Error, Con(concepto, c => c["altaSucursalId"] = EscenarioDeSesion.OtraSucursalId.ToString()));
        await EsperaAsync(e, TipoDeAplicacion.Error, Con(concepto, c => c.AsObject().Remove("unidadMedidaId")));
        Assert.Equal(1, await e.ContarAsync("cat_concepto"));
        Assert.Equal(0, await e.ContarAsync("cat_precio"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_9_el_codigo_repetido_se_guarda_marcado_y_solo_el_central_exime_la_llave()
    {
        var (e, concepto, _) = await AltaEnLaSucursalAsync();
        using var __ = e;

        // En la sucursal la llave sigue: ni otra pieza urgente «por revisar» repite código ni código de barras.
        var repetidoEnLaSucursal = await Assert.ThrowsAsync<MySqlException>(() => e.EjecutarAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, revision_estado, creado_en) "
            + "SELECT UUID_TO_BIN(UUID()), empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, revision_estado, creado_en FROM cat_concepto"));
        Assert.Equal(1062, repetidoEnLaSucursal.Number);
        repetidoEnLaSucursal = await Assert.ThrowsAsync<MySqlException>(() => e.EjecutarAsync(
            "INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en) SELECT UUID_TO_BIN(UUID()), empresa_id, concepto_id, valor, tipo, creado_en FROM cat_codigo"));
        Assert.Equal(1062, repetidoEnLaSucursal.Number);

        // En el central, con la pieza ya aplicada, llega la de otra alta con el mismo código interno y de barras.
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, concepto);
        var segunda = Otra(concepto, "urg-546", Barras);
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, segunda);
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, segunda);
        Assert.Equal(2, await e.ContarAsync("cat_concepto"));
        Assert.Equal(1, await e.ContarAsync("cat_concepto", "revision_motivo = 'codigo_repetido' AND codigo = 'urg-546' AND revision_estado = 'por_revisar'"));
        Assert.Equal(2, await e.ContarAsync("cat_codigo", $"valor = '{Barras}'"));
        Assert.Equal(1, await e.ContarAsync("cat_codigo", "revision_motivo = 'codigo_repetido'"));

        // Solo el código de barras repetido: la pieza conserva su código interno protegido.
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, Otra(concepto, "URG-547", Barras));
        Assert.Equal(1, await e.ContarAsync("cat_concepto", "revision_motivo IS NULL AND codigo = 'URG-547'"));
        Assert.Equal(2, await e.ContarAsync("cat_codigo", "revision_motivo = 'codigo_repetido'"));

        // Lo que no es un alta urgente no se marca: un código repetido sigue siendo un error.
        await Assert.ThrowsAsync<MySqlException>(() => AplicarAsync(e, Con(Otra(concepto, "URG-546", "7500000005478"), c => c.AsObject().Remove("revisionEstado"))));
        Assert.Equal(3, await e.ContarAsync("cat_concepto"));
    }

    [Fact(Timeout = 240_000)]
    public async Task CP_9_dos_sucursales_con_el_mismo_codigo_quedan_las_dos_y_la_version_no_se_publica_hasta_resolver()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var empresa = EscenarioDeSesion.EmpresaId;
        var unidad = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES (UUID_TO_BIN('{unidad}'), UUID_TO_BIN('{empresa}'), 'PZA', 'Pieza', 1, UTC_TIMESTAMP(3))");

        string Alta(Guid id, Guid sucursal, string codigo = "URG-DOS", string codigos = "") =>
            "{\"id\":\"" + id + "\",\"empresaId\":\"" + empresa + "\",\"sucursalId\":\"" + sucursal + "\",\"tipo\":\"producto\",\"codigo\":\"" + codigo + "\",\"nombre\":\"Pieza ficticia\","
            + "\"unidadMedidaId\":\"" + unidad + "\",\"manejaExistencias\":true,\"estado\":\"activo\",\"revisionEstado\":\"por_revisar\",\"altaSucursalId\":\"" + sucursal + "\","
            + "\"codigos\":[" + codigos + "],\"impuestos\":[],\"version\":1,\"creadoEn\":\"2026-11-30T11:00:00.000+00:00\"}";

        var tokens = new Dictionary<Guid, string>();
        foreach (var (sucursal, n) in new[] { (ArnesDeAplicacion.S1, 1), (ArnesDeAplicacion.S2, 2) })
        {
            var (_, token, servidor) = await c.EnlaceConTokenAsync(sucursal);
            using var __ = servidor;
            tokens[sucursal] = token;
            await ArnesDeAplicacion.EnviarAsync(c, token, sucursal, 1, [new EventoDePrueba(Creado, Alta(ArnesDeAplicacion.G(n, 0x546), sucursal), ArnesDeAplicacion.G(n, 0xa01))]);
            Assert.Equal((1, 0), await c.AplicarAsync(sucursal) is var v ? (v.Aplicadas, v.Detenidas) : default);
        }

        Assert.Equal(2, await ArnesDeAplicacion.NumeroAsync(c, "SELECT COUNT(*) FROM cat_concepto WHERE codigo = 'URG-DOS' AND revision_estado = 'por_revisar'"));
        Assert.Equal(1, await ArnesDeAplicacion.NumeroAsync(c, "SELECT COUNT(*) FROM cat_concepto WHERE revision_motivo = 'codigo_repetido' AND alta_sucursal_id = UUID_TO_BIN('" + ArnesDeAplicacion.S2 + "')"));

        async Task<string> PublicarAsync()
        {
            await using var alcance = c.Servicios.CreateAsyncScope();
            var r = await alcance.ServiceProvider.GetRequiredService<PublicarVersion>().EjecutarAsync(EscenarioCentral.Sesion, "empresa", "Versión de prueba", CancellationToken.None);
            return r.EsCorrecto ? "publicada" : r.Error!.Codigo;
        }

        Assert.Equal("syn.version.no_publicable", await PublicarAsync());

        // Resuelta (la oficina le da otro código y quita la marca), la versión pasa ese punto: aquí solo le falta la clave de firma.
        _ = await c.EjecutarSqlAsync("UPDATE cat_concepto SET codigo = 'URG-DOS-2', revision_motivo = NULL WHERE revision_motivo = 'codigo_repetido'");
        Assert.Equal("syn.version.sin_clave_de_firma", await PublicarAsync());

        // Solo el código de barras repetido (códigos internos distintos): la versión también espera.
        foreach (var (sucursal, n) in new[] { (ArnesDeAplicacion.S1, 3), (ArnesDeAplicacion.S2, 4) })
        {
            var codigos = "{\"id\":\"" + ArnesDeAplicacion.G(n, 0x547) + "\",\"codigo\":\"7500000005485\",\"tipo\":\"barras\"}";
            await ArnesDeAplicacion.EnviarAsync(
                c, tokens[sucursal], sucursal, 2, [new EventoDePrueba(Creado, Alta(ArnesDeAplicacion.G(n, 0x546), sucursal, "URG-BARRAS-" + n, codigos), ArnesDeAplicacion.G(n, 0xa01))]);
            Assert.Equal(1, (await c.AplicarAsync(sucursal)).Aplicadas);
        }

        Assert.Equal(0, await ArnesDeAplicacion.NumeroAsync(c, "SELECT COUNT(*) FROM cat_concepto WHERE revision_motivo IS NOT NULL"));
        Assert.Equal(1, await ArnesDeAplicacion.NumeroAsync(c, "SELECT COUNT(*) FROM cat_codigo WHERE revision_motivo = 'codigo_repetido'"));
        Assert.Equal("syn.version.no_publicable", await PublicarAsync());
    }
}
