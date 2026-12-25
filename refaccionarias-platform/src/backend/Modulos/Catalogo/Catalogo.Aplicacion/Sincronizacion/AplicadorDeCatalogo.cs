using System.Data.Common;
using System.Text.Json;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;

namespace Plataforma.Catalogo.Aplicacion.Sincronizacion;

/// <summary>
/// Escribe en el central lo que dicen <c>cat.concepto.creado</c> y <c>cat.precio.cambiado</c> (SPEC-CAT-003 §6; SPEC-SYN-002 §7.2, §8.3 (3 y 6); IT-546). Copia las
/// filas del cuerpo, sin recalcular y sin publicar eventos, en la transacción que abre SYN.
/// <para><b>Idempotente</b> por el identificador: un concepto que ya está no se vuelve a escribir ni se cambia; un precio solo avanza de versión en su vigencia y su
/// cancelación, nunca en su importe.</para>
/// <para><b>Código repetido</b> (T-3): si el código de un alta «por revisar» ya está en la empresa, la fila se guarda igual con <c>revision_motivo =
/// 'codigo_repetido'</c>, que la saca de la llave única; es la cola que revisa la oficina y, mientras exista, no se publica la versión. Solo el central escribe esa
/// marca. Se decide al chocar la llave y no con una consulta previa: dos sucursales se aplican a la vez.</para>
/// Orden de bloqueos: la fila del concepto y luego sus códigos e impuestos; en un precio, el anterior de la misma lista y después el nuevo.
/// </summary>
public sealed class AplicadorDeEventosDeCatalogo(ComandosSql sql, IReloj reloj) : IAplicadorDeEvento
{
    private const string PorRevisar = "por_revisar";

    public IReadOnlyList<string> Tipos { get; } = [EventosDeCatalogo.ConceptoCreado, EventosDeCatalogo.PrecioCambiado];

    public IReadOnlyList<int> Versiones { get; } = [RegistroDeCambios.VersionDeEvento];

    /// <summary>El concepto, en los dos tipos: su precio espera detrás de su alta. Un cuerpo ilegible no declara nada: <c>AplicarAsync</c> responde <c>Error</c>.</summary>
    public IReadOnlyList<ReferenciaDeEvento> Claves(SobreDeEvento sobre)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        try
        {
            var raiz = JsonElement.Parse(sobre.Datos);
            return [new ReferenciaDeEvento("cat.concepto", Id(raiz, sobre.Tipo == EventosDeCatalogo.PrecioCambiado ? "conceptoId" : "id"))];
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or InvalidOperationException or FormatException)
        {
            return [];
        }
    }

    public async Task<ResultadoDeAplicacion> AplicarAsync(SobreDeEvento sobre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sobre);
        if (!Tipos.Contains(sobre.Tipo) || !Versiones.Contains(sobre.Version))
        {
            return ResultadoDeAplicacion.Error($"Tipo o versión que CAT no aplica: {sobre.Tipo} v{sobre.Version}.");
        }

        try
        {
            var raiz = JsonElement.Parse(sobre.Datos);
            var id = Id(raiz, "id");

            // BR-CORE-001: el cuerpo es de la empresa del sobre, que SYN ya comparó con la del enlace.
            if (Id(raiz, "empresaId") != sobre.EmpresaId)
            {
                return Ajena(sobre.Tipo == EventosDeCatalogo.PrecioCambiado ? "cat.precio" : "cat.concepto", id);
            }

            return sobre.Tipo == EventosDeCatalogo.ConceptoCreado
                ? await ConceptoAsync(sobre, raiz, id, cancelacion)
                : await PrecioAsync(sobre, raiz, id, cancelacion);
        }
        catch (Exception ex) when (ex is JsonException or KeyNotFoundException or FormatException or InvalidOperationException or ArgumentNullException or OverflowException)
        {
            return ResultadoDeAplicacion.Error($"El cuerpo de {sobre.Tipo} no es válido.");
        }
    }

    private async Task<ResultadoDeAplicacion> ConceptoAsync(SobreDeEvento sobre, JsonElement c, Guid id, CancellationToken ct)
    {
        var revision = Texto(c, "revisionEstado");
        var altaSucursal = Opcional(c, "altaSucursalId");

        // La sucursal no adopta ni une, ni da de alta a nombre de otra: eso lo decide el central.
        if (revision is not (null or PorRevisar) || (altaSucursal is { } a && a != sobre.SucursalId))
        {
            return ResultadoDeAplicacion.Error($"La marca de revisión de {sobre.Tipo} no la puede poner la sucursal.");
        }

        if (c.TryGetProperty("servicio", out var servicio) && servicio.ValueKind != JsonValueKind.Null)
        {
            return ResultadoDeAplicacion.Error("El evento no trae el identificador del detalle del servicio.");
        }

        if (await DuenoAsync("cat_concepto", id, ct) is { } dueno)
        {
            return dueno == sobre.EmpresaId ? ResultadoDeAplicacion.Aplicado : Ajena("cat.concepto", id);
        }

        if (CopiaDeFilasDeCatalogo.Trae(c, TablasDeCatalogoReplicadas.Concepto, id, out var filas))
        {
            return await ConceptoConFilasAsync(sobre, filas, id, revision == PorRevisar, ct);
        }

        var unidad = Id(c, "unidadMedidaId");
        var categoria = Opcional(c, "categoriaId");
        var marca = Opcional(c, "marcaId");
        var sustituto = Opcional(c, "sustitutoId");
        var codigos = Filas(c, "codigos").Select(x => (Id: Id(x, "id"), Valor: Obligatorio(x, "codigo"), Tipo: Obligatorio(x, "tipo"))).ToList();
        var impuestos = Filas(c, "impuestos").Select(x => (Id: Id(x, "id"), Impuesto: Id(x, "impuestoId"))).ToList();

        var referencias = new List<(string Tabla, string Tipo, Guid? Id, bool DebeExistir)>
        {
            ("cat_unidad_medida", "cat.unidad", unidad, true),
            ("cat_categoria", "cat.categoria", categoria, true),
            ("cat_marca", "cat.marca", marca, true),
            ("cat_concepto", "cat.concepto", sustituto, true),
        };
        referencias.AddRange(impuestos.Select(i => ("cat_impuesto", "cat.impuesto", (Guid?)i.Impuesto, true)));

        // Los identificadores de las filas nuevas tampoco pueden ser los de otra empresa (§8.3 punto 6).
        referencias.AddRange(codigos.Select(x => ("cat_codigo", "cat.codigo", (Guid?)x.Id, false)));
        referencias.AddRange(impuestos.Select(i => ("cat_concepto_impuesto", "cat.concepto_impuesto", (Guid?)i.Id, false)));
        if (await RequiereAsync(sobre, referencias, ct) is { } sinReferencia)
        {
            return sinReferencia;
        }

        var creado = c.GetProperty("creadoEn").GetDateTimeOffset();
        var urgente = revision == PorRevisar;
        await InsertarMarcandoRepetidoAsync(
            "INSERT INTO cat_concepto (id, empresa_id, tipo, codigo, nombre, descripcion, categoria_id, marca_id, unidad_medida_id, maneja_existencias, costo_referencia, estado, sustituto_id, "
            + "revision_estado, alta_sucursal_id, creado_en, version, revision_motivo) "
            + "VALUES (@id, @e, @tipo, @cod, @nom, @des, @cat, @mar, @uni, @man, @costo, @estado, @sus, @rev, @suc, @creado, @version, @motivo)",
            urgente, ct,
            ("@id", id), ("@e", sobre.EmpresaId), ("@tipo", Obligatorio(c, "tipo")), ("@cod", Obligatorio(c, "codigo")), ("@nom", Obligatorio(c, "nombre")), ("@des", Texto(c, "descripcion")),
            ("@cat", categoria), ("@mar", marca), ("@uni", unidad), ("@man", c.GetProperty("manejaExistencias").GetBoolean()), ("@costo", DecimalONulo(c, "costoReferencia")),
            ("@estado", Obligatorio(c, "estado")), ("@sus", sustituto), ("@rev", revision), ("@suc", altaSucursal), ("@creado", creado), ("@version", c.GetProperty("version").GetInt32()));

        foreach (var codigo in codigos)
        {
            await InsertarMarcandoRepetidoAsync(
                "INSERT INTO cat_codigo (id, empresa_id, concepto_id, valor, tipo, creado_en, revision_motivo) VALUES (@id, @e, @c, @v, @t, @creado, @motivo)",
                urgente, ct, ("@id", codigo.Id), ("@e", sobre.EmpresaId), ("@c", id), ("@v", codigo.Valor), ("@t", codigo.Tipo), ("@creado", creado));
        }

        foreach (var impuesto in impuestos)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO cat_concepto_impuesto (id, empresa_id, concepto_id, impuesto_id, creado_en) VALUES (@id, @e, @c, @i, @creado)",
                ct, ("@id", impuesto.Id), ("@e", sobre.EmpresaId), ("@c", id), ("@i", impuesto.Impuesto), ("@creado", creado));
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>
    /// El alta con <c>filas</c> (IT-832): el concepto, sus códigos y sus impuestos tal como los dejó el origen, con <c>creado_por</c> y la auditoría. Las marcas de revisión se
    /// revisan en la fila, no solo en el cuerpo; <c>revision_motivo</c> sigue siendo solo del central.
    /// </summary>
    private async Task<ResultadoDeAplicacion> ConceptoConFilasAsync(SobreDeEvento sobre, JsonElement filas, Guid id, bool urgente, CancellationToken ct)
    {
        var tabla = TablasDeCatalogoReplicadas.Concepto;
        var concepto = filas.GetProperty(tabla.Nombre).EnumerateArray().Single(f => f.GetProperty("id").GetGuid() == id);
        var revision = Texto(concepto, "revision_estado");
        var altaSucursal = Opcional(concepto, "alta_sucursal_id");
        if (revision is not (null or PorRevisar) || (altaSucursal is { } a && a != sobre.SucursalId))
        {
            return ResultadoDeAplicacion.Error($"La marca de revisión de {sobre.Tipo} no la puede poner la sucursal.");
        }

        foreach (var propiedad in filas.EnumerateObject())
        {
            if (propiedad.Name is not ("cat_concepto" or "cat_codigo" or "cat_concepto_impuesto"))
            {
                return ResultadoDeAplicacion.Error($"{sobre.Tipo} trae filas de una tabla que CAT no aplica: {propiedad.Name}.");
            }
        }

        var codigos = Hijas(filas, TablasDeCatalogoReplicadas.Codigo);
        var impuestos = Hijas(filas, TablasDeCatalogoReplicadas.ConceptoImpuesto);
        if (codigos.Concat(impuestos).Any(f => Id(f, "concepto_id") != id))
        {
            return ResultadoDeAplicacion.Error($"Una fila de {sobre.Tipo} no es del concepto del evento.");
        }

        var referencias = new List<(string Tabla, string Tipo, Guid? Id, bool DebeExistir)>
        {
            ("cat_unidad_medida", "cat.unidad", Id(concepto, "unidad_medida_id"), true),
            ("cat_categoria", "cat.categoria", Opcional(concepto, "categoria_id"), true),
            ("cat_marca", "cat.marca", Opcional(concepto, "marca_id"), true),
            ("cat_concepto", "cat.concepto", Opcional(concepto, "sustituto_id"), true),
        };
        referencias.AddRange(impuestos.Select(i => ("cat_impuesto", "cat.impuesto", (Guid?)Id(i, "impuesto_id"), true)));
        referencias.AddRange(codigos.Select(x => ("cat_codigo", "cat.codigo", (Guid?)Id(x, "id"), false)));
        referencias.AddRange(impuestos.Select(i => ("cat_concepto_impuesto", "cat.concepto_impuesto", (Guid?)Id(i, "id"), false)));
        if (await RequiereAsync(sobre, referencias, ct) is { } sinReferencia)
        {
            return sinReferencia;
        }

        try
        {
            await InsertarMarcandoRepetidoAsync(Insertar(tabla, true), urgente, ct, Parametros(tabla, concepto, sobre.EmpresaId));
            foreach (var codigo in codigos)
            {
                await InsertarMarcandoRepetidoAsync(
                    Insertar(TablasDeCatalogoReplicadas.Codigo, true), urgente, ct, Parametros(TablasDeCatalogoReplicadas.Codigo, codigo, sobre.EmpresaId));
            }

            foreach (var impuesto in impuestos)
            {
                _ = await sql.EjecutarAsync(Insertar(TablasDeCatalogoReplicadas.ConceptoImpuesto, false), ct, Parametros(TablasDeCatalogoReplicadas.ConceptoImpuesto, impuesto, sobre.EmpresaId));
            }
        }
        catch (DbException ex) when (ex.SqlState == "23000" && ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal))
        {
            // Quien creó el alta todavía no está en el central: el evento espera. SYN revierte lo escrito.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("core.usuario", Opcional(concepto, "creado_por") ?? id));
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    private static List<JsonElement> Hijas(JsonElement filas, TablasDeCatalogoReplicadas.Tabla tabla) =>
        filas.TryGetProperty(tabla.Nombre, out var lista) ? [.. lista.EnumerateArray()] : [];

    private static string Insertar(TablasDeCatalogoReplicadas.Tabla tabla, bool conMotivo) =>
        $"INSERT INTO {tabla.Nombre} (empresa_id, {string.Join(", ", tabla.Columnas.Select(c => c.Nombre))}{(conMotivo ? ", revision_motivo" : string.Empty)}) "
        + $"VALUES (@e, {string.Join(", ", tabla.Columnas.Select((_, i) => $"@c{i}"))}{(conMotivo ? ", @motivo" : string.Empty)})";

    private static (string, object?)[] Parametros(TablasDeCatalogoReplicadas.Tabla tabla, JsonElement fila, Guid empresa) =>
        [("@e", empresa), .. tabla.Columnas.Select((c, i) => ($"@c{i}", TablasDeCatalogoReplicadas.Valor(c, fila)))];

    /// <summary>Inserta sin marca; si choca una llave y es un alta «por revisar», inserta la misma fila marcada. Cualquier otro choque sube como error.</summary>
    private async Task InsertarMarcandoRepetidoAsync(string sentencia, bool urgente, CancellationToken ct, params (string, object?)[] parametros)
    {
        try
        {
            _ = await sql.EjecutarAsync(sentencia, ct, [.. parametros, ("@motivo", null)]);
        }
        catch (Exception ex) when (urgente && RespuestasApi.EsLlaveRepetida(ex))
        {
            _ = await sql.EjecutarAsync(sentencia, ct, [.. parametros, ("@motivo", "codigo_repetido")]);
        }
    }

    private async Task<ResultadoDeAplicacion> PrecioAsync(SobreDeEvento sobre, JsonElement p, Guid id, CancellationToken ct)
    {
        if (CopiaDeFilasDeCatalogo.Trae(p, TablasDeCatalogoReplicadas.Precio, id, out var filas))
        {
            return await CopiaDeFilasDeCatalogo.AplicarAsync(sql, sobre, TablasDeCatalogoReplicadas.Precio, "cat.precio", p, filas, ct);
        }

        var concepto = Id(p, "conceptoId");
        var lista = Id(p, "listaPrecioId");
        var importe = p.GetProperty("importe").GetDecimal();
        var desde = p.GetProperty("vigenteDesde").GetDateTimeOffset();
        var hasta = FechaONula(p, "vigenteHasta");
        var estado = Obligatorio(p, "estado");
        var version = p.GetProperty("version").GetInt32();
        var canceladoEn = FechaONula(p, "canceladoEn");
        var canceladoPor = Opcional(p, "canceladoPor");
        var motivoCancelacion = Texto(p, "motivoCancelacion");

        if (await RequiereAsync(sobre, [("cat_concepto", "cat.concepto", concepto, true), ("cat_lista_precio", "cat.lista_precio", lista, true)], ct) is { } sinReferencia)
        {
            return sinReferencia;
        }

        var actual = await sql.ListarAsync(
            "SELECT empresa_id, concepto_id, lista_precio_id, version FROM cat_precio WHERE id = @id FOR UPDATE",
            l => (Empresa: l.GetGuid(0), Concepto: l.GetGuid(1), Lista: l.GetGuid(2), Version: l.GetInt32(3)), ct, ("@id", id));
        try
        {
            if (actual.Count > 0)
            {
                if (actual[0].Empresa != sobre.EmpresaId)
                {
                    return Ajena("cat.precio", id);
                }

                if (actual[0].Concepto != concepto || actual[0].Lista != lista)
                {
                    return ResultadoDeAplicacion.Error("El precio ya existe con otro concepto o lista.");
                }

                if (actual[0].Version < version)
                {
                    _ = await sql.EjecutarAsync(
                        "UPDATE cat_precio SET vigente_hasta = @hasta, estado = @estado, cancelado_en = @cen, cancelado_por = @cpor, motivo_cancelacion = @cmot, actualizado_en = @ahora, "
                        + "version = @version WHERE id = @id AND empresa_id = @e",
                        ct, ("@hasta", hasta), ("@estado", estado), ("@cen", canceladoEn), ("@cpor", canceladoPor), ("@cmot", motivoCancelacion), ("@ahora", reloj.Ahora),
                        ("@version", version), ("@id", id), ("@e", sobre.EmpresaId));
                }

                return ResultadoDeAplicacion.Aplicado;
            }

            // Como en la sucursal: el nuevo cierra la vigencia del anterior de la misma lista (el evento solo trae la fila nueva).
            if (estado == "activo")
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE cat_precio SET vigente_hasta = @desde, actualizado_en = @ahora, version = version + 1 WHERE empresa_id = @e AND concepto_id = @c AND lista_precio_id = @l "
                    + "AND estado = 'activo' AND vigente_desde < @desde AND (vigente_hasta IS NULL OR vigente_hasta > @desde)",
                    ct, ("@desde", desde), ("@ahora", reloj.Ahora), ("@e", sobre.EmpresaId), ("@c", concepto), ("@l", lista));
            }

            _ = await sql.EjecutarAsync(
                "INSERT INTO cat_precio (id, empresa_id, concepto_id, lista_precio_id, importe, vigente_desde, vigente_hasta, estado, motivo, cancelado_en, cancelado_por, motivo_cancelacion, creado_en, version) "
                + "VALUES (@id, @e, @c, @l, @importe, @desde, @hasta, @estado, @motivo, @cen, @cpor, @cmot, @creado, @version)",
                ct, ("@id", id), ("@e", sobre.EmpresaId), ("@c", concepto), ("@l", lista), ("@importe", importe), ("@desde", desde), ("@hasta", hasta), ("@estado", estado),
                ("@motivo", Texto(p, "motivo")), ("@cen", canceladoEn), ("@cpor", canceladoPor), ("@cmot", motivoCancelacion),
                ("@creado", p.GetProperty("creadoEn").GetDateTimeOffset()), ("@version", version));
        }
        catch (DbException ex) when (ex.SqlState == "23000" && ex.Message.Contains("foreign key constraint fails", StringComparison.Ordinal))
        {
            // Quien canceló todavía no está en el central: el evento espera. SYN revierte lo escrito.
            return ResultadoDeAplicacion.Falta(new ReferenciaDeEvento("core.usuario", canceladoPor ?? id));
        }
        catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
        {
            // Otra vigencia abierta o con el mismo inicio: no se pisa; lo revisa una persona.
            return ResultadoDeAplicacion.Error("La vigencia del precio choca con otra que ya está en el central.");
        }

        return ResultadoDeAplicacion.Aplicado;
    }

    /// <summary>La empresa de la fila, o nulo si no existe. Los nombres de tabla son literales de este archivo.</summary>
    private async Task<Guid?> DuenoAsync(string tabla, Guid id, CancellationToken ct)
    {
        var filas = await sql.ListarAsync($"SELECT empresa_id FROM {tabla} WHERE id = @id", l => l.GetGuid(0), ct, ("@id", id));
        return filas.Count > 0 ? filas[0] : null;
    }

    /// <summary>Primero lo ajeno (aunque además falte algo) y después lo que falta; nulo si todo está.</summary>
    private async Task<ResultadoDeAplicacion?> RequiereAsync(SobreDeEvento sobre, IReadOnlyList<(string Tabla, string Tipo, Guid? Id, bool DebeExistir)> referencias, CancellationToken ct)
    {
        ResultadoDeAplicacion? falta = null;
        foreach (var (tabla, tipo, id, debeExistir) in referencias)
        {
            if (id is not { } valor)
            {
                continue;
            }

            var dueno = await DuenoAsync(tabla, valor, ct);
            if (dueno is { } empresa && empresa != sobre.EmpresaId)
            {
                return Ajena(tipo, valor);
            }

            if (dueno is null && debeExistir)
            {
                falta ??= ResultadoDeAplicacion.Falta(new ReferenciaDeEvento(tipo, valor));
            }
        }

        return falta;
    }

    private static ResultadoDeAplicacion Ajena(string tipo, Guid id) => ResultadoDeAplicacion.OtraEmpresa(new ReferenciaDeEvento(tipo, id));

    private static Guid Id(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetGuid();

    private static Guid? Opcional(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetGuid() : null;

    private static string? Texto(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetString() : null;

    private static string Obligatorio(JsonElement e, string propiedad) => e.GetProperty(propiedad).GetString() ?? throw new FormatException(propiedad);

    private static decimal? DecimalONulo(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetDecimal() : null;

    private static DateTimeOffset? FechaONula(JsonElement e, string propiedad) => e.TryGetProperty(propiedad, out var v) && v.ValueKind != JsonValueKind.Null ? v.GetDateTimeOffset() : null;

    private static JsonElement.ArrayEnumerator Filas(JsonElement e, string propiedad) => e.GetProperty(propiedad).EnumerateArray();
}
