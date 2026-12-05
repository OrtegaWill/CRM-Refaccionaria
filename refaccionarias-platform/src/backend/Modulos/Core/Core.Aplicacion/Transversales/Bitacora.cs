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

/// <summary>Consulta de la bitácora de la empresa de la sesión, de lo más reciente a lo más antiguo. No hay operación de cambio ni de borrado.</summary>
public sealed class ConsultarBitacora(ComandosSql sql, IContextoOperacion contexto, IPermisos permisos, IEnumerable<CamposReservadosDeBitacora> reservados)
{
    /// <summary>Lo que se entrega en lugar de un valor que el usuario no puede consultar.</summary>
    public const string Oculto = "[oculto]";

    public const int DiasMaximos = 31;

    private static readonly PersonaDto Sistema = new(Guid.Empty, "Sistema");

    public async Task<Resultado<PaginaDeDatos<RegistroDeBitacoraDto>>> EjecutarAsync(ConsultaDeBitacora consulta, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(consulta);
        var errores = new List<DetalleError>();
        if (consulta.Desde is null)
        {
            errores.Add(new DetalleError("desde", "Es obligatorio."));
        }

        if (consulta.Hasta is null)
        {
            errores.Add(new DetalleError("hasta", "Es obligatorio."));
        }

        if (consulta.Desde is { } d && consulta.Hasta is { } h)
        {
            if (h < d)
            {
                errores.Add(new DetalleError("hasta", "No puede ser anterior a «desde»."));
            }
            else if (h - d > TimeSpan.FromDays(DiasMaximos))
            {
                errores.Add(new DetalleError("hasta", $"El rango no puede pasar de {DiasMaximos} días."));
            }
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PaginaDeDatos<RegistroDeBitacoraDto>>(ErroresCore.DatosInvalidos(errores));
        }

        var sesion = contexto.SesionRequerida;
        const string Filtro =
            " FROM core_bitacora b LEFT JOIN core_usuario u ON u.id = b.usuario_id WHERE b.empresa_id = @empresa AND b.creado_en >= @desde AND b.creado_en <= @hasta"
            + " AND (@usuario IS NULL OR b.usuario_id = @usuario) AND (@entidad IS NULL OR b.entidad = @entidad)"
            + " AND (@entidadId IS NULL OR b.entidad_id = @entidadId) AND (@accion IS NULL OR b.accion = @accion)";
        var parametros = new (string, object?)[]
        {
            ("@empresa", sesion.EmpresaId),
            ("@desde", consulta.Desde),
            ("@hasta", consulta.Hasta),
            ("@usuario", consulta.UsuarioId),
            ("@entidad", string.IsNullOrWhiteSpace(consulta.Entidad) ? null : consulta.Entidad),
            ("@entidadId", consulta.EntidadId),
            ("@accion", string.IsNullOrWhiteSpace(consulta.Accion) ? null : consulta.Accion),
        };

        var sinPermiso = new List<CamposReservadosDeBitacora>();
        foreach (var reservado in reservados)
        {
            if (!await permisos.TieneAsync(reservado.Permiso, cancelacion))
            {
                sinPermiso.Add(reservado);
            }
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*)" + Filtro, cancelacion, parametros);
        var filas = await sql.ListarAsync(
            "SELECT b.id, b.creado_en, b.usuario_id, u.nombre, b.dispositivo_id, b.entidad, b.entidad_id, b.accion, b.valores_anteriores, b.valores_nuevos, b.autorizacion_id, b.correlacion"
            + Filtro + " ORDER BY b.creado_en DESC, b.id DESC LIMIT @tamano OFFSET @saltar",
            l => new RegistroDeBitacoraDto(
                l.GetGuid(0),
                ComandosSql.Fecha(l, 1),
                l.IsDBNull(2) ? Sistema : new PersonaDto(l.GetGuid(2), l.IsDBNull(3) ? "Usuario" : l.GetString(3)),
                ComandosSql.GuidONulo(l, 4),
                l.GetString(5),
                l.GetGuid(6),
                l.GetString(7),
                Json(l, 8, Ocultos(sinPermiso, l.GetString(5))),
                Json(l, 9, Ocultos(sinPermiso, l.GetString(5))),
                ComandosSql.GuidONulo(l, 10),
                l.GetString(11)),
            cancelacion,
            [.. parametros, ("@tamano", consulta.Pagina.Tamano), ("@saltar", consulta.Pagina.Saltar)]);
        return Resultado.Correcto(new PaginaDeDatos<RegistroDeBitacoraDto>(filas, consulta.Pagina.Pagina, consulta.Pagina.Tamano, total));
    }

    /// <summary>Los campos que no se entregan en un registro de <paramref name="entidad"/>.</summary>
    private static HashSet<string> Ocultos(IEnumerable<CamposReservadosDeBitacora> sinPermiso, string entidad) => sinPermiso
        .Where(r => r.Entidad is null || string.Equals(r.Entidad, entidad, StringComparison.OrdinalIgnoreCase))
        .SelectMany(r => r.Campos)
        .ToHashSet(StringComparer.OrdinalIgnoreCase);

    private static System.Text.Json.JsonElement? Json(System.Data.Common.DbDataReader l, int i, HashSet<string> ocultos)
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
                    objeto[nombre] = Oculto;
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
