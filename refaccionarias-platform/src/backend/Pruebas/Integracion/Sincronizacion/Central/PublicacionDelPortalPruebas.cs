using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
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
/// Sección de versión solo de pruebas (IT-701): su bloque cambia de <c>v1</c> a <c>v2</c> a partir de la llamada <see cref="CambiarDesde"/>. Así se ve si
/// publicar guarda la misma exportación sobre la que comparó la huella (mutación 2). Sin <see cref="CambiarDesde"/>, siempre igual.
/// </summary>
internal sealed class SeccionCambianteDePrueba : ISeccionDeVersion
{
    private int _llamadas;

    public int Llamadas => Volatile.Read(ref _llamadas);

    public int? CambiarDesde { get; set; }

    public string Ambito => "empresa";

    public Task<BloqueDeVersion> ExportarAsync(Guid empresaId, CancellationToken cancelacion)
    {
        var llamada = Interlocked.Increment(ref _llamadas) - 1;
        var v = CambiarDesde is { } desde && llamada >= desde ? 2 : 1;
        return Task.FromResult(new BloqueDeVersion("empresa", "{\"seccion\":\"prueba701\",\"v\":" + v.ToString(CultureInfo.InvariantCulture) + "}"));
    }

    public Task<IReadOnlyList<string>> ValidarAsync(BloqueDeVersion bloque, CancellationToken cancelacion) => Task.FromResult<IReadOnlyList<string>>([]);

    public Task ActivarAsync(BloqueDeVersion bloque, CancellationToken cancelacion) => Task.CompletedTask;
}

/// <summary>
/// IT-701 (enmienda de la política de precios E3 y E5, §(3) F2; DEC-282, DEC-284; SPEC-SYN-002 §8.5; SPEC-SYN-003 §6 y §7.3): publicar y restaurar desde el
/// portal con la huella del borrador. Por HTTP, con dos organizaciones, una clave de firma generada al correr y datos ficticios. Cubre las ocho mutaciones
/// de la ficha. Literales propios (L4).
/// </summary>
public sealed class PublicacionDelPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Ahora = "UTC_TIMESTAMP(3)";
    private const string Mxn = "00000000-0000-7000-8000-000000d10001";
    private static readonly Guid OrganizacionA = EscenarioDeSesion.OrganizacionId;
    private static readonly Guid EmpresaA = EscenarioDeSesion.EmpresaId;
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid S2 = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid OrganizacionB = Guid.Parse("00000000-0000-7000-8000-0000007010b1");
    private static readonly Guid EmpresaB = Guid.Parse("00000000-0000-7000-8000-0000007010b2");
    private static readonly Guid SucursalB = Guid.Parse("00000000-0000-7000-8000-0000007010b3");
    private static readonly Guid Unidad = Guid.Parse("00000000-0000-7000-8000-000000701001");
    private static readonly Guid Lista = Guid.Parse("00000000-0000-7000-8000-000000701002");
    private static readonly Guid C1 = Guid.Parse("00000000-0000-7000-8000-000000701011");
    private static readonly Guid P1 = Guid.Parse("00000000-0000-7000-8000-000000701021");

    private sealed record Cuenta(NavegadorDePortal Navegador, Guid UsuarioId, byte[] Secreto);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static TestServer Servidor(EscenarioCentral c) => (TestServer)c.Servicios.GetRequiredService<IServer>();

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    private static async Task<long> ContarAsync(EscenarioCentral c, string sql) => Convert.ToInt64(await c.EscalarAsync(sql), CultureInfo.InvariantCulture);

    private static Task<long> ContadorAsync(EscenarioCentral c) => ContarAsync(c, $"SELECT COALESCE(MAX(ultimo), 0) FROM syn_version_contador WHERE empresa_id = {Bin(EmpresaA)} AND ambito = 'empresa'");

    private static Task<long> PublicadasAsync(EscenarioCentral c) => ContarAsync(c, $"SELECT COUNT(*) FROM syn_version_publicada WHERE empresa_id = {Bin(EmpresaA)}");

    private static string Publicar(Guid empresa) => $"/versiones?empresaId={empresa}";

    private static string Diferencias(Guid empresa) => $"/versiones/borrador/diferencias?ambito=empresa&empresaId={empresa}";

    private static string Restaurar(long numero, Guid empresa) => $"/versiones/{numero}/restaurar?ambito=empresa&empresaId={empresa}";

    private async Task<(EscenarioCentral Central, string Archivo, SeccionCambianteDePrueba Seccion)> MontarAsync()
    {
        using var clave = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var archivo = Path.Combine(Path.GetTempPath(), "it701-" + Guid.NewGuid().ToString("N") + ".pem");
        await File.WriteAllTextAsync(archivo, clave.ExportPkcs8PrivateKeyPem());
        var seccion = new SeccionCambianteDePrueba();
        var c = await EscenarioCentral.CrearAsync(
            MySql, RutaDeMigracionesDelProducto,
            ajustes: new Dictionary<string, string?>
            {
                ["Plataforma:Portal:IteracionesContrasena"] = "1000",
                ["Plataforma:Sincronizacion:Versiones:ArchivoDeClaveDeFirma"] = archivo,
            },
            servicios: s => s.AddSingleton<ISeccionDeVersion>(seccion));
        string[] sentencias =
        [
            $"INSERT INTO core_organizacion (id, nombre, creado_en) VALUES ({Bin(OrganizacionB)}, 'Organización Ficticia B', {Ahora})",
            $"INSERT INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES ({Bin(EmpresaB)}, {Bin(OrganizacionB)}, 'Empresa Ficticia B', 'EMPB', 'USD', 'UTC', 1, {Ahora})",
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(SucursalB)}, {Bin(EmpresaB)}, 'B1', 'Ajena Ficticia', {Ahora})",
            $"INSERT INTO cat_unidad_medida (id, empresa_id, clave, nombre, activo, creado_en) VALUES ({Bin(Unidad)}, {Bin(EmpresaA)}, 'PZA', 'Pieza ficticia', 1, {Ahora})",
            $"INSERT INTO cat_lista_precio (id, empresa_id, clave, nombre, moneda_id, incluye_impuesto, activa, creado_en) VALUES ({Bin(Lista)}, {Bin(EmpresaA)}, 'GEN', 'Lista ficticia', UUID_TO_BIN('{Mxn}'), 1, 1, {Ahora})",
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, unidad_medida_id, maneja_existencias, estado, creado_en) VALUES "
            + $"({Bin(C1)}, {Bin(EmpresaA)}, 'producto', 'FIC-701-1', 'Pieza uno ficticia', {Bin(Unidad)}, 1, 'activo', {Ahora})",
            "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, estado, creado_en) VALUES "
            + $"({Bin(P1)}, {Bin(EmpresaA)}, {Bin(C1)}, {Bin(Lista)}, 120.40, '2026-11-01 06:00:00.000', 'activo', {Ahora})",
        ];
        foreach (var sql in sentencias)
        {
            _ = await c.EjecutarSqlAsync(sql);
        }

        return (c, archivo, seccion);
    }

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, Guid organizacion, string correo, bool administra = true)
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
        return new Cuenta(n, usuario, secreto);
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

    private static async Task<string> HuellaAsync(NavegadorDePortal n, Guid empresa)
    {
        var r = await n.EnviarAsync("GET", Diferencias(empresa));
        Assert.Equal(HttpStatusCode.OK, r.Estado);
        return r.Cuerpo.GetProperty("huellaDelBorrador").GetString()!;
    }

    /// <summary>La huella recalculada aquí, con su propia cuenta (L4), sobre las partes guardadas de la versión: debe ser la guardada.</summary>
    private static async Task<string> HuellaDeLasPartesAsync(EscenarioCentral c, long numero)
    {
        var texto = new StringBuilder("empresa\n");
        var partes = Convert.ToInt32(await c.EscalarAsync(
            $"SELECT COUNT(*) FROM syn_version_publicada_parte p JOIN syn_version_publicada v ON v.id = p.version_id WHERE v.empresa_id = {Bin(EmpresaA)} AND v.ambito = 'empresa' AND v.numero = {numero}"),
            CultureInfo.InvariantCulture);
        for (var i = 1; i <= partes; i++)
        {
            var fila = (string)(await c.EscalarAsync(
                "SELECT CONCAT(p.ambito, ':', LOWER(HEX(p.resumen))) FROM syn_version_publicada_parte p JOIN syn_version_publicada v ON v.id = p.version_id "
                + $"WHERE v.empresa_id = {Bin(EmpresaA)} AND v.ambito = 'empresa' AND v.numero = {numero} AND p.numero = {i}"))!;
            _ = texto.Append(fila).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto.ToString())));
    }

    private static Task<object?> HuellaGuardadaAsync(EscenarioCentral c, long numero) =>
        c.EscalarAsync($"SELECT LOWER(HEX(huella_borrador)) FROM syn_version_publicada WHERE empresa_id = {Bin(EmpresaA)} AND ambito = 'empresa' AND numero = {numero}");

    [Fact(Timeout = 300_000)]
    public async Task IT701_E5_publicar_con_la_huella_repetir_borrador_que_cambio_faltantes_y_alcance()
    {
        var (c, archivo, _) = await MontarAsync();
        await using var central = c;
        try
        {
            var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
            var duenoB = await CuentaAsync(c, OrganizacionB, "dueno.b@ficticia.invalid");
            var gerente = await CuentaAsync(c, OrganizacionA, "gerente.s1@ficticia.invalid", administra: false);
            await AsignarAsync(c, gerente.UsuarioId, "sucursal", S1, "syn.version.publicar");

            // Publicar con la huella del GET: 201 con la forma exacta de un elemento de GET /versiones (contrato de IT-707) y la huella guardada.
            var huella1 = await HuellaAsync(dueno.Navegador, EmpresaA);
            var r1 = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "  Precios de diciembre ficticios  ", huellaDelBorrador = huella1 });
            Assert.True(r1.Estado == HttpStatusCode.Created, $"{(int)r1.Estado}: {r1.Cuerpo}");
            Assert.Equal(
                ["numero", "nota", "tamano", "restauradaDe", "publicadaEn", "publicadaPor"],
                r1.Cuerpo.EnumerateObject().Select(p => p.Name).ToArray());
            Assert.Equal((1L, "Precios de diciembre ficticios", dueno.UsuarioId.ToString()), (
                r1.Cuerpo.GetProperty("numero").GetInt64(), r1.Cuerpo.GetProperty("nota").GetString(), r1.Cuerpo.GetProperty("publicadaPor").GetString()));
            Assert.Equal(JsonValueKind.Null, r1.Cuerpo.GetProperty("restauradaDe").ValueKind);
            Assert.True(r1.Cuerpo.GetProperty("tamano").GetInt64() > 0);
            Assert.Equal(huella1, await HuellaGuardadaAsync(c, 1));
            Assert.Equal(huella1, await HuellaDeLasPartesAsync(c, 1));
            var lista = await dueno.Navegador.EnviarAsync("GET", $"/versiones?ambito=empresa&empresaId={EmpresaA}");
            Assert.Equal(r1.Cuerpo.GetRawText(), lista.Cuerpo.GetProperty("datos")[0].GetRawText());
            Assert.Equal(1L, await ContarAsync(c, $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'version' AND accion = 'publicar' AND usuario_id = {Bin(dueno.UsuarioId)} AND valores_nuevos LIKE '%{huella1}%'"));

            // Repetir: 200 con la misma versión, sin número (mutación 3).
            var repetida = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Otra nota", huellaDelBorrador = huella1 });
            Assert.Equal(HttpStatusCode.OK, repetida.Estado);
            Assert.Equal(r1.Cuerpo.GetRawText(), repetida.Cuerpo.GetRawText());
            Assert.Equal((1L, 1L), (await ContadorAsync(c), await PublicadasAsync(c)));

            // Un precio cambia entre el GET y el POST: 409 explícito (mutaciones 1 y 7), sin número, versión ni bitácora.
            _ = await c.EjecutarSqlAsync($"UPDATE cat_precio SET importe = 150.00 WHERE id = {Bin(P1)}");
            var huella2 = await HuellaAsync(dueno.Navegador, EmpresaA);
            Assert.NotEqual(huella1, huella2);
            _ = await c.EjecutarSqlAsync($"UPDATE cat_precio SET importe = 151.00 WHERE id = {Bin(P1)}");
            var bitacora = await ContarAsync(c, "SELECT COUNT(*) FROM core_bitacora");
            var cambio = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Tarde", huellaDelBorrador = huella2 });
            Assert.Equal((HttpStatusCode.Conflict, "syn.version.borrador_cambio"), (cambio.Estado, Codigo(cambio)));
            Assert.Equal((1L, 1L, bitacora), (await ContadorAsync(c), await PublicadasAsync(c), await ContarAsync(c, "SELECT COUNT(*) FROM core_bitacora")));

            // De vuelta al borrador revisado: la 2. Repetir ahora devuelve la 2 (la ÚLTIMA, mutación 4) y la huella de la 1 ya no es repetición.
            _ = await c.EjecutarSqlAsync($"UPDATE cat_precio SET importe = 150.00 WHERE id = {Bin(P1)}");
            var r2 = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Segunda ficticia", huellaDelBorrador = huella2 });
            Assert.Equal((HttpStatusCode.Created, 2L), (r2.Estado, r2.Cuerpo.GetProperty("numero").GetInt64()));
            var otraVez = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Segunda otra vez", huellaDelBorrador = huella2 });
            Assert.Equal((HttpStatusCode.OK, 2L), (otraVez.Estado, otraVez.Cuerpo.GetProperty("numero").GetInt64()));
            Assert.Equal(HttpStatusCode.Conflict, (await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Vieja", huellaDelBorrador = huella1 })).Estado);
            Assert.Equal((2L, 2L), (await ContadorAsync(c), await PublicadasAsync(c)));

            // Mutación 8: la última huella de OTRA empresa (B, con números mayores) no es una repetición para A.
            await using (var alcance = c.Servicios.CreateAsyncScope())
            {
                var deB = new SesionDelPortal(OrganizacionB, EmpresaB, duenoB.UsuarioId);
                var caso = alcance.ServiceProvider.GetRequiredService<PublicarVersion>();
                for (var i = 0; i < 3; i++)
                {
                    Assert.True((await caso.EjecutarAsync(deB, "empresa", "De B", CancellationToken.None)).EsCorrecto);
                }
            }

            var huellaB = await HuellaAsync(duenoB.Navegador, EmpresaB);
            var ajena = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Con la de B", huellaDelBorrador = huellaB });
            Assert.Equal((HttpStatusCode.Conflict, "syn.version.borrador_cambio"), (ajena.Estado, Codigo(ajena)));
            Assert.DoesNotContain(duenoB.UsuarioId.ToString(), ajena.Cuerpo.GetRawText(), StringComparison.Ordinal);

            // Faltantes (dos sucursales con el mismo prefijo de serie): 422 no_publicable sin número, antes que comparar la huella; datos inválidos: 422.
            _ = await c.EjecutarSqlAsync(
                "INSERT INTO core_serie_folio (id, empresa_id, sucursal_id, tipo_documento, prefijo, siguiente, longitud, creado_en) VALUES "
                + $"(UUID_TO_BIN(UUID()), {Bin(EmpresaA)}, {Bin(S1)}, 'ven.nota', 'FIC', 1, 6, {Ahora}), (UUID_TO_BIN(UUID()), {Bin(EmpresaA)}, {Bin(S2)}, 'ven.nota', 'FIC', 1, 6, {Ahora})");
            var faltantes = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Con faltantes", huellaDelBorrador = huella1 });
            Assert.Equal(((HttpStatusCode)422, "syn.version.no_publicable"), (faltantes.Estado, Codigo(faltantes)));
            Assert.Equal((2L, 2L), (await ContadorAsync(c), await PublicadasAsync(c)));
            _ = await c.EjecutarSqlAsync($"DELETE FROM core_serie_folio WHERE empresa_id = {Bin(EmpresaA)} AND prefijo = 'FIC'");
            var sinHuella = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Sin huella" });
            Assert.Equal(((HttpStatusCode)422, "huellaDelBorrador"), (sinHuella.Estado, sinHuella.Cuerpo.GetProperty("detalle")[0].GetProperty("campo").GetString()));
            Assert.Equal((HttpStatusCode)422, (await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = " ", huellaDelBorrador = huella2 })).Estado);
            Assert.Equal((HttpStatusCode)422, (await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "otro", nota = "X", huellaDelBorrador = huella2 })).Estado);

            // Alcance: el gerente con alcance de sucursal, 403; el empresaId de otra organización, 404, en publicar y en restaurar.
            var delGerente = await gerente.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Gerente", huellaDelBorrador = huella2 });
            Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (delGerente.Estado, Codigo(delGerente)));
            var restauraGerente = await gerente.Navegador.EnviarAsync("POST", Restaurar(1, EmpresaA), new { nota = "Gerente" });
            Assert.Equal((HttpStatusCode.Forbidden, "core.permiso.denegado"), (restauraGerente.Estado, Codigo(restauraGerente)));
            var deOtra = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaB), new { ambito = "empresa", nota = "Ajena", huellaDelBorrador = huellaB });
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (deOtra.Estado, Codigo(deOtra)));
            Assert.Equal("core.no_existe", Codigo(await dueno.Navegador.EnviarAsync("POST", Restaurar(1, EmpresaB), new { nota = "Ajena" })));
            Assert.Equal("core.no_existe", Codigo(await duenoB.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Ajena", huellaDelBorrador = huella2 })));
            Assert.Equal(3L, await ContarAsync(c, $"SELECT COUNT(*) FROM syn_version_publicada WHERE empresa_id = {Bin(EmpresaB)}"));

            // Mutación 5: pasado el plazo, publicar y restaurar piden repetir el segundo factor y no escriben nada.
            c.Reloj.Avanzar(TimeSpan.FromMinutes(11));
            _ = await c.EjecutarSqlAsync($"UPDATE cat_precio SET importe = 175.00 WHERE id = {Bin(P1)}");
            var huella3 = await HuellaAsync(dueno.Navegador, EmpresaA);
            var sinFactor = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Sin factor", huellaDelBorrador = huella3 });
            Assert.Equal((HttpStatusCode.Forbidden, "portal.sesion.confirmar"), (sinFactor.Estado, Codigo(sinFactor)));
            Assert.Equal("portal.sesion.confirmar", Codigo(await dueno.Navegador.EnviarAsync("POST", Restaurar(1, EmpresaA), new { nota = "Sin factor" })));
            Assert.Equal((2L, 2L), (await ContadorAsync(c), await PublicadasAsync(c)));
            Assert.Equal(HttpStatusCode.OK, (await dueno.Navegador.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(dueno.Secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
            Assert.Equal(HttpStatusCode.Created, (await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Con factor", huellaDelBorrador = huella3 })).Estado);
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT701_E5_dos_POST_simultaneos_con_la_misma_huella_dan_un_solo_numero()
    {
        var (c, archivo, _) = await MontarAsync();
        await using var central = c;
        try
        {
            var cuentas = new List<Cuenta>();
            for (var i = 0; i < 3; i++)
            {
                cuentas.Add(await CuentaAsync(c, OrganizacionA, $"dueno{i}.a@ficticia.invalid"));
            }

            // Mutación 6: si la repetición se comprobara antes de bloquear el contador, dos POST a la vez crearían dos números con la misma huella.
            for (var vuelta = 1; vuelta <= 4; vuelta++)
            {
                _ = await c.EjecutarSqlAsync($"UPDATE cat_precio SET importe = {200 + vuelta}.37 WHERE id = {Bin(P1)}");
                var huella = await HuellaAsync(cuentas[0].Navegador, EmpresaA);
                var respuestas = await Task.WhenAll(cuentas.Select(cuenta =>
                    cuenta.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Simultánea ficticia", huellaDelBorrador = huella })));
                Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
                Assert.Equal(cuentas.Count - 1, respuestas.Count(r => r.Estado == HttpStatusCode.OK));
                Assert.Single(respuestas.Select(r => r.Cuerpo.GetProperty("numero").GetInt64()).Distinct());
                Assert.Equal(((long)vuelta, (long)vuelta), (await ContadorAsync(c), await PublicadasAsync(c)));
            }
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT701_E3_la_huella_guardada_es_la_de_la_misma_exportacion_que_se_publica()
    {
        var (c, archivo, seccion) = await MontarAsync();
        await using var central = c;
        try
        {
            var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");

            // La sección de prueba cambia a partir de la segunda exportación desde aquí: el GET ve v1 y el POST exporta v1 una sola vez (mutación 2:
            // una segunda exportación guardaría v2 con la huella de v1).
            seccion.CambiarDesde = seccion.Llamadas + 2;
            var huella = await HuellaAsync(dueno.Navegador, EmpresaA);
            var r = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Una sola lectura", huellaDelBorrador = huella });
            Assert.True(r.Estado == HttpStatusCode.Created, $"{(int)r.Estado}: {r.Cuerpo}");
            Assert.Equal(1L, await ContarAsync(c, "SELECT COUNT(*) FROM syn_version_publicada_parte WHERE contenido = '{\"seccion\":\"prueba701\",\"v\":1}'"));
            Assert.Equal(0L, await ContarAsync(c, "SELECT COUNT(*) FROM syn_version_publicada_parte WHERE contenido LIKE '%prueba701\",\"v\":2%'"));
            Assert.Equal((huella, huella), ((string?)await HuellaGuardadaAsync(c, 1), await HuellaDeLasPartesAsync(c, 1)));
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT701_E5_restaurar_publica_un_numero_nuevo_con_las_partes_de_n_y_las_diferencias_muestran_lo_deshecho()
    {
        var (c, archivo, _) = await MontarAsync();
        await using var central = c;
        try
        {
            var dueno = await CuentaAsync(c, OrganizacionA, "dueno.a@ficticia.invalid");
            var huella1 = await HuellaAsync(dueno.Navegador, EmpresaA);
            Assert.Equal(HttpStatusCode.Created, (await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Primera", huellaDelBorrador = huella1 })).Estado);
            _ = await c.EjecutarSqlAsync($"UPDATE cat_precio SET importe = 150.00 WHERE id = {Bin(P1)}");
            var huella2 = await HuellaAsync(dueno.Navegador, EmpresaA);
            Assert.Equal(HttpStatusCode.Created, (await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Segunda", huellaDelBorrador = huella2 })).Estado);

            // Restaurar la 1: la 3, con las partes de la 1 y su huella (D2); el borrador no cambia.
            var r = await dueno.Navegador.EnviarAsync("POST", Restaurar(1, EmpresaA), new { nota = "Deshacer ficticio" });
            Assert.True(r.Estado == HttpStatusCode.Created, $"{(int)r.Estado}: {r.Cuerpo}");
            Assert.Equal(
                ["numero", "nota", "tamano", "restauradaDe", "publicadaEn", "publicadaPor"],
                r.Cuerpo.EnumerateObject().Select(p => p.Name).ToArray());
            Assert.Equal((3L, 1L, "Deshacer ficticio"), (r.Cuerpo.GetProperty("numero").GetInt64(), r.Cuerpo.GetProperty("restauradaDe").GetInt64(), r.Cuerpo.GetProperty("nota").GetString()));
            Assert.Equal(0L, await ContarAsync(c,
                "SELECT COUNT(*) FROM syn_version_publicada_parte a JOIN syn_version_publicada va ON va.id = a.version_id AND va.numero = 1 "
                + "LEFT JOIN (syn_version_publicada_parte b JOIN syn_version_publicada vb ON vb.id = b.version_id AND vb.numero = 3) ON b.numero = a.numero AND b.resumen = a.resumen "
                + $"WHERE va.empresa_id = {Bin(EmpresaA)} AND b.version_id IS NULL"));
            Assert.Equal(huella1, await HuellaGuardadaAsync(c, 3));
            Assert.Equal(1L, await ContarAsync(c, $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'version' AND accion = 'restaurar' AND valores_nuevos LIKE '%{huella1}%'"));
            Assert.Equal("150.0000", Convert.ToDecimal(await c.EscalarAsync($"SELECT importe FROM cat_precio WHERE id = {Bin(P1)}"), CultureInfo.InvariantCulture).ToString("0.0000", CultureInfo.InvariantCulture));

            // Las diferencias siguientes, contra la 3, muestran el cambio que se deshizo (120.40 → 150.00) con la huella de la 2.
            var dif = await dueno.Navegador.EnviarAsync("GET", Diferencias(EmpresaA));
            Assert.Equal((3L, huella2), (dif.Cuerpo.GetProperty("base").GetProperty("numero").GetInt64(), dif.Cuerpo.GetProperty("huellaDelBorrador").GetString()));
            var precio = Assert.Single(dif.Cuerpo.GetProperty("cat").GetProperty("precios").EnumerateArray());
            Assert.Equal((120.40m, 150.00m), (precio.GetProperty("anterior").GetDecimal(), precio.GetProperty("nuevo").GetDecimal()));

            // D3: restaurar otra vez la 1 devuelve la 3 (200) sin número; D2: un borrador igual a lo restaurado también.
            var otra = await dueno.Navegador.EnviarAsync("POST", Restaurar(1, EmpresaA), new { nota = "Deshacer otra vez" });
            Assert.Equal((HttpStatusCode.OK, 3L), (otra.Estado, otra.Cuerpo.GetProperty("numero").GetInt64()));
            _ = await c.EjecutarSqlAsync($"UPDATE cat_precio SET importe = 120.40 WHERE id = {Bin(P1)}");
            var igual = await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Igual", huellaDelBorrador = await HuellaAsync(dueno.Navegador, EmpresaA) });
            Assert.Equal((HttpStatusCode.OK, 3L), (igual.Estado, igual.Cuerpo.GetProperty("numero").GetInt64()));
            Assert.Equal((3L, 3L), (await ContadorAsync(c), await PublicadasAsync(c)));

            // Restaurar la 2 sí crea la 4; un número que no existe, 404 core.no_existe; nota vacía, 422.
            var cuatro = await dueno.Navegador.EnviarAsync("POST", Restaurar(2, EmpresaA), new { nota = "Volver a la segunda" });
            Assert.Equal((HttpStatusCode.Created, 4L, 2L), (cuatro.Estado, cuatro.Cuerpo.GetProperty("numero").GetInt64(), cuatro.Cuerpo.GetProperty("restauradaDe").GetInt64()));
            var noExiste = await dueno.Navegador.EnviarAsync("POST", Restaurar(99, EmpresaA), new { nota = "No existe" });
            Assert.Equal((HttpStatusCode.NotFound, "core.no_existe"), (noExiste.Estado, Codigo(noExiste)));
            Assert.Equal((HttpStatusCode)422, (await dueno.Navegador.EnviarAsync("POST", Restaurar(2, EmpresaA), new { nota = "" })).Estado);
            Assert.Equal((4L, 4L), (await ContadorAsync(c), await PublicadasAsync(c)));
        }
        finally
        {
            File.Delete(archivo);
        }
    }

    [Fact(Timeout = 300_000)]
    public async Task IT737_2_publicar_y_restaurar_topan_el_cuerpo_en_8192_bytes_en_el_metadato_de_la_ruta()
    {
        var (c, archivo, _) = await MontarAsync();
        await using var central = c;
        try
        {
            // El servidor de pruebas no aplica el tope (D1 de la ficha; como IT-712): el 413 real lo da Kestrel y aquí un cuerpo de 8,300 espacios
            // respondería 2xx. Se lee, entonces, el metadato de las dos rutas, con literales propios (L4), una sola vez cada una.
            var endpoints = c.Servicios.GetServices<EndpointDataSource>().SelectMany(f => f.Endpoints).OfType<RouteEndpoint>().ToList();
            foreach (var patron in new[] { "/api/v1/portal/versiones", "/api/v1/portal/versiones/{numero:long}/restaurar" })
            {
                var ruta = Assert.Single(endpoints, e => e.RoutePattern.RawText == patron && e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods.Contains("POST"));
                Assert.Equal(8192L, Assert.Single(ruta.Metadata.GetOrderedMetadata<IRequestSizeLimitMetadata>()).MaxRequestBodySize);
            }

            // Punto alcanzado: las rutas están montadas y atienden (un cuerpo dentro del tope crea la versión).
            var dueno = await CuentaAsync(c, OrganizacionA, "dueno.737@ficticia.invalid");
            var huella = await HuellaAsync(dueno.Navegador, EmpresaA);
            Assert.Equal(HttpStatusCode.Created, (await dueno.Navegador.EnviarAsync("POST", Publicar(EmpresaA), new { ambito = "empresa", nota = "Base 737", huellaDelBorrador = huella })).Estado);
            Assert.Equal(1L, await PublicadasAsync(c));
        }
        finally
        {
            File.Delete(archivo);
        }
    }
}
