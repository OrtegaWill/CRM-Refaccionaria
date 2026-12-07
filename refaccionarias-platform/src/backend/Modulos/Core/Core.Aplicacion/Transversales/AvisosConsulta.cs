using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>A dónde lleva el aviso: tipo e identificador de lo que el módulo de origen sabe abrir. Opaco para CORE.</summary>
public sealed record EnlaceDeAvisoDto(string Tipo, Guid Id);

/// <summary>Un aviso tal como lo ve quien lo recibe (SPEC-CORE-003 §5). <c>leido</c> es de esa persona, no del aviso.</summary>
public sealed record AvisoDto(Guid Id, string Tipo, string Titulo, string Mensaje, string Severidad, DateTimeOffset CreadoEn, bool Leido, EnlaceDeAvisoDto? Enlace);

/// <summary>Contador de la campana.</summary>
public sealed record ResumenDeAvisosDto(int NoLeidos, int CriticosNoLeidos);

/// <summary>
/// Lo que ve cada persona en su bandeja: los avisos de la empresa y la sucursal de su sesión dirigidos a ella o a un rol que tiene en esa sucursal (con
/// una asignación de la sucursal, de su empresa o de su organización), sin caducar. El rol se evalúa aquí, al leer, no al publicar (SPEC-CORE-003 §6.4).
/// Todo lee con la empresa, la sucursal y el usuario de la sesión; nunca de lo que envía el cliente (BR-CORE-001, BR-CORE-002).
/// </summary>
internal static class VisibilidadDeAvisos
{
    /// <summary>Parámetros que usa: <c>@e</c> empresa, <c>@s</c> sucursal, <c>@u</c> usuario y <c>@ahora</c>. La tabla se llama <c>a</c>.</summary>
    public const string Visible =
        "a.empresa_id = @e AND a.sucursal_id = @s AND (a.vence_en IS NULL OR a.vence_en > @ahora) AND (a.destino_usuario_id = @u OR a.destino_rol_id IN ("
        + "SELECT ar.rol_id FROM core_asignacion_rol ar WHERE ar.usuario_id = @u AND ((ar.tipo_alcance = 'sucursal' AND ar.alcance_id = @s) "
        + "OR (ar.tipo_alcance = 'empresa' AND ar.alcance_id = @e) "
        + "OR (ar.tipo_alcance = 'organizacion' AND ar.alcance_id = (SELECT m.organizacion_id FROM core_empresa m WHERE m.id = @e)))))";

    public const string Leido = "EXISTS (SELECT 1 FROM core_aviso_lectura l WHERE l.aviso_id = a.id AND l.usuario_id = @u)";

    public static (string, object?)[] Parametros(SesionActual sesion, DateTimeOffset ahora, params (string, object?)[] mas) =>
        [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@u", sesion.UsuarioId), ("@ahora", ahora), .. mas];
}

/// <summary>Lista y cuenta los avisos de la persona de la sesión. Leer no se registra en la bitácora (SPEC-CORE-003 §9).</summary>
public sealed class ConsultarAvisos(ComandosSql sql, IContextoOperacion contexto, IReloj reloj)
{
    public async Task<PaginaDeDatos<AvisoDto>> ListarAsync(bool? leido, string? severidad, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(pagina);
        var sesion = contexto.SesionRequerida;
        var filtro = " FROM core_aviso a WHERE " + VisibilidadDeAvisos.Visible
            + (leido is null ? string.Empty : leido.Value ? " AND " + VisibilidadDeAvisos.Leido : " AND NOT " + VisibilidadDeAvisos.Leido)
            + (severidad is null ? string.Empty : " AND a.severidad = @sev");
        var parametros = VisibilidadDeAvisos.Parametros(sesion, reloj.Ahora, ("@sev", severidad));
        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + filtro, cancelacion, parametros);
        var filas = await sql.ListarAsync(
            "SELECT a.id, a.tipo, a.titulo, a.mensaje, a.severidad, a.creado_en, " + VisibilidadDeAvisos.Leido + ", a.enlace_tipo, a.enlace_id" + filtro
            + " ORDER BY a.creado_en DESC, a.id DESC LIMIT @limite OFFSET @saltar",
            l => new AvisoDto(
                l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetString(4), ComandosSql.Fecha(l, 5), Convert.ToInt64(l.GetValue(6), System.Globalization.CultureInfo.InvariantCulture) != 0,
                l.IsDBNull(7) ? null : new EnlaceDeAvisoDto(l.GetString(7), l.GetGuid(8))),
            cancelacion,
            [.. parametros, ("@limite", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        return new PaginaDeDatos<AvisoDto>(filas, pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<ResumenDeAvisosDto> ResumenAsync(CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var filas = await sql.ListarAsync(
            "SELECT COUNT(*), COALESCE(SUM(a.severidad = 'critica'), 0) FROM core_aviso a WHERE " + VisibilidadDeAvisos.Visible + " AND NOT " + VisibilidadDeAvisos.Leido,
            l => new ResumenDeAvisosDto(l.GetInt32(0), Convert.ToInt32(l.GetValue(1), System.Globalization.CultureInfo.InvariantCulture)),
            cancelacion,
            VisibilidadDeAvisos.Parametros(sesion, reloj.Ahora));
        return filas[0];
    }
}

/// <summary>
/// Marca avisos como leídos por la persona de la sesión. Idempotente: leer dos veces, o dos peticiones a la vez, dejan una sola fila de lectura. Un aviso que
/// no es de esa persona, de otra sucursal o de otra empresa responde igual que uno que no existe (404, sin revelar).
/// </summary>
public sealed class MarcarAvisosLeidos(IConexionOperacion operacion, ComandosSql sql, IContextoOperacion contexto, IReloj reloj)
{
    // La cuenta de CORE solo puede insertar en core_aviso_lectura (no Actualizar, SPEC-CORE-003 §4), así que «ya leído» se resuelve con IGNORE sobre la
    // llave (aviso_id, usuario_id): lo único que puede ignorar es esa repetición, porque el aviso se comprobó antes y el usuario es el de la sesión.
    private const string Insertar = "INSERT IGNORE INTO core_aviso_lectura (aviso_id, usuario_id, leido_en) ";

    public Task<Resultado> LeerAsync(Guid avisoId, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var sesion = contexto.SesionRequerida;
                var ahora = reloj.Ahora;
                var parametros = VisibilidadDeAvisos.Parametros(sesion, ahora, ("@id", avisoId));
                if (await sql.EscalarAsync("SELECT 1 FROM core_aviso a WHERE a.id = @id AND " + VisibilidadDeAvisos.Visible, ct, parametros) is null)
                {
                    return Resultado.Fallo(ErroresCore.NoExiste("Aviso"));
                }

                _ = await sql.EjecutarAsync(Insertar + "VALUES (@id, @u, @ahora)", ct, parametros);
                return Resultado.Correcto();
            },
            cancelacion);

    /// <summary>Marca todos los pendientes, salvo los críticos: esos se leen uno por uno.</summary>
    public Task<Resultado> LeerTodosAsync(CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var sesion = contexto.SesionRequerida;
                _ = await sql.EjecutarAsync(
                    Insertar + "SELECT a.id, @u, @ahora FROM core_aviso a WHERE " + VisibilidadDeAvisos.Visible + " AND a.severidad <> 'critica' AND NOT " + VisibilidadDeAvisos.Leido,
                    ct,
                    VisibilidadDeAvisos.Parametros(sesion, reloj.Ahora));
                return Resultado.Correcto();
            },
            cancelacion);
}
