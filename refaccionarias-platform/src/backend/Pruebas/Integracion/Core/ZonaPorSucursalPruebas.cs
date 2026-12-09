using System.Net;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Core.Aplicacion;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Ventas;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>
/// IT-476 (SPEC-SYN-002 T6): zona horaria propia de la sucursal. Nula = hereda la de la empresa (la del escenario es UTC). Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ZonaPorSucursalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Sucursales = "/api/v1/core/sucursales";
    private static readonly string RutaOtra = $"{Sucursales}/{EscenarioDeSesion.OtraSucursalId}";

    private async Task<(EscenarioDeSesion E, string Token)> NuevoAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, _, token) = await e.AdministradorConSesionAsync();
        return (e, token);
    }

    /// <summary>La zona propia guardada; «(hereda)» cuando la columna es nula.</summary>
    private static Task<string> ZonaDeAsync(EscenarioDeSesion e, Guid sucursal) =>
        e.ConsultarEscalarAsync<string>($"SELECT COALESCE(zona_horaria, '(hereda)') FROM core_sucursal WHERE id = UUID_TO_BIN('{sucursal}')");

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_T6_03_el_alta_y_la_edicion_guardan_la_zona_con_bitacora_y_una_invalida_responde_422()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var alta = await e.PublicarAsync(Sucursales, token, new { codigo = "sur", nombre = "Sur Ficticia", zonaHoraria = "America/Bogota" });
        Assert.Equal(HttpStatusCode.Created, alta.Estado);
        Assert.Equal("America/Bogota", alta.Cuerpo.GetProperty("zonaHoraria").GetString());
        Assert.Equal("America/Bogota", alta.Cuerpo.GetProperty("zonaEfectiva").GetString());

        var sinZona = await e.PublicarAsync(Sucursales, token, new { codigo = "norte", nombre = "Norte Ficticia" });
        Assert.Equal(HttpStatusCode.Created, sinZona.Estado);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, sinZona.Cuerpo.GetProperty("zonaHoraria").ValueKind);
        Assert.Equal("UTC", sinZona.Cuerpo.GetProperty("zonaEfectiva").GetString());

        var edita = await e.ReemplazarAsync(RutaOtra, token, new { version = 1, nombre = "Dos Ficticia", zonaHoraria = "America/Bogota" });
        Assert.Equal(HttpStatusCode.OK, edita.Estado);
        Assert.Equal(2, edita.Cuerpo.GetProperty("version").GetInt32());
        Assert.Equal("America/Bogota", await ZonaDeAsync(e, EscenarioDeSesion.OtraSucursalId));
        Assert.Equal(1, await e.ContarAsync("core_bitacora", $"entidad = 'sucursal' AND accion = 'cambio' AND entidad_id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}') AND valores_nuevos LIKE '%America/Bogota%'"));

        var invalida = await e.ReemplazarAsync(RutaOtra, token, new { version = 2, nombre = "Dos Ficticia", zonaHoraria = "No/Existe" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, invalida.Estado);
        Assert.Equal("core.datos_invalidos", invalida.Codigo);
        Assert.Equal("America/Bogota", await ZonaDeAsync(e, EscenarioDeSesion.OtraSucursalId));
        var altaInvalida = await e.PublicarAsync(Sucursales, token, new { codigo = "x", nombre = "X", zonaHoraria = "No/Existe" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, altaInvalida.Estado);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_T6_01_02_04_06_07_la_zona_efectiva_resuelve_sucursal_y_si_no_empresa_en_fechas_periodos_y_ubicacion()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;
        var instante = new DateTimeOffset(2026, 3, 2, 3, 0, 0, TimeSpan.Zero);

        // Sin zona propia: la de la empresa (UTC), sin regresión.
        Assert.Equal(new DateOnly(2026, 3, 2), await e.EnOperacionAsync(s => s.GetRequiredService<IZonaDeLaSucursal>()
            .FechaLocalDeSucursalAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, instante, CancellationToken.None)));

        // AC-02: una sucursal con Bogota (UTC-5) está todavía en el día anterior; su hermana sin zona no.
        Assert.Equal(HttpStatusCode.OK, (await e.ReemplazarAsync(RutaOtra, token, new { version = 1, nombre = "Dos Ficticia", zonaHoraria = "America/Bogota" })).Estado);
        var (otra, hermana, periodoOtra, periodoHermana, ubicacion) = await e.EnOperacionAsync(async s =>
        {
            var z = s.GetRequiredService<IZonaDeLaSucursal>();
            var p = s.GetRequiredService<IPeriodosDeReporte>();
            var dia = new DateOnly(2026, 3, 2);
            return (
                await z.FechaLocalDeSucursalAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, instante, CancellationToken.None),
                await z.FechaLocalDeSucursalAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, instante, CancellationToken.None),
                await p.ResolverAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.OtraSucursalId, dia, dia, CancellationToken.None),
                await p.ResolverAsync(EscenarioDeSesion.EmpresaId, EscenarioDeSesion.SucursalId, dia, dia, CancellationToken.None),
                await s.GetRequiredService<IRepositorioSucursales>().BuscarUbicacionAsync(EscenarioDeSesion.OtraSucursalId, CancellationToken.None));
        });
        Assert.Equal(new DateOnly(2026, 3, 1), otra);
        Assert.Equal(new DateOnly(2026, 3, 2), hermana);
        Assert.Equal("America/Bogota", periodoOtra.Zona);
        Assert.Equal("UTC", periodoHermana.Zona);
        Assert.Equal("America/Bogota", ubicacion!.ZonaHoraria);

        // AC-04: cambiar la zona de la empresa mueve solo a las que heredan; quitar la propia vuelve a heredar.
        var empresa = await e.ReemplazarAsync($"/api/v1/core/empresas/{EscenarioDeSesion.EmpresaId}", token,
            new { razonSocial = "Empresa Ficticia Uno", identificadorFiscal = "EMP1", moneda = "USD", zonaHoraria = "America/Mexico_City", preciosConImpuesto = true, version = 1 });
        Assert.Equal(HttpStatusCode.OK, empresa.Estado);
        var hereda = await e.ObtenerAsync($"{Sucursales}/{EscenarioDeSesion.SucursalId}", token);
        Assert.Equal("America/Mexico_City", hereda.Cuerpo.GetProperty("zonaEfectiva").GetString());
        var propia = await e.ObtenerAsync(RutaOtra, token);
        Assert.Equal("America/Bogota", propia.Cuerpo.GetProperty("zonaEfectiva").GetString());

        var quita = await e.ReemplazarAsync(RutaOtra, token, new { version = 2, nombre = "Dos Ficticia" });
        Assert.Equal(HttpStatusCode.OK, quita.Estado);
        Assert.Equal("(hereda)", await ZonaDeAsync(e, EscenarioDeSesion.OtraSucursalId));
        Assert.Equal("America/Mexico_City", quita.Cuerpo.GetProperty("zonaEfectiva").GetString());
    }

    [Fact(Timeout = 240_000)]
    public async Task BR_CORE_001_una_sucursal_de_otra_empresa_no_se_toca_y_responde_404()
    {
        var (e, token) = await NuevoAsync();
        using var _ = e;

        var r = await e.ReemplazarAsync($"{Sucursales}/{EscenarioDeSesion.SucursalDeOtraEmpresaId}", token, new { version = 1, nombre = "Ajena", zonaHoraria = "America/Bogota" });

        Assert.Equal(HttpStatusCode.NotFound, r.Estado);
        Assert.Equal("(hereda)", await ZonaDeAsync(e, EscenarioDeSesion.SucursalDeOtraEmpresaId));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_T6_05_con_operacion_fechada_en_la_empresa_la_zona_efectiva_de_la_sucursal_no_cambia()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();

        // Sin operación fechada el cambio se permite.
        var antes = await e.ReemplazarAsync(RutaOtra, t.Admin, new { version = 1, nombre = "Sucursal Dos", zonaHoraria = "America/Bogota" });
        Assert.Equal(HttpStatusCode.OK, antes.Estado);

        var producto = await e.ProductoAsync(t, "ZS-1", 20m, existencia: 10m, costo: 8m);
        var venta = await e.CalcularYVenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)]);
        Assert.Equal(HttpStatusCode.Created, venta.Estado);

        var cambio = await e.ReemplazarAsync(RutaOtra, t.Admin, new { version = 2, nombre = "Sucursal Dos", zonaHoraria = "Asia/Tokyo" });
        Assert.Equal(HttpStatusCode.UnprocessableEntity, cambio.Estado);
        Assert.Equal("core.sucursal.zona_con_operacion", cambio.Codigo);
        Assert.Equal("America/Bogota", await ZonaDeAsync(e, EscenarioDeSesion.OtraSucursalId));
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>($"SELECT version FROM core_sucursal WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}')"));

        // Quitarla también la mueve (hereda UTC): se rechaza. Mandar el mismo valor y editar otros datos sigue permitido.
        var quitar = await e.ReemplazarAsync(RutaOtra, t.Admin, new { version = 2, nombre = "Sucursal Dos" });
        Assert.Equal("core.sucursal.zona_con_operacion", quitar.Codigo);
        var otros = await e.ReemplazarAsync(RutaOtra, t.Admin, new { version = 2, nombre = "Nombre Nuevo", zonaHoraria = "America/Bogota" });
        Assert.Equal(HttpStatusCode.OK, otros.Estado);
        Assert.Equal("Nombre Nuevo", otros.Cuerpo.GetProperty("nombre").GetString());
    }

    private static async Task<(MySqlConnection Conexion, MySqlTransaction Transaccion)> VentaSinConfirmarAsync(EscenarioDeSesion e, Tienda t, string codigo)
    {
        var producto = await e.ProductoAsync(t, codigo, 20m, existencia: 10m, costo: 8m);
        var primera = await e.CalcularYVenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)]);
        Assert.Equal(HttpStatusCode.Created, primera.Estado);
        var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var columnas = new List<string>();
        await using (var lista = new MySqlCommand(
            "SELECT COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ven_documento' AND COALESCE(GENERATION_EXPRESSION, '') = '' ORDER BY ORDINAL_POSITION", conexion))
        await using (var lector = await lista.ExecuteReaderAsync())
        {
            while (await lector.ReadAsync())
            {
                columnas.Add($"`{lector.GetString(0)}`");
            }
        }

        var todas = string.Join(", ", columnas);
        await using (var molde = new MySqlCommand($"CREATE TEMPORARY TABLE tmp_doc AS SELECT {todas} FROM ven_documento LIMIT 1", conexion))
        {
            _ = await molde.ExecuteNonQueryAsync();
        }

        await e.EjecutarAsync($"SET FOREIGN_KEY_CHECKS = 0; DELETE FROM ven_documento WHERE empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        var transaccion = await conexion.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        foreach (var sql in new[] { "UPDATE tmp_doc SET id = UUID_TO_BIN(UUID()), folio = 'AJ-2', folio_numero = 2", $"INSERT INTO ven_documento ({todas}) SELECT {todas} FROM tmp_doc" })
        {
            await using var comando = new MySqlCommand(sql, conexion, transaccion);
            _ = await comando.ExecuteNonQueryAsync();
        }

        return (conexion, transaccion);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_T6_05_EditarSucursal_toma_el_bloqueo_de_la_empresa_y_espera_al_documento_sin_confirmar_que_luego_se_confirma()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var (conexion, transaccion) = await VentaSinConfirmarAsync(e, t, "ZS-C1");
        await using var _c = conexion;
        await using var _t = transaccion;

        var cambio = e.ReemplazarAsync(RutaOtra, t.Admin, new { version = 1, nombre = "Sucursal Dos", zonaHoraria = "America/Bogota" });
        // El cambio debe esperar al documento sin confirmar: si termina antes del plazo, no tomó el bloqueo de la empresa.
        _ = await Assert.ThrowsAsync<TimeoutException>(() => cambio.WaitAsync(TimeSpan.FromMilliseconds(2500)));
        Assert.Equal("(hereda)", await ZonaDeAsync(e, EscenarioDeSesion.OtraSucursalId));

        await transaccion.CommitAsync();
        var r = await cambio;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("core.sucursal.zona_con_operacion", r.Codigo);
        Assert.Equal("(hereda)", await ZonaDeAsync(e, EscenarioDeSesion.OtraSucursalId));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_SYN_T6_05_EditarSucursal_espera_al_documento_sin_confirmar_y_si_se_revierte_el_cambio_se_acepta()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var (conexion, transaccion) = await VentaSinConfirmarAsync(e, t, "ZS-C2");
        await using var _c = conexion;
        await using var _t = transaccion;

        var cambio = e.ReemplazarAsync(RutaOtra, t.Admin, new { version = 1, nombre = "Sucursal Dos", zonaHoraria = "America/Bogota" });
        _ = await Assert.ThrowsAsync<TimeoutException>(() => cambio.WaitAsync(TimeSpan.FromMilliseconds(2500)));

        await transaccion.RollbackAsync();
        var r = await cambio;
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("America/Bogota", await ZonaDeAsync(e, EscenarioDeSesion.OtraSucursalId));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_SYN_T6_05_una_venta_simultanea_al_cambio_de_zona_de_sucursal_termina_sin_bloqueo_mutuo_y_con_un_solo_ganador()
    {
        for (var intento = 0; intento < 3; intento++)
        {
            using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
            var t = await e.TiendaAsync();
            var producto = await e.ProductoAsync(t, "ZS-R", 20m, existencia: 10m, costo: 8m);
            var calculo = await e.CalcularAsync(t.Admin, [new(producto, 1m)]);
            var total = calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal();

            var venta = e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)], total);
            var cambio = e.ReemplazarAsync(RutaOtra, t.Admin, new { version = 1, nombre = "Sucursal Dos", zonaHoraria = "America/Bogota" });
            var (ventaR, cambioR) = (await venta, await cambio);

            Assert.Equal(HttpStatusCode.Created, ventaR.Estado);
            Assert.Contains(cambioR.Estado, new[] { HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity });
            if (cambioR.Estado == HttpStatusCode.UnprocessableEntity)
            {
                Assert.Equal("core.sucursal.zona_con_operacion", cambioR.Codigo);
                Assert.Equal("(hereda)", await ZonaDeAsync(e, EscenarioDeSesion.OtraSucursalId));
            }
            else
            {
                // El cambio ganó: la venta esperó a que terminara; una segunda zona ya no cambia.
                Assert.Equal("America/Bogota", await ZonaDeAsync(e, EscenarioDeSesion.OtraSucursalId));
                var otra = await e.ReemplazarAsync(RutaOtra, t.Admin, new { version = 2, nombre = "Sucursal Dos", zonaHoraria = "Asia/Tokyo" });
                Assert.Equal("core.sucursal.zona_con_operacion", otra.Codigo);
            }
        }
    }
}
