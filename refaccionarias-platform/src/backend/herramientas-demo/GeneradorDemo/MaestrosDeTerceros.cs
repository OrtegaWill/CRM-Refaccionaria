using System.Globalization;

namespace Plataforma.Herramientas.GeneradorDemo;

/// <summary>TER y FIN: clasificaciones, clientes, proveedores, condiciones y líneas de crédito (SPEC-DEMO-001 §4). Nombres genéricos con «DEMO».</summary>
public static class MaestrosDeTerceros
{
    private static readonly (string Clave, string Nombre, string Prefijo)[] Clasificaciones =
    [
        ("DEMO-MOSTRADOR", "DEMO Mostrador", "Cliente de mostrador"),
        ("DEMO-FRECUENTE", "DEMO Frecuente", "Cliente frecuente"),
        ("DEMO-TALLER", "DEMO Taller", "Taller mecánico"),
        ("DEMO-EMPRESA", "DEMO Empresa", "Empresa de transporte"),
    ];

    private static readonly string[] RolCliente = ["cliente"];
    private static readonly string[] RolProveedor = ["proveedor"];

    public static async Task CargarAsync(ContextoDeGeneracion c)
    {
        var v = c.Volumen;
        var clasif = new List<Guid>();
        foreach (var (clave, nombre, _) in Clasificaciones)
        {
            clasif.Add((await c.Api.PostAsync("ter.clasificacion." + clave, "/ter/clasificaciones", new { clave, nombre }, c.Admin)).Id);
        }

        c.Contar("ter.clasificaciones", clasif.Count);

        var clientes = new List<(Guid Id, int Indice)>();
        for (var i = 0; i < v.Clientes; i++)
        {
            var grupo = i % Clasificaciones.Length;
            var respuesta = await c.Api.PostAsync(
                $"ter.cliente.{i + 1:D3}",
                "/ter/terceros",
                new
                {
                    tipoPersona = grupo >= 2 ? "moral" : "fisica",
                    nombre = $"DEMO {Clasificaciones[grupo].Prefijo} {i + 1:D2}",
                    identificadorFiscal = $"DEMO{i + 1:D3}FICT",
                    clasificacionId = clasif[grupo],
                    roles = RolCliente,
                    telefono = $"0000000{i + 1:D3}",
                    confirmaDistinto = true,
                },
                c.Admin);
            clientes.Add((respuesta.Id, i));
            if (grupo >= 2)
            {
                await c.Api.PutAsync($"ter.cliente.condiciones.{i + 1:D3}", $"/ter/terceros/{respuesta.Id}/condiciones", new { cliente = new { listaPrecioId = c.Ids["cat.lista.mayoreo"] }, motivo = "Condición DEMO" }, c.Admin);
            }
        }

        c.Contar("ter.clientes", clientes.Count);

        for (var i = 0; i < v.Proveedores; i++)
        {
            var respuesta = await c.Api.PostAsync(
                $"ter.proveedor.{i + 1:D2}",
                "/ter/terceros",
                new
                {
                    tipoPersona = "moral",
                    nombre = $"DEMO Proveedor Ficticio {i + 1:D2}",
                    identificadorFiscal = $"DEMOPRV{i + 1:D2}FICT",
                    roles = RolProveedor,
                    telefono = $"0000001{i + 1:D3}",
                    confirmaDistinto = true,
                },
                c.Admin);
            c.Ids[$"ter.proveedor.{i + 1:D2}"] = respuesta.Id;
            await c.Api.PutAsync($"ter.proveedor.condiciones.{i + 1:D2}", $"/ter/terceros/{respuesta.Id}/condiciones", new { proveedor = new { condicionesPago = i % 2 == 0 ? "Crédito 30 días DEMO" : "Contado DEMO", plazoEntregaDias = 2 + (i % 5) }, motivo = "Condición DEMO" }, c.Admin);
        }

        c.Contar("ter.proveedores", v.Proveedores);

        // Líneas de crédito a los primeros clientes de empresas y talleres (FIN); los últimos clientes quedan inactivos (TER).
        var conCredito = clientes.Where(x => x.Indice % Clasificaciones.Length >= 2).Take(v.ClientesConCredito).ToList();
        foreach (var (id, indice) in conCredito)
        {
            await c.Api.PutAsync($"fin.credito.{indice + 1:D3}", $"/fin/creditos/{id}", new { limite = 10000 + 5000 * (indice % 4), diasPlazo = 30, estado = "activa" }, c.Admin);
            c.Ids[$"fin.credito.{indice + 1:D3}"] = id;
        }

        c.Contar("fin.lineas_credito", conCredito.Count);

        foreach (var (id, indice) in clientes.TakeLast(v.ClientesInactivos))
        {
            var actual = await c.Api.GetAsync($"ter.cliente.leer.{indice + 1:D3}", $"/ter/terceros/{id}", c.Admin);
            if (actual.TextoDe("estado") == "inactivo")
            {
                continue;
            }

            await c.Api.PostAsync($"ter.cliente.inactivar.{indice + 1:D3}", $"/ter/terceros/{id}/inactivar", new { motivo = "Cliente DEMO inactivo", version = actual.Cuerpo!.Value.Version() }, c.Admin);
        }

        c.Contar("ter.clientes_inactivos", v.ClientesInactivos);
        _ = CultureInfo.InvariantCulture;
    }
}
