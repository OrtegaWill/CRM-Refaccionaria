using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-688 (enmienda de la política de precios E3): la huella del borrador, sin base de datos. El valor esperado se arma aquí con su propia cuenta (L4): no
/// lleva número, autor ni fecha, y cambia si cambia un solo byte de un bloque.
/// </summary>
public sealed class HuellaDelBorradorPruebas
{
    private static string Esperada(string texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));

    private static string Resumen(string contenido) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(contenido)));

    [Fact]
    public void IT688_E3_la_huella_es_el_sha256_de_ambito_y_resumen_de_cada_bloque_en_orden()
    {
        const string Uno = "{\"seccion\":\"uno\",\"precio\":2417.63}";
        const string Dos = "{\"seccion\":\"dos\",\"lista\":[]}";
        BloqueDeVersion[] bloques = [new("empresa", Uno), new("empresa", Dos)];

        var huella = HuellaDelBorrador.Calcular("empresa", bloques);

        Assert.Equal(Esperada($"empresa\nempresa:{Resumen(Uno)}\nempresa:{Resumen(Dos)}\n"), huella);
        Assert.Equal(huella, HuellaDelBorrador.Calcular("empresa", [new("empresa", Uno), new("empresa", Dos)]));
        Assert.NotEqual(huella, HuellaDelBorrador.Calcular("empresa", [new("empresa", Uno.Replace("2417.63", "2417.64", StringComparison.Ordinal)), new("empresa", Dos)]));
        Assert.NotEqual(huella, HuellaDelBorrador.Calcular("empresa", [new("empresa", Dos), new("empresa", Uno)]));
        Assert.NotEqual(huella, HuellaDelBorrador.Calcular("automotriz", bloques));
    }

    [Fact]
    public void IT688_E4_el_respaldo_generico_cuenta_altas_cambios_y_bajas_por_id_en_cada_lista()
    {
        const string Antes = "{\"seccion\":\"x\",\"a\":[{\"id\":\"1\",\"v\":1},{\"id\":\"2\",\"v\":2}],\"b\":[{\"id\":\"1\",\"v\":7}]}";
        const string Despues = "{\"seccion\":\"x\",\"a\":[{\"id\":\"1\",\"v\":9},{\"id\":\"3\",\"v\":3}],\"b\":[{\"id\":\"1\",\"v\":7}]}";

        Assert.Equal(new ResumenDeDiferencias(1, 1, 1), ComparacionGenerica.Comparar(Antes, Despues));
        Assert.Equal(new ResumenDeDiferencias(3, 0, 0), ComparacionGenerica.Comparar(null, Despues));
        Assert.Equal(new ResumenDeDiferencias(0, 0, 0), ComparacionGenerica.Comparar(Despues, Despues));
    }
}

/// <summary>
/// IT-688 (enmienda de la política de precios E3, E4, E5 «Otras rutas» y E9; DEC-282, DEC-284): lecturas del borrador y de las versiones en el portal
/// central, con dos organizaciones. Las versiones se publican con <see cref="PublicarVersion"/> y una clave generada al correr; el catálogo se siembra por SQL
/// con 250 conceptos de volumen para el tope de la página. Cubre las mutaciones 1 a 8 de la ficha. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class BorradorYDiferenciasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Costo = "2417.6300";
    private const int Volumen = 250;
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000006880b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000006880b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000006880b3");
    private static readonly Guid Unidad = Guid.Parse("00000000-0000-7000-8000-000000688001");
    private static readonly Guid Lista = Guid.Parse("00000000-0000-7000-8000-000000688002");
    private static readonly Guid Politica = Guid.Parse("00000000-0000-7000-8000-000000688003");
    private static readonly Guid C1 = Guid.Parse("00000000-0000-7000-8000-000000000011");
    private static readonly Guid C2 = Guid.Parse("00000000-0000-7000-8000-000000000012");
    private static readonly Guid C3 = Guid.Parse("00000000-0000-7000-8000-000000000013");
    private static readonly Guid P1 = Guid.Parse("00000000-0000-7000-8000-000000688011");
    private static readonly Guid P2 = Guid.Parse("00000000-0000-7000-8000-000000688012");
    private static readonly Guid P3 = Guid.Parse("00000000-0000-7000-8000-000000688013");
    private static readonly Guid S3 = Guid.Parse("00000000-0000-7000-8000-000000688004");
    private const string Mxn = "00000000-0000-7000-8000-000000d10001";
    private const string Ahora = "UTC_TIMESTAMP(3)";

    private sealed record Cuenta(NavegadorDePortal Navegador, Guid UsuarioId);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static async Task<long> ContarAsync(EscenarioCentral c, string sql) => Convert.ToInt64(await c.EscalarAsync(sql), CultureInfo.InvariantCulture);

    private async Task<(EscenarioCentral Central, string Archivo)> MontarAsync()
    {
        using var clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var archivo = Path.Combine(Path.GetTempPath(), "it688-" + Guid.NewGuid().ToString("N") + ".pem");
        await File.WriteAllTextAsync(archivo, clave.ExportPkcs8PrivateKeyPem());
        var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto, ajustes: new Dictionary<string, string?>
        {
            ["Plataforma:Portal:IteracionesContrasena"] = "1000",
            ["Plataforma:Sincronizacion:Versiones:ArchivoDeClaveDeFirma"] = archivo,
        });
        string[] sentencias =
        [
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Bin(OrganizacionB)}, 'Organización Ficticia B', {Ahora})",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Bin(EmpresaB)}, {Bin(OrganizacionB)}, 'Empresa Ficticia B', 'EMPB', 'USD', 'UTC', 1, {Ahora})",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(SucursalB)}, {Bin(EmpresaB)}, 'B1', 'Ajena Ficticia', {Ahora})",
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({Bin(Unidad)}, {Bin(EmpresaA)}, 'PZA', 'Pieza ficticia', 1, {Ahora})",
            $"INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, incluye_impuesto, activa, creado_en) VALUES ({Bin(Lista)}, {Bin(EmpresaA)}, 'GEN', 'Lista ficticia', UUID_TO_BIN('{Mxn}'), 1, 1, {Ahora})",
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, costo_referencia, estado, creado_en) VALUES "
            + $"({Bin(C1)}, {Bin(EmpresaA)}, 'producto', 'FIC-688-1', 'Pieza uno ficticia', {Bin(Unidad)}, 1, 51.2500, 'activo', {Ahora}), "
            + $"({Bin(C2)}, {Bin(EmpresaA)}, 'producto', 'FIC-688-2', 'Pieza dos ficticia', {Bin(Unidad)}, 1, NULL, 'activo', {Ahora})",
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, creado_en) VALUES "
            + $"({Bin(P1)}, {Bin(EmpresaA)}, {Bin(C1)}, {Bin(Lista)}, 120.40, '2026-11-01 06:00:00.000', 'activo', {Ahora}), "
            + $"({Bin(P2)}, {Bin(EmpresaA)}, {Bin(C2)}, {Bin(Lista)}, 233.17, '2026-11-01 06:00:00.000', 'activo', {Ahora})",
            "INSERT INTO cat_politica_precio_sucursal (id, empresa_id, lista_precio_id, categoria_id, variacion_min_pct, variacion_max_pct, activa, vigente_desde, creado_en) "
            + $"VALUES ({Bin(Politica)}, {Bin(EmpresaA)}, {Bin(Lista)}, NULL, -5.0000, 10.0000, 1, '2026-11-01 06:00:00.000', {Ahora})",

            // Volumen: 250 conceptos con su precio, de identificador mayor que los de arriba (así C1 queda en la primera página).
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) "
            + $"WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {Volumen}) "
            + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-', LPAD(HEX(4096 + i), 12, '0'))), {Bin(EmpresaA)}, 'producto', CONCAT('VOL-688-', i), "
            + $"CONCAT('Volumen ficticio ', i), {Bin(Unidad)}, 1, 'activo', {Ahora} FROM n",
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, creado_en) "
            + $"WITH RECURSIVE n (i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < {Volumen}) "
            + $"SELECT UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-', LPAD(HEX(8192 + i), 12, '0'))), {Bin(EmpresaA)}, "
            + $"UUID_TO_BIN(CONCAT('00000000-0000-7000-8000-', LPAD(HEX(4096 + i), 12, '0'))), {Bin(Lista)}, 10.11 + i, '2026-11-01 06:00:00.000', 'activo', {Ahora} FROM n",
        ];
        foreach (var sql in sentencias)
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return (c, archivo);
    }

    private static async Task<long> PublicarAsync(EscenarioCentral c, string nota)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var r = await alcance.ServiceProvider.GetRequiredService<PublicarVersion>().EjecutarAsync(EscenarioCentral.Sesion, "empresa", nota, CancellationToken.None);
        Assert.True(r.EsCorrecto, r.Error?.Codigo + " " + string.Join("; ", r.Error?.Detalle?.Select(d => d.Mensaje) ?? []));
        return r.Valor.Numero;
    }

    /// <summary>Después de publicar la 2: precio de C1 a 165.00 (en la 2 era 150.00), C2 desactivado, C3 nuevo con costo y precio, política con máximo 12.5, el costo de C1 cambia, cada precio de volumen sube y una sucursal nueva (CORE).</summary>
    private static async Task CambiarElBorradorAsync(EscenarioCentral c)
    {
        string[] sentencias =
        [
            $"UPDATE cat_precio SET importe = 165.00 WHERE id = {Bin(P1)}",
            $"UPDATE cat_concepto SET estado = 'inactivo' WHERE id = {Bin(C2)}",
            $"UPDATE cat_concepto SET costo_referencia = 52.7500 WHERE id = {Bin(C1)}",
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, costo_referencia, estado, creado_en) VALUES "
            + $"({Bin(C3)}, {Bin(EmpresaA)}, 'producto', 'FIC-688-3', 'Pieza tres ficticia', {Bin(Unidad)}, 1, {Costo}, 'activo', {Ahora})",
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, creado_en) VALUES "
            + $"({Bin(P3)}, {Bin(EmpresaA)}, {Bin(C3)}, {Bin(Lista)}, 3001.09, '2026-12-01 06:00:00.000', 'activo', {Ahora})",
            $"UPDATE cat_politica_precio_sucursal SET variacion_max_pct = 12.5000 WHERE id = {Bin(Politica)}",
            $"UPDATE cat_precio SET importe = importe + 1 WHERE empresa_id = {Bin(EmpresaA)} AND id NOT IN ({Bin(P1)}, {Bin(P2)}, {Bin(P3)})",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(S3)}, {Bin(EmpresaA)}, 'S3', 'Sucursal Tres', {Ahora})",
        ];
        foreach (var sql in sentencias)
        {
            _ = await c.EjecutarSqlAsync(sql);
        }
    }

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, organizacion, null, CancellationToken.None);
        var aceptada = await new NavegadorDePortal(Servidor(c)).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var usuario = Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!);
        if (!administra)
        {
            _ = await c.EjecutarSqlAsync($"UPDATE core_acceso_portal SET administra_organizacion = 0 WHERE correo = '{correo}'");
        }

        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(Servidor(c));
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return new Cuenta(n, usuario);
    }

    private static async Task AsignarAsync(EscenarioCentral c, Guid usuario, string tipo, Guid alcance, params string[] permisos)
    {
        var rol = Guid.CreateVersion7();
        _ = await c.EjecutarSqlAsync($"INSERT INTO core_rol (id, empresa_id, nombre, creado_en) VALUES ({Bin(rol)}, {Bin(EmpresaA)}, 'Rol {rol:N}', {Ahora})");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, {Ahora} FROM core_permiso WHERE codigo IN ({string.Join(", ", permisos.Select(p => $"'{p}'"))})");
        _ = await c.EjecutarSqlAsync(
            $"INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, '{tipo}', {Bin(alcance)}, {Ahora})");
    }

    private static string Diferencias(Guid empresa, int tamano = 200) => $"/versiones/borrador/diferencias?ambito=empresa&empresaId={empresa}&tamano={tamano}";

    private static JsonElement Seccion(JsonElement cuerpo, string nombre) =>
        cuerpo.GetProperty("secciones").EnumerateArray().Single(s => s.GetProperty("seccion").GetString() == nombre).GetProperty("resumen");

    private static (int, int, int) Resumen(JsonElement r) => (r.GetProperty("altas").GetInt32(), r.GetProperty("cambios").GetInt32(), r.GetProperty("bajas").GetInt32());

    [Fact(Timeout = 300_000)]
    public async Task IT688_E3_E4_E9_diferencias_contra_la_ultima_publicada_con_tope_costo_y_alcance_sin_escribir()
    {
        var (c, archivo) = await MontarAsync();
        await using var central = c;
        try
        {
            var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid", administra: true);
            var duenoB = await CuentaAsync(c, OrganizacionB, "dueno.b@ficticia.invalid", administra: true);
            var publicador = await CuentaAsync(c, OrganizacionA, "publicador.a@ficticia.invalid", administra: false);
            await AsignarAsync(c, publicador.UsuarioId, "empresa", EmpresaA, "syn.version.publicar");
            var gerente = await CuentaAsync(c, OrganizacionA, "gerente.s1@ficticia.invalid", administra: false);
            await AsignarAsync(c, gerente.UsuarioId, "sucursal", S1, "syn.version.publicar", "syn.estado.consultar");

            // Sin ninguna publicada: base nula, la huella ya existe (mutación 3: B nunca ve la de A, y A no ve nada antes de publicar).
            var inicial = await dueno.Navegador.EnviarAsync("GET", Diferencias(EmpresaA));
            Assert.Equal(HttpStatusCode.OK, inicial.Estado);
            Assert.Equal(JsonValueKind.Null, inicial.Cuerpo.GetProperty("base").ValueKind);

            // La 1 con el precio 120.40 y la 2 con 150.00: la base debe ser la 2 (mutación 2).
            Assert.Equal(1, await PublicarAsync(c, "Primera ficticia"));
            _ = await c.EjecutarSqlAsync($"UPDATE cat_precio SET importe = 150.00 WHERE id = {Bin(P1)}");
            Assert.Equal(2, await PublicarAsync(c, "Segunda ficticia"));
            var sinCambios = await dueno.Navegador.EnviarAsync("GET", Diferencias(EmpresaA));
            Assert.Equal(2, sinCambios.Cuerpo.GetProperty("base").GetProperty("numero").GetInt64());
            Assert.Equal((0, 0, 0), Resumen(Seccion(sinCambios.Cuerpo, "cat")));
            Assert.Empty(sinCambios.Cuerpo.GetProperty("cat").GetProperty("precios").EnumerateArray());

            // Mutación 3: B no ve la base de A; A no puede pedir B ni B pedir A (404).
            var deB = await duenoB.Navegador.EnviarAsync("GET", Diferencias(EmpresaB));
            Assert.Equal(HttpStatusCode.OK, deB.Estado);
            Assert.Equal(JsonValueKind.Null, deB.Cuerpo.GetProperty("base").ValueKind);
            Assert.Equal("core.no_existe", Codigo(await duenoB.Navegador.EnviarAsync("GET", Diferencias(EmpresaA))));
            Assert.Equal("core.no_existe", Codigo(await dueno.Navegador.EnviarAsync("GET", Diferencias(EmpresaB))));

            await CambiarElBorradorAsync(c);
            var contador = await ContarAsync(c, $"SELECT ultimo FROM syn_version_contador WHERE empresa_id = {Bin(EmpresaA)} AND ambito = 'empresa'");
            var publicadas = await ContarAsync(c, "SELECT COUNT(*) FROM syn_version_publicada");
            var bitacora = await ContarAsync(c, "SELECT COUNT(*) FROM core_bitacora");

            var r = await dueno.Navegador.EnviarAsync("GET", Diferencias(EmpresaA, tamano: 1000));
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            var cuerpo = r.Cuerpo;
            Assert.Equal(("empresa", EmpresaA.ToString(), 2L), (cuerpo.GetProperty("ambito").GetString(), cuerpo.GetProperty("empresaId").GetString(), cuerpo.GetProperty("base").GetProperty("numero").GetInt64()));
            var huella = cuerpo.GetProperty("huellaDelBorrador").GetString()!;
            Assert.Matches("^[0-9a-f]{64}$", huella);
            Assert.Empty(cuerpo.GetProperty("faltantes").EnumerateArray());

            // Mutación 8: CORE (sin comparador) y VEN aparecen con el respaldo genérico; la sucursal nueva es una alta de CORE.
            Assert.Equal(["core", "cat", "ven"], cuerpo.GetProperty("secciones").EnumerateArray().Select(s => s.GetProperty("seccion").GetString()!).ToArray());
            Assert.Equal((1, 0, 0), Resumen(Seccion(cuerpo, "core")));

            // CAT, con costo: altas C3 y su precio; cambios C1 (costo), C2 (estado), P1, la política y los 250 de volumen.
            Assert.Equal((2, 4 + Volumen, 0), Resumen(Seccion(cuerpo, "cat")));
            var cat = cuerpo.GetProperty("cat");
            var precios = cat.GetProperty("precios").EnumerateArray().ToList();
            Assert.Equal(200, precios.Count); // mutación 7: tope de la página aunque se pidan 1000.
            Assert.Equal(Volumen + 2, cat.GetProperty("pagina").GetProperty("totalPrecios").GetInt32());
            var p1 = precios[0];
            Assert.Equal((C1.ToString(), 150.00m, 165.00m, 10.00m), (
                p1.GetProperty("conceptoId").GetString(), p1.GetProperty("anterior").GetDecimal(), p1.GetProperty("nuevo").GetDecimal(), p1.GetProperty("variacionPct").GetDecimal()));
            Assert.Equal(0.9960m, cat.GetProperty("proporcionDePreciosQueCambian").GetDecimal());
            Assert.Equal(("FIC-688-1", "Pieza uno ficticia"), (p1.GetProperty("concepto").GetProperty("codigo").GetString(), p1.GetProperty("concepto").GetProperty("nombre").GetString()));
            var nuevo = Assert.Single(cat.GetProperty("conceptosNuevos").EnumerateArray());
            Assert.Equal((C3.ToString(), 2417.63m), (nuevo.GetProperty("id").GetString(), nuevo.GetProperty("costoReferencia").GetDecimal()));
            Assert.Equal(C2.ToString(), Assert.Single(cat.GetProperty("conceptosDesactivados").EnumerateArray()).GetProperty("id").GetString());
            var politica = Assert.Single(cat.GetProperty("politicas").EnumerateArray());
            Assert.Equal((10.0000m, 12.5000m), (politica.GetProperty("antes").GetProperty("max").GetDecimal(), politica.GetProperty("despues").GetProperty("max").GetDecimal()));

            // La segunda página sigue donde quedó la primera.
            var segunda = await dueno.Navegador.EnviarAsync("GET", Diferencias(EmpresaA) + "&pagina=2");
            Assert.Equal(Volumen + 2 - 200, segunda.Cuerpo.GetProperty("cat").GetProperty("precios").GetArrayLength());

            // Mutación 5: sin cat.costo.consultar no sale el costo ni se cuenta el concepto cuyo único cambio es el costo; la huella es la misma (no depende de quién).
            var sinCosto = await publicador.Navegador.EnviarAsync("GET", Diferencias(EmpresaA));
            Assert.Equal(HttpStatusCode.OK, sinCosto.Estado);
            Assert.DoesNotContain("2417.63", sinCosto.Cuerpo.GetRawText(), StringComparison.Ordinal);
            Assert.DoesNotContain("costoReferencia", sinCosto.Cuerpo.GetRawText(), StringComparison.Ordinal);
            Assert.Equal((2, 3 + Volumen, 0), Resumen(Seccion(sinCosto.Cuerpo, "cat")));
            Assert.Equal(huella, sinCosto.Cuerpo.GetProperty("huellaDelBorrador").GetString());

            // Mutación 4: una asignación de sucursal no basta (la empresa es visible: 403) y el empresaId de otra organización no amplía nada (404).
            var delGerente = await gerente.Navegador.EnviarAsync("GET", Diferencias(EmpresaA));
            Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (delGerente.Estado, Codigo(delGerente)));
            Assert.Equal("core.no_existe", Codigo(await gerente.Navegador.EnviarAsync("GET", Diferencias(EmpresaB))));

            // Mutaciones 1 y 6: ningún GET consume número ni escribe; más tarde y con otra persona, la misma huella.
            Assert.Equal(contador, await ContarAsync(c, $"SELECT ultimo FROM syn_version_contador WHERE empresa_id = {Bin(EmpresaA)} AND ambito = 'empresa'"));
            Assert.Equal(publicadas, await ContarAsync(c, "SELECT COUNT(*) FROM syn_version_publicada"));
            Assert.Equal(bitacora, await ContarAsync(c, "SELECT COUNT(*) FROM core_bitacora"));
            c.Reloj.Avanzar(TimeSpan.FromMinutes(1));
            Assert.Equal(huella, (await dueno.Navegador.EnviarAsync("GET", Diferencias(EmpresaA))).Cuerpo.GetProperty("huellaDelBorrador").GetString());

            // Publicar el mismo borrador cambia el número, no la huella; la base pasa a la 3 y ya no hay diferencias de CAT.
            Assert.Equal(3, await PublicarAsync(c, "Tercera ficticia"));
            var despues = await publicador.Navegador.EnviarAsync("GET", Diferencias(EmpresaA));
            Assert.Equal((huella, 3L), (despues.Cuerpo.GetProperty("huellaDelBorrador").GetString(), despues.Cuerpo.GetProperty("base").GetProperty("numero").GetInt64()));
            Assert.Equal((0, 0, 0), Resumen(Seccion(despues.Cuerpo, "cat")));

            // Ámbito inválido: 422; empresaId mal formado: 400.
            Assert.Equal(422, (int)(await dueno.Navegador.EnviarAsync("GET", $"/versiones/borrador/diferencias?ambito=otro&empresaId={EmpresaA}")).Estado);
            Assert.Equal(HttpStatusCode.BadRequest, (await dueno.Navegador.EnviarAsync("GET", "/versiones/borrador/diferencias?ambito=empresa&empresaId=no-es-guid")).Estado);
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT688_E5_E9_lista_de_versiones_y_estado_por_sucursal_solo_de_lo_visible()
    {
        var (c, archivo) = await MontarAsync();
        await using var central = c;
        try
        {
            var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid", administra: true);
            var duenoB = await CuentaAsync(c, OrganizacionB, "dueno.b@ficticia.invalid", administra: true);
            var gerente = await CuentaAsync(c, OrganizacionA, "gerente.s1@ficticia.invalid", administra: false);
            await AsignarAsync(c, gerente.UsuarioId, "sucursal", S1, "syn.estado.consultar");
            var cajero = await CuentaAsync(c, OrganizacionA, "cajero.s1@ficticia.invalid", administra: false);
            await AsignarAsync(c, cajero.UsuarioId, "sucursal", S1, "syn.emergencia.activar");

            Assert.Equal(1, await PublicarAsync(c, "Primera ficticia"));
            Assert.Equal(2, await PublicarAsync(c, "Segunda ficticia"));
            _ = await c.EjecutarSqlAsync(
                "INSERT INTO syn_version_sucursal (sucursal_id, ambito, numero, empresa_id, estado, motivo, actualizado_en) VALUES "
                + $"({Bin(S1)}, 'empresa', 2, {Bin(EmpresaA)}, 'activa', NULL, '2026-12-01 10:00:00.000'), "
                + $"({Bin(S2)}, 'empresa', 2, {Bin(EmpresaA)}, 'rechazada', 'cat.version.ficticia: motivo 688', '2026-12-01 11:00:00.000')");

            var lista = await dueno.Navegador.EnviarAsync("GET", $"/versiones?ambito=empresa&empresaId={EmpresaA}");
            Assert.Equal(HttpStatusCode.OK, lista.Estado);
            Assert.Equal([2L, 1L], lista.Cuerpo.GetProperty("datos").EnumerateArray().Select(v => v.GetProperty("numero").GetInt64()).ToArray());
            Assert.Equal(("Segunda ficticia", 2), (lista.Cuerpo.GetProperty("datos")[0].GetProperty("nota").GetString(), lista.Cuerpo.GetProperty("total").GetInt32()));
            var deB = await duenoB.Navegador.EnviarAsync("GET", $"/versiones?ambito=empresa&empresaId={EmpresaB}");
            Assert.Equal(0, deB.Cuerpo.GetProperty("total").GetInt32()); // mutación 3
            Assert.Equal("core.no_existe", Codigo(await duenoB.Navegador.EnviarAsync("GET", $"/versiones?ambito=empresa&empresaId={EmpresaA}")));
            // syn.estado.consultar y syn.version.publicar exigen alcance de empresa (DEC-099): asignados en una sucursal no dan nada (403, la empresa es visible).
            Assert.Equal(HttpStatusCode.Forbidden, (await gerente.Navegador.EnviarAsync("GET", $"/versiones?ambito=empresa&empresaId={EmpresaA}")).Estado);
            Assert.Equal(HttpStatusCode.Forbidden, (await cajero.Navegador.EnviarAsync("GET", $"/versiones?ambito=empresa&empresaId={EmpresaA}")).Estado);

            // Por sucursal: el dueño ve las de su empresa (estado nulo si no informó), nunca la de B; el gerente de S1, 403.
            var todas = await dueno.Navegador.EnviarAsync("GET", $"/versiones/2/sucursales?ambito=empresa&empresaId={EmpresaA}");
            Assert.Equal(HttpStatusCode.OK, todas.Estado);
            var filas = todas.Cuerpo.GetProperty("elementos").EnumerateArray().ToDictionary(e => e.GetProperty("sucursalId").GetString()!);
            Assert.Equal(("activa", "Sucursal Uno"), (filas[S1.ToString()].GetProperty("estado").GetString(), filas[S1.ToString()].GetProperty("nombre").GetString()));
            Assert.Equal(("rechazada", "cat.version.ficticia: motivo 688"), (filas[S2.ToString()].GetProperty("estado").GetString(), filas[S2.ToString()].GetProperty("motivo").GetString()));
            Assert.DoesNotContain(SucursalB.ToString(), todas.Cuerpo.GetRawText(), StringComparison.Ordinal);
            Assert.Equal(HttpStatusCode.Forbidden, (await gerente.Navegador.EnviarAsync("GET", $"/versiones/2/sucursales?ambito=empresa&empresaId={EmpresaA}")).Estado);
            var una = await dueno.Navegador.EnviarAsync("GET", $"/versiones/1/sucursales?ambito=empresa&empresaId={EmpresaA}");
            Assert.All(una.Cuerpo.GetProperty("elementos").EnumerateArray(), e => Assert.Equal(JsonValueKind.Null, e.GetProperty("estado").ValueKind));

            // Versión inexistente o de otra empresa: 404; de otra organización: 404 core.no_existe.
            var inexistente = await dueno.Navegador.EnviarAsync("GET", $"/versiones/99/sucursales?ambito=empresa&empresaId={EmpresaA}");
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (inexistente.Estado, Codigo(inexistente)));
            Assert.Equal(HttpStatusCode.NotFound, (await duenoB.Navegador.EnviarAsync("GET", $"/versiones/2/sucursales?ambito=empresa&empresaId={EmpresaB}")).Estado);
            Assert.Equal("core.no_existe", Codigo(await duenoB.Navegador.EnviarAsync("GET", $"/versiones/2/sucursales?ambito=empresa&empresaId={EmpresaA}")));
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT737_4a_sin_version_publicada_la_base_es_nula_y_todo_el_borrador_son_altas_con_proporcion_uno()
    {
        var (c, archivo) = await MontarAsync();
        await using var central = c;
        try
        {
            var dueno = await CuentaAsync(c, OrganizacionA, "dueno.737a@ficticia.invalid", administra: true);
            Assert.Equal(0L, await ContarAsync(c, "SELECT COUNT(*) FROM syn_version_publicada"));

            var r = await dueno.Navegador.EnviarAsync("GET", Diferencias(EmpresaA));
            Assert.Equal(HttpStatusCode.OK, r.Estado);
            Assert.Equal(JsonValueKind.Null, r.Cuerpo.GetProperty("base").ValueKind);
            var cat = r.Cuerpo.GetProperty("cat");
            // Punto alcanzado: hay precios en el borrador (2 de la ficha más los de volumen) y todos son pares sin precio anterior.
            Assert.Equal(Volumen + 2, cat.GetProperty("pagina").GetProperty("totalPrecios").GetInt32());
            Assert.All(cat.GetProperty("precios").EnumerateArray(), p => Assert.Equal(JsonValueKind.Null, p.GetProperty("anterior").ValueKind));
            // Sin base nada «sin cambio» del lado de la base: la fracción es 1.0000 (cada par aparece), nunca un 0 que diga «no cambió».
            Assert.Equal(1.0000m, cat.GetProperty("proporcionDePreciosQueCambian").GetDecimal());
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT737_4b_sin_cat_costo_consultar_no_salen_costos_ni_margenes_en_la_respuesta_ni_en_los_conteos()
    {
        var (c, archivo) = await MontarAsync();
        await using var central = c;
        try
        {
            var dueno = await CuentaAsync(c, OrganizacionA, "dueno.737b@ficticia.invalid", administra: true);
            var publicador = await CuentaAsync(c, OrganizacionA, "publicador.737b@ficticia.invalid", administra: false);
            await AsignarAsync(c, publicador.UsuarioId, "empresa", EmpresaA, "syn.version.publicar");
            Assert.Equal(1, await PublicarAsync(c, "Base 737"));

            // Después de la base: solo cambian un costo (C1) y aparece un margen mínimo con un porcentaje distintivo.
            _ = await c.EjecutarSqlAsync($"UPDATE cat_concepto SET costo_referencia = 61.7342 WHERE id = {Bin(C1)}");
            _ = await c.EjecutarSqlAsync(
                "INSERT INTO cat_margen_minimo (id, empresa_id, concepto_id, categoria_id, porcentaje, creado_en) VALUES "
                + $"(UUID_TO_BIN('00000000-0000-7000-8000-000000737001'), {Bin(EmpresaA)}, {Bin(C1)}, NULL, 37.4219, {Ahora})");

            var conCosto = await dueno.Navegador.EnviarAsync("GET", Diferencias(EmpresaA));
            Assert.Equal(HttpStatusCode.OK, conCosto.Estado);
            Assert.Equal((1, 1, 0), Resumen(Seccion(conCosto.Cuerpo, "cat"))); // el margen es una alta y el costo de C1 un cambio

            var sinCosto = await publicador.Navegador.EnviarAsync("GET", Diferencias(EmpresaA));
            Assert.Equal(HttpStatusCode.OK, sinCosto.Estado);
            Assert.Equal((0, 0, 0), Resumen(Seccion(sinCosto.Cuerpo, "cat")));
            var texto = sinCosto.Cuerpo.GetRawText();
            foreach (var prohibido in new[] { "61.7342", "37.4219", "costoReferencia", "margen" })
            {
                Assert.DoesNotContain(prohibido, texto, StringComparison.OrdinalIgnoreCase);
            }

            Assert.Equal(conCosto.Cuerpo.GetProperty("huellaDelBorrador").GetString(), sinCosto.Cuerpo.GetProperty("huellaDelBorrador").GetString());
        }
        finally
        {
            File.Delete(archivo);
        }
    }
}
