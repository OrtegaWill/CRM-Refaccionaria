using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Inventarios.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Ventas.Contratos;
using Plataforma.Ventas.Dominio;

namespace Plataforma.Ventas.Aplicacion;

/// <summary>Parámetros de VEN (ven/0001). Vacíos por omisión: son datos del negocio.</summary>
public static class ParametrosDeVentas
{
    public const string AlmacenDeVenta = "ven.almacen_venta";
    public const string ListaPorOmision = "ven.lista_precio_por_omision";

    /// <summary>De INV: permite vender sin existencia con autorización (BR-INV-006). Si INV no está, no existe y vale apagado.</summary>
    public const string NegativoPermitido = "inv.negativo_permitido";
}

/// <summary>Una línea pedida, igual para calcular y para confirmar. <see cref="AutorizaNegativo"/> es la única decisión de faltante que viaja (DEC-137 punto 2).</summary>
public sealed record LineaSolicitada(Guid LineaId, Guid ConceptoId, decimal Cantidad, Guid? AlmacenId, decimal? PrecioManual, decimal? DescuentoManual, bool AutorizaNegativo);

/// <summary>Una línea con todo lo que la confirmación necesita: la copia de lo vendido, sus importes, de dónde sale y cuánto falta. El costo se queda aquí: nunca sale en una respuesta de cálculo.</summary>
internal sealed record LineaPreparada(
    LineaSolicitada Solicitud, CopiaDeLoVendido Copia, Guid? AlmacenId, bool MueveInventario, LineaConImportes Importes, Guid? ReglaId, decimal? Disponible, decimal Faltante);

/// <summary>La venta ya calculada con la fecha, el cliente y la lista que rigen.</summary>
internal sealed record VentaPreparada(
    TerceroResumen Cliente, Guid? ListaPrecioId, bool PreciosConImpuesto, string Moneda, DateTimeOffset Fecha, IReadOnlyList<LineaPreparada> Lineas, TotalesDeCalculo Totales, bool ConInventario)
{
    /// <summary>La respuesta de «Calcular» (SPEC-VEN-001 §6.1). Nunca trae el costo ni el margen: las excepciones dicen qué se pedirá autorizar sin revelarlos.</summary>
    public CalculoDePrecios ACalculo(bool incluirExistencia) => new(
        Fecha, Moneda, PreciosConImpuesto,
        [.. Lineas.Select(l => new LineaCalculada(
            l.Solicitud.LineaId, l.Copia.ConceptoId, l.Copia.Tipo, l.Copia.Codigo, l.Copia.Nombre, new UnidadCopiada(l.Copia.UnidadClave, l.Copia.UnidadNombre), l.Importes.Cantidad,
            l.Copia.Precio.ListaPrecioId, l.Importes.PrecioLista, l.Importes.Descuentos, l.Importes.Descuento, l.Importes.PrecioAplicado, l.Importes.ImporteBruto, l.Importes.Base,
            l.Importes.Impuestos, l.Importes.Importe,
            incluirExistencia && l.AlmacenId is { } almacen && l.Disponible is { } disponible ? new ExistenciaDeLinea(almacen, disponible) : null,
            incluirExistencia && l.Faltante > 0 ? new FaltanteDeLinea(l.Faltante) : null,
            [.. l.Importes.Excepciones.Select(x => new ExcepcionPorAutorizar(x.Accion, x.Valor, x.Unidad, x.Limite))],
            []))],
        Totales);
}

/// <summary>Una regla de descuento activa y vigente en la fecha de la operación.</summary>
internal sealed record ReglaVigente(Guid Id, string Tipo, Guid? ConceptoId, Guid? CategoriaId, decimal? CantidadMinima, decimal Porcentaje)
{
    public bool Aplica(Guid conceptoId, Guid? categoriaId, decimal cantidad) => Tipo switch
    {
        TiposDeDescuento.Producto => ConceptoId == conceptoId,
        TiposDeDescuento.Categoria => categoriaId is not null && CategoriaId == categoriaId,
        TiposDeDescuento.Volumen => cantidad >= (CantidadMinima ?? 0m) && Alcanza(conceptoId, categoriaId),
        TiposDeDescuento.Promocion => Alcanza(conceptoId, categoriaId),
        _ => false,
    };

    private bool Alcanza(Guid conceptoId, Guid? categoriaId) => (ConceptoId is null || ConceptoId == conceptoId) && (CategoriaId is null || CategoriaId == categoriaId);
}

/// <summary>
/// Cálculo de precio, descuento e impuestos con los datos reales (SPEC-VEN-001 §5 y §6.1): cliente, lista, copia de lo vendido, reglas de descuento, existencia, costo y margen.
/// Solo lectura: no escribe, no pide idempotencia y nunca crea una solicitud de autorización. La confirmación usa este mismo cálculo: el precio es uno solo en todos los documentos.
/// Todo lo ajeno se pide por contrato (CAT, TER, INV, CORE); VEN solo lee sus reglas de descuento.
/// </summary>
public sealed class CalcularPrecios(
    IContextoOperacion contexto, IReloj reloj, IPermisos permisos, ITerceros terceros, IConceptos conceptos, IPrecios precios, IMargenesMinimos margenes, IParametros parametros,
    IConfiguracionDeEmpresa empresa, IIntegracionOpcional<IExistencias> existencias, ComandosSql sql, IGeneradorIdentificador identificadores) : ICalculoPrecios
{
    public const decimal CantidadMaxima = 9_999_999_999.9999m;

    public async Task<Resultado<CalculoDePrecios>> CalcularAsync(CalcularPreciosPeticion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        var lineas = (peticion.Lineas ?? []).Select(l => new LineaSolicitada(l.LineaId ?? identificadores.Nuevo(), l.ConceptoId, l.Cantidad, l.AlmacenId, l.PrecioManual, l.DescuentoManual, false)).ToList();
        var preparada = await PrepararAsync(peticion.ClienteId, lineas, paraConfirmar: false, cancelacion);
        return preparada.EsCorrecto ? Resultado.Correcto(preparada.Valor.ACalculo(peticion.IncluirExistencia ?? true)) : Resultado.Fallo<CalculoDePrecios>(preparada.Error!);
    }

    /// <summary>
    /// Valida y calcula. Con <paramref name="paraConfirmar"/> responde con los códigos de «Confirmar»: el cliente o el concepto que no existe es un 422 propio (no un 404),
    /// el cliente bloqueado no compra y una línea con existencias necesita almacén de salida.
    /// </summary>
    internal async Task<Resultado<VentaPreparada>> PrepararAsync(Guid? clienteId, IReadOnlyList<LineaSolicitada> lineas, bool paraConfirmar, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var fecha = Utiles.Truncar(reloj.Ahora);
        if (Forma(lineas) is { } mal)
        {
            return Resultado.Fallo<VentaPreparada>(mal);
        }

        var concedidos = await permisos.DeLaSesionAsync(cancelacion);
        if (lineas.Any(l => l.DescuentoManual is not null) && !concedidos.Tiene(PermisosDeVentas.DescuentoManual))
        {
            return Resultado.Fallo<VentaPreparada>(ErroresVentas.PermisoDenegado(PermisosDeVentas.DescuentoManual));
        }

        if (lineas.Any(l => l.PrecioManual is not null) && !concedidos.Tiene(PermisosDeVentas.PrecioModificar))
        {
            return Resultado.Fallo<VentaPreparada>(ErroresVentas.PermisoDenegado(PermisosDeVentas.PrecioModificar));
        }

        // Cliente: sin clienteId, el «público en general» de la empresa (BR-TER-005).
        var cliente = clienteId is { } id ? await terceros.ObtenerAsync(sesion.EmpresaId, id, cancelacion) : await terceros.PublicoEnGeneralAsync(sesion.EmpresaId, cancelacion);
        if (cliente is null)
        {
            return Resultado.Fallo<VentaPreparada>(paraConfirmar ? ErroresVentas.ClienteInvalido() : ErroresVentas.NoExiste("El cliente"));
        }

        if (cliente.Estado != "activo" || (!cliente.EsPublicoGeneral && !cliente.Roles.Contains("cliente")))
        {
            return Resultado.Fallo<VentaPreparada>(ErroresVentas.ClienteInvalido());
        }

        if (paraConfirmar && cliente.BloqueadoVentas)
        {
            return Resultado.Fallo<VentaPreparada>(ErroresVentas.ClienteEstaBloqueado());
        }

        var moneda = await empresa.MonedaAsync(sesion.EmpresaId, cancelacion) ?? string.Empty;
        if (lineas.Count == 0)
        {
            var conImpuesto = await empresa.PreciosConImpuestoAsync(sesion.EmpresaId, cancelacion) ?? true;
            return Resultado.Correcto(new VentaPreparada(cliente, null, conImpuesto, moneda, fecha, [], CalculadoraDePrecios.Totalizar([]), false));
        }

        // Conceptos: existen en la empresa y no están inactivos. Descontinuado y sustituido sí se venden (duda N9).
        var resumenes = await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. lineas.Select(l => l.ConceptoId).Distinct()], cancelacion);
        for (var i = 0; i < lineas.Count; i++)
        {
            if (!resumenes.TryGetValue(lineas[i].ConceptoId, out var resumen))
            {
                return Resultado.Fallo<VentaPreparada>(paraConfirmar ? ErroresVentas.ConceptoInvalido($"lineas[{i}].conceptoId") : ErroresVentas.NoExiste("El concepto"));
            }

            if (resumen.Estado == "inactivo")
            {
                return Resultado.Fallo<VentaPreparada>(ErroresVentas.ConceptoEstaInactivo($"lineas[{i}].conceptoId"));
            }
        }

        // Lista: la del cliente y, si no tiene, la de la empresa (parámetro). Sin ninguna, un 422 claro: nunca se elige una lista al azar.
        var condiciones = await terceros.CondicionesDeClienteAsync(sesion.EmpresaId, cliente.Id, cancelacion);
        var listaId = condiciones?.ListaPrecioId ?? await ParametroGuidAsync(ParametrosDeVentas.ListaPorOmision, cancelacion);
        if (listaId is not { } lista)
        {
            return Resultado.Fallo<VentaPreparada>(ErroresVentas.SinListaDePrecios());
        }

        var copias = new Dictionary<Guid, CopiaDeLoVendido>();
        var sinPrecio = new List<DetalleError>();
        for (var i = 0; i < lineas.Count; i++)
        {
            var conceptoId = lineas[i].ConceptoId;
            if (!copias.ContainsKey(conceptoId) && await precios.CopiaParaLaLineaAsync(sesion.EmpresaId, conceptoId, lista, fecha, cancelacion) is { } copia && copia.Precio.Importe > 0)
            {
                copias[conceptoId] = copia;
            }

            if (!copias.ContainsKey(conceptoId))
            {
                // Sin precio vigente, o con precio de lista en cero: no se vende (duda N11).
                sinPrecio.Add(new DetalleError($"lineas[{i}].conceptoId", "Sin precio vigente."));
            }
        }

        if (sinPrecio.Count > 0)
        {
            return Resultado.Fallo<VentaPreparada>(ErroresVentas.SinPrecio(sinPrecio));
        }

        // Existencia y costo promedio, solo con INV habilitado y para lo que maneja existencias (BR-CAT-005).
        var inventario = await existencias.ObtenerAsync(cancelacion);
        var almacenPorOmision = inventario is null ? null : await ParametroGuidAsync(ParametrosDeVentas.AlmacenDeVenta, cancelacion);
        var almacenes = new Guid?[lineas.Count];
        var consultadas = new Dictionary<(Guid Almacen, Guid Concepto), ExistenciaConsultada>();
        if (inventario is not null)
        {
            for (var i = 0; i < lineas.Count; i++)
            {
                if (!copias[lineas[i].ConceptoId].ManejaExistencias)
                {
                    continue;
                }

                almacenes[i] = lineas[i].AlmacenId ?? almacenPorOmision;
                if (almacenes[i] is null && paraConfirmar)
                {
                    return Resultado.Fallo<VentaPreparada>(ErroresVentas.SinAlmacen($"lineas[{i}].almacenId"));
                }
            }

            foreach (var grupo in lineas.Select((l, i) => (l.ConceptoId, Almacen: almacenes[i])).Where(x => x.Almacen is not null).GroupBy(x => x.Almacen!.Value))
            {
                var consulta = await inventario.ConsultarVariosAsync(grupo.Key, [.. grupo.Select(x => x.ConceptoId).Distinct()], cancelacion);
                if (!consulta.EsCorrecto)
                {
                    // Un almacén que no es de la sucursal de la sesión: es una referencia, no el recurso (422).
                    return Resultado.Fallo<VentaPreparada>(ErroresVentas.DatoInvalido("almacenId", "El almacén no existe en esta sucursal."));
                }

                foreach (var e in consulta.Valor)
                {
                    consultadas[(grupo.Key, e.ConceptoId)] = e;
                }
            }
        }

        // Reglas de descuento vigentes y límites de quien vende. Un límite sin definir vale 0 (DEC-131 punto 2).
        var reglas = await ReglasVigentesAsync(sesion.EmpresaId, fecha, cancelacion);
        var limites = new LimitesDeQuienVende(
            LimitesDeQuienVende.Efectivo(concedidos.De(PermisosDeVentas.DescuentoManual)?.Limite), LimitesDeQuienVende.Efectivo(concedidos.De(PermisosDeVentas.PrecioModificar)?.Limite));
        var minimos = new Dictionary<Guid, decimal?>();
        var restante = consultadas.ToDictionary(c => c.Key, c => c.Value.Disponible);
        var preparadas = new List<LineaPreparada>();
        for (var i = 0; i < lineas.Count; i++)
        {
            var linea = lineas[i];
            var copia = copias[linea.ConceptoId];
            var existencia = almacenes[i] is { } almacen && consultadas.TryGetValue((almacen, linea.ConceptoId), out var c) ? c : null;
            decimal? costo = existencia?.CostoPromedio;
            decimal? minimo = null;
            if (costo is > 0)
            {
                if (!minimos.TryGetValue(linea.ConceptoId, out minimo))
                {
                    minimo = minimos[linea.ConceptoId] = await margenes.MinimoAsync(sesion.EmpresaId, linea.ConceptoId, copia.CategoriaId, cancelacion);
                }
            }

            var (candidatos, reglaPorTipo) = Candidatos(reglas, condiciones, copia, linea.Cantidad, fecha);
            var importes = CalculadoraDePrecios.CalcularLinea(
                new LineaPorCalcular(
                    linea.Cantidad, copia.Precio.Importe, linea.PrecioManual, linea.DescuentoManual, candidatos, [.. copia.Impuestos.Select(x => new ImpuestoAplicable(x.Clave, x.Nombre, x.Tasa))], costo, minimo),
                copia.Precio.ImpuestoIncluido, limites);

            // El faltante se acumula por producto y almacén: dos líneas del mismo producto no cuentan dos veces el mismo disponible.
            var faltante = 0m;
            if (existencia is not null)
            {
                var llave = (almacenes[i]!.Value, linea.ConceptoId);
                faltante = Math.Max(0m, linea.Cantidad - Math.Max(0m, restante[llave]));
                restante[llave] -= linea.Cantidad;
            }

            preparadas.Add(new LineaPreparada(
                linea, copia, almacenes[i], inventario is not null && copia.ManejaExistencias, importes, reglaPorTipo.GetValueOrDefault(importes.Descuento.Tipo), existencia?.Disponible, faltante));
        }

        var totales = CalculadoraDePrecios.Totalizar([.. preparadas.Select(p => p.Importes)]);
        return Resultado.Correcto(new VentaPreparada(cliente, lista, copias[lineas[0].ConceptoId].Precio.ImpuestoIncluido, moneda, fecha, preparadas, totales, inventario is not null));
    }

    /// <summary>Forma de las líneas: todo error de forma junto, y BR-VEN-004 si una línea trae precio y descuento a mano a la vez.</summary>
    private static ErrorRegla? Forma(IReadOnlyList<LineaSolicitada> lineas)
    {
        var errores = new List<DetalleError>();
        var vistos = new HashSet<Guid>();
        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            if (l.LineaId == Guid.Empty || !vistos.Add(l.LineaId))
            {
                errores.Add(new DetalleError($"lineas[{i}].lineaId", "Es obligatorio y no se repite dentro del documento."));
            }

            if (l.ConceptoId == Guid.Empty)
            {
                errores.Add(new DetalleError($"lineas[{i}].conceptoId", "Es obligatorio."));
            }

            if (l.Cantidad <= 0 || l.Cantidad > CantidadMaxima || Utiles.PasaDe(l.Cantidad, 4))
            {
                errores.Add(new DetalleError($"lineas[{i}].cantidad", "Debe ser mayor que cero, con cuatro decimales como máximo."));
            }

            if (l.PrecioManual is { } precio && (precio <= 0 || precio > CantidadMaxima || Utiles.PasaDe(precio, 4)))
            {
                errores.Add(new DetalleError($"lineas[{i}].precioManual", "Debe ser mayor que cero, con cuatro decimales como máximo."));
            }

            if (l.DescuentoManual is { } descuento && (descuento <= 0 || descuento > 100 || Utiles.PasaDe(descuento, 4)))
            {
                errores.Add(new DetalleError($"lineas[{i}].descuentoManual", "Debe ser mayor que 0 y hasta 100, con cuatro decimales como máximo."));
            }
        }

        if (errores.Count > 0)
        {
            return ErroresVentas.DatosInvalidos(errores);
        }

        for (var i = 0; i < lineas.Count; i++)
        {
            if (lineas[i].PrecioManual is not null && lineas[i].DescuentoManual is not null)
            {
                return ErroresVentas.PrecioYDescuentoALaVez($"lineas[{i}]");
            }
        }

        return null;
    }

    /// <summary>Los candidatos automáticos de una línea: el del cliente (con su vigencia y su tope) y el mayor de cada tipo de regla. También dice qué regla respalda cada tipo.</summary>
    private static (IReadOnlyList<DescuentoCandidato> Candidatos, Dictionary<string, Guid?> ReglaPorTipo) Candidatos(
        IReadOnlyList<ReglaVigente> reglas, CondicionesDeCliente? condiciones, CopiaDeLoVendido copia, decimal cantidad, DateTimeOffset fecha)
    {
        var candidatos = new List<DescuentoCandidato>();
        var reglaPorTipo = new Dictionary<string, Guid?>();
        foreach (var grupo in reglas.Where(r => r.Aplica(copia.ConceptoId, copia.CategoriaId, cantidad)).GroupBy(r => r.Tipo))
        {
            var mayor = grupo.OrderByDescending(r => r.Porcentaje).ThenBy(r => r.Id).First();
            candidatos.Add(new DescuentoCandidato(mayor.Tipo, mayor.Porcentaje));
            reglaPorTipo[mayor.Tipo] = mayor.Id;
        }

        if (condiciones?.DescuentoPorcentaje is { } porcentaje && porcentaje > 0)
        {
            // BR-VEN-005: fuera de su vigencia o sobre su tope no se aplica, y no se recorta al tope (duda N14).
            var motivo = (condiciones.DescuentoDesde is { } desde && fecha < desde) || (condiciones.DescuentoHasta is { } hasta && fecha > hasta)
                ? TiposDeDescuento.FueraDeVigencia
                : condiciones.DescuentoTope is { } tope && porcentaje > tope ? TiposDeDescuento.SobreTope : null;
            candidatos.Add(new DescuentoCandidato(TiposDeDescuento.Cliente, porcentaje, motivo));
        }

        return (candidatos, reglaPorTipo);
    }

    private async Task<IReadOnlyList<ReglaVigente>> ReglasVigentesAsync(Guid empresaId, DateTimeOffset fecha, CancellationToken cancelacion) =>
        await sql.ListarAsync(
            "SELECT id, tipo, concepto_id, categoria_id, cantidad_minima, porcentaje FROM ven_regla_descuento WHERE empresa_id = @e AND activa = 1 AND vigente_desde <= @f AND (vigente_hasta IS NULL OR vigente_hasta >= @f)",
            l => new ReglaVigente(l.GetGuid(0), l.GetString(1), Utiles.GuidONulo(l, 2), Utiles.GuidONulo(l, 3), Utiles.DecimalONulo(l, 4), l.GetDecimal(5)),
            cancelacion, ("@e", empresaId), ("@f", fecha));

    /// <summary>Un parámetro que guarda un identificador; vacío, ausente o mal formado es «sin definir».</summary>
    private async Task<Guid?> ParametroGuidAsync(string codigo, CancellationToken cancelacion)
    {
        var parametro = await parametros.ObtenerAsync(codigo, cancelacion);
        return parametro.EsCorrecto && Guid.TryParse(parametro.Valor.Valor, out var id) ? id : null;
    }
}
