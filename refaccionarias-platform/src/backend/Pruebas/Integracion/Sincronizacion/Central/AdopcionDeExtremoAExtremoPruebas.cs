using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Anfitrion.Central;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Inventarios.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Ventas;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-727c, parte c2 (SPEC-SYN-002 §8.6; SC-041): adoptar de extremo a extremo con los módulos reales. La sucursal nace con <c>migrar</c> y <c>primera-configuracion</c>
/// (identificadores al azar), vende con VEN e INV, emite su ficha, el central crea la organización con <c>invitar-administrador --ficha</c>, su administrador la adopta en el
/// portal, genera el código, y la sucursal se enlaza y sube su línea base. Todos los datos son ficticios; literales propios (L4).
/// </summary>
public sealed class AdopcionDeExtremoAExtremoPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string ContrasenaDeMostrador = "contrasena-ficticia-123";
    private const string Correo = "dueno@adopcion.invalid";
    private const string RazonNueva = "Refacciones Ficticias Renombradas";

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    /// <summary>La sucursal real (sus comandos y su servidor) frente a un central en proceso.</summary>
    private sealed class Mundo : IAsyncDisposable
    {
        private readonly DirectoryInfo _carpeta;
        private FabricaAnfitrion? _fabrica;
        private HttpClient? _cliente;

        private Mundo(EscenarioCentral central, DirectoryInfo carpeta, string cadena, Dictionary<string, string?> llaves, string publica, string migraciones)
        {
            Central = central;
            _carpeta = carpeta;
            Cadena = cadena;
            Llaves = llaves;
            ClavePublicaDeFirma = publica;
            Migraciones = migraciones;
        }

        public EscenarioCentral Central { get; }

        public string Cadena { get; }

        public Dictionary<string, string?> Llaves { get; }

        private string ClavePublicaDeFirma { get; }

        private string Migraciones { get; }

        private string ArchivoDelEnlace => Path.Combine(_carpeta.FullName, "enlace.key");

        private string Terminal { get; } = "terminal-" + Convert.ToHexString(RandomNumberGenerator.GetBytes(24));

        public Guid Organizacion { get; private set; }

        public Guid Empresa { get; private set; }

        public Guid Sucursal { get; private set; }

        public IServiceProvider Servicios => _fabrica!.Services;

        public static async Task<Mundo> CrearAsync(MySqlDesechable mysql, string migraciones)
        {
            var carpeta = Directory.CreateTempSubdirectory("it727c-");
            using var clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var firma = Path.Combine(carpeta.FullName, "firma.pem");
            await File.WriteAllTextAsync(firma, clave.ExportPkcs8PrivateKeyPem());
            var llaves = new Dictionary<string, string?>
            {
                ["Plataforma:Portal:LlaveDeSecretos"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["Plataforma:Portal:ClaveAdicional"] = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32)),
                ["Plataforma:Portal:IteracionesContrasena"] = "1000",
            };
            var central = await EscenarioCentral.CrearAsync(
                mysql, migraciones, ajustes: new Dictionary<string, string?>(llaves) { ["Plataforma:Sincronizacion:Versiones:ArchivoDeClaveDeFirma"] = firma });
            var mundo = new Mundo(central, carpeta, await mysql.CrearBaseVaciaAsync(), llaves, Convert.ToBase64String(clave.ExportSubjectPublicKeyInfo()), migraciones);
            await mundo.InstalarAsync();
            return mundo;
        }

        private async Task InstalarAsync()
        {
            var migrar = await ComandoAsync("migrar");
            Assert.True(migrar.Salida == 0, migrar.Errores);
            var configurar = await ComandoAsync(
                "primera-configuracion", "--organizacion", "Organización Ficticia Adoptada", "--empresa", "Refacciones Ficticias Ñandú", "--rfc", "RFA010101AAA",
                "--sucursal-codigo", "MTZ", "--sucursal-nombre", "Matriz Ficticia", "--zona", "America/Mexico_City", "--admin-nombre-acceso", "admin", "--admin-nombre", "Administradora Ficticia");
            Assert.True(configurar.Salida == 0, configurar.Errores + configurar.Texto);
            Organizacion = await IdAsync("SELECT BIN_TO_UUID(id) FROM core_organizacion");
            Empresa = await IdAsync("SELECT BIN_TO_UUID(id) FROM core_empresa");
            Sucursal = await IdAsync("SELECT BIN_TO_UUID(id) FROM core_sucursal");

            // El servidor de la sucursal, con su terminal; mismo reloj que el central.
            _fabrica = new FabricaAnfitrion()
                .ConConfiguracion(new Dictionary<string, string?>(Ajustes())
                {
                    ["Plataforma:Migraciones:EjecutarAlArrancar"] = "true",
                    ["Plataforma:Sesion:LongitudMinimaContrasena"] = "6",
                    ["Plataforma:Sesion:LongitudMaximaContrasena"] = "200",
                    ["Plataforma:Sesion:VidaAccesoMinutos"] = "200000",
                    ["Plataforma:Sesion:VidaRenovacionMinutos"] = "300000",
                    ["Plataforma:Dispositivo:Desarrollo:Token"] = Terminal,
                    ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = Sucursal.ToString(),
                    ["Plataforma:Dispositivo:Desarrollo:DispositivoId"] = Guid.CreateVersion7().ToString(),
                    ["Plataforma:Sincronizacion:Versiones:ClavePublicaDeFirma"] = ClavePublicaDeFirma,
                })
                .ConServicios(ServiciosDeSucursal);
            _cliente = _fabrica.CreateClient();
        }

        private Dictionary<string, string?> Ajustes() => new()
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = Cadena,
            ["Plataforma:Migraciones:Ruta"] = Migraciones,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Sesion:IteracionesContrasena"] = "1000",
            ["Plataforma:Sincronizacion:ArchivoDeClaveDelEnlace"] = ArchivoDelEnlace,
            ["Plataforma:Sincronizacion:Enlace:EnvioAutomatico"] = "false",
            ["Plataforma:Sincronizacion:LineaBase:ConciliacionAutomatica"] = "false",
        };

        private void ServiciosDeSucursal(IServiceCollection servicios)
        {
            Central.ServiciosDeSucursal()(servicios);
            servicios.AddSingleton<IReloj>(Central.Reloj);
        }

        /// <summary>Un comando del servidor de la sucursal, por su punto de entrada real.</summary>
        public async Task<(int Salida, string Texto, string Errores)> ComandoAsync(params string[] args)
        {
            using var salida = new StringWriter();
            using var errores = new StringWriter();
            var codigo = await ComandosDelServidor.EjecutarAsync(args, salida, errores, constructor =>
            {
                constructor.Configuration.AddInMemoryCollection(Ajustes());
                ServiciosDeSucursal(constructor.Services);
            });
            return (codigo, salida.ToString(), errores.ToString());
        }

        public async Task<T> EnAlcanceAsync<T>(Func<IServiceProvider, Task<T>> trabajo)
        {
            await using var alcance = Servicios.CreateAsyncScope();
            return await trabajo(alcance.ServiceProvider);
        }

        public async Task<JsonElement> PeticionAsync(HttpMethod metodo, string ruta, string token, object cuerpo, HttpStatusCode esperado)
        {
            using var peticion = new HttpRequestMessage(metodo, ruta) { Content = JsonContent.Create(cuerpo, options: new JsonSerializerOptions(JsonSerializerDefaults.Web)) };
            peticion.Headers.Add("X-Dispositivo", Terminal);
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            using var respuesta = await _cliente!.SendAsync(peticion);
            var texto = await respuesta.Content.ReadAsStringAsync();
            Assert.True(respuesta.StatusCode == esperado, $"{metodo} {ruta}: {(int)respuesta.StatusCode} {texto}");
            return JsonElement.Parse(texto);
        }

        /// <summary>Un usuario de mostrador con los permisos de VEN, INV y CAT, con sesión en la terminal de la sucursal.</summary>
        public async Task<string> VendedorAsync()
        {
            var origen = OrigenDelCambio.Anonimo;
            var permisos = EscenarioVentas.Todos;
            var usuario = await EnAlcanceAsync(s => s.GetRequiredService<CrearUsuario>().EjecutarAsync(
                Organizacion, Empresa, "mostrador", "Persona Ficticia", ContrasenaDeMostrador, origen, CancellationToken.None));
            Assert.True(usuario.EsCorrecto, usuario.Error?.Codigo);
            var rol = await EnAlcanceAsync(s => s.GetRequiredService<CrearRol>().EjecutarAsync(
                Organizacion, Empresa, new DatosDeRol("Mostrador ficticio", [.. permisos.Select(p => new ConcesionSolicitada(p, null))]), SolicitanteDePrueba.Con(permisos), origen, CancellationToken.None));
            Assert.True(rol.EsCorrecto, rol.Error?.Codigo);
            var asignada = await EnAlcanceAsync(s => s.GetRequiredService<AsignarRol>().EjecutarAsync(
                Organizacion, Empresa, usuario.Valor.Id, rol.Valor.Id, TipoDeAlcance.Empresa, Empresa, SolicitanteDePrueba.Con(permisos), origen, CancellationToken.None));
            Assert.True(asignada.EsCorrecto, asignada.Error?.Codigo);
            await EjecutarAsync($"UPDATE core_usuario SET debe_cambiar_contrasena = 0, contrasena_temporal_vence_en = NULL WHERE id = {Bin(usuario.Valor.Id)}");
            var inicio = await EnAlcanceAsync(s => s.GetRequiredService<IniciarSesion>().EjecutarAsync(new ComandoDeInicio("mostrador", ContrasenaDeMostrador, Terminal), CancellationToken.None));
            Assert.Equal(RechazoDeInicio.Ninguno, inicio.Valor.Rechazo);
            return inicio.Valor.Sesion!.Tokens.TokenAcceso;
        }

        /// <summary>Como una petición del usuario del token: su sesión y una operación con su transacción.</summary>
        public Task<T> ComoAsync<T>(string token, Func<IServiceProvider, Task<T>> trabajo)
            where T : Resultado =>
            EnAlcanceAsync(async s =>
            {
                var sesion = await s.GetRequiredService<ValidarSesion>().EjecutarAsync(token, CancellationToken.None);
                Assert.True(sesion.EsCorrecto, sesion.Error?.Mensaje);
                return await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(_ => trabajo(s), CancellationToken.None);
            });

        public Task<object?> EscalarAsync(string sql) => EscalarEnAsync(Cadena, sql);

        public async Task<long> NumeroAsync(string sql) => Convert.ToInt64(await EscalarAsync(sql), CultureInfo.InvariantCulture);

        public async Task<long> EnCentralAsync(string sql) => Convert.ToInt64(await Central.EscalarAsync(sql), CultureInfo.InvariantCulture);

        public async Task EjecutarAsync(string sql) => _ = await EscalarAsync(sql);

        private async Task<Guid> IdAsync(string sql) => Guid.Parse((string)(await EscalarAsync(sql))!);

        public static async Task<object?> EscalarEnAsync(string cadena, string sql)
        {
            await using var conexion = new MySqlConnection(cadena);
            await conexion.OpenAsync();
            await using var comando = new MySqlCommand(sql, conexion);
            return await comando.ExecuteScalarAsync();
        }

        public async ValueTask DisposeAsync()
        {
            _cliente?.Dispose();
            if (_fabrica is not null)
            {
                await _fabrica.DisposeAsync();
            }

            await Central.DisposeAsync();
            _carpeta.Delete(recursive: true);
        }
    }

    /// <summary>Lo que la sucursal ya operaba: un producto con precio, 10 piezas de entrada y dos ventas. Devuelve con qué vender otra.</summary>
    private static async Task<Func<Task<Guid>>> OperarAsync(Mundo m)
    {
        var token = await m.VendedorAsync();
        async Task<string> CrearAsync(string ruta, object cuerpo) => (await m.PeticionAsync(HttpMethod.Post, ruta, token, cuerpo, HttpStatusCode.Created)).GetProperty("id").GetString()!;
        var almacen = await CrearAsync("/api/v1/inv/almacenes", new { clave = "PRINCIPAL", nombre = "Almacén ficticio", tipo = "vendible" });
        var unidad = await CrearAsync("/api/v1/cat/unidades", new { clave = "PZA", nombre = "Pieza ficticia" });
        var iva = await CrearAsync("/api/v1/cat/impuestos", new { clave = "IVA16", nombre = "IVA 16 %", tasa = 16m });
        var lista = await CrearAsync("/api/v1/cat/listas-precio", new { clave = "MOSTRADOR", nombre = "Lista ficticia", impuestoIncluido = true });
        _ = await m.PeticionAsync(HttpMethod.Put, "/api/v1/core/parametros/ven.almacen_venta", token, new { nivel = "sucursal", valor = almacen }, HttpStatusCode.OK);
        _ = await m.PeticionAsync(HttpMethod.Put, "/api/v1/core/parametros/ven.lista_precio_por_omision", token, new { nivel = "empresa", valor = lista }, HttpStatusCode.OK);
        var producto = await CrearAsync("/api/v1/cat/conceptos", new { tipo = "producto", codigo = "ADP-1", nombre = "Artículo ficticio", unidadMedidaId = unidad, impuestoIds = new[] { iva } });
        _ = await m.PeticionAsync(HttpMethod.Post, "/api/v1/cat/precios", token, new { conceptoId = producto, listaPrecioId = lista, importe = 241.63m }, HttpStatusCode.Created);
        var entrada = await m.ComoAsync(token, s => s.GetRequiredService<IMovimientosPorDocumento>().RegistrarEntradasAsync(
            [new EntradaDeInventario(new OrigenDocumento("com.recepcion_linea", Guid.NewGuid(), Guid.NewGuid()), "entrada_compra", Guid.Parse(producto), Guid.Parse(almacen), 10m, 87.13m)],
            CancellationToken.None));
        Assert.True(entrada.EsCorrecto, entrada.Error?.Codigo);

        async Task<Guid> VenderAsync()
        {
            var lineas = new[] { new { lineaId = Guid.CreateVersion7().ToString(), conceptoId = producto, cantidad = 1m } };
            var calculo = await m.PeticionAsync(HttpMethod.Post, "/api/v1/ven/precios/calcular", token, new { lineas }, HttpStatusCode.OK);
            var documentoId = Guid.CreateVersion7();
            _ = await m.PeticionAsync(
                HttpMethod.Post, "/api/v1/ven/documentos", token,
                new { documentoId = documentoId.ToString(), lineas, totalEsperado = calculo.GetProperty("totales").GetProperty("total").GetDecimal(), aCredito = false }, HttpStatusCode.Created);
            return documentoId;
        }

        _ = await VenderAsync();
        _ = await VenderAsync();
        return VenderAsync;
    }

    /// <summary>El administrador de la organización acepta la invitación que emitió el comando y entra al portal.</summary>
    private static async Task<NavegadorDePortal> EntrarAlPortalAsync(EscenarioCentral c, string codigo)
    {
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.True(aceptada.Estado == HttpStatusCode.Created, aceptada.Cuerpo.ToString());
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var navegador = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await navegador.EnviarAsync("POST", "/sesiones", new { correo = Correo, contrasena = Contrasena })).Estado);
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        Assert.Equal(HttpStatusCode.OK, (await navegador.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return navegador;
    }

    private static async Task<List<string>> SeriesAsync(string cadena, string filtro)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        await using var comando = new MySqlCommand(
            "SELECT CONCAT_WS('|', BIN_TO_UUID(id), BIN_TO_UUID(sucursal_id), tipo_documento, prefijo, siguiente) FROM core_serie_folio WHERE " + filtro + " ORDER BY tipo_documento, id", conexion);
        await using var lector = await comando.ExecuteReaderAsync();
        var filas = new List<string>();
        while (await lector.ReadAsync())
        {
            filas.Add(lector.GetString(0));
        }

        return filas;
    }

    [Fact(Timeout = 600_000)]
    public async Task AC_727c_01_02_03_10_la_sucursal_que_ya_opera_queda_en_el_central_con_sus_identificadores_y_series_y_sigue_vendiendo()
    {
        await using var m = await Mundo.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var vender = await OperarAsync(m);
        var c = m.Central;

        // Sin adoptar, el central no reconoce a esta sucursal: el mensaje remite a la ficha.
        var sinAdoptar = await m.ComandoAsync("enlazar-central", "--url", EscenarioCentral.Url, "--codigo", (await c.CodigoAsync(EscenarioDeSesion.SucursalId)).Codigo);
        Assert.Equal(1, sinAdoptar.Salida);
        Assert.Contains("syn.enlace.identidad_no_coincide", sinAdoptar.Errores, StringComparison.Ordinal);
        Assert.Contains("ficha-de-adopcion", sinAdoptar.Errores, StringComparison.Ordinal);
        Assert.Contains("docs/guias/prueba-central-sucursal.md", sinAdoptar.Errores, StringComparison.Ordinal);

        // 1. La sucursal emite su ficha.
        var ficha = await m.ComandoAsync("ficha-de-adopcion");
        Assert.True(ficha.Salida == 0, ficha.Errores);
        var texto = ficha.Texto.Trim();
        Assert.DoesNotContain('\n', texto);
        Assert.True(FichaDeAdopcion.TryLeer(texto, out var leida), texto);
        Assert.Equal((m.Organizacion, m.Empresa, m.Sucursal), (leida!.Organizacion.Id, leida.Empresa.Id, leida.Sucursal.Id));

        // AC-10: la razón social cambia en la sucursal entre la ficha y el enlace.
        await m.EjecutarAsync($"UPDATE core_empresa SET razon_social = '{RazonNueva}', version = version + 1 WHERE id = {Bin(m.Empresa)}");

        // 3. El central crea la organización con el identificador de la ficha e invita a su administrador.
        using var salida = new StringWriter();
        using var errores = new StringWriter();
        var invitar = await ComandosDelCentral.EjecutarAsync(
            ["invitar-administrador", "--correo", Correo, "--ficha", "-"], new StringReader(ficha.Texto), salida, errores, b =>
            {
                b.Configuration["Plataforma:BaseDatos:CadenaConexion"] = c.Cadena;
                b.Configuration["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto;
                foreach (var (clave, valor) in m.Llaves)
                {
                    b.Configuration[clave] = valor;
                }

                b.Services.AddSingleton<IReloj>(c.Reloj);
            });
        Assert.True(invitar == ComandosDelCentral.Correcto, errores.ToString());
        var codigoDeInvitacion = Regex.Match(salida.ToString(), @"se muestra una vez\): (\S+)").Groups[1].Value;

        // 4 y 5. El administrador adopta en el portal y genera el código.
        var portal = await EntrarAlPortalAsync(c, codigoDeInvitacion);
        var adoptada = await portal.EnviarAsync("POST", "/sucursales/adoptar", new { ficha = JsonElement.Parse(texto) });
        Assert.True(adoptada.Estado == HttpStatusCode.Created, adoptada.Cuerpo.ToString());
        var codigo = await portal.EnviarAsync("POST", $"/sucursales/{m.Sucursal}/codigo-enlace", new { modo = "adoptar" });
        Assert.True(codigo.Estado == HttpStatusCode.OK, codigo.Cuerpo.ToString());

        var enlazar = await m.ComandoAsync("enlazar-central", "--url", EscenarioCentral.Url, "--codigo", codigo.Cuerpo.GetProperty("codigo").GetString()!);
        Assert.True(enlazar.Salida == 0, enlazar.Errores);
        var subir = await m.ComandoAsync("subir-linea-base");
        Assert.True(subir.Salida == 0, subir.Errores + subir.Texto);
        Assert.Contains("aceptada", subir.Texto, StringComparison.Ordinal);

        // AC-01: los tres identificadores del central son los de la sucursal; la historia llegó.
        Assert.Equal(1, await m.EnCentralAsync($"SELECT COUNT(*) FROM core_organizacion WHERE id = {Bin(m.Organizacion)}"));
        Assert.Equal(1, await m.EnCentralAsync($"SELECT COUNT(*) FROM core_empresa WHERE id = {Bin(m.Empresa)} AND organizacion_id = {Bin(m.Organizacion)}"));
        Assert.Equal(1, await m.EnCentralAsync($"SELECT COUNT(*) FROM core_empresa WHERE organizacion_id = {Bin(m.Organizacion)}"));
        Assert.Equal(1, await m.EnCentralAsync($"SELECT COUNT(*) FROM core_sucursal WHERE id = {Bin(m.Sucursal)} AND empresa_id = {Bin(m.Empresa)}"));
        Assert.Equal(1, await m.EnCentralAsync($"SELECT COUNT(*) FROM core_sucursal WHERE empresa_id = {Bin(m.Empresa)}"));
        Assert.Equal(2, await m.EnCentralAsync($"SELECT COUNT(*) FROM ven_documento WHERE sucursal_id = {Bin(m.Sucursal)}"));
        Assert.Equal(3, await m.EnCentralAsync($"SELECT COUNT(*) FROM inv_movimiento WHERE sucursal_id = {Bin(m.Sucursal)}"));
        Assert.Equal(1, await m.NumeroAsync("SELECT COUNT(*) FROM syn_linea_base WHERE estado = 'aceptada'"));

        // AC-02: las series del central son las de la sucursal (identificador, prefijo y siguiente), sin otras.
        var deLaSucursal = await SeriesAsync(m.Cadena, $"sucursal_id = {Bin(m.Sucursal)}");
        Assert.Contains(deLaSucursal, s => s.Contains("|ven.documento|", StringComparison.Ordinal) && s.EndsWith("|3", StringComparison.Ordinal));
        Assert.Equal(deLaSucursal, await SeriesAsync(c.Cadena, $"empresa_id = {Bin(m.Empresa)}"));

        // AC-10: vale el dato de la sucursal.
        Assert.Equal(RazonNueva, await c.EscalarAsync($"SELECT razon_social FROM core_empresa WHERE id = {Bin(m.Empresa)}"));

        // AC-03: una venta nueva se aplica una sola vez en el central.
        var nueva = await vender();
        Assert.Equal(VueltaDelEnlace.Enviada, await m.EnAlcanceAsync(s => s.GetRequiredService<EnviarAlCentral>().EjecutarAsync(CancellationToken.None)));
        _ = await c.AplicarAsync(m.Sucursal);
        _ = await c.AplicarAsync(m.Sucursal);
        Assert.Equal(0, await m.EnCentralAsync($"SELECT COUNT(*) FROM syn_bandeja_entrada WHERE sucursal_id = {Bin(m.Sucursal)} AND estado <> 'aplicado'"));
        Assert.Equal(1, await m.EnCentralAsync($"SELECT COUNT(*) FROM ven_documento WHERE id = {Bin(nueva)}"));
        Assert.Equal(3, await m.EnCentralAsync($"SELECT COUNT(*) FROM ven_documento WHERE sucursal_id = {Bin(m.Sucursal)}"));
        Assert.Equal(4, await m.EnCentralAsync($"SELECT COUNT(*) FROM inv_movimiento WHERE sucursal_id = {Bin(m.Sucursal)}"));

        // AC-03: la versión publicada en el portal se activa en la sucursal y pasa la propiedad al central.
        var borrador = await portal.EnviarAsync("GET", $"/versiones/borrador/diferencias?ambito=empresa&empresaId={m.Empresa}");
        Assert.True(borrador.Estado == HttpStatusCode.OK, borrador.Cuerpo.ToString());
        var publicada = await portal.EnviarAsync(
            "POST", $"/versiones?empresaId={m.Empresa}", new { ambito = "empresa", nota = "Versión ficticia", huellaDelBorrador = borrador.Cuerpo.GetProperty("huellaDelBorrador").GetString() });
        Assert.True(publicada.Estado == HttpStatusCode.Created, publicada.Cuerpo.ToString());
        Assert.Equal(VueltaDelEnlace.Enviada, await m.EnAlcanceAsync(s => s.GetRequiredService<EnviarLatido>().EjecutarAsync(CancellationToken.None)));
        Assert.Equal(VueltaDeVersiones.Activada, await m.EnAlcanceAsync(s => s.GetRequiredService<BajarVersiones>().EjecutarAsync(CancellationToken.None)));
        Assert.Equal(1, await m.NumeroAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND propiedad_central_en IS NOT NULL"));
    }
}
