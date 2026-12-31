using System.Net;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-727c, parte c1 (SPEC-SYN-002 §8.6; SPEC-SYN-003 §7.1; SC-041): «Adoptar sucursal existente» en el portal, la solo lectura hasta aceptar la línea
/// base y el código <c>nueva</c>. Organizaciones, identificadores, datos y llaves ficticios. El recorrido con una sucursal real es de c2.
/// </summary>
public sealed class AdopcionEnElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Pendiente = "core.adopcion.linea_base_pendiente";
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid Organizacion = Guid.Parse("00000000-0000-7000-8000-0000007270c1");
    private static readonly Guid Empresa = Guid.Parse("00000000-0000-7000-8000-0000007270c2");
    private static readonly Guid Sucursal = Guid.Parse("00000000-0000-7000-8000-0000007270c3");

    private static FichaDeAdopcion Ficha(Guid? organizacion = null, Guid? empresa = null, Guid? sucursal = null, string razonSocial = "Refacciones Ficticias Ñandú", string moneda = "MXN", string codigo = "MTZ") =>
        new(
            new(organizacion ?? Organizacion, "Organización Adoptada Ficticia"),
            new(empresa ?? Empresa, razonSocial, "FIC010101AAA", moneda, "America/Mexico_City", true),
            new(sucursal ?? Sucursal, codigo, "Matriz Ficticia", null));

    private static object Cuerpo(string ficha) => new { ficha = JsonElement.Parse(ficha) };

    /// <summary>Un cuerpo que se envía con sus bytes, aunque su texto no se pueda volver a serializar.</summary>
    [JsonConverter(typeof(EscritorTalCual))]
    private sealed record CuerpoTalCual(string Json);

    private sealed class EscritorTalCual : JsonConverter<CuerpoTalCual>
    {
        public override CuerpoTalCual Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options) => throw new NotSupportedException();

        public override void Write(Utf8JsonWriter writer, CuerpoTalCual value, JsonSerializerOptions options) => writer.WriteRawValue(value.Json);
    }

    private static object Cuerpo(FichaDeAdopcion ficha) => Cuerpo(ficha.Escribir());

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string CodigoDeError((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static JsonElement Elemento(JsonElement lista, Guid id) =>
        Assert.Single(lista.GetProperty("elementos").EnumerateArray(), e => e.GetProperty("id").GetGuid() == id);

    private async Task<EscenarioCentral> CentralAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES (UUID_TO_BIN('{Organizacion}'), 'Organización Adoptada Ficticia', UTC_TIMESTAMP(3))");
        return c;
    }

    /// <summary>Invitación, aceptación y entrada completa al portal. Sin <paramref name="administra"/>, la cuenta solo ve lo de sus roles.</summary>
    private static async Task<(NavegadorDePortal Navegador, Guid UsuarioId)> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra = true)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, organizacion, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        if (!administra)
        {
            _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        }

        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var navegador = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await navegador.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        var totp = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora));
        Assert.Equal(HttpStatusCode.OK, (await navegador.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = totp })).Estado);
        return (navegador, Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!));
    }

    private static async Task<long> FilasAsync(EscenarioCentral c, string tabla, string filtro = "1 = 1") =>
        Convert.ToInt64(await c.EscalarAsync($"SELECT COUNT(*) FROM {tabla} WHERE {filtro}"), System.Globalization.CultureInfo.InvariantCulture);

    private static async Task NadaEscritoAsync(EscenarioCentral c)
    {
        Assert.Equal(0L, await FilasAsync(c, "core_empresa", $"organizacion_id = UUID_TO_BIN('{Organizacion}')"));
        Assert.Equal(0L, await FilasAsync(c, "core_adopcion"));
        Assert.Equal(0L, await FilasAsync(c, "core_sucursal", $"id = UUID_TO_BIN('{Sucursal}')"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_727c_01_02_07_la_empresa_y_la_sucursal_nacen_con_los_identificadores_de_la_ficha_sin_series_y_repetirla_no_escribe()
    {
        await using var c = await CentralAsync();
        var (a, usuario) = await CuentaAsync(c, Organizacion, "dueno@ficticia.invalid");
        var ficha = Ficha();
        Assert.All(ficha.Escribir(), letra => Assert.True(letra < 128, "La ficha es solo ASCII."));
        var series = await FilasAsync(c, "core_serie_folio");

        var alta = await a.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(ficha));
        Assert.True(alta.Estado == HttpStatusCode.Created, $"{(int)alta.Estado}: {alta.Cuerpo}");
        Assert.Equal(Empresa, alta.Cuerpo.GetProperty("empresa").GetProperty("id").GetGuid());
        Assert.Equal("Refacciones Ficticias Ñandú", alta.Cuerpo.GetProperty("empresa").GetProperty("razonSocial").GetString());
        Assert.Equal(Sucursal, alta.Cuerpo.GetProperty("sucursal").GetProperty("id").GetGuid());
        Assert.Equal("MTZ", alta.Cuerpo.GetProperty("sucursal").GetProperty("codigo").GetString());

        Assert.Equal(1L, await FilasAsync(c, "core_empresa", $"id = UUID_TO_BIN('{Empresa}') AND organizacion_id = UUID_TO_BIN('{Organizacion}')"));
        Assert.Equal(1L, await FilasAsync(c, "core_sucursal", $"id = UUID_TO_BIN('{Sucursal}') AND empresa_id = UUID_TO_BIN('{Empresa}')"));
        Assert.Equal(1L, await FilasAsync(c, "core_organizacion", $"id = UUID_TO_BIN('{Organizacion}') AND empresa_duena_id = UUID_TO_BIN('{Empresa}')"));
        Assert.Equal(1L, await FilasAsync(c, "core_adopcion", $"sucursal_id = UUID_TO_BIN('{Sucursal}') AND resumen = '{ficha.Resumen}' AND creado_por = UUID_TO_BIN('{usuario}')"));
        Assert.Equal(series, await FilasAsync(c, "core_serie_folio")); // AC-02: las series llegan con la línea base.
        Assert.Equal(1L, await FilasAsync(c, "core_bitacora", $"entidad = 'core_adopcion' AND usuario_id = UUID_TO_BIN('{usuario}') AND valores_nuevos LIKE '%{ficha.Resumen}%'"));

        var otraVez = await a.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(ficha));
        Assert.Equal(HttpStatusCode.OK, otraVez.Estado);
        Assert.Equal(Sucursal, otraVez.Cuerpo.GetProperty("sucursal").GetProperty("id").GetGuid());
        Assert.Equal(1L, await FilasAsync(c, "core_adopcion"));
        Assert.Equal(1L, await FilasAsync(c, "core_bitacora", "entidad = 'core_adopcion'"));
        Assert.Equal(1L, await FilasAsync(c, "core_empresa", $"organizacion_id = UUID_TO_BIN('{Organizacion}') AND version = 1"));
    }

    /// <summary>Retiene la fila de la organización hasta que las dos peticiones esperan un bloqueo, para que se crucen de verdad.</summary>
    private static async Task<(HttpStatusCode Estado, JsonElement Cuerpo, EncabezadosDeRespuesta Encabezados)[]> CruzadasAsync(
        EscenarioCentral c, NavegadorDePortal uno, FichaDeAdopcion fichaUno, NavegadorDePortal dos, FichaDeAdopcion fichaDos)
    {
        await using var conexion = new MySqlConnection(c.Cadena);
        await conexion.OpenAsync();
        await using var transaccion = await conexion.BeginTransactionAsync();
        await using (var bloqueo = new MySqlCommand($"SELECT 1 FROM core_organizacion WHERE id = UUID_TO_BIN('{Organizacion}') FOR UPDATE", conexion, transaccion))
        {
            _ = await bloqueo.ExecuteScalarAsync();
        }

        var peticiones = Task.WhenAll(
            Task.Run(() => uno.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(fichaUno))),
            Task.Run(() => dos.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(fichaDos))));
        var baseDeDatos = await c.EscalarAsync("SELECT DATABASE()");
        var esperando = 0L;
        for (var vuelta = 0; vuelta < 300 && esperando < 2 && !peticiones.IsCompleted; vuelta++)
        {
            await Task.Delay(100);
            esperando = Convert.ToInt64(
                await c.EscalarAsync(
                    "SELECT COUNT(*) FROM information_schema.innodb_trx t JOIN information_schema.processlist p ON p.id = t.trx_mysql_thread_id "
                    + $"WHERE t.trx_state = 'LOCK WAIT' AND p.db = '{baseDeDatos}'"),
                System.Globalization.CultureInfo.InvariantCulture);
        }

        Assert.Equal(2L, esperando);
        await transaccion.CommitAsync();
        return await peticiones.WaitAsync(TimeSpan.FromSeconds(60));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_727c_07_la_misma_ficha_dos_veces_a_la_vez_deja_una_adopcion_y_ningun_500()
    {
        await using var c = await CentralAsync();
        var (uno, _) = await CuentaAsync(c, Organizacion, "uno@ficticia.invalid");
        var (dos, _) = await CuentaAsync(c, Organizacion, "dos@ficticia.invalid");

        var respuestas = await CruzadasAsync(c, uno, Ficha(), dos, Ficha());

        Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Created], respuestas.Select(r => r.Estado).Order());
        Assert.Equal(1L, await FilasAsync(c, "core_adopcion"));
        Assert.Equal(1L, await FilasAsync(c, "core_empresa", $"organizacion_id = UUID_TO_BIN('{Organizacion}')"));
        Assert.Equal(1L, await FilasAsync(c, "core_sucursal", $"empresa_id = UUID_TO_BIN('{Empresa}')"));
        Assert.Equal(1L, await FilasAsync(c, "core_bitacora", "entidad = 'core_adopcion'"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_727c_08_dos_fichas_distintas_a_la_vez_o_una_segunda_despues_no_adoptan_otra_sucursal()
    {
        await using var c = await CentralAsync();
        var (uno, _) = await CuentaAsync(c, Organizacion, "uno@ficticia.invalid");
        var (dos, _) = await CuentaAsync(c, Organizacion, "dos@ficticia.invalid");

        var respuestas = await CruzadasAsync(c, uno, Ficha(), dos, Ficha(empresa: Guid.CreateVersion7(), sucursal: Guid.CreateVersion7()));

        var rechazada = Assert.Single(respuestas, r => r.Estado != HttpStatusCode.Created);
        Assert.Equal(HttpStatusCode.Conflict, rechazada.Estado);
        Assert.Equal("core.adopcion.organizacion_con_datos", CodigoDeError(rechazada));

        var despues = await uno.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(Ficha(empresa: Guid.CreateVersion7(), sucursal: Guid.CreateVersion7())));
        Assert.Equal("core.adopcion.organizacion_con_datos", CodigoDeError(despues));
        Assert.Equal(1L, await FilasAsync(c, "core_adopcion"));
        Assert.Equal(1L, await FilasAsync(c, "core_empresa", $"organizacion_id = UUID_TO_BIN('{Organizacion}')"));

        // La organización que ya tiene empresas (sin adopción) tampoco adopta.
        var (deA, _) = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
        var enA = await deA.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(Ficha(OrganizacionA, Guid.CreateVersion7(), Guid.CreateVersion7())));
        Assert.Equal(HttpStatusCode.Conflict, enA.Estado);
        Assert.Equal("core.adopcion.organizacion_con_datos", CodigoDeError(enA));

        // La marca es única por organización y por sucursal también en la base.
        var copia = "INSERT INTO core_adopcion (id, organizacion_id, empresa_id, sucursal_id, resumen, creado_en, creado_por) SELECT UUID_TO_BIN(UUID()), {0}, empresa_id, {1}, resumen, creado_en, creado_por FROM core_adopcion";
        var porOrganizacion = await Assert.ThrowsAsync<MySqlException>(() => c.EjecutarSqlAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, copia, "organizacion_id", $"UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')")));
        Assert.Contains("uq_core_adopcion_organizacion_id", porOrganizacion.Message, StringComparison.Ordinal);
        var porSucursal = await Assert.ThrowsAsync<MySqlException>(() => c.EjecutarSqlAsync(string.Format(System.Globalization.CultureInfo.InvariantCulture, copia, $"UUID_TO_BIN('{OrganizacionA}')", "sucursal_id")));
        Assert.Contains("uq_core_adopcion_sucursal_id", porSucursal.Message, StringComparison.Ordinal);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_727c_04_06_14_una_ficha_danada_un_identificador_en_uso_o_sin_permiso_no_escriben_nada()
    {
        await using var c = await CentralAsync();
        var (a, _) = await CuentaAsync(c, Organizacion, "dueno@ficticia.invalid");
        var buena = Ficha().Escribir();

        // AC-04: alterada, de otro formato, incompleta, con propiedades de más o con datos no válidos: 422.
        foreach (var mala in new[]
        {
            buena.Replace("Matriz Ficticia", "Matriz Ficticio", StringComparison.Ordinal),
            buena.Replace("\"formato\":1", "\"formato\":2", StringComparison.Ordinal),
            buena.Replace("\"moneda\":\"MXN\",", string.Empty, StringComparison.Ordinal),
            buena.Replace("\"formato\":1,", "\"formato\":1,\"extra\":1,", StringComparison.Ordinal),
            Ficha(moneda: "PESOS").Escribir(),
            Ficha(codigo: "CODIGO-MUY-LARGO").Escribir(),
        })
        {
            var r = await a.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(mala));
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"{(int)r.Estado}: {mala}");
            Assert.Equal("core.datos_invalidos", CodigoDeError(r));
        }

        // Un nombre de propiedad con un sustituto suelto no es texto: 422, no 500. Se envía tal cual, sin volver a serializarlo.
        foreach (var mala in new[]
        {
            buena.Replace("\"organizacion\":{\"id\"", "\"organizacion\":{\"\\ud800\"", StringComparison.Ordinal),
            buena.Replace("\"formato\":1", "\"\\ud800nombre-largo\":1", StringComparison.Ordinal),
        })
        {
            Assert.Contains("\\ud800", mala, StringComparison.Ordinal);
            var r = await a.EnviarAsync("POST", "/sucursales/adoptar", new CuerpoTalCual("{\"ficha\":" + mala + "}"));
            Assert.True(r.Estado == HttpStatusCode.UnprocessableEntity, $"{(int)r.Estado}: {mala}");
            Assert.Equal("core.datos_invalidos", CodigoDeError(r));
        }

        Assert.Equal(HttpStatusCode.UnprocessableEntity, (await a.EnviarAsync("POST", "/sucursales/adoptar", new { ficha = "texto suelto" })).Estado);
        Assert.Equal(HttpStatusCode.BadRequest, (await a.EnviarAsync("POST", "/sucursales/adoptar", new { otra = 1 })).Estado);
        await NadaEscritoAsync(c);

        // AC-06: un identificador de otra organización no se toma ni se dice de quién es.
        foreach (var ajena in new[] { Ficha(empresa: EscenarioDeSesion.EmpresaId), Ficha(sucursal: EscenarioDeSesion.SucursalId) })
        {
            var r = await a.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(ajena));
            Assert.Equal(HttpStatusCode.Conflict, r.Estado);
            Assert.Equal("core.adopcion.identificador_en_uso", CodigoDeError(r));
            Assert.DoesNotContain("Empresa Ficticia Uno", r.Cuerpo.ToString(), StringComparison.Ordinal);
            Assert.DoesNotContain(OrganizacionA.ToString(), r.Cuerpo.ToString(), StringComparison.Ordinal);
        }

        await NadaEscritoAsync(c);
        Assert.Equal(1L, await FilasAsync(c, "core_empresa", $"id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND razon_social = 'Empresa Ficticia Uno' AND version = 1"));

        // AC-14: sin alcance de organización, también con core.sucursal.administrar en una empresa: 403.
        var (sinRol, _) = await CuentaAsync(c, Organizacion, "sin.rol@ficticia.invalid", administra: false);
        Assert.Equal("core.permiso.denegado", CodigoDeError(await sinRol.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(buena))));
        var (deEmpresa, usuario) = await CuentaAsync(c, OrganizacionA, "admin.empresa@ficticia.invalid", administra: false);
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES (UUID_TO_BIN('{rol}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), 'Rol ficticio', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), UUID_TO_BIN('{rol}'), id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo = 'core.sucursal.administrar'");
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{usuario}'), UUID_TO_BIN('{rol}'), 'empresa', UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), UTC_TIMESTAMP(3))");
        var negada = await deEmpresa.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(Ficha(OrganizacionA)));
        Assert.Equal(HttpStatusCode.Forbidden, negada.Estado);
        Assert.Equal("core.permiso.denegado", CodigoDeError(negada));
        await NadaEscritoAsync(c);

        // AC-06, en la propia organización: los mismos identificadores con otros datos.
        Assert.Equal(HttpStatusCode.Created, (await a.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(buena))).Estado);
        var cambiada = await a.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(Ficha(razonSocial: "Otra razón ficticia")));
        Assert.Equal("core.adopcion.identificador_en_uso", CodigoDeError(cambiada));
        Assert.Equal(1L, await FilasAsync(c, "core_empresa", $"id = UUID_TO_BIN('{Empresa}') AND razon_social = 'Refacciones Ficticias Ñandú' AND version = 1"));
    }

    /// <summary>Licencia sin cupo de sucursales, con el código literal del contrato (L4).</summary>
    private sealed class SinCupoDeSucursales : ILicencias
    {
        public List<(string Codigo, Guid OrganizacionId)> Consultas { get; } = [];

        public Task<Resultado> PuedeAgregarAsync(string codigo, LugarDelAlta lugar, bool repone, CancellationToken cancelacion)
        {
            Consultas.Add((codigo, lugar.OrganizacionId));
            return Task.FromResult(codigo == "sucursales" ? Resultado.Fallo(new ErrorRegla("core.licencia.tope_alcanzado", "Tope de prueba.")) : Resultado.Correcto());
        }

        public Task<Resultado> ModuloContratadoAsync(string modulo, LugarDelAlta lugar, CancellationToken cancelacion) => Task.FromResult(Resultado.Correcto());
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_727c_01_con_el_tope_de_sucursales_lleno_no_se_adopta_y_no_queda_nada()
    {
        await using var c = await CentralAsync();
        var (_, usuario) = await CuentaAsync(c, Organizacion, "dueno@ficticia.invalid");
        var licencia = new SinCupoDeSucursales();
        await using var alcance = c.Servicios.CreateAsyncScope();
        var caso = ActivatorUtilities.CreateInstance<AdoptarSucursal>(alcance.ServiceProvider, licencia);

        var resultado = await caso.EjecutarAsync(Organizacion, JsonElement.Parse(Ficha().Escribir()), new(usuario, null), CancellationToken.None);

        Assert.False(resultado.EsCorrecto);
        Assert.Equal("core.licencia.tope_alcanzado", resultado.Error!.Codigo);
        Assert.Equal(("sucursales", Organizacion), Assert.Single(licencia.Consultas));
        await NadaEscritoAsync(c);
        Assert.Equal(1L, await FilasAsync(c, "core_organizacion", $"id = UUID_TO_BIN('{Organizacion}') AND empresa_duena_id IS NULL"));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_727c_09_solo_lectura_hasta_aceptar_la_linea_base_no_basta_con_enlazar()
    {
        await using var c = await CentralAsync();
        var (a, _) = await CuentaAsync(c, Organizacion, "dueno@ficticia.invalid");
        Assert.Equal(HttpStatusCode.Created, (await a.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(Ficha()))).Estado);
        var empresa = new { razonSocial = "Cambio ficticio", identificadorFiscal = "FIC010101AAA", moneda = "MXN", zonaHoraria = "America/Mexico_City", preciosConImpuesto = true, version = 1 };
        var sucursal = new { nombre = "Cambio ficticio", version = 1 };
        var otra = new { empresaId = Empresa, codigo = "S2", nombre = "Sucursal Dos" };

        async Task SoloLecturaAsync(string momento)
        {
            foreach (var r in new[]
            {
                await a.EnviarAsync("PUT", $"/empresas/{Empresa}", empresa),
                await a.EnviarAsync("PUT", $"/sucursales/{Sucursal}", sucursal),
                await a.EnviarAsync("POST", "/sucursales", otra),
            })
            {
                Assert.True(r.Estado == HttpStatusCode.Conflict, $"{momento}: {(int)r.Estado} {r.Cuerpo}");
                Assert.Equal(Pendiente, CodigoDeError(r));
            }

            Assert.True(Elemento((await a.EnviarAsync("GET", "/empresas")).Cuerpo, Empresa).GetProperty("lineaBasePendiente").GetBoolean(), momento);
            Assert.True(Elemento((await a.EnviarAsync("GET", "/sucursales")).Cuerpo, Sucursal).GetProperty("lineaBasePendiente").GetBoolean(), momento);
        }

        await SoloLecturaAsync("recién adoptada");

        // Otra empresa de la organización no queda cerrada.
        var segunda = await a.EnviarAsync("POST", "/empresas", new { razonSocial = "Segunda Ficticia", identificadorFiscal = "FIC020202BBB", moneda = "MXN", zonaHoraria = "UTC", preciosConImpuesto = true });
        Assert.Equal(HttpStatusCode.Created, segunda.Estado);
        Assert.False(Elemento((await a.EnviarAsync("GET", "/empresas")).Cuerpo, segunda.Cuerpo.GetProperty("id").GetGuid()).GetProperty("lineaBasePendiente").GetBoolean());

        var codigo = await a.EnviarAsync("POST", $"/sucursales/{Sucursal}/codigo-enlace", new { modo = "adoptar" });
        Assert.Equal(HttpStatusCode.OK, codigo.Estado);
        using var servidor = new ServidorDePrueba();
        var alta = await c.AltaAsync(codigo.Cuerpo.GetProperty("codigo").GetString(), servidor.ClavePublica);
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        await SoloLecturaAsync("enlazada y sin línea base");

        _ = await c.EjecutarSqlAsync(
            "INSERT INTO syn_linea_base (id, organizacion_id, empresa_id, sucursal_id, epoca, corte, partes, totales, estado, creado_en, actualizado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), UUID_TO_BIN('{Organizacion}'), UUID_TO_BIN('{Empresa}'), UUID_TO_BIN('{Sucursal}'), 1, 0, 1, '{{}}', 'abierta', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");
        await SoloLecturaAsync("línea base abierta");

        _ = await c.EjecutarSqlAsync($"UPDATE syn_linea_base SET estado = 'aceptada', cerrada_en = UTC_TIMESTAMP(3) WHERE sucursal_id = UUID_TO_BIN('{Sucursal}')");
        Assert.False(Elemento((await a.EnviarAsync("GET", "/empresas")).Cuerpo, Empresa).GetProperty("lineaBasePendiente").GetBoolean());
        Assert.False(Elemento((await a.EnviarAsync("GET", "/sucursales")).Cuerpo, Sucursal).GetProperty("lineaBasePendiente").GetBoolean());
        Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("PUT", $"/empresas/{Empresa}", empresa)).Estado);
        Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("PUT", $"/sucursales/{Sucursal}", sucursal)).Estado);
        Assert.Equal(HttpStatusCode.Created, (await a.EnviarAsync("POST", "/sucursales", otra)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_727c_11_sin_linea_base_la_adoptada_no_admite_un_codigo_nueva_y_si_uno_adoptar()
    {
        await using var c = await CentralAsync();
        var (a, _) = await CuentaAsync(c, Organizacion, "dueno@ficticia.invalid");
        Assert.Equal(HttpStatusCode.Created, (await a.EnviarAsync("POST", "/sucursales/adoptar", Cuerpo(Ficha()))).Estado);

        var nueva = await a.EnviarAsync("POST", $"/sucursales/{Sucursal}/codigo-enlace", new { modo = "nueva" });
        Assert.Equal(Pendiente, CodigoDeError(nueva));
        Assert.Equal(0L, await FilasAsync(c, "syn_codigo_enlace"));
        Assert.Equal(0L, await FilasAsync(c, "syn_sucursal_enlace"));
        Assert.Equal(HttpStatusCode.Conflict, nueva.Estado);

        Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("POST", $"/sucursales/{Sucursal}/codigo-enlace", new { modo = "adoptar" })).Estado);
        Assert.Equal(1L, await FilasAsync(c, "syn_codigo_enlace", "modo = 'adoptar'"));
    }
}
