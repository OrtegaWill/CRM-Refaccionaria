using System.Net;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-844 (SPEC-SYN-001 §7; DEC-314): el código de un solo uso y la huella única aguantan peticiones simultáneas, con estado exacto. Kestrel
/// real y certificados efímeros. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class ActivacionDeEquipoConcurrentePruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    [Fact(Timeout = 240_000)]
    public async Task CA_314_01_dos_conexiones_con_certificados_distintos_usan_el_mismo_codigo_a_la_vez_y_solo_una_activa_el_equipo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();

        for (var ronda = 0; ronda < 3; ronda++)
        {
            var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, $"Caja {ronda}");
            using var a = MontajeConCertificadoDeCliente.NuevoCertificado();
            using var b = MontajeConCertificadoDeCliente.NuevoCertificado();
            var antes = await e.ContarAsync("syn_intento_activacion");

            var respuestas = await Task.WhenAll(
                Task.Run(() => ActivacionDeEquipoPruebas.ActivarAsync(m, a, ActivacionDeEquipoPruebas.Cuerpo(codigo))),
                Task.Run(() => ActivacionDeEquipoPruebas.ActivarAsync(m, b, ActivacionDeEquipoPruebas.Cuerpo(codigo))));

            Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
            var perdedora = respuestas.Single(r => r.Estado != HttpStatusCode.Created);
            Assert.True(perdedora.Estado == HttpStatusCode.UnprocessableEntity, $"{perdedora.Numero}: {perdedora.Texto}");
            Assert.Equal("syn.activacion.no_valida", perdedora.Codigo);
            var ganadora = respuestas[0].Estado == HttpStatusCode.Created ? a : b;
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{ActivacionDeEquipoPruebas.DePc(id)} AND estado = 'activa' AND HEX(huella) = '{ActivacionDeEquipoPruebas.Hex(ganadora)}'"));
            Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", $"pc_id = UUID_TO_BIN('{id}') AND usado_en IS NOT NULL"));
            Assert.Equal(1L, await e.ContarAsync("core_bitacora", $"entidad = 'pc' AND accion = 'activar' AND entidad_id = UUID_TO_BIN('{id}')"));
            Assert.Equal(antes + 1, await e.ContarAsync("syn_intento_activacion"));
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task Cuatro_certificados_distintos_con_el_mismo_codigo_a_la_vez_dejan_un_solo_equipo_activo()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var (id, codigo) = await ActivacionDeEquipoPruebas.PendienteAsync(e, await e.AdministradorAsync(), "Caja 1");
        var certificados = Enumerable.Range(0, 4).Select(_ => MontajeConCertificadoDeCliente.NuevoCertificado()).ToList();
        try
        {
            var respuestas = await Task.WhenAll(certificados.Select(c => Task.Run(() => ActivacionDeEquipoPruebas.ActivarAsync(m, c, ActivacionDeEquipoPruebas.Cuerpo(codigo)))));

            Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
            Assert.All(respuestas.Where(r => r.Estado != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.UnprocessableEntity, r.Estado));
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", "huella IS NOT NULL"));
            Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"{ActivacionDeEquipoPruebas.DePc(id)} AND estado = 'activa'"));
            Assert.Equal(3L, await e.ContarAsync("syn_intento_activacion"));
        }
        finally
        {
            certificados.ForEach(c => c.Dispose());
        }
    }

    [Fact(Timeout = 240_000)]
    public async Task Un_mismo_certificado_con_los_codigos_de_dos_PCs_a_la_vez_deja_la_huella_en_una_sola_y_la_otra_sigue_pendiente()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        await using var m = await MontajeConCertificadoDeCliente.CrearAsync(e, RutaDeMigracionesDelProducto);
        var admin = await e.AdministradorAsync();
        var (idA, codigoA) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 1");
        var (idB, codigoB) = await ActivacionDeEquipoPruebas.PendienteAsync(e, admin, "Caja 2");
        using var cert = MontajeConCertificadoDeCliente.NuevoCertificado();

        var respuestas = await Task.WhenAll(
            Task.Run(() => ActivacionDeEquipoPruebas.ActivarAsync(m, cert, ActivacionDeEquipoPruebas.Cuerpo(codigoA))),
            Task.Run(() => ActivacionDeEquipoPruebas.ActivarAsync(m, cert, ActivacionDeEquipoPruebas.Cuerpo(codigoB))));

        Assert.Equal(1, respuestas.Count(r => r.Estado == HttpStatusCode.Created));
        Assert.True(respuestas.Single(r => r.Estado != HttpStatusCode.Created).Estado == HttpStatusCode.UnprocessableEntity);
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"HEX(huella) = '{ActivacionDeEquipoPruebas.Hex(cert)}' AND estado = 'activa'"));
        Assert.Equal(1L, await e.ContarAsync("syn_dispositivo", $"id IN (UUID_TO_BIN('{idA}'), UUID_TO_BIN('{idB}')) AND estado = 'pendiente' AND huella IS NULL"));
        Assert.Equal(1L, await e.ContarAsync("syn_codigo_activacion", "usado_en IS NULL"));
    }
}
