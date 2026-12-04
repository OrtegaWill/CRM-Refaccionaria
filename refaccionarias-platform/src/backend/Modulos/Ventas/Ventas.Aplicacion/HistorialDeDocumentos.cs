using System.Globalization;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// La sección de ventas y devoluciones de la vista única del cliente (FR-TER-009, SPEC-VEN-001 §6.1, <c>ISeccionHistorialTercero</c>): juntas, de lo más reciente a lo más antiguo,
/// de la empresa y la sucursal de la sesión. Misma visibilidad que las consultas de VEN: sin <c>rep.ventas.consultar</c> solo las ventas del propio vendedor; las devoluciones van
/// únicamente a quien puede consultarlas (<c>ven.devolucion.registrar</c> o <c>rep.ventas.consultar</c>).
/// </summary>
public sealed class HistorialDeDocumentos(ComandosSql sql, IContextoOperacion contexto, IPermisos permisos) : ISeccionHistorialTercero
{
    /// <summary>De REP, igual que en las rutas de consulta de VEN.</summary>
    private const string ConsultarVentas = "rep.ventas.consultar";

    public string Modulo => DeclaracionVentas.Codigo;

    public string Titulo => "Ventas y devoluciones";

    public string PermisoRequerido => PermisosDeVentas.VentaCrear;

    public async Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        if (empresaId != sesion.EmpresaId)
        {
            return new PaginaDeSeccion(0, []);
        }

        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        var todas = concedidos.Tiene(ConsultarVentas);
        var parametros = new List<(string, object?)> { ("@e", empresaId), ("@s", sesion.SucursalId), ("@t", terceroId), ("@desde", desde?.UtcDateTime), ("@hasta", hasta?.UtcDateTime) };

        var filtroVentas = "v.empresa_id = @e AND v.sucursal_id = @s AND v.cliente_id = @t AND (@desde IS NULL OR v.creado_en >= @desde) AND (@hasta IS NULL OR v.creado_en < @hasta)";
        if (!todas)
        {
            filtroVentas += " AND v.vendedor_id = @propio";
            parametros.Add(("@propio", sesion.UsuarioId));
        }

        // La venta de la devolución es de su misma empresa y sucursal: decirlo permite partir de las ventas del cliente por su índice, sin recorrer todas las devoluciones.
        const string FiltroDevoluciones = "d.empresa_id = @e AND d.sucursal_id = @s AND o.empresa_id = @e AND o.sucursal_id = @s AND o.cliente_id = @t "
            + "AND (@desde IS NULL OR d.creado_en >= @desde) AND (@hasta IS NULL OR d.creado_en < @hasta)";
        const string Devoluciones = "FROM ven_devolucion d JOIN ven_documento o ON o.id = d.documento_id WHERE " + FiltroDevoluciones;
        var conDevoluciones = todas || concedidos.Tiene(PermisosDeVentas.DevolucionRegistrar);

        // Con volumen (IT-172, IT-173) no se materializa la unión del historial entero: se suman dos conteos, y cada lado se ordena y se recorta a lo que
        // alcanza la página pedida (desplazamiento + tamaño) antes de unir. El desplazamiento se calcula en 64 bits: la página la elige el cliente.
        var cuenta = $"SELECT (SELECT COUNT(*) FROM ven_documento v WHERE {filtroVentas})" + (conDevoluciones ? $" + (SELECT COUNT(*) {Devoluciones})" : string.Empty);
        var ramas = "SELECT 'venta' AS tipo, v.id, v.folio, v.creado_en, v.total AS importe, v.estado, v.saldo_por_pagar AS saldo, '' AS venta_folio FROM ven_documento v "
            + $"WHERE {filtroVentas} ORDER BY v.creado_en DESC, v.id DESC LIMIT @tope";
        if (conDevoluciones)
        {
            ramas = $"({ramas}) UNION ALL (SELECT 'devolucion', d.id, d.folio, d.creado_en, d.importe, 'registrada', 0, o.folio {Devoluciones} ORDER BY d.creado_en DESC, d.id DESC LIMIT @tope)";
        }

        var desplazamiento = Math.Max(0L, pagina - 1L) * tamano;
        var total = (int)await sql.ContarAsync(cuenta, cancelacion, [.. parametros]);
        var filas = await sql.ListarAsync(
            $"SELECT h.tipo, h.id, h.folio, h.creado_en, h.importe, h.estado, h.saldo, h.venta_folio FROM ({ramas}) h ORDER BY h.creado_en DESC, h.id DESC LIMIT @n OFFSET @o",
            l => new ElementoDeHistorial(
                l.GetString(0), l.GetGuid(1), l.GetString(2), ComandosSql.Fecha(l, 3),
                l.GetString(0) == "venta" ? string.Create(CultureInfo.InvariantCulture, $"Saldo por pagar {l.GetDecimal(6):0.00}") : $"De la venta {l.GetString(7)}",
                l.GetDecimal(4), l.GetString(5)),
            cancelacion, [.. parametros, ("@tope", desplazamiento + tamano), ("@n", tamano), ("@o", desplazamiento)]);
        return new PaginaDeSeccion(total, filas);
    }
}
