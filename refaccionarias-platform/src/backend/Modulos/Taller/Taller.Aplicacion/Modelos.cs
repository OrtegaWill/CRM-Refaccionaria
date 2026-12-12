namespace Plataforma.Taller.Aplicacion;

// ---------- Peticiones (SPEC-TAL-001 §6.1 punto 4). Ninguna acepta empresa ni sucursal: salen de la sesión. ----------

public sealed record RespuestaPeticion(Guid? PuntoId, string? Respuesta, string? Nota);

public sealed record PertenenciaPeticion(string? Clase, string? Descripcion);

/// <summary>El objeto <c>recepcion</c> de «Abrir» y de «Editar recepción» (en esta, con <c>version</c> al lado).</summary>
public sealed record RecepcionPeticion(
    decimal? LecturaUso, string? LecturaMenorNota, string? NivelCombustible, string? Condiciones, string? Observaciones, Guid? ListaId, IReadOnlyList<RespuestaPeticion>? Respuestas,
    IReadOnlyList<PertenenciaPeticion>? Pertenencias);

public sealed record AbrirOrdenPeticion(
    Guid OrdenId, Guid? ClienteId, Guid? UnidadId, Guid? CitaId, Guid? BorradorId, string? MotivoIngreso, string? Sintomas, DateTimeOffset? FechaPrometida, RecepcionPeticion? Recepcion,
    bool? ConfirmarOrdenAbierta);

/// <summary>Un campo ausente no cambia y <c>null</c> explícito lo borra (sintomas y fechaPrometida); <c>motivoIngreso</c> no se vacía.</summary>
public sealed record EditarOrdenPeticion(string? MotivoIngreso, string? Sintomas, DateTimeOffset? FechaPrometida, int? Version)
{
    public IReadOnlySet<string>? Presentes { get; init; }
}

/// <summary>Cuerpo de <c>PUT …/recepcion</c>: los campos de <see cref="RecepcionPeticion"/> más la versión de la orden. <c>respuestas</c> y <c>pertenencias</c> ausentes no cambian.</summary>
public sealed record EditarRecepcionPeticion(
    decimal? LecturaUso, string? LecturaMenorNota, string? NivelCombustible, string? Condiciones, string? Observaciones, Guid? ListaId, IReadOnlyList<RespuestaPeticion>? Respuestas,
    IReadOnlyList<PertenenciaPeticion>? Pertenencias, int? Version)
{
    public RecepcionPeticion Recepcion => new(LecturaUso, LecturaMenorNota, NivelCombustible, Condiciones, Observaciones, ListaId, Respuestas, Pertenencias);
}

public sealed record AceptarPeticion(string? Nombre, Guid? ArchivoId, string? Huella, string? SinAceptacionMotivo, int? Version);

public sealed record PuntoPeticion(Guid? Id, string? Texto, string? TipoRespuesta, bool? Obligatorio);

public sealed record ListaPeticion(string? Nombre, string? Momento, Guid? TipoUnidadId, bool? Activa, IReadOnlyList<PuntoPeticion>? Puntos, int? Version)
{
    public IReadOnlySet<string>? Presentes { get; init; }
}

public sealed record CampoPeticion(string? Campo, bool? Obligatorio);

public sealed record CamposPeticion(IReadOnlyList<CampoPeticion>? Campos);

public sealed record BorradorPeticion(string? Titulo, System.Text.Json.JsonElement? Contenido);

// ---------- Respuestas ----------

public sealed record ReferenciaDeTercero(Guid Id, string Nombre);

public sealed record UnidadDeOrden(Guid Id, Guid TipoUnidadId, string Identificador, string Descripcion, string? Vehiculo, string? Placa, string? NumeroSerie);

public sealed record RespuestaGuardadaDto(Guid PuntoId, int Numero, string Texto, string TipoRespuesta, bool Obligatorio, string? Respuesta, string? Nota);

public sealed record PertenenciaGuardadaDto(int Numero, string Clase, string Descripcion, bool Retirada);

public sealed record RecepcionDatos(
    decimal? LecturaUso, string? MedidaUso, decimal? LecturaAnterior, string? LecturaMenorNota, string? NivelCombustible, string? Condiciones, string? Observaciones, Guid? ListaId,
    IReadOnlyList<RespuestaGuardadaDto> Respuestas, IReadOnlyList<PertenenciaGuardadaDto> Pertenencias, ReferenciaDeTercero? Recibio, DateTimeOffset RecibidaEn, Guid? AceptacionArchivoId,
    string? AceptacionNombre, DateTimeOffset? AceptacionMomento, string? SinAceptacionMotivo, string Huella, int Version);

public sealed record OrdenDetalle(
    Guid Id, string Folio, string Tipo, string Estado, DateTimeOffset EstadoDesde, ReferenciaDeTercero Cliente, UnidadDeOrden Unidad, Guid? CitaId, string MotivoIngreso, string? Sintomas,
    ReferenciaDeTercero? Asesor, DateTimeOffset? FechaPrometida, bool ComplementarioPendiente, bool SinAceptacion, RecepcionDatos? Recepcion, IReadOnlyList<string> Alertas, IReadOnlyList<string> Acciones,
    int Version, DateTimeOffset CreadoEn, CancelacionDeOrden? Cancelacion = null);

public sealed record UnidadDeResumen(string Identificador, string? Descripcion, string? Placa);

public sealed record OrdenResumen(Guid Id, string Folio, string Estado, ReferenciaDeTercero Cliente, UnidadDeResumen Unidad, string MotivoIngreso, bool SinAceptacion, DateTimeOffset CreadoEn);

public sealed record FiltroDeOrdenes(string? Q, string? Estado, bool? Abiertas, Guid? ClienteId, Guid? UnidadId, DateTimeOffset? Desde, DateTimeOffset? Hasta, bool Ascendente, Guid? TecnicoId = null);

public sealed record RenglonDeBitacora(int Numero, DateTimeOffset Momento, string Accion, string? EstadoAnterior, string? EstadoNuevo, string? Usuario, string? Nota, System.Text.Json.JsonElement? Detalle);

public sealed record PuntoDto(Guid Id, int Numero, string Texto, string TipoRespuesta, bool Obligatorio, bool Activo);

public sealed record ListaDto(Guid Id, string Nombre, string Momento, Guid? TipoUnidadId, bool Activa, IReadOnlyList<PuntoDto> Puntos, int Version);

public sealed record CampoDto(string Campo, bool Obligatorio);

public sealed record CamposDeRecepcionDto(Guid TipoUnidadId, IReadOnlyList<CampoDto> Campos);

public sealed record BorradorDto(Guid Id, string Titulo, System.Text.Json.JsonElement Contenido, DateTimeOffset ActualizadoEn);


public sealed record ArchivoPdf(string NombreDeArchivo, byte[] Contenido);
