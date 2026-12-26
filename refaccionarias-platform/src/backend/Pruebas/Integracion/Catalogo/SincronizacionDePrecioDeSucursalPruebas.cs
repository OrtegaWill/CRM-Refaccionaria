using System.Globalization;
using System.Net;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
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
/// IT-607 (SPEC-CAT-002 §4, DV2-10; SPEC-SYN-002 §7.2 y §8.3 (3 y 6); BR-CORE-001): el central aplica <c>cat.precio_sucursal.cambiado</c>. La misma base hace de
/// sucursal (publica los eventos) y, vaciada, de central. Tipo de evento, campos y referencias con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class SincronizacionDePrecioDeSucursalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Cambiado = "cat.precio_sucursal.cambiado";
    private const string Precios = "/api/v1/cat/precios-sucursal";

    private const string Foto =
        "SELECT id, empresa_id, sucursal_id, concepto_id, lista_precio_id, importe, vigente_desde, vigente_hasta, estado, motivo, autorizacion_id, cancelado_en, cancelado_por, "
        + "motivo_cancelacion, creado_en, version FROM cat_precio_sucursal ORDER BY id";

    private static async Task<List<string>> FotoAsync(EscenarioDeSesion e)
    {
        var filas = new List<string>();
        await using var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(Foto, conexion).ExecuteReaderAsync();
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

        return filas;
    }

    private static async Task<List<SobreDeEvento>> BandejaAsync(EscenarioDeSesion e)
    {
        var sobres = new List<SobreDeEvento>();
        await using var conexion = new MySqlConnection(e.Cadena + ";GuidFormat=Binary16");
        await conexion.OpenAsync();
        await using var lector = await new MySqlCommand(
            $"SELECT id, tipo, version_tipo, empresa_id, sucursal_id, secuencia, ocurrio_en, CAST(cuerpo AS CHAR) FROM syn_bandeja_salida WHERE tipo = '{Cambiado}' ORDER BY secuencia",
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

    private static async Task<ResultadoDeAplicacion> EsperaAsync(EscenarioDeSesion e, TipoDeAplicacion esperado, SobreDeEvento sobre)
    {
        var r = await AplicarAsync(e, sobre);
        Assert.True(r.Tipo == esperado, $"{sobre.Tipo}: {r.Tipo} {r.Detalle} {r.Referencia}");
        return r;
    }

    private static SobreDeEvento Con(SobreDeEvento sobre, Action<JsonNode> cambio)
    {
        var cuerpo = JsonNode.Parse(sobre.Datos)!;
        _ = cuerpo.AsObject().Remove("filas");
        cambio(cuerpo);
        return sobre with { Datos = cuerpo.ToJsonString() };
    }

    private sealed record Sucursal(EscenarioDeSesion E, string Concepto, string Lista, SobreDeEvento Alta, SobreDeEvento Programado, SobreDeEvento Cancelacion, List<string> Foto);

    /// <summary>
    /// En la sucursal: un precio de sucursal, otro programado que lo cierra y la cancelación del programado, que reabre el primero. Después la misma base se vacía de
    /// precios de sucursal para hacer de central (concepto, lista y usuarios ya están, como en el central).
    /// </summary>
    private async Task<Sucursal> SucursalAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin", [.. EscenarioCatalogo.TodosLosPermisos, PermisosDeCatalogo.PrecioSucursalAdministrar]);
        _ = await e.CrearUsuarioConRolAsync("gerente", [PermisosDeCatalogo.PrecioSucursalAdministrar, PermisosDeCatalogo.PrecioConsultar], TipoDeAlcance.Sucursal);
        var gerente = await e.TokenDeAsync("gerente");
        var unidad = await e.UnidadAsync(admin);
        var concepto = (await e.ConceptoAsync(admin, unidad, "SPS-607")).Propiedad("id")!;
        var lista = await e.ListaAsync(admin);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 231.47m)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/cat/politicas-precio-sucursal", admin, new { listaPrecioId = lista, variacionMinPct = -10m, variacionMaxPct = 5m })).Estado);

        var alta = await e.PublicarAsync(Precios, gerente, new { conceptoId = concepto, listaPrecioId = lista, importe = 219.83m, motivo = "Competencia ficticia" });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(1));
        var programado = await e.PublicarAsync(Precios, gerente, new { conceptoId = concepto, listaPrecioId = lista, importe = 225.19m, motivo = "Ajuste ficticio", vigenteDesde = e.Reloj.Ahora.AddDays(2) });
        Assert.True(programado.Estado == HttpStatusCode.Created, programado.Texto);
        var id = programado.Cuerpo.GetProperty("precio").GetProperty("id").GetString();
        Assert.Equal(HttpStatusCode.OK, (await e.PublicarAsync($"{Precios}/{id}/cancelar", gerente, new { motivo = "Ya no" })).Estado);

        var foto = await FotoAsync(e);
        var sobres = await BandejaAsync(e);
        Assert.Equal(3, sobres.Count);
        await e.EjecutarAsync("DELETE FROM cat_precio_sucursal");
        return new Sucursal(e, concepto, lista, sobres[0], sobres[1], sobres[2], foto);
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_CAT_002_4_el_central_copia_alta_cierre_y_cancelacion_y_repetir_no_cambia_nada()
    {
        var s = await SucursalAsync();
        using var e = s.E;

        await EsperaAsync(e, TipoDeAplicacion.Aplicado, s.Alta);
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, s.Programado);

        // El alta del programado cerró al abierto anterior, como en la sucursal.
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal", "abierto = 1 AND importe = 225.19"));
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal", "vigente_hasta IS NOT NULL AND importe = 219.83 AND version = 2"));

        // La cancelación cancela el programado y reabre el anterior: queda igual que en la sucursal.
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, s.Cancelacion);
        Assert.Equal(s.Foto, await FotoAsync(e));
        Assert.Equal(0, await e.ContarAsync("cat_precio_sucursal", "creado_por IS NULL"));

        // Repetir los tres (y una versión vieja que llega tarde) no duplica filas ni vuelve a cerrar el abierto.
        foreach (var sobre in new[] { s.Alta, s.Programado, s.Cancelacion, s.Programado })
        {
            await EsperaAsync(e, TipoDeAplicacion.Aplicado, sobre);
        }

        Assert.Equal(s.Foto, await FotoAsync(e));
        Assert.Equal(1, await e.ContarAsync("cat_precio_sucursal", "abierto = 1 AND importe = 219.83"));

        // Declara el concepto, para esperar detrás de su alta.
        var claves = await e.EnOperacionAsync(x => Task.FromResult(x.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(Cambiado)).Claves(s.Alta)));
        Assert.Equal(("cat.concepto", Guid.Parse(s.Concepto)), (claves.Single().Tipo, claves.Single().Id));
    }

    [Fact(Timeout = 240_000)]
    public async Task SPEC_SYN_002_8_3_lo_que_no_ha_llegado_espera_y_sin_aplicar_no_queda_nada()
    {
        var s = await SucursalAsync();
        using var e = s.E;

        var sinConcepto = await EsperaAsync(e, TipoDeAplicacion.Falta, Con(s.Alta, p => p["conceptoId"] = Guid.CreateVersion7().ToString()));
        Assert.Equal("cat.concepto", sinConcepto.Referencia!.Tipo);
        var sinLista = await EsperaAsync(e, TipoDeAplicacion.Falta, Con(s.Alta, p => p["listaPrecioId"] = Guid.CreateVersion7().ToString()));
        Assert.Equal("cat.lista_precio", sinLista.Referencia!.Tipo);
        Assert.Equal(0, await e.ContarAsync("cat_precio_sucursal"));

        await EsperaAsync(e, TipoDeAplicacion.Aplicado, s.Alta);
        await EsperaAsync(e, TipoDeAplicacion.Aplicado, s.Programado);
        var antes = await FotoAsync(e);

        // Quien canceló todavía no está en el central: espera, y no queda ni la cancelación ni la reapertura.
        var usuario = Guid.CreateVersion7();
        var sinUsuario = await EsperaAsync(e, TipoDeAplicacion.Falta, Con(s.Cancelacion, p => p["canceladoPor"] = usuario.ToString()));
        Assert.Equal(("core.usuario", usuario), (sinUsuario.Referencia!.Tipo, sinUsuario.Referencia.Id));
        Assert.Equal(antes, await FotoAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_otra_empresa_u_otra_sucursal_no_se_escribe()
    {
        var s = await SucursalAsync();
        using var e = s.E;

        await EsperaAsync(e, TipoDeAplicacion.Error, s.Alta with { SucursalId = EscenarioDeSesion.OtraSucursalId });
        await EsperaAsync(e, TipoDeAplicacion.Error, Con(s.Alta, p => p["sucursalId"] = EscenarioDeSesion.OtraSucursalId.ToString()));
        await EsperaAsync(e, TipoDeAplicacion.OtraEmpresa, Con(s.Alta, p => p["empresaId"] = EscenarioDeSesion.OtraEmpresaId.ToString()));

        // Un concepto que en el central es de otra empresa.
        var ajeno = Guid.CreateVersion7();
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) VALUES "
            + $"(UUID_TO_BIN('{ajeno}'), UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}'), 'producto', 'AJ-607', 'Ajeno', UUID_TO_BIN(UUID()), 1, 'activo', UTC_TIMESTAMP(3)); SET FOREIGN_KEY_CHECKS = 1;");
        var otra = await EsperaAsync(e, TipoDeAplicacion.OtraEmpresa, Con(s.Alta, p => p["conceptoId"] = ajeno.ToString()));
        Assert.Equal(("cat.concepto", ajeno), (otra.Referencia!.Tipo, otra.Referencia.Id));
        Assert.Equal(0, await e.ContarAsync("cat_precio_sucursal"));
    }
}
