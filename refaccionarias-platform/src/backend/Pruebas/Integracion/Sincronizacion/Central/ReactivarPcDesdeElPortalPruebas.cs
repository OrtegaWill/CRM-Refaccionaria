using System.Collections.Concurrent;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion.Portal;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio.Portal;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>La licencia de la sucursal en las pruebas de IT-691: llena o no, y los lugares por los que se preguntó.</summary>
public sealed class LicenciaDePrueba
{
    public bool Llena { get; set; }

    public ConcurrentQueue<LugarDelAlta> Lugares { get; } = new();
}

/// <summary>Sustituye a <see cref="ILicencias"/> en la sucursal: tope de PCs lleno a voluntad, con el código literal del contrato (L4).</summary>
internal sealed class LicenciasDePrueba(LicenciaDePrueba estado) : ILicencias
{
    public Task<Resultado> PuedeAgregarAsync(string codigo, LugarDelAlta lugar, bool repone, CancellationToken cancelacion)
    {
        if (codigo == "pcs")
        {
            estado.Lugares.Enqueue(lugar);
        }

        return Task.FromResult(estado.Llena && codigo == "pcs"
            ? Resultado.Fallo(new ErrorRegla("core.licencia.tope_alcanzado", "Tope de prueba."))
            : Resultado.Correcto());
    }

    public Task<Resultado> ModuloContratadoAsync(string modulo, LugarDelAlta lugar, CancellationToken cancelacion) => Task.FromResult(Resultado.Correcto());
}

/// <summary>
/// IT-691 (SPEC-SYN-002 §10, SPEC-SYN-003 §6; DEC-280, DEC-281): tronco de órdenes del portal y <c>reactivarPc</c>. Central y sucursal en dos bases;
/// la PC llega a la copia del central por su evento. Cubre las mutaciones 1 a 8 de la ficha. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ReactivarPcDesdeElPortalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Contrasena = "una frase de prueba bien larga";
    private const string Resumen = "5e3a91c7d2b8406f5e3a91c7d2b8406f5e3a91c7d2b8406f5e3a91c7d2b8406f";
    private static readonly Guid S1 = EscenarioDeSesion.SucursalId;
    private static readonly Guid Solicitante = Guid.Parse("00000000-0000-7000-8000-0000006910c1");

    private sealed class Montaje(SucursalEnlazada e, PcDePrueba pc, LicenciaDePrueba licencia, Cuenta dueno) : IAsyncDisposable
    {
        public SucursalEnlazada E { get; } = e;

        public PcDePrueba Pc { get; } = pc;

        public LicenciaDePrueba Licencia { get; } = licencia;

        public Cuenta Dueno { get; } = dueno;

        public NavegadorDePortal A => Dueno.Navegador;

        public EscenarioCentral C => E.Central;

        public async ValueTask DisposeAsync()
        {
            Pc.Dispose();
            await E.DisposeAsync();
        }
    }

    private sealed record Cuenta(NavegadorDePortal Navegador, Guid UsuarioId, byte[] Secreto);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Codigo((HttpStatusCode, JsonElement Cuerpo, EncabezadosDeRespuesta) r) => r.Cuerpo.GetProperty("codigo").GetString()!;

    /// <summary>S1 enlazada con una PC activa ya en la copia del central, la licencia de prueba y la cuenta del dueño de la organización con su segundo factor.</summary>
    private async Task<Montaje> MontarAsync(bool suspendida)
    {
        var licencia = new LicenciaDePrueba();
        var e = await SucursalEnlazada.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Portal:IteracionesContrasena"] = "1000" },
            serviciosSucursal: s =>
            {
                s.AddScoped<ILicencias>(_ => new LicenciasDePrueba(licencia));

                // Hasta que SincronizacionModulo la registre (archivo compartido, al final de la ficha), la prueba la agrega una sola vez.
                if (!s.Any(d => d.ServiceType == typeof(IOrdenDelCentral) && d.ImplementationType == typeof(ReactivarPcPorOrden)))
                {
                    s.AddScoped<IOrdenDelCentral, ReactivarPcPorOrden>();
                }
            });
        var token = await e.Sucursal.AdministradorAsync();
        var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-691");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(S1);
        var dueno = await CuentaAsync(e.Central, "dueno.691@ficticia.invalid");
        licencia.Lugares.Clear(); // El alta de la PC también preguntó; solo cuenta lo que sigue.
        var m = new Montaje(e, pc, licencia, dueno);
        if (suspendida)
        {
            Assert.Equal(HttpStatusCode.Accepted, (await m.A.EnviarAsync("POST", $"/pcs/{pc.Id}/suspender")).Estado);
            await SincronizarAsync(m);
            Assert.Equal("suspendida", await EstadoEnCentralAsync(m));
            Assert.Equal("suspendida", await EstadoEnSucursalAsync(m));
        }

        return m;
    }

    private static async Task<Cuenta> CuentaAsync(EscenarioCentral c, string correo)
    {
        await using var alcance = c.Servicios.CreateAsyncScope();
        var emitida = await alcance.ServiceProvider.GetRequiredService<InvitarAdministrador>().EjecutarAsync(correo, EscenarioDeSesion.OrganizacionId, null, CancellationToken.None);
        var servidor = (TestServer)c.Servicios.GetRequiredService<IServer>();
        var aceptada = await new NavegadorDePortal(servidor).EnviarAsync("POST", "/invitaciones/aceptar", new { codigo = emitida.Valor.Codigo, nombre = "Persona Ficticia", contrasena = Contrasena });
        Assert.Equal(HttpStatusCode.Created, aceptada.Estado);
        var secreto = Base32.Decodificar(aceptada.Cuerpo.GetProperty("secreto").GetString()!);
        c.Reloj.Avanzar(TimeSpan.FromSeconds(30));
        var n = new NavegadorDePortal(servidor);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones", new { correo, contrasena = Contrasena })).Estado);
        Assert.Equal(HttpStatusCode.OK, (await n.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(secreto, Totp.PasoDe(c.Reloj.Ahora)) })).Estado);
        return new Cuenta(n, Guid.Parse(aceptada.Cuerpo.GetProperty("usuarioId").GetString()!), secreto);
    }

    /// <summary>Latido (entrega), ejecución e informe en la sucursal, envío del evento de la PC y aplicación en el central.</summary>
    private static async Task SincronizarAsync(Montaje m)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await m.E.LatidoAsync());
        _ = await m.E.EnAlcanceAsync(p => p.GetRequiredService<EjecutarOrdenesDelCentral>().EjecutarAsync(CancellationToken.None));
        _ = await m.E.VueltaAsync();
        _ = await m.C.AplicarAsync(S1);
    }

    private static async Task<string> EstadoEnCentralAsync(Montaje m) => (string)(await m.C.EscalarAsync($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(m.Pc.Id)}"))!;

    private static Task<string> EstadoEnSucursalAsync(Montaje m) => m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_dispositivo WHERE id = {Bin(m.Pc.Id)}");

    /// <summary>Vencimiento futuro para los dos relojes (central y sucursal son escenarios distintos).</summary>
    private static string Manana(Montaje m) =>
        $"'{(m.C.Reloj.Ahora > m.E.Sucursal.Reloj.Ahora ? m.C.Reloj.Ahora : m.E.Sucursal.Reloj.Ahora).AddDays(1).UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}'";

    private static string OrdenSql(Guid id, string tipo, string cuerpo, string venceEn, DateTimeOffset creadoEn) =>
        "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) "
        + $"VALUES ({Bin(id)}, {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.EmpresaId)}, {Bin(S1)}, '{tipo}', {cuerpo}, {Bin(Solicitante)}, {venceEn}, "
        + $"'pendiente', '{creadoEn.UtcDateTime:yyyy-MM-dd HH:mm:ss.fff}')";

    private static Task<long> FilasDeOrdenAsync(Montaje m) => m.E.EnCentralAsync("SELECT COUNT(*) FROM syn_orden");

    private static Task<long> BitacorasDeOrdenAsync(Montaje m) => m.E.EnCentralAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden'");

    [Fact(Timeout = 300_000)]
    public async Task IT691_1_suspender_reactivar_y_suspender_son_tres_ordenes_y_la_pc_queda_suspendida_con_licencia_preguntada()
    {
        await using var m = await MontarAsync(suspendida: true);
        var a = m.A;

        // Mutación 1: solo se reutiliza la última pendiente de la PC; aquí cada una cambia el tipo de la anterior.
        var ids = new List<string>();
        foreach (var accion in new[] { "suspender", "reactivar", "suspender" })
        {
            var r = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/{accion}");
            Assert.True(r.Estado == HttpStatusCode.Accepted, $"{accion}: {(int)r.Estado} {r.Cuerpo}");

            // Contrato del 202 (L4, literales propios).
            Assert.Equal(new[] { "estado", "id", "sucursalId", "tipo", "venceEn" }, r.Cuerpo.EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
            ids.Add(r.Cuerpo.GetProperty("id").GetString()!);
            m.C.Reloj.Avanzar(TimeSpan.FromMilliseconds(5));
        }

        Assert.Equal(3, ids.Distinct().Count());

        // Repetir la última devuelve la misma (es la última pendiente de la PC).
        Assert.Equal(ids[2], (await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/suspender")).Cuerpo.GetProperty("id").GetString());
        Assert.Equal(1, await m.E.EnCentralAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'emitir' AND entidad_id = {Bin(Guid.Parse(ids[1]))} AND usuario_id = {Bin(m.Dueno.UsuarioId)} "
            + "AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.tipo')) = 'reactivarPc'"));

        await SincronizarAsync(m);

        // En la sucursal, por orden de emisión: suspender (ya suspendida: rechazada), reactivar, suspender.
        Assert.Equal("suspendida", await EstadoEnSucursalAsync(m));
        Assert.Equal("suspendida", await EstadoEnCentralAsync(m));
        Assert.Equal(
            ["rechazada", "ejecutada", "ejecutada"],
            await Task.WhenAll(ids.Select(async id => (string)(await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(Guid.Parse(id))}"))!)));

        // Mutación 5: la reactivación preguntó a la licencia por la organización, la empresa y la sucursal del enlace.
        var lugar = Assert.Single(m.Licencia.Lugares);
        Assert.Equal(new LugarDelAlta(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, S1), lugar);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT691_2_dos_ordenes_del_mismo_latido_se_ejecutan_por_emitidaEn_aunque_los_ids_digan_lo_contrario()
    {
        await using var m = await MontarAsync(suspendida: true);
        var pc = $"JSON_OBJECT('dispositivoId', '{m.Pc.Id}')";

        // Mutación 2: reactivar se emitió primero pero su id es mayor; suspender después con id menor. Por id quedaría activa.
        var reactivar = Guid.Parse("ffffffff-0000-7000-8000-000000691001");
        var suspender = Guid.Parse("00000001-0000-7000-8000-000000691002");
        var ahora = m.C.Reloj.Ahora;
        _ = await m.C.EjecutarSqlAsync(OrdenSql(reactivar, "reactivarPc", pc, Manana(m), ahora.AddSeconds(-2)));
        _ = await m.C.EjecutarSqlAsync(OrdenSql(suspender, "suspenderPc", pc, Manana(m), ahora.AddSeconds(-1)));

        await SincronizarAsync(m);
        Assert.Equal(2, await m.E.EnSucursalAsync(
            $"SELECT COUNT(*) FROM syn_orden_recibida WHERE id IN ({Bin(reactivar)}, {Bin(suspender)}) AND emitida_en IS NOT NULL AND recibida_en = "
            + $"(SELECT recibida_en FROM syn_orden_recibida WHERE id = {Bin(reactivar)})"));
        Assert.Equal("ejecutada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(reactivar)}"));
        Assert.Equal("ejecutada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(suspender)}"));
        Assert.Equal("suspendida", await EstadoEnSucursalAsync(m));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT691_3_tope_lleno_rechaza_la_reactivacion_y_la_pc_sigue_suspendida()
    {
        await using var m = await MontarAsync(suspendida: true);
        m.Licencia.Llena = true;
        var r = await m.A.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/reactivar");
        Assert.Equal(HttpStatusCode.Accepted, r.Estado);
        var id = Guid.Parse(r.Cuerpo.GetProperty("id").GetString()!);

        await SincronizarAsync(m);
        Assert.Equal(("rechazada", "core.licencia.tope_alcanzado"), (
            await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_orden_recibida WHERE id = {Bin(id)}"),
            await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT detalle FROM syn_orden_recibida WHERE id = {Bin(id)}")));
        Assert.Equal("rechazada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(id)}"));
        Assert.Equal("suspendida", await EstadoEnSucursalAsync(m));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT691_4_sin_segundo_factor_enlace_suspendido_o_pc_no_suspendida_no_se_emite_nada()
    {
        await using var m = await MontarAsync(suspendida: false);
        var a = m.A;
        var filas = await FilasDeOrdenAsync(m);
        var bitacoras = await BitacorasDeOrdenAsync(m);

        // Mutación 7: activa, pendiente o revocada en la copia: 409 sin fila.
        foreach (var estado in new[] { "activa", "revocada", "pendiente" })
        {
            var clave = estado == "pendiente" ? ", clave_publica = NULL" : string.Empty;
            _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = '{estado}'{clave} WHERE id = {Bin(m.Pc.Id)}");
            var r = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/reactivar");
            Assert.True(r.Estado == HttpStatusCode.Conflict, $"{estado}: {(int)r.Estado} {r.Cuerpo}");
            Assert.Equal("syn.dispositivo.transicion_invalida", Codigo(r));
        }

        Assert.Equal((filas, bitacoras), (await FilasDeOrdenAsync(m), await BitacorasDeOrdenAsync(m)));

        // Mutación 8: con el enlace suspendido, ni reactivar ni suspender emiten: 409 syn.enlace.suspendido.
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_dispositivo SET estado = 'suspendida', clave_publica = 'clave-ficticia' WHERE id = {Bin(m.Pc.Id)}");
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_sucursal_enlace SET estado = 'suspendido' WHERE sucursal_id = {Bin(S1)} AND estado = 'activo'");
        foreach (var accion in new[] { "reactivar", "suspender" })
        {
            var r = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/{accion}");
            Assert.True(r.Estado == HttpStatusCode.Conflict, $"{accion}: {(int)r.Estado} {r.Cuerpo}");
            Assert.Equal("syn.enlace.suspendido", Codigo(r));
        }

        Assert.Equal((filas, bitacoras), (await FilasDeOrdenAsync(m), await BitacorasDeOrdenAsync(m)));
        _ = await m.C.EjecutarSqlAsync($"UPDATE syn_sucursal_enlace SET estado = 'activo' WHERE sucursal_id = {Bin(S1)} AND estado = 'suspendido'");

        // Mutación 6: sin repetir el segundo factor, 403 y ninguna fila; con él, 202.
        m.C.Reloj.Avanzar(TimeSpan.FromMinutes(11));
        var sinFactor = await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/reactivar");
        Assert.Equal((HttpStatusCode.Forbidden, "portal.sesion.confirmar"), (sinFactor.Estado, Codigo(sinFactor)));
        Assert.Equal((filas, bitacoras), (await FilasDeOrdenAsync(m), await BitacorasDeOrdenAsync(m)));
        Assert.Equal(HttpStatusCode.OK, (await a.EnviarAsync("POST", "/sesiones/segundo-factor", new { codigo = Totp.Calcular(m.Dueno.Secreto, Totp.PasoDe(m.C.Reloj.Ahora)) })).Estado);
        Assert.Equal(HttpStatusCode.Accepted, (await a.EnviarAsync("POST", $"/pcs/{m.Pc.Id}/reactivar")).Estado);
        Assert.Equal(filas + 1, await FilasDeOrdenAsync(m));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT691_5_el_resumen_no_sale_en_ordenes_ni_queda_en_ninguna_tabla_al_resolverse()
    {
        await using var m = await MontarAsync(suspendida: false);
        var alta = Guid.Parse("00000000-0000-7000-8000-000000691005");
        var cancelable = Guid.Parse("00000000-0000-7000-8000-000000691006");
        string Cuerpo(Guid pc) => $"JSON_OBJECT('dispositivoId', '{pc}', 'nombre', 'caja-nueva', 'tipo', 'caja', 'resumen', '{Resumen}', 'otroCampo', 'oculto')";
        _ = await m.C.EjecutarSqlAsync(OrdenSql(alta, "altaPc", Cuerpo(Guid.Parse("00000000-0000-7000-8000-000000691105")), Manana(m), m.C.Reloj.Ahora));
        _ = await m.C.EjecutarSqlAsync(OrdenSql(cancelable, "altaPc", Cuerpo(Guid.Parse("00000000-0000-7000-8000-000000691106")), Manana(m), m.C.Reloj.Ahora));

        // Mutación 3: GET /ordenes trae solo dispositivoId, nombre, tipo y cajaId (aquí no hay caja).
        var lista = await m.A.EnviarAsync("GET", $"/ordenes?sucursalId={S1}");
        Assert.Equal(HttpStatusCode.OK, lista.Estado);
        Assert.DoesNotContain(Resumen, lista.Cuerpo.ToString(), StringComparison.Ordinal);
        foreach (var orden in lista.Cuerpo.GetProperty("elementos").EnumerateArray())
        {
            Assert.Equal(new[] { "dispositivoId", "nombre", "tipo" }, orden.GetProperty("cuerpo").EnumerateObject().Select(p => p.Name).Order(StringComparer.Ordinal));
        }

        // Cancelada en el portal: sin resumen.
        Assert.Equal(HttpStatusCode.OK, (await m.A.EnviarAsync("DELETE", $"/ordenes/{cancelable}")).Estado);
        Assert.Equal(0, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(cancelable)} AND JSON_CONTAINS_PATH(cuerpo, 'one', '$.resumen')"));

        // La otra llega a la sucursal (sin ejecutor: rechazada fuera_de_lista) y se informa. Mutación 4: la bitácora de la sucursal nunca lo guarda.
        await SincronizarAsync(m);
        Assert.Equal(("rechazada", "fuera_de_lista"), (
            await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_orden_recibida WHERE id = {Bin(alta)}"),
            await m.E.Sucursal.ConsultarEscalarAsync<string>($"SELECT detalle FROM syn_orden_recibida WHERE id = {Bin(alta)}")));
        Assert.Equal("rechazada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(alta)}"));
        Assert.Equal(1, await m.E.EnSucursalAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden_central' AND entidad_id = {Bin(alta)}"));
        const string Rastro = "LOCATE('" + Resumen + "', CONCAT_WS('|', CAST(valores_anteriores AS CHAR), CAST(valores_nuevos AS CHAR))) > 0";
        foreach (var consulta in new[]
        {
            $"SELECT COUNT(*) FROM core_bitacora WHERE {Rastro}",
            $"SELECT COUNT(*) FROM syn_orden_recibida WHERE LOCATE('{Resumen}', CAST(cuerpo AS CHAR)) > 0",
        })
        {
            Assert.Equal(0, await m.E.EnSucursalAsync(consulta));
        }

        Assert.Equal(0, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM core_bitacora WHERE {Rastro}"));
        Assert.Equal(0, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM syn_orden WHERE LOCATE('{Resumen}', CAST(cuerpo AS CHAR)) > 0"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT691_6_reemplazar_cancela_la_anterior_no_entregada_y_el_nombre_cuenta_las_pendientes()
    {
        await using var m = await MontarAsync(suspendida: false);
        var sesion = new SesionDelPortal(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, m.Dueno.UsuarioId);
        async Task<Resultado<OrdenEmitidaDto>> RenombrarAsync(string nombre)
        {
            await using var alcance = m.C.Servicios.CreateAsyncScope();
            var p = alcance.ServiceProvider;
            var ordenar = new OrdenarSobrePc(p.GetRequiredService<Plataforma.Compartido.Datos.IConexionOperacion>(), p.GetRequiredService<EmitirOrden>(), p.GetRequiredService<IReloj>());
            return await ordenar.EjecutarAsync(sesion, S1, new PeticionDeOrdenSobrePc(m.Pc.Id, TiposDeOrden.RenombrarPc, PoliticaDeOrden.Reemplazar, new { dispositivoId = m.Pc.Id, nombre }), CancellationToken.None);
        }

        async Task<bool> EnUsoAsync(string nombre, Guid? excepto)
        {
            await using var alcance = m.C.Servicios.CreateAsyncScope();
            var p = alcance.ServiceProvider;
            return await new NombresDePc(p.GetRequiredService<Plataforma.Compartido.Datos.IConexionOperacion>(), p.GetRequiredService<IReloj>())
                .EnUsoAsync(EscenarioDeSesion.EmpresaId, S1, nombre, excepto, CancellationToken.None);
        }

        var primera = await RenombrarAsync("caja-uno-691");
        Assert.True(primera.EsCorrecto, primera.Error?.Codigo);
        m.C.Reloj.Avanzar(TimeSpan.FromMilliseconds(5));
        var segunda = await RenombrarAsync("caja-dos-691");
        Assert.True(segunda.EsCorrecto, segunda.Error?.Codigo);
        Assert.NotEqual(primera.Valor.Id, segunda.Valor.Id);
        Assert.Equal("cancelada", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(primera.Valor.Id)}"));
        Assert.Equal(1, await m.E.EnCentralAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'cancelar' AND entidad_id = {Bin(primera.Valor.Id)}"));
        Assert.Equal("pendiente", await m.C.EscalarAsync($"SELECT estado FROM syn_orden WHERE id = {Bin(segunda.Valor.Id)}"));

        // El nombre de la copia y el de un renombre pendiente están en uso para otra PC; no para la misma.
        Assert.True(await EnUsoAsync("CAJA-691", null));
        Assert.True(await EnUsoAsync("caja-dos-691", null));
        Assert.False(await EnUsoAsync("caja-dos-691", m.Pc.Id));
        Assert.False(await EnUsoAsync("caja-uno-691", null));
    }
}
