using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Portal;

// SPEC-SYN-003 §6 (fila «Auditoría») y §8.5 punto 3; SPEC-CORE-002 §5.1 y DEC-220 (IT-740). Solo lectura: ni escritura ni evento.

/// <summary>Filtros de <c>GET /portal/auditoria</c>. La empresa y la sucursal son filtros que se cruzan con el alcance de la sesión, nunca lo amplían.</summary>
public sealed record ConsultaDeAuditoriaDelPortal(
    Guid? EmpresaId, Guid? SucursalId, DateTimeOffset? Desde, DateTimeOffset? Hasta, Guid? UsuarioId, string? Entidad, Guid? EntidadId, string? Accion,
    ParametrosDePagina Pagina);

/// <summary>Un registro de bitácora visto desde el portal: los mismos campos que <see cref="RegistroDeBitacoraDto"/> más la sucursal del registro.</summary>
public sealed record RegistroDeAuditoriaDelPortalDto(
    Guid Id,
    DateTimeOffset CreadoEn,
    PersonaDto Usuario,
    Guid? DispositivoId,
    Guid? SucursalId,
    string Entidad,
    Guid EntidadId,
    string Accion,
    System.Text.Json.JsonElement? ValoresAnteriores,
    System.Text.Json.JsonElement? ValoresNuevos,
    Guid? AutorizacionId,
    string Correlacion);

/// <summary>
/// Consulta de la bitácora de una empresa desde el portal central. La organización sale de la sesión; la empresa se cruza con su alcance (ajena o
/// inexistente: 404). Solo entrega las sucursales donde la persona tiene <c>core.bitacora.consultar</c>, y las entradas sin sucursal solo con el
/// permiso con alcance de empresa. Los campos reservados se abren con el permiso que tiene en la sucursal de cada registro (DEC-220). Todo SQL filtra
/// por <c>empresa_id</c>, en la página y en el conteo.
/// </summary>
public sealed class AuditoriaDelPortal(ComandosSql sql, IPermisosDelPortal permisos, IEnumerable<CamposReservadosDeBitacora> reservados)
{
    private const string Permiso = PermisosDeCore.BitacoraConsultar;

    public static ErrorRegla PermisoDenegado { get; } = new(ErroresDeCanal.CodigoPermisoDenegado, "No tiene permiso para esta acción en el portal.");

    public async Task<Resultado<PaginaDeDatos<RegistroDeAuditoriaDelPortalDto>>> EjecutarAsync(
        SesionDePortal sesion, ConsultaDeAuditoriaDelPortal consulta, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(consulta);
        var errores = FiltroDeBitacora.ErroresDeRango(consulta.Desde, consulta.Hasta);
        var empresaElegida = consulta.EmpresaId ?? sesion.EmpresaId;
        if (empresaElegida is null)
        {
            errores.Add(new DetalleError("empresaId", "Es obligatoria."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PaginaDeDatos<RegistroDeAuditoriaDelPortalDto>>(ErroresCore.DatosInvalidos(errores));
        }

        var empresa = empresaElegida!.Value;
        var deLaEmpresa = await permisos.EnEmpresaAsync(sesion, empresa, Permiso, cancelacion);
        if (deLaEmpresa.Acceso == AccesoDelPortal.NoExiste)
        {
            return Resultado.Fallo<PaginaDeDatos<RegistroDeAuditoriaDelPortalDto>>(ErroresCore.NoExiste("Empresa"));
        }

        var conAlcanceDeEmpresa = deLaEmpresa.Acceso == AccesoDelPortal.Permitido;
        var visibles = new List<Guid>();
        if (consulta.SucursalId is { } pedida)
        {
            var alcance = await permisos.EnSucursalAsync(sesion, pedida, Permiso, cancelacion);
            if (alcance.Acceso == AccesoDelPortal.NoExiste || alcance.EmpresaId != empresa)
            {
                return Resultado.Fallo<PaginaDeDatos<RegistroDeAuditoriaDelPortalDto>>(ErroresCore.NoExiste("Sucursal"));
            }

            if (alcance.Acceso != AccesoDelPortal.Permitido)
            {
                return Resultado.Fallo<PaginaDeDatos<RegistroDeAuditoriaDelPortalDto>>(PermisoDenegado);
            }

            visibles.Add(pedida);
        }
        else
        {
            foreach (var id in sesion.SucursalesPermitidas.Distinct())
            {
                var alcance = await permisos.EnSucursalAsync(sesion, id, Permiso, cancelacion);
                if (alcance.Acceso == AccesoDelPortal.Permitido && alcance.EmpresaId == empresa)
                {
                    visibles.Add(id);
                }
            }

            if (visibles.Count == 0 && !conAlcanceDeEmpresa)
            {
                return Resultado.Fallo<PaginaDeDatos<RegistroDeAuditoriaDelPortalDto>>(PermisoDenegado);
            }
        }

        // Campos reservados: se evalúan con el permiso de la sucursal de cada registro (las entradas sin sucursal, con el de la empresa).
        var permisosReservados = reservados.Select(r => r.Permiso).Distinct(StringComparer.Ordinal).ToList();
        var cerradosDeSucursal = new Dictionary<Guid, List<CamposReservadosDeBitacora>>();
        foreach (var id in visibles)
        {
            var abiertos = new HashSet<string>(StringComparer.Ordinal);
            foreach (var p in permisosReservados)
            {
                if ((await permisos.EnSucursalAsync(sesion, id, p, cancelacion)).Acceso == AccesoDelPortal.Permitido)
                {
                    _ = abiertos.Add(p);
                }
            }

            cerradosDeSucursal[id] = FiltroDeBitacora.Cerrados(reservados, abiertos.Contains);
        }

        var abiertosDeEmpresa = new HashSet<string>(StringComparer.Ordinal);
        foreach (var p in permisosReservados)
        {
            if ((await permisos.EnEmpresaAsync(sesion, empresa, p, cancelacion)).Acceso == AccesoDelPortal.Permitido)
            {
                _ = abiertosDeEmpresa.Add(p);
            }
        }

        var cerradosDeEmpresa = FiltroDeBitacora.Cerrados(reservados, abiertosDeEmpresa.Contains);

        var nombres = visibles.Select((_, i) => "@sucursal" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        var alternativas = new List<string>();
        if (consulta.SucursalId is null && conAlcanceDeEmpresa)
        {
            alternativas.Add("b.sucursal_id IS NULL");
        }

        if (nombres.Count > 0)
        {
            alternativas.Add("b.sucursal_id IN (" + string.Join(", ", nombres) + ")");
        }

        string Sentencia(string columnas, string cola) =>
            $"SELECT {columnas} FROM core_bitacora b LEFT JOIN core_usuario u ON u.id = b.usuario_id WHERE b.empresa_id = @empresa AND b.creado_en >= @desde AND b.creado_en <= @hasta"
            + " AND (" + string.Join(" OR ", alternativas) + ")"
            + " AND (@usuario IS NULL OR b.usuario_id = @usuario) AND (@entidad IS NULL OR b.entidad = @entidad)"
            + " AND (@entidadId IS NULL OR b.entidad_id = @entidadId) AND (@accion IS NULL OR b.accion = @accion)" + cola;
        (string, object?)[] parametros =
        [
            ("@empresa", empresa),
            ("@desde", consulta.Desde),
            ("@hasta", consulta.Hasta),
            ("@usuario", consulta.UsuarioId),
            ("@entidad", string.IsNullOrWhiteSpace(consulta.Entidad) ? null : consulta.Entidad),
            ("@entidadId", consulta.EntidadId),
            ("@accion", string.IsNullOrWhiteSpace(consulta.Accion) ? null : consulta.Accion),
            .. visibles.Select((id, i) => (nombres[i], (object?)id)),
        ];

        var total = (int)await sql.ContarAsync(Sentencia("COUNT(*)", string.Empty), cancelacion, parametros);
        var filas = await sql.ListarAsync(
            Sentencia(
                "b.id, b.creado_en, b.usuario_id, u.nombre, b.dispositivo_id, b.entidad, b.entidad_id, b.accion, b.valores_anteriores, b.valores_nuevos, b.autorizacion_id, b.correlacion, b.sucursal_id",
                " ORDER BY b.creado_en DESC, b.id DESC LIMIT @tamano OFFSET @saltar"),
            l =>
            {
                var sucursal = ComandosSql.GuidONulo(l, 12);
                var cerrados = sucursal is { } s ? cerradosDeSucursal[s] : cerradosDeEmpresa;
                var entidad = l.GetString(5);
                return new RegistroDeAuditoriaDelPortalDto(
                    l.GetGuid(0),
                    ComandosSql.Fecha(l, 1),
                    l.IsDBNull(2) ? new PersonaDto(Guid.Empty, "Sistema") : new PersonaDto(l.GetGuid(2), l.IsDBNull(3) ? "Usuario" : l.GetString(3)),
                    ComandosSql.GuidONulo(l, 4),
                    sucursal,
                    entidad,
                    l.GetGuid(6),
                    l.GetString(7),
                    FiltroDeBitacora.Json(l, 8, OcultosDe(cerrados, entidad)),
                    FiltroDeBitacora.Json(l, 9, OcultosDe(cerrados, entidad)),
                    ComandosSql.GuidONulo(l, 10),
                    l.GetString(11));
            },
            cancelacion,
            [.. parametros, ("@tamano", consulta.Pagina.Tamano), ("@saltar", consulta.Pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<RegistroDeAuditoriaDelPortalDto>(filas, consulta.Pagina.Pagina, consulta.Pagina.Tamano, total));
    }

    private static HashSet<string> OcultosDe(IEnumerable<CamposReservadosDeBitacora> cerrados, string entidad) => FiltroDeBitacora.Ocultos(cerrados, entidad);
}
