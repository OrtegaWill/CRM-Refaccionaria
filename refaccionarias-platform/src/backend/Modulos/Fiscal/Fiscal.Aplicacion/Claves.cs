using System.Data.Common;
using System.Text.Json.Serialization;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Fiscal.Aplicacion;

public sealed record ClaveConceptoDto(string Alcance, Guid? ConceptoId, Guid? CategoriaId, string ClaveProducto, string? ClaveUnidad, string? ObjetoImpuesto, Guid? ValidadaPor, DateTimeOffset? ValidadaEn, int Version);

public sealed record UnidadDto(string UnidadClave, string ClaveUnidad, int Version);

public sealed record ImpuestoDto(string ImpuestoClave, decimal Tasa, string ImpuestoSat, string TipoFactor, decimal? TasaOCuota, int Version);

public sealed record FormaPagoDto(string Origen, string FormaClave, string ClaveSat, int Version);

public sealed record ClaveFaltante(string Alcance, Guid? ConceptoId, Guid? CategoriaId, string Campo, string Clave, string Motivo);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeClaveConcepto(string? Alcance, Guid? ConceptoId, Guid? CategoriaId, string? ClaveProducto, string? ClaveUnidad, string? ObjetoImpuesto, int? Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeUnidad(string? UnidadClave, string? ClaveUnidad, int? Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeImpuesto(string? ImpuestoClave, decimal? Tasa, string? ImpuestoSat, string? TipoFactor, decimal? TasaOCuota, int? Version);

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record PeticionDeFormaPago(string? Origen, string? FormaClave, string? ClaveSat, int? Version);

/// <summary>
/// Claves del SAT por concepto y por categoría, y las correspondencias de unidades, impuestos y formas de pago (SPEC-FIS-001 §6.1 puntos 5, 6 y 15). Nada nace sembrado: lo que espera al contador
/// está vacío y <c>GET /preparacion</c> lo dice. Toda clave debe existir y estar vigente hoy en el catálogo cargado; una vencida no se acepta. Cada escritura es un alta o una corrección con versión.
/// </summary>
public sealed class AdministrarClaves(
    IConexionOperacion operacion, ComandosSql sql, RegistroFiscal registro, IReloj reloj, IGeneradorIdentificador identificadores, ApoyoFiscal apoyo, ConsultaDeCatalogos catalogos,
    IConceptos conceptos, ICategorias categorias)
{
    // ---------- claves por concepto y categoría ----------

    public async Task<IReadOnlyList<ClaveConceptoDto>> ListarClavesAsync(Guid empresaId, CancellationToken cancelacion) =>
        await sql.ListarAsync(
            "SELECT alcance, concepto_id, categoria_id, clave_producto, clave_unidad, objeto_impuesto, validada_por, validada_en, version FROM fis_clave_concepto WHERE empresa_id = @e ORDER BY alcance, id",
            LeerClave, cancelacion, ("@e", empresaId));

    public Task<Resultado<ClaveConceptoDto>> GuardarClaveAsync(SesionActual sesion, PeticionDeClaveConcepto datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var alcance = datos.Alcance;
                if (alcance is not ("concepto" or "categoria") || (alcance == "concepto") != (datos.ConceptoId is not null) || (alcance == "categoria") != (datos.CategoriaId is not null))
                {
                    errores.Add(new DetalleError("alcance", "Es concepto con conceptoId o categoria con categoriaId, y solo uno de los dos."));
                }

                var clave = (datos.ClaveProducto ?? string.Empty).Trim();
                if (clave.Length == 0 || clave.Length > 20)
                {
                    errores.Add(new DetalleError("claveProducto", "Es obligatoria."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ClaveConceptoDto>(ErroresFiscales.DatosInvalidos(errores));
                }

                if (alcance == "concepto" ? await conceptos.ObtenerAsync(sesion.EmpresaId, datos.ConceptoId!.Value, ct) is null : !await categorias.ExisteActivaAsync(sesion.EmpresaId, datos.CategoriaId!.Value, ct))
                {
                    return Resultado.Fallo<ClaveConceptoDto>(ErroresFiscales.NoExiste(alcance == "concepto" ? "Concepto" : "Categoría"));
                }

                var unidad = string.IsNullOrWhiteSpace(datos.ClaveUnidad) ? null : datos.ClaveUnidad.Trim();
                var objeto = string.IsNullOrWhiteSpace(datos.ObjetoImpuesto) ? null : datos.ObjetoImpuesto.Trim();
                var vigencia = await ValidarClavesAsync(
                    [("claveProducto", CatalogosDelSat.ClaveProdServ, clave), .. unidad is null ? [] : new[] { ("claveUnidad", CatalogosDelSat.ClaveUnidad, unidad) },
                        .. objeto is null ? [] : new[] { ("objetoImpuesto", CatalogosDelSat.ObjetoImp, objeto) }], ct);
                if (vigencia is not null)
                {
                    return Resultado.Fallo<ClaveConceptoDto>(vigencia);
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var campo = alcance == "concepto" ? "concepto_id" : "categoria_id";
                var objetivo = alcance == "concepto" ? datos.ConceptoId!.Value : datos.CategoriaId!.Value;
                var anterior = Utiles.Primero(await sql.ListarAsync(
                    $"SELECT id, version FROM fis_clave_concepto WHERE empresa_id = @e AND {campo} = @o FOR UPDATE", l => Tuple.Create(l.GetGuid(0), l.GetInt32(1)), ct, ("@e", sesion.EmpresaId), ("@o", objetivo)));
                Guid id;
                if (anterior is null)
                {
                    id = identificadores.Nuevo();
                    _ = await sql.EjecutarAsync(
                        $"INSERT INTO fis_clave_concepto (id, empresa_id, alcance, {campo}, clave_producto, clave_unidad, objeto_impuesto, validada_por, validada_en, creado_en, creado_por, dispositivo_id, version) "
                        + "VALUES (@id, @e, @alcance, @o, @clave, @unidad, @objeto, @u, @ahora, @ahora, @u, @dsp, 1)",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@alcance", alcance), ("@o", objetivo), ("@clave", clave), ("@unidad", unidad), ("@objeto", objeto)]);
                }
                else
                {
                    id = anterior.Item1;
                    var rechazo = ExigirVersion<ClaveConceptoDto>(datos.Version, anterior.Item2, "Clave por concepto");
                    if (rechazo is not null)
                    {
                        return rechazo;
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE fis_clave_concepto SET clave_producto = @clave, clave_unidad = @unidad, objeto_impuesto = @objeto, validada_por = @u, validada_en = @ahora, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 "
                        + "WHERE id = @id AND empresa_id = @e",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@clave", clave), ("@unidad", unidad), ("@objeto", objeto)]);
                }

                var guardada = Utiles.Primero(await sql.ListarAsync(
                    "SELECT alcance, concepto_id, categoria_id, clave_producto, clave_unidad, objeto_impuesto, validada_por, validada_en, version FROM fis_clave_concepto WHERE id = @id", LeerClave, ct, ("@id", id)))!;
                await registro.BitacoraAsync(
                    "fis_clave_concepto", id, anterior is null ? "alta" : "cambio", null,
                    new Dictionary<string, object?> { ["alcance"] = alcance, ["objetivoId"] = objetivo, ["claveProducto"] = clave, ["claveUnidad"] = unidad, ["objetoImpuesto"] = objeto }, ct);
                return Resultado.Correcto(guardada);
            },
            cancelacion);
    }

    /// <summary>
    /// Las claves propias que dejaron de existir o vencieron en el catálogo vigente (punto 15): al cambiar de versión, lo que el contador debe revisar. Sin catálogo cargado, falla con
    /// <c>fis.catalogo.no_cargado</c>.
    /// </summary>
    public async Task<Resultado<IReadOnlyList<ClaveFaltante>>> FaltantesAsync(Guid empresaId, CancellationToken cancelacion)
    {
        var version = await apoyo.CatalogoVigenteAsync(cancelacion);
        if (!version.EsCorrecto)
        {
            return Resultado.Fallo<IReadOnlyList<ClaveFaltante>>(version.Error!);
        }

        var hoy = await apoyo.HoyAsync(cancelacion);
        var filas = await ListarClavesAsync(empresaId, cancelacion);
        var faltantes = new List<ClaveFaltante>();
        foreach (var (campo, catalogo, obtener) in new (string, string, Func<ClaveConceptoDto, string?>)[]
        {
            ("claveProducto", CatalogosDelSat.ClaveProdServ, f => f.ClaveProducto), ("claveUnidad", CatalogosDelSat.ClaveUnidad, f => f.ClaveUnidad), ("objetoImpuesto", CatalogosDelSat.ObjetoImp, f => f.ObjetoImpuesto),
        })
        {
            var claves = filas.Select(obtener).Where(c => c is not null).Select(c => c!).ToList();
            var evaluadas = await catalogos.EvaluarAsync(version.Valor.Id, catalogo, claves, hoy, cancelacion);
            faltantes.AddRange(filas.Where(f => obtener(f) is { } c && evaluadas[c].Estado != EstadoDeClave.Vigente)
                .Select(f => new ClaveFaltante(f.Alcance, f.ConceptoId, f.CategoriaId, campo, obtener(f)!, evaluadas[obtener(f)!].Estado == EstadoDeClave.Vencida ? "vencida" : "no_existe")));
        }

        return Resultado.Correcto<IReadOnlyList<ClaveFaltante>>(faltantes);
    }

    /// <summary>La clave de producto que rige para un concepto: la propia si la tiene y, si no, la de su categoría (nunca al revés; mutación 13).</summary>
    public static string? ClaveQueRige(ClaveConceptoDto? delConcepto, ClaveConceptoDto? delaCategoria) => (delConcepto ?? delaCategoria)?.ClaveProducto;

    // ---------- unidades ----------

    public async Task<IReadOnlyList<UnidadDto>> ListarUnidadesAsync(Guid empresaId, CancellationToken cancelacion) =>
        await sql.ListarAsync("SELECT unidad_clave, clave_unidad, version FROM fis_unidad WHERE empresa_id = @e ORDER BY unidad_clave", l => new UnidadDto(l.GetString(0), l.GetString(1), l.GetInt32(2)), cancelacion, ("@e", empresaId));

    public Task<Resultado<UnidadDto>> GuardarUnidadAsync(SesionActual sesion, PeticionDeUnidad datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var unidad = (datos.UnidadClave ?? string.Empty).Trim();
                var sat = (datos.ClaveUnidad ?? string.Empty).Trim();
                if (unidad.Length is 0 or > 20 || sat.Length == 0)
                {
                    return Resultado.Fallo<UnidadDto>(ErroresFiscales.DatosInvalidos([new DetalleError("unidadClave", "La unidad y su clave del SAT son obligatorias.")]));
                }

                var vigencia = await ValidarClavesAsync([("claveUnidad", CatalogosDelSat.ClaveUnidad, sat)], ct);
                if (vigencia is not null)
                {
                    return Resultado.Fallo<UnidadDto>(vigencia);
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var anterior = Utiles.Primero(await sql.ListarAsync(
                    "SELECT id, version FROM fis_unidad WHERE empresa_id = @e AND unidad_clave = @k FOR UPDATE", LeerIdYVersion, ct, ("@e", sesion.EmpresaId), ("@k", unidad)));
                var id = anterior?.Item1 ?? identificadores.Nuevo();
                if (anterior is null)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO fis_unidad (id, empresa_id, unidad_clave, clave_unidad, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @k, @v, @ahora, @u, @dsp, 1)",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@k", unidad), ("@v", sat)]);
                }
                else
                {
                    if (ExigirVersion<UnidadDto>(datos.Version, anterior.Item2, "Unidad") is { } rechazo)
                    {
                        return rechazo;
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE fis_unidad SET clave_unidad = @v, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@v", sat)]);
                }

                var guardada = Utiles.Primero(await sql.ListarAsync(
                    "SELECT unidad_clave, clave_unidad, version FROM fis_unidad WHERE id = @id", l => new UnidadDto(l.GetString(0), l.GetString(1), l.GetInt32(2)), ct, ("@id", id)))!;
                await registro.BitacoraAsync("fis_unidad", id, anterior is null ? "alta" : "cambio", null, new Dictionary<string, object?> { ["unidadClave"] = unidad, ["claveUnidad"] = sat }, ct);
                return Resultado.Correcto(guardada);
            },
            cancelacion);
    }

    // ---------- formas de pago ----------

    public async Task<IReadOnlyList<FormaPagoDto>> ListarFormasAsync(Guid empresaId, CancellationToken cancelacion) =>
        await sql.ListarAsync("SELECT origen, forma_clave, clave_sat, version FROM fis_forma_pago WHERE empresa_id = @e ORDER BY origen, forma_clave", l => new FormaPagoDto(l.GetString(0), l.GetString(1), l.GetString(2), l.GetInt32(3)), cancelacion, ("@e", empresaId));

    public Task<Resultado<FormaPagoDto>> GuardarFormaAsync(SesionActual sesion, PeticionDeFormaPago datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var origen = datos.Origen;
                var forma = (datos.FormaClave ?? string.Empty).Trim();
                var sat = (datos.ClaveSat ?? string.Empty).Trim();
                if (origen is not ("forma" or "saldoFavor" or "anticipo") || (origen == "forma") != (forma.Length > 0) || forma.Length > 20 || sat.Length == 0)
                {
                    return Resultado.Fallo<FormaPagoDto>(ErroresFiscales.DatosInvalidos([new DetalleError("origen", "El origen es forma (con formaClave), saldoFavor o anticipo (sin ella), y la clave del SAT es obligatoria.")]));
                }

                var vigencia = await ValidarClavesAsync([("claveSat", CatalogosDelSat.FormaPago, sat)], ct);
                if (vigencia is not null)
                {
                    return Resultado.Fallo<FormaPagoDto>(vigencia);
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var anterior = Utiles.Primero(await sql.ListarAsync(
                    "SELECT id, version FROM fis_forma_pago WHERE empresa_id = @e AND origen = @o AND forma_clave = @f FOR UPDATE", LeerIdYVersion, ct, ("@e", sesion.EmpresaId), ("@o", origen), ("@f", forma)));
                var id = anterior?.Item1 ?? identificadores.Nuevo();
                if (anterior is null)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO fis_forma_pago (id, empresa_id, origen, forma_clave, clave_sat, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @o, @f, @v, @ahora, @u, @dsp, 1)",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@o", origen), ("@f", forma), ("@v", sat)]);
                }
                else
                {
                    if (ExigirVersion<FormaPagoDto>(datos.Version, anterior.Item2, "Forma de pago") is { } rechazo)
                    {
                        return rechazo;
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE fis_forma_pago SET clave_sat = @v, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@v", sat)]);
                }

                var guardada = Utiles.Primero(await sql.ListarAsync(
                    "SELECT origen, forma_clave, clave_sat, version FROM fis_forma_pago WHERE id = @id", l => new FormaPagoDto(l.GetString(0), l.GetString(1), l.GetString(2), l.GetInt32(3)), ct, ("@id", id)))!;
                await registro.BitacoraAsync("fis_forma_pago", id, anterior is null ? "alta" : "cambio", null, new Dictionary<string, object?> { ["origen"] = origen, ["formaClave"] = forma, ["claveSat"] = sat }, ct);
                return Resultado.Correcto(guardada);
            },
            cancelacion);
    }

    // ---------- impuestos ----------

    public async Task<IReadOnlyList<ImpuestoDto>> ListarImpuestosAsync(Guid empresaId, CancellationToken cancelacion) =>
        await sql.ListarAsync(
            "SELECT impuesto_clave, tasa, impuesto_sat, tipo_factor, tasa_o_cuota, version FROM fis_impuesto WHERE empresa_id = @e ORDER BY impuesto_clave, tasa", LeerImpuesto, cancelacion, ("@e", empresaId));

    public Task<Resultado<ImpuestoDto>> GuardarImpuestoAsync(SesionActual sesion, PeticionDeImpuesto datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var errores = new List<DetalleError>();
                var clave = (datos.ImpuestoClave ?? string.Empty).Trim();
                var sat = (datos.ImpuestoSat ?? string.Empty).Trim();
                var factor = (datos.TipoFactor ?? string.Empty).Trim();
                if (clave.Length is 0 or > 20)
                {
                    errores.Add(new DetalleError("impuestoClave", "Es obligatoria."));
                }

                if (datos.Tasa is null or < 0 or > 999)
                {
                    errores.Add(new DetalleError("tasa", "Es obligatoria y no es negativa."));
                }

                if (sat.Length == 0 || factor.Length == 0)
                {
                    errores.Add(new DetalleError("impuestoSat", "El impuesto y el tipo de factor del SAT son obligatorios."));
                }

                if (datos.TasaOCuota is < 0)
                {
                    errores.Add(new DetalleError("tasaOCuota", "No es negativa."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ImpuestoDto>(ErroresFiscales.DatosInvalidos(errores));
                }

                var vigencia = await ValidarClavesAsync([("impuestoSat", CatalogosDelSat.Impuesto, sat), ("tipoFactor", CatalogosDelSat.TipoFactor, factor)], ct);
                if (vigencia is not null)
                {
                    return Resultado.Fallo<ImpuestoDto>(vigencia);
                }

                if (factor == "Exento" && datos.TasaOCuota is not null)
                {
                    return Resultado.Fallo<ImpuestoDto>(ErroresFiscales.DatoInvalido("tasaOCuota", "Un impuesto exento no lleva tasa o cuota."));
                }

                if (factor != "Exento" && datos.TasaOCuota is null)
                {
                    return Resultado.Fallo<ImpuestoDto>(ErroresFiscales.DatoInvalido("tasaOCuota", "Es obligatoria si el factor no es exento."));
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var anterior = Utiles.Primero(await sql.ListarAsync(
                    "SELECT id, version FROM fis_impuesto WHERE empresa_id = @e AND impuesto_clave = @k AND tasa = @t FOR UPDATE", l => Tuple.Create(l.GetGuid(0), l.GetInt32(1)), ct,
                    ("@e", sesion.EmpresaId), ("@k", clave), ("@t", datos.Tasa!.Value)));
                var id = anterior?.Item1 ?? identificadores.Nuevo();
                if (anterior is null)
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO fis_impuesto (id, empresa_id, impuesto_clave, tasa, impuesto_sat, tipo_factor, tasa_o_cuota, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @e, @k, @t, @sat, @factor, @toc, @ahora, @u, @dsp, 1)",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@k", clave), ("@t", datos.Tasa!.Value), ("@sat", sat), ("@factor", factor), ("@toc", datos.TasaOCuota)]);
                }
                else
                {
                    var rechazo = ExigirVersion<ImpuestoDto>(datos.Version, anterior.Item2, "Impuesto");
                    if (rechazo is not null)
                    {
                        return rechazo;
                    }

                    _ = await sql.EjecutarAsync(
                        "UPDATE fis_impuesto SET impuesto_sat = @sat, tipo_factor = @factor, tasa_o_cuota = @toc, actualizado_en = @ahora, actualizado_por = @u, version = version + 1 WHERE id = @id AND empresa_id = @e",
                        ct, [.. Utiles.Origen(sesion, ahora), ("@id", id), ("@e", sesion.EmpresaId), ("@sat", sat), ("@factor", factor), ("@toc", datos.TasaOCuota)]);
                }

                var guardado = Utiles.Primero(await sql.ListarAsync(
                    "SELECT impuesto_clave, tasa, impuesto_sat, tipo_factor, tasa_o_cuota, version FROM fis_impuesto WHERE id = @id", LeerImpuesto, ct, ("@id", id)))!;
                await registro.BitacoraAsync(
                    "fis_impuesto", id, anterior is null ? "alta" : "cambio", null,
                    new Dictionary<string, object?> { ["impuestoClave"] = clave, ["tasa"] = datos.Tasa, ["impuestoSat"] = sat, ["tipoFactor"] = factor, ["tasaOCuota"] = datos.TasaOCuota }, ct);
                return Resultado.Correcto(guardado);
            },
            cancelacion);
    }

    // ---------- apoyo ----------

    /// <summary>Cada clave debe estar vigente hoy en su catálogo. Devuelve el error, o nulo si todas valen.</summary>
    private async Task<ErrorRegla?> ValidarClavesAsync(IReadOnlyList<(string Campo, string Catalogo, string Clave)> claves, CancellationToken cancelacion)
    {
        var version = await apoyo.CatalogoVigenteAsync(cancelacion);
        if (!version.EsCorrecto)
        {
            return version.Error;
        }

        var hoy = await apoyo.HoyAsync(cancelacion);
        var errores = new List<DetalleError>();
        foreach (var (campo, catalogo, clave) in claves)
        {
            var estado = (await catalogos.EvaluarUnaAsync(version.Valor.Id, catalogo, clave, hoy, cancelacion)).Estado;
            if (estado != EstadoDeClave.Vigente)
            {
                errores.Add(new DetalleError(campo, estado == EstadoDeClave.Vencida ? $"La clave está vencida en {catalogo}." : $"La clave no existe en {catalogo}."));
            }
        }

        return errores.Count == 0 ? null : ErroresFiscales.DatosInvalidos(errores);
    }

    private static Resultado<T>? ExigirVersion<T>(int? enviada, int actual, string entidad)
        where T : notnull =>
        enviada is null ? Resultado.Fallo<T>(ErroresFiscales.DatoInvalido("version", "Es obligatoria al corregir.")) : enviada != actual ? Resultado.Fallo<T>(ErroresFiscales.VersionObsoleta(entidad)) : null;

    private static Tuple<Guid, int> LeerIdYVersion(DbDataReader l) => Tuple.Create(l.GetGuid(0), l.GetInt32(1));

    private static ClaveConceptoDto LeerClave(DbDataReader l) =>
        new(l.GetString(0), Utiles.GuidONulo(l, 1), Utiles.GuidONulo(l, 2), l.GetString(3), Utiles.TextoONulo(l, 4), Utiles.TextoONulo(l, 5), Utiles.GuidONulo(l, 6), Utiles.FechaONula(l, 7), l.GetInt32(8));

    private static ImpuestoDto LeerImpuesto(DbDataReader l) =>
        new(l.GetString(0), l.GetDecimal(1), l.GetString(2), l.GetString(3), l.IsDBNull(4) ? null : l.GetDecimal(4), l.GetInt32(5));
}
