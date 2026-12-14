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
public sealed record LineaSolicitada(
    Guid LineaId, Guid ConceptoId, decimal Cantidad, Guid? AlmacenId, decimal? PrecioManual, decimal? DescuentoManual, bool AutorizaNegativo, Guid? CotizacionLineaId = null, LineaFirme? Firme = null,
    decimal? PrecioConvenido = null, CopiaFirme? FirmeDeOrigen = null, bool SurtidaPorOrigen = false, Guid? OrigenLineaId = null);

/// <summary>Una autorización de la cotización que la venta hereda sin consumir otra (SPEC-VEN-002 §5.1, duda T2).</summary>
public sealed record AutorizacionHeredada(string Accion, string Excepcion, Guid AutorizacionId, Guid AutorizadorId);

/// <summary>
/// Lo cotizado de una línea que se convierte, mientras la cotización esté vigente (BR-VEN-001, BR-VEN-002): precio de lista, lista, descuento e impuestos son los copiados
/// y con ellos se vuelve a calcular el importe de la cantidad que se convierte con el mismo algoritmo de la venta. Sin excepciones: ya se autorizaron al cotizar.
/// <see cref="PrecioOrigen"/> es el cotizado (IT-603), nunca el de hoy; en la copia de otro módulo, el que esa copia guardó (IT-619).
/// </summary>
public sealed record LineaFirme(
    Guid CotizacionLineaId, string Tipo, string Codigo, string Nombre, string UnidadClave, string UnidadNombre, Guid ListaPrecioId, decimal PrecioLista, decimal? PrecioManual,
    string DescuentoTipo, decimal DescuentoPorcentaje, Guid? ReglaId, bool PreciosConImpuesto, IReadOnlyList<ImpuestoAplicable> Impuestos, IReadOnlyList<AutorizacionHeredada> Autorizaciones,
    string? PrecioOrigen = null);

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
            l.Copia.Precio.ListaPrecioId, l.Importes.PrecioLista, l.Copia.Precio.Origen, l.Importes.Descuentos, l.Importes.Descuento, l.Importes.PrecioAplicado, l.Importes.ImporteBruto, l.Importes.Base,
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
    IConfiguracionDeEmpresa empresa, IIntegracionOpcional<IExistencias> existencias, ComandosSql sql, IGeneradorIdentificador identificadores, CotizacionDeOrigen origen) : ICalculoPrecios, ICalculoPorOrigen
{
    public const decimal CantidadMaxima = 9_999_999_999.9999m;

    public async Task<Resultado<CalculoDePrecios>> CalcularAsync(CalcularPreciosPeticion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        var lineas = (peticion.Lineas ?? []).Select(l => new LineaSolicitada(l.LineaId ?? identificadores.Nuevo(), l.ConceptoId, l.Cantidad, l.AlmacenId, l.PrecioManual, l.DescuentoManual, false, l.CotizacionLineaId)).ToList();
        var clienteId = peticion.ClienteId;
        if (peticion.CotizacionId is { } cotizacionId || lineas.Any(l => l.CotizacionLineaId is not null))
        {
            // Calcular con una cotización de origen: los mismos precios firmes que usará la confirmación, sin bloquear nada.
            if (peticion.CotizacionId is not { } origenId)
            {
                return Resultado.Fallo<CalculoDePrecios>(ErroresVentas.DatoInvalido("cotizacionId", "Es obligatorio cuando una línea trae cotizacionLineaId."));
            }

            var resuelta = await origen.ResolverAsync(origenId, peticion.ClienteId, lineas, bloquear: false, cancelacion);
            if (!resuelta.EsCorrecto)
            {
                return Resultado.Fallo<CalculoDePrecios>(resuelta.Error!);
            }

            lineas = [.. resuelta.Valor.Lineas];
            clienteId = resuelta.Valor.ClienteId;
        }

        var preparada = await PrepararAsync(clienteId, lineas, paraConfirmar: false, cancelacion);
        return preparada.EsCorrecto ? Resultado.Correcto(preparada.Valor.ACalculo(peticion.IncluirExistencia ?? true)) : Resultado.Fallo<CalculoDePrecios>(preparada.Error!);
    }

    /// <summary>
    /// El cálculo para un documento de otro módulo (SPEC-TAL-002 §6.1 punto 3): el mismo <see cref="PrepararAsync"/> con las formas «precio convenido» y «firme».
    /// No pide <c>ven.precio.modificar</c> ni excepciones de precio para el convenido: de su política responde quien llama.
    /// </summary>
    async Task<Resultado<CalculoDePrecios>> ICalculoPorOrigen.CalcularAsync(CalcularPorOrigenPeticion peticion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(peticion);
        if (peticion.ClienteId == Guid.Empty)
        {
            return Resultado.Fallo<CalculoDePrecios>(ErroresVentas.DatoInvalido("clienteId", "Es obligatorio."));
        }

        var lineas = (peticion.Lineas ?? [])
            .Select(l => new LineaSolicitada(l.LineaId, l.ConceptoId, l.Cantidad, l.AlmacenId, null, l.DescuentoManual, false, PrecioConvenido: l.PrecioConvenido, FirmeDeOrigen: l.Firme))
            .ToList();
        var preparada = await PrepararAsync(peticion.ClienteId, lineas, paraConfirmar: false, cancelacion);
        return preparada.EsCorrecto ? Resultado.Correcto(preparada.Valor.ACalculo(peticion.IncluirExistencia)) : Resultado.Fallo<CalculoDePrecios>(preparada.Error!);
    }

    /// <summary>
    /// Valida y calcula. Con <paramref name="paraConfirmar"/> responde con los códigos de «Confirmar»: el cliente o el concepto que no existe es un 422 propio (no un 404),
    /// el cliente bloqueado no compra y una línea con existencias necesita almacén de salida.
    /// </summary>
    internal async Task<Resultado<VentaPreparada>> PrepararAsync(Guid? clienteId, IReadOnlyList<LineaSolicitada> lineas, bool paraConfirmar, CancellationToken cancelacion, bool paraCotizar = false)
    {
        // Cotizar usa este mismo cálculo (SPEC-VEN-002 §5.1): responde con los códigos de «Confirmar» y admite al prospecto; no exige almacén ni bloquea por cliente bloqueado.
        var codigosDeConfirmar = paraConfirmar || paraCotizar;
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
            return Resultado.Fallo<VentaPreparada>(codigosDeConfirmar ? ErroresVentas.ClienteInvalido() : ErroresVentas.NoExiste("El cliente"));
        }

        if (cliente.Estado != "activo" || (!cliente.EsPublicoGeneral && !cliente.Roles.Contains("cliente") && !(paraCotizar && cliente.Roles.Contains("prospecto"))))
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
                return Resultado.Fallo<VentaPreparada>(codigosDeConfirmar ? ErroresVentas.ConceptoInvalido($"lineas[{i}].conceptoId") : ErroresVentas.NoExiste("El concepto"));
            }

            if (resumen.Estado == "inactivo")
            {
                return Resultado.Fallo<VentaPreparada>(ErroresVentas.ConceptoEstaInactivo($"lineas[{i}].conceptoId"));
            }
        }

        // Por origen: el precio convenido solo en conceptos sin existencias, y la copia firme toma del catálogo lo que no cambia el importe (tipo, código, nombre, unidad).
        for (var i = 0; i < lineas.Count; i++)
        {
            if (lineas[i].PrecioConvenido is not null && resumenes[lineas[i].ConceptoId].ManejaExistencias)
            {
                return Resultado.Fallo<VentaPreparada>(ErroresVentas.PrecioConvenidoEnConceptoConExistencias($"lineas[{i}].precioConvenido"));
            }
        }

        if (lineas.Any(l => l.FirmeDeOrigen is not null))
        {
            lineas = [.. lineas.Select(l => l.FirmeDeOrigen is { } f ? l with { Firme = DeOrigen(f, resumenes[l.ConceptoId]) } : l)];
        }

        // Lista: al convertir una cotización, la cotizada también para las líneas nuevas (BR-CAT-007: un documento usa una sola lista). Si no, la del cliente y, si no tiene, la de la
        // empresa (parámetro). Sin ninguna, un 422 claro: nunca se elige una lista al azar. Sin líneas de lista (todo convenido o firme) no hace falta.
        var condiciones = await terceros.CondicionesDeClienteAsync(sesion.EmpresaId, cliente.Id, cancelacion);
        var cotizada = lineas.Select(l => l.Firme).FirstOrDefault(f => f is not null && f.CotizacionLineaId != Guid.Empty)?.ListaPrecioId;
        var lista = cotizada ?? condiciones?.ListaPrecioId ?? await ParametroGuidAsync(ParametrosDeVentas.ListaPorOmision, cancelacion);
        if (lista is null && lineas.Any(l => l.Firme is null && l.PrecioConvenido is null))
        {
            return Resultado.Fallo<VentaPreparada>(ErroresVentas.SinListaDePrecios());
        }

        // Una sola petición al catálogo por todos los conceptos de lista (IT-384, P-12b), en vez de una por concepto.
        var copias = new Dictionary<Guid, CopiaDeLoVendido>();
        var deLista = lineas.Where(l => l.Firme is null && l.PrecioConvenido is null).Select(l => l.ConceptoId).Distinct().ToList();
        if (deLista.Count > 0)
        {
            foreach (var (conceptoDeCopia, copia) in await precios.CopiasParaLasLineasAsync(sesion.EmpresaId, deLista, lista!.Value, fecha, cancelacion))
            {
                if (copia.Precio.Importe > 0)
                {
                    copias[conceptoDeCopia] = copia;
                }
            }
        }

        var sinPrecio = new List<DetalleError>();
        for (var i = 0; i < lineas.Count; i++)
        {
            var conceptoId = lineas[i].ConceptoId;
            if (lineas[i].Firme is not null || lineas[i].PrecioConvenido is not null)
            {
                continue;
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

        // La copia de cada línea: la del catálogo de hoy o, si viene de una cotización vigente, la cotizada (el mismo concepto puede ir con los dos precios en una venta).
        var convenidas = await CopiasConvenidasAsync(sesion.EmpresaId, lineas, lista, resumenes, fecha, cancelacion);
        var actuales = await CopiasActualesDeFirmesAsync(sesion.EmpresaId, lineas, lista, fecha, cancelacion);
        var copiaDe = new CopiaDeLoVendido[lineas.Count];
        for (var i = 0; i < lineas.Count; i++)
        {
            copiaDe[i] = lineas[i].Firme is { } firme
                ? CopiaFirme(lineas[i].ConceptoId, firme, resumenes[lineas[i].ConceptoId], fecha, actuales.GetValueOrDefault((lista ?? firme.ListaPrecioId, lineas[i].ConceptoId)))
                : lineas[i].PrecioConvenido is not null ? convenidas[lineas[i].ConceptoId] : copias[lineas[i].ConceptoId];
        }

        // BR-CAT-007: una sola forma de precio por documento. El encabezado la copia y FIS la aplica a todas las líneas; la lista cotizada pudo cambiar de forma desde que se cotizó.
        // Solo cuentan las líneas cuya forma viene de una lista o de una copia. El precio convenido sin precio en la lista toma la de la empresa (SPEC-TAL-002 §6.1) y queda fuera
        // hasta que el dueño decida qué forma le toca; su copia se reconoce porque no tiene precio de catálogo.
        var conForma = Enumerable.Range(0, lineas.Count)
            .Where(i => !(lineas[i].Firme is null && lineas[i].PrecioConvenido is not null && copiaDe[i].Precio.PrecioId == Guid.Empty))
            .ToList();
        var otraForma = conForma
            .Where(i => copiaDe[i].Precio.ImpuestoIncluido != copiaDe[conForma[0]].Precio.ImpuestoIncluido)
            .Select(i => new DetalleError($"lineas[{i}]", "BR-CAT-007: la línea expresa el precio (con impuesto incluido o desglosado) distinto que las demás; un documento usa una sola forma."))
            .ToList();
        if (otraForma.Count > 0)
        {
            return Resultado.Fallo<VentaPreparada>(ErroresVentas.DatosInvalidos(otraForma));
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
                // Surtida por origen (BR-VEN-011): el módulo de origen ya la sacó de INV; VEN no pide almacén ni existencia para ella.
                if (!copiaDe[i].ManejaExistencias || lineas[i].SurtidaPorOrigen)
                {
                    continue;
                }

                almacenes[i] = lineas[i].AlmacenId ?? almacenPorOmision;
                if (almacenes[i] is null && paraConfirmar && !paraCotizar)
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
        // El mínimo de cada concepto que lo necesita, en una sola petición: solo las líneas de lista con costo (la misma condición del ciclo de abajo).
        var porMinimo = new List<ConceptoConCategoria>();
        for (var i = 0; i < lineas.Count; i++)
        {
            var existenciaDeLinea = almacenes[i] is { } a && consultadas.TryGetValue((a, lineas[i].ConceptoId), out var cc) ? cc : null;
            if (lineas[i].Firme is null && existenciaDeLinea?.CostoPromedio is > 0)
            {
                porMinimo.Add(new ConceptoConCategoria(lineas[i].ConceptoId, copiaDe[i].CategoriaId));
            }
        }

        var minimos = porMinimo.Count > 0 ? await margenes.MinimosAsync(sesion.EmpresaId, porMinimo, cancelacion) : new Dictionary<Guid, decimal?>();
        var restante = consultadas.ToDictionary(c => c.Key, c => c.Value.Disponible);
        var preparadas = new List<LineaPreparada>();
        for (var i = 0; i < lineas.Count; i++)
        {
            var linea = lineas[i];
            var copia = copiaDe[i];
            var existencia = almacenes[i] is { } almacen && consultadas.TryGetValue((almacen, linea.ConceptoId), out var c) ? c : null;
            decimal? costo = linea.Firme is null ? existencia?.CostoPromedio : null;
            decimal? minimo = null;
            if (costo is > 0)
            {
                minimo = minimos.GetValueOrDefault(linea.ConceptoId);
            }

            var (candidatos, reglaPorTipo) = linea.Firme is null ? Candidatos(reglas, condiciones, copia, linea.Cantidad, fecha) : (Array.Empty<DescuentoCandidato>(), new Dictionary<string, Guid?>());
            LineaConImportes importes;
            if (linea.Firme is { } f)
            {
                // Precio firme: el mismo algoritmo con lo cotizado. Sus excepciones ya se autorizaron al cotizar, y con otro cliente o con otro precio la línea ni siquiera llega aquí.
                importes = CalculadoraDePrecios.CalcularLinea(
                    new LineaPorCalcular(
                        linea.Cantidad, f.PrecioLista, f.PrecioManual, null, f.DescuentoTipo == TiposDeDescuento.Ninguno ? [] : [new DescuentoCandidato(f.DescuentoTipo, f.DescuentoPorcentaje)], f.Impuestos),
                    f.PreciosConImpuesto, limites) with
                { Excepciones = [] };
            }
            else if (linea.PrecioConvenido is { } convenido)
            {
                // Precio convenido: sustituye al de lista y excluye descuentos; sin excepción de precio (la política es de quien llama) ni de margen (no hay existencias ni costo).
                importes = CalculadoraDePrecios.CalcularLinea(
                    new LineaPorCalcular(linea.Cantidad, copia.Precio.Importe, convenido, null, [], [.. copia.Impuestos.Select(x => new ImpuestoAplicable(x.Clave, x.Nombre, x.Tasa))]),
                    copia.Precio.ImpuestoIncluido, limites) with
                { Excepciones = [] };
            }
            else
            {
                importes = CalculadoraDePrecios.CalcularLinea(
                    new LineaPorCalcular(
                        linea.Cantidad, copia.Precio.Importe, linea.PrecioManual, linea.DescuentoManual, candidatos, [.. copia.Impuestos.Select(x => new ImpuestoAplicable(x.Clave, x.Nombre, x.Tasa))], costo, minimo),
                    copia.Precio.ImpuestoIncluido, limites);
            }

            // El faltante se acumula por producto y almacén: dos líneas del mismo producto no cuentan dos veces el mismo disponible.
            var faltante = 0m;
            if (existencia is not null)
            {
                var llave = (almacenes[i]!.Value, linea.ConceptoId);
                faltante = Math.Max(0m, linea.Cantidad - Math.Max(0m, restante[llave]));
                restante[llave] -= linea.Cantidad;
            }

            preparadas.Add(new LineaPreparada(
                linea, copia, almacenes[i], inventario is not null && copia.ManejaExistencias && !linea.SurtidaPorOrigen, importes, linea.Firme is { } firmeDeLinea ? firmeDeLinea.ReglaId : reglaPorTipo.GetValueOrDefault(importes.Descuento.Tipo), existencia?.Disponible, faltante));
        }

        var totales = CalculadoraDePrecios.Totalizar([.. preparadas.Select(p => p.Importes)]);
        return Resultado.Correcto(new VentaPreparada(cliente, lista ?? copiaDe[0].Precio.ListaPrecioId, copiaDe[0].Precio.ImpuestoIncluido, moneda, fecha, preparadas, totales, inventario is not null));
    }

    /// <summary>La copia de una línea que viene de una cotización vigente: lo cotizado, con la existencia, la categoría y la marca que el catálogo diga hoy (el precio de hoy no se usa). Sin precio en la lista, o sin cotización de por medio, las pone el concepto (DEC-267).</summary>
    private static CopiaDeLoVendido CopiaFirme(Guid conceptoId, LineaFirme firme, ConceptoResumen resumen, DateTimeOffset fecha, CopiaDeLoVendido? actual)
    {
        return new CopiaDeLoVendido(
            conceptoId, firme.Tipo, firme.Codigo, firme.Nombre, resumen.UnidadMedidaId, resumen.ManejaExistencias,
            new PrecioVigente(Guid.Empty, conceptoId, firme.ListaPrecioId, firme.PrecioLista, firme.PreciosConImpuesto, Guid.Empty, fecha, null, firme.PrecioOrigen),
            [.. firme.Impuestos.Select(x => new ImpuestoDeConcepto(Guid.Empty, x.Clave, x.Nombre, x.Tasa))], firme.UnidadClave, firme.UnidadNombre,
            actual?.CategoriaId ?? resumen.CategoriaId, actual?.CategoriaNombre ?? resumen.CategoriaNombre, actual?.MarcaNombre ?? resumen.MarcaNombre);
    }

    /// <summary>
    /// Lo que el catálogo dice hoy de los conceptos de las líneas firmes que vienen de una cotización (categoría y marca), por lista y concepto, en una petición por lista.
    /// La copia por origen (sin cotización) no consulta precios (SPEC-TAL-002 §6.1 punto 3).
    /// </summary>
    private async Task<Dictionary<(Guid Lista, Guid Concepto), CopiaDeLoVendido>> CopiasActualesDeFirmesAsync(
        Guid empresaId, IReadOnlyList<LineaSolicitada> lineas, Guid? lista, DateTimeOffset fecha, CancellationToken cancelacion)
    {
        var resultado = new Dictionary<(Guid, Guid), CopiaDeLoVendido>();
        var grupos = lineas.Where(l => l.Firme is { } f && f.CotizacionLineaId != Guid.Empty).GroupBy(l => lista ?? l.Firme!.ListaPrecioId);
        foreach (var grupo in grupos)
        {
            foreach (var (id, copia) in await precios.CopiasParaLasLineasAsync(empresaId, [.. grupo.Select(l => l.ConceptoId).Distinct()], grupo.Key, fecha, cancelacion))
            {
                resultado[(grupo.Key, id)] = copia;
            }
        }

        return resultado;
    }

    /// <summary>Una copia firme de otro módulo como <see cref="LineaFirme"/>: el importe y el origen del precio (IT-619) salen de la copia; tipo, código, nombre y unidad, del catálogo.</summary>
    private static LineaFirme DeOrigen(CopiaFirme f, ConceptoResumen resumen) => new(
        Guid.Empty, resumen.Tipo, resumen.Codigo, resumen.Nombre, resumen.UnidadClave ?? string.Empty, resumen.UnidadNombre ?? string.Empty, f.ListaPrecioId, f.PrecioLista, f.PrecioConvenido,
        f.DescuentoTipo, f.DescuentoPorcentaje, null, f.PreciosConImpuesto, [.. f.Impuestos.Select(x => new ImpuestoAplicable(x.Clave, x.Nombre, x.Tasa))], [], f.OrigenPrecio);

    /// <summary>
    /// La copia de las líneas con precio convenido: la de la lista si hay precio en ella (precio de lista informativo) y, si no, la del concepto con sus impuestos vigentes
    /// (<c>IConceptos.ImpuestosAsync</c>, K5), precio de lista cero y la forma de precios de la empresa. No exige precio de lista vigente.
    /// </summary>
    private async Task<Dictionary<Guid, CopiaDeLoVendido>> CopiasConvenidasAsync(
        Guid empresaId, IReadOnlyList<LineaSolicitada> lineas, Guid? lista, IReadOnlyDictionary<Guid, ConceptoResumen> resumenes, DateTimeOffset fecha, CancellationToken cancelacion)
    {
        var resultado = new Dictionary<Guid, CopiaDeLoVendido>();
        var ids = lineas.Where(l => l.PrecioConvenido is not null && l.Firme is null).Select(l => l.ConceptoId).Distinct().ToList();
        var deLista = lista is { } l && ids.Count > 0 ? await precios.CopiasParaLasLineasAsync(empresaId, ids, l, fecha, cancelacion) : new Dictionary<Guid, CopiaDeLoVendido>();
        var faltan = new List<Guid>();
        foreach (var id in ids)
        {
            if (deLista.TryGetValue(id, out var copia))
            {
                resultado[id] = copia;
            }
            else
            {
                faltan.Add(id);
            }
        }

        if (faltan.Count == 0)
        {
            return resultado;
        }

        var impuestos = await conceptos.ImpuestosAsync(empresaId, faltan, cancelacion);
        var conImpuesto = await empresa.PreciosConImpuestoAsync(empresaId, cancelacion) ?? true;
        foreach (var id in faltan)
        {
            var r = resumenes[id];
            resultado[id] = new CopiaDeLoVendido(
                id, r.Tipo, r.Codigo, r.Nombre, r.UnidadMedidaId, r.ManejaExistencias, new PrecioVigente(Guid.Empty, id, lista ?? Guid.Empty, 0m, conImpuesto, Guid.Empty, fecha, null),
                impuestos.TryGetValue(id, out var deConcepto) ? deConcepto : [], r.UnidadClave ?? string.Empty, r.UnidadNombre ?? string.Empty, r.CategoriaId, r.CategoriaNombre, r.MarcaNombre);
        }

        return resultado;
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

            if (l.PrecioConvenido is { } convenido && !PrecioValido(convenido))
            {
                errores.Add(new DetalleError($"lineas[{i}].precioConvenido", "Debe ser mayor que cero, con cuatro decimales como máximo."));
            }

            if (l.FirmeDeOrigen is { } f)
            {
                if (l.DescuentoManual is not null || l.PrecioConvenido is not null)
                {
                    errores.Add(new DetalleError($"lineas[{i}].firme", "Una línea va en una sola forma: de lista, con precio convenido o firme."));
                }

                if (f.PrecioLista < 0 || f.PrecioLista > CantidadMaxima || (f.PrecioConvenido is { } fc && !PrecioValido(fc)) || !TipoDeDescuentoConocido(f.DescuentoTipo)
                    || f.DescuentoPorcentaje is < 0 or > 100 || f.Impuestos is null || f.Impuestos.Any(x => x is null || x.Clave is null || x.Nombre is null || x.Tasa < 0))
                {
                    errores.Add(new DetalleError($"lineas[{i}].firme", "La copia firme no es válida."));
                }
            }
        }

        if (errores.Count > 0)
        {
            return ErroresVentas.DatosInvalidos(errores);
        }

        for (var i = 0; i < lineas.Count; i++)
        {
            if ((lineas[i].PrecioManual is not null || lineas[i].PrecioConvenido is not null) && lineas[i].DescuentoManual is not null)
            {
                return ErroresVentas.PrecioYDescuentoALaVez($"lineas[{i}]");
            }
        }

        return null;
    }

    /// <summary>El tipo de una copia firme: «ninguno» o uno de los que pueden ganar (<see cref="TiposDeDescuento.Desempate"/>).</summary>
    private static bool TipoDeDescuentoConocido(string? tipo) => tipo is not null && (tipo == TiposDeDescuento.Ninguno || TiposDeDescuento.Desempate.Contains(tipo));

    private static bool PrecioValido(decimal precio) => precio > 0 && precio <= CantidadMaxima && !Utiles.PasaDe(precio, 4);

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
