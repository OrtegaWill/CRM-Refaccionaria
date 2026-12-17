namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// Maestros del taller (SPEC-DEMO-001 §2 bis, DEC-269): tipos de unidad y unidades DEMO de clientes, técnicos (los mecánicos DEMO), bahías,
/// servicios de mano de obra con precio y la vigencia del presupuesto. Todo inventado. Las rutas sin idempotencia (unidades, técnicos, bahías,
/// tipos) se consultan antes para que repetir la generación no duplique.
/// </summary>
public static class MaestrosDeTaller
{
    public const int Unidades = 12;

    /// <summary>Las claves internas de los cuatro mecánicos (IT-718, D7); su acceso real está en <c>Datos/textos.json</c>.</summary>
    public static readonly string[] Mecanicos = ["demo.mecanico1", "demo.mecanico2", "demo.mecanico3", "demo.mecanico4"];

    private static readonly (string Codigo, string Nombre, decimal Precio)[] Servicios =
    [
        Servicio(0), Servicio(1), Servicio(2),
    ];

    private static readonly (string Codigo, string Nombre)[] Bahias = [("B1", Bahia(0)), ("B2", Bahia(1)), ("B3", Bahia(2)), ("B4", Bahia(3))];

    /// <summary>IT-588: el servicio n de <c>Datos/textos.json</c> (código, nombre y precio inventado).</summary>
    private static (string Codigo, string Nombre, decimal Precio) Servicio(int n)
    {
        var s = DatosDeLaDemo.Actual.Textos.GetProperty("taller").GetProperty("servicios")[n];
        return (s.GetProperty("codigo").GetString()!, s.GetProperty("nombre").GetString()!, s.GetProperty("precio").GetDecimal());
    }

    private static string Bahia(int n) => DatosDeLaDemo.Actual.Lista("taller.bahias")[n];

    /// <summary>Placas con formato inventado (dos dígitos, dos letras, dígito y letra): no siguen la serie de ningún estado.</summary>
    private static readonly string[] SeriesDePlaca = ["AK", "BP", "CL"];

    public static string Placa(int i) => string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{11 + (i * 7 % 80):D2}-{SeriesDePlaca[i % 3]}-{(i % 9) + 1}{(char)('A' + (i % 6))}");

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        ArgumentNullException.ThrowIfNull(c);
        await MaestrosDeCore.Parametro(c, "tal.presupuesto_vigencia_dias", "empresa", "15");

        // Tipo de unidad.
        var tipos = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "tal.tipos", "/ter/tipos-unidad"), "clave");
        var tipo = tipos.TryGetValue(DatosDeLaDemo.Actual.Texto("taller.tipoUnidad.clave"), out var t) ? t.IdDe()
            : (await c.Api.PostAsync("tal.tipo", "/ter/tipos-unidad", new { clave = DatosDeLaDemo.Actual.Texto("taller.tipoUnidad.clave"), nombre = DatosDeLaDemo.Actual.Texto("taller.tipoUnidad.nombre"), medidaUso = "kilometros" }, c.Admin)).Id;
        c.Ids["tal.tipo"] = tipo;

        // Unidades de clientes con crédito (frecuentes): una o dos por cliente.
        var clientes = c.Ids.Where(kv => kv.Key.StartsWith("fin.credito.", StringComparison.Ordinal)).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value).ToList();
        if (clientes.Count == 0)
        {
            throw new FallaDeRutaException("tal.unidades", "/ter/unidades", System.Net.HttpStatusCode.PreconditionFailed, "sin clientes con crédito para las unidades");
        }

        var unidades = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "tal.unidades.listar", "/ter/unidades"), "identificador");
        for (var i = 0; i < Unidades; i++)
        {
            var identificador = Placa(i);
            var propietario = clientes[i % clientes.Count];
            var id = unidades.TryGetValue(identificador, out var u) ? u.IdDe()
                : (await c.Api.PostAsync($"tal.unidad.{i + 1:D2}", "/ter/unidades", new
                {
                    tipoUnidadId = tipo,
                    identificador,
                    descripcion = DatosDeLaDemo.Actual.Lista("taller.unidades")[i % DatosDeLaDemo.Actual.Lista("taller.unidades").Length],
                    propietarioId = propietario,
                }, c.Admin)).Id;
            c.Ids[$"tal.unidad.{i + 1:D2}"] = id;
            c.Ids[$"tal.unidad.{i + 1:D2}.cliente"] = propietario;
        }

        c.Contar("tal.unidades", Unidades);

        // Técnicos: los mecánicos (usuarios creados por MaestrosDeCore).
        var usuarios = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "tal.usuarios", "/core/usuarios"), "nombreAcceso");
        // TecnicoDto trae el usuario como referencia { id, nombre }.
        var tecnicos = new Dictionary<Guid, Guid>();
        foreach (var f in await Ayudas.ListarTodoAsync(c, "tal.tecnicos.listar", "/tal/tecnicos"))
        {
            tecnicos[f.TryGetProperty("usuario", out var u) ? u.IdDe() : f.IdDe("usuarioId")] = f.IdDe();
        }

        for (var i = 0; i < Mecanicos.Length; i++)
        {
            var usuario = usuarios[DatosDeLaDemo.Actual.Acceso(Mecanicos[i])].IdDe();
            var id = tecnicos.TryGetValue(usuario, out var existente) ? existente
                : (await c.Api.PostAsync($"tal.tecnico.{i + 1}", "/tal/tecnicos", new { usuarioId = usuario, especialidades = DatosDeLaDemo.Actual.Lista("taller.especialidades")[i % 2] }, c.Admin)).Id;
            c.Ids[$"tal.tecnico.{i + 1}"] = id;
        }

        c.Contar("tal.tecnicos", Mecanicos.Length);

        var bahias = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "tal.bahias.listar", "/tal/bahias"), "codigo");
        for (var i = 0; i < Bahias.Length; i++)
        {
            var (codigo, nombre) = Bahias[i];
            c.Ids[$"tal.bahia.{i + 1}"] = bahias.TryGetValue(codigo, out var b) ? b.IdDe()
                : (await c.Api.PostAsync($"tal.bahia.{codigo}", "/tal/bahias", new { codigo, nombre }, c.Admin)).Id;
        }

        c.Contar("tal.bahias", Bahias.Length);

        // Servicios de mano de obra con precio en la lista de mostrador (ficticios).
        for (var i = 0; i < Servicios.Length; i++)
        {
            var (codigo, nombre, precio) = Servicios[i];
            var servicio = await c.Api.PostAsync($"tal.servicio.{i + 1}", "/cat/conceptos", new
            {
                tipo = "servicio",
                codigo,
                nombre,
                descripcion = nombre + ".",
                unidadMedidaId = c.Ids["cat.unidad.servicio"],
                impuestoIds = new[] { c.Ids["cat.iva"] },
            }, c.Admin);
            await c.Api.PostAsync($"tal.servicio.precio.{i + 1}", "/cat/precios", new { conceptoId = servicio.Id, listaPrecioId = c.Ids["cat.lista.mostrador"], importe = precio }, c.Admin);
            await c.Api.PostAsync($"tal.servicio.precio.mayoreo.{i + 1}", "/cat/precios", new { conceptoId = servicio.Id, listaPrecioId = c.Ids["cat.lista.mayoreo"], importe = precio }, c.Admin);
            c.Ids[$"tal.servicio.{i + 1}"] = servicio.Id;
            c.ClavesSatDeConceptos[servicio.Id] = "78181500";
        }

        c.Contar("tal.servicios", Servicios.Length);
    }
}
