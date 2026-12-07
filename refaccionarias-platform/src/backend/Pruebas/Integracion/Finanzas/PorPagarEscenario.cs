using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido;
using Plataforma.Finanzas.Contratos;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Inventarios;
using Plataforma.Pruebas.Integracion.Terceros;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Finanzas;

/// <summary>Ayudas de las pruebas de por pagar (SPEC-FIN-002, IT-394): usuarios, proveedores y llamadas al contrato <see cref="IPorPagar"/> con una sesion real. Datos ficticios.</summary>
internal static class PorPagarEscenario
{
    public static readonly string[] Todos = [.. EscenarioFinanzas.Todos, PermisosDeFinanzas.CxpAdministrar, PermisosDeFinanzas.CxpAutorizarReversa];

    public static async Task<string> UsuarioCxpAsync(this EscenarioDeSesion e, string nombre, params string[] permisos)
    {
        _ = await e.CrearUsuarioConRolAsync(nombre, permisos.Length == 0 ? Todos : permisos);
        return await e.TokenDeAsync(nombre);
    }

    public static Task<string> ProveedorAsync(this EscenarioDeSesion e, string token, string nombre) => e.TerceroOkAsync(token, nombre, roles: ["proveedor"]);

    public static readonly DateOnly Base = new(2026, 1, 10);

    public static Task<Resultado<DocumentoPorPagarRegistrado>> RegistrarAsync(
        this EscenarioDeSesion e, string token, string proveedor, decimal importe, OrigenDeOperacion? origen = null, string folio = "F-001", DateOnly? fecha = null, DateOnly? vence = null, string moneda = "MXN") =>
        e.ComoAsync(token, s => s.GetRequiredService<IPorPagar>().RegistrarDocumentoAsync(
            Guid.Parse(proveedor), origen ?? new OrigenDeOperacion("com.documento_proveedor", Guid.CreateVersion7()), folio, fecha ?? Base, vence ?? (fecha ?? Base).AddDays(30), importe, moneda, CancellationToken.None));

    public static async Task<Guid> DocumentoAsync(this EscenarioDeSesion e, string token, string proveedor, decimal importe, string folio, DateOnly vence)
    {
        var r = await e.RegistrarAsync(token, proveedor, importe, folio: folio, fecha: Base, vence: vence);
        Assert.True(r.EsCorrecto, r.Error?.Codigo);
        return r.Valor.DocumentoPorPagarId;
    }

    /// <summary>Simula un pago ya aplicado (el pago llega en F2): una fila del libro y el saldo derivado, como lo dejaria el libro.</summary>
    public static async Task AplicarComoPagoAsync(this EscenarioDeSesion e, Guid documento, decimal importe)
    {
        await e.EjecutarAsync(
            "INSERT INTO fin_pago_proveedor_aplicacion (id, empresa_id, sucursal_id, documento_pagar_id, tipo, origen_tipo, origen_id, importe, saldo_despues, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), empresa_id, sucursal_id, id, 'pago', 'fin.pago_proveedor', UUID_TO_BIN(UUID()), {importe.ToString(System.Globalization.CultureInfo.InvariantCulture)}, saldo - {importe.ToString(System.Globalization.CultureInfo.InvariantCulture)}, UTC_TIMESTAMP(3) FROM fin_documento_pagar WHERE id = UUID_TO_BIN('{documento}')");
        await e.EjecutarAsync($"UPDATE fin_documento_pagar SET saldo = saldo - {importe.ToString(System.Globalization.CultureInfo.InvariantCulture)} WHERE id = UUID_TO_BIN('{documento}')");
    }

    /// <summary>Compensa la unica aplicacion de pago del documento con una fila de reversa y devuelve el saldo (como lo haria la reversa de F2).</summary>
    public static async Task RevertirComoReversaAsync(this EscenarioDeSesion e, Guid documento)
    {
        await e.EjecutarAsync(
            "INSERT INTO fin_pago_proveedor_aplicacion (id, empresa_id, sucursal_id, documento_pagar_id, tipo, origen_tipo, origen_id, importe, compensa_a_id, saldo_despues, creado_en) "
            + $"SELECT UUID_TO_BIN(UUID()), a.empresa_id, a.sucursal_id, a.documento_pagar_id, 'reversa', a.origen_tipo, a.origen_id, a.importe, a.id, a.saldo_despues + a.importe, UTC_TIMESTAMP(3) FROM fin_pago_proveedor_aplicacion a WHERE a.documento_pagar_id = UUID_TO_BIN('{documento}') AND a.tipo = 'pago'");
        await e.EjecutarAsync($"UPDATE fin_documento_pagar d SET saldo = d.importe - COALESCE((SELECT SUM(CASE WHEN a.tipo = 'reversa' THEN -a.importe ELSE a.importe END) FROM fin_pago_proveedor_aplicacion a WHERE a.documento_pagar_id = d.id), 0) WHERE d.id = UUID_TO_BIN('{documento}')");
    }

    /// <summary>BR-FIN-004: el saldo de cada documento es el importe menos su libro.</summary>
    public static async Task AssertSaldosIgualesAlLibroAsync(this EscenarioDeSesion e) =>
        Assert.Equal(
            0L,
            await e.ConsultarEscalarAsync<long>(
                "SELECT COUNT(*) FROM fin_documento_pagar d WHERE d.saldo <> d.importe - COALESCE((SELECT SUM(CASE WHEN a.tipo = 'reversa' THEN -a.importe ELSE a.importe END) FROM fin_pago_proveedor_aplicacion a WHERE a.documento_pagar_id = d.id), 0)"));

    public static Task<Resultado<PorPagarCancelado>> CancelarAsync(this EscenarioDeSesion e, string token, OrigenDeOperacion origen) =>
        e.ComoAsync(token, s => s.GetRequiredService<IPorPagar>().CancelarAsync(origen, CancellationToken.None));
}
