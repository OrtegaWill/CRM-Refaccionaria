namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>
/// Maestros del taller (SPEC-DEMO-001 §2 bis, DEC-269): tipos de unidad y unidades DEMO de clientes, técnicos (los mecánicos DEMO), bahías,
/// servicios de mano de obra con precio y la vigencia del presupuesto. Todo inventado. Las rutas sin idempotencia (unidades, técnicos, bahías,
/// tipos) se consultan antes para que repetir la generación no duplique.
/// </summary>
public static class MaestrosDeTaller
{
    public const int Unidades = 12;

    public static readonly string[] Mecanicos = ["demo.mecanico1", "demo.mecanico2"];

    private static readonly (string Codigo, string Nombre, decimal Precio)[] Servicios =
    [
        ("DEMO-SRV-01", "DEMO Servicio de frenos (mano de obra)", 850m),
        ("DEMO-SRV-02", "DEMO Afinación de motor (mano de obra)", 1200m),
        ("DEMO-SRV-03", "DEMO Revisión de suspensión (mano de obra)", 650m),
    ];

    private static readonly (string Codigo, string Nombre)[] Bahias = [("B1", "DEMO Bahía 1"), ("B2", "DEMO Bahía 2"), ("B3", "DEMO Bahía 3"), ("B4", "DEMO Bahía 4")];

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        ArgumentNullException.ThrowIfNull(c);
        await MaestrosDeCore.Parametro(c, "tal.presupuesto_vigencia_dias", "empresa", "15");

        // Tipo de unidad DEMO.
        var tipos = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "tal.tipos", "/ter/tipos-unidad"), "clave");
        var tipo = tipos.TryGetValue("DEMO-TRACTO", out var t) ? t.IdDe()
            : (await c.Api.PostAsync("tal.tipo", "/ter/tipos-unidad", new { clave = "DEMO-TRACTO", nombre = "DEMO Tractocamión", medidaUso = "kilometros" }, c.Admin)).Id;
        c.Ids["tal.tipo"] = tipo;

        // Unidades de clientes DEMO con crédito (frecuentes): una o dos por cliente.
        var clientes = c.Ids.Where(kv => kv.Key.StartsWith("fin.credito.", StringComparison.Ordinal)).OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Value).ToList();
        if (clientes.Count == 0)
        {
            throw new FallaDeRutaException("tal.unidades", "/ter/unidades", System.Net.HttpStatusCode.PreconditionFailed, "sin clientes DEMO para las unidades");
        }

        var unidades = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "tal.unidades.listar", "/ter/unidades"), "identificador");
        for (var i = 0; i < Unidades; i++)
        {
            var identificador = $"DEMO-U{i + 1:D2}";
            var propietario = clientes[i % clientes.Count];
            var id = unidades.TryGetValue(identificador, out var u) ? u.IdDe()
                : (await c.Api.PostAsync($"tal.unidad.{i + 1:D2}", "/ter/unidades", new
                {
                    tipoUnidadId = tipo,
                    identificador,
                    descripcion = $"DEMO Tractocamión ficticio {i + 1:D2}",
                    propietarioId = propietario,
                }, c.Admin)).Id;
            c.Ids[$"tal.unidad.{i + 1:D2}"] = id;
            c.Ids[$"tal.unidad.{i + 1:D2}.cliente"] = propietario;
        }

        c.Contar("tal.unidades", Unidades);

        // Técnicos: los mecánicos DEMO (usuarios creados por MaestrosDeCore).
        var usuarios = Ayudas.PorPropiedad(await Ayudas.ListarTodoAsync(c, "tal.usuarios", "/core/usuarios"), "nombreAcceso");
        // TecnicoDto trae el usuario como referencia { id, nombre }.
        var tecnicos = new Dictionary<Guid, Guid>();
        foreach (var f in await Ayudas.ListarTodoAsync(c, "tal.tecnicos.listar", "/tal/tecnicos"))
        {
            tecnicos[f.TryGetProperty("usuario", out var u) ? u.IdDe() : f.IdDe("usuarioId")] = f.IdDe();
        }

        for (var i = 0; i < Mecanicos.Length; i++)
        {
            var usuario = usuarios[Mecanicos[i]].IdDe();
            var id = tecnicos.TryGetValue(usuario, out var existente) ? existente
                : (await c.Api.PostAsync($"tal.tecnico.{i + 1}", "/tal/tecnicos", new { usuarioId = usuario, especialidades = i == 0 ? "DEMO Motor" : "DEMO Frenos y suspensión" }, c.Admin)).Id;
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
                descripcion = "Mano de obra ficticia de la demostración.",
                unidadMedidaId = c.Ids["cat.unidad"],
                impuestoIds = new[] { c.Ids["cat.iva"] },
            }, c.Admin);
            await c.Api.PostAsync($"tal.servicio.precio.{i + 1}", "/cat/precios", new { conceptoId = servicio.Id, listaPrecioId = c.Ids["cat.lista.mostrador"], importe = precio }, c.Admin);
            await c.Api.PostAsync($"tal.servicio.precio.mayoreo.{i + 1}", "/cat/precios", new { conceptoId = servicio.Id, listaPrecioId = c.Ids["cat.lista.mayoreo"], importe = precio }, c.Admin);
            c.Ids[$"tal.servicio.{i + 1}"] = servicio.Id;
        }

        c.Contar("tal.servicios", Servicios.Length);
    }
}
