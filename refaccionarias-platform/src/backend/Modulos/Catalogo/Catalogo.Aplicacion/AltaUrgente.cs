using System.Globalization;
using Plataforma.Catalogo.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion;

/// <summary>El precio de un alta urgente. Sin lista, la de omisión de mostrador (DEC-268).</summary>
public sealed record PrecioDeAltaUrgente(Guid? ListaPrecioId, decimal? Importe);

/// <summary>Cuerpo de <c>POST /cat/conceptos/alta-urgente</c> (SPEC-CAT-003 §5). <c>Tipo</c> se acepta solo para rechazar lo que no sea producto (DEC-264).</summary>
public sealed record PeticionDeAltaUrgente(
    string? Tipo,
    string? Codigo,
    string? Nombre,
    Guid? UnidadMedidaId,
    Guid? CategoriaId,
    Guid? MarcaId,
    IReadOnlyList<Guid>? ImpuestoIds,
    IReadOnlyList<CodigoNuevo>? Codigos,
    PrecioDeAltaUrgente? Precio,
    decimal? CostoReferencia,
    string? Nota,
    Guid? AutorizacionId);

/// <summary>
/// Alta urgente en mostrador con el central activo (SPEC-CAT-003 §6): concepto «por revisar», sus códigos e impuestos y su precio, en una sola transacción y con las
/// mismas reglas del alta normal y del alta de precio. No llama al central.
/// </summary>
public sealed class AltaUrgenteDeConceptos(
    IConexionOperacion operacion,
    ComandosSql sql,
    IPropiedadDeLosDatos propiedad,
    IParametros parametros,
    AdministrarConceptos conceptos,
    AdministrarPrecios precios)
{
    /// <summary>El parámetro de CORE con la lista de precios de omisión de mostrador (DEC-268). CAT lo pide a CORE por su código: no depende de quien lo declara.</summary>
    private const string ParametroDeListaPorOmision = "ven.lista_precio_por_omision";

    public Task<Resultado<ConceptoDto>> CrearAsync(SesionActual sesion, PeticionDeAltaUrgente datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (!await propiedad.LoAdministraElCentralAsync(sesion.EmpresaId, ct))
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.AltaUrgenteSinCentral());
                }

                var errores = new List<DetalleError>();
                if (datos.Tipo is not null && datos.Tipo.Trim() != "producto")
                {
                    errores.Add(new DetalleError("tipo", "El alta urgente es solo de productos."));
                }

                var codigo = Validacion.Texto("codigo", datos.Codigo, 50, errores);
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, errores);
                if (datos.UnidadMedidaId is null)
                {
                    errores.Add(new DetalleError("unidadMedidaId", "Es obligatoria."));
                }

                if (datos.CategoriaId is null)
                {
                    errores.Add(new DetalleError("categoriaId", "Es obligatoria."));
                }

                if (datos.ImpuestoIds is not { Count: > 0 })
                {
                    errores.Add(new DetalleError("impuestoIds", "Indique al menos un impuesto."));
                }

                var importe = Validacion.Importe("precio.importe", datos.Precio?.Importe, errores);
                var nota = Validacion.Texto("nota", datos.Nota, 500, errores);
                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.DatosInvalidos(errores));
                }

                if (importe < 0m)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.PrecioNegativo("precio.importe"));
                }

                var lista = datos.Precio!.ListaPrecioId ?? await ListaPorOmisionAsync(ct);
                if (lista is null)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.DatoInvalido("precio.listaPrecioId", "La sucursal no tiene lista de precios de mostrador definida."));
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM cat_lista_precio WHERE id = @i AND empresa_id = @e AND activa = 1", ct, ("@i", lista), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<ConceptoDto>(ErroresCatalogo.ListaInactiva());
                }

                if (await CodigoCruzadoAsync(sesion.EmpresaId, codigo, datos.Codigos, ct) is { } cruzado)
                {
                    return Resultado.Fallo<ConceptoDto>(cruzado);
                }

                var alta = await conceptos.CrearAsync(
                    sesion,
                    new PeticionDeConcepto(
                        "producto", codigo, nombre, null, datos.CategoriaId, datos.MarcaId, datos.UnidadMedidaId, null, datos.CostoReferencia, datos.Codigos, null, datos.ImpuestoIds, null, null, null),
                    nota, ct);
                if (!alta.EsCorrecto)
                {
                    return Resultado.Fallo<ConceptoDto>(await ConExistenteAsync(sesion.EmpresaId, alta.Error!, datos.Codigos, ct));
                }

                // Todo lo que se autoriza: qué pieza, en qué lista, a cuánto, con qué impuestos y contra qué costo.
                var clave = string.Join('|', "cat_alta_urgente", codigo, nombre, lista.Value, importe.ToString("0.00", CultureInfo.InvariantCulture),
                    datos.CostoReferencia?.ToString("0.0000", CultureInfo.InvariantCulture), string.Join(',', datos.ImpuestoIds!.Distinct().Order()));
                var precio = await precios.DefinirAsync(sesion, new PeticionDePrecio(alta.Valor.Id, lista, importe, null, nota, datos.AutorizacionId), clave, ct);
                return precio.EsCorrecto
                    ? Resultado.Correcto(alta.Valor with { Precio = precio.Valor.Precio })
                    : Resultado.Fallo<ConceptoDto>(precio.Error!);
            },
            cancelacion);
    }

    private async Task<Guid?> ListaPorOmisionAsync(CancellationToken ct)
    {
        var parametro = await parametros.ObtenerAsync(ParametroDeListaPorOmision, ct);
        return parametro.EsCorrecto && Guid.TryParse(parametro.Valor.Valor, out var id) ? id : null;
    }

    /// <summary>
    /// SPEC-CAT-003 §6 paso 1: lo que el alta normal no cruza. El código interno nuevo que ya es código de barras o secundario de otro, y un código de barras o
    /// secundario nuevo que ya es código interno de otro.
    /// </summary>
    private async Task<ErrorRegla?> CodigoCruzadoAsync(Guid empresaId, string codigo, IReadOnlyList<CodigoNuevo>? codigos, CancellationToken ct)
    {
        if (await DuenoDelCodigoAsync(empresaId, codigo, ct) is { } dueno)
        {
            return Repetido(codigo, dueno);
        }

        foreach (var valor in (codigos ?? []).Select(c => (c.Codigo ?? string.Empty).Trim()).Where(v => v.Length > 0))
        {
            var filas = await sql.ListarAsync("SELECT id FROM cat_concepto WHERE empresa_id = @e AND codigo = @c", l => l.GetGuid(0), ct, ("@e", empresaId), ("@c", valor));
            if (filas.Count > 0)
            {
                return Repetido(valor, filas[0]);
            }
        }

        return null;
    }

    private async Task<Guid?> DuenoDelCodigoAsync(Guid empresaId, string valor, CancellationToken ct)
    {
        var filas = await sql.ListarAsync("SELECT concepto_id FROM cat_codigo WHERE empresa_id = @e AND valor = @v", l => l.GetGuid(0), ct, ("@e", empresaId), ("@v", valor));
        return filas.Count > 0 ? filas[0] : null;
    }

    /// <summary>El 409 de esta ruta trae siempre <c>existente.id</c>, para vender ese (SPEC-CAT-003 §5), también cuando otra caja ganó la carrera.</summary>
    private async Task<ErrorRegla> ConExistenteAsync(Guid empresaId, ErrorRegla error, IReadOnlyList<CodigoNuevo>? codigos, CancellationToken ct)
    {
        if (error.Codigo != ErroresCatalogo.CodigoCodigoRepetido)
        {
            return error;
        }

        foreach (var valor in (codigos ?? []).Select(c => (c.Codigo ?? string.Empty).Trim()))
        {
            if (await DuenoDelCodigoAsync(empresaId, valor, ct) is { } dueno)
            {
                return Repetido(valor, dueno);
            }
        }

        return error;
    }

    private static ErrorRegla Repetido(string valor, Guid conceptoId) =>
        ErroresCatalogo.CodigoRepetido(valor, conceptoId) with
        {
            Datos = new Dictionary<string, object?> { ["existente"] = new { id = conceptoId, conceptoId, codigo = valor } },
        };
}
