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

    public Guid ManoObra { get; set; }

    public Guid LineaRefaccion { get; set; }

    public Guid EntregaRefaccion { get; set; }

    public Guid Actividad { get; set; }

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
        ["DEMO Ruido al frenar", "DEMO Pérdida de potencia", "DEMO Vibración en suspensión", "DEMO Servicio preventivo", "DEMO Testigo de motor encendido"];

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
            Tecnico = c.Ids[$"tal.tecnico.{(d % 2) + 1}"],
            Mecanico = MaestrosDeTaller.Mecanicos[d % 2],
            Bahia = c.Ids[$"tal.bahia.{(d % 4) + 1}"],
            Servicio = c.Ids[$"tal.servicio.{(d % 3) + 1}"],
            Refaccion = Elegir(0),
            Cantidad = d % 2 == 0 ? 2m : 1m,
            Rechazada = perfil == PerfilDeOrden.Parcial ? Elegir(3) : null,
            Agotada = perfil == PerfilDeOrden.Espera ? e.Activos.FirstOrDefault(p => e.De(p.Id, e.Piso) <= 0m && e.De(p.Id, e.Bodega) <= 0m) : null,
            Complementaria = perfil is PerfilDeOrden.Complementario or PerfilDeOrden.ComplementarioPendiente ? Elegir(5) : null,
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
        if (!j.Actuar)
        {
            // Reanudación: solo el plan (lo reservado deja de estar disponible).
            if (o.Autorizada)
            {
                e.Mover(o.Refaccion.Id, e.Piso, -o.Cantidad);
            }

            return;
        }

        var p = $"his.{j.Dia:D3}.tal";
        var ruta = $"/tal/ordenes/{o.Id}";
        var motivo = o.Perfil == PerfilDeOrden.Garantia ? "DEMO Reingreso por garantía de un trabajo anterior" : Motivos[j.Dia % Motivos.Length];
        await PostAsync(j, Asesor, p + ".abrir", "/tal/ordenes", new { ordenId = o.Id, clienteId = o.Cliente, unidadId = o.Unidad, motivoIngreso = motivo, sintomas = "DEMO Síntomas descritos por el chofer" });
        var promesa = j.Fecha.AddDays(1).ToDateTime(new TimeOnly(18, 0));
        var fechaPrometida = new DateTimeOffset(promesa, e.Zona.GetUtcOffset(promesa)).ToString("yyyy-MM-ddTHH:mm:sszzz", CultureInfo.InvariantCulture);
        await j.C.Api.PutAsync(p + ".promesa", ruta, new { fechaPrometida, sintomas = "DEMO Síntomas descritos por el chofer", version = await VersionAsync(j, o) }, await SesionAsync(j, Asesor, p + ".promesa"));
        await PostAsync(j, Asesor, p + ".aceptacion", ruta + "/recepcion/aceptacion", new { sinAceptacionMotivo = "DEMO Firma en papel en el mostrador", version = await VersionAsync(j, o) });
        if (o.Perfil == PerfilDeOrden.Recibida)
        {
            return;
        }

        await PostAsync(j, Jefe, p + ".asignar.diagnostico", ruta + "/asignaciones", new { asignacionId = j.Id(p + ".asignar.diagnostico"), papel = "diagnostico", tecnicoId = o.Tecnico, bahiaId = o.Bahia, version = await VersionAsync(j, o) });
        var hallazgo = j.Id(p + ".hallazgo");
        await PostAsync(j, o.Mecanico, p + ".hallazgo", ruta + "/hallazgos", new { hallazgoId = hallazgo, descripcion = "DEMO Desgaste encontrado en la revisión", gravedad = "media", clase = "necesario" });
        if (o.Perfil == PerfilDeOrden.Diagnostico)
        {
            return;
        }

        o.ManoObra = j.Id(p + ".linea.mo");
        o.LineaRefaccion = j.Id(p + ".linea.r");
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
                ids => new { motivo = "DEMO El cliente retiró la unidad sin autorizar", autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null, version }, "Cancelación DEMO revisada");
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
                anticipo = new { clienteId = o.Cliente, origenTipo = "tal.orden", origenId = o.Id, observaciones = "Anticipo DEMO de la orden de servicio", importe = ImporteDeAnticipo },
            });
            turno.Efectivo += ImporteDeAnticipo;
            c.Contar("historial.taller.anticipos");
        }

        o.EntregaRefaccion = j.Id(p + ".entrega.r");
        await PostAsync(j, "demo.almacenista", p + ".entrega.r", $"{ruta}/lineas/{o.LineaRefaccion}/entregas", new { entregaId = o.EntregaRefaccion, cantidad = o.Cantidad, tecnicoId = o.Tecnico });
        o.Actividad = j.Id(p + ".actividad");
        await PostAsync(j, Jefe, p + ".actividad", ruta + "/actividades", new
        {
            actividadId = o.Actividad,
            clase = "trabajo",
            lineaId = o.ManoObra,
            descripcion = "DEMO Trabajo de mano de obra autorizado",
            tecnicoId = o.Tecnico,
            tiempoEstimadoMin = 240,
        });
        await PostAsync(j, o.Mecanico, p + ".actividad.iniciar", $"{ruta}/actividades/{o.Actividad}/iniciar", new { });
        if (o.Perfil is PerfilDeOrden.EnProceso or PerfilDeOrden.ComplementarioPendiente)
        {
            // Pausada: la orden sigue en proceso sin dejar al técnico con una actividad corriendo (un técnico, una actividad, N5).
            await PostAsync(j, o.Mecanico, p + ".actividad.pausar", $"{ruta}/actividades/{o.Actividad}/pausar", new { motivo = "DEMO Espera de autorización del cliente" });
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
        if (!j.Actuar)
        {
            if (o.Complementaria is { } plan && o.Perfil == PerfilDeOrden.Complementario)
            {
                e.Mover(plan.Id, e.Piso, -1m);
            }

            if (o.Devuelve)
            {
                e.Mover(o.Refaccion.Id, e.Piso, 1m);
            }

            return;
        }

        var p = $"his.{j.Dia:D3}.tal";
        var ruta = $"/tal/ordenes/{o.Id}";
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
                nota = "DEMO Sobró una pieza",
            });
            e.Mover(o.Refaccion.Id, e.Piso, 1m);
            c.Contar("historial.taller.devoluciones");
        }

        await PostAsync(j, o.Mecanico, p + ".actividad.terminar", $"{ruta}/actividades/{o.Actividad}/terminar", new { observaciones = "DEMO Trabajo terminado", lineaRealizada = true });
        await PostAsync(j, Jefe, p + ".terminar", ruta + "/terminar-trabajo", new { version = await VersionAsync(j, o) });
        if (o.Perfil == PerfilDeOrden.Calidad)
        {
            return;
        }

        await PostAsync(j, "demo.gerente", p + ".calidad", ruta + "/calidad", new { controlId = j.Id(p + ".calidad"), resultado = "pasa", observaciones = "DEMO Prueba de manejo correcta", version = await VersionAsync(j, o) });
        var condiciones = await Personal.GetAsync(c, e.Personal[Asesor], p + ".condiciones", ruta + "/condiciones-cierre");
        var total = Historia.Numero(condiciones.Cuerpo, "documento", "total");
        object[]? noCobrados = null;
        if (o.Perfil == PerfilDeOrden.Garantia)
        {
            // Reingreso por garantía: la refacción se cambia sin cobrarla (428, la autoriza el gerente).
            var consumida = o.Devuelve ? o.Cantidad - 1m : o.Cantidad;
            var importe = Historia.Filas(condiciones.Cuerpo, "lineas").Where(l => l.IdDe("lineaId") == o.LineaRefaccion).Select(l => Historia.Numero(l, "importe")).FirstOrDefault();
            total -= importe;
            noCobrados = [new { lineaId = o.LineaRefaccion, cantidad = consumida, clasificacion = "garantia", motivo = "DEMO Pieza cambiada por garantía" }];
            c.Contar("historial.taller.no_cobrados");
        }

        var version = await VersionAsync(j, o);
        var cierre = await Personal.ConAutorizacionAsync(c, e.Personal[Asesor], e.Personal["demo.gerente"], p + ".cerrar", ruta + "/cerrar",
            ids => new { cierreId = j.Id(p + ".cerrar"), consumosNoCobrados = noCobrados, totalEsperado = total, autorizacionId = ids.Count > 0 ? ids[^1] : (Guid?)null, version },
            "Consumo DEMO por garantía revisado");
        if (o.Perfil == PerfilDeOrden.ListaEntrega)
        {
            return;
        }

        var documento = cierre.Cuerpo!.Value.GetProperty("documento");
        var saldo = Historia.Numero(documento, "saldoPorPagar");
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
            ? [new { lineaId = o.ManoObra, dias = 30, condiciones = "DEMO No cubre mal uso" }]
            : [new { lineaId = o.ManoObra, dias = 30, condiciones = "DEMO No cubre mal uso" }, new { lineaId = o.LineaRefaccion, dias = 90, condiciones = "DEMO Garantía del fabricante ficticio" }];
        await PostAsync(j, Asesor, p + ".entregar", ruta + "/entregar", new
        {
            entregaId = j.Id(p + ".entregar"),
            recibioNombre = "DEMO Persona que recibe",
            sinAceptacionMotivo = "DEMO Firma en papel en el mostrador",
            garantias,
            version = await VersionAsync(j, o),
        });
        c.Contar("historial.taller.entregadas");
    }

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
            autorizo = "DEMO Cliente por teléfono",
            medio = "telefono",
            observaciones = "DEMO Decisión por llamada",
            version = await VersionAsync(j, o),
        });

    private static async Task<Respuesta> PostAsync(Jornada j, string acceso, string paso, string ruta, object cuerpo) =>
        await Personal.PostAsync(j.C, j.E.Personal[acceso], paso, ruta, cuerpo);

    private static Task<SesionDeApi> SesionAsync(Jornada j, string acceso, string paso) => Personal.SesionAsync(j.C, j.E.Personal[acceso], paso);

    /// <summary>La versión vigente de la orden (la lee el asesor).</summary>
    private static async Task<int> VersionAsync(Jornada j, OrdenDelDia o) =>
        (await Personal.GetAsync(j.C, j.E.Personal[Asesor], $"his.{j.Dia:D3}.tal.version", $"/tal/ordenes/{o.Id}")).Cuerpo!.Value.Version();
}
