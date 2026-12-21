using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-705 (política de precios E7 y F4b; SPEC-SYN-002 §8.5; SPEC-SYN-003 §8.8 y §6): el latido informa las versiones en espera en el campo opcional
/// <c>enEspera</c>, sin subir la versión del contrato, y el portal las ve como <c>en_espera</c>. Central y sucursal en dos bases; clave de firma generada al
/// correr. El umbral de 10 es un valor «de prueba» (el real lo fija Ortega). Datos ficticios.
/// </summary>
public sealed class LatidoConVersionEnEsperaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ambito = AmbitosDeVersion.Automotriz;
    private static readonly Guid RolGerente = Guid.Parse("00000000-0000-7000-8000-000000040002");

    private sealed record Pareja(SucursalEnlazada E, DiezPreciosDePrueba Central, string Archivo) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await E.DisposeAsync();
            File.Delete(Archivo);
        }
    }

    private async Task<Pareja> CrearParejaAsync()
    {
        using var clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var archivo = Path.Combine(Path.GetTempPath(), "it705-" + Guid.NewGuid().ToString("N") + ".pem");
        await File.WriteAllTextAsync(archivo, clave.ExportPkcs8PrivateKeyPem());
        var central = new DiezPreciosDePrueba();
        static Action<IServiceCollection> Servicios(DiezPreciosDePrueba estado) => s =>
        {
            s.AddScoped<ISeccionDeVersion>(p => new SeccionDeDiezPrecios(estado, p.GetRequiredService<IConexionOperacion>()));
            s.AddScoped<IEvaluadorDeCambioDeVersion, EvaluadorDeDiezPrecios>();
            ModuloDeVentasDePrueba.Servicios(new())(s);
        };
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto,
            central: new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Versiones:ArchivoDeClaveDeFirma"] = archivo },
            sucursal: new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Versiones:ClavePublicaDeFirma"] = Convert.ToBase64String(clave.ExportSubjectPublicKeyInfo()) },
            serviciosCentral: Servicios(central),
            serviciosSucursal: Servicios(new DiezPreciosDePrueba()));
        await e.Sucursal.EjecutarAsync(SeccionDePrueba.TablaDePrecios);
        _ = await e.Central.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        await e.Sucursal.EjecutarAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        Assert.True((await e.EnAlcanceAsync(s => s.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None))).EsCorrecto);
        Assert.Equal(VueltaDeLineaBase.Aceptada, (await e.EnAlcanceAsync(s => s.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None))).Vuelta);
        await e.Sucursal.EjecutarAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) SELECT UUID_TO_BIN(UUID()), id, 'sucursal', "
            + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), '10', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.version.confirmar_si_cambian_pct'");
        return new Pareja(e, central, archivo);
    }

    private static async Task<VueltaDeVersiones> PublicarYBajarAsync(Pareja p, params (string Clave, decimal Precio)[] cambios)
    {
        foreach (var (clave, precio) in cambios)
        {
            p.Central.Precios[clave] = precio;
        }

        await using (var alcance = p.E.Central.Servicios.CreateAsyncScope())
        {
            var publicada = await alcance.ServiceProvider.GetRequiredService<PublicarVersion>().EjecutarAsync(EscenarioCentral.Sesion, Ambito, "Precios de prueba", CancellationToken.None);
            Assert.True(publicada.EsCorrecto, publicada.Error?.Codigo);
        }

        return await LatidoYBajarAsync(p);
    }

    private static async Task<VueltaDeVersiones> LatidoYBajarAsync(Pareja p)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        return await p.E.EnAlcanceAsync(s => s.GetRequiredService<BajarVersiones>().EjecutarAsync(CancellationToken.None));
    }

    private static string N(long numero) => numero.ToString(CultureInfo.InvariantCulture);

    /// <summary>Estado y motivo que el portal ve de la sucursal (la consulta de <c>GET /versiones/{n}/sucursales</c>, IT-688), con la empresa de la sesión.</summary>
    private static async Task<(string? Estado, string? Motivo)> EnElPortalAsync(EscenarioCentral c, long numero)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var r = await alcance.ServiceProvider.GetRequiredService<ConsultarBorradorDeVersion>().SucursalesAsync(
            EscenarioDeSesion.EmpresaId, Ambito, numero, [EscenarioDeSesion.SucursalId], CancellationToken.None);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        var fila = Assert.Single(r.Valor);
        return (fila.Estado, fila.Motivo);
    }

    private static async Task<string> TokenDelGerenteAsync(Pareja p)
    {
        // Un rol semilla no se asigna directo (su empresa es nula): se copian sus permisos a un rol de la empresa, como en IT-704.
        var usuario = await p.E.Sucursal.CrearUsuarioAsync("gerente-705", alcance: null);
        await p.E.Sucursal.LiberarDelCambioDeContrasenaAsync(usuario.Id);
        var rol = Guid.NewGuid();
        await p.E.Sucursal.EjecutarAsync(
            $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES (UUID_TO_BIN('{rol}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'Copia gerente 705', 0, UTC_TIMESTAMP(3))");
        await p.E.Sucursal.EjecutarAsync(
            "INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol}'), permiso_id, limite, UTC_TIMESTAMP(3) FROM core_rol_permiso WHERE rol_id = UUID_TO_BIN('{RolGerente}')");
        await p.E.Sucursal.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario.Id}'), UUID_TO_BIN('{rol}'), 'sucursal', UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UTC_TIMESTAMP(3))");
        return await p.E.Sucursal.TokenDeAsync("gerente-705");
    }

    [Fact(Timeout = 300_000)]
    public async Task IT705_1_la_espera_viaja_en_cada_latido_el_portal_la_ve_y_al_confirmar_pasa_a_activa()
    {
        await using var p = await CrearParejaAsync();
        Assert.Equal(VueltaDeVersiones.Activada, await PublicarYBajarAsync(p));
        Assert.Equal(VueltaDeVersiones.EnEspera, await PublicarYBajarAsync(p, ("A", 11.13m), ("B", 21.27m), ("C", 31.41m)));

        // El latido siguiente la informa y el portal la ve «esperando confirmación».
        Assert.Equal(VueltaDeVersiones.AlDia, await LatidoYBajarAsync(p));
        Assert.Equal(("en_espera", (string?)null), await EnElPortalAsync(p.E.Central, 2));
        Assert.Equal(("activa", (string?)null), await EnElPortalAsync(p.E.Central, 1));

        // Es un estado, no un evento: sin marcarla como informada, el latido siguiente la vuelve a mandar (mutación 5).
        _ = await p.E.Central.EjecutarSqlAsync($"DELETE FROM syn_version_sucursal WHERE ambito = '{Ambito}' AND numero = 2");
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(("en_espera", (string?)null), await EnElPortalAsync(p.E.Central, 2));

        // Confirmar en la sucursal: el latido siguiente la informa como activa y el central la cambia.
        var token = await TokenDelGerenteAsync(p);
        var confirmada = await p.E.Sucursal.EnviarAsync(
            HttpMethod.Post, $"/api/v1/syn/versiones/{Ambito}/2/confirmar", token, new { }, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", Guid.NewGuid().ToString("N")));
        Assert.True(confirmada.Estado == HttpStatusCode.OK, confirmada.Texto);
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(("activa", (string?)null), await EnElPortalAsync(p.E.Central, 2));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT705_2_la_que_espera_y_es_reemplazada_llega_al_portal_rechazada_con_su_motivo_y_la_nueva_en_espera()
    {
        await using var p = await CrearParejaAsync();
        Assert.Equal(VueltaDeVersiones.Activada, await PublicarYBajarAsync(p));
        Assert.Equal(VueltaDeVersiones.EnEspera, await PublicarYBajarAsync(p, ("A", 11.13m), ("B", 21.27m), ("C", 31.41m)));
        Assert.Equal(VueltaDeVersiones.EnEspera, await PublicarYBajarAsync(p, ("D", 41.59m)));
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        Assert.Equal(("rechazada", "reemplazada por la 3"), await EnElPortalAsync(p.E.Central, 2));
        Assert.Equal(("en_espera", (string?)null), await EnElPortalAsync(p.E.Central, 3));
    }

    // ---- En el central, con latidos armados a mano (como los manda una sucursal, vieja o nueva). ----

    private sealed record CentralSolo(EscenarioCentral C, string Token, string Archivo) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await C.DisposeAsync();
            File.Delete(Archivo);
        }
    }

    private async Task<CentralSolo> CrearCentralAsync()
    {
        using var clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var archivo = Path.Combine(Path.GetTempPath(), "it705c-" + Guid.NewGuid().ToString("N") + ".pem");
        await File.WriteAllTextAsync(archivo, clave.ExportPkcs8PrivateKeyPem());
        var c = await EscenarioCentral.CrearAsync(
            MySql, RutaDeMigracionesDelProducto,
            ajustes: new Dictionary<string, string?> { ["Plataforma:Sincronizacion:Versiones:ArchivoDeClaveDeFirma"] = archivo },
            servicios: SeccionDePrueba.Servicios(new EstadoDeSeccionesDePrueba()));
        var (_, token, servidor) = await c.EnlaceConTokenAsync(EscenarioDeSesion.SucursalId);
        servidor.Dispose();
        return new CentralSolo(c, token, archivo);
    }

    private static async Task PublicarEnAsync(EscenarioCentral c, int veces, SesionDelPortal? sesion = null)
    {
        for (var i = 0; i < veces; i++)
        {
            await using var alcance = c.Servicios.CreateAsyncScope();
            var r = await alcance.ServiceProvider.GetRequiredService<PublicarVersion>().EjecutarAsync(sesion ?? EscenarioCentral.Sesion, Ambito, "Ficticia", CancellationToken.None);
            Assert.True(r.EsCorrecto, r.Error?.Codigo);
        }
    }

    private static async Task<HttpStatusCode> LatidoAsync(CentralSolo c, string extra)
    {
        var r = await c.C.ConTokenAsync(
            "latido", c.Token, "{\"epoca\":1,\"version\":\"1.0.0\",\"secuenciaActual\":0,\"pendientes\":0,\"reloj\":\"2026-11-30T12:00:00Z\"" + extra + "}");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        return r.Estado;
    }

    private static string Lista(params (string Ambito, long Numero)[] versiones) =>
        "[" + string.Join(",", versiones.Select(v => $"{{\"ambito\":\"{v.Ambito}\",\"numero\":{N(v.Numero)}}}")) + "]";

    private static async Task<string?> EstadoEnElCentralAsync(CentralSolo c, long numero) =>
        (string?)await c.C.EscalarAsync($"SELECT estado FROM syn_version_sucursal WHERE ambito = '{Ambito}' AND numero = {N(numero)}");

    [Fact(Timeout = 300_000)]
    public async Task IT705_3_un_latido_sin_el_campo_sigue_valido_y_con_el_campo_registra_solo_lo_publicado_por_la_empresa_del_enlace()
    {
        await using var c = await CrearCentralAsync();
        await PublicarEnAsync(c.C, 1);

        // Sucursal anterior: sin «enEspera» (ni «rechazadas»), el latido es el de siempre (mutación 3).
        _ = await LatidoAsync(c, ",\"versiones\":" + Lista((Ambito, 1)));
        Assert.Equal("activa", await EstadoEnElCentralAsync(c, 1));
        Assert.Equal(1, Convert.ToInt32(await c.C.EscalarAsync("SELECT COUNT(*) FROM syn_version_sucursal"), CultureInfo.InvariantCulture));

        // La otra empresa publica la 2 y la 3; la propia solo tiene la 1 y luego la 2. Una espera de un número que la empresa del enlace no publicó, de
        // ámbito inválido o con número < 1 se ignora, sin fallar el latido (mutación 2: la empresa es la del token).
        var otra = new SesionDelPortal(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, EscenarioCentral.AdministradorId);
        await PublicarEnAsync(c.C, 3, otra);
        _ = await LatidoAsync(c, ",\"enEspera\":" + Lista((Ambito, 2), (Ambito, 99), ("otro", 1), (Ambito, 0)));
        Assert.Equal(0, Convert.ToInt32(await c.C.EscalarAsync("SELECT COUNT(*) FROM syn_version_sucursal WHERE estado = 'en_espera'"), CultureInfo.InvariantCulture));

        await PublicarEnAsync(c.C, 1);
        _ = await LatidoAsync(c, ",\"versiones\":" + Lista((Ambito, 1)) + ",\"enEspera\":" + Lista((Ambito, 2)));
        Assert.Equal("en_espera", await EstadoEnElCentralAsync(c, 2));
        Assert.Equal(
            EscenarioDeSesion.EmpresaId.ToString(),
            (string?)await c.C.EscalarAsync($"SELECT BIN_TO_UUID(empresa_id) FROM syn_version_sucursal WHERE ambito = '{Ambito}' AND numero = 2"));

        // Repetida en el latido siguiente: sigue igual (una sola fila).
        _ = await LatidoAsync(c, ",\"enEspera\":" + Lista((Ambito, 2)));
        Assert.Equal(1, Convert.ToInt32(await c.C.EscalarAsync("SELECT COUNT(*) FROM syn_version_sucursal WHERE estado = 'en_espera'"), CultureInfo.InvariantCulture));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT705_4_un_latido_atrasado_con_en_espera_no_pisa_activa_ni_rechazada()
    {
        await using var c = await CrearCentralAsync();
        await PublicarEnAsync(c.C, 2);
        _ = await LatidoAsync(c, ",\"versiones\":" + Lista((Ambito, 1)) + ",\"rechazadas\":[{\"ambito\":\"automotriz\",\"numero\":2,\"motivo\":\"reemplazada por la 3\"}]");

        // Mutación 1: un latido atrasado (anterior a confirmar o a reemplazar) no regresa ninguna a «en_espera» ni borra el motivo.
        _ = await LatidoAsync(c, ",\"enEspera\":" + Lista((Ambito, 1), (Ambito, 2)));
        Assert.Equal("activa", await EstadoEnElCentralAsync(c, 1));
        Assert.Equal("rechazada", await EstadoEnElCentralAsync(c, 2));
        Assert.Equal("reemplazada por la 3", (string?)await c.C.EscalarAsync($"SELECT motivo FROM syn_version_sucursal WHERE ambito = '{Ambito}' AND numero = 2"));

        // Al revés sí: la que esperaba pasa a activa cuando la sucursal la confirma.
        await PublicarEnAsync(c.C, 1);
        _ = await LatidoAsync(c, ",\"enEspera\":" + Lista((Ambito, 3)));
        Assert.Equal("en_espera", await EstadoEnElCentralAsync(c, 3));
        _ = await LatidoAsync(c, ",\"versiones\":" + Lista((Ambito, 3)));
        Assert.Equal("activa", await EstadoEnElCentralAsync(c, 3));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT705_5_el_central_toma_como_maximo_veinte_esperas_por_latido()
    {
        await using var c = await CrearCentralAsync();
        await PublicarEnAsync(c.C, 21);
        _ = await LatidoAsync(c, ",\"enEspera\":" + Lista([.. Enumerable.Range(1, 21).Select(n => (Ambito, (long)n))]));

        // Mutación 4: con el tope, las primeras 20; la 21 no entra.
        Assert.Equal(20, Convert.ToInt32(await c.C.EscalarAsync("SELECT COUNT(*) FROM syn_version_sucursal WHERE estado = 'en_espera'"), CultureInfo.InvariantCulture));
        Assert.Null(await EstadoEnElCentralAsync(c, 21));
    }

    // ---- IT-737: topes de 20 del lado de la sucursal (VersionesParaElLatido), leídos del cuerpo real del latido ----

    private static Task SembrarVersionesAsync(Pareja p, string estado, int cuantas) => p.E.Sucursal.EjecutarAsync(
        "INSERT INTO syn_version_recibida (id, empresa_id, sucursal_id, ambito, numero, estado, motivo, partes, informada, creado_en, actualizado_en) "
        + $"WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {cuantas}) "
        + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), '{Ambito}', i, '{estado}', "
        + $"IF('{estado}' = 'rechazada', CONCAT('motivo 737 ', i), NULL), 0, 0, UTC_TIMESTAMP(3), UTC_TIMESTAMP(3) FROM n");

    /// <summary>Manda un latido y devuelve los números de «rechazadas» y de «enEspera» del cuerpo que salió hacia el central.</summary>
    private static async Task<(long[] Rechazadas, long[] EnEspera)> LatidoConCuerpoAsync(Pareja p)
    {
        string? cuerpo = null;
        p.E.Red.CortarSi = r =>
        {
            if (r.RequestUri!.AbsolutePath.EndsWith("/latido", StringComparison.Ordinal))
            {
                var bytes = r.Content!.ReadAsByteArrayAsync().GetAwaiter().GetResult();
                Stream flujo = new MemoryStream(bytes);
                if (r.Content.Headers.ContentEncoding.Contains("gzip"))
                {
                    flujo = new System.IO.Compression.GZipStream(flujo, System.IO.Compression.CompressionMode.Decompress);
                }

                using var lector = new StreamReader(flujo);
                cuerpo = lector.ReadToEnd();
            }

            return false;
        };
        try
        {
            Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        }
        finally
        {
            p.E.Red.CortarSi = null;
        }

        Assert.NotNull(cuerpo); // punto alcanzado: el latido salió y se leyó su cuerpo
        var json = JsonElement.Parse(cuerpo);
        long[] Numeros(string campo) => [.. json.GetProperty(campo).EnumerateArray().Select(v => v.GetProperty("numero").GetInt64())];
        return (Numeros("rechazadas"), Numeros("enEspera"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT737_3a_veinticinco_rechazadas_sin_informar_salen_20_en_el_primer_latido_y_las_5_restantes_en_el_segundo()
    {
        await using var p = await CrearParejaAsync();
        await SembrarVersionesAsync(p, "rechazada", 25);
        Assert.Equal(25, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_version_recibida WHERE estado = 'rechazada' AND informada = 0"));

        var primero = await LatidoConCuerpoAsync(p);
        Assert.Equal(Enumerable.Range(1, 20).Select(n => (long)n), primero.Rechazadas);
        Assert.Equal(20, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_version_recibida WHERE informada = 1"));
        Assert.Equal(5, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_version_recibida WHERE informada = 0"));

        var segundo = await LatidoConCuerpoAsync(p);
        Assert.Equal(Enumerable.Range(21, 5).Select(n => (long)n), segundo.Rechazadas);
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_version_recibida WHERE informada = 0"));

        Assert.Empty((await LatidoConCuerpoAsync(p)).Rechazadas);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT737_3b_veinticinco_en_espera_el_latido_lista_exactamente_20_en_cada_latido()
    {
        await using var p = await CrearParejaAsync();
        await SembrarVersionesAsync(p, "en_espera", 25);
        Assert.Equal(25, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM syn_version_recibida WHERE estado = 'en_espera'"));

        var esperado = Enumerable.Range(1, 20).Select(n => (long)n).ToArray();
        Assert.Equal(esperado, (await LatidoConCuerpoAsync(p)).EnEspera);
        // Es un estado: el siguiente latido vuelve a listar las mismas 20 (no se marcan como informadas).
        Assert.Equal(esperado, (await LatidoConCuerpoAsync(p)).EnEspera);
    }
}
