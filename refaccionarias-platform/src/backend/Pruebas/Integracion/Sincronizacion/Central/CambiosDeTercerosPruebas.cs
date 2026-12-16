using System.Globalization;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Plataforma.Sincronizacion.Dominio;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-668 (SPEC-SYN-002 §8.8 y §9.1): el central baja a las sucursales los terceros creados o editados en otra. A (S2) envía la foto, el central la aplica y registra un cambio por
/// destino; B (S1, la sucursal enlazada del arnés) lo baja en el latido y lo escribe en <c>ter_tercero</c> y sus hijos. Dos sucursales de la misma empresa, más una de otra
/// empresa que no recibe nada. Tipos y campos, literales propios (L4). Datos ficticios.
/// </summary>
public sealed class CambiosDeTercerosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Creado = "ter.tercero.creado";
    private const string Actualizado = "ter.tercero.actualizado";
    private static readonly Guid A = EscenarioDeSesion.OtraSucursalId;
    private static readonly Guid B = EscenarioDeSesion.SucursalId;
    private static readonly Guid DeOtraEmpresa = Guid.Parse("00000000-0000-7000-8000-0000006680c5");
    private static readonly DateTimeOffset Alta = new(2026, 12, 1, 15, 0, 0, TimeSpan.Zero);

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    private static string Fecha(DateTimeOffset f) => "\"" + f.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture) + "\"";

    private static string Auditoria(int version, DateTimeOffset? actualizado) =>
        $"\"creadoEn\":{Fecha(Alta)},\"creadoPor\":null,\"dispositivoId\":null,\"actualizadoEn\":{(actualizado is { } a ? Fecha(a) : "null")},\"actualizadoPor\":null,\"version\":{version}";

    private static string Contacto(Guid id, string nombre, string telefono, bool principal) =>
        $"{{\"contactoId\":\"{id}\",\"nombre\":\"{nombre}\",\"puesto\":null,\"telefono\":\"{telefono}\",\"telefonoAlterno\":null,\"correo\":null,\"preferenciaContacto\":null,"
        + $"\"esPrincipal\":{(principal ? "true" : "false")},\"consentimientoComunicaciones\":false,\"consentimientoEn\":null,\"activo\":true,{Auditoria(1, null)}}}";

    /// <summary>La foto completa del tercero, escrita a mano.</summary>
    private static string Foto(Guid tercero, string nombre, int version, DateTimeOffset? actualizado, params string[] contactos) =>
        $"{{\"terceroId\":\"{tercero}\",\"tipoPersona\":\"moral\",\"nombre\":\"{nombre}\",\"nombreComercial\":null,\"identificadorFiscal\":null,\"claveExterna\":null,"
        + "\"clasificacionId\":null,\"estado\":\"activo\",\"bloqueadoVentas\":false,\"bloqueadoCompras\":false,\"incompleto\":false,\"esPublicoGeneral\":false,"
        + $"{Auditoria(version, actualizado)},\"versionAnterior\":{(version > 1 ? version - 1 : "null")},\"roles\":[\"cliente\"],\"contactos\":[{string.Join(",", contactos)}],"
        + "\"direcciones\":[],\"condicionesCliente\":null,\"condicionesProveedor\":null}";

    private static Task<long> CambiosParaAsync(SucursalEnlazada p, Guid sucursal) => p.EnCentralAsync($"SELECT COUNT(*) FROM syn_cambio WHERE sucursal_id = {Bin(sucursal)}");

    private static Task<long> BitacoraAsync(SucursalEnlazada p, Guid tercero, string accion) =>
        p.EnSucursalAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'ter_tercero' AND entidad_id = {Bin(tercero)} AND accion = '{accion}'");

    private static async Task BajarAsync(SucursalEnlazada p)
    {
        Assert.Equal(VueltaDelEnlace.Enviada, await p.LatidoAsync());
        Assert.Equal(VueltaDeCambios.Aplicados, await p.EnAlcanceAsync(s => s.GetRequiredService<BajarCambios>().EjecutarAsync(CancellationToken.None)));
        Assert.Equal(0, await p.EnSucursalAsync("SELECT COUNT(*) FROM syn_enlace WHERE vigente = 1 AND cambios_detenidos IS NOT NULL"));
    }

    private static async Task<(SucursalEnlazada P, string TokenA, IDisposable ServidorA)> EnlazarAsync(MySqlDesechable mysql, string migraciones)
    {
        var p = await SucursalEnlazada.CrearAsync(mysql, migraciones);
        var (_, tokenA, servidorA) = await p.Central.EnlaceConTokenAsync(A);
        return (p, tokenA, servidorA);
    }

    [Fact(Timeout = 300_000)]
    public async Task IT668_1_SPEC_SYN_002_8_8_un_cliente_editado_en_A_llega_a_B_con_sus_contactos_y_aplicarlo_dos_veces_no_duplica()
    {
        var (p, tokenA, servidorA) = await EnlazarAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _p = p;
        using var _a = servidorA;
        _ = await p.Central.EjecutarSqlAsync(
            $"INSERT INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES ({Bin(DeOtraEmpresa)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, 'X1', 'Sucursal Ajena', UTC_TIMESTAMP(3)); "
            + "INSERT INTO syn_sucursal_enlace (id, organizacion_id, empresa_id, sucursal_id, estado, modo, creado_en, actualizado_en) VALUES "
            + $"(UUID_TO_BIN(UUID()), {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, {Bin(DeOtraEmpresa)}, 'porEnlazar', 'adoptar', UTC_TIMESTAMP(3), UTC_TIMESTAMP(3))");

        var tercero = Guid.CreateVersion7();
        var (c1, c2) = (Guid.CreateVersion7(), Guid.CreateVersion7());
        var alta = Foto(tercero, "Fletes Ficticios 668", 1, null, Contacto(c1, "Contacto Uno", "5550006681", true));
        var edicion = Foto(tercero, "Fletes Ficticios 668 Editado", 2, Alta.AddHours(1), Contacto(c1, "Contacto Uno", "5550006689", true), Contacto(c2, "Contacto Dos", "5550006682", false));
        await ArnesDeAplicacion.EnviarAsync(p.Central, tokenA, A, 1, [new(Creado, alta, ArnesDeAplicacion.G(1, 0x668)), new(Actualizado, edicion, ArnesDeAplicacion.G(2, 0x668))]);
        Assert.Equal(2, (await p.Central.AplicarAsync(A)).Aplicadas);

        // Mutación 4: un cambio por evento para B; nada para A (origen) ni para la sucursal de otra empresa.
        Assert.Equal(2, await CambiosParaAsync(p, B));
        Assert.Equal(0, await CambiosParaAsync(p, A));
        Assert.Equal(0, await CambiosParaAsync(p, DeOtraEmpresa));

        // Mutación 1: lo editado en A llega a B, con sus contactos y su rol, y deja bitácora.
        await BajarAsync(p);
        Assert.Equal(2, await p.EnSucursalAsync("SELECT cursor_cambios FROM syn_enlace WHERE vigente = 1"));
        Assert.Equal(1, await p.EnSucursalAsync(
            $"SELECT COUNT(*) FROM ter_tercero WHERE id = {Bin(tercero)} AND empresa_id = {Bin(EscenarioDeSesion.EmpresaId)} AND version = 2 AND nombre = 'Fletes Ficticios 668 Editado'"));
        Assert.Equal(1, await p.EnSucursalAsync($"SELECT COUNT(*) FROM ter_contacto WHERE id = {Bin(c1)} AND telefono = '5550006689' AND es_principal = 1"));
        Assert.Equal(2, await p.EnSucursalAsync($"SELECT COUNT(*) FROM ter_contacto WHERE tercero_id = {Bin(tercero)}"));
        Assert.Equal(1, await p.EnSucursalAsync($"SELECT COUNT(*) FROM ter_tercero_rol WHERE tercero_id = {Bin(tercero)} AND rol = 'cliente'"));
        Assert.Equal(2, await BitacoraAsync(p, tercero, "cambio_del_central"));

        // Mutación 2: bajar todo otra vez (cursor en cero) no duplica el tercero, sus contactos ni su rol, ni deja más bitácora.
        await p.Sucursal.EjecutarAsync("UPDATE syn_enlace SET cursor_cambios = 0 WHERE vigente = 1");
        await BajarAsync(p);
        Assert.Equal(1, await p.EnSucursalAsync($"SELECT COUNT(*) FROM ter_tercero WHERE id = {Bin(tercero)} AND version = 2"));
        Assert.Equal(2, await p.EnSucursalAsync($"SELECT COUNT(*) FROM ter_contacto WHERE tercero_id = {Bin(tercero)}"));
        Assert.Equal(1, await p.EnSucursalAsync($"SELECT COUNT(*) FROM ter_tercero_rol WHERE tercero_id = {Bin(tercero)}"));
        Assert.Equal(2, await BitacoraAsync(p, tercero, "cambio_del_central"));

        // Una foto vieja que vuelve a llegar al central no se reenvía.
        await ArnesDeAplicacion.EnviarAsync(p.Central, tokenA, A, 3, [new(Creado, alta, ArnesDeAplicacion.G(3, 0x668))]);
        Assert.Equal(1, (await p.Central.AplicarAsync(A)).Aplicadas);
        Assert.Equal(2, await CambiosParaAsync(p, B));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT668_2_D1_una_edicion_local_de_la_misma_version_se_queda_con_rastro_y_la_version_mayor_gana()
    {
        var (p, tokenA, servidorA) = await EnlazarAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _p = p;
        using var _a = servidorA;
        var tercero = Guid.CreateVersion7();
        var c1 = Guid.CreateVersion7();
        await ArnesDeAplicacion.EnviarAsync(p.Central, tokenA, A, 1, [new(Creado, Foto(tercero, "Refacciones Ficticias 668", 1, null, Contacto(c1, "Uno", "5550006683", true)), ArnesDeAplicacion.G(1, 0x669))]);
        Assert.Equal(1, (await p.Central.AplicarAsync(A)).Aplicadas);
        await BajarAsync(p);

        // B edita localmente (versión 2) antes de que llegue la edición de A sobre la misma versión.
        await p.Sucursal.EjecutarAsync(
            $"UPDATE ter_tercero SET nombre = 'Nombre Local 668', version = 2, actualizado_en = '2026-12-01 15:30:00.000' WHERE id = {Bin(tercero)}");
        await ArnesDeAplicacion.EnviarAsync(p.Central, tokenA, A, 2,
            [new(Actualizado, Foto(tercero, "Nombre de A 668", 2, Alta.AddHours(2), Contacto(c1, "Uno", "5550006683", true)), ArnesDeAplicacion.G(2, 0x669))]);
        Assert.Equal(1, (await p.Central.AplicarAsync(A)).Aplicadas);
        await BajarAsync(p);

        // Mutación 5: la local se queda y el cambio descartado queda en bitácora con las dos versiones.
        Assert.Equal(1, await p.EnSucursalAsync($"SELECT COUNT(*) FROM ter_tercero WHERE id = {Bin(tercero)} AND nombre = 'Nombre Local 668' AND version = 2"));
        Assert.Equal(1, await BitacoraAsync(p, tercero, "cambio_del_central_descartado"));
        Assert.Equal(1, await p.EnSucursalAsync(
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad_id = {Bin(tercero)} AND accion = 'cambio_del_central_descartado' AND JSON_EXTRACT(valores_anteriores, '$.version') = 2 AND JSON_EXTRACT(valores_nuevos, '$.version') = 2"));

        // Una versión mayor gana sobre la local.
        await ArnesDeAplicacion.EnviarAsync(p.Central, tokenA, A, 3,
            [new(Actualizado, Foto(tercero, "Nombre de A 668 v3", 3, Alta.AddHours(3), Contacto(c1, "Uno", "5550006683", true)), ArnesDeAplicacion.G(3, 0x669))]);
        Assert.Equal(1, (await p.Central.AplicarAsync(A)).Aplicadas);
        await BajarAsync(p);
        Assert.Equal(1, await p.EnSucursalAsync($"SELECT COUNT(*) FROM ter_tercero WHERE id = {Bin(tercero)} AND nombre = 'Nombre de A 668 v3' AND version = 3"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT668_3_D2_una_referencia_que_falta_detiene_sin_guardar_y_un_tercero_de_otra_empresa_no_se_toca()
    {
        var (p, _, servidorA) = await EnlazarAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _p = p;
        using var _a = servidorA;

        async Task<ResultadoDeAplicacion> AplicarEnBAsync(string datos)
        {
            var cambio = new SobreDeCambio(
                Guid.CreateVersion7(), Actualizado, 1, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, B, 1, Alta, datos);
            ResultadoDeAplicacion? aplicado = null;
            _ = await p.EnAlcanceAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    aplicado = await s.GetServices<IAplicadorDeCambio>().Single(a => a.Tipos.Contains(Actualizado)).AplicarAsync(cambio, ct);
                    return aplicado.Tipo == TipoDeAplicacion.Aplicado ? Resultado.Correcto() : Resultado.Fallo(ErroresSincronizacion.OperacionDetenida());
                },
                CancellationToken.None));
            return aplicado!;
        }

        // D2: la clasificación no está y la foto no la trae: Falta, y nada queda escrito.
        var conFalta = Guid.CreateVersion7();
        var falta = await AplicarEnBAsync(Foto(conFalta, "Con Falta 668", 1, null).Replace("\"clasificacionId\":null", $"\"clasificacionId\":\"{Guid.CreateVersion7()}\"", StringComparison.Ordinal));
        Assert.Equal(TipoDeAplicacion.Falta, falta.Tipo);
        Assert.Equal(0, await p.EnSucursalAsync($"SELECT COUNT(*) FROM ter_tercero WHERE id = {Bin(conFalta)}"));

        // Mutación 4 (en la sucursal): un tercero que en B es de otra empresa no se toca.
        var ajeno = Guid.CreateVersion7();
        await p.Sucursal.EjecutarAsync(
            $"INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_busqueda, creado_en, version) VALUES ({Bin(ajeno)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, 'moral', 'Ajeno 668', 'ajeno 668', UTC_TIMESTAMP(3), 1)");
        var otra = await AplicarEnBAsync(Foto(ajeno, "Pisado 668", 5, Alta.AddHours(1)));
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, otra.Tipo);
        Assert.Equal(TipoDeAplicacion.OtraEmpresa, (await AplicarEnBAsync(Foto(ajeno, "Pisado 668", 1, null))).Tipo); // misma versión: no se acepta como descartado
        Assert.Equal(0, await p.EnSucursalAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad_id = {Bin(ajeno)}"));
        Assert.Equal(1, await p.EnSucursalAsync($"SELECT COUNT(*) FROM ter_tercero WHERE id = {Bin(ajeno)} AND nombre = 'Ajeno 668' AND version = 1"));
    }
}
