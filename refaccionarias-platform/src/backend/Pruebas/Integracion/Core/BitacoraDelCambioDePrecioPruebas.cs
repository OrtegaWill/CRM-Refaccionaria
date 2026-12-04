using System.Globalization;
using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Catalogo;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Core;

/// <summary>AC-CORE-05 (FR-CORE-010, BR-CORE-003, BR-CORE-012): el registro de bitácora de un cambio de precio de 100.00 a 120.00, campo por campo. Datos ficticios.</summary>
public sealed class BitacoraDelCambioDePrecioPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task AC_CORE_05_el_cambio_de_precio_deja_usuario_terminal_fecha_entidad_y_valores_anterior_y_nuevo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, new Dictionary<string, string?> { ["Plataforma:Sesion:VidaAccesoMinutos"] = "600" });
        var admin = await e.UsuarioAsync("admin");
        var unidad = await e.UnidadAsync(admin);
        var concepto = await e.ConceptoOkAsync(admin, unidad, "BIT-1");
        var lista = await e.ListaAsync(admin);
        Assert.Equal(HttpStatusCode.Created, (await e.PrecioAsync(admin, concepto, lista, 100.00m)).Estado);
        e.Reloj.Avanzar(TimeSpan.FromMinutes(37));
        var momento = e.Reloj.Ahora;

        var cambio = await e.PrecioAsync(admin, concepto, lista, 120.00m);

        Assert.True(cambio.Estado == HttpStatusCode.Created, "AC-CORE-05: " + cambio.Texto);
        var filtro = $"FROM core_bitacora WHERE entidad = 'cat_concepto' AND entidad_id = UUID_TO_BIN('{concepto}') AND accion = 'precio' AND JSON_EXTRACT(valores_nuevos, '$.importe') = 120";
        Assert.Equal(1, await e.ConsultarEscalarAsync<long>("SELECT COUNT(*) " + filtro));
        Task<string> Campo(string expresion) => e.ConsultarEscalarAsync<string>($"SELECT COALESCE({expresion}, 'nulo') {filtro}");

        var usuario = await e.ConsultarEscalarAsync<string>("SELECT BIN_TO_UUID(id) FROM core_usuario WHERE nombre_acceso = 'admin'");
        Assert.Equal(usuario, await Campo("BIN_TO_UUID(usuario_id)"));
        Assert.Equal(EscenarioDeSesion.DispositivoId.ToString(), await Campo("BIN_TO_UUID(dispositivo_id)"));
        Assert.Equal(EscenarioDeSesion.EmpresaId.ToString(), await Campo("BIN_TO_UUID(empresa_id)"));
        Assert.Equal(EscenarioDeSesion.SucursalId.ToString(), await Campo("BIN_TO_UUID(sucursal_id)"));
        Assert.Equal(momento.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", CultureInfo.InvariantCulture), (await Campo("DATE_FORMAT(creado_en, '%Y-%m-%d %H:%i:%s.%f')"))[..23]);

        using var antes = JsonDocument.Parse(await Campo("CAST(valores_anteriores AS CHAR)"));
        using var despues = JsonDocument.Parse(await Campo("CAST(valores_nuevos AS CHAR)"));
        Assert.Equal(100.00m, antes.RootElement.GetProperty("importe").GetDecimal());
        Assert.Equal(120.00m, despues.RootElement.GetProperty("importe").GetDecimal());
        Assert.Equal(Guid.Parse(lista), despues.RootElement.GetProperty("listaPrecioId").GetGuid());
    }
}
