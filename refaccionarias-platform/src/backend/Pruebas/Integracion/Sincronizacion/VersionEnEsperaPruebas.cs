using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Aplicacion.Sincronizacion;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Sincronizacion;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Contratos;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>Lo que controla la sección de prueba de IT-704: diez precios ficticios en un solo bloque y si falla al activar (después de escribir).</summary>
public sealed class DiezPreciosDePrueba
{
    public Dictionary<string, decimal> Precios { get; } = new(StringComparer.Ordinal)
    {
        ["A"] = 10.13m,
        ["B"] = 20.27m,
        ["C"] = 30.41m,
        ["D"] = 40.59m,
        ["E"] = 50.63m,
        ["F"] = 60.77m,
        ["G"] = 70.81m,
        ["H"] = 80.99m,
        ["I"] = 91.03m,
        ["J"] = 101.17m,
    };

    public bool FallarAlActivar { get; set; }
}

/// <summary>
/// Sección de versión solo de pruebas (IT-704), de ámbito <c>automotriz</c> para no mezclarse con CORE y CAT: un bloque <c>{ seccion: "diez", precios }</c>.
/// Al activar escribe los diez en <c>prueba_precio</c> por la conexión de la operación y, si se le pide, lanza DESPUÉS de escribir: lo escrito solo
/// desaparece si la activación va en una sola transacción.
/// </summary>
internal sealed class SeccionDeDiezPrecios(DiezPreciosDePrueba estado, IConexionOperacion operacion) : ISeccionDeVersion
{
    public string Ambito => AmbitosDeVersion.Automotriz;

    public Task<BloqueDeVersion> ExportarAsync(Guid empresaId, CancellationToken cancelacion) =>
        Task.FromResult(new BloqueDeVersion(Ambito, JsonSerializer.Serialize(new { seccion = "diez", precios = estado.Precios })));

    public Task<IReadOnlyList<string>> ValidarAsync(BloqueDeVersion bloque, CancellationToken cancelacion) => Task.FromResult<IReadOnlyList<string>>([]);

    public async Task ActivarAsync(BloqueDeVersion bloque, CancellationToken cancelacion)
    {
        foreach (var precio in JsonElement.Parse(bloque.Contenido).GetProperty("precios").EnumerateObject())
        {
            _ = await new ComandosSql(operacion).EjecutarAsync(
                "INSERT INTO prueba_precio (seccion, precio) VALUES (@s, @p) ON DUPLICATE KEY UPDATE precio = @p", cancelacion, ("@s", precio.Name), ("@p", precio.Value.GetDecimal()));
        }

        if (estado.FallarAlActivar)
        {
            throw new InvalidOperationException("prueba.activacion: detalle-interno-736");
        }
    }
}

/// <summary>Evaluador solo de pruebas: misma regla que CAT (cambia si el importe es otro, aparece o desaparece) sobre los diez precios del bloque.</summary>
internal sealed class EvaluadorDeDiezPrecios : IEvaluadorDeCambioDeVersion
{
    public string Ambito => AmbitosDeVersion.Automotriz;

    public Task<CambioDePreciosDeVersion?> ProporcionAsync(BloqueDeVersion? activo, BloqueDeVersion recibido, CancellationToken cancelacion)
    {
        if (Leer(recibido) is not { } despues)
        {
            return Task.FromResult<CambioDePreciosDeVersion?>(null);
        }

        var antes = activo is null ? [] : Leer(activo) ?? [];
        var claves = antes.Keys.Union(despues.Keys).ToList();
        var cambian = claves.Count(k => (antes.TryGetValue(k, out var a) ? a : (decimal?)null) != (despues.TryGetValue(k, out var d) ? d : (decimal?)null));
        return Task.FromResult<CambioDePreciosDeVersion?>(
            new CambioDePreciosDeVersion(claves.Count == 0 ? 0m : Math.Round((decimal)cambian / claves.Count, 4, MidpointRounding.AwayFromZero), cambian, claves.Count));
    }

    private static Dictionary<string, decimal>? Leer(BloqueDeVersion bloque)
    {
        var raiz = JsonElement.Parse(bloque.Contenido);
        return raiz.GetProperty("seccion").GetString() == "diez"
            ? raiz.GetProperty("precios").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetDecimal(), StringComparer.Ordinal)
            : null;
    }
}

/// <summary>
/// IT-704 (política de precios E7 y F4; SPEC-SYN-002 §8.5 «Aplicar o diferir»; DEC-284 N3, DEC-286): versión en espera y confirmación en la sucursal.
/// Central y sucursal en dos bases; clave de firma generada al correr. El umbral de 10 es un valor «de prueba» (el real lo fija Ortega). Datos ficticios.
/// </summary>
public sealed class VersionEnEsperaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Ambito = AmbitosDeVersion.Automotriz;
    private const string UmbralDePrueba = "10";
    private static readonly Guid RolGerente = Guid.Parse("00000000-0000-7000-8000-000000040002");
    private static readonly Guid RolCajero = Guid.Parse("00000000-0000-7000-8000-000000040005");

    private sealed record Pareja(SucursalEnlazada E, DiezPreciosDePrueba Central, DiezPreciosDePrueba Sucursal, string Archivo) : IAsyncDisposable
    {
        public async ValueTask DisposeAsync()
        {
            await E.DisposeAsync();
            File.Delete(Archivo);
        }
    }

    private async Task<Pareja> CrearAsync()
    {
        using var clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var archivo = Path.Combine(Path.GetTempPath(), "it704-" + Guid.NewGuid().ToString("N") + ".pem");
        await File.WriteAllTextAsync(archivo, clave.ExportPkcs8PrivateKeyPem());
        var central = new DiezPreciosDePrueba();
        var sucursal = new DiezPreciosDePrueba();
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
            serviciosSucursal: Servicios(sucursal));
        await e.Sucursal.EjecutarAsync(SeccionDePrueba.TablaDePrecios);
        _ = await e.Central.EjecutarSqlAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        await e.Sucursal.EjecutarAsync(ModuloDeVentasDePrueba.TablaDeVentas);
        var pareja = new Pareja(e, central, sucursal, archivo);
        Assert.True((await e.EnAlcanceAsync(s => s.GetRequiredService<TomarLineaBase>().EjecutarAsync(CancellationToken.None))).EsCorrecto);
        Assert.Equal(VueltaDeLineaBase.Aceptada, (await e.EnAlcanceAsync(s => s.GetRequiredService<SubirLineaBase>().EjecutarAsync(CancellationToken.None))).Vuelta);
        return pareja;
    }

    private static async Task PublicarAsync(Pareja p, string ambito = Ambito)
    {
        await using var alcance = p.E.Central.Servicios.CreateAsyncScope();
        var publicada = await alcance.ServiceProvider.GetRequiredService<PublicarVersion>().EjecutarAsync(EscenarioCentral.Sesion, ambito, "Precios de prueba", CancellationToken.None);
        Assert.True(publicada.EsCorrecto, publicada.Error?.Codigo);
    }

    private static async Task<VueltaDeVersiones> LatidoYBajarAsync(Pareja p)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await p.E.LatidoAsync());
        return await p.E.EnAlcanceAsync(s => s.GetRequiredService<BajarVersiones>().EjecutarAsync(CancellationToken.None));
    }

    /// <summary>Publica en el central los precios que tenga y la sucursal los baja: devuelve la vuelta.</summary>
    private static async Task<VueltaDeVersiones> PublicarYBajarAsync(Pareja p, params (string Clave, decimal Precio)[] cambios)
    {
        foreach (var (clave, precio) in cambios)
        {
            p.Central.Precios[clave] = precio;
        }

        await PublicarAsync(p);
        return await LatidoYBajarAsync(p);
    }

    private static Task UmbralAsync(Pareja p, string valor) => p.E.Sucursal.EjecutarAsync(
        "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) SELECT UUID_TO_BIN(UUID()), id, 'sucursal', "
        + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), '{valor}', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.version.confirmar_si_cambian_pct'");

    private static Task SinUmbralAsync(Pareja p) => p.E.Sucursal.EjecutarAsync("DELETE FROM core_parametro_valor WHERE nivel = 'sucursal'");

    private static Task<string?> EstadoAsync(Pareja p, long numero) =>
        p.E.Sucursal.ConsultarEscalarAsync<string?>($"SELECT estado FROM syn_version_recibida WHERE ambito = '{Ambito}' AND numero = {numero.ToString(CultureInfo.InvariantCulture)}");

    private static Task<string?> PrecioAsync(Pareja p, string clave) =>
        p.E.Sucursal.ConsultarEscalarAsync<string?>($"SELECT CAST(precio AS CHAR) FROM prueba_precio WHERE seccion = '{clave}'");

    /// <summary>
    /// Un usuario con la copia de un rol semilla en la empresa (un rol semilla no se asigna: se copia, SPEC-CORE-001 §7), con los mismos permisos que el
    /// semilla registró al arrancar, alcance de la sucursal y su sesión.
    /// </summary>
    private static async Task<(Guid Id, string Token)> ConRolSemillaAsync(Pareja p, string nombre, Guid semilla)
    {
        var usuario = await p.E.Sucursal.CrearUsuarioAsync(nombre, alcance: null);
        await p.E.Sucursal.LiberarDelCambioDeContrasenaAsync(usuario.Id);
        var rol = Guid.NewGuid();
        await p.E.Sucursal.EjecutarAsync(
            $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES (UUID_TO_BIN('{rol}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'Copia {nombre}', 0, UTC_TIMESTAMP(3))");
        await p.E.Sucursal.EjecutarAsync(
            "INSERT INTO core_rol_permiso (id, rol_id, permiso_id, limite, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol}'), permiso_id, limite, UTC_TIMESTAMP(3) FROM core_rol_permiso WHERE rol_id = UUID_TO_BIN('{semilla}')");
        await p.E.Sucursal.EjecutarAsync(
            "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario.Id}'), UUID_TO_BIN('{rol}'), 'sucursal', UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), UTC_TIMESTAMP(3))");
        return (usuario.Id, await p.E.Sucursal.TokenDeAsync(nombre));
    }

    private static Task<RespuestaHttp> PostAsync(Pareja p, string token, string ruta, object cuerpo) =>
        p.E.Sucursal.EnviarAsync(HttpMethod.Post, "/api/v1/syn/versiones/" + ruta, token, cuerpo, EscenarioDeSesion.LaDeDesarrollo, ("Idempotency-Key", Guid.NewGuid().ToString("N")));

    [Fact(Timeout = 300_000)]
    public async Task IT704_1_tres_de_diez_quedan_en_espera_se_sigue_vendiendo_con_el_anterior_y_el_gerente_confirma_en_una_transaccion_con_bitacora()
    {
        await using var p = await CrearAsync();
        await UmbralAsync(p, UmbralDePrueba);

        // D1: la primera versión se activa aunque haya umbral (no hay activa contra qué medir).
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(await PublicadaAsync(p)));
        Assert.Equal("activa", await EstadoAsync(p, 1));

        Assert.Equal(VueltaDeVersiones.EnEspera, await PublicarYBajarAsync(p, ("A", 11.13m), ("B", 21.27m), ("C", 31.41m)));
        Assert.Equal("en_espera", await EstadoAsync(p, 2));
        Assert.Equal("10.13", await PrecioAsync(p, "A"));
        Assert.Equal("30.0000,3,10", await p.E.Sucursal.ConsultarEscalarAsync<string?>(
            $"SELECT CONCAT(proporcion_pct, ',', precios_cambian, ',', precios_comparados) FROM syn_version_recibida WHERE ambito = '{Ambito}' AND numero = 2"));

        var (gerente, tokenGerente) = await ConRolSemillaAsync(p, "gerente-704", RolGerente);
        var (_, tokenCajero) = await ConRolSemillaAsync(p, "cajero-704", RolCajero);
        var lista = await p.E.Sucursal.EnviarAsync(HttpMethod.Get, "/api/v1/syn/versiones/en-espera", tokenGerente);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.Equal(10m, lista.Cuerpo.GetProperty("umbralPct").GetDecimal());
        var elemento = Assert.Single(lista.Cuerpo.GetProperty("elementos").EnumerateArray());
        Assert.Equal((Ambito, 2L, 30m, 3, 10), (elemento.GetProperty("ambito").GetString(), elemento.GetProperty("numero").GetInt64(), elemento.GetProperty("proporcionPct").GetDecimal(),
            elemento.GetProperty("preciosQueCambian").GetInt32(), elemento.GetProperty("preciosComparados").GetInt32()));
        Assert.NotEqual(JsonValueKind.Null, elemento.GetProperty("enEsperaDesde").ValueKind);

        // Una versión en espera no se vuelve a medir: sin umbral, otra vuelta la deja igual (solo la saca una persona o una versión más nueva).
        await SinUmbralAsync(p);
        Assert.Equal(VueltaDeVersiones.AlDia, await LatidoYBajarAsync(p));
        Assert.Equal("en_espera", await EstadoAsync(p, 2));
        await UmbralAsync(p, UmbralDePrueba);

        // DEC-286: el cajero no confirma; el gerente sí.
        Assert.Equal(HttpStatusCode.Forbidden, (await PostAsync(p, tokenCajero, $"{Ambito}/2/confirmar", new { })).Estado);
        Assert.Equal(HttpStatusCode.Forbidden, (await p.E.Sucursal.EnviarAsync(HttpMethod.Get, "/api/v1/syn/versiones/en-espera", tokenCajero)).Estado);
        Assert.Equal("en_espera", await EstadoAsync(p, 2));
        var confirmada = await PostAsync(p, tokenGerente, $"{Ambito}/2/confirmar", new { });
        Assert.True(confirmada.Estado == HttpStatusCode.OK, confirmada.Texto);
        Assert.Equal((Ambito, 2L, "activa"), (confirmada.Propiedad("ambito"), confirmada.Cuerpo.GetProperty("numero").GetInt64(), confirmada.Propiedad("estado")));
        Assert.Equal("activa", await EstadoAsync(p, 2));
        Assert.Equal("11.13", await PrecioAsync(p, "A"));
        Assert.Equal("40.59", await PrecioAsync(p, "D"));
        Assert.Equal(1, await p.E.EnSucursalAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE accion = 'version_confirmada' AND usuario_id = UUID_TO_BIN('{gerente}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));

        // Confirmar dos veces: 409; una que no existe en la sucursal: 404.
        var otra = await PostAsync(p, tokenGerente, $"{Ambito}/2/confirmar", new { });
        Assert.Equal((HttpStatusCode.Conflict, "syn.version.transicion_invalida"), (otra.Estado, otra.Codigo));
        var ninguna = await PostAsync(p, tokenGerente, $"{Ambito}/99/confirmar", new { });
        Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (ninguna.Estado, ninguna.Codigo));
    }

    private static async Task<Pareja> PublicadaAsync(Pareja p)
    {
        await PublicarAsync(p);
        return p;
    }

    [Fact(Timeout = 300_000)]
    public async Task IT704_2_uno_de_diez_con_umbral_de_diez_se_activa_porque_no_lo_pasa()
    {
        await using var p = await CrearAsync();
        await UmbralAsync(p, UmbralDePrueba);
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(await PublicadaAsync(p)));
        Assert.Equal(VueltaDeVersiones.Activada, await PublicarYBajarAsync(p, ("J", 102.17m)));
        Assert.Equal("activa", await EstadoAsync(p, 2));
        Assert.Equal("102.17", await PrecioAsync(p, "J"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT704_3_sin_umbral_tres_de_diez_se_activan_y_el_umbral_se_informa_nulo()
    {
        await using var p = await CrearAsync();
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(await PublicadaAsync(p)));
        Assert.Equal(VueltaDeVersiones.Activada, await PublicarYBajarAsync(p, ("A", 11.13m), ("B", 21.27m), ("C", 31.41m)));
        Assert.Equal("activa", await EstadoAsync(p, 2));
        Assert.Equal("11.13", await PrecioAsync(p, "A"));
        var (_, token) = await ConRolSemillaAsync(p, "gerente-704b", RolGerente);
        var lista = await p.E.Sucursal.EnviarAsync(HttpMethod.Get, "/api/v1/syn/versiones/en-espera", token);
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.Equal(JsonValueKind.Null, lista.Cuerpo.GetProperty("umbralPct").ValueKind);
        Assert.Equal(0, lista.Cuerpo.GetProperty("elementos").GetArrayLength());
    }

    [Fact(Timeout = 300_000)]
    public async Task IT704_4_rechazar_exige_motivo_la_deja_rechazada_con_bitacora_y_no_se_vuelve_a_bajar()
    {
        await using var p = await CrearAsync();
        await UmbralAsync(p, UmbralDePrueba);
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(await PublicadaAsync(p)));
        Assert.Equal(VueltaDeVersiones.EnEspera, await PublicarYBajarAsync(p, ("A", 11.13m), ("B", 21.27m), ("C", 31.41m)));
        var (gerente, token) = await ConRolSemillaAsync(p, "gerente-704c", RolGerente);

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostAsync(p, token, $"{Ambito}/2/rechazar", new { motivo = "  " })).Estado);
        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await PostAsync(p, token, $"{Ambito}/2/rechazar", new { motivo = new string('x', 501) })).Estado);
        var rechazada = await PostAsync(p, token, $"{Ambito}/2/rechazar", new { motivo = "Precios de prueba sin revisar" });
        Assert.True(rechazada.Estado == HttpStatusCode.OK, rechazada.Texto);
        Assert.Equal(("rechazada", "Precios de prueba sin revisar"), (rechazada.Propiedad("estado"), rechazada.Propiedad("motivo")));
        Assert.Equal("rechazada", await EstadoAsync(p, 2));
        Assert.Equal("10.13", await PrecioAsync(p, "A"));
        Assert.Equal(1, await p.E.EnSucursalAsync($"SELECT COUNT(*) FROM core_bitacora WHERE accion = 'version_rechazada_en_sucursal' AND usuario_id = UUID_TO_BIN('{gerente}')"));
        Assert.Equal((HttpStatusCode.Conflict, "syn.version.transicion_invalida"), await EstadoYCodigoAsync(PostAsync(p, token, $"{Ambito}/2/confirmar", new { })));

        Assert.Equal(VueltaDeVersiones.AlDia, await LatidoYBajarAsync(p));
        Assert.Equal("rechazada", await EstadoAsync(p, 2));
        Assert.Equal("10.13", await PrecioAsync(p, "A"));
    }

    private static async Task<(HttpStatusCode, string?)> EstadoYCodigoAsync(Task<RespuestaHttp> peticion)
    {
        var r = await peticion;
        return (r.Estado, r.Codigo);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT704_5_la_mas_nueva_reemplaza_a_la_que_espera_y_se_mide_contra_la_activa()
    {
        await using var p = await CrearAsync();
        await UmbralAsync(p, UmbralDePrueba);
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(await PublicadaAsync(p)));
        Assert.Equal(VueltaDeVersiones.EnEspera, await PublicarYBajarAsync(p, ("A", 11.13m), ("B", 21.27m), ("C", 31.41m)));

        // La 3 trae los mismos precios que la 2: contra la 2 no cambiaría nada, contra la ACTIVA (la 1) cambian 3 de 10.
        Assert.Equal(VueltaDeVersiones.EnEspera, await PublicarYBajarAsync(p));
        Assert.Equal("rechazada", await EstadoAsync(p, 2));
        Assert.Equal("reemplazada por la 3", await p.E.Sucursal.ConsultarEscalarAsync<string?>($"SELECT motivo FROM syn_version_recibida WHERE ambito = '{Ambito}' AND numero = 2"));
        Assert.Equal("en_espera", await EstadoAsync(p, 3));
        Assert.Equal("10.13", await PrecioAsync(p, "A"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT704_6_si_una_seccion_falla_al_confirmar_no_queda_nada_y_sigue_en_espera()
    {
        await using var p = await CrearAsync();
        await UmbralAsync(p, UmbralDePrueba);
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(await PublicadaAsync(p)));
        Assert.Equal(VueltaDeVersiones.EnEspera, await PublicarYBajarAsync(p, ("A", 11.13m), ("B", 21.27m), ("C", 31.41m)));
        var (_, token) = await ConRolSemillaAsync(p, "gerente-704d", RolGerente);
        p.Sucursal.FallarAlActivar = true;
        var fallida = await PostAsync(p, token, $"{Ambito}/2/confirmar", new { });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.version.activacion_fallida"), (fallida.Estado, fallida.Codigo));
        Assert.Equal("en_espera", await EstadoAsync(p, 2));
        Assert.Equal("10.13", await PrecioAsync(p, "A"));
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM core_bitacora WHERE accion = 'version_confirmada'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT736_1_el_422_de_confirmar_no_filtra_el_mensaje_de_la_excepcion_y_la_version_sigue_en_espera()
    {
        await using var p = await CrearAsync();
        await UmbralAsync(p, UmbralDePrueba);
        Assert.Equal(VueltaDeVersiones.Activada, await LatidoYBajarAsync(await PublicadaAsync(p)));
        Assert.Equal(VueltaDeVersiones.EnEspera, await PublicarYBajarAsync(p, ("A", 11.13m), ("B", 21.27m), ("C", 31.41m)));
        var (_, token) = await ConRolSemillaAsync(p, "gerente-736", RolGerente);
        p.Sucursal.FallarAlActivar = true; // lanza InvalidOperationException("prueba.activacion: detalle-interno-736")
        var fallida = await PostAsync(p, token, $"{Ambito}/2/confirmar", new { });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "syn.version.activacion_fallida"), (fallida.Estado, fallida.Codigo));
        Assert.DoesNotContain("detalle-interno-736", fallida.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain("InvalidOperationException", fallida.Texto, StringComparison.Ordinal);
        Assert.Equal("en_espera", await EstadoAsync(p, 2));
        Assert.Equal("10.13", await PrecioAsync(p, "A"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT704_7_una_version_firmada_que_trae_el_umbral_se_rechaza_y_el_permiso_es_local_del_gerente_y_el_administrador()
    {
        await using var p = await CrearAsync();

        // El central trae el umbral a nivel empresa (lo inserta directo, saltándose los niveles permitidos): la versión firmada que lo lleva se rechaza.
        _ = await p.E.Central.EjecutarSqlAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) SELECT UUID_TO_BIN(UUID()), id, 'empresa', "
            + $"UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), '99', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.version.confirmar_si_cambian_pct'");
        await PublicarAsync(p, AmbitosDeVersion.Empresa);
        Assert.Equal(VueltaDeVersiones.Rechazada, await LatidoYBajarAsync(p));
        var motivo = await p.E.Sucursal.ConsultarEscalarAsync<string?>("SELECT motivo FROM syn_version_recibida WHERE ambito = 'empresa' AND numero = 1");
        Assert.Contains("core.version.parametro_de_sucursal: syn.version.confirmar_si_cambian_pct", motivo, StringComparison.Ordinal);
        Assert.Equal(0, await p.E.EnSucursalAsync("SELECT COUNT(*) FROM core_parametro_valor v JOIN core_parametro_definicion d ON d.id = v.parametro_id WHERE d.codigo = 'syn.version.confirmar_si_cambian_pct'"));

        // DEC-286: local (sin alcance de empresa), sembrado al Administrador de empresa y al Gerente de sucursal; el Cajero no lo trae.
        var permiso = DeclaracionSincronizacion.Declaracion.Permisos.Single(x => x.Codigo == PermisosDeSincronizacion.VersionConfirmar);
        Assert.False(permiso.ExigeAlcanceDeEmpresa);
        Assert.Equal(["Administrador de empresa", "Gerente de sucursal"], permiso.RolesSemilla!.Order(StringComparer.Ordinal));
        Assert.Equal(1, await p.E.EnSucursalAsync(
            $"SELECT COUNT(*) FROM core_rol_permiso rp JOIN core_permiso x ON x.id = rp.permiso_id WHERE x.codigo = 'syn.version.confirmar' AND rp.rol_id = UUID_TO_BIN('{RolGerente}')"));
        Assert.Equal(0, await p.E.EnSucursalAsync(
            $"SELECT COUNT(*) FROM core_rol_permiso rp JOIN core_permiso x ON x.id = rp.permiso_id WHERE x.codigo = 'syn.version.confirmar' AND rp.rol_id = UUID_TO_BIN('{RolCajero}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT704_8_el_validador_de_core_rechaza_valores_de_sucursal_y_el_umbral_en_cualquier_nivel_y_acepta_los_de_empresa()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using (c)
        {
            await using var alcance = c.Servicios.CreateAsyncScope();
            var core = alcance.ServiceProvider.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCore>().Single();
            var bloque = await core.ExportarAsync(EscenarioDeSesion.EmpresaId, CancellationToken.None);
            var base_ = await core.ValidarAsync(bloque, CancellationToken.None);

            async Task<IReadOnlyList<string>> ConAsync(string codigo, string nivel, Guid nivelId)
            {
                var raiz = JsonNode.Parse(bloque.Contenido)!.AsObject();
                raiz["parametros"]!.AsArray().Add(new JsonObject { ["codigo"] = codigo, ["nivel"] = nivel, ["nivelId"] = nivelId.ToString(), ["valor"] = "30" });
                return [.. (await core.ValidarAsync(new BloqueDeVersion(bloque.Ambito, raiz.ToJsonString()), CancellationToken.None)).Except(base_)];
            }

            Assert.Equal(["core.version.parametro_de_sucursal: core.avisos.dias_leidos"], await ConAsync("core.avisos.dias_leidos", "sucursal", EscenarioDeSesion.SucursalId));
            Assert.Equal(
                ["core.version.parametro_de_sucursal: syn.version.confirmar_si_cambian_pct"],
                await ConAsync("syn.version.confirmar_si_cambian_pct", "empresa", EscenarioDeSesion.EmpresaId));
            Assert.Empty(await ConAsync("core.avisos.dias_leidos", "empresa", EscenarioDeSesion.EmpresaId));
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT704_9_el_evaluador_de_cat_mide_los_precios_vigentes_que_cambian_entre_dos_bloques_de_cat()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using (c)
        {
            static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";
            var empresa = EscenarioDeSesion.EmpresaId;
            var unidad = Guid.Parse("00000000-0000-7000-8000-000000704101");
            var lista = Guid.Parse("00000000-0000-7000-8000-000000704102");
            string[] sentencias =
            [
                $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({Bin(unidad)}, {Bin(empresa)}, 'PZA', 'Pieza ficticia', 1, UTC_TIMESTAMP(3))",
                $"INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, incluye_impuesto, activa, creado_en) VALUES ({Bin(lista)}, {Bin(empresa)}, 'GEN', 'Lista ficticia', UUID_TO_BIN('00000000-0000-7000-8000-000000d10001'), 1, 1, UTC_TIMESTAMP(3))",
                "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
                + "WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 10) "
                + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-', LPAD(HEX(28672 + i), 12, '0'))), {Bin(empresa)}, 'producto', CONCAT('FIC-704-', i), "
                + $"CONCAT('Pieza ficticia ', i), {Bin(unidad)}, 1, 'activo', UTC_TIMESTAMP(3) FROM n",
                "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, creado_en) "
                + "WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 10) "
                + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-', LPAD(HEX(32768 + i), 12, '0'))), {Bin(empresa)}, "
                + $"UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-', LPAD(HEX(28672 + i), 12, '0'))), {Bin(lista)}, 10.37 + i, '2026-11-01 06:00:00.000', 'activo', UTC_TIMESTAMP(3) FROM n",
            ];
            foreach (var sql in sentencias)
            {
                _ = await c.EjecutarSqlAsync(sql);
            }

            async Task<BloqueDeVersion> ExportarAsync()
            {
                await using var alcance = c.Servicios.CreateAsyncScope();
                return await alcance.ServiceProvider.GetServices<ISeccionDeVersion>().OfType<SeccionDeVersionDeCatalogo>().Single().ExportarAsync(empresa, CancellationToken.None);
            }

            var antes = await ExportarAsync();
            _ = await c.EjecutarSqlAsync("UPDATE cat_precio SET importe = importe + 1.11 WHERE concepto_id IN "
                + "(UUID_TO_BIN('00000000-0000-7000-8000-000000007001'), UUID_TO_BIN('00000000-0000-7000-8000-000000007002'), UUID_TO_BIN('00000000-0000-7000-8000-000000007003'))");
            var despues = await ExportarAsync();

            await using var otro = c.Servicios.CreateAsyncScope();
            var evaluador = Assert.Single(otro.ServiceProvider.GetServices<IEvaluadorDeCambioDeVersion>());
            Assert.IsType<EvaluadorDeCambioDePrecios>(evaluador);
            Assert.Equal(AmbitosDeVersion.Empresa, evaluador.Ambito);
            Assert.Equal(new CambioDePreciosDeVersion(0.3m, 3, 10), await evaluador.ProporcionAsync(antes, despues, CancellationToken.None));
            Assert.Equal(new CambioDePreciosDeVersion(0m, 0, 10), await evaluador.ProporcionAsync(antes, antes, CancellationToken.None));
            Assert.Equal(new CambioDePreciosDeVersion(1m, 10, 10), await evaluador.ProporcionAsync(null, despues, CancellationToken.None));
            Assert.Null(await evaluador.ProporcionAsync(antes, new BloqueDeVersion(AmbitosDeVersion.Empresa, "{\"seccion\":\"otra\"}"), CancellationToken.None));
        }
    }
}
