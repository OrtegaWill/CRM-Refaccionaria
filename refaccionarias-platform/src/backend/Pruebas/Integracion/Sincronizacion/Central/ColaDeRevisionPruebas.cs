using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Api;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;
using static Plataforma.Pruebas.Integracion.Sincronizacion.Central.ArnesDeAplicacion;
using M = Plataforma.Pruebas.Integracion.Sincronizacion.Central.ModuloDeAplicacionDePrueba;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-419 (SYN-03): casos de uso de la cola de revisión (SPEC-SYN-002 §8.4; FR-SYN-009). Criterio 9 de la ficha: nota obligatoria, bitácora con
/// quién y la nota, descartar solo lo informativo (D-419-1), otra empresa y revisión ya cerrada (D-419-6). Datos ficticios.
/// </summary>
public sealed class ColaDeRevisionPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Dictionary<string, string?> ConAvisosInformativos = new() { ["Plataforma:Sincronizacion:Aplicacion:TiposInformativos:0"] = M.Aviso };

    [Fact(Timeout = 180_000)]
    public async Task IT419_9_resolver_pide_nota_deja_bitacora_y_solo_descarta_lo_informativo()
    {
        var (c, e, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto, ConAvisosInformativos);
        await using var _c = c;
        using var _s = servidor;
        var dinero = G(902);
        e.DocumentosQueFallan[dinero] = true;
        await EnviarAsync(c, token, S1, 1, [new(M.Aviso, "{\"aviso\":\"ficticio\"}", G(1, 0xa01)), Linea(2, dinero, "2417.63")]);
        Assert.Equal(2, (await c.AplicarAsync(S1)).Detenidas);
        var aviso = await IdDeRevisionAsync(c, 1);
        var venta = await IdDeRevisionAsync(c, 2);

        Assert.Equal("syn.revision.nota_obligatoria", (await c.ResolverAsync(aviso, "descartar", null)).Error!.Codigo);
        Assert.Equal("syn.revision.nota_obligatoria", (await c.ResolverAsync(aviso, "descartar", "   ")).Error!.Codigo);
        Assert.Equal("syn.revision.nota_obligatoria", (await c.ResolverAsync(aviso, "descartar", new string('n', 501))).Error!.Codigo);
        Assert.Equal("syn.revision.accion_no_valida", (await c.ResolverAsync(aviso, "borrar", Nota)).Error!.Codigo);
        Assert.Equal("syn.revision.no_descartable", (await c.ResolverAsync(venta, "descartar", Nota)).Error!.Codigo);
        Assert.Equal("enRevision", await EstadoDeEventoAsync(c, S1, 2));

        var deOtraEmpresa = new SesionDelPortal(EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.OtraEmpresaId, EscenarioCentral.AdministradorId);
        Assert.Equal("core.no_existe", (await c.ResolverAsync(aviso, "descartar", Nota, deOtraEmpresa)).Error!.Codigo);
        Assert.Equal(0, await NumeroAsync(c, "SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision'"));

        var descartada = await c.ResolverAsync(aviso, "descartar", Nota);

        Assert.True(descartada.EsCorrecto, descartada.Error?.Codigo);
        Assert.Equal(("cerrada", "descartada", Nota, EscenarioCentral.AdministradorId), (descartada.Valor.Estado, descartada.Valor.Resolucion, descartada.Valor.Nota, descartada.Valor.ResueltoPor));
        Assert.Equal("descartado", await EstadoDeEventoAsync(c, S1, 1));
        Assert.Equal(1, await AplicadoHastaAsync(c, S1));
        Assert.Equal(1, await NumeroAsync(c,
            $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision' AND entidad_id = UUID_TO_BIN('{aviso}') AND accion = 'descartar' "
            + $"AND usuario_id = UUID_TO_BIN('{EscenarioCentral.AdministradorId}') AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.nota')) = '{Nota}'"));
        // D-419-6: una revisión ya cerrada es un conflicto (409), no una regla (422).
        var otraDescarta = (await c.ResolverAsync(aviso, "descartar", Nota)).Error!;
        var otraReintenta = (await c.ResolverAsync(aviso, "reintentar", Nota)).Error!;
        Assert.Equal(("syn.revision.ya_resuelta", 409), (otraDescarta.Codigo, EstadoHttp(otraDescarta)));
        Assert.Equal(("syn.revision.ya_resuelta", 409), (otraReintenta.Codigo, EstadoHttp(otraReintenta)));
        Assert.Equal(409, EstadoHttp(new ErrorRegla("syn.revision.ocupada", "ocupada")));
        Assert.Equal(422, EstadoHttp(new ErrorRegla("syn.revision.no_descartable", "no descartable")));
        Assert.Equal(422, EstadoHttp(new ErrorRegla("syn.revision.nota_obligatoria", "sin nota")));
        Assert.Equal(404, EstadoHttp(new ErrorRegla("core.no_existe", "no existe")));

        // Reintentar lo que sigue fallando: abierta, un intento más y su bitácora.
        var otraVez = await c.ResolverAsync(venta, "reintentar", Nota);
        Assert.True(otraVez.EsCorrecto, otraVez.Error?.Codigo);
        Assert.Equal(("enRevision", 2), (otraVez.Valor.Estado, otraVez.Valor.Intentos));
        Assert.Equal(1, await NumeroAsync(c, $"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'revision' AND entidad_id = UUID_TO_BIN('{venta}') AND accion = 'reintentar'"));

        await using var alcance = c.Servicios.CreateAsyncScope();
        var consulta = alcance.ServiceProvider.GetRequiredService<ConsultarRevisiones>();
        Assert.Equal([venta], (await consulta.EjecutarAsync(EscenarioCentral.Sesion, true, CancellationToken.None)).Select(r => r.Id));
        Assert.Equal([venta, aviso], (await consulta.EjecutarAsync(EscenarioCentral.Sesion, false, CancellationToken.None)).Select(r => r.Id));
        Assert.Empty(await consulta.EjecutarAsync(deOtraEmpresa, false, CancellationToken.None));
    }

    /// <summary>La respuesta HTTP que da SYN a un error de caso de uso (la traducción de <c>RutasComunes</c>, interna del módulo).</summary>
    private static int EstadoHttp(ErrorRegla error)
    {
        var traductor = typeof(SincronizacionModulo).Assembly.GetType("Plataforma.Sincronizacion.Api.RutasComunes", throwOnError: true)!
            .GetMethod("ErrorDeRegla", BindingFlags.Public | BindingFlags.Static)!;
        var resultado = (IStatusCodeHttpResult)traductor.Invoke(null, [new DefaultHttpContext(), error])!;
        return resultado.StatusCode!.Value;
    }

    [Fact(Timeout = 180_000)]
    public async Task IT419_9_sin_lista_del_negocio_nada_se_descarta()
    {
        var (c, _, token, servidor) = await CentralAsync(MySql, RutaDeMigracionesDelProducto);
        await using var _c = c;
        using var _s = servidor;
        await EnviarAsync(c, token, S1, 1, [new(M.Aviso, "{\"aviso\":\"ficticio\"}", G(1, 0xa01))]);
        _ = await c.AplicarAsync(S1);

        Assert.Equal("syn.revision.no_descartable", (await c.ResolverAsync(await IdDeRevisionAsync(c, 1), "descartar", Nota)).Error!.Codigo);
        Assert.Equal("enRevision", await EstadoDeEventoAsync(c, S1, 1));
    }
}
