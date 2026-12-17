namespace Plataforma.Herramientas.GeneradorDemo.Historial;

/// <summary>
/// Una compra que el plan conoce: sus líneas (el identificador de línea lo manda la terminal) y sus recepciones. La compra de una orden enviada
/// (IT-595, <see cref="OrdenId"/>) la crea el servidor con identificadores propios: compra y líneas se leen con GET antes de recibir.
/// </summary>
public sealed class CompraDelPlan(int numero, Guid id, Guid proveedorId, IReadOnlyList<(Guid LineaId, Guid ConceptoId, decimal Cantidad, decimal Costo)> lineas, int? diaDeLaSegunda, Guid? ordenId = null)
{
    public int Numero { get; } = numero;

    public Guid Id { get; set; } = id;

    public Guid ProveedorId { get; } = proveedorId;

    public IReadOnlyList<(Guid LineaId, Guid ConceptoId, decimal Cantidad, decimal Costo)> Lineas { get; set; } = lineas;

    public Guid? OrdenId { get; } = ordenId;

    public int? DiaDeLaSegunda { get; } = diaDeLaSegunda;

    public List<Guid> Recepciones { get; } = [];
}

/// <summary>
/// Lo que el generador sabe entre días: existencias por producto y almacén (BR-INV-006: sin existencia no se vende ni se surte), compras con
/// recepción pendiente, deudas con proveedores y clientes con saldo a crédito. Se actualiza igual al actuar y al recorrer un día ya hecho.
/// </summary>
public sealed class EstadoDelHistorial
{
    public TimeZoneInfo Zona { get; } = TimeZoneInfo.FindSystemTimeZoneById("America/Mexico_City");

    public Dictionary<string, Persona> Personal { get; private set; } = [];

    public Dictionary<string, Guid> Cajas { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, Guid> MotivoPorTipo { get; } = new(StringComparer.Ordinal);

    public Dictionary<string, Guid> Etapas { get; } = new(StringComparer.Ordinal);

    public Guid Piso { get; private set; }

    public Guid Bodega { get; private set; }

    public List<ProductoDemo> Activos { get; set; } = [];

    /// <summary>
    /// IT-724: productos que la orden «en espera de refacción» espera. Ninguna compra los pide mientras dure el historial: si llegaran, la tarea de completar
    /// reservas de TAL devolvería la orden a «en proceso» y RC-14 quedaría sin su escenario.
    /// </summary>
    public HashSet<Guid> RetenidosPorEspera { get; } = [];

    /// <summary>Los productos activos que una compra puede pedir (IT-724): todos menos los retenidos por la orden en espera.</summary>
    public IEnumerable<ProductoDemo> Comprables => Activos.Where(p => !RetenidosPorEspera.Contains(p.Id));

    /// <summary>Un producto agotado en los dos almacenes y sin compra pendiente que lo traiga (IT-724): el faltante de la orden en espera.</summary>
    public ProductoDemo? ElegirAgotado() =>
        Activos.Where(p => De(p.Id, Piso) <= 0m && De(p.Id, Bodega) <= 0m).FirstOrDefault(p => !ComprasPendientes.Any(c => c.Lineas.Any(l => l.ConceptoId == p.Id)));

    public Dictionary<(Guid Concepto, Guid Almacen), decimal> Existencia { get; } = [];

    public List<Guid> ClientesConCredito { get; } = [];

    public SortedSet<Guid> ClientesConDeuda { get; } = [];

    public List<Guid> Proveedores { get; } = [];

    public List<CompraDelPlan> ComprasPendientes { get; } = [];

    public SortedDictionary<Guid, decimal> DeudaConProveedor { get; } = [];

    public int Compras { get; set; }

    /// <summary>Órdenes de compra del historial (IT-595).</summary>
    public int Ordenes { get; set; }

    public List<ResultadoDeEscenario> Escenarios { get; } = [];

    public decimal De(Guid concepto, Guid almacen) => Existencia.GetValueOrDefault((concepto, almacen));

    public void Mover(Guid concepto, Guid almacen, decimal cantidad) => Existencia[(concepto, almacen)] = De(concepto, almacen) + cantidad;

    public static async Task<EstadoDelHistorial> PrepararAsync(ContextoDeGeneracion c)
    {
        ArgumentNullException.ThrowIfNull(c);
        var e = new EstadoDelHistorial { Piso = c.Ids["inv.almacen.piso"], Bodega = c.Ids["inv.almacen.bodega"] };
        foreach (var (clave, fila) in Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "his.cajas", "/pos/cajas"), "clave"))
        {
            e.Cajas[clave] = fila.IdDe("cajaId") is var id && id != Guid.Empty ? id : fila.IdDe();
        }

        foreach (var motivo in (await Ayudas.ListarTodoAsync(c, "his.motivos", "/core/catalogos/motivos")).OrderBy(m => m.Cadena("clave"), StringComparer.Ordinal))
        {
            if (motivo.Cadena("tipo") is { } tipo && !e.MotivoPorTipo.ContainsKey(tipo))
            {
                e.MotivoPorTipo[tipo] = motivo.IdDe();
            }
        }

        foreach (var (nombre, fila) in Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "his.etapas", "/crm/etapas"), "nombre"))
        {
            e.Etapas[nombre] = fila.IdDe();
        }

        e.Activos = [.. c.Productos.Where(p => !p.Inactivo).OrderBy(p => p.Indice)];
        foreach (var p in e.Activos.Where(p => p.Existencia > 0))
        {
            e.Mover(p.Id, p.Almacen == "bodega" ? e.Bodega : e.Piso, p.Existencia);
        }

        e.ClientesConCredito.AddRange(c.Ids.Where(kv => kv.Key.StartsWith("fin.credito.", StringComparison.Ordinal)).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value));
        e.Proveedores.AddRange(c.Ids.Where(kv => kv.Key.StartsWith("ter.proveedor.", StringComparison.Ordinal)).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value));
        e.Personal = await Historial.Personal.PrepararAsync(c, Historia.Accesos);
        return e;
    }
}
