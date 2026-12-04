using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Inventarios.Dominio;

namespace Plataforma.Inventarios.Aplicacion;

/// <summary>Una línea de la existencia inicial: el producto por <c>conceptoId</c> o por <c>codigo</c> (código interno, de barras o secundario), la cantidad y el costo unitario.</summary>
public sealed record LineaDeApertura(Guid? ConceptoId, string? Codigo, decimal? Cantidad, decimal? CostoUnitario);

/// <summary>Cuerpo JSON de <c>POST /inv/aperturas</c>; con archivo viaja en multiparte con los mismos campos.</summary>
public sealed record PeticionDeApertura(Guid? AlmacenId, bool? Simular, string? Huella, IReadOnlyList<LineaDeApertura>? Lineas);

public sealed record ErrorDeFilaDeApertura(int Fila, string? Columna, string Codigo, string Mensaje);

public sealed record AperturaDto(
    Guid Id, string Estado, Guid AlmacenId, int TotalFilas, int FilasCorrectas, int FilasConError, int MovimientosCreados, IReadOnlyList<ErrorDeFilaDeApertura> Errores,
    PersonaDto CreadoPor, DateTimeOffset CreadoEn, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Huella);

/// <summary>Lector de la plantilla CSV de la existencia inicial (DEC-129 punto 5): <c>codigo,cantidad,costo_unitario</c>, UTF-8 o Windows-1252, 5 000 filas como máximo.</summary>
public static class LectorDeApertura
{
    public const int FilasMaximas = 5000;
    public const int BytesMaximos = 2 * 1024 * 1024;

    public static IReadOnlyList<string> Columnas { get; } = ["codigo", "cantidad", "costo_unitario"];

    /// <summary>La plantilla vacía: solo los encabezados, en UTF-8 con marca BOM para que Excel respete los acentos.</summary>
    public static byte[] Plantilla() => [.. new UTF8Encoding(true).GetPreamble(), .. new UTF8Encoding(false).GetBytes(string.Join(',', Columnas) + "\r\n")];

    /// <summary>UTF-8, con o sin BOM; si los bytes no son UTF-8 válido, Windows-1252, que es lo que guarda Excel en español como «CSV».</summary>
    public static string Decodificar(byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        try
        {
            return new UTF8Encoding(false, true).GetString(contenido);
        }
        catch (ArgumentException)
        {
            return CodePagesEncodingProvider.Instance.GetEncoding(1252)!.GetString(contenido);
        }
    }

    /// <summary>Filas de la plantilla (sin el encabezado), o el motivo por el que el archivo no sirve.</summary>
    public static (IReadOnlyList<IReadOnlyList<string>>? Filas, string? Error) Leer(byte[] contenido)
    {
        ArgumentNullException.ThrowIfNull(contenido);
        if (contenido.Length == 0 || contenido.Length > BytesMaximos)
        {
            return (null, "El archivo está vacío o pasa de 2 MB.");
        }

        var texto = Decodificar(contenido);
        if (texto.Length > 0 && texto[0] == '﻿')
        {
            texto = texto[1..];
        }

        var primera = texto.Split('\n', 2)[0];
        var separador = primera.Count(c => c == ';') > primera.Count(c => c == ',') ? ';' : ',';
        var filas = new List<IReadOnlyList<string>>();
        var fila = new List<string>();
        var celda = new StringBuilder();
        var entreComillas = false;
        void CerrarFila()
        {
            fila.Add(celda.ToString().Trim());
            _ = celda.Clear();
            if (fila.Count > 1 || fila[0].Length > 0)
            {
                filas.Add([.. fila]);
            }

            fila.Clear();
        }

        for (var i = 0; i < texto.Length; i++)
        {
            var c = texto[i];
            if (entreComillas)
            {
                if (c == '"' && i + 1 < texto.Length && texto[i + 1] == '"')
                {
                    _ = celda.Append('"');
                    i++;
                }
                else if (c == '"')
                {
                    entreComillas = false;
                }
                else
                {
                    _ = celda.Append(c);
                }
            }
            else if (c == '"')
            {
                entreComillas = true;
            }
            else if (c == separador)
            {
                fila.Add(celda.ToString().Trim());
                _ = celda.Clear();
            }
            else if (c is '\n' or '\r')
            {
                if (c == '\r' && i + 1 < texto.Length && texto[i + 1] == '\n')
                {
                    i++;
                }

                CerrarFila();
            }
            else
            {
                _ = celda.Append(c);
            }
        }

        if (celda.Length > 0 || fila.Count > 0)
        {
            CerrarFila();
        }

        if (filas.Count == 0 || !filas[0].Select(h => h.ToLowerInvariant()).SequenceEqual(Columnas))
        {
            return (null, "El encabezado debe ser: " + string.Join(',', Columnas) + ".");
        }

        return filas.Count - 1 > FilasMaximas ? (null, $"El archivo pasa de {FilasMaximas} filas.") : (filas.Skip(1).ToList(), null);
    }
}

/// <summary>
/// Existencias de apertura (SPEC-INV-001 §5.1, DEC-122 punto 2, DEC-129 punto 5): carga, validación completa y reporte por fila. Con <c>simular: true</c> no escribe y devuelve
/// la huella de lo que haría; aplicar exige esa huella y, si lo que se carga o el inventario cambió, se simula de nuevo. Se aplica todo en una transacción o nada. Una apertura solo
/// entra a un producto sin movimientos en ese almacén. Escribir un costo exige <c>cat.costo.consultar</c>. No hay tabla propia: cada línea es una <c>entrada_apertura</c>.
/// </summary>
public sealed class CargarApertura(
    IConexionOperacion operacion, ComandosSql sql, IConceptos conceptos, IUsuarios usuarios, IPermisos permisos, LibroDeMovimientos libro, RegistroDeCambios registro,
    IGeneradorIdentificador identificadores, IReloj reloj)
{
    private const int MaximoDeErroresEnLaRespuesta = 100;

    private sealed record Fila(int Numero, string? Codigo, Guid? ConceptoId, decimal? Cantidad, decimal? Costo, List<ErrorDeFilaDeApertura> Errores)
    {
        public Guid? Resuelto { get; set; }

        public ConceptoResumen? Resumen { get; set; }
    }

    public Task<Resultado<AperturaDto>> DesdeArchivoAsync(SesionActual sesion, Guid? almacenId, bool? simular, string? huella, byte[] contenido, CancellationToken cancelacion)
    {
        var (filas, error) = LectorDeApertura.Leer(contenido);
        if (filas is null)
        {
            return Task.FromResult(Resultado.Fallo<AperturaDto>(ErroresInventarios.AperturaArchivoNoValido(error!)));
        }

        var lineas = new List<Fila>();
        var numero = 1;
        foreach (var f in filas)
        {
            numero++;
            var errores = new List<ErrorDeFilaDeApertura>();
            var cantidad = Numero(f, 1, "cantidad", numero, errores);
            var costo = f.Count > 2 && f[2].Length > 0 ? Numero(f, 2, "costo_unitario", numero, errores) : null;
            // AP-2: una celda con contenido después de la tercera suele ser un importe mal separado; no se carga truncado.
            if (f.Skip(LectorDeApertura.Columnas.Count).Any(c => c.Length > 0))
            {
                errores.Add(new ErrorDeFilaDeApertura(numero, "fila", ErroresInventarios.CodigoDatosInvalidos, "La fila trae datos de más: solo lleva codigo, cantidad y costo_unitario."));
            }

            lineas.Add(new Fila(numero, f.Count > 0 && f[0].Length > 0 ? f[0] : null, null, cantidad, costo, errores));
        }

        return EjecutarAsync(sesion, almacenId, simular, huella, lineas, cancelacion);
    }

    public Task<Resultado<AperturaDto>> DesdeLineasAsync(SesionActual sesion, PeticionDeApertura datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        if (datos.Lineas is not { Count: > 0 })
        {
            return Task.FromResult(Resultado.Fallo<AperturaDto>(ErroresInventarios.DatoInvalido("lineas", "Es obligatoria.")));
        }

        if (datos.Lineas.Count > LectorDeApertura.FilasMaximas)
        {
            return Task.FromResult(Resultado.Fallo<AperturaDto>(ErroresInventarios.AperturaArchivoNoValido($"Pasa de {LectorDeApertura.FilasMaximas} líneas.")));
        }

        var filas = datos.Lineas.Select((l, i) => new Fila(i + 1, string.IsNullOrWhiteSpace(l.Codigo) ? null : l.Codigo.Trim(), l.ConceptoId, l.Cantidad, l.CostoUnitario, [])).ToList();
        return EjecutarAsync(sesion, datos.AlmacenId, datos.Simular, datos.Huella, filas, cancelacion);
    }

    private static decimal? Numero(IReadOnlyList<string> fila, int columna, string nombre, int numero, List<ErrorDeFilaDeApertura> errores)
    {
        if (columna >= fila.Count || fila[columna].Length == 0)
        {
            return null;
        }

        if (decimal.TryParse(fila[columna], NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var v))
        {
            return v;
        }

        errores.Add(new ErrorDeFilaDeApertura(numero, nombre, ErroresInventarios.CodigoDatosInvalidos, "No es un número."));
        return null;
    }

    private Task<Resultado<AperturaDto>> EjecutarAsync(SesionActual sesion, Guid? almacenId, bool? simular, string? huella, List<Fila> filas, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return Reintento.EjecutarAsync(
            operacion,
            async ct =>
            {
                var errores = new List<DetalleError>();
                if (almacenId is null)
                {
                    errores.Add(new DetalleError("almacenId", "Es obligatorio."));
                }

                if (simular is null)
                {
                    errores.Add(new DetalleError("simular", "Es obligatorio y no tiene valor por omisión."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<AperturaDto>(ErroresInventarios.DatosInvalidos(errores));
                }

                // El costo es de quien puede verlo: toda la carga lleva costos.
                if (!await permisos.TieneAsync(PermisosDeCatalogo.CostoConsultar, ct))
                {
                    return Resultado.Fallo<AperturaDto>(ErroresInventarios.PermisoDenegado());
                }

                var actor = Actor.De(sesion);
                var almacen = almacenId!.Value;
                if (await sql.ContarAsync("SELECT COUNT(*) FROM inv_almacen WHERE id = @a AND empresa_id = @e AND sucursal_id = @s AND activo = 1", ct, ("@a", almacen), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)) == 0)
                {
                    return Resultado.Fallo<AperturaDto>(ErroresInventarios.NoExiste());
                }

                await ValidarAsync(sesion, almacen, filas, ct);
                var calculada = Huella(almacen, filas);
                var cargaId = identificadores.Nuevo();
                var ahora = Utiles.Truncar(reloj.Ahora);
                var conError = filas.Count(f => f.Errores.Count > 0);
                var detalle = filas.SelectMany(f => f.Errores).Take(MaximoDeErroresEnLaRespuesta).ToList();
                var autor = Nombres.Persona(await usuarios.ObtenerAsync([sesion.UsuarioId], ct), sesion.UsuarioId);

                if (simular == true)
                {
                    return Resultado.Correcto(new AperturaDto(cargaId, "simulada", almacen, filas.Count, filas.Count - conError, conError, 0, detalle, autor, ahora, calculada));
                }

                if (string.IsNullOrWhiteSpace(huella))
                {
                    return Resultado.Fallo<AperturaDto>(ErroresInventarios.AperturaSimulacionRequerida());
                }

                if (!string.Equals(huella, calculada, StringComparison.Ordinal))
                {
                    return Resultado.Fallo<AperturaDto>(ErroresInventarios.AperturaSimulacionObsoleta());
                }

                if (conError > 0)
                {
                    return Resultado.Fallo<AperturaDto>(ErroresInventarios.AperturaConErrores());
                }

                var unidad = libro.Nueva(actor);
                unidad.Precargar(filas.Select(f => f.Resumen!));
                var bloqueo = await unidad.BloquearAsync(filas.Select(f => (f.Resuelto!.Value, almacen)), true, ct);
                if (!bloqueo.EsCorrecto)
                {
                    return Resultado.Fallo<AperturaDto>(bloqueo.Error!);
                }

                // AP-1: la validación leyó antes de bloquear; con los saldos tomados, otra apertura ya no puede colarse entre la lectura y la escritura.
                if ((await ConMovimientosAsync(sesion, almacen, [.. filas.Select(f => f.Resuelto!.Value)], ct)).Count > 0)
                {
                    return Resultado.Fallo<AperturaDto>(ErroresInventarios.AperturaConceptoConMovimientos());
                }

                foreach (var f in filas)
                {
                    var aplicado = await unidad.AplicarAsync(
                        new SolicitudDeMovimiento
                        {
                            Origen = new OrigenDocumento(OrigenesDeInventario.Apertura, cargaId, identificadores.Nuevo()),
                            Tipo = TiposDeMovimiento.EntradaApertura,
                            Sentido = 1,
                            ConceptoId = f.Resuelto!.Value,
                            AlmacenId = almacen,
                            Cantidad = f.Cantidad!.Value,
                            CostoUnitario = f.Costo!.Value,
                        },
                        ct);
                    if (!aplicado.EsCorrecto)
                    {
                        return Resultado.Fallo<AperturaDto>(aplicado.Error!);
                    }
                }

                await unidad.GuardarAsync(ct);
                await registro.BitacoraAsync(
                    "inv_apertura", cargaId, "aplicar", null, new Dictionary<string, object?> { ["almacenId"] = almacen, ["lineas"] = filas.Count, ["huella"] = calculada }, ct);
                return Resultado.Correcto(new AperturaDto(cargaId, "aplicada", almacen, filas.Count, filas.Count, 0, filas.Count, [], autor, ahora, null));
            },
            cancelacion);
    }

    /// <summary>Completa y valida cada fila: producto, cantidad, costo, repetidos y que el producto no tenga movimientos en el almacén.</summary>
    private async Task ValidarAsync(SesionActual sesion, Guid almacen, List<Fila> filas, CancellationToken ct)
    {
        foreach (var f in filas)
        {
            ConceptoResumen? c = null;
            if (f.ConceptoId is { } id)
            {
                c = await conceptos.ObtenerAsync(sesion.EmpresaId, id, ct);
            }
            else if (f.Codigo is { } codigo)
            {
                c = await conceptos.BuscarPorCodigoAsync(sesion.EmpresaId, codigo, ct);
            }
            else
            {
                f.Errores.Add(new ErrorDeFilaDeApertura(f.Numero, "codigo", ErroresInventarios.CodigoDatosInvalidos, "Es obligatorio."));
                continue;
            }

            if (c is null)
            {
                f.Errores.Add(new ErrorDeFilaDeApertura(f.Numero, "codigo", ErroresInventarios.CodigoNoExiste, "El producto no existe."));
            }
            else if (!c.ManejaExistencias)
            {
                f.Errores.Add(new ErrorDeFilaDeApertura(f.Numero, "codigo", ErroresInventarios.CodigoSinExistencias, "El concepto no maneja existencias (BR-CAT-005)."));
            }
            else
            {
                f.Resuelto = c.Id;
                f.Resumen = c;
            }

            var detalle = new List<DetalleError>();
            if (f.Cantidad is not null)
            {
                _ = Validacion.CantidadPositiva("cantidad", f.Cantidad, detalle);
            }
            else if (!f.Errores.Any(e => e.Columna == "cantidad"))
            {
                detalle.Add(new DetalleError("cantidad", "Es obligatoria."));
            }

            if (f.Costo is null)
            {
                f.Errores.Add(new ErrorDeFilaDeApertura(f.Numero, "costo_unitario", ErroresInventarios.CodigoCostoRequerido, "Toda entrada lleva el costo unitario."));
            }
            else
            {
                _ = Validacion.Costo("costo_unitario", f.Costo, detalle);
            }

            f.Errores.AddRange(detalle.Select(d => new ErrorDeFilaDeApertura(f.Numero, d.Campo, ErroresInventarios.CodigoDatosInvalidos, d.Mensaje)));
        }

        foreach (var repetidos in filas.Where(f => f.Resuelto is not null).GroupBy(f => f.Resuelto!.Value).Where(g => g.Count() > 1))
        {
            foreach (var f in repetidos.Skip(1))
            {
                f.Errores.Add(new ErrorDeFilaDeApertura(f.Numero, "codigo", ErroresInventarios.CodigoDatosInvalidos, "El producto está repetido en el archivo."));
            }
        }

        var ids = filas.Where(f => f.Resuelto is not null).Select(f => f.Resuelto!.Value).Distinct().ToList();
        var conMovimientos = await ConMovimientosAsync(sesion, almacen, ids, ct);
        foreach (var f in filas.Where(f => f.Resuelto is { } r && conMovimientos.Contains(r)))
        {
            f.Errores.Add(new ErrorDeFilaDeApertura(f.Numero, "codigo", ErroresInventarios.CodigoAperturaConceptoConMovimientos, "El producto ya tiene movimientos en este almacén: una apertura solo entra a un producto sin movimientos."));
        }
    }

    /// <summary>De los productos dados, los que ya tienen algún movimiento en el almacén.</summary>
    private async Task<HashSet<Guid>> ConMovimientosAsync(SesionActual sesion, Guid almacen, List<Guid> ids, CancellationToken ct)
    {
        var conMovimientos = new HashSet<Guid>();
        foreach (var lote in ids.Chunk(500))
        {
            foreach (var id in await sql.ListarAsync(
                "SELECT DISTINCT concepto_id FROM inv_movimiento WHERE empresa_id = @e AND sucursal_id = @s AND almacen_id = @a AND concepto_id IN (" + string.Join(", ", lote.Select((_, i) => "@c" + i)) + ")",
                l => l.GetGuid(0), ct, [("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@a", almacen), .. lote.Select((c, i) => ("@c" + i, (object?)c))]))
            {
                _ = conMovimientos.Add(id);
            }
        }

        return conMovimientos;
    }

    /// <summary>Todo lo que se aplica o se decide entra en la huella: el almacén, cada línea (producto, cantidad, costo) y qué líneas traen error.</summary>
    private static string Huella(Guid almacen, List<Fila> filas)
    {
        var texto = new StringBuilder().Append(almacen).Append('\n');
        foreach (var f in filas)
        {
            _ = texto.Append(f.Numero).Append('|').Append(f.Resuelto).Append('|').Append(f.Cantidad is { } c ? Utiles.Texto(c) : "-").Append('|').Append(f.Costo is { } k ? Utiles.Texto(k) : "-").Append('|')
                .Append(string.Join(',', f.Errores.Select(e => e.Codigo + ":" + e.Columna))).Append('\n');
        }

        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto.ToString())));
    }
}
