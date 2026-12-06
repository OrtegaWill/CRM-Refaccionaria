using System.Net;
using System.Text.Json;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>
/// IT-369 (P-15, consultas-pos C5), BR-FIN-002: equivalencia del filtro <c>vencidos</c> de <c>GET /por-cobrar</c> en los bordes del vencimiento, con días de gracia y con la zona horaria
/// de la sucursal. Los resultados esperados son literales: valen igual antes y después de reescribir la condición para que use índice. Datos ficticios.
/// </summary>
public sealed class CarteraVencimientosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 120_000)]
    public async Task BR_FIN_002_el_filtro_de_vencidos_respeta_el_borde_los_dias_de_gracia_y_la_zona_de_la_sucursal()
    {
        using var e = await EscenarioFinanzas.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await e.EjecutarAsync("UPDATE core_empresa SET zona_horaria = 'America/Mexico_City'");

        // 05:59 UTC del 1 de diciembre todavía es 30 de noviembre en la sucursal (UTC-6).
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 5, 59, 0, TimeSpan.Zero);
        var admin = await e.UsuarioFinAsync("admin");
        var cliente = await e.ClienteAsync(admin, "Cliente ficticio de cartera");
        _ = await e.LineaOkAsync(admin, cliente, 100_000m, 30);

        // Todos nacen sin vencer; después se les fija el vencimiento, la fecha y el saldo que pide cada borde.
        var casos = new (string Clave, string Vence, string Fecha, bool Saldado, string? Estado)[]
        {
            ("anio", "2025-11-30", "2025-10-01", false, null),
            ("anioMas1", "2025-12-01", "2025-10-01", false, null),
            ("pagadoViejo", "2025-01-15", "2025-01-01", true, "saldado"),
            ("cancelado", "2025-02-15", "2025-02-01", true, "cancelado"),
            ("antier", "2026-11-28", "2026-10-01", false, null),
            ("ayerB", "2026-11-29", "2026-10-02", false, null),
            ("ayerA", "2026-11-29", "2026-10-01", false, null),
            ("ayerA2", "2026-11-29", "2026-10-01", false, null),
            ("hoy", "2026-11-30", "2026-10-01", false, null),
            ("manana", "2026-12-01", "2026-10-01", false, null),
        };
        var ids = new Dictionary<string, string>();
        var numero = 0;
        foreach (var c in casos)
        {
            var creado = await e.VentaConFolioAsync(admin, cliente, 100m, ++numero, fecha: e.Reloj.Ahora);
            ids[c.Clave] = creado.DocumentoPorCobrarId.ToString();
        }

        foreach (var c in casos)
        {
            await e.EjecutarAsync(
                $"UPDATE fin_documento_cobrar SET vence = '{c.Vence}', fecha_documento = '{c.Fecha}'"
                + (c.Saldado ? $", saldo = 0, estado = '{c.Estado}'" : string.Empty)
                + $" WHERE id = UUID_TO_BIN('{ids[c.Clave]}')");
        }

        int? versionDeGracia = null;

        // Orden total: vencimiento, fecha del documento e identificador.
        string[] empatados = [.. new[] { "ayerA", "ayerA2" }.OrderBy(k => ids[k], StringComparer.Ordinal)];
        string[] orden = ["pagadoViejo", "cancelado", "anio", "anioMas1", "antier", empatados[0], empatados[1], "ayerB", "hoy", "manana"];

        await ComprobarAsync(["anio", "anioMas1", "antier", empatados[0], empatados[1], "ayerB"]);

        // Un minuto después ya es 1 de diciembre en la sucursal: el que vencía «hoy» ya está vencido.
        e.Reloj.Ahora = new DateTimeOffset(2026, 12, 1, 6, 0, 0, TimeSpan.Zero);
        await ComprobarAsync(["anio", "anioMas1", "antier", empatados[0], empatados[1], "ayerB", "hoy"]);

        // Un día de gracia: vence + 1 < 1 de diciembre; el 30 de noviembre queda fuera.
        await GraciaAsync(1);
        await ComprobarAsync(["anio", "anioMas1", "antier", empatados[0], empatados[1], "ayerB"]);

        await GraciaAsync(2);
        await ComprobarAsync(["anio", "anioMas1", "antier"]);

        // El máximo del parámetro cruza el año: 2025-11-30 + 365 es 2026-11-30; 2025-12-01 + 365 es el propio hoy y no cuenta.
        await GraciaAsync(365);
        await ComprobarAsync(["anio"]);

        async Task GraciaAsync(int dias)
        {
            var r = await e.ReemplazarAsync("/api/v1/core/parametros/fin.dias_gracia", admin, new { nivel = "empresa", valor = dias, version = versionDeGracia });
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            versionDeGracia = r.Cuerpo.GetProperty("valores")[0].GetProperty("version").GetInt32();
        }

        async Task ComprobarAsync(string[] vencidos)
        {
            await ListaAsync("", orden, vencidos);
            await ListaAsync("&vencidos=true", vencidos, vencidos);
            await ListaAsync("&vencidos=false", [.. orden.Except(vencidos)], vencidos);
            await ListaAsync("&estado=abierto", [.. orden.Except(["pagadoViejo", "cancelado"])], vencidos);
            await ListaAsync("&estado=abierto&vencidos=false", [.. orden.Except(["pagadoViejo", "cancelado"]).Except(vencidos)], vencidos);
            await ListaAsync($"&terceroId={cliente}&vencidos=true", vencidos, vencidos);
        }

        async Task ListaAsync(string filtro, string[] esperados, string[] vencidos)
        {
            var r = await e.ObtenerAsync("/api/v1/fin/por-cobrar?tamano=50" + filtro, admin);
            Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
            var datos = r.Cuerpo.GetProperty("datos").EnumerateArray().ToList();
            Assert.Equal(esperados, datos.Select(Clave).ToArray());
            Assert.Equal(esperados.Length, r.Cuerpo.GetProperty("total").GetInt32());
            Assert.All(datos, d => Assert.Equal(vencidos.Contains(Clave(d)), d.GetProperty("vencido").GetBoolean()));
        }

        string Clave(JsonElement d) => ids.Single(x => x.Value == d.GetProperty("id").GetString()).Key;
    }
}
