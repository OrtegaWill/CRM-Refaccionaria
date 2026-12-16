using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Catalogo.Aplicacion;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Catalogo;

/// <summary>
/// IT-703 (SPEC-CAT-002 §5 «Desde el portal central» y §6, DV2-10 y DV2-12; SPEC-SYN-003 §6; enmienda E8): el portal lee los precios de sucursal que el central
/// conoce por <c>cat.precio_sucursal.cambiado</c> (con su <c>conocidoEn</c>), los fuera de política con la misma regla que la sucursal, y los nombres de listas y
/// categorías. Solo lectura, con <c>cat.precio.consultar</c>, nunca costo; lo ajeno, 404. Rutas, campos, motivos y códigos con literales propios (L4); los
/// importes y porcentajes son de ejemplo, no datos del negocio (DP-26). Datos ficticios.
/// </summary>
public sealed class PreciosDeSucursalEnElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Costo = "2417.63";
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid OtraEmpresaA = EscenarioDeSesion.OtraEmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid S3 = Guid.Parse("00000000-0000-7000-8000-000000703003");
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000007030b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000007030b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000007030b3");
    private static readonly Guid Categoria = Guid.Parse("00000000-0000-7000-8000-000000703201");
    private static readonly Guid Subcategoria = Guid.Parse("00000000-0000-7000-8000-000000703202");
    private static readonly Guid CategoriaOtra = Guid.Parse("00000000-0000-7000-8000-000000703203");
    private static readonly Guid Mostrador = Guid.Parse("00000000-0000-7000-8000-000000703211");
    private static readonly Guid Mayoreo = Guid.Parse("00000000-0000-7000-8000-000000703212");
    private static readonly Guid ListaOtra = Guid.Parse("00000000-0000-7000-8000-000000703213");
    private static readonly Guid ListaB = Guid.Parse("00000000-0000-7000-8000-000000703214");
    private static readonly Guid K1 = Guid.Parse("00000000-0000-7000-8000-000000703101");
    private static readonly Guid K2 = Guid.Parse("00000000-0000-7000-8000-000000703102");
    private static readonly Guid K3 = Guid.Parse("00000000-0000-7000-8000-000000703103");
    private static readonly Guid K4 = Guid.Parse("00000000-0000-7000-8000-000000703104");
    private static readonly Guid KOtra = Guid.Parse("00000000-0000-7000-8000-000000703105");
    private static readonly Guid KB = Guid.Parse("00000000-0000-7000-8000-000000703106");

    // Precios de sucursal (llegan por evento).
    private static readonly Guid PDentro = Guid.Parse("00000000-0000-7000-8000-000000703301");
    private static readonly Guid PFuera = Guid.Parse("00000000-0000-7000-8000-000000703302");
    private static readonly Guid PSinEmpresa = Guid.Parse("00000000-0000-7000-8000-000000703303");
    private static readonly Guid PSinPolitica = Guid.Parse("00000000-0000-7000-8000-000000703304");
    private static readonly Guid PReabierto = Guid.Parse("00000000-0000-7000-8000-000000703305");
    private static readonly Guid PCancelado = Guid.Parse("00000000-0000-7000-8000-000000703306");
    private static readonly Guid PDeS2 = Guid.Parse("00000000-0000-7000-8000-000000703307");
    private static readonly Guid PDeS3 = Guid.Parse("00000000-0000-7000-8000-000000703308");
    private static readonly Guid PDeB = Guid.Parse("00000000-0000-7000-8000-000000703309");

    private sealed record Cuenta(Guid UsuarioId, byte[] Secreto);

    private sealed record Mundo(EscenarioCentral C, DateTimeOffset CreadoEn, DateTimeOffset ReabiertoEn);

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static List<string> Ids(JsonElement cuerpo) => [.. cuerpo.GetProperty("datos").EnumerateArray().Select(e => e.GetProperty("id").GetString()!)];

    private static JsonElement Dato(JsonElement cuerpo, Guid id) => cuerpo.GetProperty("datos").EnumerateArray().Single(e => e.GetProperty("id").GetString() == id.ToString());

    private static string Bin(Guid? g) => g is null ? "NULL" : $"UUID_TO_BIN('{g}')";

    /// <summary>Aplica un <c>cat.precio_sucursal.cambiado</c> como SYN: con el aplicador del central, en una transacción que solo se confirma si quedó aplicado.</summary>
    private static async Task AplicarAsync(EscenarioCentral c, Guid empresa, Guid sucursal, object cuerpo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var s = alcance.ServiceProvider;
        var sobre = new SobreDeEvento(
            Guid.CreateVersion7(), "cat.precio_sucursal.cambiado", 1, Guid.Empty, empresa, sucursal, null, null, Guid.CreateVersion7(), 1, 1, c.Reloj.Ahora,
            JsonSerializer.Serialize(cuerpo));
        ResultadoDeAplicacion? r = null;
        _ = await s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                r = await s.GetServices<IAplicadorDeEvento>().Single(a => a.Tipos.Contains(sobre.Tipo)).AplicarAsync(sobre, ct);
                return r.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(new ErrorRegla("prueba.no_aplicado", "No aplicado"));
            },
            CancellationToken.None);
        Assert.True(r!.Tipo == TipoDeAplicacion.Aplicado, $"{r.Tipo} {r.Detalle}");
    }

    private static object Precio(
        Guid id, Guid empresa, Guid sucursal, Guid concepto, Guid lista, decimal importe, DateTimeOffset desde, DateTimeOffset creadoEn, string estado = "activo", int version = 1,
        DateTimeOffset? canceladoEn = null) => new
        {
            id,
            empresaId = empresa,
            sucursalId = sucursal,
            conceptoId = concepto,
            listaPrecioId = lista,
            importe,
            vigenteDesde = desde,
            vigenteHasta = (DateTimeOffset?)null,
            estado,
            motivo = "Competencia ficticia",
            version,
            creadoEn,
            canceladoEn,
            motivoCancelacion = canceladoEn is null ? null : "Ya no",
        };

    /// <summary>
    /// Central con la organización A (empresa A con S1 y S2; otra empresa con S3) y una organización B. En la empresa A: lista Mostrador con política de -10 % a
    /// +5 % y Mayoreo sin política; precios de empresa de 100.00 para K1, K2 y K4 en Mostrador (K3 sin precio). En S1, por evento: K1 98.00 (dentro), K4 120.00
    /// (fuera de rango), K3 50.00 (sin precio de empresa), K2 70.00 en Mayoreo (sin política), K2 101.00 en Mostrador cerrado por un programado que después se
    /// cancela (se reabre: su <c>conocidoEn</c> es la reapertura). Uno en S2, otro en S3 y otro en la organización B.
    /// </summary>
    private async Task<Mundo> MundoAsync()
    {
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" });
        var ahora = c.Reloj.Ahora;
        var pasado = ahora.AddDays(-5).ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture);
        var sentencias = new List<string>
        {
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Bin(OrganizacionB)}, 'Organización Ficticia B', UTC_TIMESTAMP(3))",
            "INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) "
                + $"VALUES ({Bin(EmpresaB)}, {Bin(OrganizacionB)}, 'Empresa Ficticia B', 'EMPB', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(SucursalB)}, {Bin(EmpresaB)}, 'SB', 'Sucursal B', UTC_TIMESTAMP(3))",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(S3)}, {Bin(OtraEmpresaA)}, 'S3', 'Sucursal Tres', UTC_TIMESTAMP(3))",
        };
        foreach (var (empresa, unidad) in new[] { (EmpresaA, K1), (OtraEmpresaA, KOtra), (EmpresaB, KB) })
        {
            sentencias.Add($"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, creado_en) VALUES ({Bin(unidad)}, {Bin(empresa)}, 'PZA', 'Pieza', UTC_TIMESTAMP(3))");
        }

        foreach (var (id, empresa, nombre, padre) in new[]
        {
            (Categoria, EmpresaA, "Filtros ficticios", (Guid?)null), (Subcategoria, EmpresaA, "Aceite ficticio", Categoria), (CategoriaOtra, OtraEmpresaA, "Categoría ajena", null),
        })
        {
            sentencias.Add($"INSERT INTO cat_categoria (id, empresa_id, clave, nombre, padre_id, creado_en) VALUES ({Bin(id)}, {Bin(empresa)}, 'K{id.ToString()[^3..]}', '{nombre}', {Bin(padre)}, UTC_TIMESTAMP(3))");
        }

        foreach (var (id, empresa, nombre, activa) in new[] { (Mostrador, EmpresaA, "Mostrador", 1), (Mayoreo, EmpresaA, "Mayoreo", 0), (ListaOtra, OtraEmpresaA, "Lista ajena", 1), (ListaB, EmpresaB, "Lista B", 1) })
        {
            sentencias.Add(
                "INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, activa, moneda_id, creado_en) "
                + $"VALUES ({Bin(id)}, {Bin(empresa)}, 'L{id.ToString()[^3..]}', '{nombre}', {activa}, UUID_TO_BIN('00000000-0000-7000-8000-000000d10001'), UTC_TIMESTAMP(3))");
        }

        foreach (var (id, empresa, codigo, categoria, unidad) in new[]
        {
            (K1, EmpresaA, "AAA-1", (Guid?)Categoria, K1), (K2, EmpresaA, "BBB-2", null, K1), (K3, EmpresaA, "CCC-3", Subcategoria, K1), (K4, EmpresaA, "DDD-4", Categoria, K1),
            (KOtra, OtraEmpresaA, "OTR-5", null, KOtra), (KB, EmpresaB, "BBB-6", null, KB),
        })
        {
            sentencias.Add(
                "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, categoria_id, unidad_medida_id, maneja_existencias, costo_referencia, estado, creado_en) "
                + $"VALUES ({Bin(id)}, {Bin(empresa)}, 'producto', '{codigo}', 'Pieza {codigo}', {Bin(categoria)}, {Bin(unidad)}, 1, {Costo}, 'activo', UTC_TIMESTAMP(3))");
        }

        foreach (var concepto in new[] { K1, K2, K4 })
        {
            sentencias.Add(
                "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, motivo, creado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), {Bin(EmpresaA)}, {Bin(concepto)}, {Bin(Mostrador)}, 100.00, '{pasado}', 'Precio ficticio', UTC_TIMESTAMP(3))");
        }

        sentencias.Add(
            "INSERT INTO cat_politica_precio_sucursal (id, empresa_id, lista_precio_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde, creado_en) "
            + $"VALUES (UUID_TO_BIN(UUID()), {Bin(EmpresaA)}, {Bin(Mostrador)}, -10, 5, 1, '{pasado}', UTC_TIMESTAMP(3))");
        foreach (var sql in sentencias)
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        var desde = ahora.AddDays(-2);
        var creado = ahora.AddDays(-2).AddMinutes(7);
        await AplicarAsync(c, EmpresaA, S1, Precio(PDentro, EmpresaA, S1, K1, Mostrador, 98.00m, desde, creado));
        await AplicarAsync(c, EmpresaA, S1, Precio(PFuera, EmpresaA, S1, K4, Mostrador, 120.00m, desde, creado));
        await AplicarAsync(c, EmpresaA, S1, Precio(PSinEmpresa, EmpresaA, S1, K3, Mostrador, 50.00m, desde, creado));
        await AplicarAsync(c, EmpresaA, S1, Precio(PSinPolitica, EmpresaA, S1, K2, Mayoreo, 70.00m, desde.AddHours(1), creado));
        await AplicarAsync(c, EmpresaA, S1, Precio(PReabierto, EmpresaA, S1, K2, Mostrador, 101.00m, desde, creado));
        await AplicarAsync(c, EmpresaA, S1, Precio(PCancelado, EmpresaA, S1, K2, Mostrador, 104.00m, ahora.AddDays(3), creado));
        c.Reloj.Avanzar(TimeSpan.FromMinutes(13));
        var reabierto = c.Reloj.Ahora;
        await AplicarAsync(c, EmpresaA, S1, Precio(PCancelado, EmpresaA, S1, K2, Mostrador, 104.00m, ahora.AddDays(3), creado, "cancelado", 2, reabierto));
        await AplicarAsync(c, EmpresaA, S2, Precio(PDeS2, EmpresaA, S2, K1, Mostrador, 99.00m, desde, creado));
        await AplicarAsync(c, OtraEmpresaA, S3, Precio(PDeS3, OtraEmpresaA, S3, KOtra, ListaOtra, 55.00m, desde, creado));
        await AplicarAsync(c, EmpresaB, SucursalB, Precio(PDeB, EmpresaB, SucursalB, KB, ListaB, 66.00m, desde, creado));
        return new Mundo(c, creado, reabierto);
    }

    private static async Task<NavegadorDePortal> EntrarAsync(EscenarioCentral c, string correo, byte[] secreto)
    {
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return n;
    }

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, string correo, bool administra)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        if (!administra)
        {
            _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        }

        return new Cuenta(Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!), Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!));
    }

    /// <summary>Una persona de la organización A con un rol de la empresa A, asignado con el alcance dado.</summary>
    private static async Task<NavegadorDePortal> ConRolAsync(EscenarioCentral c, string correo, string tipo, Guid alcance, params string[] permisos)
    {
        var cuenta = await CuentaAsync(c, correo, administra: false);
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rol)}, {Bin(EmpresaA)}, 'Rol {rol:N}', UTC_TIMESTAMP(3))");
        if (permisos.Length > 0)
        {
            _ = await c.EjecutarSqlAsync(
                $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
            Assert.Equal((long)permisos.Length, await c.EscalarAsync($"SELECT COUNT(*) FROM core_rol_permiso WHERE rol_id = {Bin(rol)}"));
        }

        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(cuenta.UsuarioId)}, {Bin(rol)}, '{tipo}', {Bin(alcance)}, UTC_TIMESTAMP(3))");
        return await EntrarAsync(c, correo, cuenta.Secreto);
    }

    private static async Task<string> FotoAsync(EscenarioCentral c) =>
        $"{await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora")}|{await c.EscalarAsync("SELECT COUNT(*) FROM syn_bandeja_salida")}|"
        + $"{await c.EscalarAsync("SELECT CONCAT(COUNT(*), '/', SUM(version), '/', COALESCE(MAX(COALESCE(actualizado_en, creado_en)), '')) FROM cat_precio_sucursal")}|"
        + $"{await c.EscalarAsync("SELECT CONCAT(COUNT(*), '/', SUM(version)) FROM cat_lista_precio")}|{await c.EscalarAsync("SELECT CONCAT(COUNT(*), '/', SUM(version)) FROM cat_categoria")}";

    [Fact(Timeout = 300_000)]
    public async Task IT703_los_precios_conocidos_por_evento_se_ven_con_su_conocidoEn_sin_cancelados_ni_otras_sucursales_y_sin_costo()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var cuenta = await CuentaAsync(c, "duena.703@ficticia.invalid", administra: true);
        var n = await EntrarAsync(c, "duena.703@ficticia.invalid", cuenta.Secreto);
        var antes = await FotoAsync(c);

        var r = await n.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S1}");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Cuerpo.ToString());

        // Mutaciones 1 y 5: solo S1 de la empresa A, sin el cancelado; por código, inicio e id.
        Assert.Equal(new[] { PDentro, PReabierto, PSinPolitica, PSinEmpresa, PFuera }.Select(g => g.ToString()), Ids(r.Cuerpo));
        Assert.Equal(5, r.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, r.Cuerpo.GetProperty("pagina").GetInt32());
        Assert.Equal(50, r.Cuerpo.GetProperty("tamano").GetInt32());

        // Contrato: nombres exactos, sin costo.
        var dentro = Dato(r.Cuerpo, PDentro);
        Assert.Equal(
            new[] { "id", "sucursalId", "conceptoId", "listaPrecioId", "importe", "vigenteDesde", "vigenteHasta", "estado", "motivo", "concepto", "conocidoEn" }.Order(StringComparer.Ordinal),
            dentro.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(S1.ToString(), dentro.GetProperty("sucursalId").GetString());
        Assert.Equal(K1.ToString(), dentro.GetProperty("conceptoId").GetString());
        Assert.Equal(Mostrador.ToString(), dentro.GetProperty("listaPrecioId").GetString());
        Assert.Equal(98.00m, dentro.GetProperty("importe").GetDecimal());
        Assert.Equal("activo", dentro.GetProperty("estado").GetString());
        Assert.Equal("Competencia ficticia", dentro.GetProperty("motivo").GetString());
        Assert.Equal(JsonValueKind.Null, dentro.GetProperty("vigenteHasta").ValueKind);
        Assert.Equal(("AAA-1", "Pieza AAA-1"), (dentro.GetProperty("concepto").GetProperty("codigo").GetString(), dentro.GetProperty("concepto").GetProperty("nombre").GetString()));
        Assert.Equal(m.CreadoEn.ToUnixTimeMilliseconds(), dentro.GetProperty("conocidoEn").GetDateTimeOffset().ToUnixTimeMilliseconds());
        Assert.Equal(m.ReabiertoEn.ToUnixTimeMilliseconds(), Dato(r.Cuerpo, PReabierto).GetProperty("conocidoEn").GetDateTimeOffset().ToUnixTimeMilliseconds());
        Assert.DoesNotContain(Costo, r.Cuerpo.ToString(), StringComparison.Ordinal);
        Assert.DoesNotContain("costo", r.Cuerpo.ToString(), StringComparison.OrdinalIgnoreCase);

        // Filtros, página y tope de tamaño.
        Assert.Equal([PSinPolitica.ToString()], Ids((await n.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S1}&listaPrecioId={Mayoreo}")).Cuerpo));
        Assert.Equal(new[] { PReabierto, PSinPolitica }.Select(g => g.ToString()), Ids((await n.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S1}&conceptoId={K2}")).Cuerpo));
        var pagina = await n.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S1}&pagina=2&tamano=2");
        Assert.Equal(new[] { PSinPolitica, PSinEmpresa }.Select(g => g.ToString()), Ids(pagina.Cuerpo));
        Assert.Equal(5, pagina.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(200, (await n.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S1}&tamano=5000")).Cuerpo.GetProperty("tamano").GetInt32());
        Assert.Equal([PDeS2.ToString()], Ids((await n.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S2}&empresaId={EmpresaA}")).Cuerpo));
        Assert.Equal([PDeS3.ToString()], Ids((await n.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S3}")).Cuerpo));

        // sucursalId es obligatorio; un identificador mal formado, 400.
        var sinSucursal = await n.EnviarAsync("GET", "/cat/precios-sucursal");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), (sinSucursal.Estado, Codigo(sinSucursal)));
        Assert.Equal(HttpStatusCode.BadRequest, (await n.EnviarAsync("GET", "/cat/precios-sucursal?sucursalId=no-es-guid")).Estado);

        // Mutación 6: leer no escribe nada.
        Assert.Equal(antes, await FotoAsync(c));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT703_fuera_de_politica_da_los_tres_motivos_con_la_forma_de_la_sucursal()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var cuenta = await CuentaAsync(c, "duena.703@ficticia.invalid", administra: true);
        var n = await EntrarAsync(c, "duena.703@ficticia.invalid", cuenta.Secreto);

        var r = await n.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S1}&fueraDePolitica=true");
        Assert.True(r.Estado == HttpStatusCode.OK, r.Cuerpo.ToString());
        Assert.Equal(new[] { PSinPolitica, PSinEmpresa, PFuera }.Select(g => g.ToString()), Ids(r.Cuerpo));
        Assert.Equal(3, r.Cuerpo.GetProperty("total").GetInt32());
        var fuera = Dato(r.Cuerpo, PFuera);
        Assert.Equal(
            new[] { "id", "conceptoId", "listaPrecioId", "importe", "vigenteDesde", "vigenteHasta", "evaluadoEn", "precioEmpresa", "rango", "motivo", "concepto" }.Order(StringComparer.Ordinal),
            fuera.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal("fueraDeRango", fuera.GetProperty("motivo").GetString());
        Assert.Equal(100.00m, fuera.GetProperty("precioEmpresa").GetDecimal());
        Assert.Equal((90.00m, 105.00m), (fuera.GetProperty("rango").GetProperty("minimo").GetDecimal(), fuera.GetProperty("rango").GetProperty("maximo").GetDecimal()));
        Assert.Equal("DDD-4", fuera.GetProperty("concepto").GetProperty("codigo").GetString());
        var sinEmpresa = Dato(r.Cuerpo, PSinEmpresa);
        Assert.Equal("sinPrecioEmpresa", sinEmpresa.GetProperty("motivo").GetString());
        Assert.Equal(JsonValueKind.Null, sinEmpresa.GetProperty("precioEmpresa").ValueKind);
        Assert.Equal(JsonValueKind.Null, sinEmpresa.GetProperty("rango").ValueKind);
        Assert.Equal("sinPolitica", Dato(r.Cuerpo, PSinPolitica).GetProperty("motivo").GetString());
        Assert.DoesNotContain(Costo, r.Cuerpo.ToString(), StringComparison.Ordinal);

        // S2 (dentro de la política) no tiene ninguno; la página corta como la de la sucursal.
        Assert.Equal(0, (await n.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S2}&fueraDePolitica=true")).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal([PSinEmpresa.ToString()], Ids((await n.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S1}&fueraDePolitica=true&pagina=2&tamano=1")).Cuerpo));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT703_la_regla_de_fuera_de_politica_es_la_misma_que_la_de_la_ruta_de_la_sucursal()
    {
        // Mutación 4: la sucursal y el portal sacan el mismo resultado de los mismos datos (una sola regla).
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin", [.. EscenarioCatalogo.TodosLosPermisos, PermisosDeCatalogo.PrecioSucursalAdministrar]);
        _ = await e.CrearUsuarioConRolAsync("gerente", [PermisosDeCatalogo.PrecioSucursalAdministrar, PermisosDeCatalogo.PrecioConsultar], TipoDeAlcance.Sucursal);
        var gerente = await e.TokenDeAsync("gerente");
        var unidad = await e.UnidadAsync(admin);
        var lista = await e.ListaAsync(admin);
        var ids = new List<string>();
        foreach (var codigo in new[] { "EQ-A", "EQ-B", "EQ-C", "EQ-D" })
        {
            ids.Add((await e.ConceptoAsync(admin, unidad, codigo)).Propiedad("id")!);
            Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, ids[^1], lista, 100m)).Estado);
        }

        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/cat/politicas-precio-sucursal", admin, new { listaPrecioId = lista, variacionMinPct = -10m, variacionMaxPct = 5m })).Estado);
        foreach (var (concepto, importe, dias) in new[] { (ids[0], 95m, 0), (ids[1], 99m, 0), (ids[2], 104m, 3), (ids[3], 92m, 0) })
        {
            var r = await e.PublicarAsync("/api/v1/cat/precios-sucursal", gerente, new { conceptoId = concepto, listaPrecioId = lista, importe, motivo = "Competencia local", vigenteDesde = dias == 0 ? (DateTimeOffset?)null : e.Reloj.Ahora.AddDays(dias) });
            Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        }

        // La política cambia a -3 %: fuera de rango A y D; sin precio de empresa B; C, programado, juzgado en su inicio con el precio de empresa de ese día.
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync("/api/v1/cat/politicas-precio-sucursal", admin, new { listaPrecioId = lista, variacionMinPct = -3m, version = 1 })).Estado);
        await e.EjecutarAsync($"UPDATE cat_precio SET estado = 'cancelado' WHERE concepto_id = UUID_TO_BIN('{ids[1]}')");
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, ids[2], lista, 120m, e.Reloj.Ahora.AddDays(2))).Estado);

        var deSucursal = await e.ObtenerAsync("/api/v1/cat/precios-sucursal/fuera-de-politica", gerente);
        Assert.True(deSucursal.Estado == HttpStatusCode.OK, deSucursal.Texto);
        Assert.Equal(4, deSucursal.Cuerpo.GetProperty("total").GetInt32());
        var delPortal = await e.EnOperacionAsync(s => PreciosDeSucursalEnElCentral.FueraDePoliticaAsync(
            s.GetRequiredService<ComandosSql>(), s.GetRequiredService<IReloj>(), EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, ParametrosDePagina.Normalizar(null, null),
            CancellationToken.None));
        Assert.Equal(deSucursal.Cuerpo.GetRawText(), JsonSerializer.Serialize(delPortal, RespuestasApi.OpcionesJson));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT703_alcance_otra_organizacion_otra_empresa_y_el_gerente_de_S1_y_sin_permiso()
    {
        var m = await MundoAsync();
        await using var c = m.C;
        var cuenta = await CuentaAsync(c, "duena.703@ficticia.invalid", administra: true);
        var a = await EntrarAsync(c, "duena.703@ficticia.invalid", cuenta.Secreto);

        async Task NoExisteAsync(NavegadorDePortal n, string ruta)
        {
            var r = await n.EnviarAsync("GET", ruta);
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"{ruta}: {(int)r.Estado} {r.Cuerpo}");
            Assert.Equal("core.no_existe", Codigo(r));
        }

        // Otra organización: ni su sucursal, ni su empresa.
        await NoExisteAsync(a, $"/cat/precios-sucursal?sucursalId={SucursalB}");
        await NoExisteAsync(a, $"/cat/precios-sucursal?sucursalId={SucursalB}&fueraDePolitica=true");
        await NoExisteAsync(a, $"/cat/precios-sucursal?sucursalId={SucursalB}&empresaId={EmpresaB}");
        await NoExisteAsync(a, $"/cat/listas-precio?empresaId={EmpresaB}");
        await NoExisteAsync(a, $"/cat/categorias?empresaId={EmpresaB}");

        // Mutación 2: empresaId no acepta una sucursal que no es suya.
        await NoExisteAsync(a, $"/cat/precios-sucursal?sucursalId={S1}&empresaId={OtraEmpresaA}");
        await NoExisteAsync(a, $"/cat/precios-sucursal?sucursalId={S3}&empresaId={EmpresaA}");

        // Listas y categorías: solo de la empresa pedida, con sus campos exactos.
        var listas = await a.EnviarAsync("GET", $"/cat/listas-precio?empresaId={EmpresaA}");
        Assert.Equal(HttpStatusCode.OK, listas.Estado);
        Assert.Equal(new[] { Mayoreo, Mostrador }.Select(g => g.ToString()), Ids(listas.Cuerpo));
        var mayoreo = Dato(listas.Cuerpo, Mayoreo);
        Assert.Equal(new[] { "activa", "id", "nombre" }, mayoreo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(("Mayoreo", false), (mayoreo.GetProperty("nombre").GetString(), mayoreo.GetProperty("activa").GetBoolean()));
        Assert.Equal([ListaOtra.ToString()], Ids((await a.EnviarAsync("GET", $"/cat/listas-precio?empresaId={OtraEmpresaA}")).Cuerpo));
        var categorias = await a.EnviarAsync("GET", $"/cat/categorias?empresaId={EmpresaA}");
        Assert.Equal(new[] { Subcategoria, Categoria }.Select(g => g.ToString()), Ids(categorias.Cuerpo));
        var sub = Dato(categorias.Cuerpo, Subcategoria);
        Assert.Equal(new[] { "id", "nombre", "padreId" }, sub.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        Assert.Equal(Categoria.ToString(), sub.GetProperty("padreId").GetString());
        Assert.Equal(JsonValueKind.Null, Dato(categorias.Cuerpo, Categoria).GetProperty("padreId").ValueKind);
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "core.datos_invalidos"), await EstadoYCodigoAsync(a, "/cat/listas-precio"));

        // Gerente de S1 (rol de sucursal con cat.precio.consultar): S1 sí; S2 y la otra empresa no existen para él; los nombres de su empresa, sí.
        var g = await ConRolAsync(c, "gerente.703@ficticia.invalid", "sucursal", S1, "cat.precio.consultar");
        Assert.Equal(5, (await g.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S1}")).Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(3, (await g.EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S1}&fueraDePolitica=true")).Cuerpo.GetProperty("total").GetInt32());
        await NoExisteAsync(g, $"/cat/precios-sucursal?sucursalId={S2}");
        await NoExisteAsync(g, $"/cat/precios-sucursal?sucursalId={S3}");
        await NoExisteAsync(g, $"/cat/listas-precio?empresaId={OtraEmpresaA}");
        Assert.Equal(2, Ids((await g.EnviarAsync("GET", "/cat/listas-precio")).Cuerpo).Count);
        Assert.Equal(2, Ids((await g.EnviarAsync("GET", $"/cat/categorias?empresaId={EmpresaA}")).Cuerpo).Count);

        // Visible sin cat.precio.consultar: 403 en las tres.
        var sin = await ConRolAsync(c, "sinpermiso.703@ficticia.invalid", "empresa", EmpresaA, "cat.producto.consultar");
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), await EstadoYCodigoAsync(sin, $"/cat/precios-sucursal?sucursalId={S1}"));
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), await EstadoYCodigoAsync(sin, $"/cat/listas-precio?empresaId={EmpresaA}"));
        Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), await EstadoYCodigoAsync(sin, $"/cat/categorias?empresaId={EmpresaA}"));

        // Sin sesión, 401.
        Assert.Equal(HttpStatusCode.Unauthorized, (await new NavegadorDePortal(Servidor(c)).EnviarAsync("GET", $"/cat/precios-sucursal?sucursalId={S1}")).Estado);
    }

    private static async Task<(HttpStatusCode, string)> EstadoYCodigoAsync(NavegadorDePortal n, string ruta)
    {
        var r = await n.EnviarAsync("GET", ruta);
        return (r.Estado, Codigo(r));
    }
}
