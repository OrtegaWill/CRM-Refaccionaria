using System.Text.Json.Serialization;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Finanzas.Contratos;
using Plataforma.Finanzas.Dominio;
using Plataforma.Terceros.Contratos;

namespace Plataforma.Finanzas.Aplicacion;

public sealed record AplicacionPorPagarDto(Guid Id, string Tipo, string OrigenTipo, Guid OrigenId, decimal Importe, DateTimeOffset CreadoEn, Guid? CompensaAId);

public sealed record DocumentoPorPagarDto(
    Guid Id, Guid ProveedorId, PersonaDto Proveedor, OrigenDeOperacion Origen, string FolioProveedor, DateOnly FechaDocumento, DateOnly Vence, DateOnly? FechaProgramada, decimal Importe, decimal Saldo,
    bool Vencido, int DiasVencido, string Estado, string Moneda, Guid SucursalId, int Version,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] IReadOnlyList<AplicacionPorPagarDto>? Aplicaciones);

public sealed record FiltroDePorPagar(Guid? ProveedorId, string? Estado, bool? Vencidos, DateOnly? VenceHasta, DateOnly? ProgramadoHasta);

/// <summary>Cuerpo del <c>PUT /fin/por-pagar/{id}/programacion</c>. Ninguna cifra derivada se acepta como entrada.</summary>
public sealed record PeticionDeProgramacion(DateOnly? FechaProgramada, int? Version);

/// <summary>
/// Lectura y programacion de documentos por pagar (SPEC-FIN-002 §5.2). Todo se acota por la empresa y la sucursal de la sesion (DN-22). Se consulta con
/// <c>fin.cxp.administrar</c> o con <c>fin.cxp.consultar</c> (DN-25); programar exige administrar.
/// </summary>
public sealed class ConsultarPorPagar(
    ComandosSql sql, LibroDePorPagar libro, ITerceros terceros, IPermisos permisos, IConexionOperacion operacion, RegistroDeCambios registro, IZonaDeLaSucursal zona, IReloj reloj)
{
    private async Task<bool> PuedeConsultarAsync(CancellationToken cancelacion) =>
        await permisos.TieneAsync(PermisosDeFinanzas.CxpAdministrar, cancelacion) || await permisos.TieneAsync(PermisosDeFinanzas.CxpConsultar, cancelacion);

    private static DocumentoPorPagarDto Documento(DocumentoPagarFila d, string nombre, DateOnly hoy, IReadOnlyList<AplicacionPorPagarDto>? aplicaciones) =>
        new(d.Id, d.ProveedorId, new PersonaDto(d.ProveedorId, nombre), new OrigenDeOperacion(d.OrigenTipo, d.OrigenId), d.FolioProveedor, d.FechaDocumento, d.Vence, d.FechaProgramada, d.Importe, d.Saldo,
            d.Saldo > 0m && d.Vence < hoy, d.Saldo > 0m && hoy > d.Vence ? hoy.DayNumber - d.Vence.DayNumber : 0, d.Estado, d.Moneda, d.SucursalId, d.Version, aplicaciones);

    public async Task<Resultado<PaginaDeDatos<DocumentoPorPagarDto>>> ListarAsync(SesionActual sesion, FiltroDePorPagar filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeConsultarAsync(cancelacion))
        {
            return Resultado.Fallo<PaginaDeDatos<DocumentoPorPagarDto>>(ErroresFinanzas.PermisoDenegado());
        }

        if (filtro.Estado is not (null or "abierto" or "saldado" or "cancelado"))
        {
            return Resultado.Fallo<PaginaDeDatos<DocumentoPorPagarDto>>(ErroresFinanzas.DatoInvalido("estado", "Debe ser abierto, saldado o cancelado."));
        }

        var hoy = await zona.FechaLocalAsync(reloj.Ahora, cancelacion);
        // Vencido es vence < hoy con saldo; la fecha va como parametro y no se aplica funcion a la columna (conserva el indice).
        const string Filtro = " AND sucursal_id = @s AND (@p IS NULL OR proveedor_id = @p) AND (@est IS NULL OR estado = @est) AND (@vh IS NULL OR vence <= @vh) AND (@ph IS NULL OR fecha_programada <= @ph) "
            + "AND (@venc IS NULL OR (@venc = 1 AND saldo > 0 AND vence < @hoy) OR (@venc = 0 AND NOT (saldo > 0 AND vence < @hoy)))";
        (string, object?)[] p =
        [
            ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@p", filtro.ProveedorId), ("@est", filtro.Estado), ("@vh", filtro.VenceHasta), ("@ph", filtro.ProgramadoHasta),
            ("@venc", filtro.Vencidos is null ? null : filtro.Vencidos.Value ? 1 : 0), ("@hoy", hoy),
        ];
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM fin_documento_pagar WHERE empresa_id = @e" + Filtro, cancelacion, p);
        var filas = await sql.ListarAsync(
            LibroDePorPagar.SeleccionDeDocumento + Filtro + " ORDER BY vence, fecha_documento, id LIMIT @n OFFSET @o", LibroDePorPagar.MapaDeDocumento, cancelacion, [.. p, ("@n", pagina.Tamano), ("@o", pagina.Saltar)]);
        var nombres = await terceros.NombresAsync(sesion.EmpresaId, [.. filas.Select(d => d.ProveedorId)], cancelacion);
        return Resultado.Correcto(new PaginaDeDatos<DocumentoPorPagarDto>([.. filas.Select(d => Documento(d, nombres.GetValueOrDefault(d.ProveedorId, string.Empty), hoy, null))], pagina.Pagina, pagina.Tamano, total));
    }

    public async Task<Resultado<DocumentoPorPagarDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (!await PuedeConsultarAsync(cancelacion))
        {
            return Resultado.Fallo<DocumentoPorPagarDto>(ErroresFinanzas.PermisoDenegado());
        }

        var d = await sql.PrimeroAsync(LibroDePorPagar.SeleccionDeDocumento + " AND id = @id AND sucursal_id = @s", LibroDePorPagar.MapaDeDocumento, cancelacion, ("@e", sesion.EmpresaId), ("@id", id), ("@s", sesion.SucursalId));
        return d is null ? Resultado.Fallo<DocumentoPorPagarDto>(ErroresFinanzas.NoExiste()) : Resultado.Correcto(await ArmarAsync(sesion.EmpresaId, d, cancelacion));
    }

    private async Task<DocumentoPorPagarDto> ArmarAsync(Guid empresaId, DocumentoPagarFila d, CancellationToken cancelacion)
    {
        var hoy = await zona.FechaLocalAsync(reloj.Ahora, cancelacion);
        var nombres = await terceros.NombresAsync(empresaId, [d.ProveedorId], cancelacion);
        var aplicaciones = await libro.AplicacionesDeAsync(empresaId, d.Id, cancelacion);
        return Documento(d, nombres.GetValueOrDefault(d.ProveedorId, string.Empty), hoy, [.. aplicaciones.Select(a => new AplicacionPorPagarDto(a.Id, a.Tipo, a.OrigenTipo, a.OrigenId, a.Importe, a.CreadoEn, a.CompensaAId))]);
    }

    /// <summary>Programa o quita la fecha de pago de un documento abierto (DN-19 A). No toca el saldo. Orden de bloqueos: candado del proveedor y luego el documento.</summary>
    public async Task<Resultado<DocumentoPorPagarDto>> ProgramarAsync(SesionActual sesion, Guid id, PeticionDeProgramacion datos, IReadOnlySet<string> campos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        ArgumentNullException.ThrowIfNull(campos);
        var actor = Actor.De(sesion);
        // BR-FIN-004: ninguna ruta acepta saldo ni otra cifra derivada; el lector JSON ignora lo desconocido, asi que se rechaza por nombre.
        var ajenos = campos.Where(c => !c.Equals("fechaProgramada", StringComparison.OrdinalIgnoreCase) && !c.Equals("version", StringComparison.OrdinalIgnoreCase)).ToList();
        if (ajenos.Count > 0)
        {
            return Resultado.Fallo<DocumentoPorPagarDto>(ErroresFinanzas.DatosInvalidos([.. ajenos.Select(c => new DetalleError(c, "No se acepta: solo fechaProgramada y version."))]));
        }

        if (datos.Version is null)
        {
            return Resultado.Fallo<DocumentoPorPagarDto>(ErroresFinanzas.DatoInvalido("version", "Es obligatoria."));
        }

        return await operacion.EjecutarAsync(
            async ct =>
            {
                var previo = await sql.PrimeroAsync(LibroDePorPagar.SeleccionDeDocumento + " AND id = @id AND sucursal_id = @s", LibroDePorPagar.MapaDeDocumento, ct, ("@e", actor.EmpresaId), ("@id", id), ("@s", actor.SucursalId));
                if (previo is null)
                {
                    return Resultado.Fallo<DocumentoPorPagarDto>(ErroresFinanzas.NoExiste());
                }

                var proveedor = await libro.BloquearProveedorAsync(actor.EmpresaId, previo.ProveedorId, ct);
                var d = await libro.BloquearDocumentoAsync(proveedor, id, ct);
                if (d is null)
                {
                    return Resultado.Fallo<DocumentoPorPagarDto>(ErroresFinanzas.NoExiste());
                }

                if (d.Version != datos.Version)
                {
                    return Resultado.Fallo<DocumentoPorPagarDto>(ErroresFinanzas.VersionObsoleta());
                }

                if (d.Estado != "abierto")
                {
                    return Resultado.Fallo<DocumentoPorPagarDto>(ErroresFinanzas.DocumentoPorPagarNoAbierto());
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE fin_documento_pagar SET fecha_programada = @fp, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e", ct,
                    Utiles.Origen(actor, reloj.Ahora).Con(("@fp", datos.FechaProgramada), ("@id", id), ("@e", actor.EmpresaId)));
                var nuevo = d with { FechaProgramada = datos.FechaProgramada, Version = d.Version + 1 };
                await registro.BitacoraAsync(
                    "fin_documento_pagar", id, "programar", new Dictionary<string, object?> { ["fecha_programada"] = Texto(d.FechaProgramada) }, new Dictionary<string, object?> { ["fecha_programada"] = Texto(datos.FechaProgramada) }, ct);
                await registro.EventoAsync(
                    actor, EventosDeFinanzas.DocumentoPagarProgramado,
                    new { documentoPorPagarId = id, proveedorId = d.ProveedorId, fechaProgramadaAnterior = d.FechaProgramada, fechaProgramada = datos.FechaProgramada }, ct);
                return Resultado.Correcto(await ArmarAsync(actor.EmpresaId, nuevo, ct));
            },
            cancelacion);
    }

    private static string? Texto(DateOnly? f) => f?.ToString("O", System.Globalization.CultureInfo.InvariantCulture);
}
