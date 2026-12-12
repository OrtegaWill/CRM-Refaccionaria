using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>Ayudas de las pruebas de FIN: usuarios con permisos, clientes, líneas de crédito y llamadas a los contratos en proceso con una sesión real. Datos ficticios.</summary>
internal static class EscenarioFinanzas
{
    public static readonly string[] PermisosDeFin =
    [
        PermisosDeFinanzas.CreditoAdministrar, PermisosDeFinanzas.CreditoAutorizarExcedente, PermisosDeFinanzas.AbonoRegistrar, PermisosDeFinanzas.AbonoAutorizarReversa,
    ];

    public static readonly string[] Todos =
    [
        .. PermisosDeFin, .. EscenarioTerceros.Todos, PermisosDeCore.ParametroEditar, PermisosDeCore.FolioAdministrar, PermisosDeCore.SucursalAdministrar,
    ];

    public static readonly IReadOnlyDictionary<string, string?> Ajustes = new Dictionary<string, string?>(EscenarioInventarios.Ajustes) { ["Plataforma:Finanzas:TareasProgramadas"] = "false" };

    public static Task<EscenarioDeSesion> CrearAsync(Plataforma.Pruebas.Integracion.Base.MySqlDesechable mysql, string migraciones) => EscenarioDeSesion.CrearAsync(mysql, migraciones, Ajustes);

    /// <summary>El «ahora» del reloj del escenario como literal SQL, para sembrar filas con la misma hora que usa el producto y no con la de la base (L25).</summary>
    public static string AhoraSql(this EscenarioDeSesion e) => "'" + e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd HH:mm:ss.fff", System.Globalization.CultureInfo.InvariantCulture) + "'";

    /// <summary>La fecha de ese mismo «ahora», en lugar del día de la base.</summary>
    public static string HoySql(this EscenarioDeSesion e) => "'" + e.Reloj.Ahora.UtcDateTime.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture) + "'";

    public static async Task<string> UsuarioFinAsync(this EscenarioDeSesion e, string nombre, params string[] permisos)
    {
        _ = await e.CrearUsuarioConRolAsync(nombre, permisos.Length == 0 ? Todos : permisos);
        return await e.TokenDeAsync(nombre);
    }

    public static Task<string> ClienteAsync(this EscenarioDeSesion e, string token, string nombre) => e.TerceroOkAsync(token, nombre, roles: ["cliente"]);

    public static async Task<RespuestaHttp> LineaAsync(this EscenarioDeSesion e, string token, string tercero, decimal limite, int plazo, int? version = null, string? estado = null, string? motivo = null) =>
        await e.ReemplazarAsync($"/api/v1/fin/creditos/{tercero}", token, new { limite, diasPlazo = plazo, version, estado, motivo });

    public static async Task<string> LineaOkAsync(this EscenarioDeSesion e, string token, string tercero, decimal limite, int plazo)
    {
        var r = await e.LineaAsync(token, tercero, limite, plazo);
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return tercero;
    }

    public static Task<Resultado<DocumentoPorCobrarCreado>> VenderACreditoAsync(
        this EscenarioDeSesion e, string token, string tercero, decimal importe, Guid? documento = null, DateTimeOffset? fecha = null, Guid? autorizacion = null) =>
        e.ComoAsync(token, s => s.GetRequiredService<ICredito>().ValidarYCrearDocumentoAsync(
            Guid.Parse(tercero), documento ?? Guid.CreateVersion7(), importe, fecha ?? e.Reloj.Ahora, autorizacion, CancellationToken.None));

    /// <summary>Vende a crédito y fija el folio (como VEN: dos llamadas en la misma transacción). Devuelve el documento por cobrar.</summary>
    public static async Task<DocumentoPorCobrarCreado> VentaConFolioAsync(
        this EscenarioDeSesion e, string token, string tercero, decimal importe, int numero, Guid? documento = null, DateTimeOffset? fecha = null)
    {
        var id = documento ?? Guid.CreateVersion7();
        var r = await e.ComoAsync(token, async s =>
        {
            var credito = s.GetRequiredService<ICredito>();
            var creado = await credito.ValidarYCrearDocumentoAsync(Guid.Parse(tercero), id, importe, fecha ?? e.Reloj.Ahora, null, CancellationToken.None);
            if (creado.EsCorrecto)
            {
                await credito.FijarFolioAsync(id, "S1V-", numero, fecha ?? e.Reloj.Ahora, "S1V-" + numero.ToString("D4", System.Globalization.CultureInfo.InvariantCulture), CancellationToken.None);
            }

            return creado;
        });
        Assert.True(r.EsCorrecto, r.Error?.Codigo + " " + r.Error?.Mensaje);
        return r.Valor;
    }

    /// <summary>Corre una llamada que puede pedir autorización y devuelve la solicitud si la pidió.</summary>
    public static async Task<(Resultado<T>? Resultado, SolicitudDeAutorizacion? Solicitud)> ConAutorizacionAsync<T>(this EscenarioDeSesion e, string token, Func<IServiceProvider, Task<Resultado<T>>> trabajo)
    {
        try
        {
            return (await e.ComoAsync(token, trabajo), null);
        }
        catch (RequiereAutorizacionException ex)
        {
            return (null, ex.Solicitud);
        }
    }

    public static async Task AprobarAsync(this EscenarioDeSesion e, string tokenSupervisor, Guid solicitud)
    {
        var r = await e.PublicarAsync($"/api/v1/core/autorizaciones/{solicitud}/aprobar", tokenSupervisor, new { motivo = "prueba" });
        Assert.True(r.Estado == HttpStatusCode.OK, r.Texto);
    }

    public static async Task SerieDeAbonosAsync(this EscenarioDeSesion e, string token) => await e.SerieAsync(token, "fin.abono");

    public static Task<Resultado<AbonoRegistrado>> AbonarAsync(
        this EscenarioDeSesion e, string token, string tercero, decimal importe, decimal? efectivo = null, IReadOnlyList<AplicacionDeAbonoSolicitada>? aplicaciones = null, ExcedenteDeAbono? excedente = null, Guid? abonoId = null) =>
        e.ComoAsync(token, s => s.GetRequiredService<IAbonos>().RegistrarAsync(
            new RegistrarAbonoComando(abonoId ?? Guid.CreateVersion7(), Guid.Parse(tercero), aplicaciones, excedente, null, importe, efectivo ?? importe, [Guid.CreateVersion7()], Guid.CreateVersion7(), e.Reloj.Ahora),
            CancellationToken.None));

    public static async Task<string> MotivoDeReversaAsync(this EscenarioDeSesion e, string token)
    {
        var r = await e.PublicarAsync("/api/v1/core/catalogos/motivos", token, new { clave = "REV", descripcion = "Abono capturado por error", tipo = "reversaAbono" });
        Assert.True(r.Estado == HttpStatusCode.Created, r.Texto);
        return r.Propiedad("id")!;
    }

    /// <summary>La reversa como la pide POS: solo pasa el identificador de la autorización; FIN la valida y la consume en su transacción.</summary>
    public static Task<Resultado<AbonoRevertido>> RevertirAsync(this EscenarioDeSesion e, string token, Guid abono, string motivo, Guid? autorizacion, Guid? reversaId = null, int? version = null) =>
        e.ComoAsync(token, s => s.GetRequiredService<IAbonos>().RevertirAsync(
            abono, Guid.Parse(motivo), autorizacion, new OrigenDeOperacion("fin.abono", reversaId ?? Guid.CreateVersion7()), e.Reloj.Ahora, CancellationToken.None, version));

    /// <summary>
    /// La reversa completa con una autorización real: pide (428), un supervisor aprueba y se reenvía con el identificador. Si la reversa se niega antes de pedir autorización
    /// (ya revertida, versión vieja, saldo a favor usado) devuelve esa negativa.
    /// </summary>
    public static async Task<Resultado<AbonoRevertido>> ReversaAutorizadaAsync(
        this EscenarioDeSesion e, string token, string supervisor, Guid abono, string motivo, Guid? reversaId = null, int? version = null)
    {
        var reversa = reversaId ?? Guid.CreateVersion7();
        var (resultado, solicitud) = await e.ConAutorizacionAsync(token, s => s.GetRequiredService<IAbonos>().RevertirAsync(
            abono, Guid.Parse(motivo), null, new OrigenDeOperacion("fin.abono", reversa), e.Reloj.Ahora, CancellationToken.None, version));
        if (solicitud is null)
        {
            return resultado!;
        }

        await e.AprobarAsync(supervisor, solicitud.SolicitudId);
        return await e.RevertirAsync(token, abono, motivo, solicitud.SolicitudId, reversa, version);
    }

    /// <summary>Una autorización aprobada de reversa para un valor dado (por omisión el importe del abono). Sirve para probar que FIN rechaza las que no corresponden.</summary>
    public static async Task<Guid> AutorizacionDeReversaAsync(this EscenarioDeSesion e, string token, string supervisor, Guid abono, decimal? valor = null)
    {
        var importe = valor ?? await ImporteDeAsync(e, abono);
        var (_, solicitud) = await e.ConAutorizacionAsync(token, s => s.GetRequiredService<IAutorizaciones>().ExigirAsync(
            new PeticionDeAutorizacion(PermisosDeFinanzas.AbonoAutorizarReversa, "fin.abono", abono, importe, UnidadDeValor.Importe, 0m, true), CancellationToken.None));
        await e.AprobarAsync(supervisor, solicitud!.SolicitudId);
        return solicitud.SolicitudId;
    }

    public static Task<decimal> ImporteDeAsync(EscenarioDeSesion e, Guid abono) => e.ConsultarEscalarAsync<decimal>($"SELECT importe FROM fin_abono WHERE id = UUID_TO_BIN('{abono}')");

    public static Task<decimal> SaldoAsync(this EscenarioDeSesion e, Guid documento) =>
        e.ConsultarEscalarAsync<decimal>($"SELECT saldo FROM fin_documento_cobrar WHERE id = UUID_TO_BIN('{documento}')");

    /// <summary>BR-FIN-004: el saldo de cada documento y de cada saldo a favor es igual a la suma de sus movimientos.</summary>
    public static async Task AssertSaldosIgualesALosMovimientosAsync(this EscenarioDeSesion e)
    {
        var documentos = await e.ConsultarEscalarAsync<long>(
            "SELECT COUNT(*) FROM fin_documento_cobrar d WHERE d.saldo <> d.importe - COALESCE((SELECT SUM(CASE WHEN a.tipo = 'reversa' THEN -a.importe ELSE a.importe END) FROM fin_abono_aplicacion a WHERE a.documento_cobrar_id = d.id), 0)");
        Assert.Equal(0, documentos);
        var favores = await e.ConsultarEscalarAsync<long>(
            "SELECT COUNT(*) FROM fin_saldo_favor f WHERE f.saldo <> f.importe - COALESCE((SELECT SUM(CASE WHEN a.compensa_a_id IS NOT NULL THEN -a.importe ELSE a.importe END) FROM fin_saldo_favor_aplicacion a WHERE a.saldo_favor_id = f.id), 0)");
        Assert.Equal(0, favores);
    }
}
