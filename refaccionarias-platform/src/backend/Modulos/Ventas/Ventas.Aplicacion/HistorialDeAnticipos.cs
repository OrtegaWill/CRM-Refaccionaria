using System.Globalization;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>
/// La sección de anticipos de la vista única del cliente (SPEC-VEN-003 §5.1, T8; <c>ISeccionHistorialTercero</c>): de lo más reciente a lo más antiguo, de la empresa y la sucursal de la sesión,
/// con importe, saldo derivado de los movimientos y estado. Pide <c>ven.anticipo.recibir</c>, el mismo permiso de <c>GET /ven/anticipos</c>.
/// </summary>
public sealed class HistorialDeAnticipos(ComandosSql sql, IContextoOperacion contexto) : ISeccionHistorialTercero
{
    public string Modulo => DeclaracionVentas.Codigo;

    public string Titulo => "Anticipos";

    public string PermisoRequerido => PermisosDeVentas.AnticipoRecibir;

    public async Task<PaginaDeSeccion> ObtenerAsync(Guid empresaId, Guid terceroId, DateTimeOffset? desde, DateTimeOffset? hasta, int pagina, int tamano, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        if (empresaId != sesion.EmpresaId)
        {
            return new PaginaDeSeccion(0, []);
        }

        const string Condicion = "empresa_id = @e AND sucursal_id = @s AND cliente_id = @t AND (@desde IS NULL OR creado_en >= @desde) AND (@hasta IS NULL OR creado_en < @hasta)";
        (string, object?)[] parametros = [("@e", empresaId), ("@s", sesion.SucursalId), ("@t", terceroId), ("@desde", desde?.UtcDateTime), ("@hasta", hasta?.UtcDateTime)];
        var total = (int)await sql.ContarAsync($"SELECT COUNT(*) FROM ven_anticipo WHERE {Condicion}", cancelacion, parametros);
        var anticipos = await sql.ListarAsync(
            $"SELECT {LectorDeAnticipos.Columnas} FROM ven_anticipo a "
            + $"JOIN (SELECT id FROM ven_anticipo WHERE {Condicion} ORDER BY creado_en DESC, id DESC LIMIT @n OFFSET @o) p ON p.id = a.id ORDER BY a.creado_en DESC, a.id DESC",
            LectorDeAnticipos.Leer, cancelacion, [.. parametros, ("@n", tamano), ("@o", new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar)]);
        return new PaginaDeSeccion(total, [.. anticipos.Select(Elemento)]);
    }

    private static ElementoDeHistorial Elemento(AnticipoLeido a) =>
        new(
            "anticipo", a.Id, a.Folio, a.CreadoEn, string.Create(CultureInfo.InvariantCulture, $"Saldo {a.Saldo:0.00}"), a.Importe,
            a.Estado switch { EstadoDeAnticipo.Vigente => "vigente", EstadoDeAnticipo.Aplicado => "aplicado", _ => "devuelto" });
}
