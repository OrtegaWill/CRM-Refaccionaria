using System.Text.Json.Serialization;
using Plataforma.Automotriz.Dominio;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

public sealed record ConceptoDeFichaDto(Guid Id, string Codigo, string Nombre, string Estado, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Marca = null);

public sealed record ParteDeFichaDto(Guid ParteReferenciaId, string Numero, string? Descripcion, string? TipoParte, string TipoOpcion);

public sealed record NumeroAlternoDeFichaDto(string Numero);

public sealed record ConfiguracionDeFichaDto(string Marca, string Modelo, int Anio, string? Motor, string Region);

public sealed record AplicacionDeFichaDto(Guid Id, ConfiguracionDeFichaDto Configuracion, string Posicion, string Lado, string? Nota, string Fuente, bool Revisada);

public sealed record AplicacionesDeFichaDto(IReadOnlyList<AplicacionDeFichaDto> Datos, int Pagina, int Tamano, int Total);

public sealed record CompatibilidadDeFichaDto(string Estado, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] AplicacionDeResultadoDto? Aplicacion);

public sealed record AlternativaDeFichaDto(
    Guid ConceptoId, string Codigo, string Nombre, string Relacion, string TipoOpcion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Existencia,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Precio,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ExistenciaEnRedResumenDto? EnRed = null);

public sealed record SustitutoVigenteDto(Guid ConceptoId, string Codigo, string Nombre);

public sealed record DisponibilidadDto(string Estado, [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Existencia);

public sealed record FichaDeParteDto(
    ConceptoDeFichaDto Concepto, IReadOnlyList<ParteDeFichaDto> Partes, IReadOnlyList<NumeroAlternoDeFichaDto> NumerosAlternos, AplicacionesDeFichaDto Aplicaciones,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] CompatibilidadDeFichaDto? Compatibilidad,
    IReadOnlyList<AlternativaDeFichaDto> Alternativas,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] SustitutoVigenteDto? SustitutoVigente,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DisponibilidadDto? Disponibilidad,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] decimal? Precio,
    string Accion,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ListaDePrecioResumen? Lista = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ExistenciaEnRedDeFichaDto? ExistenciaEnRed = null);

public sealed record FiltroDeFicha(Guid? ConfiguracionId, Guid? ListaPrecioId, int AplicacionesPagina, int AplicacionesTamano);

/// <summary>
/// Ficha de una parte (SPEC-AUT-001 §5.1; FR-AUT-010; BR-AUT-004, BR-AUT-006): sus partes de referencia, números alternos, aplicaciones, alternativas y
/// sustituto vigente. Las alternativas siguen la dirección de BR-AUT-004: equivalentes en los dos sentidos y sustitutos solo en el sentido permitido. Sin existencia
/// conocida el precio no se oculta; con existencia cero no se devuelve (BR-AUT-006).
/// </summary>
public sealed class ConsultarFicha(
    ComandosSql sql, ConsultaDeNumeros numeros, IConceptos conceptos, IPrecios precios, IListasPrecio listas, IExistenciaDeSucursal existencia, IExistenciaEnRedDeFicha existenciaEnRed, IPermisos permisos, IReloj reloj)
{
    private const int TopeDeAlternativas = 50;

    public async Task<Resultado<FichaDeParteDto>> ObtenerAsync(SesionActual sesion, Guid conceptoId, FiltroDeFicha filtro, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(filtro);
        if (await conceptos.ObtenerAsync(sesion.EmpresaId, conceptoId, cancelacion) is not { } concepto)
        {
            return Resultado.Fallo<FichaDeParteDto>(ErroresAutomotriz.NoExiste("Concepto"));
        }

        if (filtro.ConfiguracionId is { } cfg
            && await sql.ContarAsync($"SELECT COUNT(*) FROM aut_configuracion c WHERE c.id = @i AND {SqlDeAutomotriz.Visible("c")}", cancelacion, ("@i", cfg), ("@e", sesion.EmpresaId)) == 0)
        {
            return Resultado.Fallo<FichaDeParteDto>(ErroresAutomotriz.NoExiste("Configuración"));
        }

        var verPrecio = filtro.ListaPrecioId is not null && await permisos.TieneAsync(PermisosDeLectura.PrecioConsultar, cancelacion);
        ListaDePrecioResumen? lista = null;
        if (verPrecio)
        {
            lista = await listas.ObtenerActivaAsync(sesion.EmpresaId, filtro.ListaPrecioId!.Value, cancelacion);
            if (lista is null)
            {
                return Resultado.Fallo<FichaDeParteDto>(ErroresAutomotriz.DatoInvalido("listaPrecioId", "La lista de precios no existe o no está activa."));
            }
        }

        var partes = await sql.ListarAsync(
            "SELECT p.id, p.numero, p.numero_normalizado, p.descripcion, t.nombre, v.tipo_opcion FROM aut_vinculo_concepto v JOIN aut_parte_referencia p ON p.id = v.parte_referencia_id "
            + "LEFT JOIN aut_tipo_parte t ON t.id = p.tipo_parte_id WHERE v.concepto_id = @c AND v.empresa_id = @e AND v.activo = 1 ORDER BY p.numero_normalizado, p.id",
            l => (Dto: new ParteDeFichaDto(l.GetGuid(0), l.GetString(1), Lectura.TextoONulo(l, 3), Lectura.TextoONulo(l, 4), l.GetString(5)), Normalizado: l.GetString(2)), cancelacion,
            ("@c", conceptoId), ("@e", sesion.EmpresaId));
        var alternos = await sql.ListarAsync(
            "SELECT n.numero, n.numero_normalizado FROM aut_numero_alterno n WHERE n.concepto_id = @c AND n.empresa_id = @e AND n.activo = 1 ORDER BY n.numero_normalizado",
            l => (Numero: l.GetString(0), Normalizado: l.GetString(1)), cancelacion, ("@c", conceptoId), ("@e", sesion.EmpresaId));

        var aplicaciones = await AplicacionesAsync(sesion.EmpresaId, conceptoId, filtro, cancelacion);
        var compatibilidad = filtro.ConfiguracionId is { } c2 ? await CompatibilidadAsync(sesion.EmpresaId, conceptoId, c2, cancelacion) : null;

        // Alternativas: mismas partes, equivalencias en los dos sentidos y sustitutos solo en el sentido permitido (BR-AUT-004).
        // Una regla de marca puede haber quitado ceros al número guardado; las referencias cruzadas no tienen marca y los conservan (BR-AUT-003).
        var misNumeros = partes.SelectMany(p => new[] { p.Normalizado, NormalizadorNumeroParte.Normalizar(p.Dto.Numero) })
            .Concat(alternos.SelectMany(a => new[] { a.Normalizado, NormalizadorNumeroParte.Normalizar(a.Numero) })).Distinct(StringComparer.Ordinal).ToList();
        var cruces = await numeros.CrucesAsync(sesion.EmpresaId, misNumeros, cancelacion);
        var permitidos = cruces.Where(c => c.Relacion != RelacionesDeCruce.SustituidoPor).ToList();
        var relaciones = new Dictionary<Guid, string>();
        foreach (var h in await numeros.ConceptosAsync(sesion.EmpresaId, [.. permitidos.Select(c => c.NumeroHalladoNormalizado).Distinct(StringComparer.Ordinal)], prefijo: false, cancelacion))
        {
            var rel = permitidos.First(c => c.NumeroHalladoNormalizado == h.NumeroNormalizado).Relacion == RelacionesDeCruce.SustituyeA ? "sustituye" : "equivalente";
            if (!relaciones.TryGetValue(h.ConceptoId, out var previa) || rel == "sustituye" && previa != "sustituye")
            {
                relaciones[h.ConceptoId] = rel;
            }
        }

        foreach (var id in await sql.ListarAsync(
            "SELECT DISTINCT v2.concepto_id FROM aut_vinculo_concepto v JOIN aut_vinculo_concepto v2 ON v2.parte_referencia_id = v.parte_referencia_id AND v2.concepto_id <> v.concepto_id AND v2.empresa_id = v.empresa_id AND v2.activo = 1 "
            + $"WHERE v.concepto_id = @c AND v.empresa_id = @e AND v.activo = 1 LIMIT {TopeDeAlternativas}",
            l => l.GetGuid(0), cancelacion, ("@c", conceptoId), ("@e", sesion.EmpresaId)))
        {
            _ = relaciones.TryAdd(id, "mismaParte");
        }

        _ = relaciones.Remove(conceptoId);
        var info = new Dictionary<Guid, ConceptoResumen>(await conceptos.ObtenerVariosAsync(sesion.EmpresaId, [.. relaciones.Keys], cancelacion));
        if (concepto.SustitutoId is { } sid && concepto.Estado == "sustituido" && !info.ContainsKey(sid) && await conceptos.ObtenerAsync(sesion.EmpresaId, sid, cancelacion) is { } sc)
        {
            info[sid] = sc;
        }

        var activos = relaciones.Keys.Where(id => info.TryGetValue(id, out var r) && r.Estado != "inactivo").ToList();
        var tipos = new Dictionary<Guid, string>();
        foreach (var lote in activos.Chunk(500))
        {
            foreach (var (id, opcion) in await sql.ListarAsync(
                $"SELECT v.concepto_id, v.tipo_opcion FROM aut_vinculo_concepto v WHERE v.empresa_id = @e AND v.activo = 1 AND v.concepto_id IN ({string.Join(", ", lote.Select((_, i) => $"@i{i}"))})",
                l => (l.GetGuid(0), l.GetString(1)), cancelacion, [("@e", sesion.EmpresaId), .. lote.Select((c, i) => ($"@i{i}", (object?)c))]))
            {
                tipos[id] = tipos.TryGetValue(id, out var a) && OrdenDeOpciones.RangoDeOpcion(a) <= OrdenDeOpciones.RangoDeOpcion(opcion) ? a : opcion;
            }
        }

        var disponible = await existencia.DisponibleAsync([conceptoId, .. activos], cancelacion);
        var ordenadas = activos
            .Select(id => (Id: id, Clave: new ClaveDeOrden(null, disponible is null ? null : !info[id].ManejaExistencias || disponible.GetValueOrDefault(id) > 0, 0, tipos.GetValueOrDefault(id, "generica"), info[id].Codigo, id)))
            .OrderBy(x => relaciones[x.Id] == "mismaParte" ? 2 : relaciones[x.Id] == "equivalente" ? 1 : 0).ThenBy(x => x.Clave, OrdenDeOpciones.Instancia).Take(TopeDeAlternativas).ToList();
        var ahora = reloj.Ahora;
        // Existencia de otras sucursales: una sola consulta para el concepto y sus alternativas; nula si no se conoce (la ficha responde igual).
        var enRed = await existenciaEnRed.ConsultarAsync(sesion, [conceptoId, .. ordenadas.Select(o => o.Id)], cancelacion);
        var alternativas = new List<AlternativaDeFichaDto>();
        foreach (var (id, _) in ordenadas)
        {
            var r = info[id];
            var stock = disponible is null || !r.ManejaExistencias ? (decimal?)null : disponible.GetValueOrDefault(id);
            alternativas.Add(new AlternativaDeFichaDto(id, r.Codigo, r.Nombre, relaciones[id], tipos.GetValueOrDefault(id, "generica"), stock, await PrecioAsync(sesion.EmpresaId, verPrecio, filtro.ListaPrecioId, id, stock, ahora, cancelacion),
                enRed is not null && enRed.TryGetValue(id, out var red) ? new ExistenciaEnRedResumenDto(red.HayEnOtrasSucursales, red.FechaCorte) : null));
        }

        // Sustituto vigente: el que dice CAT o, si no, el destino de una sustitución direccional que parte de sus números.
        SustitutoVigenteDto? sustituto = null;
        if (concepto.Estado == "sustituido" && concepto.SustitutoId is { } s && info.TryGetValue(s, out var rs) && rs.Estado != "inactivo")
        {
            sustituto = new SustitutoVigenteDto(rs.Id, rs.Codigo, rs.Nombre);
        }
        else if (alternativas.Find(a => a.Relacion == "sustituye") is { } alt)
        {
            sustituto = new SustitutoVigenteDto(alt.ConceptoId, alt.Codigo, alt.Nombre);
        }

        var propia = disponible?.GetValueOrDefault(conceptoId);
        DisponibilidadDto? disponibilidad = disponible is null ? null : !concepto.ManejaExistencias ? new DisponibilidadDto("noManejaExistencias", null) : new DisponibilidadDto(propia > 0 ? "disponible" : "agotado", propia);
        var vender = disponible is not null && (!concepto.ManejaExistencias || propia > 0);
        var precio = await PrecioAsync(sesion.EmpresaId, verPrecio, filtro.ListaPrecioId, conceptoId, disponible is null || !concepto.ManejaExistencias ? null : propia, ahora, cancelacion);
        return Resultado.Correcto(new FichaDeParteDto(
            new ConceptoDeFichaDto(concepto.Id, concepto.Codigo, concepto.Nombre, concepto.Estado, concepto.MarcaNombre), [.. partes.Select(p => p.Dto)], [.. alternos.Select(a => new NumeroAlternoDeFichaDto(a.Numero))],
            aplicaciones, compatibilidad, alternativas, sustituto, disponibilidad, precio, vender ? "vender" : "cotizar", lista,
            enRed is not null && concepto.ManejaExistencias && enRed.TryGetValue(conceptoId, out var propiaEnRed) ? propiaEnRed : null));
    }

    /// <summary>El precio vigente en la lista, solo con permiso y lista, y nunca si se sabe que no hay existencia (BR-AUT-006).</summary>
    private async Task<decimal?> PrecioAsync(Guid empresaId, bool permitido, Guid? lista, Guid conceptoId, decimal? existenciaConocida, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        if (!permitido || lista is null || existenciaConocida <= 0)
        {
            return null;
        }

        return await precios.VigenteAsync(empresaId, conceptoId, lista.Value, ahora, cancelacion) is { } p ? Math.Round(p.Importe, 2, MidpointRounding.AwayFromZero) : null;
    }

    private async Task<AplicacionesDeFichaDto> AplicacionesAsync(Guid empresaId, Guid conceptoId, FiltroDeFicha filtro, CancellationToken cancelacion)
    {
        var pagina = Math.Max(filtro.AplicacionesPagina, 1);
        var tamano = Math.Clamp(filtro.AplicacionesTamano, 1, ParametrosDePagina.TamanoMaximo);
        var desde = $"FROM aut_vinculo_concepto v JOIN aut_aplicacion a ON a.parte_referencia_id = v.parte_referencia_id {SqlDeAutomotriz.UnirVersionActiva("a", "va")} "
            + "JOIN aut_configuracion c ON c.id = a.configuracion_id JOIN aut_modelo_vehiculo m ON m.id = c.modelo_id JOIN aut_marca_vehiculo k ON k.id = m.marca_id "
            + $"WHERE v.concepto_id = @c AND v.empresa_id = @e AND v.activo = 1 AND {SqlDeAutomotriz.Visible("a")} AND {SqlDeAutomotriz.Efectiva("a", "va")}";
        var p = new (string, object?)[] { ("@c", conceptoId), ("@e", empresaId) };
        var total = (int)await sql.ContarAsync("SELECT COUNT(DISTINCT a.id) " + desde, cancelacion, p);
        var datos = await sql.ListarAsync(
            "SELECT DISTINCT a.id, k.nombre, m.nombre, c.anio, c.motor, c.region, a.posicion, a.lado, a.nota, a.fuente, a.revisada " + desde + " ORDER BY k.nombre, m.nombre, c.anio, c.motor, a.id LIMIT @t OFFSET @s",
            l => new AplicacionDeFichaDto(l.GetGuid(0), new ConfiguracionDeFichaDto(l.GetString(1), l.GetString(2), l.GetInt32(3), Lectura.TextoONulo(l, 4), l.GetString(5)), l.GetString(6), l.GetString(7), Lectura.TextoONulo(l, 8), l.GetString(9), l.GetBoolean(10)),
            cancelacion, [.. p, ("@t", tamano), ("@s", new ParametrosDePagina(Math.Max(pagina, 1), tamano).Saltar)]);
        return new AplicacionesDeFichaDto(datos, pagina, tamano, total);
    }

    private async Task<CompatibilidadDeFichaDto> CompatibilidadAsync(Guid empresaId, Guid conceptoId, Guid configuracionId, CancellationToken cancelacion)
    {
        var apps = await sql.ListarAsync(
            $"SELECT a.id, a.posicion, a.lado, a.revisada, a.nota, a.fuente FROM aut_vinculo_concepto v JOIN aut_aplicacion a ON a.parte_referencia_id = v.parte_referencia_id AND a.configuracion_id = @g {SqlDeAutomotriz.UnirVersionActiva("a", "va")} "
            + $"WHERE v.concepto_id = @c AND v.empresa_id = @e AND v.activo = 1 AND {SqlDeAutomotriz.Visible("a")} AND {SqlDeAutomotriz.Efectiva("a", "va")} ORDER BY a.revisada DESC, a.id LIMIT 1",
            l => new AplicacionDeResultadoDto(l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetBoolean(3)), cancelacion, ("@c", conceptoId), ("@e", empresaId), ("@g", configuracionId));
        return apps.Count == 0 ? new CompatibilidadDeFichaDto("sinAplicacion", null) : new CompatibilidadDeFichaDto(apps[0].Revisada ? "aplica" : "verificar", apps[0]);
    }
}
