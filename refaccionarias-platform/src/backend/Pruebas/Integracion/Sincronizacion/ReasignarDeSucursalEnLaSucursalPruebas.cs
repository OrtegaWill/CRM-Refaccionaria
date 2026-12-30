using System.Security.Cryptography;
using Microsoft.Extensions.DependencyInjection;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Caja;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Sincronizacion.Aplicacion;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Sincronizacion;

/// <summary>
/// IT-858 parte 2 (SPEC-SYN-001 §6.6; DEC-338): las órdenes <c>moverPc</c> (origen) y <c>recibirPc</c> (destino) en la sucursal, ejecutadas como las ejecuta
/// SYN (en una transacción que se confirma aunque la orden se rechace). Cada condición que falta se rechaza con su código; la apertura de un turno sin confirmar
/// hace esperar a la orden (bloqueo compartido del puerto de POS). Tipos y códigos con literales propios (L4); datos ficticios.
/// </summary>
public sealed class ReasignarDeSucursalEnLaSucursalPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private static readonly Guid Solicitante = Guid.Parse("00000000-0000-7000-8000-0000008580c1");
    private static readonly Guid Destino = Guid.Parse("00000000-0000-7000-8000-0000008580d5");

    private sealed class CierreQueCuenta : ICierreDeSesionesDePc
    {
        public List<Guid> Cerradas { get; } = [];

        public Task<int> CerrarAsync(Guid dispositivoId, DateTimeOffset ahora, CancellationToken cancelacion)
        {
            Cerradas.Add(dispositivoId);
            return Task.FromResult(1);
        }
    }

    private static string Huella() => Convert.ToHexString(RandomNumberGenerator.GetBytes(32));

    private static string Cuerpo(Guid pc) =>
        System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?> { ["dispositivoId"] = pc, ["sucursalDestinoId"] = Destino, ["motivo"] = "Cambio de mostrador ficticio" });

    /// <summary>Como <c>EjecutarOrdenesDelCentral</c>: el contexto del enlace y el ejecutor del tipo dentro de una transacción que siempre se confirma.</summary>
    private static async Task<ResultadoDeOrden> OrdenAsync(EscenarioDeSesion e, string tipo, string cuerpo)
    {
        ResultadoDeOrden? resultado = null;
        _ = await e.EnOperacionAsync(s =>
        {
            var contexto = s.GetRequiredService<ContextoDeOrdenDelCentral>();
            contexto.OrganizacionId = EscenarioDeSesion.OrganizacionId;
            contexto.EmpresaId = EscenarioDeSesion.EmpresaId;
            contexto.SucursalId = EscenarioDeSesion.SucursalId;
            return s.GetRequiredService<IConexionOperacion>().EjecutarAsync(
                async ct =>
                {
                    var ejecutor = s.GetServices<IOrdenDelCentral>().Single(o => o.Tipo == tipo);
                    resultado = await ejecutor.EjecutarAsync(
                        new OrdenDelCentral(Guid.CreateVersion7(), tipo, cuerpo, Solicitante)
                        {
                            OrganizacionId = EscenarioDeSesion.OrganizacionId,
                            EmpresaId = EscenarioDeSesion.EmpresaId,
                            SucursalId = EscenarioDeSesion.SucursalId,
                        },
                        ct);
                    return Resultado.Correcto();
                },
                CancellationToken.None);
        });
        return resultado!;
    }

    /// <summary>PC con huella (método nuevo) en el estado dado.</summary>
    private static async Task<Guid> PcConHuellaAsync(EscenarioDeSesion e, string estado, string huella)
    {
        var pc = await e.PcAsync();
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{huella}'), proteccion = 'software', estado = '{estado}' WHERE id = UUID_TO_BIN('{pc}')");
        return pc;
    }

    private static Task<string> EstadoAsync(EscenarioDeSesion e, Guid pc) =>
        e.ConsultarEscalarAsync<string>($"SELECT estado FROM syn_dispositivo WHERE id = UUID_TO_BIN('{pc}')");

    private static Task<long> EventosAsync(EscenarioDeSesion e, Guid pc) =>
        e.ContarAsync("syn_bandeja_salida", $"tipo = 'syn.pc.actualizada' AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.id')) = '{pc}'");

    private static void Rechazada(ResultadoDeOrden r, string codigo)
    {
        Assert.Equal("rechazada", r.Estado);
        Assert.Equal(codigo, r.Detalle);
    }

    [Fact(Timeout = 240_000)]
    public async Task IT858_1_moverPc_suspendida_con_huella_y_sin_turno_cierra_sesiones_revoca_y_contesta_la_proteccion()
    {
        var cierre = new CierreQueCuenta();
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes, servicios: s => s.AddScoped<ICierreDeSesionesDePc>(_ => cierre));
        var pc = await PcConHuellaAsync(e, "suspendida", Huella());
        var eventos = await EventosAsync(e, pc);

        var r = await OrdenAsync(e, "moverPc", Cuerpo(pc));

        Assert.True(r.Estado == "ejecutada", $"{r.Estado} {r.Detalle}");
        Assert.Equal("software", r.Detalle);
        Assert.Equal("revocada", await EstadoAsync(e, pc));
        Assert.Equal([pc], cierre.Cerradas);
        Assert.True(await EventosAsync(e, pc) > eventos, "Falta syn.pc.actualizada en la misma transacción.");
    }

    [Fact(Timeout = 240_000)]
    public async Task IT858_2_moverPc_rechaza_cada_condicion_que_falta_con_su_codigo_sin_tocar_la_PC()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);

        // No suspendida (activa): transición inválida.
        var activa = await PcConHuellaAsync(e, "activa", Huella());
        Rechazada(await OrdenAsync(e, "moverPc", Cuerpo(activa)), "syn.dispositivo.transicion_invalida");
        Assert.Equal("activa", await EstadoAsync(e, activa));

        // Suspendida sin huella (método anterior): transición inválida.
        var sinHuella = await e.PcAsync("suspendida");
        Rechazada(await OrdenAsync(e, "moverPc", Cuerpo(sinHuella)), "syn.dispositivo.transicion_invalida");
        Assert.Equal("suspendida", await EstadoAsync(e, sinHuella));

        // Suspendida con turno abierto en su caja: turno abierto.
        var conTurno = await PcConHuellaAsync(e, "activa", Huella());
        var caja = await e.CajaAsync(admin, "C1", conTurno);
        var turno = await e.TurnoAsync(admin, caja, 100m);
        await e.EjecutarAsync($"UPDATE pos_turno SET dispositivo_id = NULL WHERE id = UUID_TO_BIN('{turno}')");
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET estado = 'suspendida' WHERE id = UUID_TO_BIN('{conTurno}')");
        Rechazada(await OrdenAsync(e, "moverPc", Cuerpo(conTurno)), "syn.pc.reasignacion.turno_abierto");
        Assert.Equal("suspendida", await EstadoAsync(e, conTurno));

        // PC de otra sucursal (BR-CORE-002): no existe para esta orden.
        var ajena = await e.PcAsync("suspendida", sucursal: EscenarioDeSesion.OtraSucursalId);
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{Huella()}'), proteccion = 'software' WHERE id = UUID_TO_BIN('{ajena}')");
        Rechazada(await OrdenAsync(e, "moverPc", Cuerpo(ajena)), "core.no_existe");
        Assert.Equal("suspendida", await EstadoAsync(e, ajena));

        // PC de otra empresa (BR-CORE-001), con su misma sucursal: tampoco existe para esta orden.
        var deOtraEmpresa = await e.PcAsync("suspendida", empresa: EscenarioDeSesion.OtraEmpresaId, sucursal: EscenarioDeSesion.SucursalId);
        await e.EjecutarAsync($"UPDATE syn_dispositivo SET huella = UNHEX('{Huella()}'), proteccion = 'software' WHERE id = UUID_TO_BIN('{deOtraEmpresa}')");
        Rechazada(await OrdenAsync(e, "moverPc", Cuerpo(deOtraEmpresa)), "core.no_existe");
        Assert.Equal("suspendida", await EstadoAsync(e, deOtraEmpresa));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT858_13_recibirPc_sin_lugar_en_la_licencia_se_rechaza_con_su_codigo_y_sin_alta()
    {
        var licencia = new Central.LicenciaDePrueba { Llena = true };
        using var e = await EscenarioDeSesion.CrearAsync(
            MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes, servicios: s => s.AddScoped<ILicencias>(_ => new Central.LicenciasDePrueba(licencia)));
        var nueva = Guid.CreateVersion7();
        var cuerpo = System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["dispositivoId"] = nueva,
            ["nombre"] = "Caja sin lugar 858",
            ["tipo"] = "caja",
            ["proteccion"] = "tpm",
            ["resumen"] = Huella(),
            ["reasignadaDesde"] = new { dispositivoId = Guid.CreateVersion7(), sucursalId = EscenarioDeSesion.OtraSucursalId },
        });

        Rechazada(await OrdenAsync(e, "recibirPc", cuerpo), "core.licencia.tope_alcanzado");
        Assert.Equal(0L, await e.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{nueva}')"));
        Assert.Contains(licencia.Lugares, l => l.SucursalId == EscenarioDeSesion.SucursalId && l.EmpresaId == EscenarioDeSesion.EmpresaId);

        licencia.Llena = false;
        var r = await OrdenAsync(e, "recibirPc", cuerpo);
        Assert.True(r.Estado == "ejecutada", $"{r.Estado} {r.Detalle}");
    }

    [Fact(Timeout = 240_000)]
    public async Task IT858_3_moverPc_espera_a_la_apertura_de_un_turno_sin_confirmar_y_al_confirmarse_la_rechaza()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var admin = await e.ConPermisosAsync("admin", EscenarioCaja.PermisosDeAdministrador);
        var pc = await PcConHuellaAsync(e, "suspendida", Huella());

        // Un turno abierto en una caja que no es de la PC y sin terminal: confirmado, no le impide moverse.
        var otraPc = await e.PcAsync();
        var caja = await e.CajaAsync(admin, "C9", otraPc);
        var turno = await e.TurnoAsync(admin, caja, 100m);
        await e.EjecutarAsync($"UPDATE pos_turno SET dispositivo_id = NULL WHERE id = UUID_TO_BIN('{turno}')");

        // Otra conexión lo abre «desde la PC» y no confirma todavía.
        await using var otra = new MySqlConnection(e.Cadena);
        await otra.OpenAsync();
        await using var transaccion = await otra.BeginTransactionAsync(System.Data.IsolationLevel.ReadCommitted);
        await using (var cmd = new MySqlCommand($"UPDATE pos_turno SET dispositivo_id = UUID_TO_BIN('{pc}') WHERE id = UUID_TO_BIN('{turno}')", otra, transaccion))
        {
            Assert.Equal(1, await cmd.ExecuteNonQueryAsync());
        }

        var orden = Task.Run(() => OrdenAsync(e, "moverPc", Cuerpo(pc)));
        var termino = await Task.WhenAny(orden, Task.Delay(TimeSpan.FromSeconds(3)));
        Assert.False(termino == orden, "La orden no esperó a la apertura sin confirmar: el puerto del turno no lee con bloqueo compartido.");

        await transaccion.CommitAsync();
        Rechazada(await orden.WaitAsync(TimeSpan.FromSeconds(60)), "syn.pc.reasignacion.turno_abierto");
        Assert.Equal("suspendida", await EstadoAsync(e, pc));
    }

    [Fact(Timeout = 240_000)]
    public async Task IT858_4_recibirPc_da_de_alta_una_PC_nueva_activa_con_la_misma_huella_y_rechaza_nombre_repetido_o_huella_vigente()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto, EscenarioCaja.Ajustes);
        var huella = Huella();
        var nueva = Guid.CreateVersion7();
        string Recibir(Guid id, string nombre, string h) => System.Text.Json.JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["dispositivoId"] = id,
            ["nombre"] = nombre,
            ["tipo"] = "caja",
            ["proteccion"] = "tpm",
            ["resumen"] = h,
            ["reasignadaDesde"] = new { dispositivoId = Guid.CreateVersion7(), sucursalId = EscenarioDeSesion.OtraSucursalId },
            ["motivo"] = "Cambio ficticio",
        });

        var r = await OrdenAsync(e, "recibirPc", Recibir(nueva, "Caja reasignada 858", huella));

        Assert.True(r.Estado == "ejecutada", $"{r.Estado} {r.Detalle}");
        Assert.Equal(1L, await e.ContarAsync(
            "syn_dispositivo", $"id = UUID_TO_BIN('{nueva}') AND estado = 'activa' AND huella = UNHEX('{huella}') AND proteccion = 'tpm' AND activada_en IS NOT NULL "
            + $"AND nombre = 'Caja reasignada 858' AND empresa_id = UUID_TO_BIN('{EscenarioDeSesion.EmpresaId}') AND sucursal_id = UUID_TO_BIN('{EscenarioDeSesion.SucursalId}')"));
        Assert.Equal(1L, await EventosAsync(e, nueva));

        // Otra PC no revocada con ese nombre, o la huella ya vigente: rechazada sin alta.
        var otra = Guid.CreateVersion7();
        Rechazada(await OrdenAsync(e, "recibirPc", Recibir(otra, "Caja reasignada 858", Huella())), "syn.dispositivo.nombre_repetido");
        Rechazada(await OrdenAsync(e, "recibirPc", Recibir(otra, "Caja distinta 858", huella)), "syn.activacion.no_valida");
        Assert.Equal(0L, await e.ContarAsync("syn_dispositivo", $"id = UUID_TO_BIN('{otra}')"));
    }
}
