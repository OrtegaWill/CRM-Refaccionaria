using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Una regla de descuento (SPEC-VEN-001 §6.1, «Reglas de descuento»).</summary>
public sealed record ReglaDeDescuentoDto(
    Guid Id, string Tipo, string Nombre, Guid? ConceptoId, Guid? CategoriaId, decimal? CantidadMinima, decimal Porcentaje, DateTimeOffset VigenteDesde, DateTimeOffset? VigenteHasta, bool Activa,
    int Version);

/// <summary>Cuerpo de <c>POST</c> y <c>PUT /ven/reglas-descuento</c>. En el <c>PUT</c>, un campo ausente no cambia y un <c>null</c> explícito lo borra; el tipo no cambia.</summary>
public sealed record PeticionDeRegla(
    string? Tipo, string? Nombre, Guid? ConceptoId, Guid? CategoriaId, decimal? CantidadMinima, decimal? Porcentaje, DateTimeOffset? VigenteDesde, DateTimeOffset? VigenteHasta, bool? Activa, int? Version)
{
    [JsonIgnore]
    public IReadOnlySet<string>? Presentes { get; init; }
}

public sealed record FiltroDeReglas(string? Tipo, bool? Activa, Guid? ConceptoId, Guid? CategoriaId, DateTimeOffset? VigenteEn);

/// <summary>
/// Reglas de descuento de la empresa: por producto, categoría, volumen o promoción (SPEC-VEN-001 §4 y §6.1). Se desactivan, no se borran. Una regla ya usada en un documento no
/// mueve su vigencia hacia atrás de lo vendido: lo vendido tiene su copia. Sin evento (el contrato no lo pide); con bitácora del valor anterior y el nuevo.
/// </summary>
public sealed class AdministrarReglasDeDescuento(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, ICategorias categorias, RegistroDeVentas registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    private static readonly string[] Tipos = [TiposDeDescuento.Producto, TiposDeDescuento.Categoria, TiposDeDescuento.Volumen, TiposDeDescuento.Promocion];

    private const string Seleccion =
        "SELECT id, tipo, nombre, concepto_id, categoria_id, cantidad_minima, porcentaje, vigente_desde, vigente_hasta, activa, version FROM ven_regla_descuento WHERE empresa_id = @e";

    private static ReglaDeDescuentoDto Mapa(DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetString(2), Utiles.GuidONulo(l, 3), Utiles.GuidONulo(l, 4), Utiles.DecimalONulo(l, 5), l.GetDecimal(6), ComandosSql.Fecha(l, 7), ComandosSql.FechaONula(l, 8),
        l.GetBoolean(9), l.GetInt32(10));

    public async Task<PaginaDeDatos<ReglaDeDescuentoDto>> ListarAsync(SesionActual sesion, FiltroDeReglas filtro, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        ArgumentNullException.ThrowIfNull(pagina);
        var condicion = string.Empty;
        var p = new List<(string, object?)> { ("@e", sesion.EmpresaId) };
        void Y(string texto, string nombre, object? valor)
        {
            condicion += " AND " + texto;
            p.Add((nombre, valor));
        }

        if (filtro.Tipo is { } tipo)
        {
            Y("tipo = @tipo", "@tipo", tipo);
        }

        if (filtro.Activa is { } activa)
        {
            Y("activa = @activa", "@activa", activa);
        }

        if (filtro.ConceptoId is { } concepto)
        {
            Y("concepto_id = @c", "@c", concepto);
        }

        if (filtro.CategoriaId is { } categoria)
        {
            Y("categoria_id = @k", "@k", categoria);
        }

        if (filtro.VigenteEn is { } en)
        {
            Y("vigente_desde <= @en AND (vigente_hasta IS NULL OR vigente_hasta >= @en)", "@en", en);
        }

        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM ven_regla_descuento WHERE empresa_id = @e" + condicion, cancelacion, [.. p]);
        var datos = await sql.ListarAsync(
            Seleccion + condicion + " ORDER BY vigente_desde DESC, nombre, id LIMIT @tomar OFFSET @saltar", Mapa, cancelacion, [.. p, ("@tomar", pagina.Tamano), ("@saltar", pagina.Saltar)]);
        return new PaginaDeDatos<ReglaDeDescuentoDto>(datos, pagina.Pagina, pagina.Tamano, total);
    }

    public async Task<Resultado<ReglaDeDescuentoDto>> ObtenerAsync(SesionActual sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return await sql.PrimeroAsync(Seleccion + " AND id = @i", Mapa, cancelacion, ("@e", sesion.EmpresaId), ("@i", id)) is { } regla
            ? Resultado.Correcto(regla)
            : Resultado.Fallo<ReglaDeDescuentoDto>(ErroresVentas.NoExiste("La regla de descuento"));
    }

    public Task<Resultado<ReglaDeDescuentoDto>> CrearAsync(SesionActual sesion, PeticionDeRegla datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return ReintentoDeOperacion.EjecutarAsync(operacion, "ven.regla_descuento", (_, c) => operacion.EjecutarAsync(
            async ct =>
            {
                var actor = Actor.De(sesion);
                var nueva = new ReglaDeDescuentoDto(
                    identificadores.Nuevo(), datos.Tipo ?? string.Empty, (datos.Nombre ?? string.Empty).Trim(), datos.ConceptoId, datos.CategoriaId, datos.CantidadMinima, datos.Porcentaje ?? 0m,
                    datos.VigenteDesde is { } desde ? Utiles.Truncar(desde) : default, datos.VigenteHasta is { } hasta ? Utiles.Truncar(hasta) : null, datos.Activa ?? true, 1);
                if (await ValidarAsync(sesion, nueva, datos.VigenteDesde is null, ct) is { } error)
                {
                    return Resultado.Fallo<ReglaDeDescuentoDto>(error);
                }

                _ = await sql.EjecutarAsync(
                    "INSERT INTO ven_regla_descuento (id, empresa_id, tipo, nombre, concepto_id, categoria_id, cantidad_minima, porcentaje, vigente_desde, vigente_hasta, activa, "
                    + $"{Utiles.ColumnasDeCreacion}) VALUES (@id, @e, @tipo, @nombre, @c, @k, @min, @p, @desde, @hasta, @activa, {Utiles.ValoresDeCreacion})",
                    ct, Utiles.Origen(actor, reloj.Ahora).Con(Parametros(sesion, nueva)));
                await registro.BitacoraAsync("ven_regla_descuento", nueva.Id, "alta", null, Valores(nueva), ct);
                return Resultado.Correcto(nueva);
            },
            c), null, cancelacion);
    }

    public Task<Resultado<ReglaDeDescuentoDto>> EditarAsync(SesionActual sesion, Guid id, PeticionDeRegla datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return ReintentoDeOperacion.EjecutarAsync(operacion, "ven.regla_descuento", (_, c) => operacion.EjecutarAsync(
            async ct =>
            {
                var actor = Actor.De(sesion);
                var actual = await sql.PrimeroAsync(Seleccion + " AND id = @i FOR UPDATE", Mapa, ct, ("@e", sesion.EmpresaId), ("@i", id));
                if (actual is null)
                {
                    return Resultado.Fallo<ReglaDeDescuentoDto>(ErroresVentas.NoExiste("La regla de descuento"));
                }

                if (datos.Version is not { } version)
                {
                    return Resultado.Fallo<ReglaDeDescuentoDto>(ErroresVentas.DatoInvalido("version", "Es obligatoria para cambiar una regla."));
                }

                if (version != actual.Version)
                {
                    return Resultado.Fallo<ReglaDeDescuentoDto>(ErroresVentas.VersionObsoleta("La regla de descuento"));
                }

                // Campo ausente no cambia; null explícito borra. Un obligatorio no se vacía: la validación lo rechaza.
                bool Presente(string campo) => datos.Presentes is not null && datos.Presentes.Contains(campo);
                var nueva = actual with
                {
                    Nombre = Presente("nombre") ? (datos.Nombre ?? string.Empty).Trim() : actual.Nombre,
                    ConceptoId = Presente("conceptoId") ? datos.ConceptoId : actual.ConceptoId,
                    CategoriaId = Presente("categoriaId") ? datos.CategoriaId : actual.CategoriaId,
                    CantidadMinima = Presente("cantidadMinima") ? datos.CantidadMinima : actual.CantidadMinima,
                    Porcentaje = Presente("porcentaje") ? datos.Porcentaje ?? 0m : actual.Porcentaje,
                    VigenteDesde = Presente("vigenteDesde") && datos.VigenteDesde is { } desde ? Utiles.Truncar(desde) : actual.VigenteDesde,
                    VigenteHasta = Presente("vigenteHasta") ? (datos.VigenteHasta is { } hasta ? Utiles.Truncar(hasta) : null) : actual.VigenteHasta,
                    Activa = Presente("activa") ? datos.Activa ?? actual.Activa : actual.Activa,
                    Version = actual.Version + 1,
                };
                if (await ValidarAsync(sesion, nueva, Presente("vigenteDesde") && datos.VigenteDesde is null, ct) is { } error)
                {
                    return Resultado.Fallo<ReglaDeDescuentoDto>(error);
                }

                if (nueva.VigenteDesde != actual.VigenteDesde || nueva.VigenteHasta != actual.VigenteHasta)
                {
                    // Lo ya vendido con esta regla debe seguir dentro de su vigencia.
                    var usos = await sql.ListarAsync(
                        "SELECT MIN(creado_en), MAX(creado_en) FROM ven_documento_linea WHERE empresa_id = @e AND descuento_regla_id = @i",
                        l => (Primero: ComandosSql.FechaONula(l, 0), Ultimo: ComandosSql.FechaONula(l, 1)), ct, ("@e", sesion.EmpresaId), ("@i", id));
                    if (usos is [{ Primero: { } primero, Ultimo: { } ultimo }] && (nueva.VigenteDesde > primero || (nueva.VigenteHasta is { } fin && fin < ultimo)))
                    {
                        return Resultado.Fallo<ReglaDeDescuentoDto>(ErroresVentas.ReglaEnUso());
                    }
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE ven_regla_descuento SET nombre = @nombre, concepto_id = @c, categoria_id = @k, cantidad_minima = @min, porcentaje = @p, vigente_desde = @desde, vigente_hasta = @hasta, "
                    + $"activa = @activa, {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e",
                    ct, Utiles.Origen(actor, reloj.Ahora).Con(Parametros(sesion, nueva)));
                await registro.BitacoraAsync("ven_regla_descuento", id, "cambio", Valores(actual), Valores(nueva), ct);
                return Resultado.Correcto(nueva);
            },
            c), null, cancelacion);
    }

    private static (string, object?)[] Parametros(SesionActual sesion, ReglaDeDescuentoDto r) =>
    [
        ("@id", r.Id), ("@e", sesion.EmpresaId), ("@tipo", r.Tipo), ("@nombre", r.Nombre), ("@c", r.ConceptoId), ("@k", r.CategoriaId), ("@min", r.CantidadMinima), ("@p", r.Porcentaje),
        ("@desde", r.VigenteDesde), ("@hasta", r.VigenteHasta), ("@activa", r.Activa),
    ];

    private static Dictionary<string, object?> Valores(ReglaDeDescuentoDto r) => new()
    {
        ["tipo"] = r.Tipo,
        ["nombre"] = r.Nombre,
        ["conceptoId"] = r.ConceptoId,
        ["categoriaId"] = r.CategoriaId,
        ["cantidadMinima"] = r.CantidadMinima,
        ["porcentaje"] = r.Porcentaje,
        ["vigenteDesde"] = r.VigenteDesde,
        ["vigenteHasta"] = r.VigenteHasta,
        ["activa"] = r.Activa,
    };

    private async Task<ErrorRegla?> ValidarAsync(SesionActual sesion, ReglaDeDescuentoDto r, bool sinVigencia, CancellationToken cancelacion)
    {
        var errores = new List<DetalleError>();
        if (!Tipos.Contains(r.Tipo))
        {
            errores.Add(new DetalleError("tipo", "Debe ser producto, categoria, volumen o promocion."));
        }

        if (r.Nombre.Length is 0 or > 200)
        {
            errores.Add(new DetalleError("nombre", "Es obligatorio, con 200 caracteres como máximo."));
        }

        if (r.Porcentaje <= 0 || r.Porcentaje > 100 || Utiles.PasaDe(r.Porcentaje, 4))
        {
            errores.Add(new DetalleError("porcentaje", "Debe ser mayor que 0 y hasta 100, con cuatro decimales como máximo."));
        }

        if (sinVigencia)
        {
            errores.Add(new DetalleError("vigenteDesde", "Es obligatoria."));
        }
        else if (r.VigenteHasta is { } hasta && hasta < r.VigenteDesde)
        {
            errores.Add(new DetalleError("vigenteHasta", "No puede ser anterior a vigenteDesde."));
        }

        if (r.Tipo == TiposDeDescuento.Volumen)
        {
            if (r.CantidadMinima is not { } minima || minima <= 0 || Utiles.PasaDe(minima, 4))
            {
                errores.Add(new DetalleError("cantidadMinima", "En una regla de volumen es obligatoria y mayor que cero."));
            }
        }
        else if (r.CantidadMinima is not null)
        {
            errores.Add(new DetalleError("cantidadMinima", "Solo la lleva una regla de volumen."));
        }

        if (r.Tipo == TiposDeDescuento.Producto && r.ConceptoId is null)
        {
            errores.Add(new DetalleError("conceptoId", "En una regla de producto es obligatorio."));
        }

        if (r.Tipo == TiposDeDescuento.Categoria && r.CategoriaId is null)
        {
            errores.Add(new DetalleError("categoriaId", "En una regla de categoría es obligatoria."));
        }

        if (r.ConceptoId is not null && r.CategoriaId is not null)
        {
            errores.Add(new DetalleError(r.Tipo == TiposDeDescuento.Producto ? "categoriaId" : "conceptoId", "Una regla es de un producto o de una categoría, no de los dos."));
        }

        if (errores.Count > 0)
        {
            return ErroresVentas.DatosInvalidos(errores);
        }

        if (r.ConceptoId is { } concepto && (await conceptos.ObtenerAsync(sesion.EmpresaId, concepto, cancelacion) is not { } resumen || resumen.Estado == "inactivo"))
        {
            return ErroresVentas.ReglaReferencia("conceptoId");
        }

        return r.CategoriaId is { } categoria && !await categorias.ExisteActivaAsync(sesion.EmpresaId, categoria, cancelacion) ? ErroresVentas.ReglaReferencia("categoriaId") : null;
    }
}
