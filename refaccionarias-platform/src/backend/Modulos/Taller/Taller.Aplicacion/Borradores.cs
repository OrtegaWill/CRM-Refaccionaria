using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Taller.Dominio;

namespace Plataforma.Taller.Aplicacion;

/// <summary>
/// Borradores de recepción (SPEC-TAL-001 §6.1; T6, H-15, DEC-224). Cada usuario ve solo los suyos; son lo único que TAL borra físicamente. No consumen folio ni publican eventos. Llevan datos personales:
/// al guardar uno se purgan los de la sucursal que nadie toca desde hace 30 días (alcance según T6-1: los de la sucursal de la sesión, de cualquier usuario).
/// </summary>
public sealed class Borradores(IContextoOperacion contexto, IConexionOperacion operacion, ComandosSql sql, IReloj reloj)
{
    public const int DiasDeRetencion = 30;
    public const int TituloMaximo = 200;
    public const int ContenidoMaximo = 64 * 1024;

    private static BorradorDto Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), JsonElement.Parse(l.GetString(2)), ComandosSql.Fecha(l, 3));

    public async Task<IReadOnlyList<BorradorDto>> ListarAsync(CancellationToken ct)
    {
        var s = contexto.SesionRequerida;
        return await sql.ListarAsync(
            "SELECT id, titulo, contenido, COALESCE(actualizado_en, creado_en) FROM tal_recepcion_borrador WHERE empresa_id = @e AND sucursal_id = @s AND usuario_id = @u ORDER BY COALESCE(actualizado_en, creado_en) DESC, id",
            Mapa, ct, ("@e", s.EmpresaId), ("@s", s.SucursalId), ("@u", s.UsuarioId));
    }

    private async Task<BorradorDto?> ObtenerAsync(Guid id, CancellationToken ct)
    {
        var s = contexto.SesionRequerida;
        return await sql.PrimeroAsync(
            "SELECT id, titulo, contenido, COALESCE(actualizado_en, creado_en) FROM tal_recepcion_borrador WHERE id = @i AND empresa_id = @e AND sucursal_id = @s AND usuario_id = @u", Mapa, ct,
            ("@i", id), ("@e", s.EmpresaId), ("@s", s.SucursalId), ("@u", s.UsuarioId));
    }

    /// <summary>Crea o reemplaza el borrador propio. Uno que es de otro usuario o sucursal no existe (404).</summary>
    public async Task<Resultado<BorradorDto>> GuardarAsync(Guid id, BorradorPeticion p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(p);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Guardar un borrador se ejecuta dentro de la transacción de la operación.");
        }

        var actor = Actor.De(contexto.SesionRequerida);
        var errores = new List<DetalleError>();
        var titulo = Utiles.Limpio(p.Titulo);
        if (titulo is null || titulo.Length > TituloMaximo)
        {
            errores.Add(new DetalleError("titulo", $"Es obligatorio y admite hasta {TituloMaximo} caracteres."));
        }

        var contenido = p.Contenido is { ValueKind: JsonValueKind.Object } c ? c.GetRawText() : null;
        if (contenido is null || System.Text.Encoding.UTF8.GetByteCount(contenido) > ContenidoMaximo)
        {
            errores.Add(new DetalleError("contenido", "Es obligatorio, un objeto de hasta 64 KB."));
        }

        if (id == Guid.Empty)
        {
            errores.Add(new DetalleError("id", "Es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<BorradorDto>(ErroresTaller.DatosInvalidos(errores));
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        var origen = Utiles.Origen(actor, ahora);
        var propietario = await sql.ListarAsync("SELECT usuario_id, sucursal_id FROM tal_recepcion_borrador WHERE id = @i AND empresa_id = @e FOR UPDATE", l => (Usuario: l.GetGuid(0), Sucursal: l.GetGuid(1)), ct, ("@i", id), ("@e", actor.EmpresaId));
        if (propietario.Count > 0)
        {
            if (propietario[0].Usuario != actor.UsuarioId || propietario[0].Sucursal != actor.SucursalId)
            {
                return Resultado.Fallo<BorradorDto>(ErroresTaller.NoExiste("El borrador"));
            }

            _ = await sql.EjecutarAsync(
                $"UPDATE tal_recepcion_borrador SET titulo = @t, contenido = @c, {Utiles.AsignacionDeCambio} WHERE id = @i AND empresa_id = @e AND sucursal_id = @s AND usuario_id = @u", ct,
                origen.Con(("@t", titulo), ("@c", contenido), ("@i", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId)));
        }
        else
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO tal_recepcion_borrador (id, empresa_id, sucursal_id, usuario_id, titulo, contenido, {Utiles.ColumnasDeCreacion}) VALUES (@i, @e, @s, @u, @t, @c, {Utiles.ValoresDeCreacion})", ct,
                origen.Con(("@i", id), ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@t", titulo), ("@c", contenido)));
        }

        // H-15 (T6): al guardar, se borran los de la sucursal que nadie toca desde hace 30 días. El que se acaba de guardar, nunca.
        var limite = ahora.AddDays(-DiasDeRetencion);
        _ = await sql.EjecutarAsync(
            "DELETE FROM tal_recepcion_borrador WHERE empresa_id = @e AND sucursal_id = @s AND id <> @i AND COALESCE(actualizado_en, creado_en) < @limite", ct,
            ("@e", actor.EmpresaId), ("@s", actor.SucursalId), ("@i", id), ("@limite", limite));
        return Resultado.Correcto((await ObtenerAsync(id, ct))!);
    }

    public async Task<Resultado> BorrarAsync(Guid id, CancellationToken ct)
    {
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Borrar un borrador se ejecuta dentro de la transacción de la operación.");
        }

        var s = contexto.SesionRequerida;
        var borradas = await sql.EjecutarAsync(
            "DELETE FROM tal_recepcion_borrador WHERE id = @i AND empresa_id = @e AND sucursal_id = @s AND usuario_id = @u", ct, ("@i", id), ("@e", s.EmpresaId), ("@s", s.SucursalId), ("@u", s.UsuarioId));
        return borradas == 0 ? Resultado.Fallo(ErroresTaller.NoExiste("El borrador")) : Resultado.Correcto();
    }
}
