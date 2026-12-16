using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Caja;

/// <summary>
/// IT-694 (SPEC-SYN-002 §10; BR-POS-005): la orden <c>reasignarPc</c> en la sucursal, ejecutada como la ejecuta SYN (en una transacción que se confirma
/// aunque la orden se rechace). Dos cajas reales por HTTP; códigos y tipos con literales propios (L4). Datos ficticios.
/// </summary>
public sealed class ReasignarPcPorOrdenPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Solicitante = Guid.Parse("00000000-0000-7000-8000-0000006940c1");

    private sealed record Mundo(EscenarioDeSesion E, string Admin, Guid Pc1, Guid Pc2, string C1, string C2) : IDisposable
    {
        public void Dispose() => E.Dispose();
    }

    /// <summary>C1 con PC1, C2 libre; PC2 activa y sin caja.</summary>
    private async Task<Mundo> MontarAsync()
    {
        var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var pc1 = await e.PcAsync();
        var pc2 = await e.PcAsync();
        var c1 = await e.CajaAsync(admin, "C1", pc1);
        var c2 = await e.CajaAsync(admin, "C2");
        return new Mundo(e, admin, pc1, pc2, c1, c2);
    }

    private static string Cuerpo(Guid pc, object? caja) =>
        System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?> { ["dispositivoId"] = pc, ["cajaId"] = caja });

    /// <summary>Como <c>EjecutarOrdenesDelCentral</c>: el ejecutor de tipo <c>reasignarPc</c> dentro de una transacción que siempre se confirma.</summary>
    private static async Task<ResultadoDeOrden> OrdenAsync(EscenarioDeSesion e, string cuerpo)
    {
        ResultadoDeOrden? resultado = null;
        _ = await e.EnOperacionAsync(s => s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
            async ct =>
            {
                var ejecutor = s.GetServices<IOrdenDelCentral>().Single(o => o.Tipo == "reasignarPc");
                resultado = await ejecutor.EjecutarAsync(
                    new OrdenDelCentral(Guid.CreateVersion7(), "reasignarPc", cuerpo, Solicitante) { EmpresaId = EscenarioDeSesion.EmpresaId, SucursalId = EscenarioDeSesion.SucursalId },
                    ct);
                return Resultado.Correcto();
            },
            CancellationToken.None));
        return resultado!;
    }

    private static Task<ResultadoDeOrden> OrdenAsync(Mundo m, Guid pc, string? caja) => OrdenAsync(m.E, Cuerpo(pc, caja));

    private static Task<string> PcDeAsync(Mundo m, string caja) =>
        m.E.ConsultarEscalarAsync<string>($"SELECT COALESCE(BIN_TO_UUID(pc_id), 'ninguna') FROM pos_caja WHERE id = UUID_TO_BIN('{caja}')");

    private static Task<long> EventosAsync(Mundo m) => m.E.ContarAsync("syn_bandeja_salida", "tipo = 'pos.caja.actualizada'");

    private static Task<long> BitacorasAsync(Mundo m) => m.E.ContarAsync("core_bitacora", "entidad = 'pos_caja' AND accion = 'actualizar'");

    private static void Rechazada(ResultadoDeOrden r, string codigo)
    {
        Assert.Equal("rechazada", r.Estado);
        Assert.Equal(codigo, r.Detalle);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT694_1_mover_quita_primero_y_asigna_despues_con_bitacora_y_evento_por_caja_y_quitar_con_null()
    {
        using var m = await MontarAsync();

        // Mover PC1 de C1 a C2 (mutación 1: asignar antes de quitar choca con la llave única y la orden no se ejecuta).
        var r = await OrdenAsync(m, m.Pc1, m.C2);
        Assert.True(r.Estado == "ejecutada", $"{r.Estado} {r.Detalle}");
        Assert.Equal("ninguna", await PcDeAsync(m, m.C1));
        Assert.Equal(m.Pc1.ToString(), await PcDeAsync(m, m.C2));

        // Mutación 5: un evento pos.caja.actualizada por caja cambiada, con la PC nueva y la versión que avanzó; y su bitácora, con quién la pidió.
        Assert.Equal(2, await EventosAsync(m));
        Assert.Equal(1, await m.E.ContarAsync(
            "syn_bandeja_salida", $"tipo = 'pos.caja.actualizada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.cajaId')) = '{m.C2}' "
            + $"AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = '{m.Pc1}' AND JSON_EXTRACT(cuerpo, '$.version') = 2"));
        Assert.Equal(1, await m.E.ContarAsync(
            "syn_bandeja_salida", $"tipo = 'pos.caja.actualizada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.cajaId')) = '{m.C1}' AND JSON_TYPE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = 'NULL'"));
        Assert.Equal(2, await BitacorasAsync(m));
        Assert.Equal(2, await m.E.ContarAsync(
            "core_bitacora", $"entidad = 'pos_caja' AND accion = 'actualizar' AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') "
            + $"AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}') AND JSON_UNQUOTE(JSON_EXTRACT(valores_nuevos, '$.solicitadaPor')) = '{Solicitante}'"));

        // La misma caja: ejecutada sin cambios.
        Assert.Equal("ejecutada", (await OrdenAsync(m, m.Pc1, m.C2)).Estado);
        Assert.Equal(2, await EventosAsync(m));

        // Asignar una PC sin caja: solo cambia la destino.
        Assert.Equal("ejecutada", (await OrdenAsync(m, m.Pc2, m.C1)).Estado);
        Assert.Equal(m.Pc2.ToString(), await PcDeAsync(m, m.C1));
        Assert.Equal(3, await EventosAsync(m));

        // Quitar con null.
        Assert.Equal("ejecutada", (await OrdenAsync(m, m.Pc1, null)).Estado);
        Assert.Equal("ninguna", await PcDeAsync(m, m.C2));
        Assert.Equal(4, await EventosAsync(m));

        // Quitar una PC que no tiene caja: ejecutada sin cambios.
        Assert.Equal("ejecutada", (await OrdenAsync(m, m.Pc1, null)).Estado);
        Assert.Equal(4, await EventosAsync(m));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT694_2_turno_abierto_en_la_caja_de_origen_o_en_la_destino_rechaza_sin_tocar_nada()
    {
        using var m = await MontarAsync();

        // Mutación 2: turno abierto en la caja de ORIGEN (C1, la que hoy tiene PC1).
        _ = await m.E.TurnoAsync(m.Admin, m.C1);
        Rechazada(await OrdenAsync(m, m.Pc1, m.C2), "pos.caja.con_turno_abierto");
        Rechazada(await OrdenAsync(m, m.Pc1, null), "pos.caja.con_turno_abierto");
        Assert.Equal(m.Pc1.ToString(), await PcDeAsync(m, m.C1));
        Assert.Equal(0, await EventosAsync(m));
        Assert.Equal(0, await BitacorasAsync(m));

        // Turno abierto en la caja DESTINO: PC2 no entra a C1 aunque se le quite PC1 después.
        await m.E.EjecutarAsync($"UPDATE pos_caja SET pc_id = NULL WHERE id = UUID_TO_BIN('{m.C1}')");
        Rechazada(await OrdenAsync(m, m.Pc2, m.C1), "pos.caja.con_turno_abierto");
        Assert.Equal("ninguna", await PcDeAsync(m, m.C1));
        Assert.Equal(0, await EventosAsync(m));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT694_3_destino_ocupada_no_intercambia_PCs_y_caja_ajena_inactiva_o_PC_no_activa_se_rechazan()
    {
        using var m = await MontarAsync();
        Assert.Equal("ejecutada", (await OrdenAsync(m, m.Pc2, m.C2)).Estado);
        var eventos = await EventosAsync(m);

        // Mutación 3: C1 ya tiene PC1; pasar PC2 a C1 no intercambia en silencio.
        Rechazada(await OrdenAsync(m, m.Pc2, m.C1), "pos.caja.dispositivo_ya_asignado");
        Assert.Equal(m.Pc1.ToString(), await PcDeAsync(m, m.C1));
        Assert.Equal(m.Pc2.ToString(), await PcDeAsync(m, m.C2));

        // Mutación 4: caja de otra sucursal de la misma empresa, o inexistente: core.no_existe.
        var ajena = Guid.CreateVersion7();
        await m.E.EjecutarAsync(
            $"INSERT INTO pos_caja (id, empresa_id, sucursal_id, clave, nombre, pc_id, activa, creado_en) VALUES (UUID_TO_BIN('{ajena}'), UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}'), "
            + $"UUID_TO_BIN('{EscenarioDeSesion.OtraSucursalId}'), 'X1', 'Caja ajena', NULL, 1, UTC_TIMESTAMP(3))");
        Rechazada(await OrdenAsync(m, m.Pc1, ajena.ToString()), "core.no_existe");
        Rechazada(await OrdenAsync(m, m.Pc1, Guid.CreateVersion7().ToString()), "core.no_existe");
        Assert.Equal("ninguna", await PcDeAsync(m, ajena.ToString()));

        // Destino inactiva.
        var c3 = await m.E.CajaAsync(m.Admin, "C3");
        await m.E.EjecutarAsync($"UPDATE pos_caja SET activa = 0 WHERE id = UUID_TO_BIN('{c3}')");
        Rechazada(await OrdenAsync(m, m.Pc1, c3), "pos.caja.inactiva");

        // PC suspendida (o de otra sucursal): transición inválida, antes de mirar las cajas.
        await m.E.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'suspendida' WHERE id = UUID_TO_BIN('{m.Pc1}')");
        Rechazada(await OrdenAsync(m, m.Pc1, null), "syn.dispositivo.transicion_invalida");
        var deOtra = await m.E.PcAsync(sucursal: EscenarioDeSesion.OtraSucursalId);
        Rechazada(await OrdenAsync(m, deOtra, m.C1), "syn.dispositivo.transicion_invalida");
        Assert.Equal(m.Pc1.ToString(), await PcDeAsync(m, m.C1));

        // Cuerpo sin cajaId: no se interpreta como quitar.
        Rechazada(await OrdenAsync(m.E, $"{{\"dispositivoId\":\"{m.Pc2}\"}}"), "cuerpo_no_valido");
        Assert.Equal(m.Pc2.ToString(), await PcDeAsync(m, m.C2));
        Assert.Equal(eventos, await EventosAsync(m));
    }
}
