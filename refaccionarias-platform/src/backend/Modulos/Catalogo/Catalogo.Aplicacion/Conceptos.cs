using System.Data.Common;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;
using Plataforma.Catalogo.Contratos;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion;

public sealed record CodigoDto(Guid Id, string Codigo, string Tipo);

public sealed record ServicioDto(decimal? PrecioMinimo, int? DuracionEstimada);

public sealed record SustitutoDto(Guid Id, string Codigo, string Nombre);

/// <summary>
/// Un concepto (SPEC-CAT-001 §5.1). <c>CostoReferencia</c> solo viaja a quien tiene <c>cat.costo.consultar</c>: sin el permiso se omite del objeto,
/// no viene en nulo (§9). <c>Servicio</c>, <c>Sustituto</c> y <c>Coincidencia</c> se omiten cuando no aplican.
/// </summary>
public sealed record ConceptoDto(
    Guid Id,
    string Tipo,
    string Codigo,
    string Nombre,
    string? Descripcion,
    Guid? CategoriaId,
    Guid? MarcaId,
    Guid UnidadMedidaId,
    bool ManejaExistencias,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? CostoReferencia,
    string Estado,
    Guid? SustitutoId,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SustitutoDto? Sustituto,
    IReadOnlyList<CodigoDto> Codigos,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ServicioDto? Servicio,
    IReadOnlyList<Guid> ImpuestoIds,
    int Version,
    DateTimeOffset CreadoEn,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Coincidencia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? RevisionEstado = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PrecioDto? Precio = null);

public sealed record CodigoNuevo(string? Codigo, string? Tipo);

public sealed record ServicioNuevo(decimal? PrecioMinimo, int? DuracionEstimada);

/// <summary>Cuerpo de alta y de cambio de un concepto. En el cambio, un campo ausente no cambia; <c>codigos</c> e <c>impuestoIds</c> reemplazan el conjunto completo.</summary>
public sealed record PeticionDeConcepto(
    string? Tipo,
    string? Codigo,
    string? Nombre,
    string? Descripcion,
    Guid? CategoriaId,
    Guid? MarcaId,
    Guid? UnidadMedidaId,
    bool? ManejaExistencias,
    decimal? CostoReferencia,
    IReadOnlyList<CodigoNuevo>? Codigos,
    ServicioNuevo? Servicio,
    IReadOnlyList<Guid>? ImpuestoIds,
    string? Estado,
    Guid? SustitutoId,
    int? Version,
    [property: JsonIgnore] IReadOnlySet<string>? Presentes = null);

public sealed record CambioDeEstadoDeConcepto(string? Motivo, int? Version);

/// <summary>Filtros de <c>GET /cat/conceptos</c>.</summary>
public sealed record FiltroDeConceptos(string? Texto, string? Tipo, string? Estado, Guid? CategoriaId, Guid? MarcaId, string? Codigo, string? Revision = null);

/// <summary>Un renglón del historial de un concepto (FR-CAT-014).</summary>
public sealed record RenglonDeHistorial(
    Guid Id,
    DateTimeOffset CreadoEn,
    PersonaDto Usuario,
    string Tipo,
    string Campo,
    string? ValorAnterior,
    string? ValorNuevo,
    Guid? ListaPrecioId,
    string? Motivo);

public sealed record PersonaDto(Guid Id, string Nombre);

/// <summary>Lee conceptos con sus códigos, servicio, impuestos y sustituto. Compartido por la consulta, la edición y los contratos en proceso.</summary>
internal sealed class LectorDeConceptos(ComandosSql sql)
{
    private const string Columnas =
        "c.id, c.tipo, c.codigo, c.nombre, c.descripcion, c.categoria_id, c.marca_id, c.unidad_medida_id, c.maneja_existencias, c.costo_referencia, c.estado, c.sustituto_id, c.version, c.creado_en, s.codigo, s.nombre, c.revision_estado";

    private sealed record Fila(
        Guid Id, string Tipo, string Codigo, string Nombre, string? Descripcion, Guid? CategoriaId, Guid? MarcaId, Guid UnidadMedidaId, bool ManejaExistencias,
        decimal? Costo, string Estado, Guid? SustitutoId, int Version, DateTimeOffset CreadoEn, string? SustitutoCodigo, string? SustitutoNombre, string? Revision);

    private static Fila Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), Lectura.TextoONulo(l, 4), Lectura.GuidONulo(l, 5), Lectura.GuidONulo(l, 6), l.GetGuid(7),
        l.GetBoolean(8), Lectura.DecimalONulo(l, 9), l.GetString(10), Lectura.GuidONulo(l, 11), l.GetInt32(12), ComandosSql.Fecha(l, 13),
        Lectura.TextoONulo(l, 14), Lectura.TextoONulo(l, 15), Lectura.TextoONulo(l, 16));

    /// <summary>Los conceptos de la empresa con esos identificadores, en ese orden. Los que no existen o son de otra empresa no aparecen.</summary>
    public async Task<IReadOnlyList<ConceptoDto>> CargarAsync(
        Guid empresaId, IReadOnlyList<Guid> ids, bool verCosto, IReadOnlyDictionary<Guid, string>? coincidencias, CancellationToken ct)
    {
        if (ids.Count == 0)
        {
            return [];
        }

        var lista = Utiles.ListaDeParametros("@i", ids.Count);
        var parametros = Utiles.Parametros("@i", ids);
        var filas = (await sql.ListarAsync(
            $"SELECT {Columnas} FROM cat_concepto c LEFT JOIN cat_concepto s ON s.id = c.sustituto_id AND s.empresa_id = c.empresa_id WHERE c.empresa_id = @e AND c.id IN ({lista})",
            Mapa, ct, [("@e", empresaId), .. parametros])).ToDictionary(f => f.Id);
        var codigos = (await sql.ListarAsync(
            $"SELECT concepto_id, id, valor, tipo FROM cat_codigo WHERE empresa_id = @e AND concepto_id IN ({lista}) ORDER BY valor",
            l => (Concepto: l.GetGuid(0), Dto: new CodigoDto(l.GetGuid(1), l.GetString(2), l.GetString(3))), ct, [("@e", empresaId), .. parametros]))
            .ToLookup(x => x.Concepto, x => x.Dto);
        var servicios = (await sql.ListarAsync(
            $"SELECT concepto_id, precio_minimo, duracion_estimada_minutos FROM cat_servicio_detalle WHERE empresa_id = @e AND concepto_id IN ({lista})",
            l => (Concepto: l.GetGuid(0), Dto: new ServicioDto(Lectura.DecimalONulo(l, 1), Lectura.EnteroONulo(l, 2))), ct, [("@e", empresaId), .. parametros]))
            .ToDictionary(x => x.Concepto, x => x.Dto);
        var impuestos = (await sql.ListarAsync(
            $"SELECT concepto_id, impuesto_id FROM cat_concepto_impuesto WHERE empresa_id = @e AND concepto_id IN ({lista}) ORDER BY impuesto_id",
            l => (Concepto: l.GetGuid(0), Impuesto: l.GetGuid(1)), ct, [("@e", empresaId), .. parametros]))
            .ToLookup(x => x.Concepto, x => x.Impuesto);

        var resultado = new List<ConceptoDto>(ids.Count);
        foreach (var id in ids)
        {
            if (!filas.TryGetValue(id, out var f))
            {
                continue;
            }

            resultado.Add(new ConceptoDto(
                f.Id, f.Tipo, f.Codigo, f.Nombre, f.Descripcion, f.CategoriaId, f.MarcaId, f.UnidadMedidaId, f.ManejaExistencias,
                verCosto ? f.Costo : null, f.Estado, f.SustitutoId,
                f.SustitutoId is { } sid ? new SustitutoDto(sid, f.SustitutoCodigo ?? string.Empty, f.SustitutoNombre ?? string.Empty) : null,
                [.. codigos[id]], f.Tipo == "servicio" ? servicios.GetValueOrDefault(id) ?? new ServicioDto(null, null) : null, [.. impuestos[id]],
                f.Version, f.CreadoEn, coincidencias is not null && coincidencias.TryGetValue(id, out var c) ? c : null, f.Revision));
        }

        return resultado;
    }

    public async Task<ConceptoDto?> UnoAsync(Guid empresaId, Guid id, bool verCosto, CancellationToken ct) =>
        (await CargarAsync(empresaId, [id], verCosto, null, ct)) is { Count: > 0 } lista ? lista[0] : null;
}

/// <summary>Altas, cambios, baja y reactivación de conceptos (SPEC-CAT-001 §5.1, §6, §7; BR-CAT-001, 004, 005; DEC-115, DEC-116).</summary>
public sealed class AdministrarConceptos(
    IConexionOperacion operacion,
    ComandosSql sql,
    RegistroDeCambios registro,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    PermisosDelActor permisos,
    IEnumerable<IOperacionesDeConcepto> operaciones)
{
    private readonly LectorDeConceptos _lector = new(sql);

    private static readonly string[] Tipos = ["producto", "servicio", "concepto"];
    private static readonly string[] EstadosEditables = ["activo", "descontinuado", "sustituido"];

    public Task<Resultado<ConceptoDto>> CrearAsync(SesionActual sesion, PeticionDeConcepto datos, CancellationToken cancelacion) =>
        CrearAsync(sesion, datos, null, cancelacion);

    /// <summary>El alta, y con <paramref name="nota"/> la urgente de mostrador: el concepto nace «por revisar», con su sucursal de origen (SPEC-CAT-003 §4 y §6).</summary>
    internal Task<Resultado<ConceptoDto>> CrearAsync(SesionActual sesion, PeticionDeConcepto datos, string? nota, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
                var errores = new List<DetalleError>();
                var tipo = (datos.Tipo ?? string.Empty).Trim();
                if (!Tipos.Contains(tipo))
                {
                    errores.Add(new DetalleError("tipo", "Debe ser «producto», «servicio» o «concepto»."));
                }

                var codigo = Validacion.Texto("codigo", datos.Codigo, 50, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var descripcion = Validacion.TextoOpcional("descripcion", datos.Descripcion, 5000, errores);
                if (datos.UnidadMedidaId is null)
                {
                    errores.Add(new DetalleError("unidadMedidaId", "Es obligatoria."));
                }

                ValidarCosto(datos.CostoReferencia, errores);
                var codigos = ValidarCodigos(datos.Codigos, codigo, errores);
                if (datos.Servicio is not null && tipo != "servicio")
                {
                    errores.Add(new DetalleError("servicio", "Solo un servicio lleva este bloque."));
                }

                ValidarServicio(datos.Servicio, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (datos.CostoReferencia is not null && !verCosto)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.PermisoDenegado());
                }

                var manejaExistencias = datos.ManejaExistencias ?? (tipo == "producto");
                if (manejaExistencias && tipo != "producto")
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.SinExistencias());
                }

                var referencias = await ValidarReferenciasAsync(sesion.EmpresaId, datos.CategoriaId, datos.MarcaId, datos.UnidadMedidaId, datos.ImpuestoIds, ct);
                if (referencias is not null)
                {
                    return Resultado.Fallo<ConceptoDto>(referencias);
                }

                if (await ExistenteConElCodigoAsync(sesion.EmpresaId, codigo, ct) is { } existente)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ConceptoCodigoRepetido(existente));
                }

                if (await CodigoAjenoAsync(sesion.EmpresaId, codigos, null, ct) is { } repetido)
                {
                    return Resultado.Fallo<ConceptoDto>(repetido);
                }

                var id = identificadores.Nuevo();
                try
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, descripcion, categoria_id, marca_id, unidad_medida_id, maneja_existencias, costo_referencia, estado, revision_estado, alta_sucursal_id, "
                        + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @tipo, @cod, @nom, @des, @cat, @mar, @uni, @man, @costo, 'activo', @rev, @suc, " + Utiles.ValoresDeCreacion + ")",
                        ct,
                        Utiles.Origen(sesion, reloj.Ahora).Con(
                            ("@id", id), ("@e", sesion.EmpresaId), ("@tipo", tipo), ("@cod", codigo), ("@nom", nombre), ("@des", descripcion), ("@cat", datos.CategoriaId),
                            ("@mar", datos.MarcaId), ("@uni", datos.UnidadMedidaId), ("@man", manejaExistencias), ("@costo", datos.CostoReferencia),
                            ("@rev", nota is null ? null : "por_revisar"), ("@suc", nota is null ? null : sesion.SucursalId)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    var carrera = await ExistenteConElCodigoAsync(sesion.EmpresaId, codigo, ct);
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ConceptoCodigoRepetido(carrera ?? Guid.Empty));
                }

                var fallo = await EscribirDetalleAsync(sesion, id, tipo, datos.Servicio, codigos, datos.ImpuestoIds, true, ct);
                if (fallo is not null)
                {
                    return Resultado.Fallo<ConceptoDto>(fallo);
                }

                var creado = (await _lector.UnoAsync(sesion.EmpresaId, id, true, ct))!;
                var foto = Foto(creado);
                if (nota is not null)
                {
                    foto["revisionEstado"] = creado.RevisionEstado;
                    foto["nota"] = nota;
                }

                await registro.BitacoraAsync("cat_concepto", id, "alta", null, foto, ct);
                await registro.EventoAsync(sesion, EventosDeCatalogo.ConceptoCreado, await RegistroCompletoAsync(sesion, creado, nota is null ? null : sesion.SucursalId, ct), ct);
                return Resultado.Correcto(verCosto ? creado : creado with { CostoReferencia = null });
            },
            cancelacion);
    }

    public Task<Resultado<ConceptoDto>> EditarAsync(SesionActual sesion, Guid id, PeticionDeConcepto datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);

        // La cadena de sustitutos se lee con bloqueo, así que dos ediciones pueden caer en bloqueo mutuo: la perdedora se repite entera (DEC-139) y valida contra lo ya
        // confirmado. Dentro de la transacción de otro (filtro de idempotencia o importación) no repite aquí: lo hace su dueño.
        return ReintentoDeOperacion.EjecutarAsync(operacion, "cat.concepto.editar", (_, c) => operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.DatoInvalido("version", "Es obligatoria."));
                }

                var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
                if (await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto WHERE id = @i AND empresa_id = @e FOR UPDATE", ct, ("@i", id), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.NoExiste("Concepto"));
                }

                var actual = (await _lector.UnoAsync(sesion.EmpresaId, id, true, ct))!;
                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.VersionObsoleta("Concepto"));
                }

                var errores = new List<DetalleError>();
                var nombre = datos.Nombre is null ? actual.Nombre : Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var descripcion = Utiles.Presente(datos.Presentes, "descripcion") || datos.Descripcion is not null ? Validacion.TextoOpcional("descripcion", datos.Descripcion, 5000, errores) : actual.Descripcion;
                ValidarCosto(datos.CostoReferencia, errores);
                var codigos = datos.Codigos is null ? null : ValidarCodigos(datos.Codigos, actual.Codigo, errores);
                if (datos.Servicio is not null && actual.Tipo != "servicio")
                {
                    errores.Add(new DetalleError("servicio", "Solo un servicio lleva este bloque."));
                }

                ValidarServicio(datos.Servicio, errores);
                if (datos.Estado is not null && !EstadosEditables.Contains(datos.Estado))
                {
                    errores.Add(new DetalleError("estado", "Debe ser «activo», «descontinuado» o «sustituido»; «inactivo» solo con /desactivar."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (datos.CostoReferencia is not null && !verCosto)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.PermisoDenegado());
                }

                if (actual.Estado == "inactivo" && datos.Estado is not null)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ConceptoTransicion("cambiar el estado de", actual.Estado));
                }

                var manejaExistencias = datos.ManejaExistencias ?? actual.ManejaExistencias;
                if (manejaExistencias && actual.Tipo != "producto")
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.SinExistencias());
                }

                var unidad = datos.UnidadMedidaId ?? actual.UnidadMedidaId;
                var referencias = await ValidarReferenciasAsync(
                    sesion.EmpresaId, datos.CategoriaId, datos.MarcaId, unidad == actual.UnidadMedidaId ? null : unidad, datos.ImpuestoIds, ct);
                if (referencias is not null)
                {
                    return Resultado.Fallo<ConceptoDto>(referencias);
                }

                if (unidad != actual.UnidadMedidaId)
                {
                    foreach (var fuente in operaciones)
                    {
                        if (await fuente.TieneOperacionesAsync(sesion.EmpresaId, id, ct))
                        {
                            return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.CambioDeUnidadConOperaciones());
                        }
                    }
                }

                var estado = datos.Estado ?? actual.Estado;
                Guid? sustituto = actual.SustitutoId;
                if (estado == "sustituido")
                {
                    sustituto = datos.SustitutoId ?? actual.SustitutoId;
                    if (sustituto is null)
                    {
                        return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.SustitutoRequerido());
                    }

                    if (sustituto != actual.SustitutoId && !await SustitutoValidoAsync(sesion.EmpresaId, id, sustituto.Value, ct))
                    {
                        return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.SustitutoNoValido());
                    }
                }
                else
                {
                    if (datos.SustitutoId is not null)
                    {
                        return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.DatoInvalido("sustitutoId", "Solo un concepto «sustituido» lleva sustituto."));
                    }

                    sustituto = null;
                }

                // Un campo con null explícito se borra; sin el permiso del costo, un null no lo borra (quien no lo ve no lo cambia).
                var categoria = Utiles.Presente(datos.Presentes, "categoriaId") ? datos.CategoriaId : datos.CategoriaId ?? actual.CategoriaId;
                var marca = Utiles.Presente(datos.Presentes, "marcaId") ? datos.MarcaId : datos.MarcaId ?? actual.MarcaId;
                var costo = Utiles.Presente(datos.Presentes, "costoReferencia") && verCosto ? datos.CostoReferencia : datos.CostoReferencia ?? actual.CostoReferencia;
                _ = await sql.EjecutarAsync(
                    "UPDATE cat_concepto SET nombre = @nom, descripcion = @des, categoria_id = @cat, marca_id = @mar, unidad_medida_id = @uni, maneja_existencias = @man, "
                    + "costo_referencia = @costo, estado = @est, sustituto_id = @sus, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
                    ct,
                    Utiles.Origen(sesion, reloj.Ahora).Con(
                        ("@nom", nombre), ("@des", descripcion), ("@cat", categoria), ("@mar", marca), ("@uni", unidad), ("@man", manejaExistencias), ("@costo", costo),
                        ("@est", estado), ("@sus", sustituto), ("@id", id), ("@e", sesion.EmpresaId)));

                var fallo = await EscribirDetalleAsync(sesion, id, actual.Tipo, datos.Servicio, codigos, datos.ImpuestoIds, false, ct, actual);
                if (fallo is not null)
                {
                    return Resultado.Fallo<ConceptoDto>(fallo);
                }

                var cambiado = (await _lector.UnoAsync(sesion.EmpresaId, id, true, ct))!;
                await RegistrarCambioAsync(id, actual, cambiado, "cambio", null, ct);
                await registro.EventoAsync(sesion, EventosDeCatalogo.ConceptoActualizado, ResumenDeEvento(cambiado), ct);
                return Resultado.Correcto(verCosto ? cambiado : cambiado with { CostoReferencia = null });
            },
            c), null, cancelacion);
    }

    public Task<Resultado<ConceptoDto>> DesactivarAsync(SesionActual sesion, Guid id, CambioDeEstadoDeConcepto datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return CambiarActivoAsync(sesion, id, datos, "inactivo", "desactivar", cancelacion);
    }

    public Task<Resultado<ConceptoDto>> ReactivarAsync(SesionActual sesion, Guid id, CambioDeEstadoDeConcepto datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return CambiarActivoAsync(sesion, id, datos, "activo", "reactivar", cancelacion);
    }

    private Task<Resultado<ConceptoDto>> CambiarActivoAsync(
        SesionActual sesion, Guid id, CambioDeEstadoDeConcepto datos, string nuevoEstado, string accion, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                if (datos.Version is null)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.DatoInvalido("version", "Es obligatoria."));
                }

                if (nuevoEstado == "inactivo" && string.IsNullOrWhiteSpace(datos.Motivo))
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.MotivoRequerido());
                }

                var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct);
                if (await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto WHERE id = @i AND empresa_id = @e FOR UPDATE", ct, ("@i", id), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.NoExiste("Concepto"));
                }

                var actual = (await _lector.UnoAsync(sesion.EmpresaId, id, true, ct))!;
                if (actual.Version != datos.Version)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.VersionObsoleta("Concepto"));
                }

                if ((nuevoEstado == "inactivo") == (actual.Estado == "inactivo"))
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ConceptoTransicion(accion, actual.Estado));
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE cat_concepto SET estado = @est, sustituto_id = NULL, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
                    ct, Utiles.Origen(sesion, reloj.Ahora).Con(("@est", nuevoEstado), ("@id", id), ("@e", sesion.EmpresaId)));
                var cambiado = (await _lector.UnoAsync(sesion.EmpresaId, id, true, ct))!;
                var motivo = string.IsNullOrWhiteSpace(datos.Motivo) ? null : datos.Motivo.Trim();
                await registro.BitacoraAsync(
                    "cat_concepto", id, accion,
                    new Dictionary<string, object?> { ["estado"] = actual.Estado },
                    new Dictionary<string, object?> { ["estado"] = nuevoEstado, ["motivo"] = motivo }, ct);
                await registro.EventoAsync(sesion, EventosDeCatalogo.ConceptoActualizado, ResumenDeEvento(cambiado), ct);
                return Resultado.Correcto(verCosto ? cambiado : cambiado with { CostoReferencia = null });
            },
            cancelacion);

    private async Task RegistrarCambioAsync(Guid id, ConceptoDto antes, ConceptoDto despues, string accion, string? motivo, CancellationToken ct)
    {
        var (anteriores, nuevos) = RegistroDeCambios.Diferencia(Foto(antes), Foto(despues));
        if (nuevos.Remove("costoReferencia", out var costoNuevo))
        {
            var costoAnterior = anteriores["costoReferencia"];
            _ = anteriores.Remove("costoReferencia");
            await registro.BitacoraAsync(
                "cat_concepto", id, "costo", new Dictionary<string, object?> { ["costoReferencia"] = costoAnterior }, new Dictionary<string, object?> { ["costoReferencia"] = costoNuevo }, ct);
        }

        if (nuevos.Count > 0)
        {
            if (motivo is not null)
            {
                nuevos["motivo"] = motivo;
            }

            await registro.BitacoraAsync("cat_concepto", id, accion, anteriores, nuevos, ct);
        }
    }

    private static Dictionary<string, object?> Foto(ConceptoDto c) => new()
    {
        ["tipo"] = c.Tipo,
        ["codigo"] = c.Codigo,
        ["nombre"] = c.Nombre,
        ["descripcion"] = c.Descripcion,
        ["categoriaId"] = c.CategoriaId,
        ["marcaId"] = c.MarcaId,
        ["unidadMedidaId"] = c.UnidadMedidaId,
        ["manejaExistencias"] = c.ManejaExistencias,
        ["costoReferencia"] = c.CostoReferencia,
        ["estado"] = c.Estado,
        ["sustitutoId"] = c.SustitutoId,
        ["codigos"] = string.Join(";", c.Codigos.OrderBy(x => x.Codigo, StringComparer.Ordinal).Select(x => $"{x.Tipo}:{x.Codigo}")),
        ["impuestoIds"] = string.Join(";", c.ImpuestoIds.Order()),
        ["servicio"] = c.Servicio is null ? null : $"{c.Servicio.PrecioMinimo}|{c.Servicio.DuracionEstimada}",
    };

    private static object ResumenDeEvento(ConceptoDto c) => new { c.Id, c.Tipo, c.Codigo, c.Nombre, c.Estado, c.Version };

    /// <summary>
    /// El cuerpo de <c>cat.concepto.creado</c>: el registro entero con sus filas, la marca y la sucursal de origen, para que el central lo escriba sin preguntar
    /// (SPEC-SYN-002 §7.3 y §13.3). Lleva el costo: viaja entre servidores, no a usuarios. Se completa sin subir la versión.
    /// </summary>
    private async Task<object> RegistroCompletoAsync(SesionActual sesion, ConceptoDto c, Guid? altaSucursalId, CancellationToken ct)
    {
        var impuestos = await sql.ListarAsync(
            "SELECT id, impuesto_id FROM cat_concepto_impuesto WHERE empresa_id = @e AND concepto_id = @c ORDER BY impuesto_id",
            l => new { Id = l.GetGuid(0), ImpuestoId = l.GetGuid(1) }, ct, ("@e", sesion.EmpresaId), ("@c", c.Id));
        return new
        {
            c.Id,
            sesion.EmpresaId,
            sesion.SucursalId,
            c.Tipo,
            c.Codigo,
            c.Nombre,
            c.Descripcion,
            c.CategoriaId,
            c.MarcaId,
            c.UnidadMedidaId,
            c.ManejaExistencias,
            c.CostoReferencia,
            c.Estado,
            c.SustitutoId,
            c.RevisionEstado,
            AltaSucursalId = altaSucursalId,
            c.Codigos,
            Impuestos = impuestos,
            c.Servicio,
            c.Version,
            c.CreadoEn,
        };
    }

    private static void ValidarCosto(decimal? costo, List<DetalleError> errores)
    {
        if (costo is { } c && (c < 0m || Math.Round(c, 4) != c || c > 9_999_999_999.9999m))
        {
            errores.Add(new DetalleError("costoReferencia", "No puede ser negativo ni llevar más de cuatro decimales."));
        }
    }

    private static void ValidarServicio(ServicioNuevo? servicio, List<DetalleError> errores)
    {
        if (servicio is null)
        {
            return;
        }

        if (servicio.PrecioMinimo is { } minimo && (minimo < 0m || Math.Round(minimo, 2) != minimo))
        {
            errores.Add(new DetalleError("servicio.precioMinimo", "No puede ser negativo y admite dos decimales."));
        }

        if (servicio.DuracionEstimada is { } minutos && minutos <= 0)
        {
            errores.Add(new DetalleError("servicio.duracionEstimada", "Se expresa en minutos y es mayor que cero (DEC-116 punto 8)."));
        }
    }

    private static List<(string Codigo, string Tipo)> ValidarCodigos(IReadOnlyList<CodigoNuevo>? entrada, string codigoInterno, List<DetalleError> errores)
    {
        var resultado = new List<(string, string)>();
        var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { codigoInterno };
        foreach (var (c, i) in (entrada ?? []).Select((c, i) => (c, i)))
        {
            var valor = Validacion.Texto($"codigos[{i}].codigo", c.Codigo, 50, errores);
            var tipo = (c.Tipo ?? string.Empty).Trim();
            if (tipo is not ("barras" or "secundario"))
            {
                errores.Add(new DetalleError($"codigos[{i}].tipo", "Debe ser «barras» o «secundario»."));
            }

            if (valor.Length > 0 && !vistos.Add(valor))
            {
                errores.Add(new DetalleError($"codigos[{i}].codigo", "Se repite en la misma petición."));
            }

            resultado.Add((valor, tipo));
        }

        return resultado;
    }

    private async Task<ErrorRegla?> ValidarReferenciasAsync(
        Guid empresaId, Guid? categoriaId, Guid? marcaId, Guid? unidadId, IReadOnlyList<Guid>? impuestoIds, CancellationToken ct)
    {
        if (categoriaId is { } c && await sql.ContarAsync("SELECT COUNT(*) FROM cat_categoria WHERE id = @i AND empresa_id = @e AND activo = 1", ct, ("@i", c), ("@e", empresaId)) == 0)
        {
            return ErroresCatalogo.ReferenciaNoValida("categoriaId");
        }

        if (marcaId is { } m && await sql.ContarAsync("SELECT COUNT(*) FROM cat_marca WHERE id = @i AND empresa_id = @e AND activo = 1", ct, ("@i", m), ("@e", empresaId)) == 0)
        {
            return ErroresCatalogo.ReferenciaNoValida("marcaId");
        }

        if (unidadId is { } u && await sql.ContarAsync("SELECT COUNT(*) FROM cat_unidad_medida WHERE id = @i AND empresa_id = @e AND activo = 1", ct, ("@i", u), ("@e", empresaId)) == 0)
        {
            return ErroresCatalogo.ReferenciaNoValida("unidadMedidaId");
        }

        foreach (var impuesto in (impuestoIds ?? []).Distinct())
        {
            if (await sql.ContarAsync("SELECT COUNT(*) FROM cat_impuesto WHERE id = @i AND empresa_id = @e AND activo = 1", ct, ("@i", impuesto), ("@e", empresaId)) == 0)
            {
                return ErroresCatalogo.ReferenciaNoValida("impuestoIds");
            }
        }

        return null;
    }

    private async Task<Guid?> ExistenteConElCodigoAsync(Guid empresaId, string codigo, CancellationToken ct)
    {
        var filas = await sql.ListarAsync("SELECT id FROM cat_concepto WHERE empresa_id = @e AND codigo = @c", l => l.GetGuid(0), ct, ("@e", empresaId), ("@c", codigo));
        return filas.Count > 0 ? filas[0] : null;
    }

    /// <summary>Un código de barras o secundario que ya es de otro concepto de la empresa (FR-CAT-003).</summary>
    private async Task<ErrorRegla?> CodigoAjenoAsync(Guid empresaId, IReadOnlyList<(string Codigo, string Tipo)> codigos, Guid? propio, CancellationToken ct)
    {
        foreach (var (codigo, _) in codigos)
        {
            var filas = await sql.ListarAsync(
                "SELECT concepto_id FROM cat_codigo WHERE empresa_id = @e AND valor = @v", l => l.GetGuid(0), ct, ("@e", empresaId), ("@v", codigo));
            if (filas.Count > 0 && filas[0] != propio)
            {
                return ErroresCatalogo.CodigoRepetido(codigo, filas[0]);
            }
        }

        return null;
    }

    private async Task<bool> SustitutoValidoAsync(Guid empresaId, Guid conceptoId, Guid sustitutoId, CancellationToken ct)
    {
        if (sustitutoId == conceptoId)
        {
            return false;
        }

        // La cadena se lee con bloqueo: es la lectura vigente y retiene cada eslabón hasta confirmar. Dos ediciones que cerrarían un ciclo entre las dos se esperan una a la
        // otra; la base detecta el bloqueo mutuo, revierte una y al repetirse ya ve la cadena confirmada.
        var cursor = (Guid?)sustitutoId;
        for (var paso = 0; paso < 100 && cursor is { } actual; paso++)
        {
            if (actual == conceptoId)
            {
                return false;
            }

            var filas = await sql.ListarAsync(
                "SELECT estado, sustituto_id FROM cat_concepto WHERE id = @i AND empresa_id = @e FOR UPDATE", l => (Estado: l.GetString(0), Sustituto: Lectura.GuidONulo(l, 1)), ct, ("@i", actual), ("@e", empresaId));
            if (filas.Count == 0 || (paso == 0 && filas[0].Estado == "inactivo"))
            {
                return false;
            }

            cursor = filas[0].Sustituto;
        }

        return true;
    }

    private async Task<ErrorRegla?> EscribirDetalleAsync(
        SesionActual sesion, Guid id, string tipo, ServicioNuevo? servicio, IReadOnlyList<(string Codigo, string Tipo)>? codigos, IReadOnlyList<Guid>? impuestoIds,
        bool esAlta, CancellationToken ct, ConceptoDto? actual = null)
    {
        var origen = Utiles.Origen(sesion, reloj.Ahora);
        if (tipo == "servicio" && (esAlta || servicio is not null))
        {
            if (esAlta || actual?.Servicio is null)
            {
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO cat_servicio_detalle (id, empresa_id, concepto_id, precio_minimo, duracion_estimada_minutos, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @pm, @du, {Utiles.ValoresDeCreacion})",
                    ct, origen.Con(("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@c", id), ("@pm", servicio?.PrecioMinimo), ("@du", servicio?.DuracionEstimada)));
            }
            else
            {
                _ = await sql.EjecutarAsync(
                    $"UPDATE cat_servicio_detalle SET precio_minimo = @pm, duracion_estimada_minutos = @du, {Utiles.AsignacionDeCambio} WHERE concepto_id = @c AND empresa_id = @e",
                    ct, origen.Con(("@pm", servicio!.PrecioMinimo ?? actual.Servicio.PrecioMinimo), ("@du", servicio.DuracionEstimada ?? actual.Servicio.DuracionEstimada), ("@c", id), ("@e", sesion.EmpresaId)));
            }
        }

        if (codigos is not null)
        {
            _ = await sql.EjecutarAsync("DELETE FROM cat_codigo WHERE concepto_id = @c AND empresa_id = @e", ct, ("@c", id), ("@e", sesion.EmpresaId));
            if (await CodigoAjenoAsync(sesion.EmpresaId, codigos, id, ct) is { } repetido)
            {
                return repetido;
            }

            foreach (var (codigo, tipoCodigo) in codigos)
            {
                try
                {
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @v, @t, {Utiles.ValoresDeCreacion})",
                        ct, origen.Con(("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@c", id), ("@v", codigo), ("@t", tipoCodigo)));
                }
                catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
                {
                    return ErroresCatalogo.CodigoRepetido(codigo, Guid.Empty);
                }
            }
        }

        if (impuestoIds is not null)
        {
            _ = await sql.EjecutarAsync("DELETE FROM cat_concepto_impuesto WHERE concepto_id = @c AND empresa_id = @e", ct, ("@c", id), ("@e", sesion.EmpresaId));
            foreach (var impuesto in impuestoIds.Distinct())
            {
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO cat_concepto_impuesto (id, empresa_id, concepto_id, impuesto_id, {Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @c, @i, {Utiles.ValoresDeCreacion})",
                    ct, origen.Con(("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@c", id), ("@i", impuesto)));
            }
        }

        return null;
    }
}

/// <summary>Consultas de conceptos: lista con búsqueda (FR-CAT-016, §6.3), uno, e historial (FR-CAT-014).</summary>
public sealed partial class ConsultarConceptos(
    ComandosSql sql,
    PermisosDelActor permisos,
    IEnumerable<IFuenteBusqueda> fuentes,
    IConsultaDeHistorial historial,
    IUsuarios usuarios)
{
    private const int TopeDeTexto = 1000;
    private const int BloqueDeHistorial = 500;
    private readonly LectorDeConceptos _lector = new(sql);

    [GeneratedRegex(@"[^\p{L}\p{N}]")]
    private static partial Regex NoAlfanumerico();

    public async Task<Resultado<PaginaDeDatos<ConceptoDto>>> ListarAsync(
        SesionActual sesion, FiltroDeConceptos filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        var errores = new List<DetalleError>();
        if (filtro.Tipo is not null && filtro.Tipo is not ("producto" or "servicio" or "concepto"))
        {
            errores.Add(new DetalleError("tipo", "No es un tipo de concepto."));
        }

        if (filtro.Estado is not null && filtro.Estado is not ("activo" or "descontinuado" or "sustituido" or "inactivo" or FiltroDeEstado.Todos))
        {
            errores.Add(new DetalleError("estado", "No es un estado de concepto: «activo», «descontinuado», «sustituido», «inactivo» o «todos»."));
        }

        if (filtro.Revision is not null && filtro.Revision is not ("por_revisar" or "adoptado" or "unido"))
        {
            errores.Add(new DetalleError("revision", "No es un estado de revisión."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<PaginaDeDatos<ConceptoDto>>(ErroresCatalogo.DatosInvalidos(errores));
        }

        var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, cancelacion);
        var (condiciones, parametros) = Filtros(sesion.EmpresaId, filtro);
        var texto = filtro.Texto?.Trim();
        if (string.IsNullOrEmpty(texto))
        {
            var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto c WHERE " + condiciones, cancelacion, parametros);
            var idsPagina = await sql.ListarAsync(
                "SELECT c.id FROM cat_concepto c WHERE " + condiciones + " ORDER BY c.nombre, c.id LIMIT @t OFFSET @s", l => l.GetGuid(0), cancelacion,
                [.. parametros, ("@t", pagina.Tamano), ("@s", pagina.Saltar)]);
            return Resultado.Correcto(new PaginaDeDatos<ConceptoDto>(await _lector.CargarAsync(sesion.EmpresaId, idsPagina, verCosto, null, cancelacion), pagina.Pagina, pagina.Tamano, total));
        }

        // Búsqueda: código interno exacto, código de barras o secundario exacto, texto y, al final, las fuentes de las extensiones.
        var orden = new List<Guid>();
        var coincidencias = new Dictionary<Guid, string>();
        foreach (var (id, tipo) in await sql.ListarAsync(
            "SELECT c.id, 'codigoInterno' FROM cat_concepto c WHERE " + condiciones + " AND c.codigo = @q "
            + "UNION ALL SELECT c.id, CASE k.tipo WHEN 'barras' THEN 'codigoBarras' ELSE 'codigoSecundario' END FROM cat_codigo k JOIN cat_concepto c ON c.id = k.concepto_id "
            + "WHERE " + condiciones + " AND k.valor = @q AND k.empresa_id = @e",
            l => (l.GetGuid(0), l.GetString(1)), cancelacion, [.. parametros, ("@q", texto)]))
        {
            if (coincidencias.TryAdd(id, tipo))
            {
                orden.Add(id);
            }
        }

        var exactos = orden.Count;
        var excluir = exactos == 0 ? string.Empty : $" AND c.id NOT IN ({Utiles.ListaDeParametros("@x", exactos)})";
        var parametrosTexto = Utiles.Parametros("@x", orden);
        var (consultaTexto, parametrosDeTexto) = ConsultaDeTexto(texto);
        var baseTexto = condiciones + excluir + consultaTexto;
        var comunes = new List<(string, object?)>([.. parametros, .. parametrosTexto, .. parametrosDeTexto]);
        var totalTexto = parametrosDeTexto.Length == 0 && consultaTexto.Length == 0
            ? 0
            : (int)await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto c WHERE " + baseTexto, cancelacion, [.. comunes]);
        if (totalTexto > 0)
        {
            var limite = (int)Math.Min(TopeDeTexto, (long)pagina.Saltar + pagina.Tamano);
            var ordenTexto = parametrosDeTexto.Any(p => p.Item1 == "@ft") ? "MATCH(c.nombre, c.descripcion) AGAINST (@ft IN BOOLEAN MODE) DESC, c.nombre, c.id" : "c.nombre, c.id";
            foreach (var id in await sql.ListarAsync(
                "SELECT c.id FROM cat_concepto c WHERE " + baseTexto + " ORDER BY " + ordenTexto + " LIMIT @lim", l => l.GetGuid(0), cancelacion,
                [.. comunes, ("@lim", limite)]))
            {
                orden.Add(id);
                coincidencias[id] = "texto";
            }
        }

        var totalFuentes = 0;
        foreach (var fuente in fuentes)
        {
            var aportados = (await fuente.BuscarAsync(sesion.EmpresaId, texto, TopeDeTexto, cancelacion)).Select(c => c.ConceptoId).Distinct().Where(id => !coincidencias.ContainsKey(id)).ToList();
            if (aportados.Count == 0)
            {
                continue;
            }

            var validos = await sql.ListarAsync(
                $"SELECT c.id FROM cat_concepto c WHERE {condiciones} AND c.id IN ({Utiles.ListaDeParametros("@f", aportados.Count)})", l => l.GetGuid(0), cancelacion,
                [.. parametros, .. Utiles.Parametros("@f", aportados)]);
            foreach (var id in validos.Where(id => coincidencias.TryAdd(id, fuente.Nombre)))
            {
                orden.Add(id);
                totalFuentes++;
            }
        }

        var pagina1 = orden.Skip(pagina.Saltar).Take(pagina.Tamano).ToList();
        return Resultado.Correcto(new PaginaDeDatos<ConceptoDto>(
            await _lector.CargarAsync(sesion.EmpresaId, pagina1, verCosto, coincidencias, cancelacion), pagina.Pagina, pagina.Tamano, exactos + totalTexto + totalFuentes));
    }

    public async Task<Resultado<ConceptoDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, cancelacion);
        return await _lector.UnoAsync(sesion.EmpresaId, id, verCosto, cancelacion) is { } c ? Resultado.Correcto(c) : Resultado.Fallo<ConceptoDto>(ErroresCatalogo.NoExiste("Concepto"));
    }

    /// <summary>Historial del concepto: cada campo que cambió, con su valor anterior y el nuevo. El costo solo con <c>cat.costo.consultar</c>.</summary>
    public async Task<Resultado<PaginaDeDatos<RenglonDeHistorial>>> HistorialAsync(
        SesionActual sesion, Guid id, DateTimeOffset? desde, DateTimeOffset? hasta, string? tipo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        if (tipo is not null && tipo is not ("concepto" or "costo" or "precio"))
        {
            return Resultado.Fallo<PaginaDeDatos<RenglonDeHistorial>>(ErroresCatalogo.DatoInvalido("tipo", "Debe ser «concepto», «costo» o «precio»."));
        }

        if (await sql.ContarAsync("SELECT COUNT(*) FROM cat_concepto WHERE id = @i AND empresa_id = @e", cancelacion, ("@i", id), ("@e", sesion.EmpresaId)) == 0)
        {
            return Resultado.Fallo<PaginaDeDatos<RenglonDeHistorial>>(ErroresCatalogo.NoExiste("Concepto"));
        }

        var verCosto = await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, cancelacion);
        // Se filtra antes de paginar y de contar. Sin filtro que aplicar, la bitácora pagina; con él, se recorre toda la del concepto.
        IReadOnlyList<RegistroDeHistorial> registros;
        int total;
        if (tipo is null && verCosto)
        {
            (registros, total) = await historial.ListarAsync(sesion.EmpresaId, "cat_concepto", id, desde, hasta, pagina.Saltar, pagina.Tamano, cancelacion);
        }
        else
        {
            var visibles = new List<RegistroDeHistorial>();
            var vistos = new HashSet<Guid>();
            IReadOnlyList<RegistroDeHistorial> bloque;
            var saltar = 0;
            do
            {
                (bloque, _) = await historial.ListarAsync(sesion.EmpresaId, "cat_concepto", id, desde, hasta, saltar, BloqueDeHistorial, cancelacion);
                visibles.AddRange(bloque.Where(r => vistos.Add(r.Id) && (tipo is null || tipo == ClaseDe(r.Accion)) && (verCosto || ClaseDe(r.Accion) != "costo")));
                saltar += BloqueDeHistorial;
            }
            while (bloque.Count == BloqueDeHistorial);

            total = visibles.Count;
            registros = [.. visibles.Skip(pagina.Saltar).Take(pagina.Tamano)];
        }

        var nombres = await usuarios.ObtenerAsync(registros.Where(r => r.UsuarioId is not null).Select(r => r.UsuarioId!.Value), cancelacion);
        var renglones = new List<RenglonDeHistorial>();
        foreach (var r in registros)
        {
            var persona = r.UsuarioId is { } u && nombres.TryGetValue(u, out var n) ? new PersonaDto(n.Id, n.Nombre) : new PersonaDto(Guid.Empty, "Sistema");
            var clase = ClaseDe(r.Accion);
            var esPrecio = clase == "precio";
            var motivo = r.ValoresNuevos is { ValueKind: JsonValueKind.Object } vn && vn.TryGetProperty("motivo", out var m) && m.ValueKind == JsonValueKind.String ? m.GetString() : null;
            Guid? lista = r.ValoresNuevos is { ValueKind: JsonValueKind.Object } vl && vl.TryGetProperty("listaPrecioId", out var lp) && lp.TryGetGuid(out var g) ? g : null;
            var campos = (r.ValoresNuevos is { ValueKind: JsonValueKind.Object } nuevos ? nuevos.EnumerateObject().Select(p => p.Name) : [])
                .Concat(r.ValoresAnteriores is { ValueKind: JsonValueKind.Object } anteriores ? anteriores.EnumerateObject().Select(p => p.Name) : [])
                .Distinct().Where(c => c is not ("motivo" or "listaPrecioId") && (verCosto || c != "costoReferencia"));
            foreach (var campo in campos)
            {
                renglones.Add(new RenglonDeHistorial(
                    r.Id, r.CreadoEn, persona, clase, campo, Valor(r.ValoresAnteriores, campo), Valor(r.ValoresNuevos, campo), esPrecio ? lista : null, motivo));
            }
        }

        return Resultado.Correcto(new PaginaDeDatos<RenglonDeHistorial>(renglones, pagina.Pagina, pagina.Tamano, total));
    }

    private static string ClaseDe(string accion) =>
        accion.StartsWith("precio", StringComparison.Ordinal) ? "precio" : accion == "costo" ? "costo" : "concepto";

    private static string? Valor(JsonElement? json, string campo) =>
        json is { ValueKind: JsonValueKind.Object } o && o.TryGetProperty(campo, out var v) && v.ValueKind != JsonValueKind.Null
            ? (v.ValueKind == JsonValueKind.String ? v.GetString() : v.GetRawText())
            : null;

    private static (string Condiciones, (string, object?)[] Parametros) Filtros(Guid empresaId, FiltroDeConceptos f)
    {
        var condiciones = "c.empresa_id = @e";
        var parametros = new List<(string, object?)> { ("@e", empresaId) };
        if (f.Tipo is not null)
        {
            condiciones += " AND c.tipo = @tipo";
            parametros.Add(("@tipo", f.Tipo));
        }

        // Sin estado, los no inactivos (lo de siempre); con «todos» (IT-870), sin condición de estado.
        if (f.Estado is null)
        {
            condiciones += " AND c.estado <> 'inactivo'";
        }
        else if (f.Estado != FiltroDeEstado.Todos)
        {
            condiciones += " AND c.estado = @estado";
            parametros.Add(("@estado", f.Estado));
        }

        if (f.Revision is not null)
        {
            condiciones += " AND c.revision_estado = @rev";
            parametros.Add(("@rev", f.Revision));
        }

        if (f.CategoriaId is { } cat)
        {
            condiciones += " AND c.categoria_id = @cat";
            parametros.Add(("@cat", cat));
        }

        if (f.MarcaId is { } mar)
        {
            condiciones += " AND c.marca_id = @mar";
            parametros.Add(("@mar", mar));
        }

        if (!string.IsNullOrWhiteSpace(f.Codigo))
        {
            condiciones += " AND c.codigo = @codigo";
            parametros.Add(("@codigo", f.Codigo.Trim()));
        }

        return (condiciones, [.. parametros]);
    }

    /// <summary>
    /// Condición de texto: las palabras de tres letras o más van al índice de texto completo (prefijo, todas obligatorias) y las más cortas se
    /// buscan con <c>LIKE</c>, porque el índice no las guarda.
    /// </summary>
    internal static (string Condicion, (string, object?)[] Parametros) ConsultaDeTexto(string texto)
    {
        var palabras = TextoDeBusqueda.Normalizar(texto).Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(p => NoAlfanumerico().Replace(p, string.Empty)).Where(p => p.Length > 0).ToList();
        if (palabras.Count == 0)
        {
            return (string.Empty, []);
        }

        var parametros = new List<(string, object?)>();
        var condicion = string.Empty;
        var largas = palabras.Where(p => p.Length >= 3).ToList();
        if (largas.Count > 0)
        {
            condicion += " AND MATCH(c.nombre, c.descripcion) AGAINST (@ft IN BOOLEAN MODE)";
            parametros.Add(("@ft", string.Join(' ', largas.Select(p => "+" + p + "*"))));
        }

        foreach (var (p, i) in palabras.Where(p => p.Length < 3).Select((p, i) => (p, i)))
        {
            condicion += $" AND (c.nombre LIKE @l{i} OR c.descripcion LIKE @l{i})";
            parametros.Add(("@l" + i, "%" + Utiles.EscaparLike(p) + "%"));
        }

        return (condicion, [.. parametros]);
    }
}

/// <summary>Los contratos en proceso de conceptos (<see cref="IConceptos"/>) para los módulos que los consultan.</summary>
public sealed class ConceptosEnProceso(ComandosSql sql) : IConceptos
{
    private const string Seleccion =
        "SELECT id, tipo, codigo, nombre, estado, maneja_existencias, unidad_medida_id, sustituto_id, costo_referencia, categoria_id, marca_id, "
        + "(SELECT u.clave FROM cat_unidad_medida u WHERE u.id = unidad_medida_id AND u.empresa_id = @e), (SELECT u.nombre FROM cat_unidad_medida u WHERE u.id = unidad_medida_id AND u.empresa_id = @e), "
        + "(SELECT m.nombre FROM cat_marca m WHERE m.id = marca_id AND m.empresa_id = @e), "
        + "(SELECT k.nombre FROM cat_categoria k WHERE k.id = categoria_id AND k.empresa_id = @e) "
        + "FROM cat_concepto WHERE empresa_id = @e AND ";

    private static ConceptoResumen Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetString(4), l.GetBoolean(5), l.GetGuid(6), Lectura.GuidONulo(l, 7), Lectura.DecimalONulo(l, 8), Lectura.GuidONulo(l, 9), Lectura.GuidONulo(l, 10), l.IsDBNull(11) ? null : l.GetString(11), l.IsDBNull(12) ? null : l.GetString(12), l.IsDBNull(13) ? null : l.GetString(13), l.IsDBNull(14) ? null : l.GetString(14));

    public async Task<ConceptoResumen?> ObtenerAsync(Guid empresaId, Guid conceptoId, CancellationToken cancelacion) =>
        await sql.PrimeroAsync(Seleccion + "id = @i", Mapa, cancelacion, ("@e", empresaId), ("@i", conceptoId));

    public async Task<ConceptoResumen?> BuscarPorCodigoAsync(Guid empresaId, string codigo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(codigo);
        return await sql.PrimeroAsync(Seleccion + "codigo = @c", Mapa, cancelacion, ("@e", empresaId), ("@c", codigo))
            ?? await sql.PrimeroAsync(
                Seleccion + "id = (SELECT concepto_id FROM cat_codigo WHERE empresa_id = @e AND valor = @c)", Mapa, cancelacion, ("@e", empresaId), ("@c", codigo));
    }

    public async Task<IReadOnlyDictionary<Guid, ConceptoResumen>> ObtenerVariosAsync(Guid empresaId, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conceptoIds);
        var resultado = new Dictionary<Guid, ConceptoResumen>();
        foreach (var lote in conceptoIds.Distinct().Chunk(500))
        {
            var nombres = string.Join(", ", lote.Select((_, i) => "@p" + i));
            foreach (var c in await sql.ListarAsync(
                Seleccion + $"id IN ({nombres})", Mapa, cancelacion, [("@e", empresaId), .. lote.Select((id, i) => ("@p" + i, (object?)id))]))
            {
                resultado[c.Id] = c;
            }
        }

        return resultado;
    }

    public async Task<IReadOnlyList<Guid>> BuscarIdsAsync(Guid empresaId, string? texto, Guid? categoriaId, int limite, CancellationToken cancelacion)
    {
        var condicion = "empresa_id = @e";
        var parametros = new List<(string, object?)> { ("@e", empresaId), ("@n", Math.Clamp(limite, 1, 10_000)) };
        if (!string.IsNullOrWhiteSpace(texto))
        {
            condicion += " AND (codigo LIKE @t OR nombre LIKE @t OR id IN (SELECT concepto_id FROM cat_codigo WHERE empresa_id = @e AND valor LIKE @t))";
            parametros.Add(("@t", "%" + Utiles.EscaparLike(texto.Trim()) + "%"));
        }

        if (categoriaId is { } categoria)
        {
            condicion += " AND categoria_id = @cat";
            parametros.Add(("@cat", categoria));
        }

        return await sql.ListarAsync($"SELECT id FROM cat_concepto WHERE {condicion} ORDER BY codigo, id LIMIT @n", l => l.GetGuid(0), cancelacion, [.. parametros]);
    }

    public async Task<IReadOnlyList<Guid>> BuscarIdsPorTextoAsync(Guid empresaId, string texto, int limite, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(texto);
        var (condicion, parametros) = ConsultarConceptos.ConsultaDeTexto(texto);
        if (condicion.Length == 0)
        {
            return [];
        }

        var orden = parametros.Any(p => p.Item1 == "@ft") ? "MATCH(c.nombre, c.descripcion) AGAINST (@ft IN BOOLEAN MODE) DESC, c.nombre, c.id" : "c.nombre, c.id";
        return await sql.ListarAsync(
            $"SELECT c.id FROM cat_concepto c WHERE c.empresa_id = @e{condicion} ORDER BY {orden} LIMIT @n",
            l => l.GetGuid(0), cancelacion, [.. parametros, ("@e", empresaId), ("@n", Math.Clamp(limite, 1, 10_000))]);
    }

    public async Task<IReadOnlyDictionary<Guid, IReadOnlyList<ImpuestoDeConcepto>>> ImpuestosAsync(Guid empresaId, IReadOnlyCollection<Guid> conceptoIds, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(conceptoIds);
        var filas = new List<(Guid Concepto, ImpuestoDeConcepto? Impuesto)>();
        foreach (var lote in conceptoIds.Distinct().Chunk(500))
        {
            var nombres = string.Join(", ", lote.Select((_, i) => "@p" + i));
            filas.AddRange(await sql.ListarAsync(
                "SELECT c.id, i.id, i.clave, i.nombre, i.tasa FROM cat_concepto c "
                + "LEFT JOIN cat_concepto_impuesto ci ON ci.concepto_id = c.id AND ci.empresa_id = c.empresa_id "
                + "LEFT JOIN cat_impuesto i ON i.id = ci.impuesto_id AND i.empresa_id = c.empresa_id AND i.activo = 1 "
                + $"WHERE c.empresa_id = @e AND c.id IN ({nombres}) ORDER BY c.id, i.clave",
                l => (l.GetGuid(0), l.IsDBNull(1) ? null : new ImpuestoDeConcepto(l.GetGuid(1), l.GetString(2), l.GetString(3), l.GetDecimal(4))),
                cancelacion, [("@e", empresaId), .. lote.Select((id, i) => ("@p" + i, (object?)id))]));
        }

        return filas.GroupBy(f => f.Concepto)
            .ToDictionary(g => g.Key, g => (IReadOnlyList<ImpuestoDeConcepto>)[.. g.Select(f => f.Impuesto).OfType<ImpuestoDeConcepto>()]);
    }
}
