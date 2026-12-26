using System.Globalization;
using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Errores;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Catalogo.Aplicacion.Sincronizacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-832 (SPEC-SYN-002 §7.3 «regla del evento completo»): <c>cat.concepto.creado</c>, <c>cat.precio.cambiado</c> y <c>cat.precio_sucursal.cambiado</c> llevan <c>filas</c> con las
/// filas completas, leídas en la transacción del hecho, y el central las copia idénticas al origen (incluido <c>creado_por</c>). La misma base hace de sucursal y, vaciada, de
/// central. Tipos de evento, tablas y columnas con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class EventosDeCatalogoConFilasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Creado = "cat.concepto.creado";
    private const string Cambiado = "cat.precio.cambiado";
    private const string CambiadoDeSucursal = "cat.precio_sucursal.cambiado";
    private const string Auditoria = "creado_en, creado_por, dispositivo_id, actualizado_en, actualizado_por, version";

    private static readonly string[] Fotos =
    [
        "SELECT id, empresa_id, tipo, codigo, nombre, descripcion, categoria_id, marca_id, unidad_medida_id, maneja_existencias, costo_referencia, estado, sustituto_id, revision_estado, "
        + $"alta_sucursal_id, revision_motivo, {Auditoria} FROM cat_concepto ORDER BY id",
        $"SELECT id, empresa_id, concepto_id, valor, tipo, revision_motivo, {Auditoria} FROM cat_codigo ORDER BY id",
        $"SELECT id, empresa_id, concepto_id, impuesto_id, {Auditoria} FROM cat_concepto_impuesto ORDER BY id",
        "SELECT id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, vigente_hasta, estado, motivo, cancelado_en, cancelado_por, motivo_cancelacion, "
        + $"{Auditoria} FROM cat_precio ORDER BY id",
        "SELECT id, empresa_id, sucursal_id, concepto_id, lista_precio_id, importe, vigente_desde, vigente_hasta, estado, motivo, autorizacion_id, cancelado_en, cancelado_por, "
        + $"motivo_cancelacion, {Auditoria} FROM cat_precio_sucursal ORDER BY id",
    ];

    private static async Task<List<string>> FotoAsync(EscenarioDeSesion e)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        foreach (var consulta in Fotos)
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
            + $"WHERE tipo IN ('{Creado}', '{Cambiado}', '{CambiadoDeSucursal}') ORDER BY secuencia",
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

    private static async Task AplicadoAsync(EscenarioDeSesion e, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == TipoDeAplicacion.Aplicado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
    }

    private static SobreDeEvento SinFilas(SobreDeEvento sobre)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        Assert.True(cuerpo.AsObject().Remove("filas"));
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private static JsonElement Filas(SobreDeEvento sobre) => JsonElement.Parse(sobre.Datos).GetProperty("filas");

    private sealed record Escena(EscenarioDeSesion E, string Admin, string Gerente, string Concepto, string Lista, string Unidad, string Impuesto) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    private async Task<Escena> EscenaAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin", [.. EscenarioCatalogo.TodosLosPermisos, PermisosDeCatalogo.PrecioSucursalAdministrar]);
        _ = await e.CrearUsuarioConRolAsync("gerente", [PermisosDeCatalogo.PrecioSucursalAdministrar, PermisosDeCatalogo.PrecioConsultar], TipoDeAlcance.Sucursal);
        var gerente = await e.TokenDeAsync("gerente");
        var unidad = await e.UnidadAsync(admin);
        var impuesto = (await e.PublicarAsync("/api/v1/cat/impuestos", admin, new { clave = "IMP", nombre = "Impuesto ficticio", tasa = 16 })).Propiedad("id")!;
        var lista = await e.ListaAsync(admin);
        var r = await e.ConceptoAsync(admin, unidad, "FIL-832", costo: 147.3125m, extra: new { impuestoIds = new[] { impuesto }, codigos = new[] { new { codigo = "7500000008329", tipo = "barras" } } });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return new Escena(e, admin, gerente, r.Propiedad("id")!, lista, unidad, impuesto);
    }

    /// <summary>Hace de central la misma base: sin el catálogo del concepto ni sus precios; la unidad, el impuesto, la lista y los usuarios ya están.</summary>
    private static Task VaciarAsync(EscenarioDeSesion e) =>
        e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; DELETE FROM cat_precio_sucursal; DELETE FROM cat_precio; DELETE FROM cat_concepto_impuesto; DELETE FROM cat_codigo; DELETE FROM cat_concepto; "
            + "SET FOREIGN_KEY_CHECKS = 1;");

    [Fact(Timeout = 60_000)]
    public async Task El_alta_del_concepto_publica_las_filas_completas_y_el_central_obtiene_la_fila_identica_con_creado_por()
    {
        using var s = await EscenaAsync();
        var e = s.E;
        var sobre = (await BandejaAsync(e)).Single(x => x.Tipo == Creado);

        var filas = Filas(sobre);
        Assert.Equal(1, filas.GetProperty("cat_concepto").GetArrayLength());
        Assert.Equal(1, filas.GetProperty("cat_codigo").GetArrayLength());
        Assert.Equal(1, filas.GetProperty("cat_concepto_impuesto").GetArrayLength());
        var concepto = filas.GetProperty("cat_concepto")[0];
        Assert.Equal(s.Concepto, concepto.GetProperty("id").GetString());
        Assert.Equal(147.3125m, concepto.GetProperty("costo_referencia").GetDecimal());
        Assert.False(string.IsNullOrEmpty(concepto.GetProperty("creado_por").GetString()));
        Assert.False(string.IsNullOrEmpty(filas.GetProperty("cat_codigo")[0].GetProperty("creado_por").GetString()));
        Assert.Equal(s.Impuesto, filas.GetProperty("cat_concepto_impuesto")[0].GetProperty("impuesto_id").GetString());

        var origen = await FotoAsync(e);
        await VaciarAsync(e);
        await AplicadoAsync(e, sobre);
        Assert.Equal(origen, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("cat_concepto", "creado_por IS NOT NULL"));

        await AplicadoAsync(e, sobre);
        Assert.Equal(origen, await FotoAsync(e));
    }

    [Fact(Timeout = 60_000)]
    public async Task Los_precios_publican_la_fila_y_la_vecina_que_cerraron_y_el_central_los_copia_identicos()
    {
        using var s = await EscenaAsync();
        var e = s.E;
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(s.Admin, s.Concepto, s.Lista, 231.47m)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var programado = await e.PrecioAsync(s.Admin, s.Concepto, s.Lista, 250.19m, e.Reloj.Ahora.AddDays(2));
        Assert.True(programado.Estado == HttpStatusCode.Created, programado.Texto);
        var id = programado.Cuerpo.GetProperty("precio").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"/api/v1/cat/precios/{id}/cancelar", s.Admin, new { motivo = "Ya no" })).Estado);

        var sobres = (await BandejaAsync(e)).Where(x => x.Tipo == Cambiado).ToList();
        Assert.Equal(3, sobres.Count);
        Assert.Equal(1, Filas(sobres[0]).GetProperty("cat_precio").GetArrayLength());
        Assert.Equal(2, Filas(sobres[1]).GetProperty("cat_precio").GetArrayLength());
        Assert.Equal(2, Filas(sobres[2]).GetProperty("cat_precio").GetArrayLength());
        Assert.All(Filas(sobres[1]).GetProperty("cat_precio").EnumerateArray(), f => Assert.False(string.IsNullOrEmpty(f.GetProperty("creado_por").GetString())));

        var origen = await FotoAsync(e);
        await VaciarAsync(e);
        foreach (var sobre in (await BandejaAsync(e)).Where(x => x.Tipo is Creado or Cambiado))
        {
            await AplicadoAsync(e, sobre);
        }

        Assert.Equal(origen, await FotoAsync(e));
        Assert.Equal(0, await e.ContarAsync("cat_precio", "creado_por IS NULL"));
        Assert.Equal(1, await e.ContarAsync("cat_precio", "abierto = 1 AND importe = 231.47 AND version = 3"));
    }

    [Fact(Timeout = 60_000)]
    public async Task El_precio_de_sucursal_publica_creado_por_y_el_central_ya_no_lo_deja_nulo()
    {
        using var s = await EscenaAsync();
        var e = s.E;
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(s.Admin, s.Concepto, s.Lista, 231.47m)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/cat/politicas-precio-sucursal", s.Admin, new { listaPrecioId = s.Lista, variacionMinPct = -10m, variacionMaxPct = 5m })).Estado);
        var precios = "/api/v1/cat/precios-sucursal";
        var alta = await e.PublicarAsync(precios, s.Gerente, new { conceptoId = s.Concepto, listaPrecioId = s.Lista, importe = 219.83m, motivo = "Competencia ficticia" });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var programado = await e.PublicarAsync(precios, s.Gerente, new { conceptoId = s.Concepto, listaPrecioId = s.Lista, importe = 225.19m, motivo = "Ajuste ficticio", vigenteDesde = e.Reloj.Ahora.AddDays(2) });
        Assert.True(programado.Estado == HttpStatusCode.Created, programado.Texto);
        var id = programado.Cuerpo.GetProperty("precio").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{precios}/{id}/cancelar", s.Gerente, new { motivo = "Ya no" })).Estado);

        var sobres = (await BandejaAsync(e)).Where(x => x.Tipo == CambiadoDeSucursal).ToList();
        Assert.Equal(3, sobres.Count);
        Assert.Equal(1, Filas(sobres[0]).GetProperty("cat_precio_sucursal").GetArrayLength());
        Assert.Equal(2, Filas(sobres[1]).GetProperty("cat_precio_sucursal").GetArrayLength());
        Assert.All(
            sobres.SelectMany(x => Filas(x).GetProperty("cat_precio_sucursal").EnumerateArray()),
            f => Assert.False(string.IsNullOrEmpty(f.GetProperty("creado_por").GetString())));

        var origen = await FotoAsync(e);
        await VaciarAsync(e);
        foreach (var sobre in await BandejaAsync(e))
        {
            await AplicadoAsync(e, sobre);
        }

        Assert.Equal(origen, await FotoAsync(e));
        Assert.Equal(2, await e.ContarAsync("cat_precio_sucursal"));
        Assert.Equal(0, await e.ContarAsync("cat_precio_sucursal", "creado_por IS NULL"));
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal", "abierto = 1 AND importe = 219.83"));
    }

    [Fact(Timeout = 60_000)]
    public async Task Un_evento_sin_filas_de_antes_se_sigue_aplicando_con_su_cuerpo()
    {
        using var s = await EscenaAsync();
        var e = s.E;
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(s.Admin, s.Concepto, s.Lista, 231.47m)).Estado);
        var sobres = await BandejaAsync(e);
        await VaciarAsync(e);

        foreach (var sobre in sobres.Where(x => x.Tipo is Creado or Cambiado))
        {
            await AplicadoAsync(e, SinFilas(sobre));
        }

        Assert.Equal(1, await e.ContarAsync("cat_concepto"));
        Assert.Equal(1, await e.ContarAsync("cat_codigo"));
        Assert.Equal(1, await e.ContarAsync("cat_precio", "abierto = 1 AND importe = 231.47"));
    }

    [Fact(Timeout = 60_000)]
    public async Task Un_evento_con_filas_de_una_tabla_ajena_al_evento_va_a_error_y_no_se_escribe()
    {
        using var s = await EscenaAsync();
        var e = s.E;
        var sobre = (await BandejaAsync(e)).Single(x => x.Tipo == Creado);
        await VaciarAsync(e);

        var ajena = JsonNode.Parse(sobre.Datos)!;
        ajena["filas"]!.AsObject()["cat_precio"] = new JsonArray();
        var r = await AplicarAsync(e, sobre with { Datos = ajena.ToJsonString() });

        Assert.Equal(TipoDeAplicacion.Error, r.Tipo);
        Assert.Equal(0, await e.ContarAsync("cat_concepto"));
    }

    [Fact(Timeout = 60_000)]
    public async Task SYN_002_7_3_un_precio_con_importe_del_cuerpo_distinto_al_de_la_fila_raiz_va_a_error_y_no_se_escribe()
    {
        using var s = await EscenaAsync();
        var e = s.E;
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(s.Admin, s.Concepto, s.Lista, 231.47m)).Estado);
        var sobre = (await BandejaAsync(e)).Single(x => x.Tipo == Cambiado);
        await VaciarAsync(e);

        var alterado = JsonNode.Parse(sobre.Datos)!;
        alterado["importe"] = 999.99m;
        var r = await AplicarAsync(e, sobre with { Datos = alterado.ToJsonString() });

        Assert.Equal(TipoDeAplicacion.Error, r.Tipo);
        Assert.Equal(0, await e.ContarAsync("cat_precio"));
    }

    [Fact(Timeout = 60_000)]
    public async Task SYN_002_7_3_una_fila_vecina_de_otra_lista_que_la_del_evento_va_a_error_y_no_se_escribe()
    {
        using var s = await EscenaAsync();
        var e = s.E;
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(s.Admin, s.Concepto, s.Lista, 231.47m)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(s.Admin, s.Concepto, s.Lista, 250.19m, e.Reloj.Ahora.AddDays(2))).Estado);
        var sobre = (await BandejaAsync(e)).Where(x => x.Tipo == Cambiado).Last();
        await VaciarAsync(e);

        var alterado = JsonNode.Parse(sobre.Datos)!;
        var raiz = alterado["id"]!.GetValue<string>();
        var vecina = alterado["filas"]!["cat_precio"]!.AsArray().Select(f => f!.AsObject()).Single(f => f["id"]!.GetValue<string>() != raiz);
        vecina["lista_precio_id"] = Guid.CreateVersion7().ToString();
        var r = await AplicarAsync(e, sobre with { Datos = alterado.ToJsonString() });

        Assert.Equal(TipoDeAplicacion.Error, r.Tipo);
        Assert.Equal(0, await e.ContarAsync("cat_precio"));
    }

    [Fact(Timeout = 60_000)]
    public async Task Un_evento_que_pasa_de_1_MiB_falla_con_un_error_claro_y_no_se_trunca()
    {
        using var s = await EscenaAsync();
        var e = s.E;
        await e.EjecutarAsync(
            "SET SESSION cte_max_recursion_depth = 10000; INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en) "
            + $"WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 4500) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), "
            + $"UUID_TO_BIN('{s.Concepto}'), CONCAT('SEC-', LPAD(i, 6, '0')), 'secundario', UTC_TIMESTAMP(3) FROM n");
        var antes = await e.ContarAsync("syn_bandeja_salida");

        var error = await Assert.ThrowsAsync<EventoDeCatalogoExcedeElTopeException>(() => e.EnOperacionAsync(x => x.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                await x.GetRequiredService<RegistroDeCambios>().EventoAsync(
                    EscenarioDeSesion.SesionDe(Guid.CreateVersion7()), Creado, new { Id = Guid.Parse(s.Concepto), EmpresaId = EscenarioDeSesion.EmpresaId }, ct);
                return Resultado.Correcto();
            },
            CancellationToken.None)));

        Assert.Contains("cat.evento.filas_excede_el_tope", error.Message, StringComparison.Ordinal);
        Assert.Equal(antes, await e.ContarAsync("syn_bandeja_salida"));
    }

    [Fact(Timeout = 60_000)]
    public async Task IT_832_SYN_002_7_3_el_evento_que_no_cabe_responde_422_de_regla_con_su_codigo_y_no_500()
    {
        var contexto = new DefaultHttpContext();
        contexto.Response.Body = new MemoryStream();
        var excepcion = new EventoDeCatalogoExcedeElTopeException("cat.evento.filas_excede_el_tope: no cabe.");
        await new ManejoErroresMiddleware(_ => throw excepcion, NullLogger<ManejoErroresMiddleware>.Instance).InvokeAsync(contexto);
        contexto.Response.Body.Position = 0;
        var cuerpo = JsonNode.Parse(await new StreamReader(contexto.Response.Body).ReadToEndAsync())!;
        Assert.Equal(422, contexto.Response.StatusCode);
        Assert.Equal("regla-negocio", (string)cuerpo["tipo"]!);
        Assert.Equal("cat.evento.filas_excede_el_tope", (string)cuerpo["codigo"]!);
    }
}
