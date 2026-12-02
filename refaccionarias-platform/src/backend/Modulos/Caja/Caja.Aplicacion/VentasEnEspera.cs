using System.Text.Json;
using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>Una línea del carrito: sin precios calculados. <c>Codigo</c> y <c>Nombre</c> son lo que la terminal mostraba; si no los manda, no se inventan.</summary>
public sealed record LineaEnEsperaPeticion(Guid? LineaId, Guid? ConceptoId, string? Codigo, string? Nombre, decimal? Cantidad, decimal? PrecioManual, decimal? DescuentoManual, Guid? CotizacionLineaId);

public sealed record PeticionDeVentaEnEspera(Guid? Id, string? Etiqueta, Guid? ClienteId, Guid? CotizacionId, IReadOnlyList<LineaEnEsperaPeticion>? Lineas);

public sealed record LineaEnEsperaDto(Guid LineaId, Guid ConceptoId, string? Codigo, string? Nombre, decimal Cantidad, decimal? PrecioManual, decimal? DescuentoManual, Guid? CotizacionLineaId);

/// <summary>El cliente se devuelve solo por identificador: POS no depende de TER y VEN no ofrece todavía el nombre (duda en el reporte).</summary>
public sealed record VentaEnEsperaDto(
    Guid Id, string? Etiqueta, Guid? ClienteId, PersonaDto? Cliente, Guid? CotizacionId, IReadOnlyList<LineaEnEsperaDto> Lineas, PersonaDto CreadaPor, DateTimeOffset CreadaEn);

/// <summary>
/// Ventas en espera (SPEC-POS-001 §5.1): el carrito, sin precios calculados, sin folio y sin efecto en inventario. La ve y la recupera cualquier usuario con
/// <c>ven.venta.crear</c> de la misma sucursal. Recuperarla (<c>DELETE</c>) la devuelve y la elimina en la misma operación: dos terminales no la recuperan a la vez
/// (la segunda recibe 404). No guarda autorizaciones, que se usan una sola vez. Cuánto dura sin recuperarse es pendiente del negocio: no vence.
/// </summary>
public sealed class AdministrarVentasEnEspera(
    IConexionOperacion operacion, ComandosSql sql, IPermisos permisos, IUsuarios usuarios, RegistroDeCambios registro, IReloj reloj)
{
    private const int MaximoDeLineas = 500;

    private Task<bool> PuedeAsync(CancellationToken ct) => permisos.TieneAsync(PermisosDeVentas.VentaCrear, ct);

    private const string Seleccion = "SELECT id, etiqueta, cliente_id, cotizacion_id, contenido, creado_por, creado_en FROM pos_venta_espera ";

    private sealed record Fila(Guid Id, string? Etiqueta, Guid? ClienteId, Guid? CotizacionId, string Contenido, Guid? CreadoPor, DateTimeOffset CreadoEn);

    private static Fila Mapa(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), Lectura.TextoONulo(l, 1), Lectura.GuidONulo(l, 2), Lectura.GuidONulo(l, 3), l.GetString(4), Lectura.GuidONulo(l, 5), ComandosSql.Fecha(l, 6));

    private static readonly JsonSerializerOptions Opciones = RespuestasApi.OpcionesJson;

    private async Task<VentaEnEsperaDto> DtoAsync(Fila f, CancellationToken ct)
    {
        var personas = await usuarios.ObtenerAsync(new[] { f.CreadoPor }.OfType<Guid>(), ct);
        var lineas = JsonSerializer.Deserialize<List<LineaEnEsperaDto>>(f.Contenido, Opciones) ?? [];
        return new VentaEnEsperaDto(f.Id, f.Etiqueta, f.ClienteId, null, f.CotizacionId, lineas, Lectura.Persona(personas, f.CreadoPor), f.CreadoEn);
    }

    public async Task<Resultado<VentaEnEsperaDto>> CrearAsync(SesionActual sesion, PeticionDeVentaEnEspera datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return await operacion.EjecutarAsync(
            async ct =>
            {
                if (!await PuedeAsync(ct))
                {
                    return Resultado.Fallo<VentaEnEsperaDto>(ErroresCaja.PermisoDenegado());
                }

                var errores = new List<DetalleError>();
                var id = Validacion.Identificador("id", datos.Id, errores);
                var etiqueta = Validacion.Texto("etiqueta", datos.Etiqueta, 200, false, errores);
                var lineas = Lineas(datos.Lineas, errores);
                if (datos.ClienteId == Guid.Empty)
                {
                    errores.Add(new DetalleError("clienteId", "No es un identificador válido."));
                }

                if (datos.CotizacionId == Guid.Empty)
                {
                    errores.Add(new DetalleError("cotizacionId", "No es un identificador válido."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<VentaEnEsperaDto>(ErroresCaja.DatosInvalidos(errores));
                }

                var actor = Actor.De(sesion);
                // El mismo identificador reenviado a esta sucursal devuelve la misma venta; el de otra sucursal no se revela.
                if (await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) is { } existente)
                {
                    return Resultado.Correcto(await DtoAsync(existente, ct));
                }

                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO pos_venta_espera (id, empresa_id, sucursal_id, etiqueta, cliente_id, cotizacion_id, contenido, " + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @s, @et, @cl, @co, @cont, " + Utiles.ValoresDeCreacion + ")",
                        ct, Utiles.Origen(actor, reloj.Ahora).Con(
                            ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@et", etiqueta), ("@cl", datos.ClienteId), ("@co", datos.CotizacionId), ("@cont", JsonSerializer.Serialize(lineas, Opciones))));
                }
                catch (Exception ex) when (Utiles.EsLlave(ex, "PRIMARY"))
                {
                    return Resultado.Fallo<VentaEnEsperaDto>(ErroresCaja.DatoInvalido("id", "Ya está en uso."));
                }

                var creada = (await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))!;
                await registro.BitacoraAsync("pos_venta_espera", id!.Value, "crear", null, new Dictionary<string, object?> { ["lineas"] = lineas!.Count, ["clienteId"] = datos.ClienteId }, ct);
                return Resultado.Correcto(await DtoAsync(creada, ct));
            },
            cancelacion);
    }

    private static List<LineaEnEsperaDto>? Lineas(IReadOnlyList<LineaEnEsperaPeticion>? lista, List<DetalleError> errores)
    {
        if (lista is null || lista.Count == 0)
        {
            errores.Add(new DetalleError("lineas", "Debe llevar al menos una línea."));
            return null;
        }

        if (lista.Count > MaximoDeLineas)
        {
            errores.Add(new DetalleError("lineas", $"Máximo {MaximoDeLineas} líneas."));
            return null;
        }

        var vistas = new HashSet<Guid>();
        var resultado = new List<LineaEnEsperaDto>();
        for (var i = 0; i < lista.Count; i++)
        {
            var l = lista[i];
            var antes = errores.Count;
            if (l.LineaId is not { } lineaId || lineaId == Guid.Empty || !vistas.Add(lineaId))
            {
                errores.Add(new DetalleError($"lineas[{i}].lineaId", "Es obligatorio y no se repite."));
            }

            if (l.ConceptoId is null || l.ConceptoId == Guid.Empty)
            {
                errores.Add(new DetalleError($"lineas[{i}].conceptoId", "Es obligatorio."));
            }

            if (l.Cantidad is not { } c || c <= 0m || decimal.Round(c, 4) != c || c > 999_999_999m)
            {
                errores.Add(new DetalleError($"lineas[{i}].cantidad", "Debe ser mayor que cero, con hasta cuatro decimales."));
            }

            if (l.PrecioManual is { } p && (p < 0m || decimal.Round(p, 4) != p))
            {
                errores.Add(new DetalleError($"lineas[{i}].precioManual", "Debe ser cero o mayor, con hasta cuatro decimales."));
            }

            if (l.DescuentoManual is { } d && (d < 0m || d > 100m || decimal.Round(d, 4) != d))
            {
                errores.Add(new DetalleError($"lineas[{i}].descuentoManual", "Debe estar entre 0 y 100."));
            }

            var codigo = Validacion.Texto($"lineas[{i}].codigo", l.Codigo, 100, false, errores);
            var nombre = Validacion.Texto($"lineas[{i}].nombre", l.Nombre, 300, false, errores);
            if (errores.Count == antes)
            {
                resultado.Add(new LineaEnEsperaDto(l.LineaId!.Value, l.ConceptoId!.Value, codigo, nombre, l.Cantidad!.Value, l.PrecioManual, l.DescuentoManual, l.CotizacionLineaId));
            }
        }

        return resultado;
    }

    public async Task<Resultado<PaginaDeDatos<VentaEnEsperaDto>>> ListarAsync(SesionActual sesion, ParametrosDePagina pagina, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeAsync(ct))
        {
            return Resultado.Fallo<PaginaDeDatos<VentaEnEsperaDto>>(ErroresCaja.PermisoDenegado());
        }

        (string, object?)[] p = [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM pos_venta_espera WHERE empresa_id = @e AND sucursal_id = @s", ct, p);
        var filas = await sql.ListarAsync(Seleccion + "WHERE empresa_id = @e AND sucursal_id = @s ORDER BY creado_en, id LIMIT @n OFFSET @o", Mapa, ct, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var datos = new List<VentaEnEsperaDto>();
        foreach (var f in filas)
        {
            datos.Add(await DtoAsync(f, ct));
        }

        return Resultado.Correcto(new PaginaDeDatos<VentaEnEsperaDto>(datos, pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<VentaEnEsperaDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeAsync(ct))
        {
            return Resultado.Fallo<VentaEnEsperaDto>(ErroresCaja.PermisoDenegado());
        }

        var fila = await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
        return fila is null ? Resultado.Fallo<VentaEnEsperaDto>(ErroresCaja.NoExiste()) : Resultado.Correcto(await DtoAsync(fila, ct));
    }

    /// <summary>Recupera la venta: la lee con bloqueo, la elimina y la devuelve en la misma transacción. La segunda terminal la encuentra ya eliminada.</summary>
    public Task<Resultado<VentaEnEsperaDto>> RecuperarAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (!await PuedeAsync(ct))
                {
                    return Resultado.Fallo<VentaEnEsperaDto>(ErroresCaja.PermisoDenegado());
                }

                var fila = await sql.PrimeroAsync(Seleccion + "WHERE id = @id AND empresa_id = @e AND sucursal_id = @s FOR UPDATE", Mapa, ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                if (fila is null)
                {
                    return Resultado.Fallo<VentaEnEsperaDto>(ErroresCaja.NoExiste());
                }

                var dto = await DtoAsync(fila, ct);
                _ = await sql.EjecutarAsync("DELETE FROM pos_venta_espera WHERE id = @id AND empresa_id = @e AND sucursal_id = @s", ct, ("@id", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                await registro.BitacoraAsync("pos_venta_espera", id, "recuperar", new Dictionary<string, object?> { ["lineas"] = dto.Lineas.Count }, null, ct);
                return Resultado.Correcto(dto);
            },
            cancelacion);
    }
}
