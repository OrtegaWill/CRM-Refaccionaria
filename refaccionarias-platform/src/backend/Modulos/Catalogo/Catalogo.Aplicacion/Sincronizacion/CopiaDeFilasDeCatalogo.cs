using System.Data.Common;
using System.Text.Json;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using static Plataforma.Catalogo.Aplicacion.Sincronizacion.TablasDeCatalogoReplicadas;

namespace Plataforma.Catalogo.Aplicacion.Sincronizacion;

/// <summary>
/// Copia en el central las <c>filas</c> de <c>cat.precio.cambiado</c> y <c>cat.precio_sucursal.cambiado</c> (SPEC-SYN-002 §7.3; IT-832): cada fila tal como la dejó el origen, con
/// <c>creado_por</c> y las columnas de auditoría, sin recalcular vigencias. Una fila que ya está solo avanza si trae una versión mayor (vigencia y cancelación; nunca importe,
/// concepto, lista ni sucursal). Las filas que dejan de estar abiertas se escriben antes que las abiertas, para no tener dos abiertas a la vez en la llave única.
/// </summary>
internal static class CopiaDeFilasDeCatalogo
{
    /// <summary>Si <c>filas</c> trae la tabla raíz con la fila del evento: solo entonces el aplicador la usa; si no, sigue su ruta con el cuerpo (eventos anteriores).</summary>
    public static bool Trae(JsonElement cuerpo, Tabla raiz, Guid id, out JsonElement filas)
    {
        ArgumentNullException.ThrowIfNull(raiz);
        filas = default;
        if (!cuerpo.TryGetProperty("filas", out var f) || f.ValueKind != JsonValueKind.Object || !f.TryGetProperty(raiz.Nombre, out var lista) || lista.ValueKind != JsonValueKind.Array)
        {
            return false;
        }

        if (!lista.EnumerateArray().Any(x => x.ValueKind == JsonValueKind.Object && x.TryGetProperty("id", out var i) && i.ValueKind == JsonValueKind.String && i.GetGuid() == id))
        {
            return false;
        }

        filas = f;
        return true;
    }

    public static async Task<ResultadoDeAplicacion> AplicarAsync(ComandosSql sql, SobreDeEvento sobre, Tabla tabla, string tipoDePrecio, JsonElement cuerpo, JsonElement filas, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sql);
        ArgumentNullException.ThrowIfNull(sobre);
        ArgumentNullException.ThrowIfNull(tabla);
        foreach (var propiedad in filas.EnumerateObject())
        {
            if (propiedad.Name != tabla.Nombre)
            {
                return ResultadoDeAplicacion.Error($"{sobre.Tipo} trae filas de una tabla que CAT no aplica en este evento: {propiedad.Name}.");
            }
        }

        var porSucursal = tabla.Nombre == PrecioSucursal.Nombre;
        var todas = filas.GetProperty(tabla.Nombre).EnumerateArray().ToList();
        var idDelEvento = cuerpo.GetProperty("id").GetGuid();
        var raiz = todas.First(f => (Guid)Valor(tabla.Col("id"), f)! == idDelEvento);
        if (cuerpo.TryGetProperty("importe", out var importeDelCuerpo) && importeDelCuerpo.ValueKind == JsonValueKind.Number
            && importeDelCuerpo.GetDecimal() != Convert.ToDecimal(Valor(tabla.Col("importe"), raiz), System.Globalization.CultureInfo.InvariantCulture))
        {
            return ResultadoDeAplicacion.Error($"{sobre.Tipo} trae un importe en el cuerpo que no es el de la fila raíz de filas.");
        }

        // Las filas vecinas (otras vigencias) son de la misma llave del evento: mismo concepto y misma lista (y la sucursal, ya comprobada abajo).
        foreach (var vecina in todas)
        {
            if ((Guid)Valor(tabla.Col("concepto_id"), vecina)! != (Guid)Valor(tabla.Col("concepto_id"), raiz)!
                || (Guid)Valor(tabla.Col("lista_precio_id"), vecina)! != (Guid)Valor(tabla.Col("lista_precio_id"), raiz)!)
            {
                return ResultadoDeAplicacion.Error($"{sobre.Tipo} trae filas vecinas de otro concepto o de otra lista que el del evento.");
            }
        }

        foreach (var fila in todas)
        {
            var id = Guid.Parse(fila.GetProperty("id").GetString()!);
            if (porSucursal && (Valor(tabla.Col("sucursal_id"), fila) as Guid?) != sobre.SucursalId)
            {
                return ResultadoDeAplicacion.Error("La sucursal del precio no es la que envía el evento.");
            }

            // BR-CORE-001: una fila que ya está en el central y es de otra empresa no se toca.
            var duenos = await sql.ListarAsync($"SELECT empresa_id FROM {tabla.Nombre} WHERE id = @id", l => l.GetGuid(0), ct, ("@id", id));
            if (duenos.Count > 0 && duenos[0] != sobre.EmpresaId)
            {
                return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipoDePrecio, id));
            }
        }

        foreach (var (tablaReferida, tipo, columna) in new[] { ("cat_concepto", "cat.concepto", "concepto_id"), ("cat_lista_precio", "cat.lista_precio", "lista_precio_id") })
        {
            foreach (var referencia in todas.Select(f => (Guid)Valor(tabla.Col(columna), f)!).Distinct())
            {
                var duenos = await sql.ListarAsync($"SELECT empresa_id FROM {tablaReferida} WHERE id = @id", l => l.GetGuid(0), ct, ("@id", referencia));
                if (duenos.Count == 0)
                {
                    return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(tipo, referencia));
                }

                if (duenos[0] != sobre.EmpresaId)
                {
                    return ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipo, referencia));
                }
            }
        }

        static bool Abierta(JsonElement f) =>
            f.GetProperty("estado").GetString() == "activo" && (!f.TryGetProperty("vigente_hasta", out var h) || h.ValueKind == JsonValueKind.Null);
        var ordenadas = todas.Where(f => !Abierta(f)).OrderBy(f => f.GetProperty("vigente_desde").GetDateTimeOffset()).ThenBy(f => f.GetProperty("id").GetString(), StringComparer.Ordinal)
            .Concat(todas.Where(Abierta)).ToList();

        try
        {
            foreach (var fila in ordenadas)
            {
                var resultado = await CopiarAsync(sql, sobre, tabla, porSucursal, fila, ct);
                if (resultado is not null)
                {
                    return resultado;
                }
            }
        }
        catch (DbException ex) when (ex.SqlState == "23000" && ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal))
        {
            // Quien creó, canceló o cambió todavía no está en el central: el evento espera. SYN revierte lo escrito.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("core.usuario", UsuarioQueFalta(ex, todas, tabla)));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otra vigencia abierta o con el mismo inicio: no se pisa; lo revisa una persona.
            return ResultadoDeAplicacion.Error("La vigencia del precio choca con otra que ya está en el central.");
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    private static async Task<ResultadoDeAplicacion?> CopiarAsync(
        ComandosSql sql, SobreDeEvento sobre, Tabla tabla, bool porSucursal, JsonElement fila, CancellationToken ct)
    {
        var id = (Guid)Valor(tabla.Col("id"), fila)!;
        var actual = await sql.ListarAsync(
            $"SELECT concepto_id, lista_precio_id, version{(porSucursal ? ", sucursal_id" : string.Empty)} FROM {tabla.Nombre} WHERE id = @id FOR UPDATE",
            l => (Concepto: l.GetGuid(0), Lista: l.GetGuid(1), Version: l.GetInt32(2), Sucursal: porSucursal ? l.GetGuid(3) : Guid.Empty), ct, ("@id", id));
        var version = (long)Valor(tabla.Col("version"), fila)!;
        if (actual.Count > 0)
        {
            var a = actual[0];
            if (a.Concepto != (Guid)Valor(tabla.Col("concepto_id"), fila)! || a.Lista != (Guid)Valor(tabla.Col("lista_precio_id"), fila)!
                || (porSucursal && a.Sucursal != sobre.SucursalId))
            {
                return ResultadoDeAplicacion.Error(
                    porSucursal ? "El precio de sucursal ya existe con otra sucursal, concepto o lista." : "El precio ya existe con otro concepto o lista.");
            }

            if (a.Version < version)
            {
                _ = await sql.EjecutarAsync(
                    $"UPDATE {tabla.Nombre} SET vigente_hasta = @hasta, estado = @estado, cancelado_en = @cen, cancelado_por = @cpor, motivo_cancelacion = @cmot, actualizado_en = @aen, "
                    + "actualizado_por = @apor, version = @version WHERE id = @id AND empresa_id = @e",
                    ct, ("@hasta", Valor(tabla.Col("vigente_hasta"), fila)), ("@estado", Valor(tabla.Col("estado"), fila)), ("@cen", Valor(tabla.Col("cancelado_en"), fila)),
                    ("@cpor", Valor(tabla.Col("cancelado_por"), fila)), ("@cmot", Valor(tabla.Col("motivo_cancelacion"), fila)), ("@aen", Valor(tabla.Col("actualizado_en"), fila)),
                    ("@apor", Valor(tabla.Col("actualizado_por"), fila)), ("@version", version), ("@id", id), ("@e", sobre.EmpresaId));
            }

            return null;
        }

        _ = await sql.EjecutarAsync(
            $"INSERT INTO {tabla.Nombre} (empresa_id, {string.Join(", ", tabla.Columnas.Select(c => c.Nombre))}) VALUES (@e, {string.Join(", ", tabla.Columnas.Select((_, i) => $"@c{i}"))})",
            ct, [("@e", sobre.EmpresaId), .. tabla.Columnas.Select((c, i) => ($"@c{i}", Valor(c, fila)))]);
        return null;
    }

    private static Guid UsuarioQueFalta(DbException ex, List<JsonElement> filas, Tabla tabla)
    {
        var columnas = new[] { "creado_por", "cancelado_por", "actualizado_por" };
        var citadas = columnas.Where(c => ex.Message.Contains(c, StringComparison.Ordinal)).Concat(columnas).Distinct();
        foreach (var columna in citadas)
        {
            foreach (var fila in filas)
            {
                if (Valor(tabla.Col(columna), fila) is Guid usuario)
                {
                    return usuario;
                }
            }
        }

        return (Guid)Valor(tabla.Col("id"), filas[0])!;
    }
}
