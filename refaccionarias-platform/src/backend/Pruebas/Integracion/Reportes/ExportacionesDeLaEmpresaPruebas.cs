using System.Net;
using System.Text.Json;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Reportes;

/// <summary>
/// IT-892 (SPEC-REP-001 §6.1 punto 4): Administración > Exportaciones. Con <c>rep.exportaciones.administrar</c> se ven las de todas las personas de la empresa de la sesión, solo en las sucursales
/// donde se tiene el permiso; sin él, 403. Solo metadatos (sin filtros guardados ni archivo), cada consulta queda en la bitácora sin filas, los filtros acotan y al quitarlos vuelve todo.
/// Las filas de <c>rep_exportacion</c> se siembran a mano con datos ficticios; el servicio de fondo no interfiere (3600 s entre revisiones).
/// </summary>
public sealed class ExportacionesDeLaEmpresaPruebas(MySqlDesechable mysql) : PruebaDeExportacion(mysql, "3600")
{
    private const string Ruta = "/api/v1/rep/administracion/exportaciones";
    private const string Permiso = "rep.exportaciones.administrar";

    private sealed record Mundo(EscenarioDeSesion E, Guid Uno, Guid Dos, Guid Lista, Guid Fallida, Guid Caducada, Guid DeOtraEmpresa, Guid CruzadaDeOtraEmpresa, string TokenUno);

    private static async Task<Mundo> MundoAsync(EscenarioDeSesion e)
    {
        // Reloj del escenario: 2026-11-30 12:00 UTC; la empresa uno está en UTC.
        var uno = await e.CrearUsuarioAsync("pide-uno");
        var dos = await e.CrearUsuarioAsync("pide-dos");
        await e.LiberarDelCambioDeContrasenaAsync(uno.Id);
        var lista = await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, uno.Id, "ventas", "lista", "2026-11-28 10:00:00", "2026-12-05 10:00:00");
        var fallida = await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, dos.Id, "margenes", "fallida", "2026-11-20 10:00:00", null);
        var caducada = await SembrarAsync(e, EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, uno.Id, "existencias", "lista", "2026-11-10 10:00:00", "2026-11-11 10:00:00");
        var otra = await SembrarAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, uno.Id, "ventas", "lista", "2026-11-28 11:00:00", "2026-12-05 11:00:00");
        // De otra empresa pero con una sucursal de la empresa uno (dato inconsistente que la llave foránea admite): solo el filtro de empresa la deja fuera.
        var cruzada = await SembrarAsync(e, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalId, uno.Id, "ventas", "lista", "2026-11-29 11:00:00", "2026-12-05 11:00:00");
        return new Mundo(e, uno.Id, dos.Id, lista, fallida, caducada, otra, cruzada, await e.TokenDeAsync("pide-uno"));
    }

    private static async Task<Guid> SembrarAsync(EscenarioDeSesion e, Guid empresa, Guid sucursal, Guid solicito, string reporte, string estado, string solicitado, string? vence)
    {
        var id = Guid.CreateVersion7();
        var venceEn = vence is null ? "NULL" : $"'{vence}'";
        await e.EjecutarAsync(
            "INSERT INTO rep_exportacion (id, empresa_id, sucursal_id, reporte, filtros, formato, alcance, huella, estado, archivo_id, solicito_id, solicitado_en, terminado_en, vence_en, con_costo, "
            + "permisos, horas_de_vida, intentos, filas, creado_en) VALUES "
            + $"(UUID_TO_BIN('{id}'), UUID_TO_BIN('{empresa}'), UUID_TO_BIN('{sucursal}'), '{reporte}', '{{\"desde\":\"2026-11-01\",\"marca\":\"filtro-guardado\"}}', 'xlsx', 'sucursal', "
            + $"UNHEX(SHA2(UUID(), 256)), '{estado}', NULL, UUID_TO_BIN('{solicito}'), '{solicitado}', '{solicitado}', {venceEn}, 0, '[]', 24, 0, 7, '{solicitado}')");
        return id;
    }

    private static Guid[] Ids(RespuestaHttp r) => [.. r.Cuerpo.GetProperty("datos").EnumerateArray().Select(f => Guid.Parse(f.GetProperty("id").GetString()!))];

    private static async Task<Guid[]> VerAsync(EscenarioDeSesion e, string token, string consulta = "")
    {
        var r = await e.ObtenerAsync(Ruta + consulta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal(Ids(r).Length, r.Cuerpo.GetProperty("total").GetInt32());
        return Ids(r);
    }

    private static Task<long> ConsultasEnBitacoraAsync(EscenarioDeSesion e) =>
        e.ConsultarEscalarAsync<long>("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'rep_exportacion' AND accion = 'consultadas'");

    [Fact(Timeout = 300_000)]
    public async Task IT_892_con_el_permiso_se_ven_las_de_dos_personas_de_la_empresa_nunca_las_de_otra_y_sin_filtros_ni_archivo()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var w = await MundoAsync(e);
        _ = await e.CrearUsuarioConRolAsync("adm-exportaciones", [Permiso]);
        var token = await e.TokenDeAsync("adm-exportaciones");

        // Mutación «quitar el filtro de empresa»: aparecería la de la otra empresa.
        var r = await e.ObtenerAsync(Ruta, token);
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal([w.Lista, w.Fallida, w.Caducada], Ids(r));
        Assert.Equal(3, r.Cuerpo.GetProperty("total").GetInt32());
        Assert.Equal(1, r.Cuerpo.GetProperty("pagina").GetInt32());
        Assert.Equal(50, r.Cuerpo.GetProperty("tamano").GetInt32());
        var filas = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
        Assert.Equal([w.Uno, w.Dos, w.Uno], filas.Select(f => Guid.Parse(f.GetProperty("solicitoId").GetString()!)));
        Assert.Equal([EscenarioDeSesion.SucursalId, EscenarioDeSesion.SucursalId, EscenarioDeSesion.OtraSucursalId], filas.Select(f => Guid.Parse(f.GetProperty("sucursalId").GetString()!)));
        Assert.Equal(["lista", "fallida", "caducada"], filas.Select(f => f.GetProperty("estado").GetString()));
        Assert.All(filas, f =>
        {
            Assert.False(f.TryGetProperty("filtros", out _));
            Assert.False(f.TryGetProperty("archivoId", out _));
            Assert.Equal("xlsx", f.GetProperty("formato").GetString());
            Assert.Equal("sucursal", f.GetProperty("alcance").GetString());
        });
        Assert.DoesNotContain("filtro-guardado", r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(w.DeOtraEmpresa.ToString(), r.Texto, StringComparison.Ordinal);
        Assert.DoesNotContain(w.CruzadaDeOtraEmpresa.ToString(), r.Texto, StringComparison.Ordinal);

        // Mandar empresaId o sucursalId no cambia nada: salen de la sesión (BR-CORE-002).
        Assert.Equal([w.Lista, w.Fallida, w.Caducada], await VerAsync(e, token, $"?empresaId={EscenarioDeSesion.OtraEmpresaId}&sucursalId={EscenarioDeSesion.SucursalDeOtraEmpresaId}"));

        // La lista de «Mis exportaciones» no cambia: la persona ve solo las suyas de su empresa y el administrador, ninguna.
        var propias = await e.ObtenerAsync("/api/v1/rep/exportaciones", w.TokenUno);
        Assert.True(propias.Estado == HttpStatusCode.OK, propias.Texto);
        Assert.Equal([w.Lista, w.Caducada], Ids(propias));
        var delAdmin = await e.ObtenerAsync("/api/v1/rep/exportaciones", token);
        Assert.Empty(Ids(delAdmin));
        Assert.Equal(HttpStatusCode.NotFound, (await e.ObtenerAsync($"/api/v1/rep/exportaciones/{w.Fallida}", token)).Estado);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_892_con_el_permiso_solo_en_la_sucursal_A_no_ve_las_de_B_filtrar_por_B_es_403_y_sin_permiso_es_403()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var w = await MundoAsync(e);
        _ = await e.CrearUsuarioConRolAsync("adm-sucursal-a", [Permiso], TipoDeAlcance.Sucursal, EscenarioDeSesion.SucursalId);
        var enA = await e.TokenDeAsync("adm-sucursal-a");
        var (_, sinPermiso) = await e.UsuarioSinPermisosConSesionAsync("sin-permiso-exp");

        // Mutación «quitar el filtro de sucursal»: aparecería la caducada de la sucursal B.
        Assert.Equal([w.Lista, w.Fallida], await VerAsync(e, enA));
        Assert.Equal([w.Lista, w.Fallida], await VerAsync(e, enA, $"?sucursal={EscenarioDeSesion.SucursalId}"));

        // Mutación «tomar la sucursal de la petición»: pedir B daría su fila en lugar de 403.
        var aB = await e.ObtenerAsync($"{Ruta}?sucursal={EscenarioDeSesion.OtraSucursalId}", enA);
        Assert.Equal(HttpStatusCode.Forbidden, aB.Estado);
        Assert.Equal("rep.alcance.no_permitido", aB.Codigo);
        var deOtraEmpresa = await e.ObtenerAsync($"{Ruta}?sucursal={EscenarioDeSesion.SucursalDeOtraEmpresaId}", enA);
        Assert.Equal(HttpStatusCode.Forbidden, deOtraEmpresa.Estado);

        // Mutación «quitar la comprobación del permiso»: quien no lo tiene vería la lista.
        var antes = await ConsultasEnBitacoraAsync(e);
        var sin = await e.ObtenerAsync(Ruta, sinPermiso);
        Assert.Equal(HttpStatusCode.Forbidden, sin.Estado);
        Assert.Equal("core.permiso.denegado", sin.Codigo);
        var conOtroPermiso = await e.ObtenerAsync(Ruta, w.TokenUno);
        Assert.Equal(HttpStatusCode.Forbidden, conOtroPermiso.Estado);
        Assert.Equal(antes, await ConsultasEnBitacoraAsync(e));   // lo negado no se registra como consulta
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_892_los_filtros_acotan_al_quitarlos_vuelve_todo_y_cada_consulta_deja_una_entrada_en_bitacora_sin_filas()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var w = await MundoAsync(e);
        var (admin, _) = await e.CrearUsuarioConRolAsync("adm-filtros", [Permiso]);
        var token = await e.TokenDeAsync("adm-filtros");
        Guid[] todas = [w.Lista, w.Fallida, w.Caducada];

        Assert.Equal(todas, await VerAsync(e, token));
        Assert.Equal([w.Lista, w.Caducada], await VerAsync(e, token, $"?usuario={w.Uno}"));
        Assert.Equal([w.Fallida], await VerAsync(e, token, $"?usuario={w.Dos}"));
        Assert.Equal([w.Lista], await VerAsync(e, token, "?estado=lista"));
        Assert.Equal([w.Caducada], await VerAsync(e, token, "?estado=caducada"));
        Assert.Equal([w.Fallida], await VerAsync(e, token, "?estado=fallida"));
        Assert.Empty(await VerAsync(e, token, "?estado=pendiente"));
        Assert.Equal([w.Fallida], await VerAsync(e, token, "?reporte=margenes"));
        Assert.Equal([w.Caducada], await VerAsync(e, token, $"?sucursal={EscenarioDeSesion.OtraSucursalId}"));
        Assert.Equal([w.Lista, w.Fallida], await VerAsync(e, token, "?desde=2026-11-15&hasta=2026-11-28"));
        Assert.Equal([w.Fallida], await VerAsync(e, token, "?desde=2026-11-20&hasta=2026-11-20"));
        Assert.Equal([w.Lista], await VerAsync(e, token, $"?desde=2026-11-01&hasta=2026-11-30&usuario={w.Uno}&estado=lista&reporte=ventas"));

        // Un parámetro vacío es «Todos»; quitar los filtros devuelve todo otra vez.
        Assert.Equal(todas, await VerAsync(e, token, "?usuario=&sucursal=&estado=&reporte=&desde=&hasta="));
        Assert.Equal(todas, await VerAsync(e, token));

        // Paginación: el total es de todo el filtro, no de la página.
        var pagina = await e.ObtenerAsync(Ruta + "?pagina=2&tamano=2", token);
        Assert.True(pagina.Estado == HttpStatusCode.OK, pagina.Texto);
        Assert.Equal([w.Caducada], Ids(pagina));
        Assert.Equal(3, pagina.Cuerpo.GetProperty("total").GetInt32());

        // Mutación «quitar el registro en bitácora»: no quedaría la entrada. Una por consulta, de quien consultó, con los filtros y sin filas.
        var antes = await ConsultasEnBitacoraAsync(e);
        Assert.Equal([w.Lista, w.Caducada], await VerAsync(e, token, $"?usuario={w.Uno}"));
        Assert.Equal(antes + 1, await ConsultasEnBitacoraAsync(e));
        var valores = await e.ConsultarEscalarAsync<string>(
            "SELECT CAST(valores_nuevos AS CHAR) FROM core_bitacora WHERE entidad = 'rep_exportacion' AND accion = 'consultadas' ORDER BY creado_en DESC, id DESC LIMIT 1");
        Assert.Contains(w.Uno.ToString(), valores, StringComparison.Ordinal);
        Assert.Contains("\"total\"", valores, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Lista.ToString(), valores, StringComparison.Ordinal);
        Assert.DoesNotContain(w.Caducada.ToString(), valores, StringComparison.Ordinal);
        Assert.DoesNotContain("filtro-guardado", valores, StringComparison.Ordinal);
        var quien = await e.ConsultarEscalarAsync<string>(
            "SELECT BIN_TO_UUID(usuario_id) FROM core_bitacora WHERE entidad = 'rep_exportacion' AND accion = 'consultadas' ORDER BY creado_en DESC, id DESC LIMIT 1");
        Assert.Equal(admin.Id.ToString(), quien);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT_892_un_parametro_ilegible_es_400_y_no_se_registra()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        _ = await e.CrearUsuarioConRolAsync("adm-ilegible", [Permiso]);
        var token = await e.TokenDeAsync("adm-ilegible");
        string[] ilegibles =
        [
            "?desde=2026-11-01", "?hasta=2026-11-01", "?desde=2026-11-30&hasta=2026-11-01", "?desde=2025-01-01&hasta=2026-11-30", "?desde=2026-13-01&hasta=2026-13-02",
            "?desde=30/11/2026&hasta=30/11/2026", "?usuario=no-es-un-id", "?sucursal=123", "?estado=rara", "?reporte=Ventas%20y%20m%C3%A1s", "?pagina=0", "?tamano=-1",
        ];

        foreach (var consulta in ilegibles)
        {
            var r = await e.ObtenerAsync(Ruta + consulta, token);
            Assert.True(r.Estado == HttpStatusCode.BadRequest, $"{consulta}: {r.Texto}");
            Assert.Equal("core.peticion_mal_formada", r.Codigo);
        }

        // Un año completo sí se lee (el tope es de 366 días) y ninguna petición ilegible quedó como consulta.
        Assert.Equal(0, await ConsultasEnBitacoraAsync(e));
        Assert.Empty(await VerAsync(e, token, "?desde=2025-12-01&hasta=2026-11-30"));
        Assert.Equal(1, await ConsultasEnBitacoraAsync(e));
        Assert.Equal(JsonValueKind.Object, (await e.ObtenerAsync(Ruta, token)).Cuerpo.ValueKind);
    }
    [Fact(Timeout = 300_000)]
    public async Task IT_892_si_la_bitacora_de_la_consulta_falla_la_lista_no_se_entrega()
    {
        // La bitácora de prueba lanza solo al registrar «consultadas» de rep_exportacion; lo demás se registra de verdad.
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, EscenarioInventarios.Ajustes,
            servicios: s =>
            {
                var original = s.Last(d => d.ServiceType == typeof(IBitacora));
                s.Add(ServiceDescriptor.Describe(
                    typeof(IBitacora),
                    p => new BitacoraQueFallaAlConsultar(
                        (IBitacora)(original.ImplementationInstance ?? original.ImplementationFactory?.Invoke(p) ?? ActivatorUtilities.CreateInstance(p, original.ImplementationType!))),
                    original.Lifetime));
            });
        var w = await MundoAsync(e);
        _ = await e.CrearUsuarioConRolAsync("adm-sin-bitacora", [Permiso]);
        var token = await e.TokenDeAsync("adm-sin-bitacora");

        // Mutación «tragarse la falla del registro» (o no registrar): la lista saldría con 200 y sus filas.
        var r = await e.ObtenerAsync(Ruta, token);
        Assert.True(r.Estado == HttpStatusCode.InternalServerError, r.Texto);
        Assert.DoesNotContain(w.Lista.ToString(), r.Texto, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("\"datos\"", r.Texto, StringComparison.Ordinal);
        Assert.Equal(0, await ConsultasEnBitacoraAsync(e));

        // «Mis exportaciones» no registra consultas y sigue igual.
        var propias = await e.ObtenerAsync("/api/v1/rep/exportaciones", w.TokenUno);
        Assert.True(propias.Estado == HttpStatusCode.OK, propias.Texto);
    }

    private sealed class BitacoraQueFallaAlConsultar(IBitacora real) : IBitacora
    {
        public Task RegistrarAsync(EntradaDeBitacora entrada, CancellationToken cancelacion) =>
            entrada is { Entidad: "rep_exportacion", Accion: "consultadas" }
                ? throw new InvalidOperationException("Falla inyectada por la prueba al registrar la consulta.")
                : real.RegistrarAsync(entrada, cancelacion);
    }
}
