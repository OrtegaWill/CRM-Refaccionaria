using System.Text.Json.Nodes;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

// SPEC-CORE-002 (IT-021): los servicios transversales de CORE usan SQL directo sobre la conexión y la transacción de la operación
// (ComandosSql), como el registro de permisos: sus tablas no pasan por el ORM. El esquema lo verifica EsquemaCore002Pruebas.

/// <summary>Registro explícito de acciones sensibles en la bitácora (BR-CORE-003). Solo inserta.</summary>
public sealed class ServicioDeBitacora(IConexionOperacion operacion, IReloj reloj) : IBitacora
{
    public Task RegistrarAsync(EntradaDeBitacora entrada, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(entrada);
        return EscritorDeBitacora.EscribirAsync(
            operacion,
            entrada.Entidad,
            entrada.EntidadId,
            entrada.Accion,
            EscritorDeBitacora.Serializar(entrada.ValoresAnteriores),
            EscritorDeBitacora.Serializar(entrada.ValoresNuevos),
            null,
            null,
            entrada.AutorizacionId,
            cancelacion,
            ahora: reloj.Ahora);
    }
}

public sealed record PersonaDto(Guid Id, string Nombre);

public sealed record RegistroDeBitacoraDto(
    Guid Id,
    DateTimeOffset CreadoEn,
    PersonaDto Usuario,
    Guid? DispositivoId,
    string Entidad,
    Guid EntidadId,
    string Accion,
    System.Text.Json.JsonElement? ValoresAnteriores,
    System.Text.Json.JsonElement? ValoresNuevos,
    Guid? AutorizacionId,
    string Correlacion);

/// <summary>Filtros de <c>GET /core/bitacora</c>. El rango de fechas es obligatorio y de 31 días como máximo (SPEC-CORE-002 §5.1, precisión 8).</summary>
public sealed record ConsultaDeBitacora(
    DateTimeOffset? Desde, DateTimeOffset? Hasta, Guid? UsuarioId, string? Entidad, Guid? EntidadId, string? Accion, ParametrosDePagina Pagina);

/// <summary>
/// Consulta de la bitácora de la empresa de la sesión, de lo más reciente a lo más antiguo. No hay operación de cambio ni de borrado.
/// Solo entrega las sucursales donde la persona tiene <c>core.bitacora.consultar</c>, más las entradas sin sucursal, y abre los campos
/// reservados con el permiso que tiene en la sucursal de cada registro (DEC-220; BR-CORE-001, BR-CORE-003).
/// </summary>
public sealed class ConsultarBitacora(
    ComandosSql sql,
    IContextoOperacion contexto,
    IPermisos permisos,
    IRepositorioAsignaciones asignaciones,
    IPermisosDeAdministracion administracion,
    IEnumerable<CamposReservadosDeBitacora> reservados)
{
    /// <summary>Lo que se entrega en lugar de un valor que el usuario no puede consultar.</summary>
    public const string Oculto = "[oculto]";

    public const int DiasMaximos = 31;

    private static readonly PersonaDto Sistema = new(Guid.Empty, "Sistema");

    public async Task<Resultado<PaginaDeDatos<RegistroDeBitacoraDto>>> EjecutarAsync(ConsultaDeBitacora consulta, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var errores = FiltroDeBitacora.ErroresDeRango(consulta.Desde, consulta.Hasta);
        if (errores.Count > 0)
        {
            return Resultado.Fallo<PaginaDeDatos<RegistroDeBitacoraDto>>(ErroresCore.DatosInvalidos(errores));
        }

        var sesion = contexto.SesionRequerida;
        var porSucursal = await PermisosPorSucursalAsync(sesion, cancelacion);
        var visibles = porSucursal.Where(s => s.Value.Tiene(PermisosDeCore.BitacoraConsultar)).Select(s => s.Key).ToList();
        if (visibles.Count == 0)
        {
            // Las entradas sin sucursal son de quien tiene el permiso en alguna (precisión de DEC-220).
            return Resultado.Correcto(new PaginaDeDatos<RegistroDeBitacoraDto>([], consulta.Pagina.Pagina, consulta.Pagina.Tamano, 0));
        }

        var nombres = visibles.Select((_, i) => "@sucursal" + i.ToString(System.Globalization.CultureInfo.InvariantCulture)).ToList();
        var filtro =
            " FROM core_bitacora b LEFT JOIN core_usuario u ON u.id = b.usuario_id WHERE b.empresa_id = @empresa AND b.creado_en >= @desde AND b.creado_en <= @hasta"
            + " AND (b.sucursal_id IS NULL OR b.sucursal_id IN (" + string.Join(", ", nombres) + "))"
            + " AND (@usuario IS NULL OR b.usuario_id = @usuario) AND (@entidad IS NULL OR b.entidad = @entidad)"
            + " AND (@entidadId IS NULL OR b.entidad_id = @entidadId) AND (@accion IS NULL OR b.accion = @accion)";
        (string, object?)[] parametros =
        [
            ("@empresa", sesion.EmpresaId),
            ("@desde", consulta.Desde),
            ("@hasta", consulta.Hasta),
            ("@usuario", consulta.UsuarioId),
            ("@entidad", string.IsNullOrWhiteSpace(consulta.Entidad) ? null : consulta.Entidad),
            ("@entidadId", consulta.EntidadId),
            ("@accion", string.IsNullOrWhiteSpace(consulta.Accion) ? null : consulta.Accion),
            .. visibles.Select((id, i) => (nombres[i], (object?)id)),
        ];

        // Una entrada sin sucursal se sigue evaluando con los permisos de la sucursal de la sesión.
        var deLaSesion = Cerrados(await permisos.DeLaSesionAsync(cancelacion));
        var cerradosPorSucursal = visibles.ToDictionary(id => id, id => Cerrados(porSucursal[id]));

        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + filtro, cancelacion, parametros);
        var filas = await sql.ListarAsync(
            "SELECT b.id, b.creado_en, b.usuario_id, u.nombre, b.dispositivo_id, b.entidad, b.entidad_id, b.accion, b.valores_anteriores, b.valores_nuevos, b.autorizacion_id, b.correlacion, b.sucursal_id"
            + filtro + " ORDER BY b.creado_en DESC, b.id DESC LIMIT @tamano OFFSET @saltar",
            l =>
            {
                var cerrados = ComandosSql.GuidONulo(l, 12) is { } sucursal ? cerradosPorSucursal[sucursal] : deLaSesion;
                return new RegistroDeBitacoraDto(
                    l.GetGuid(0),
                    ComandosSql.Fecha(l, 1),
                    l.IsDBNull(2) ? Sistema : new PersonaDto(l.GetGuid(2), l.IsDBNull(3) ? "Usuario" : l.GetString(3)),
                    ComandosSql.GuidONulo(l, 4),
                    l.GetString(5),
                    l.GetGuid(6),
                    l.GetString(7),
                    FiltroDeBitacora.Json(l, 8, FiltroDeBitacora.Ocultos(cerrados, l.GetString(5))),
                    FiltroDeBitacora.Json(l, 9, FiltroDeBitacora.Ocultos(cerrados, l.GetString(5))),
                    ComandosSql.GuidONulo(l, 10),
                    l.GetString(11));
            },
            cancelacion,
            [.. parametros, ("@tamano", consulta.Pagina.Tamano), ("@saltar", consulta.Pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<RegistroDeBitacoraDto>(filas, consulta.Pagina.Pagina, consulta.Pagina.Tamano, total));
    }

    /// <summary>
    /// Lo que la persona puede en cada sucursal de la empresa de la sesión. Incluye las dadas de baja: su historia no desaparece.
    /// </summary>
    private async Task<IReadOnlyDictionary<Guid, ConjuntoDePermisos>> PermisosPorSucursalAsync(SesionActual sesion, CancellationToken cancelacion)
    {
        var sucursales = await sql.ListarAsync(
            "SELECT id FROM core_sucursal WHERE empresa_id = @empresa ORDER BY id", l => l.GetGuid(0), cancelacion, ("@empresa", sesion.EmpresaId));
        var evaluables = await asignaciones.EvaluablesDelUsuarioAsync(sesion.UsuarioId, cancelacion);
        return sucursales.ToDictionary(
            id => id,
            id => EvaluadorDePermisos.Evaluar(
                new UbicacionEvaluable(id, sesion.EmpresaId, sesion.OrganizacionId), evaluables, administracion.ExigeAlcanceDeEmpresa));
    }

    /// <summary>Las declaraciones de campos reservados que estos permisos no abren.</summary>
    private List<CamposReservadosDeBitacora> Cerrados(ConjuntoDePermisos concedidos) => FiltroDeBitacora.Cerrados(reservados, concedidos.Tiene);
}

/// <summary>
/// Piezas de la consulta de bitácora que comparten la sucursal y el portal (DEC-220): validación del rango y ocultado de campos reservados.
/// Una sola copia: la regla de qué se oculta no se duplica.
/// </summary>
internal static class FiltroDeBitacora
{
    /// <summary>Errores del rango de fechas (obligatorio, ordenado y de 31 días como máximo; SPEC-CORE-002 §5.1).</summary>
    public static List<DetalleError> ErroresDeRango(DateTimeOffset? desde, DateTimeOffset? hasta)
    {
        var errores = new List<DetalleError>();
        if (desde is null)
        {
            errores.Add(new DetalleError("desde", "Es obligatorio."));
        }

        if (hasta is null)
        {
            errores.Add(new DetalleError("hasta", "Es obligatorio."));
        }

        if (desde is { } d && hasta is { } h)
        {
            if (h < d)
            {
                errores.Add(new DetalleError("hasta", "No puede ser anterior a «desde»."));
            }
            else if (h - d > TimeSpan.FromDays(ConsultarBitacora.DiasMaximos))
            {
                errores.Add(new DetalleError("hasta", $"El rango no puede pasar de {ConsultarBitacora.DiasMaximos} días."));
            }
        }

        return errores;
    }

    /// <summary>Las declaraciones de campos reservados cuyo permiso no se tiene.</summary>
    public static List<CamposReservadosDeBitacora> Cerrados(IEnumerable<CamposReservadosDeBitacora> reservados, Func<string, bool> tiene) =>
        [.. reservados.Where(r => !tiene(r.Permiso))];

    /// <summary>Los campos que no se entregan en un registro de <paramref name="entidad"/>.</summary>
    public static HashSet<string> Ocultos(IEnumerable<CamposReservadosDeBitacora> sinPermiso, string entidad) => sinPermiso
        .Where(r => r.Entidad is null || string.Equals(r.Entidad, entidad, StringComparison.OrdinalIgnoreCase))
        .SelectMany(r => r.Campos)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    public static System.Text.Json.JsonElement? Json(System.Data.Common.DbDataReader l, int i, HashSet<string> ocultos)
    {
        if (l.IsDBNull(i))
        {
            return null;
        }

        var texto = l.GetString(i);
        if (ocultos.Count == 0)
        {
            return System.Text.Json.JsonElement.Parse(texto);
        }

        var nodo = JsonNode.Parse(texto);
        Ocultar(nodo, ocultos);
        return System.Text.Json.JsonSerializer.SerializeToElement(nodo);
    }

    /// <summary>Reemplaza el valor de cada campo reservado, en cualquier nivel. El campo se conserva: se ve que cambió, no cuánto.</summary>
    private static void Ocultar(JsonNode? nodo, HashSet<string> ocultos)
    {
        if (nodo is JsonObject objeto)
        {
            foreach (var nombre in objeto.Select(p => p.Key).ToList())
            {
                if (ocultos.Contains(nombre))
                {
                    objeto[nombre] = ConsultarBitacora.Oculto;
                }
                else
                {
                    Ocultar(objeto[nombre], ocultos);
                }
            }
        }
        else if (nodo is JsonArray lista)
        {
            foreach (var elemento in lista)
            {
                Ocultar(elemento, ocultos);
            }
        }
    }
}
