using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.Configuration;
using MySqlConnector;
using Plataforma.Anfitrion.Sucursal.Comandos;
using Plataforma.Pruebas.Integracion.Base;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Transversales;

/// <summary>
/// IT-051, criterio 1: una instalación real, sin sembrar nada a mano. Parte de <c>migrar</c> y <c>primera-configuracion</c>; el administrador
/// deja lista la tienda por la API (producto, precio, existencia, caja, parámetros); un cajero con el rol «Cajero» de origen (IT-053) y solo los permisos de
/// su oficio abre turno, vende, cobra y corta. Datos ficticios.
/// </summary>
public sealed class InstalacionDesdeCeroPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly JsonSerializerOptions Web = new(JsonSerializerDefaults.Web);
    private const string Terminal = "terminal-de-la-prueba-it051-0123456789abcdef";
    private const string Clave = "Zq7!mK4x";

    private sealed record Respuesta(HttpStatusCode Estado, string Texto)
    {
        public JsonElement Json => JsonElement.Parse(Texto);

        public string Id(string propiedad = "id") => Json.GetProperty(propiedad).GetString()!;
    }

    private static Action<WebApplicationBuilder> Entorno(string cadena) => constructor =>
    {
        constructor.Environment.EnvironmentName = "Production";
        constructor.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Sesion:IteracionesContrasena"] = "1000",
        });
    };

    private static async Task<string> ComandoAsync(string cadena, params string[] args)
    {
        var salida = new StringWriter();
        var errores = new StringWriter();
        var codigo = await ComandosDelServidor.EjecutarAsync(args, salida, errores, Entorno(cadena));
        Assert.True(codigo == 0, errores.ToString() + salida);
        return salida.ToString();
    }

    private static async Task<string> EscalarAsync(string cadena, string sql)
    {
        await using var conexion = new MySqlConnection(cadena);
        await conexion.OpenAsync();
        return Convert.ToString(await new MySqlCommand(sql, conexion).ExecuteScalarAsync(), System.Globalization.CultureInfo.InvariantCulture)!;
    }

    private static async Task<Respuesta> EnviarAsync(HttpClient cliente, HttpMethod metodo, string ruta, string? token, object? cuerpo = null)
    {
        using var peticion = new HttpRequestMessage(metodo, ruta);
        peticion.Headers.Add("X-Dispositivo", Terminal);
        if (cuerpo is not null)
        {
            peticion.Content = JsonContent.Create(cuerpo, options: Web);
        }

        if (metodo != HttpMethod.Get)
        {
            peticion.Headers.Add("Idempotency-Key", Guid.CreateVersion7().ToString());
        }

        if (token is not null)
        {
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        }

        var r = await cliente.SendAsync(peticion);
        return new Respuesta(r.StatusCode, await r.Content.ReadAsStringAsync());
    }

    /// <summary>Un rol de origen no se asigna: se copia a la empresa (DEC-080) y se asigna la copia (IT-053). Devuelve el alta del usuario.</summary>
    private static async Task<Respuesta> UsuarioConRolDeOrigenAsync(HttpClient c, string cadena, string admin, string sucursal, string rol, string acceso)
    {
        var semilla = await EscalarAsync(cadena, $"SELECT BIN_TO_UUID(id) FROM core_rol WHERE es_semilla = 1 AND nombre = '{rol}'");
        var copia = await EnviarAsync(c, HttpMethod.Post, $"/api/v1/core/roles/{semilla}/copiar", admin, new { nombre = rol });
        Assert.True(copia.Estado == HttpStatusCode.Created, copia.Texto);
        var alta = await EnviarAsync(c, HttpMethod.Post, "/api/v1/core/usuarios", admin, new { nombreAcceso = acceso, nombre = acceso + " ficticio" });
        Assert.True(alta.Estado == HttpStatusCode.Created, alta.Texto);
        var asignacion = await EnviarAsync(c, HttpMethod.Post, $"/api/v1/core/usuarios/{alta.Id()}/asignaciones", admin, new { rolId = copia.Id(), tipoAlcance = "sucursal", alcanceId = sucursal });
        Assert.True(asignacion.Estado == HttpStatusCode.Created, asignacion.Texto);
        return alta;
    }

    /// <summary>Entra con la contraseña temporal, la cambia como lo exige el producto y vuelve a entrar.</summary>
    private static async Task<string> EntrarAsync(HttpClient c, string usuario, string temporal)
    {
        var inicio = await EnviarAsync(c, HttpMethod.Post, "/api/v1/core/sesiones", null, new { nombreAcceso = usuario, contrasena = temporal });
        Assert.True(inicio.Estado == HttpStatusCode.OK, inicio.Texto);
        var token = inicio.Json.GetProperty("tokens").GetProperty("tokenAcceso").GetString()!;
        var cambio = await EnviarAsync(c, HttpMethod.Post, "/api/v1/core/sesiones/contrasena", token, new { contrasenaActual = temporal, contrasenaNueva = Clave });
        Assert.True(cambio.Estado is HttpStatusCode.OK or HttpStatusCode.NoContent, cambio.Texto);
        var nueva = await EnviarAsync(c, HttpMethod.Post, "/api/v1/core/sesiones", null, new { nombreAcceso = usuario, contrasena = Clave });
        Assert.True(nueva.Estado == HttpStatusCode.OK, nueva.Texto);
        return nueva.Json.GetProperty("tokens").GetProperty("tokenAcceso").GetString()!;
    }

    private static async Task<string> CrearAsync(HttpClient c, string ruta, string token, object cuerpo)
    {
        var r = await EnviarAsync(c, HttpMethod.Post, ruta, token, cuerpo);
        Assert.True(r.Estado == HttpStatusCode.Created, ruta + " " + r.Texto);
        return r.Json.TryGetProperty("id", out var id) ? id.GetString()! : r.Texto;
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT051_1_con_una_instalacion_nueva_un_cajero_abre_turno_vende_cobra_y_corta_sin_nada_sembrado_a_mano()
    {
        var cadena = await MySql.CrearBaseVaciaAsync();
        _ = await ComandoAsync(cadena, "migrar");
        var texto = await ComandoAsync(
            cadena, ComandosDelServidor.PrimeraConfiguracion, "--organizacion", "Organización Ficticia", "--empresa", "Empresa Ficticia SA", "--rfc", "EFI010101AAA",
            "--sucursal-codigo", "S1", "--sucursal-nombre", "Sucursal Uno", "--zona", "America/Mexico_City", "--admin-nombre-acceso", "admin", "--admin-nombre", "Administradora Ficticia");
        var temporal = texto.Split('\n').Single(l => l.StartsWith("Contraseña temporal: ", StringComparison.Ordinal))["Contraseña temporal: ".Length..].Trim();
        var sucursal = await EscalarAsync(cadena, "SELECT BIN_TO_UUID(id) FROM core_sucursal WHERE codigo = 'S1'");
        var empresa = await EscalarAsync(cadena, "SELECT BIN_TO_UUID(id) FROM core_empresa");

        using var fabrica = new FabricaAnfitrion().ConConfiguracion(new Dictionary<string, string?>
        {
            ["Plataforma:BaseDatos:CadenaConexion"] = cadena,
            ["Plataforma:Migraciones:Ruta"] = RutaDeMigracionesDelProducto,
            ["Plataforma:Migraciones:EjecutarAlArrancar"] = "false",
            ["Plataforma:Sesion:IteracionesContrasena"] = "1000",
            ["Plataforma:Dispositivo:Desarrollo:Token"] = Terminal,
            ["Plataforma:Dispositivo:Desarrollo:SucursalId"] = sucursal,
            ["Plataforma:Dispositivo:Desarrollo:DispositivoId"] = Guid.CreateVersion7().ToString(),
        });
        using var c = fabrica.CreateClient();

        // El administrador deja lista la tienda por la API.
        var admin = await EntrarAsync(c, "admin", temporal);
        var unidad = await CrearAsync(c, "/api/v1/cat/unidades", admin, new { clave = "PZA", nombre = "Pieza" });
        var lista = await CrearAsync(c, "/api/v1/cat/listas-precio", admin, new { clave = "MOSTRADOR", nombre = "Lista de mostrador", impuestoIncluido = true });
        var almacen = await CrearAsync(c, "/api/v1/inv/almacenes", admin, new { clave = "PRINCIPAL", nombre = "Almacén principal", tipo = "vendible" });
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(c, HttpMethod.Put, "/api/v1/core/parametros/ven.almacen_venta", admin, new { nivel = "sucursal", valor = almacen })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(c, HttpMethod.Put, "/api/v1/core/parametros/ven.lista_precio_por_omision", admin, new { nivel = "empresa", valor = lista })).Estado);
        var producto = await CrearAsync(c, "/api/v1/cat/conceptos", admin, new { tipo = "producto", codigo = "ATO-1", nombre = "Artículo ficticio", unidadMedidaId = unidad, impuestoIds = Array.Empty<string>() });
        _ = await CrearAsync(c, "/api/v1/cat/precios", admin, new { conceptoId = producto, listaPrecioId = lista, importe = 100m });
        var lineas = new[] { new { conceptoId = producto, cantidad = 10m, costoUnitario = 40m } };
        var simulada = await EnviarAsync(c, HttpMethod.Post, "/api/v1/inv/aperturas", admin, new { almacenId = almacen, simular = true, lineas });
        Assert.True(simulada.Estado == HttpStatusCode.Created, simulada.Texto);
        _ = await CrearAsync(c, "/api/v1/inv/aperturas", admin, new { almacenId = almacen, simular = false, huella = simulada.Id("huella"), lineas });
        var caja = await CrearAsync(c, "/api/v1/pos/cajas", admin, new { clave = "C1", nombre = "Caja uno" });

        // El cajero trae su rol de origen (IT-053): el administrador solo crea el usuario y le asigna «Cajero»; nada más que configurar.
        // Un rol de origen no se asigna: se copia a la empresa (DEC-080) y la copia se asigna.
        var alta = await UsuarioConRolDeOrigenAsync(c, cadena, admin, sucursal, "Cajero", "cajero1");
        var vendedorAlta = await UsuarioConRolDeOrigenAsync(c, cadena, admin, sucursal, "Vendedor", "vendedor1");
        _ = empresa;

        // Lo que el administrador deja listo para los demás documentos: cliente con línea de crédito, proveedor y motivo de inventario (todo por la API).
        var cliente = await CrearAsync(c, "/api/v1/ter/terceros", admin, new { tipoPersona = "moral", nombre = "Cliente Ficticio", identificadorFiscal = "XAX010101000", roles = new[] { "cliente" }, confirmaDistinto = true });
        var linea = await EnviarAsync(c, HttpMethod.Put, $"/api/v1/fin/creditos/{cliente}", admin, new { limite = 1000m, diasPlazo = 30m });
        Assert.True(linea.Estado is HttpStatusCode.Created or HttpStatusCode.OK, linea.Texto);
        var proveedor = await CrearAsync(c, "/api/v1/ter/terceros", admin, new { tipoPersona = "moral", nombre = "Proveedor Ficticio", identificadorFiscal = "XAX010101001", roles = new[] { "proveedor" }, confirmaDistinto = true });
        var motivo = await CrearAsync(c, "/api/v1/core/catalogos/motivos", admin, new { clave = "MOT", descripcion = "Motivo ficticio", tipo = "inventario" });

        // El cajero.
        var cajero = await EntrarAsync(c, "cajero1", alta.Json.GetProperty("contrasenaTemporal").GetString()!);
        // DEC-159: el cajero elige al cliente.
        var clientes = await EnviarAsync(c, HttpMethod.Get, "/api/v1/ter/terceros", cajero);
        Assert.True(clientes.Estado == HttpStatusCode.OK, clientes.Texto);
        Assert.Contains(clientes.Json.GetProperty("datos").EnumerateArray(), x => x.GetProperty("id").GetString() == cliente);
        var formas = await EnviarAsync(c, HttpMethod.Get, "/api/v1/core/catalogos/formas-pago", cajero);
        Assert.True(formas.Estado == HttpStatusCode.OK, formas.Texto);
        // POS identifica la forma de pago por su clave (hasta 20 caracteres); la lista del catálogo es lo que la pantalla del cajero necesita para ofrecerlas.
        Assert.Contains(formas.Json.GetProperty("datos").EnumerateArray(), f => f.GetProperty("clave").GetString() == "efectivo");
        const string efectivo = "efectivo";

        var turno = await EnviarAsync(c, HttpMethod.Post, "/api/v1/pos/turnos", cajero, new { cajaId = caja, fondoInicial = 0m });
        Assert.True(turno.Estado == HttpStatusCode.Created, turno.Texto);
        var documento = Guid.CreateVersion7().ToString();
        var venta = await EnviarAsync(c, HttpMethod.Post, "/api/v1/pos/ventas", cajero, new
        {
            documentoId = documento,
            lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = producto, cantidad = 1m } },
            totalEsperado = 100m,
            aCredito = false,
            pagos = new[] { new { pagoId = Guid.CreateVersion7(), formaPagoId = efectivo, importe = 100m } },
        });
        Assert.True(venta.Estado == HttpStatusCode.Created, venta.Texto);
        Assert.Matches("^S1V-000001$", await EscalarAsync(cadena, "SELECT folio FROM ven_documento"));

        var aCredito = await EnviarAsync(c, HttpMethod.Post, "/api/v1/pos/ventas", cajero, new
        {
            documentoId = Guid.CreateVersion7().ToString(),
            clienteId = cliente,
            lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = producto, cantidad = 1m } },
            totalEsperado = 100m,
            aCredito = true,
        });
        Assert.True(aCredito.Estado == HttpStatusCode.Created, aCredito.Texto);
        var abono = await EnviarAsync(c, HttpMethod.Post, "/api/v1/pos/cobros", cajero, new
        {
            documentoTipo = "fin.abono",
            documentoId = Guid.CreateVersion7().ToString(),
            pagos = new[] { new { pagoId = Guid.CreateVersion7(), formaPagoId = efectivo, importe = 50m } },
            abono = new { terceroId = cliente },
        });
        Assert.True(abono.Estado is HttpStatusCode.Created or HttpStatusCode.OK, abono.Texto);

        var corte = await EnviarAsync(c, HttpMethod.Post, $"/api/v1/pos/turnos/{turno.Id()}/corte", cajero, new
        {
            corteId = Guid.CreateVersion7(),
            declarado = new[] { new { formaPagoId = efectivo, importe = 150m } },
            version = turno.Json.GetProperty("version").GetInt32(),
        });
        Assert.True(corte.Estado == HttpStatusCode.Created || corte.Estado == HttpStatusCode.OK, corte.Texto);


        // Los demás documentos que piden folio, por la API y sin preparar series: la instalación ya las dejó creadas.
        Assert.Equal(HttpStatusCode.OK, (await EnviarAsync(c, HttpMethod.Put, "/api/v1/core/parametros/ven.cotizacion_vigencia_dias", admin, new { nivel = "sucursal", valor = "30" })).Estado);
        var vendedor = await EntrarAsync(c, "vendedor1", vendedorAlta.Json.GetProperty("contrasenaTemporal").GetString()!);
        var cotizacion = await EnviarAsync(c, HttpMethod.Post, "/api/v1/ven/cotizaciones", vendedor, new
        {
            cotizacionId = Guid.CreateVersion7().ToString(),
            clienteId = cliente,
            lineas = new[] { new { lineaId = Guid.CreateVersion7(), conceptoId = producto, cantidad = 1m } },
            totalEsperado = 100m,
        });
        Assert.True(cotizacion.Estado == HttpStatusCode.Created, cotizacion.Texto);
        var compraId = Guid.CreateVersion7().ToString();
        var compraLinea = Guid.CreateVersion7().ToString();
        var compra = await EnviarAsync(c, HttpMethod.Post, "/api/v1/com/compras", admin, new
        {
            compraId,
            proveedorId = proveedor,
            documentoProveedor = "FAC-1",
            almacenId = almacen,
            lineas = new[] { new { lineaId = compraLinea, conceptoId = producto, cantidad = 5m, costoUnitario = 40m } },
        });
        Assert.True(compra.Estado == HttpStatusCode.Created, compra.Texto);
        var recepcion = await EnviarAsync(c, HttpMethod.Post, $"/api/v1/com/compras/{compraId}/recepciones", admin, new
        {
            recepcionId = Guid.CreateVersion7().ToString(),
            lineas = new[] { new { recepcionLineaId = Guid.CreateVersion7().ToString(), compraLineaId = compraLinea, cantidadRecibida = 5m, cantidadDanada = 0m } },
        });
        Assert.True(recepcion.Estado == HttpStatusCode.Created, recepcion.Texto);
        var ajuste = await EnviarAsync(c, HttpMethod.Post, "/api/v1/inv/ajustes", admin, new
        {
            clase = "ajuste",
            almacenId = almacen,
            motivoId = motivo,
            observaciones = "Prueba",
            lineas = new[] { new { conceptoId = producto, sentido = 1, cantidad = 1m, costoUnitario = 40m } },
        });
        Assert.True(ajuste.Estado == HttpStatusCode.Created, ajuste.Texto);

        Assert.Matches(@"^S1C-0*1$", await EscalarAsync(cadena, "SELECT folio FROM ven_cotizacion"));
        Assert.Matches(@"^S1A-0*1$", await EscalarAsync(cadena, "SELECT folio FROM fin_abono"));
        Assert.Matches(@"^S1O-0*1$", await EscalarAsync(cadena, "SELECT folio FROM com_compra"));
        Assert.Matches(@"^S1R-0*1$", await EscalarAsync(cadena, "SELECT folio FROM com_recepcion"));
        Assert.Matches(@"^S1J-0*1$", await EscalarAsync(cadena, "SELECT folio FROM inv_ajuste"));

        // Los demás tipos del catálogo de CORE: la instalación dejó creada su serie.
        foreach (var (tipo, letra) in Plataforma.Core.Dominio.SeriesDeFolio.Catalogo)
        {
            Assert.Equal("1", await EscalarAsync(cadena, $"SELECT COUNT(*) FROM core_serie_folio WHERE tipo_documento = '{tipo}' AND prefijo = 'S1{letra}-'"));
        }
    }
}
