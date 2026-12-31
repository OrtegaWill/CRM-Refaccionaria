using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Aplicacion.Emergencia;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion.Central;

/// <summary>
/// IT-962 (regla dura 11; SPEC-SYN-002 §7.1; SPEC-SYN-005 §5 y §7): repetir una escritura del enlace o de la emergencia del central no duplica ni cambia el
/// efecto. <c>POST /syn/enlace/ordenes/{id}/resultado</c> es idempotente por naturaleza (la orden terminada no cambia); la sesión de emergencia
/// consume su desafío una sola vez; el desafío no crea documentos y está acotado. Literales propios (L4); datos ficticios.
/// </summary>
public sealed class IdempotenciaDelEnlaceYEmergenciaPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const string Credencial = "Brisa-Cobre-Nido-9625";
    private const string Cajero = "cajero.idempotencia";
    private const string RutaDesafio = "/api/v1/syn/emergencia/sesion/desafio";
    private const string RutaSesion = "/api/v1/syn/emergencia/sesion";

    private static readonly Guid CajeroId = Guid.Parse("00000000-0000-7000-8000-000000962001");
    private static readonly Guid GerenteId = Guid.Parse("00000000-0000-7000-8000-000000962003");
    private static readonly Guid RolOperarId = Guid.Parse("00000000-0000-7000-8000-000000962011");
    private static readonly Guid RolActivarId = Guid.Parse("00000000-0000-7000-8000-000000962012");
    private static readonly Guid PcAjena = Guid.Parse("00000000-0000-7000-8000-000000962099");
    private static readonly Guid OrdenAjena = Guid.Parse("00000000-0000-7000-8000-000000962098");

    private static string Bin(Guid id) => $"UUID_TO_BIN('{id}')";

    [Fact(Timeout = 300_000)]
    public async Task IT962_1_resultado_repetido_deja_un_solo_estado_y_una_sola_bitacora_y_otro_estado_despues_de_terminada_no_la_cambia()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, token, servidor) = await c.EnlaceConTokenAsync(EscenarioDeSesion.SucursalId);
        using var _s = servidor;

        Resultado<OrdenEmitidaDto> emitida;
        await using (var alcance = c.Servicios.CreateAsyncScope())
        {
            emitida = await alcance.ServiceProvider.GetRequiredService<EmitirOrden>().EjecutarAsync(
                EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, "suspenderPc", Guid.Parse("00000000-0000-7000-8000-000000962050"), CancellationToken.None);
        }

        Assert.True(emitida.EsCorrecto, emitida.Error?.Codigo);
        var id = emitida.Valor.Id;
        var ruta = $"ordenes/{id}/resultado";
        var cuerpo = "{\"estado\":\"ejecutada\"}";

        var primera = await c.ConTokenAsync(ruta, token, cuerpo);
        Assert.True(primera.Estado == HttpStatusCode.OK, $"{(int)primera.Estado}: {primera.Texto}");
        var version = await c.EscalarAsync($"SELECT version FROM syn_orden WHERE id = {Bin(id)}");
        var resuelta = await c.EscalarAsync($"SELECT resuelta_en FROM syn_orden WHERE id = {Bin(id)}");

        // Mutación 2: la misma petición otra vez responde igual y no inserta otra fila de bitácora ni toca la orden.
        var segunda = await c.ConTokenAsync(ruta, token, cuerpo);
        Assert.True(segunda.Estado == HttpStatusCode.OK, $"{(int)segunda.Estado}: {segunda.Texto}");
        Assert.Equal(primera.Cuerpo.GetRawText(), segunda.Cuerpo.GetRawText());
        Assert.Equal(1, Convert.ToInt32(await c.EscalarAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(id)} AND estado = 'ejecutada'")));
        Assert.Equal(1, Convert.ToInt32(await c.EscalarAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'resultado' AND entidad_id = {Bin(id)}")));
        Assert.Equal(version, await c.EscalarAsync($"SELECT version FROM syn_orden WHERE id = {Bin(id)}"));
        Assert.Equal(resuelta, await c.EscalarAsync($"SELECT resuelta_en FROM syn_orden WHERE id = {Bin(id)}"));

        // Mutación 1: con otro estado, ya terminada, no cambia: 409 y la orden sigue «ejecutada».
        var otra = await c.ConTokenAsync(ruta, token, "{\"estado\":\"rechazada\",\"detalle\":\"intento tardío\"}");
        Assert.True(otra.Estado == HttpStatusCode.Conflict, $"{(int)otra.Estado}: {otra.Texto}");
        Assert.Equal("syn.orden.ya_resuelta", otra.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(1, Convert.ToInt32(await c.EscalarAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(id)} AND estado = 'ejecutada' AND detalle IS NULL")));
        Assert.Equal(1, Convert.ToInt32(await c.EscalarAsync($"SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'resultado' AND entidad_id = {Bin(id)}")));
        Assert.Equal(version, await c.EscalarAsync($"SELECT version FROM syn_orden WHERE id = {Bin(id)}"));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT962_2_resultado_de_una_orden_de_otra_sucursal_o_de_otra_empresa_es_404_y_la_deja_pendiente()
    {
        await using var c = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var (_, tokenOtra, servidor) = await c.EnlaceConTokenAsync(EscenarioDeSesion.OtraSucursalId);
        using var _s = servidor;
        var (_, _, servidorDeLaUno) = await c.EnlaceConTokenAsync(EscenarioDeSesion.SucursalId);
        using var _s2 = servidorDeLaUno;

        Resultado<OrdenEmitidaDto> deLaUno;
        await using (var alcance = c.Servicios.CreateAsyncScope())
        {
            deLaUno = await alcance.ServiceProvider.GetRequiredService<EmitirOrden>().EjecutarAsync(
                EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, "suspenderPc", Guid.Parse("00000000-0000-7000-8000-000000962051"), CancellationToken.None);
        }

        Assert.True(deLaUno.EsCorrecto, deLaUno.Error?.Codigo);
        _ = await c.EjecutarSqlAsync(
            "INSERT IGNORE INTO core_empresa (id, organizacion_id, razon_social, identificador_fiscal, moneda, zona_horaria, precios_con_impuesto, creado_en) VALUES "
            + $"({Bin(EscenarioDeSesion.OtraEmpresaId)}, {Bin(EscenarioDeSesion.OrganizacionId)}, 'Empresa Ficticia Dos', 'EMP2', 'USD', 'UTC', 1, UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            "INSERT IGNORE INTO core_sucursal (id, empresa_id, codigo, nombre, creado_en) VALUES "
            + $"({Bin(EscenarioDeSesion.SucursalDeOtraEmpresaId)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, 'S3', 'Sucursal Tres', UTC_TIMESTAMP(3))");
        _ = await c.EjecutarSqlAsync(
            "INSERT INTO syn_orden (id, organizacion_id, empresa_id, sucursal_id, tipo, cuerpo, solicitada_por, vence_en, estado, creado_en) VALUES "
            + $"({Bin(OrdenAjena)}, {Bin(EscenarioDeSesion.OrganizacionId)}, {Bin(EscenarioDeSesion.OtraEmpresaId)}, {Bin(EscenarioDeSesion.SucursalDeOtraEmpresaId)}, 'suspenderPc', "
            + $"JSON_OBJECT('dispositivoId', '{PcAjena}'), {Bin(EscenarioCentral.AdministradorId)}, DATE_ADD(UTC_TIMESTAMP(3), INTERVAL 1 DAY), 'pendiente', UTC_TIMESTAMP(3))");

        // Mutación 3: ni de otra sucursal ni de otra empresa: el mismo 404, la orden sigue pendiente y sin bitácora.
        foreach (var ajena in new[] { deLaUno.Valor.Id, OrdenAjena })
        {
            var r = await c.ConTokenAsync($"ordenes/{ajena}/resultado", tokenOtra, "{\"estado\":\"ejecutada\"}");
            Assert.True(r.Estado == HttpStatusCode.NotFound, $"{ajena}: {(int)r.Estado}: {r.Texto}");
            Assert.Equal("syn.orden.no_existe", r.Cuerpo.GetProperty("codigo").GetString());
            Assert.Equal(1, Convert.ToInt32(await c.EscalarAsync($"SELECT COUNT(*) FROM syn_orden WHERE id = {Bin(ajena)} AND estado = 'pendiente'")));
        }

        Assert.Equal(0, Convert.ToInt32(await c.EscalarAsync("SELECT COUNT(*) FROM core_bitacora WHERE entidad = 'orden' AND accion = 'resultado'")));
    }

    [Fact(Timeout = 300_000)]
    public async Task IT962_3_desafio_y_sesion_de_emergencia_repetidos_no_duplican_sesion_ni_emergencia_ni_orden()
    {
        await using var e = await SucursalEnlazada.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await e.Sucursal.AdministradorAsync();
        using var pc = await e.Sucursal.NuevaPcActivaAsync(token, "caja-idempotencia-1");
        Assert.Equal(VueltaDelEnlace.Enviada, await e.VueltaAsync());
        _ = await e.Central.AplicarAsync(EscenarioDeSesion.SucursalId);

        foreach (var (id, nombre) in new[] { (CajeroId, Cajero), (GerenteId, "gerente.idempotencia") })
        {
            _ = await e.Central.EjecutarSqlAsync(
                "INSERT INTO core_usuario (id, organizacion_id, nombre_acceso, nombre, resumen_contrasena, estado, intentos_fallidos, debe_cambiar_contrasena, creado_en, version) "
                + $"VALUES ({Bin(id)}, {Bin(EscenarioDeSesion.OrganizacionId)}, '{nombre}', 'Persona Ficticia', 'sin-contrasena', 'activo', 0, 0, UTC_TIMESTAMP(3), 1)");
        }

        foreach (var (rol, permiso, usuario) in new[] { (RolOperarId, "syn.emergencia.operar", CajeroId), (RolActivarId, "syn.emergencia.activar", GerenteId) })
        {
            _ = await e.Central.EjecutarSqlAsync(
                $"INSERT INTO core_rol (id, empresa_id, nombre, es_semilla, creado_en) VALUES ({Bin(rol)}, {Bin(EscenarioDeSesion.EmpresaId)}, 'Rol ficticio {permiso}', 0, UTC_TIMESTAMP(3))");
            _ = await e.Central.EjecutarSqlAsync(
                $"INSERT IGNORE INTO core_permiso (id, codigo, modulo, descripcion, creado_en) VALUES (UUID_TO_BIN(UUID()), '{permiso}', 'syn', 'Permiso de prueba', UTC_TIMESTAMP(3))");
            _ = await e.Central.EjecutarSqlAsync(
                $"INSERT INTO core_rol_permiso (id, rol_id, permiso_id, creado_en) SELECT UUID_TO_BIN(UUID()), {Bin(rol)}, id, UTC_TIMESTAMP(3) FROM core_permiso WHERE codigo = '{permiso}'");
            _ = await e.Central.EjecutarSqlAsync(
                "INSERT INTO core_asignacion_rol (id, usuario_id, rol_id, tipo_alcance, alcance_id, creado_en) "
                + $"VALUES (UUID_TO_BIN(UUID()), {Bin(usuario)}, {Bin(rol)}, 'sucursal', {Bin(EscenarioDeSesion.SucursalId)}, UTC_TIMESTAMP(3))");
        }

        var portal = new SesionDePortal(Guid.Parse("00000000-0000-7000-8000-000000962021"), GerenteId, EscenarioDeSesion.OrganizacionId, EscenarioDeSesion.EmpresaId, [], false);
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var alta = await alcance.ServiceProvider.GetRequiredService<AdministrarCredencialDeEmergencia>()
                .DarDeAltaAsync(portal, EscenarioDeSesion.SucursalId, CajeroId, Credencial, CancellationToken.None);
            Assert.True(alta.EsCorrecto, alta.Error?.Codigo);
        }

        _ = await e.Central.EjecutarSqlAsync(
            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), id, 'sucursal', {Bin(EscenarioDeSesion.SucursalId)}, '30', UTC_TIMESTAMP(3) FROM core_parametro_definicion WHERE codigo = 'syn.emergencia.minutos_sin_latido'");
        await using (var alcance = e.Central.Servicios.CreateAsyncScope())
        {
            var abierta = await alcance.ServiceProvider.GetRequiredService<AbrirEmergencia>()
                .EjecutarAsync(EscenarioCentral.Sesion, EscenarioDeSesion.SucursalId, "Servidor caído (prueba ficticia)", CancellationToken.None);
            Assert.True(abierta.EsCorrecto, abierta.Error?.Codigo);
        }

        // El desafío repetido: cada uno es nuevo y distinto, vive 20 como máximo por PC y no crea sesión, emergencia ni orden.
        var desafios = new List<string>();
        for (var i = 0; i < 3; i++)
        {
            var r = await e.Central.PostAsync(RutaDesafio, new { dispositivoId = pc.Id });
            Assert.True(r.Estado == HttpStatusCode.OK, $"{(int)r.Estado}: {r.Texto}");
            desafios.Add(r.Cuerpo.GetProperty("desafio").GetString()!);
        }

        Assert.Equal(3, desafios.Distinct().Count());
        Assert.Equal(3, await e.EnCentralAsync($"SELECT COUNT(*) FROM syn_desafio WHERE pc_id = {Bin(pc.Id)}"));
        Assert.Equal(0, await e.EnCentralAsync("SELECT COUNT(*) FROM core_sesion_emergencia"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_emergencia"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_orden WHERE tipo = 'suspenderVenta'"));

        // Mutación 4: la misma petición de sesión (mismo desafío firmado) dos veces: una sola sesión; la repetición es el 401 uniforme.
        var texto = desafios[0];
        var peticion = new { dispositivo = new { id = pc.Id, desafio = texto, firma = pc.Firmar(texto) }, usuario = Cajero, credencial = Credencial };
        var primera = await e.Central.PostAsync(RutaSesion, peticion);
        Assert.True(primera.Estado == HttpStatusCode.OK, $"{(int)primera.Estado}: {primera.Texto}");
        var repetida = await e.Central.PostAsync(RutaSesion, peticion);
        Assert.True(repetida.Estado == HttpStatusCode.Unauthorized, $"{(int)repetida.Estado}: {repetida.Texto}");
        Assert.Equal("syn.emergencia.acceso_no_valido", repetida.Cuerpo.GetProperty("codigo").GetString());
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM core_sesion_emergencia"));
        Assert.Equal(1, await e.EnCentralAsync("SELECT COUNT(*) FROM syn_emergencia"));
    }
}
