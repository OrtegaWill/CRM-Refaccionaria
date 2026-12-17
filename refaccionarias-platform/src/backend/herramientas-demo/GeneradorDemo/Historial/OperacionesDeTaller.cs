using System.Globalization;
using System.Net;

namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>Cómo termina la orden del día: las diez últimas se quedan en una etapa del tablero; las demás recorren el ciclo con variantes.</summary>
public enum PerfilDeOrden
{
    Recibida,
    Diagnostico,
    Presupuestada,
    Autorizada,
    Espera,
    EnProceso,
    Calidad,
    ListaEntrega,
    RechazadaAbierta,
    ComplementarioPendiente,
    Cancelada,
    Parcial,
    Anticipo,
    Complementario,
    Garantia,
    Completa,
}

/// <summary>La orden de taller de un día: su plan (determinista por día) y lo que la tarde necesita de la mañana.</summary>
public sealed class OrdenDelDia
{
    public required PerfilDeOrden Perfil { get; init; }

    public required Guid Id { get; init; }

    public required Guid Unidad { get; init; }

    public required Guid Cliente { get; init; }

    public required Guid Tecnico { get; init; }

    public required string Mecanico { get; init; }

    public required Guid Bahia { get; init; }

    public required Guid Servicio { get; init; }

    public required ProductoDemo Refaccion { get; init; }

    public required decimal Cantidad { get; init; }

    public ProductoDemo? Rechazada { get; init; }

    public ProductoDemo? Agotada { get; init; }

    public ProductoDemo? Complementaria { get; init; }

    public Guid ManoObra { get; init; }

    public Guid LineaRefaccion { get; init; }

    public Guid EntregaRefaccion { get; init; }

    public Guid Actividad { get; init; }

    /// <summary>Recorre el ciclo hasta la entrega de la unidad.</summary>
    public bool Entregada => Perfil is PerfilDeOrden.Parcial or PerfilDeOrden.Anticipo or PerfilDeOrden.Complementario or PerfilDeOrden.Garantia or PerfilDeOrden.Completa;

    /// <summary>Llega al trabajo terminado (calidad en adelante).</summary>
    public bool Trabajada => Entregada || Perfil is PerfilDeOrden.Calidad or PerfilDeOrden.ListaEntrega;

    /// <summary>El cliente la autoriza (todo o en parte): reserva sus refacciones.</summary>
    public bool Autorizada => Trabajada || Perfil is PerfilDeOrden.Autorizada or PerfilDeOrden.Espera or PerfilDeOrden.EnProceso or PerfilDeOrden.ComplementarioPendiente;

    /// <summary>Una pieza sobrante regresa al almacén (dos entregadas, una devuelta).</summary>
    public bool Devuelve => Entregada && Cantidad > 1m;
}

/// <summary>
/// El taller del historial (SPEC-DEMO-001 §2 bis, DEC-269), por rutas reales y con el reloj de generación: una orden por día. La mañana la
/// recibe, la diagnostica, la presupuesta, registra la decisión del cliente, reserva, entrega refacciones e inicia el trabajo; la tarde termina,
/// pasa calidad, cierra (documento de VEN), cobra en la caja 1 y entrega la unidad con garantía. Las diez últimas órdenes se quedan cada una en
/// una etapa del tablero (incluidas retrasadas, rechazada y con complementario pendiente); antes, una de cada diez se cancela tras el rechazo y
/// hay variantes con autorización parcial (deja recomendación), anticipo, complementario autorizado y reingreso por garantía no cobrada.
/// El estado de existencias del generador descuenta lo reservado al autorizar (lo disponible) y suma lo devuelto.
/// </summary>
public static class OperacionesDeTaller
{
    public const string Asesor = "demo.asesor";
    public const string Jefe = "demo.jefetaller";
    public const decimal ImporteDeAnticipo = 500m;

    private static readonly string[] Motivos =
        DatosDeLaDemo.Actual.Lista("taller.motivos");

    /// <summary>IT-718 (D7, R8): el texto del día de una lista de <c>textos.json</c>, de forma determinista: el elemento <c>(día + n) % tamaño</c>.</summary>
    public static string TextoDelDia(Jornada j, string ruta, int n = 0)
    {
        ArgumentNullException.ThrowIfNull(j);
        var lista = DatosDeLaDemo.Actual.Lista(ruta);
        return lista[(j.Dia + n) % lista.Length];
    }

    /// <summary>El perfil de la orden del día <paramref name="dia"/> de <paramref name="dias"/>.</summary>
    public static PerfilDeOrden PerfilDe(int dia, int dias) => (dias - 1 - dia) switch
    {
        0 => PerfilDeOrden.Recibida,
        1 => PerfilDeOrden.Diagnostico,
        2 => PerfilDeOrden.Presupuestada,
        3 => PerfilDeOrden.Autorizada,
        4 => PerfilDeOrden.Espera,
        5 => PerfilDeOrden.EnProceso,
        6 => PerfilDeOrden.Calidad,
        7 => PerfilDeOrden.ListaEntrega,
        8 => PerfilDeOrden.RechazadaAbierta,
        9 => PerfilDeOrden.ComplementarioPendiente,
        _ => (dia % 10) switch
        {
            1 => PerfilDeOrden.Parcial,
            3 => PerfilDeOrden.Cancelada,
            5 => PerfilDeOrden.Anticipo,
            7 => PerfilDeOrden.Complementario,
            9 => PerfilDeOrden.Garantia,
            _ => PerfilDeOrden.Completa,
        },
    };

    private static OrdenDelDia Planear(Jornada j)
    {
        var c = j.C;
        var e = j.E;
        var d = j.Dia;
        var perfil = PerfilDe(d, c.Opciones.Dias);
        var unidad = $"tal.unidad.{(d % MaestrosDeTaller.Unidades) + 1:D2}";
        var candidatas = e.Activos.Where(p => p.PrecioMostrador <= 3000m && e.De(p.Id, e.Piso) >= 6m).ToList();
        if (candidatas.Count < 6)
        {
            throw new FallaDeRutaException($"his.{d:D3}.tal", "plan del taller", HttpStatusCode.PreconditionFailed, "sin refacciones con existencia para el taller");
        }

        ProductoDemo Elegir(int desfase) => candidatas[((d * 7) + desfase) % candidatas.Count];
        return new OrdenDelDia
        {
            Perfil = perfil,
            Id = j.Id($"his.{d:D3}.tal.orden"),
            Unidad = c.Ids[unidad],
            Cliente = c.Ids[unidad + ".cliente"],
            Tecnico = c.Ids[$"tal.tecnico.{(d % MaestrosDeTaller.Mecanicos.Length) + 1}"],
            Mecanico = MaestrosDeTaller.Mecanicos[d % MaestrosDeTaller.Mecanicos.Length],
            Bahia = c.Ids[$"tal.bahia.{(d % 4) + 1}"],
            Servicio = c.Ids[$"tal.servicio.{(d % 3) + 1}"],
            Refaccion = Elegir(0),
            Cantidad = d % 2 == 0 ? 2m : 1m,
            Rechazada = perfil == PerfilDeOrden.Parcial ? Elegir(3) : null,
            Agotada = perfil == PerfilDeOrden.Espera ? e.Activos.FirstOrDefault(p => e.De(p.Id, e.Piso) <= 0m && e.De(p.Id, e.Bodega) <= 0m) : null,
            Complementaria = perfil is PerfilDeOrden.Complementario or PerfilDeOrden.ComplementarioPendiente ? Elegir(5) : null,
            ManoObra = j.Id($"his.{d:D3}.tal.linea.mo"),
            LineaRefaccion = j.Id($"his.{d:D3}.tal.linea.r"),
            EntregaRefaccion = j.Id($"his.{d:D3}.tal.entrega.r"),
            Actividad = j.Id($"his.{d:D3}.tal.actividad"),
        };
    }

    public static async Task MananaAsync(Jornada j)
    {
        ArgumentNullException.ThrowIfNull(j);
        var o = Planear(j);
        j.Taller = o;
        var c = j.C;
        var e = j.E;
        c.Contar("historial.taller.ordenes");
        c.Contar("historial.taller." + o.Perfil.ToString().ToLowerInvariant());
        // Reanudación por fase: la mañana corre entera entre dos ventas; si la orden ya existe, se hizo en la corrida cortada y no se repite
        // (las versiones que van en los cuerpos se leen con GET: repetir con la misma clave cambiaría el cuerpo). Solo se aplica su plan.
        var ruta = $"/tal/ordenes/{o.Id}";
        if (!j.Actuar || await EstadoAsync(j, o) is not null)
        {
            if (o.Autorizada)
            {
                e.Mover(o.Refaccion.Id, e.Piso, -o.Cantidad);
            }

            if (j.Actuar && o.Perfil == PerfilDeOrden.Anticipo)
            {
                j.Turnos[0].Efectivo += ImporteDeAnticipo;
            }

            return;
        }

        var p = $"his.{j.Dia:D3}.tal";
        var motivo = o.Perfil == PerfilDeOrden.Garantia ? DatosDeLaDemo.Actual.Texto("taller.garantia") : Motivos[j.Dia % Motivos.Length];
        await PostAsync(j, Asesor, p + ".abrir", "/tal/ordenes", new { ordenId = o.Id, clienteId = o.Cliente, unidadId = o.Unidad, motivoIngreso = motivo, sintomas = TextoDelDia(j, "taller.sintomas"), recepcion = new { listaId = j.C.Ids["pan.lista.ingreso"], respuestas = Respuestas(j, "ingreso") } });
        var promesa = j.Fecha.AddDays(1).ToDateTime(new TimeOnly(18, 0));
        var fechaPrometida = new DateTimeOffset(promesa, e.Zona.GetUtcOffset(promesa)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        await j.C.Api.PutAsync(p + ".promesa", ruta, new { fechaPrometida, sintomas = TextoDelDia(j, "taller.sintomas"), version = await VersionAsync(j, o) }, await SesionAsync(j, Asesor, p + ".promesa"));
        await PostAsync(j, Asesor, p + ".aceptacion", ruta + "/recepcion/aceptacion", new { sinAceptacionMotivo = DatosDeLaDemo.Actual.Texto("taller.sinFirma"), version = await VersionAsync(j, o) });
        if (o.Perfil == PerfilDeOrden.Recibida)
        {
            return;
        }

        await PostAsync(j, Jefe, p + ".asignar.diagnostico", ruta + "/asignaciones", new { asignacionId = j.Id(p + ".asignar.diagnostico"), papel = "diagnostico", tecnicoId = o.Tecnico, bahiaId = o.Bahia, version = await VersionAsync(j, o) });
        var hallazgo = j.Id(p + ".hallazgo");
        await PostAsync(j, o.Mecanico, p + ".hallazgo", ruta + "/hallazgos", new { hallazgoId = hallazgo, descripcion = TextoDelDia(j, "taller.hallazgo"), gravedad = "media", clase = "necesario" });
        if (o.Perfil == PerfilDeOrden.Diagnostico)
        {
            return;
        }

        var lineas = new List<(Guid Id, string Tipo, Guid Concepto, decimal Cantidad, Guid? Hallazgo)>
        {
            (o.ManoObra, "manoObra", o.Servicio, 1m, hallazgo),
            (o.LineaRefaccion, "refaccion", o.Refaccion.Id, o.Cantidad, null),
        };
        if (o.Rechazada is { } rechazada)
        {
            lineas.Add((j.Id(p + ".linea.rechazada"), "refaccion", rechazada.Id, 1m, null));
        }

        if (o.Agotada is { } agotada)
        {
            lineas.Add((j.Id(p + ".linea.agotada"), "refaccion", agotada.Id, 1m, null));
        }

        var (numero, huella) = await PresupuestarAsync(j, o, p + ".presupuesto", esComplementario: false, lineas);
        if (o.Perfil == PerfilDeOrden.Presupuestada)
        {
            return;
        }

        var todas = lineas.Select(l => l.Id).ToArray();
        if (o.Perfil == PerfilDeOrden.Cancelada)
        {
            // Una orden rechazada no se cancela (tabla B, filas 19 a 21): el cliente se retira con el presupuesto sin contestar.
            var version = await VersionAsync(j, o);
            await Personal.ConAutorizacionAsync(c, e.Personal[Jefe], e.Personal["demo.gerente"], p + ".cancelar", ruta + "/cancelar",
                ids => new { motivo = DatosDeLaDemo.Actual.Texto("taller.cancelacion"), autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null, version }, DatosDeLaDemo.Actual.Texto("textos.cancelacion"));
            return;
        }

        if (o.Perfil == PerfilDeOrden.RechazadaAbierta)
        {
            await DecidirAsync(j, o, p + ".rechazo", numero, huella, "rechazo", [], todas);
            return;
        }

        if (o.Rechazada is not null)
        {
            await DecidirAsync(j, o, p + ".autorizacion", numero, huella, "parcial", [o.ManoObra, o.LineaRefaccion], [lineas[2].Id]);
        }
        else
        {
            await DecidirAsync(j, o, p + ".autorizacion", numero, huella, "total", todas, []);
        }

        e.Mover(o.Refaccion.Id, e.Piso, -o.Cantidad);
        await PostAsync(j, Jefe, p + ".asignar.responsable", ruta + "/asignaciones", new { asignacionId = j.Id(p + ".asignar.responsable"), papel = "responsable", tecnicoId = o.Tecnico, bahiaId = o.Bahia, version = await VersionAsync(j, o) });
        await PostAsync(j, Jefe, p + ".surtido", ruta + "/solicitudes-surtido", new { lineas = new[] { o.LineaRefaccion }, nota = DatosDePantallas.Actual.Texto("taller.solicitudSurtido") });
        c.Contar("historial.taller.solicitudes_surtido");
        if (o.Perfil == PerfilDeOrden.Autorizada)
        {
            await SustituirAsync(j, o, p);
        }

        if (o.Perfil is PerfilDeOrden.Autorizada or PerfilDeOrden.Espera)
        {
            return;
        }

        if (o.Perfil == PerfilDeOrden.Anticipo)
        {
            var turno = j.Turnos[0];
            await PostAsync(j, turno.Persona.Acceso, p + ".anticipo", "/pos/cobros", new
            {
                documentoTipo = "ven.anticipo",
                documentoId = j.Id(p + ".anticipo"),
                pagos = new[] { new { pagoId = j.Id(p + ".anticipo.p1"), formaPagoId = "efectivo", importe = ImporteDeAnticipo } },
                anticipo = new { clienteId = o.Cliente, origenTipo = "tal.orden", origenId = o.Id, observaciones = DatosDeLaDemo.Actual.Texto("taller.anticipo"), importe = ImporteDeAnticipo },
            });
            turno.Efectivo += ImporteDeAnticipo;
            c.Contar("historial.taller.anticipos");
        }

        await PostAsync(j, "demo.almacenista", p + ".entrega.r", $"{ruta}/lineas/{o.LineaRefaccion}/entregas", new { entregaId = o.EntregaRefaccion, cantidad = o.Cantidad, tecnicoId = o.Tecnico });
        await PostAsync(j, Jefe, p + ".actividad", ruta + "/actividades", new
        {
            actividadId = o.Actividad,
            clase = "trabajo",
            lineaId = o.ManoObra,
            descripcion = DatosDeLaDemo.Actual.Texto("taller.trabajo"),
            tecnicoId = o.Tecnico,
            tiempoEstimadoMin = 240,
        });
        await PostAsync(j, o.Mecanico, p + ".actividad.iniciar", $"{ruta}/actividades/{o.Actividad}/iniciar", new { });
        if (o.Perfil is PerfilDeOrden.EnProceso or PerfilDeOrden.ComplementarioPendiente)
        {
            // Pausada: la orden sigue en proceso sin dejar al técnico con una actividad corriendo (un técnico, una actividad, N5).
            await PostAsync(j, o.Mecanico, p + ".actividad.pausar", $"{ruta}/actividades/{o.Actividad}/pausar", new { motivo = TextoDelDia(j, "taller.pausa") });
            if (o.Complementaria is { } complementaria)
            {
                await PresupuestarAsync(j, o, p + ".complementario", esComplementario: true, [(j.Id(p + ".linea.c"), "refaccion", complementaria.Id, 1m, null)]);
            }
        }
    }

    public static async Task TardeAsync(Jornada j)
    {
        ArgumentNullException.ThrowIfNull(j);
        var o = j.Taller;
        if (o is null || !o.Trabajada)
        {
            return;
        }

        var c = j.C;
        var e = j.E;
        // Reanudación por fase: la tarde ya hecha deja la orden en su estado final (o la mañana la dejó en proceso y la tarde no empezó).
        var ruta = $"/tal/ordenes/{o.Id}";
        var estado = j.Actuar ? await EstadoAsync(j, o) : null;
        var final = o.Perfil switch { PerfilDeOrden.Calidad => "enControlCalidad", PerfilDeOrden.ListaEntrega => "listaEntrega", _ => "entregada" }; // la API lo da en camelCase
        if (!j.Actuar || estado == final)
        {
            if (o.Complementaria is { } plan && o.Perfil == PerfilDeOrden.Complementario)
            {
                e.Mover(plan.Id, e.Piso, -1m);
            }

            if (o.Devuelve)
            {
                e.Mover(o.Refaccion.Id, e.Piso, 1m);
            }

            if (j.Actuar && o.Entregada)
            {
                // El cobro de la corrida cortada sigue en el turno de la caja 1: total del documento menos el anticipo aplicado.
                var entrega = await Personal.GetAsync(c, e.Personal[Asesor], $"his.{j.Dia:D3}.tal.releer", ruta + "/entrega");
                var documentado = Historia.Filas(entrega.Cuerpo, "documentos").Where(x => x.Cadena("clase") == "principal").Sum(x => Historia.Numero(x, "total"));
                j.Turnos[0].Efectivo += documentado - (o.Perfil == PerfilDeOrden.Anticipo ? ImporteDeAnticipo : 0m);
                if (AplicaSaldoFavor(o) && documentado > 0m)
                {
                    // El abono a cuenta ya se hizo si existe: su parte aplicada a la deuda (la que no quedó a favor) es efectivo que no regresó al documento.
                    var abono = await j.C.Api.EnviarAsync(HttpMethod.Get, $"his.{j.Dia:D3}.tal.abono.releer", $"/fin/abonos/{j.Id($"his.{j.Dia:D3}.tal.abono")}", null, await Personal.SesionAsync(c, e.Personal[Generador.AdminNombreAcceso], $"his.{j.Dia:D3}.tal.abono.releer"), exigirExito: false);
                    if (abono.Correcta)
                    {
                        j.Turnos[0].Efectivo += Historia.Filas(abono.Cuerpo, "aplicaciones").Sum(x => Historia.Numero(x, "importe"));
                    }
                }
            }

            return;
        }

        if (estado != "enProceso")
        {
            throw new FallaDeRutaException($"his.{j.Dia:D3}.tal", "reanudación del taller", HttpStatusCode.Conflict, "la tarde quedó a medias (" + estado + "): use una base nueva");
        }

        var p = $"his.{j.Dia:D3}.tal";
        if (o.Perfil == PerfilDeOrden.Complementario && o.Complementaria is { } complementaria)
        {
            var linea = j.Id(p + ".linea.c");
            var (numero, huella) = await PresupuestarAsync(j, o, p + ".complementario", esComplementario: true, [(linea, "refaccion", complementaria.Id, 1m, null)]);
            await DecidirAsync(j, o, p + ".complementario.autorizacion", numero, huella, "total", [linea], []);
            e.Mover(complementaria.Id, e.Piso, -1m);
            await PostAsync(j, "demo.almacenista", p + ".entrega.c", $"{ruta}/lineas/{linea}/entregas", new { entregaId = j.Id(p + ".entrega.c"), cantidad = 1m, tecnicoId = o.Tecnico });
            c.Contar("historial.taller.complementarios");
        }

        if (o.Devuelve)
        {
            await PostAsync(j, Jefe, p + ".devolucion", $"{ruta}/lineas/{o.LineaRefaccion}/devoluciones", new
            {
                devolucionId = j.Id(p + ".devolucion"),
                entregaOriginalId = o.EntregaRefaccion,
                cantidad = 1m,
                motivo = "sobrante",
                condicion = "vendible",
                reponer = false,
                tecnicoId = o.Tecnico,
                nota = DatosDeLaDemo.Actual.Texto("taller.sobrante"),
            });
            e.Mover(o.Refaccion.Id, e.Piso, 1m);
            c.Contar("historial.taller.devoluciones");
        }

        await PostAsync(j, o.Mecanico, p + ".actividad.terminar", $"{ruta}/actividades/{o.Actividad}/terminar", new { observaciones = TextoDelDia(j, "taller.terminado"), lineaRealizada = true });
        await PostAsync(j, Jefe, p + ".terminar", ruta + "/terminar-trabajo", new { version = await VersionAsync(j, o) });
        if (o.Perfil == PerfilDeOrden.Calidad)
        {
            return;
        }

        await PostAsync(j, "demo.gerente", p + ".calidad", ruta + "/calidad", new
        {
            controlId = j.Id(p + ".calidad"),
            resultado = "pasa",
            listaId = c.Ids["pan.lista.calidad"],
            respuestas = Respuestas(j, "calidad"),
            pruebas = DatosDePantallas.Actual.Lista("listas.calidad.pruebas").Select(x => new { descripcion = x.GetProperty("descripcion").GetString(), resultado = "correcta", medicion = x.GetProperty("medicion").GetString(), nota = (string?)null }).ToList(),
            observaciones = TextoDelDia(j, "taller.calidad"),
            version = await VersionAsync(j, o),
        });
        var condiciones = await Personal.GetAsync(c, e.Personal[Asesor], p + ".condiciones", ruta + "/condiciones-cierre");
        var total = Historia.Numero(condiciones.Cuerpo, "documento", "total");
        object[]? noCobrados = null;
        if (o.Perfil == PerfilDeOrden.Garantia)
        {
            // Reingreso por garantía: la refacción se cambia sin cobrarla (428, la autoriza el gerente).
            var consumida = o.Devuelve ? o.Cantidad - 1m : o.Cantidad;
            var importe = Historia.Filas(condiciones.Cuerpo, "lineas").Where(l => l.IdDe("lineaId") == o.LineaRefaccion).Select(l => Historia.Numero(l, "importe")).FirstOrDefault();
            total -= importe;
            noCobrados = [new { lineaId = o.LineaRefaccion, cantidad = consumida, clasificacion = "garantia", motivo = DatosDeLaDemo.Actual.Texto("taller.garantiaPieza") }];
            c.Contar("historial.taller.no_cobrados");
        }

        var version = await VersionAsync(j, o);
        var cierre = await Personal.ConAutorizacionAsync(c, e.Personal[Asesor], e.Personal["demo.gerente"], p + ".cerrar", ruta + "/cerrar",
            ids => new { cierreId = j.Id(p + ".cerrar"), consumosNoCobrados = noCobrados, totalEsperado = total, autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null, version },
            "Consumo por garantía revisado por la gerencia");
        if (o.Perfil == PerfilDeOrden.ListaEntrega)
        {
            return;
        }

        var documento = cierre.Cuerpo!.Value.GetProperty("documento");
        var saldo = Historia.Numero(documento, "saldoPorPagar");
        if (saldo > 0m && AplicaSaldoFavor(o))
        {
            saldo -= await AplicarSaldoFavorAsync(j, o, p, documento.IdDe(), saldo);
        }

        if (saldo > 0m)
        {
            var turno = j.Turnos[0];
            await PostAsync(j, turno.Persona.Acceso, p + ".cobro", "/pos/cobros", new
            {
                documentoTipo = "ven.documento",
                documentoId = documento.IdDe(),
                pagos = new[] { new { pagoId = j.Id(p + ".cobro.p1"), formaPagoId = "efectivo", importe = Math.Ceiling(saldo / 10m) * 10m } },
            });
            turno.Efectivo += saldo;
            c.Contar("historial.taller.cobros");
        }

        object[] garantias = o.Perfil == PerfilDeOrden.Garantia
            ? [new { lineaId = o.ManoObra, dias = 30, condiciones = DatosDeLaDemo.Actual.Texto("taller.condicionesMo") }]
            : [new { lineaId = o.ManoObra, dias = 30, condiciones = DatosDeLaDemo.Actual.Texto("taller.condicionesMo") }, new { lineaId = o.LineaRefaccion, dias = 90, condiciones = DatosDeLaDemo.Actual.Texto("taller.condicionesPieza") }];
        await PostAsync(j, Asesor, p + ".entregar", ruta + "/entregar", new
        {
            entregaId = j.Id(p + ".entregar"),
            recibioNombre = DatosDeLaDemo.Actual.Texto("taller.recibe"),
            sinAceptacionMotivo = DatosDeLaDemo.Actual.Texto("taller.sinFirma"),
            garantias,
            version = await VersionAsync(j, o),
        });
        c.Contar("historial.taller.entregadas");
    }

    /// <summary>IT-719 (apagado por <c>taller.saldoFavorActivo</c>: RC-04 no reconoce un documento pagado en parte con saldo a favor): al cierre de las órdenes completas y parciales el cliente deja un abono a cuenta y se aplica como saldo a favor al documento (VEN → FIN).</summary>
    private static bool AplicaSaldoFavor(OrdenDelDia o) => DatosDePantallas.Actual.Numero("taller.saldoFavorActivo") == 1 && o.Perfil is PerfilDeOrden.Completa or PerfilDeOrden.Parcial;

    /// <summary>
    /// El abono a cuenta (caja 1, a saldo a favor) por lo menor entre el saldo del documento y el máximo de la demo, y su aplicación al documento. Neto en caja: lo que entra por el
    /// abono es lo que se deja de cobrar al documento. Devuelve lo aplicado.
    /// </summary>
    private static async Task<decimal> AplicarSaldoFavorAsync(Jornada j, OrdenDelDia o, string p, Guid documentoId, decimal saldo)
    {
        var importe = Math.Min(saldo, DatosDePantallas.Actual.Numero("taller.importeMaximoDeSaldoFavor"));
        var turno = j.Turnos[0];
        // El cliente de la orden puede deber (FIFO se llevaría todo el abono): se aplican diez pesos a su cuenta más antigua y el resto queda a su favor.
        var cuentas = Historia.Filas((await Personal.GetAsync(j.C, j.E.Personal[Generador.AdminNombreAcceso], p + ".por-cobrar", $"/fin/por-cobrar?terceroId={o.Cliente}&tamano=200")).Cuerpo)
            .Where(d => Historia.Numero(d, "saldo") > 0m).ToList();
        var diez = cuentas.Count == 0 ? 0m : Math.Min(Historia.Numero(cuentas[0], "saldo"), 10m);
        object[] aplicaciones = cuentas.Count == 0 ? [] : [new { documentoPorCobrarId = cuentas[0].IdDe(), importe = diez }];
        await PostAsync(j, turno.Persona.Acceso, p + ".abono", "/pos/cobros", new
        {
            documentoTipo = "fin.abono",
            documentoId = j.Id(p + ".abono"),
            pagos = new[] { new { pagoId = j.Id(p + ".abono.p1"), formaPagoId = "efectivo", importe = importe + diez } },
            abono = new { terceroId = o.Cliente, aplicaciones, excedente = "saldoFavor", observaciones = DatosDePantallas.Actual.Texto("taller.abonoACuenta") },
        });
        var version = (await Personal.GetAsync(j.C, j.E.Personal[turno.Persona.Acceso], p + ".documento", $"/ven/documentos/{documentoId}")).Cuerpo!.Value.Version();
        await PostAsync(j, turno.Persona.Acceso, p + ".saldo-favor", $"/ven/documentos/{documentoId}/aplicar-saldo-favor", new { aplicacionId = j.Id(p + ".saldo-favor"), importe, version });
        turno.Efectivo += importe + diez;
        j.C.Contar("historial.taller.saldos_favor_aplicados");
        return importe;
    }

    /// <summary>Sustituye la refacción autorizada por otra del catálogo: si es equivalente registrada y no cuesta más hereda la autorización; si no, queda propuesta en el complementario.</summary>
    private static async Task SustituirAsync(Jornada j, OrdenDelDia o, string p)
    {
        var e = j.E;
        var sustituta = e.Activos.Where(x => x.Id != o.Refaccion.Id && x.PrecioMostrador <= 3000m && e.De(x.Id, e.Piso) >= 8m).OrderBy(x => x.Indice).ElementAtOrDefault(j.Dia % 5);
        if (sustituta is null)
        {
            return;
        }

        await PostAsync(j, Asesor, p + ".sustitucion", $"/tal/ordenes/{o.Id}/lineas/{o.LineaRefaccion}/sustituir", new
        {
            sustitucionId = j.Id(p + ".sustitucion"),
            lineaNuevaId = j.Id(p + ".sustitucion.linea"),
            conceptoId = sustituta.Id,
            cantidad = o.Cantidad,
            motivo = DatosDePantallas.Actual.Texto("taller.sustitucion"),
            version = await VersionAsync(j, o),
        });
        j.C.Contar("historial.taller.sustituciones");
    }

    /// <summary>Las respuestas de la lista de verificación del momento (ingreso o calidad), con los identificadores de sus puntos.</summary>
    private static object[] Respuestas(Jornada j, string momento) =>
        [.. DatosDePantallas.Actual.Lista($"listas.{momento}.puntos").Select((x, n) => (object)new { puntoId = j.C.Ids[$"pan.lista.{momento}.p{n + 1}"], respuesta = x.GetProperty("respuesta").GetString() })];

    /// <summary>Crea la versión (principal o complementaria), agrega las líneas, lee el total con VEN y la envía. Devuelve número y huella.</summary>
    private static async Task<(int Numero, string Huella)> PresupuestarAsync(
        Jornada j, OrdenDelDia o, string paso, bool esComplementario, List<(Guid Id, string Tipo, Guid Concepto, decimal Cantidad, Guid? Hallazgo)> lineas)
    {
        var ruta = $"/tal/ordenes/{o.Id}";
        var creado = await PostAsync(j, Asesor, paso, ruta + "/presupuestos", new { presupuestoId = j.Id(paso), esComplementario, version = await VersionAsync(j, o) });
        var numero = creado.Cuerpo!.Value.Version();
        for (var i = 0; i < lineas.Count; i++)
        {
            var l = lineas[i];
            await PostAsync(j, Asesor, $"{paso}.l{i}", ruta + "/lineas", new { lineaId = l.Id, tipo = l.Tipo, conceptoId = l.Concepto, cantidad = l.Cantidad, hallazgoId = l.Hallazgo, version = await VersionAsync(j, o) });
        }

        var borrador = await Personal.GetAsync(j.C, j.E.Personal[Asesor], paso + ".leer", $"{ruta}/presupuestos/{numero}");
        var enviado = await PostAsync(j, Asesor, paso + ".enviar", $"{ruta}/presupuestos/{numero}/enviar", new { totalEsperado = Historia.Numero(borrador.Cuerpo, "total"), version = await VersionAsync(j, o) });
        j.C.Contar(esComplementario ? "historial.taller.presupuestos_complementarios" : "historial.taller.presupuestos");
        return (numero, enviado.TextoDe("huella") ?? throw new FallaDeRutaException(paso, "enviar", enviado.Estado, "sin huella"));
    }

    private static async Task DecidirAsync(Jornada j, OrdenDelDia o, string paso, int numero, string huella, string resultado, Guid[] autorizadas, Guid[] rechazadas) =>
        await PostAsync(j, Asesor, paso, $"/tal/ordenes/{o.Id}/autorizaciones", new
        {
            autorizacionId = j.Id(paso),
            presupuestoVersion = numero,
            presupuestoHuella = huella,
            resultado,
            lineasAutorizadas = autorizadas,
            lineasRechazadas = rechazadas,
            autorizo = DatosDeLaDemo.Actual.Texto("taller.autorizo"),
            medio = "telefono",
            observaciones = DatosDeLaDemo.Actual.Texto("taller.decision"),
            version = await VersionAsync(j, o),
        });

    private static async Task<Respuesta> PostAsync(Jornada j, string acceso, string paso, string ruta, object cuerpo) =>
        await Personal.PostAsync(j.C, j.E.Personal[acceso], paso, ruta, cuerpo);

    private static Task<SesionDeApi> SesionAsync(Jornada j, string acceso, string paso) => Personal.SesionAsync(j.C, j.E.Personal[acceso], paso);

    /// <summary>El estado de la orden, o nulo si aún no existe (404). Solo lectura.</summary>
    private static async Task<string?> EstadoAsync(Jornada j, OrdenDelDia o)
    {
        var r = await j.C.Api.EnviarAsync(HttpMethod.Get, $"his.{j.Dia:D3}.tal.estado", $"/tal/ordenes/{o.Id}", null, await SesionAsync(j, Asesor, $"his.{j.Dia:D3}.tal.estado"), exigirExito: false);
        return r.Estado == HttpStatusCode.NotFound ? null : r.Correcta ? r.TextoDe("estado") : throw new FallaDeRutaException($"his.{j.Dia:D3}.tal.estado", "GET orden", r.Estado, r.CodigoDeError);
    }

    /// <summary>La versión vigente de la orden (la lee el asesor).</summary>
    private static async Task<int> VersionAsync(Jornada j, OrdenDelDia o) =>
        (await Personal.GetAsync(j.C, j.E.Personal[Asesor], $"his.{j.Dia:D3}.tal.version", $"/tal/ordenes/{o.Id}")).Cuerpo!.Value.Version();
}
