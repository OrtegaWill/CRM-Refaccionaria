using System.Net;
using MySqlConnector;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Ventas;

/// <summary>
/// La zona horaria de la empresa no cambia cuando ya tiene operación fechada (IT-059 criterio 3; SPEC-REP-001 §6.1). CORE define el puerto y VEN lo implementa con sus
/// documentos; CORE no menciona a VEN. Datos ficticios.
/// </summary>
public sealed class ZonaHorariaConVentasPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly string Ruta = $"/api/v1/core/empresas/{EscenarioDeSesion.EmpresaId}";

    private static object Cuerpo(string zona, string razon = "Empresa Ficticia Uno", int version = 1) =>
        new { razonSocial = razon, identificadorFiscal = "EMP1", moneda = "USD", zonaHoraria = zona, preciosConImpuesto = true, version };

    private static async Task<string> VenderUnaAsync(EscenarioDeSesion e, Tienda t, string codigo)
    {
        var producto = await e.ProductoAsync(t, codigo, 20m, existencia: 10m, costo: 8m);
        var r = await e.CalcularYVenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)]);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return producto;
    }

    private static Task<string> ZonaAsync(EscenarioDeSesion e) =>
        e.ConsultarEscalarAsync<string>($"SELECT zona_horaria FROM core_empresa WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");

    [Fact(Timeout = 240_000)]
    public async Task AC_IT059_3_sin_ventas_la_zona_cambia_con_ventas_no_y_los_demas_datos_se_siguen_editando()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();

        var sin = await e.ReemplazarAsync(Ruta, t.Admin, Cuerpo("America/Mexico_City"));
        Assert.Equal(HttpStatusCode.OK, sin.Estado);
        Assert.Equal("America/Mexico_City", await ZonaAsync(e));

        _ = await VenderUnaAsync(e, t, "ZH-1");

        var con = await e.ReemplazarAsync(Ruta, t.Admin, Cuerpo("America/Bogota", version: 2));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, con.Estado);
        Assert.Equal("core.empresa.zona_con_operacion", con.Codigo);
        Assert.Equal("America/Mexico_City", await ZonaAsync(e));
        Assert.Equal(2, await e.ConsultarEscalarAsync<int>($"SELECT version FROM core_empresa WHERE id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')"));

        // Los demás datos se editan, y mandar la misma zona no falla.
        var otros = await e.ReemplazarAsync(Ruta, t.Admin, Cuerpo("America/Mexico_City", "Razón Nueva Ficticia", version: 2));
        Assert.Equal(HttpStatusCode.OK, otros.Estado);
        Assert.Equal("Razón Nueva Ficticia", otros.Propiedad("razonSocial"));
        Assert.Equal("America/Mexico_City", await ZonaAsync(e));
    }

    /// <summary>Columnas de ven_documento que admiten valor: las generadas (como origen_vigente) las calcula MySQL y no se pueden copiar.</summary>
    private static async Task<string> ColumnasCopiablesAsync(MySqlConnection conexion, MySqlTransaction? transaccion = null)
    {
        var columnas = new List<string>();
        await using var comando = new MySqlCommand(
            "SELECT COLUMN_NAME FROM information_schema.COLUMNS WHERE TABLE_SCHEMA = DATABASE() AND TABLE_NAME = 'ven_documento' AND COALESCE(GENERATION_EXPRESSION, '') = '' ORDER BY ORDINAL_POSITION",
            conexion,
            transaccion);
        await using var lector = await comando.ExecuteReaderAsync();
        while (await lector.ReadAsync())
        {
            columnas.Add($"`{lector.GetString(0)}`");
        }

        return string.Join(", ", columnas);
    }

    private static async Task CopiarUnaVentaAAsync(MySqlConnection conexion, Guid empresa, Guid sucursal, MySqlTransaction? transaccion = null)
    {
        var columnas = await ColumnasCopiablesAsync(conexion, transaccion);
        foreach (var sql in new[]
        {
            $"CREATE TEMPORARY TABLE tmp_doc AS SELECT {columnas} FROM ven_documento LIMIT 1",
            $"UPDATE tmp_doc SET id = UUID_TO_BIN(UUID()), empresa_id = UUID_TO_BIN('{empresa}'), sucursal_id = UUID_TO_BIN('{sucursal}'), folio = 'AJ-1', folio_numero = 1",
            $"INSERT INTO ven_documento ({columnas}) SELECT {columnas} FROM tmp_doc",
        })
        {
            await using var comando = new MySqlCommand(sql, conexion, transaccion);
            _ = await comando.ExecuteNonQueryAsync();
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT059_3_las_ventas_de_otra_empresa_no_estorban()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        _ = await VenderUnaAsync(e, t, "ZH-2");
        await using (var conexion = new MySqlConnection(e.Cadena))
        {
            await conexion.OpenAsync();
            await CopiarUnaVentaAAsync(conexion, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId);
        }

        Assert.Equal(1, await e.ContarAsync("ven_documento", $"empresa_id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}')"));
        await e.EjecutarAsync($"SET FOREIGN_KEY_CHECKS = 0; DELETE FROM ven_documento WHERE empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')"); // sin ventas propias, solo la ajena

        var r = await e.ReemplazarAsync(Ruta, t.Admin, Cuerpo("America/Mexico_City"));
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("America/Mexico_City", await ZonaAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT059_3_un_documento_que_se_guarda_retiene_la_fila_de_la_empresa_y_el_cambio_de_zona_lo_espera_y_lo_ve()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        _ = await VenderUnaAsync(e, t, "ZH-3");

        // Prueba del supuesto del diseño: guardar un documento de una empresa toma un bloqueo compartido sobre su fila de core_empresa (llave foránea).
        await using var guardando = new MySqlConnection(e.Cadena);
        await guardando.OpenAsync();
        await using var transaccion = await guardando.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await CopiarUnaVentaAAsync(guardando, EscenarioDeSesion.OtraEmpresaId, EscenarioDeSesion.SucursalDeOtraEmpresaId, transaccion);

        await using var otra = new MySqlConnection(e.Cadena);
        await otra.OpenAsync();
        await using (var espera = new MySqlCommand("SET SESSION innodb_lock_wait_timeout = 1", otra))
        {
            _ = await espera.ExecuteNonQueryAsync();
        }

        var bloqueo = await Assert.ThrowsAsync<MySqlException>(async () =>
        {
            await using var c = new MySqlCommand($"SELECT id FROM core_empresa WHERE id = UUID_TO_BIN('{EscenarioDeSesion.OtraEmpresaId}') FOR UPDATE", otra);
            _ = await c.ExecuteScalarAsync();
        });
        Assert.Equal(1205, bloqueo.Number);
        await transaccion.RollbackAsync();
    }

    /// <summary>Deja una venta sin confirmar sobre la empresa de la sesión (sin ventas confirmadas) y devuelve la transacción abierta.</summary>
    private static async Task<(MySqlConnection Conexion, MySqlTransaction Transaccion)> VentaSinConfirmarAsync(EscenarioDeSesion e, Tienda t, string codigo)
    {
        _ = await VenderUnaAsync(e, t, codigo);
        var conexion = new MySqlConnection(e.Cadena);
        await conexion.OpenAsync();
        var columnas = await ColumnasCopiablesAsync(conexion);
        await using (var molde = new MySqlCommand($"CREATE TEMPORARY TABLE tmp_doc AS SELECT {columnas} FROM ven_documento LIMIT 1", conexion))
        {
            _ = await molde.ExecuteNonQueryAsync();
        }

        await e.EjecutarAsync($"SET FOREIGN_KEY_CHECKS = 0; DELETE FROM ven_documento WHERE empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}')");
        var transaccion = await conexion.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        foreach (var sql in new[]
        {
            "UPDATE tmp_doc SET id = UUID_TO_BIN(UUID()), folio = 'AJ-2', folio_numero = 2",
            $"INSERT INTO ven_documento ({columnas}) SELECT {columnas} FROM tmp_doc",
        })
        {
            await using var comando = new MySqlCommand(sql, conexion, transaccion);
            _ = await comando.ExecuteNonQueryAsync();
        }

        return (conexion, transaccion);
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT059_3_EditarEmpresa_toma_el_bloqueo_y_espera_a_la_venta_sin_confirmar_que_luego_se_confirma()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var (conexion, transaccion) = await VentaSinConfirmarAsync(e, t, "ZH-4");
        await using var _c = conexion;
        await using var _t = transaccion;

        var cambio = e.ReemplazarAsync(Ruta, t.Admin, Cuerpo("America/Mexico_City"));
        // El cambio de zona debe esperar a la venta sin confirmar: si termina antes del plazo, no tomó el bloqueo de la empresa.
        _ = await Assert.ThrowsAsync<TimeoutException>(() => cambio.WaitAsync(TimeSpan.FromMilliseconds(2500)));
        Assert.Equal("UTC", await ZonaAsync(e));

        await transaccion.CommitAsync();
        var r = await cambio;
        Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado);
        Assert.Equal("core.empresa.zona_con_operacion", r.Codigo);
        Assert.Equal("UTC", await ZonaAsync(e));
    }

    [Fact(Timeout = 240_000)]
    public async Task AC_IT059_3_EditarEmpresa_espera_a_la_venta_sin_confirmar_y_si_se_revierte_el_cambio_se_acepta()
    {
        using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var t = await e.TiendaAsync();
        var (conexion, transaccion) = await VentaSinConfirmarAsync(e, t, "ZH-5");
        await using var _c = conexion;
        await using var _t = transaccion;

        var cambio = e.ReemplazarAsync(Ruta, t.Admin, Cuerpo("America/Mexico_City"));
        // El cambio de zona debe esperar a la venta sin confirmar: si termina antes del plazo, no tomó el bloqueo de la empresa.
        _ = await Assert.ThrowsAsync<TimeoutException>(() => cambio.WaitAsync(TimeSpan.FromMilliseconds(2500)));

        await transaccion.RollbackAsync();
        var r = await cambio;
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
        Assert.Equal("America/Mexico_City", await ZonaAsync(e));
    }

    [Fact(Timeout = 300_000)]
    public async Task AC_IT059_3_una_venta_simultanea_al_cambio_de_zona_termina_sin_bloqueo_mutuo_y_sin_zona_cambiada_bajo_una_venta_anterior()
    {
        for (var intento = 0; intento < 3; intento++)
        {
            using var e = await EscenarioVentas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
            var t = await e.TiendaAsync();
            var producto = await e.ProductoAsync(t, "ZH-R", 20m, existencia: 10m, costo: 8m);
            var calculo = await e.CalcularAsync(t.Admin, [new(producto, 1m)]);
            var total = calculo.Cuerpo.GetProperty("totales").GetProperty("total").GetDecimal();

            var venta = e.VenderAsync(t.Admin, EscenarioVentas.NuevoId(), [new(producto, 1m)], total);
            var cambio = e.ReemplazarAsync(Ruta, t.Admin, Cuerpo("America/Mexico_City"));
            var (ventaR, cambioR) = (await venta, await cambio);

            Assert.Equal(HttpStatusCode.Created, ventaR.Estado);
            Assert.Contains(cambioR.Estado, new[] { HttpStatusCode.OK, HttpStatusCode.UnprocessableEntity });
            if (cambioR.Estado == HttpStatusCode.UnprocessableEntity)
            {
                // La venta ganó: la zona quedó como estaba.
                Assert.Equal("core.empresa.zona_con_operacion", cambioR.Codigo);
                Assert.Equal("UTC", await ZonaAsync(e));
            }
            else
            {
                // El cambio ganó: la venta esperó a que terminara, así que no hubo venta bajo la zona anterior. Una segunda zona ya no cambia.
                Assert.Equal("America/Mexico_City", await ZonaAsync(e));
                var otra = await e.ReemplazarAsync(Ruta, t.Admin, Cuerpo("America/Bogota", version: 2));
                Assert.Equal("core.empresa.zona_con_operacion", otra.Codigo);
            }
        }
    }
}
