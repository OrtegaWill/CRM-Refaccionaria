using System.Diagnostics;
using System.Net;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// Comandos del servidor (criterio 7 de IT-018; SPEC-SYN-001 §6.1.5, ADR-016 punto 9, DEC-101): <c>codigo-primera-pc</c>,
/// <c>desbloquear-usuario</c> y <c>ficha-de-adopcion</c> (IT-727c, AC-727c-12). Corren el punto de entrada real (<see cref="ComandosDelServidor.EjecutarAsync"/>, el mismo que usa
/// <c>Program.cs</c>) en el entorno de producción y sin servidor HTTP, y una de las pruebas lanza el ejecutable. Datos ficticios.
/// </summary>
public sealed class ComandosDelServidorPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private Task<EscenarioDeSesion> EscenarioAsync() => EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);

    private static Action<WebApplicationBuilder> Entorno(string cadena) => constructor =>
    {
        constructor.Environment.EnvironmentName = "Production";
        constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
        });
    };

    private static async Task<(int Salida, string Texto, string Errores)> CorrerAsync(string cadena, params string[] args)
    {
        var salida = new StringWriter();
        var errores = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(args, salida, errores, Entorno(cadena));
        return (codigo, salida.ToString(), errores.ToString());
    }

    private static string? CodigoDe(string texto) => Regex.Match(texto, @"Código de activación: (\d{8})").Groups[1].Value is { Length: > 0 } c ? c : null;

    // ---- codigo-primera-pc ----

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_7_el_comando_de_la_primera_PC_registra_la_PC_y_escribe_su_codigo_que_activa_con_el_flujo_normal()
    {
        using var e = await EscenarioAsync();

        var (salida, texto, errores) = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--sucursal", "S1");

        Assert.True(salida == 0, errores + texto);
        Assert.Equal(string.Empty, errores);
        var codigo = CodigoDe(texto);
        Assert.NotNull(codigo);
        Assert.Contains("Caja 1", texto, StringComparison.Ordinal);
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", "estado = 'pendiente' AND nombre = 'Caja 1' AND tipo = 'caja' AND creado_por IS NULL"));
        Assert.DoesNotContain(codigo, await e.VolcarAsync("syn_codigo_activacion"), StringComparison.Ordinal);
        var id = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM syn_dispositivo");
        using var pc = new PcDePrueba(Guid.Parse(id), EscenarioSincronizacion.NuevaClave());
        // El comando corre en otro proceso lógico con el reloj real y fechó el código con él: la activación lo lee con el mismo reloj,
        // no con la fecha fija del escenario (que, un año después o antes, lo vería vencido o aún no creado).
        e.Reloj.Ahora = DateTimeOffset.UtcNow;
        var activada = await e.ActivarAsync(codigo, pc);
        Assert.True(activada.Estado == HttpStatusCode.Created, activada.Texto);
        Assert.Equal(id, activada.Propiedad("dispositivoId"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_7_si_ya_hay_una_PC_activa_pide_confirmacion_y_con_confirmar_registra_otra()
    {
        using var e = await EscenarioAsync();
        using var existente = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");

        var sin = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 2", "--tipo", "caja", "--sucursal", "S1");
        var conConfirmar = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 2", "--tipo", "caja", "--sucursal", "S1", "--confirmar");

        Assert.Equal(ComandosDelServidor.NecesitaConfirmacion, sin.Salida);
        Assert.Contains("--confirmar", sin.Errores, StringComparison.Ordinal);
        Assert.Null(CodigoDe(sin.Texto));
        Assert.Equal(0, conConfirmar.Salida);
        Assert.NotNull(CodigoDe(conConfirmar.Texto));
        Assert.Equal(2, await e.ContarAsync("syn_dispositivo"));
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", "nombre = 'Caja 2'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_7_con_varias_sucursales_activas_pide_cual_y_acepta_el_codigo_sin_distinguir_mayusculas()
    {
        using var e = await EscenarioAsync();

        var ambigua = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja");
        var inexistente = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--sucursal", "NOHAY");
        var buena = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre=Caja 1", "--tipo=caja", "--sucursal=s2");

        Assert.Equal(ComandosDelServidor.Rechazado, ambigua.Salida);
        Assert.Contains("S1", ambigua.Errores, StringComparison.Ordinal);
        Assert.Contains("S2", ambigua.Errores, StringComparison.Ordinal);
        Assert.Equal(ComandosDelServidor.Rechazado, inexistente.Salida);
        Assert.Equal(0, buena.Salida);
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", $"sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_7_sin_ninguna_sucursal_activa_el_comando_se_niega_y_no_deja_nada()
    {
        using var e = await EscenarioAsync();
        await e.EjecutarAsync("UPDATE core_sucursal SET estado = 'suspendida'");

        var r = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja");

        Assert.Equal(ComandosDelServidor.Rechazado, r.Salida);
        Assert.Contains("sucursal", r.Errores, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("syn_dispositivo"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData("inventado", "Caja 1")]
    [InlineData("caja", " ")]
    public async Task SPEC_SYN_001_7_un_tipo_que_no_existe_o_un_nombre_vacio_se_rechazan_y_no_dejan_nada(string tipo, string nombre)
    {
        using var e = await EscenarioAsync();

        var r = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", nombre, "--tipo", tipo, "--sucursal", "S1");

        Assert.NotEqual(0, r.Salida);
        Assert.NotEqual(string.Empty, r.Errores);
        Assert.Equal(0, await e.ContarAsync("syn_dispositivo"));
        Assert.Equal(0, await e.ContarAsync("syn_codigo_activacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task SPEC_SYN_001_7_un_nombre_repetido_de_otro_tipo_se_rechaza()
    {
        using var e = await EscenarioAsync();
        await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--sucursal", "S1");

        var r = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "almacen", "--sucursal", "S1", "--confirmar");

        Assert.Equal(ComandosDelServidor.Rechazado, r.Salida);
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo"));
        Assert.Equal(1, await e.ContarAsync("syn_codigo_activacion"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_3_repetir_el_nombre_de_una_PC_pendiente_emite_un_codigo_nuevo_e_invalida_el_anterior()
    {
        using var e = await EscenarioAsync();
        var primero = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--sucursal", "S1");
        var segundo = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--sucursal", "S1");

        Assert.Equal(0, segundo.Salida);
        var viejo = CodigoDe(primero.Texto);
        var nuevo = CodigoDe(segundo.Texto);
        Assert.NotNull(viejo);
        Assert.NotNull(nuevo);
        Assert.NotEqual(viejo, nuevo);
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo"));
        var id = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM syn_dispositivo");
        e.Reloj.Ahora = DateTimeOffset.UtcNow;
        using var pc = new PcDePrueba(Guid.Parse(id), EscenarioSincronizacion.NuevaClave());

        var conElViejo = await e.ActivarAsync(viejo, pc);
        var conElNuevo = await e.ActivarAsync(nuevo, pc);

        Assert.NotEqual(HttpStatusCode.Created, conElViejo.Estado);
        Assert.True(conElNuevo.Estado == HttpStatusCode.Created, conElNuevo.Texto);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_3_el_mismo_nombre_en_otra_sucursal_es_otra_PC_y_no_invalida_el_codigo_de_la_primera()
    {
        using var e = await EscenarioAsync();
        var enS1 = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--sucursal", "S1");

        var enS2 = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--sucursal", "S2");

        Assert.Equal(0, enS2.Salida);
        Assert.Equal(2, await e.ContarAsync("syn_dispositivo", "nombre = 'Caja 1'"));
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", $"nombre = 'Caja 1' AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));
        Assert.NotEqual(CodigoDe(enS1.Texto), CodigoDe(enS2.Texto));
        // El código de la primera sigue vivo: la segunda no lo invalidó.
        var idS1 = await e.ConsultarEscalarAsync<string>($"SELECT BIN_TO_UUID(id) FROM syn_dispositivo WHERE sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')");
        e.Reloj.Ahora = DateTimeOffset.UtcNow;
        using var pc = new PcDePrueba(Guid.Parse(idS1), EscenarioSincronizacion.NuevaClave());
        var activada = await e.ActivarAsync(CodigoDe(enS1.Texto), pc);
        Assert.True(activada.Estado == HttpStatusCode.Created, activada.Texto);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_3_repetir_el_nombre_con_el_tipo_en_otra_escritura_emite_un_codigo_nuevo_y_no_otra_PC()
    {
        using var e = await EscenarioAsync();
        _ = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--sucursal", "S1");

        var otra = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", " CAJA ", "--sucursal", "S1");

        Assert.Equal(0, otra.Salida);
        Assert.NotNull(CodigoDe(otra.Texto));
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT034_3_con_el_nombre_de_una_PC_activa_se_niega_y_dice_que_hacer()
    {
        using var e = await EscenarioAsync();
        using var existente = await e.NuevaPcActivaAsync(await e.AdministradorAsync(), "Caja 1");

        var r = await CorrerAsync(e.Cadena, "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--sucursal", "S1", "--confirmar");

        Assert.Equal(ComandosDelServidor.Rechazado, r.Salida);
        Assert.Contains("revóquela", r.Errores, StringComparison.Ordinal);
        Assert.Null(CodigoDe(r.Texto));
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData("codigo-primera-pc", "--nombre", "Caja 1")]
    [InlineData("codigo-primera-pc", "--tipo", "caja")]
    [InlineData("codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--raro", "x")]
    [InlineData("codigo-primera-pc", "--nombre")]
    [InlineData("codigo-primera-pc", "Caja 1")]
    [InlineData("desbloquear-usuario")]
    [InlineData("desbloquear-usuario", "--nombre-acceso", "ana", "--otra", "x")]
    [InlineData("ficha-de-adopcion", "--sucursal", "S1")]
    [InlineData("ficha-de-adopcion", "ficha.json")]
    public async Task SPEC_SYN_001_6_un_uso_incorrecto_da_codigo_2_con_el_uso_y_no_toca_la_base(params string[] args)
    {
        // Sin base: un uso incorrecto no debe llegar a conectarse.
        var r = await CorrerAsync(MySqlDesechable.CadenaBaseCaida(), args);

        Assert.Equal(ComandosDelServidor.UsoIncorrecto, r.Salida);
        Assert.Contains("Uso:", r.Errores, StringComparison.Ordinal);
    }

    // ---- ficha-de-adopcion ----

    /// <summary>La huella de todas las tablas: cualquier fila escrita, cambiada o borrada la mueve.</summary>
    private static async Task<string> HuellaDeLaBaseAsync(string cadena)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        var tablas = new List<string>();
        await using (var comando = new MySqlCommand("SELECT table_name FROM information_schema.tables WHERE table_schema = DATABASE() AND table_type = 'BASE TABLE' ORDER BY table_name", conexion))
        await using (var lector = await comando.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                tablas.Add("`" + lector.GetString(0) + "`");
            }
        }

        var huella = new System.Text.StringBuilder();
        await using var suma = new MySqlCommand("CHECKSUM TABLE " + string.Join(", ", tablas), conexion);
        await using var filas = await suma.ExecuteReaderAsync();
        while (await filas.ReadAsync())
        {
            huella.Append(filas.GetString(0)).Append('=').Append(Convert.ToString(filas.GetValue(1), System.Globalization.CultureInfo.InvariantCulture)).Append(';');
        }

        return huella.ToString();
    }

    private static async Task SinFichaNiEscrituraAsync(string cadena, params string[] esperado)
    {
        var antes = await HuellaDeLaBaseAsync(cadena);

        var r = await CorrerAsync(cadena, "ficha-de-adopcion");

        Assert.Equal(ComandosDelServidor.Rechazado, r.Salida);
        Assert.Equal(string.Empty, r.Texto);
        Assert.All(esperado, e => Assert.Contains(e, r.Errores, StringComparison.Ordinal));
        Assert.Equal(antes, await HuellaDeLaBaseAsync(cadena));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_727c_12_con_varias_sucursales_y_sin_saber_cual_es_la_suya_no_emite_ficha_ni_escribe()
    {
        using var e = await EscenarioAsync();

        await SinFichaNiEscrituraAsync(e.Cadena, "core.identidad.no_es_unica");
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_727c_12_sin_organizacion_no_emite_ficha_ni_escribe()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        var migrar = await CorrerAsync(cadena, "migrar");
        Assert.True(migrar.Salida == 0, migrar.Errores);

        await SinFichaNiEscrituraAsync(cadena, "core.no_existe");
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_727c_12_con_un_enlace_vigente_con_la_sucursal_no_activa_o_con_un_codigo_de_mas_de_7_no_emite_ficha_ni_escribe()
    {
        using var e = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioAsync());
        var suya = $"id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')";

        await e.EjecutarAsync($"UPDATE core_sucursal SET codigo = 'MATRIZ-1' WHERE {suya}");
        await SinFichaNiEscrituraAsync(e.Cadena, "core.datos_invalidos", "codigo: No puede pasar de 7 caracteres.");

        await e.EjecutarAsync($"UPDATE core_sucursal SET codigo = 'S1', estado = 'suspendida' WHERE {suya}");
        await SinFichaNiEscrituraAsync(e.Cadena, "core.sucursal.transicion_invalida");

        await e.EjecutarAsync($"UPDATE core_sucursal SET estado = 'activa' WHERE {suya}");
        await e.EjecutarAsync(
            "INSERT INTO syn_enlace (id, url_central, organizacion_id, empresa_id, sucursal_id, modo, huella_clave, epoca, estado, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), 'https://central.prueba.invalid', UUID_TO_BIN('{EscenarioDeSesion.OrganizacionId}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}'), 'adoptar', UNHEX(SHA2('prueba-727c', 256)), 1, 'enlazado', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        await SinFichaNiEscrituraAsync(e.Cadena, "syn.enlace.ya_enlazada");
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_727c_12_el_ejecutable_escribe_en_la_salida_solo_la_ficha_en_ascii_y_los_avisos_aparte()
    {
        using var e = await EscenarioCentral.ConSucursalLocalAsync(await EscenarioAsync());
        await e.EjecutarAsync($"UPDATE core_empresa SET razon_social = 'Refacciones Ficticias Ñandú' WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        var antes = await HuellaDeLaBaseAsync(e.Cadena);

        var (salida, texto, errores) = await EjecutableAsync(e.Cadena, "ficha-de-adopcion");

        Assert.True(salida == 0, errores + texto);
        var linea = texto.TrimEnd('\r', '\n');
        Assert.DoesNotContain('\n', linea);
        Assert.All(linea, letra => Assert.InRange(letra, ' ', '~'));
        Assert.True(FichaDeAdopcion.TryLeer(linea, out var ficha), texto);
        Assert.Equal(
            (EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, "Refacciones Ficticias Ñandú", "S1"),
            (ficha!.Organizacion.Id, ficha.Empresa.Id, ficha.Sucursal.Id, ficha.Empresa.RazonSocial, ficha.Sucursal.Codigo));
        Assert.Contains("no se cambió nada", errores, StringComparison.Ordinal);
        Assert.Equal(antes, await HuellaDeLaBaseAsync(e.Cadena));
    }

    /// <summary>Lanza el ejecutable de la sucursal con la configuración del servicio, sin abrir el servidor.</summary>
    private static async Task<(int Salida, string Texto, string Errores)> EjecutableAsync(string cadena, params string[] args)
    {
        var inicio = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        inicio.ArgumentList.Add(typeof(ComandosDelServidor).Assembly.Location);
        foreach (var a in args)
        {
            inicio.ArgumentList.Add(a);
        }

        inicio.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        inicio.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:1"; // si abriera el servidor, no podría: el comando no debe usarlo
        inicio.Environment["Plataforma__BaseDatos__CadenaConexion"] = cadena;
        inicio.Environment["Plataforma__Migraciones__Ruta"] = RutaDeMigracionesDelProducto;
        inicio.Environment["Plataforma__Migraciones__EjecutarAlArrancar"] = "false";
        using var proceso = Process.Start(inicio)!;
        var texto = proceso.StandardOutput.ReadToEndAsync();
        var errores = proceso.StandardError.ReadToEndAsync();
        using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            await proceso.WaitForExitAsync(limite.Token);
        }
        catch (OperationCanceledException)
        {
            proceso.Kill(entireProcessTree: true);
            throw;
        }

        return (proceso.ExitCode, await texto, await errores);
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_7_el_ejecutable_corre_el_comando_sin_abrir_el_servidor_y_su_salida_es_el_codigo()
    {
        using var e = await EscenarioAsync();
        var dll = typeof(ComandosDelServidor).Assembly.Location;
        var inicio = new ProcessStartInfo("dotnet") { RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false };
        inicio.ArgumentList.Add(dll);
        foreach (var a in new[] { "codigo-primera-pc", "--nombre", "Caja 1", "--tipo", "caja", "--sucursal", "S1" })
        {
            inicio.ArgumentList.Add(a);
        }

        inicio.Environment["ASPNETCORE_ENVIRONMENT"] = "Production";
        inicio.Environment["ASPNETCORE_URLS"] = "http://127.0.0.1:1"; // si abriera el servidor, no podría: el comando no debe usarlo
        inicio.Environment["Plataforma__BaseDatos__CadenaConexion"] = e.Cadena;
        inicio.Environment["Plataforma__Migraciones__Ruta"] = RutaDeMigracionesDelProducto;
        inicio.Environment["Plataforma__Migraciones__EjecutarAlArrancar"] = "false";

        using var proceso = Process.Start(inicio)!;
        var salida = await proceso.StandardOutput.ReadToEndAsync();
        var errores = await proceso.StandardError.ReadToEndAsync();
        await proceso.WaitForExitAsync();

        Assert.True(proceso.ExitCode == 0, $"salida: {salida}{Environment.NewLine}errores: {errores}");
        Assert.NotNull(CodigoDe(salida));
        Assert.Equal(1, await e.ContarAsync("syn_dispositivo", "estado = 'pendiente'"));
    }

    // ---- desbloquear-usuario (DEC-101) ----

    private static async Task<string> ResumenAsync(EscenarioDeSesion e, string usuario) =>
        await e.ConsultarEscalarAsync<string>($"SELECT resumen_contrasena FROM core_usuario WHERE nombre_acceso = '{usuario}'");

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_7b_el_comando_libera_a_un_usuario_bloqueado_por_tres_bloqueos_en_un_dia_y_no_toca_su_contrasena()
    {
        using var e = await EscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        var resumen = await ResumenAsync(e, "ana");
        for (var bloqueo = 0; bloqueo < 3; bloqueo++)
        {
            for (var intento = 0; intento < 5; intento++)
            {
                await e.IniciarAsync("ana", "equivocada");
            }

            e.Reloj.Avanzar(TimeSpan.FromMinutes(EscenarioDeSesion.BloqueoMinutos + 1));
        }

        Assert.Equal("bloqueado", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario WHERE nombre_acceso = 'ana'"));
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT bloqueado_por_intentos FROM core_usuario WHERE nombre_acceso = 'ana'"));
        Assert.NotEqual(RechazoDeInicioPrueba.Ninguno, await IntentarAsync(e, "ana"));

        var r = await CorrerAsync(e.Cadena, "desbloquear-usuario", "--nombre-acceso", "ANA");

        Assert.True(r.Salida == 0, r.Errores);
        Assert.Contains("ana", r.Texto, StringComparison.Ordinal);
        Assert.Equal("activo", await e.ConsultarEscalarAsync<string>("SELECT estado FROM core_usuario WHERE nombre_acceso = 'ana'"));
        Assert.Equal(0, await e.ConsultarEscalarAsync<long>("SELECT intentos_fallidos + bloqueos_del_dia + bloqueado_por_intentos FROM core_usuario WHERE nombre_acceso = 'ana'"));
        Assert.Equal(0, await e.ContarAsync("core_usuario", "nombre_acceso = 'ana' AND (bloqueado_hasta IS NOT NULL OR dia_de_bloqueos IS NOT NULL)"));
        Assert.Equal(resumen, await ResumenAsync(e, "ana"));
        Assert.Equal(RechazoDeInicioPrueba.Ninguno, await IntentarAsync(e, "ana"));
    }

    private enum RechazoDeInicioPrueba
    {
        Ninguno,
        Rechazado,
    }

    private static async Task<RechazoDeInicioPrueba> IntentarAsync(EscenarioDeSesion e, string usuario) =>
        (await e.IniciarAsync(usuario)).Valor.Rechazo == Plataforma.Core.Aplicacion.RechazoDeInicio.Ninguno ? RechazoDeInicioPrueba.Ninguno : RechazoDeInicioPrueba.Rechazado;

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_7b_el_comando_deja_una_fila_en_el_historial_de_accesos()
    {
        using var e = await EscenarioAsync();
        var ana = await e.CrearUsuarioAsync("ana");
        await e.EjecutarAsync("UPDATE core_usuario SET estado = 'bloqueado', bloqueado_por_intentos = 1, intentos_fallidos = 5, bloqueos_del_dia = 3, dia_de_bloqueos = '2026-11-30' WHERE nombre_acceso = 'ana'");

        var r = await CorrerAsync(e.Cadena, "desbloquear-usuario", "--nombre-acceso", "ana");

        Assert.Equal(0, r.Salida);
        Assert.Equal(1, await e.ContarAsync("core_sesion", $"estado = 'rechazada' AND motivo = 'desbloqueo_por_comando' AND usuario_id = UUID_TO_BIN('{ana.Id}')"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_7b_un_bloqueo_temporal_tambien_se_libera_y_reinicia_los_contadores()
    {
        using var e = await EscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        for (var intento = 0; intento < 5; intento++)
        {
            await e.IniciarAsync("ana", "equivocada");
        }

        Assert.NotEqual(RechazoDeInicioPrueba.Ninguno, await IntentarAsync(e, "ana"));
        var r = await CorrerAsync(e.Cadena, "desbloquear-usuario", "--nombre-acceso", "ana");

        Assert.Equal(0, r.Salida);
        Assert.Equal(RechazoDeInicioPrueba.Ninguno, await IntentarAsync(e, "ana"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_7b_el_comando_no_levanta_un_bloqueo_de_administrador_ni_toca_a_un_desactivado_o_a_uno_sin_bloqueo()
    {
        using var e = await EscenarioAsync();
        await e.CrearUsuarioAsync("manual");
        await e.CrearUsuarioAsync("desactivado");
        await e.CrearUsuarioAsync("libre");
        await e.EjecutarAsync("UPDATE core_usuario SET estado = 'bloqueado', bloqueado_por_intentos = 0 WHERE nombre_acceso = 'manual'");
        await e.EjecutarAsync("UPDATE core_usuario SET estado = 'desactivado' WHERE nombre_acceso = 'desactivado'");
        var antes = await e.VolcarAsync("core_usuario");

        var manual = await CorrerAsync(e.Cadena, "desbloquear-usuario", "--nombre-acceso", "manual");
        var desactivado = await CorrerAsync(e.Cadena, "desbloquear-usuario", "--nombre-acceso", "desactivado");
        var libre = await CorrerAsync(e.Cadena, "desbloquear-usuario", "--nombre-acceso", "libre");
        var inexistente = await CorrerAsync(e.Cadena, "desbloquear-usuario", "--nombre-acceso", "nadie");

        foreach (var r in new[] { manual, desactivado, libre, inexistente })
        {
            Assert.Equal(ComandosDelServidor.Rechazado, r.Salida);
            Assert.NotEqual(string.Empty, r.Errores);
        }

        Assert.Contains("administrador", manual.Errores, StringComparison.Ordinal);
        Assert.Equal(antes, await e.VolcarAsync("core_usuario"));
        Assert.Equal(0, await e.ContarAsync("core_sesion", "motivo = 'desbloqueo_por_comando'"));
    }

    [Fact(Timeout = 120_000)]
    public async Task AC_IT018_7b_un_nombre_de_acceso_que_existe_en_dos_organizaciones_no_se_desbloquea()
    {
        using var e = await EscenarioAsync();
        await e.CrearUsuarioAsync("ana");
        await e.EjecutarAsync(
            "SET FOREIGN_KEY_CHECKS = 0; "
            + "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, estado, bloqueado_por_intentos, creado_en) "
            + "VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN(UUID()), 'ana', 'Otra Ana', 'sin-contrasena', 'bloqueado', 1, UTC_TIMESTAMP(3)); "
            + "SET FOREIGN_KEY_CHECKS = 1");
        var antes = await e.VolcarAsync("core_usuario");

        var r = await CorrerAsync(e.Cadena, "desbloquear-usuario", "--nombre-acceso", "ana");

        Assert.Equal(ComandosDelServidor.Rechazado, r.Salida);
        Assert.Equal(antes, await e.VolcarAsync("core_usuario"));
    }

    // ---- registrar-respaldo (DEC-121, SC-012) ----

    [Fact(Timeout = 120_000)]
    public async Task DEC_121_registrar_respaldo_guarda_la_ejecucion_de_la_tarea_y_sale_con_0()
    {
        using var e = await EscenarioAsync();

        var (ok, texto, errores) = await CorrerAsync(e.Cadena, "registrar-respaldo", "--resultado", "correcto", "--inicio", "2026-12-01T02:00:00Z", "--fin", "2026-12-01T02:07:30-06:00", "--detalle", "copia de 1.2 GB");
        var (mal, _, _) = await CorrerAsync(e.Cadena, "registrar-respaldo", "--resultado=fallido", "--inicio=2026-12-02T02:00:00Z", "--fin=2026-12-02T02:01:00Z");

        Assert.True(ok == 0, errores + texto);
        Assert.Equal(0, mal);
        Assert.Equal(2, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'respaldo'"));
        Assert.Equal(1, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'respaldo' AND resultado = 'correcto' AND detalle = 'copia de 1.2 GB' AND inicio_en = '2026-12-01 02:00:00' AND fin_en = '2026-12-01 08:07:30'"));
        Assert.Equal(1, await e.ContarAsync("core_tarea_ejecucion", "tarea = 'respaldo' AND resultado = 'fallido' AND detalle IS NULL"));
    }

    [Theory(Timeout = 120_000)]
    [InlineData("--resultado", "quizas", "--inicio", "2026-12-01T02:00:00Z", "--fin", "2026-12-01T02:01:00Z")]
    [InlineData("--resultado", "correcto", "--inicio", "ayer", "--fin", "2026-12-01T02:01:00Z")]
    [InlineData("--resultado", "correcto", "--inicio", "2026-12-01T02:00:00Z", "--fin", "2026-12-01T01:00:00Z")]
    [InlineData("--resultado", "correcto", "--inicio", "2026-12-01T02:00:00Z")]
    [InlineData("--resultado", "correcto", "--inicio", "2026-12-01T02:00:00Z", "--fin", "2026-12-01T02:01:00Z", "--otra", "x")]
    public async Task DEC_121_registrar_respaldo_con_argumentos_invalidos_es_uso_incorrecto_y_no_guarda_nada(params string[] opciones)
    {
        using var e = await EscenarioAsync();

        var (salida, _, errores) = await CorrerAsync(e.Cadena, ["registrar-respaldo", .. opciones]);

        Assert.Equal(2, salida);
        Assert.Contains("Uso: registrar-respaldo", errores, StringComparison.Ordinal);
        Assert.Equal(0, await e.ContarAsync("core_tarea_ejecucion"));
    }
}
