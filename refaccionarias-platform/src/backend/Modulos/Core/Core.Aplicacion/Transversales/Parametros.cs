using System.Globalization;
using System.Text.Json;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

public sealed record ValorDeParametroDto(string Nivel, Guid NivelId, object? Valor, int Version);

public sealed record ParametroDto(
    string Codigo,
    string Modulo,
    string Descripcion,
    string Tipo,
    IReadOnlyList<string>? Opciones,
    decimal? Minimo,
    decimal? Maximo,
    IReadOnlyList<string> NivelesPermitidos,
    string? Referencia,
    object? ValorPorOmision,
    object? ValorEfectivo,
    string NivelEfectivo,
    IReadOnlyList<ValorDeParametroDto> Valores);

public sealed record CuerpoDeParametro(string? Nivel, JsonElement Valor, int? Version);

/// <summary>
/// Parámetros por niveles (BR-CORE-013, CP-CORE-54). Un parámetro definido en la sucursal prevalece sobre el de la empresa, y este sobre el
/// de la organización, solo si el parámetro admite excepción en ese nivel; si ninguno define valor, rige el de omisión. El nivel se aplica
/// siempre sobre la organización, la empresa o la sucursal de la sesión: nunca sobre un identificador que envíe el cliente.
/// </summary>
public sealed class ServicioDeParametros(
    IConexionOperacion operacion, ComandosSql sql, IContextoOperacion contexto, IReloj reloj, IGeneradorIdentificador identificadores, IBitacora bitacora,
    ExtensionesDeModulos extensiones, IServiceProvider servicios, IPermisosDeAdministracion administracion)
    : IParametros
{
    private static readonly string[] Niveles = ["sucursal", "empresa", "organizacion"];

    private sealed record Definicion(
        Guid Id, string Codigo, string Modulo, string Descripcion, string Tipo, string? Opciones, decimal? Minimo, decimal? Maximo, string NivelesPermitidos, string Omision, string? Referencia);

    private sealed record Valor(Guid Id, Guid ParametroId, string Nivel, Guid NivelId, string Texto, int Version);

    private sealed record Ubicacion(Guid OrganizacionId, Guid EmpresaId, Guid SucursalId)
    {
        public Guid IdDe(string nivel) => nivel switch { "sucursal" => SucursalId, "empresa" => EmpresaId, _ => OrganizacionId };
    }

    private const string ColumnasDefinicion = "id, codigo, modulo, descripcion, tipo, CAST(opciones AS CHAR), minimo, maximo, niveles_permitidos, valor_por_omision, referencia";

    private static Definicion MapaDefinicion(System.Data.Common.DbDataReader l) => new(
        l.GetGuid(0), l.GetString(1), l.GetString(2), l.GetString(3), l.GetString(4), ComandosSql.TextoONulo(l, 5),
        l.IsDBNull(6) ? null : l.GetDecimal(6), l.IsDBNull(7) ? null : l.GetDecimal(7), l.GetString(8), l.GetString(9), ComandosSql.TextoONulo(l, 10));

    private static Valor MapaValor(System.Data.Common.DbDataReader l) => new(l.GetGuid(0), l.GetGuid(1), l.GetString(2), l.GetGuid(3), l.GetString(4), l.GetInt32(5));

    private static Ubicacion DeLaSesion(SesionActual s) => new(s.OrganizacionId, s.EmpresaId, s.SucursalId);

    public Task<Resultado<ParametroResuelto>> ObtenerAsync(string codigo, CancellationToken cancelacion) =>
        ObtenerAsync(codigo, DeLaSesion(contexto.SesionRequerida), cancelacion);

    public async Task<Resultado<ParametroResuelto>> ObtenerAsync(string codigo, Guid sucursalId, CancellationToken cancelacion)
    {
        var filas = await sql.ListarAsync(
            "SELECT e.organizacion_id, s.empresa_id FROM core_sucursal s JOIN core_empresa e ON e.id = s.empresa_id WHERE s.id = @s",
            l => new Ubicacion(l.GetGuid(0), l.GetGuid(1), sucursalId),
            cancelacion,
            ("@s", sucursalId));
        return filas.Count == 0
            ? Resultado.Fallo<ParametroResuelto>(ErroresCore.NoExiste("Sucursal"))
            : await ObtenerAsync(codigo, filas[0], cancelacion);
    }

    private async Task<Resultado<ParametroResuelto>> ObtenerAsync(string codigo, Ubicacion ubicacion, CancellationToken cancelacion)
    {
        var definiciones = await sql.ListarAsync($"SELECT {ColumnasDefinicion} FROM core_parametro_definicion WHERE codigo = @c", MapaDefinicion, cancelacion, ("@c", codigo));
        if (definiciones.Count == 0)
        {
            return Resultado.Fallo<ParametroResuelto>(ErroresCore.NoExiste("Parámetro"));
        }

        var valores = await CargarValoresAsync([definiciones[0].Id], ubicacion, cancelacion);
        var (texto, nivel) = Efectivo(definiciones[0], valores);
        return Resultado.Correcto(new ParametroResuelto(codigo, texto, nivel));
    }

    public async Task<PaginaDeDatos<ParametroDto>> ListarAsync(string? modulo, ParametrosDePagina pagina, CancellationToken cancelacion)
    {
        var filtro = string.IsNullOrWhiteSpace(modulo) ? null : modulo;
        var total = (int)await sql.ContarAsync("SELECT COUNT(*) FROM core_parametro_definicion WHERE (@m IS NULL OR modulo = @m)", cancelacion, ("@m", filtro));
        var definiciones = await sql.ListarAsync(
            $"SELECT {ColumnasDefinicion} FROM core_parametro_definicion WHERE (@m IS NULL OR modulo = @m) ORDER BY codigo LIMIT @n OFFSET @o",
            MapaDefinicion,
            cancelacion,
            ("@m", filtro), ("@n", pagina.Tamano), ("@o", pagina.Saltar));
        var ubicacion = DeLaSesion(contexto.SesionRequerida);
        var valores = await CargarValoresAsync([.. definiciones.Select(d => d.Id)], ubicacion, cancelacion);
        return new PaginaDeDatos<ParametroDto>([.. definiciones.Select(d => Dto(d, valores, ubicacion))], pagina.Pagina, pagina.Tamano, total);
    }

    public Task<Resultado<ParametroDto>> EditarAsync(string codigo, CuerpoDeParametro cuerpo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(cuerpo);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var definiciones = await sql.ListarAsync(
                    $"SELECT {ColumnasDefinicion} FROM core_parametro_definicion WHERE codigo = @c", MapaDefinicion, ct, ("@c", codigo));
                if (definiciones.Count == 0)
                {
                    return Resultado.Fallo<ParametroDto>(ErroresCore.NoExiste("Parámetro"));
                }

                var definicion = definiciones[0];
                var nivel = cuerpo.Nivel?.Trim();
                if (nivel is not ("organizacion" or "empresa" or "sucursal") || cuerpo.Valor.ValueKind == JsonValueKind.Undefined)
                {
                    return Resultado.Fallo<ParametroDto>(ErroresCore.DatosInvalidos(
                        [new DetalleError(nivel is "organizacion" or "empresa" or "sucursal" ? "valor" : "nivel", "Es obligatorio y debe ser válido.")]));
                }

                if (!definicion.NivelesPermitidos.Split(',').Contains(nivel))
                {
                    return Resultado.Fallo<ParametroDto>(ErroresTransversales.ParametroNivelNoPermitido(codigo, nivel));
                }

                // D-20 (CP-CORE-60): el valor de la organización lo cambia o lo quita solo quien tiene el permiso con alcance de organización.
                if (nivel == "organizacion" && !await PuedeEditarLaOrganizacionAsync(ct))
                {
                    return Resultado.Fallo<ParametroDto>(ErroresDeCanal.PermisoDenegado());
                }

                string? nuevoTexto = null;
                if (cuerpo.Valor.ValueKind != JsonValueKind.Null)
                {
                    var convertido = Convertir(definicion, cuerpo.Valor);
                    if (!convertido.EsCorrecto)
                    {
                        return Resultado.Fallo<ParametroDto>(convertido.Error!);
                    }

                    nuevoTexto = convertido.Valor;
                    if (!string.IsNullOrEmpty(definicion.Referencia))
                    {
                        var falla = await ComprobarReferenciaAsync(definicion, nuevoTexto, nivel, contexto.SesionRequerida, ct);
                        if (falla is not null)
                        {
                            return Resultado.Fallo<ParametroDto>(falla);
                        }
                    }
                }

                var sesion = contexto.SesionRequerida;
                var ubicacion = DeLaSesion(sesion);
                var nivelId = ubicacion.IdDe(nivel);
                var existentes = await sql.ListarAsync(
                    "SELECT id, parametro_id, nivel, nivel_id, valor, version FROM core_parametro_valor WHERE parametro_id = @p AND nivel = @n AND nivel_id = @i FOR UPDATE",
                    MapaValor, ct, ("@p", definicion.Id), ("@n", nivel), ("@i", nivelId));
                var existente = existentes.Count > 0 ? existentes[0] : null;
                if (existente is not null && cuerpo.Version != existente.Version)
                {
                    return Resultado.Fallo<ParametroDto>(ErroresCore.VersionObsoleta("Parámetro"));
                }

                if (existente is null && nuevoTexto is not null && cuerpo.Version is not null)
                {
                    return Resultado.Fallo<ParametroDto>(ErroresCore.VersionObsoleta("Parámetro"));
                }

                var dispositivo = sesion.DispositivoId == Guid.Empty ? (Guid?)null : sesion.DispositivoId;
                try
                {
                    if (existente is null && nuevoTexto is not null)
                    {
                        var id = identificadores.Nuevo();
                        _ = await sql.EjecutarAsync(
                            "INSERT INTO core_parametro_valor (id, parametro_id, nivel, nivel_id, valor, creado_en, creado_por, dispositivo_id, version) VALUES (@id, @p, @n, @i, @v, @ahora, @u, @d, 1)",
                            ct, ("@id", id), ("@p", definicion.Id), ("@n", nivel), ("@i", nivelId), ("@v", nuevoTexto), ("@ahora", reloj.Ahora), ("@u", sesion.UsuarioId), ("@d", dispositivo));
                        await Registrar(id, "alta", null, nuevoTexto, codigo, nivel, ct);
                    }
                    else if (existente is not null && nuevoTexto is null)
                    {
                        _ = await sql.EjecutarAsync("DELETE FROM core_parametro_valor WHERE id = @id", ct, ("@id", existente.Id));
                        await Registrar(existente.Id, "quitar", existente.Texto, null, codigo, nivel, ct);
                    }
                    else if (existente is not null && nuevoTexto != existente.Texto)
                    {
                        _ = await sql.EjecutarAsync(
                            "UPDATE core_parametro_valor SET valor = @v, version = version + 1, actualizado_en = @ahora, actualizado_por = @u WHERE id = @id",
                            ct, ("@v", nuevoTexto), ("@ahora", reloj.Ahora), ("@u", sesion.UsuarioId), ("@id", existente.Id));
                        await Registrar(existente.Id, "cambio", existente.Texto, nuevoTexto, codigo, nivel, ct);
                    }
                }
                catch (MySqlException ex) when (ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
                {
                    return Resultado.Fallo<ParametroDto>(ErroresCore.VersionObsoleta("Parámetro"));
                }

                var valores = await CargarValoresAsync([definicion.Id], ubicacion, ct);
                return Resultado.Correcto(Dto(definicion, valores, ubicacion));
            },
            cancelacion);
    }

    /// <summary>
    /// <c>core.parametro.editar</c> concedido por una asignación de alcance de organización (DEC-204): las de empresa y de sucursal no cuentan, porque ese valor rige
    /// también para las empresas sin valor propio.
    /// </summary>
    private async Task<bool> PuedeEditarLaOrganizacionAsync(CancellationToken ct)
    {
        var sesion = contexto.SesionRequerida;
        // Se pide aquí y no en el constructor: leer parámetros no monta el contexto de datos (sin base configurada no se puede, L21).
        var asignaciones = (IRepositorioAsignaciones)servicios.GetService(typeof(IRepositorioAsignaciones))!;
        var deOrganizacion = (await asignaciones.EvaluablesDelUsuarioAsync(sesion.UsuarioId, ct)).Where(a => a.Tipo == TipoDeAlcance.Organizacion);
        return EvaluadorDePermisos.Evaluar(new UbicacionEvaluable(sesion.SucursalId, sesion.EmpresaId, sesion.OrganizacionId), deOrganizacion, administracion.ExigeAlcanceDeEmpresa)
            .Tiene(PermisosDeCore.ParametroEditar);
    }

    /// <summary>La referencia debe ser un identificador que el módulo dueño reconoce como activo y de la empresa (y sucursal) de la sesión.</summary>
    private async Task<ErrorRegla?> ComprobarReferenciaAsync(Definicion d, string texto, string nivel, SesionActual sesion, CancellationToken ct)
    {
        if (!Guid.TryParse(texto, out var id) || id == Guid.Empty)
        {
            return ErroresTransversales.ParametroReferenciaInvalida(d.Codigo);
        }

        var validador = extensiones.Referencia(d.Referencia!);
        if (validador is null)
        {
            return ErroresTransversales.ParametroReferenciaInvalida(d.Codigo, $"No se puede comprobar el valor de '{d.Codigo}': el módulo que lo administra no está disponible.");
        }

        return await validador.ExisteActivoAsync(sesion.EmpresaId, nivel == "sucursal" ? sesion.SucursalId : Guid.Empty, id, ct) ? null : ErroresTransversales.ParametroReferenciaInvalida(d.Codigo);
    }

    /// <summary>Lo que la pantalla ofrece para un parámetro que apunta a un registro: nombres, nunca identificadores sueltos.</summary>
    public async Task<Resultado<IReadOnlyList<OpcionDeReferencia>>> OpcionesDeReferenciaAsync(string codigo, string? nivel, CancellationToken cancelacion)
    {
        var definiciones = await sql.ListarAsync($"SELECT {ColumnasDefinicion} FROM core_parametro_definicion WHERE codigo = @c", MapaDefinicion, cancelacion, ("@c", codigo));
        if (definiciones.Count == 0)
        {
            return Resultado.Fallo<IReadOnlyList<OpcionDeReferencia>>(ErroresCore.NoExiste("Parámetro"));
        }

        if (string.IsNullOrEmpty(definiciones[0].Referencia) || extensiones.Referencia(definiciones[0].Referencia!) is not { } validador)
        {
            return Resultado.Correcto<IReadOnlyList<OpcionDeReferencia>>([]);
        }

        var sesion = contexto.SesionRequerida;
        return Resultado.Correcto(await validador.ListarAsync(sesion.EmpresaId, nivel == "sucursal" ? sesion.SucursalId : Guid.Empty, cancelacion));
    }

    private Task Registrar(Guid id, string accion, string? anterior, string? nuevo, string codigo, string nivel, CancellationToken ct) =>
        bitacora.RegistrarAsync(
            new EntradaDeBitacora(
                "parametro",
                id,
                accion,
                anterior is null ? null : new Dictionary<string, object?> { ["codigo"] = codigo, ["nivel"] = nivel, ["valor"] = anterior },
                nuevo is null ? null : new Dictionary<string, object?> { ["codigo"] = codigo, ["nivel"] = nivel, ["valor"] = nuevo }),
            ct);

    private async Task<IReadOnlyList<Valor>> CargarValoresAsync(IReadOnlyCollection<Guid> parametros, Ubicacion u, CancellationToken ct)
    {
        if (parametros.Count == 0)
        {
            return [];
        }

        // Los identificadores salen de la sesión y de la base, nunca del cliente; se pasan como parámetros.
        var marcas = string.Join(",", parametros.Select((_, i) => "@p" + i.ToString(CultureInfo.InvariantCulture)));
        var args = parametros.Select((p, i) => ("@p" + i.ToString(CultureInfo.InvariantCulture), (object?)p)).ToList();
        args.Add(("@o", u.OrganizacionId));
        args.Add(("@e", u.EmpresaId));
        args.Add(("@s", u.SucursalId));
        return await sql.ListarAsync(
            $"SELECT id, parametro_id, nivel, nivel_id, valor, version FROM core_parametro_valor WHERE parametro_id IN ({marcas}) "
            + "AND ((nivel = 'organizacion' AND nivel_id = @o) OR (nivel = 'empresa' AND nivel_id = @e) OR (nivel = 'sucursal' AND nivel_id = @s))",
            MapaValor,
            ct,
            [.. args]);
    }

    private static (string Texto, string Nivel) Efectivo(Definicion d, IReadOnlyList<Valor> valores)
    {
        var permitidos = d.NivelesPermitidos.Split(',');
        foreach (var nivel in Niveles.Where(permitidos.Contains))
        {
            if (valores.FirstOrDefault(v => v.ParametroId == d.Id && v.Nivel == nivel) is { } v)
            {
                return (v.Texto, nivel);
            }
        }

        return (d.Omision, "omision");
    }

    private static ParametroDto Dto(Definicion d, IReadOnlyList<Valor> valores, Ubicacion u)
    {
        var (texto, nivel) = Efectivo(d, valores);
        return new ParametroDto(
            d.Codigo,
            d.Modulo,
            d.Descripcion,
            d.Tipo,
            d.Opciones is null ? null : JsonSerializer.Deserialize<string[]>(d.Opciones),
            d.Minimo,
            d.Maximo,
            [.. d.NivelesPermitidos.Split(',')],
            d.Referencia,
            Tipado(d.Tipo, d.Omision),
            Tipado(d.Tipo, texto),
            nivel,
            [.. valores.Where(v => v.ParametroId == d.Id && v.NivelId == u.IdDe(v.Nivel)).Select(v => new ValorDeParametroDto(v.Nivel, v.NivelId, Tipado(d.Tipo, v.Texto), v.Version))]);
    }

    /// <summary>Un numérico sin texto no tiene valor (omisión vacía, como <c>fis.ajuste_centavos_maximo</c>): se entrega nulo.</summary>
    private static object? Tipado(string tipo, string texto) => tipo switch
    {
        "entero" or "decimal" when string.IsNullOrWhiteSpace(texto) => null,
        "entero" => long.Parse(texto, CultureInfo.InvariantCulture),
        "decimal" => decimal.Parse(texto, CultureInfo.InvariantCulture),
        "logico" => string.Equals(texto, "true", StringComparison.OrdinalIgnoreCase),
        _ => texto,
    };

    private static Resultado<string> Convertir(Definicion d, JsonElement v)
    {
        var invalido = Resultado.Fallo<string>(ErroresTransversales.ParametroTipoInvalido(d.Codigo, d.Tipo));
        switch (d.Tipo)
        {
            case "entero" or "decimal":
                {
                    decimal numero;
                    if (v.ValueKind != JsonValueKind.Number)
                    {
                        return invalido;
                    }

                    if (d.Tipo == "entero")
                    {
                        if (!v.TryGetInt64(out var entero))
                        {
                            return invalido;
                        }

                        numero = entero;
                    }
                    else if (!v.TryGetDecimal(out numero))
                    {
                        return invalido;
                    }

                    return (d.Minimo is { } min && numero < min) || (d.Maximo is { } max && numero > max)
                        ? Resultado.Fallo<string>(ErroresTransversales.ParametroFueraDeRango(d.Codigo))
                        : Resultado.Correcto(numero.ToString(CultureInfo.InvariantCulture));
                }

            case "logico":
                return v.ValueKind is JsonValueKind.True or JsonValueKind.False ? Resultado.Correcto(v.GetBoolean() ? "true" : "false") : invalido;
            case "lista":
                {
                    var opciones = d.Opciones is null ? [] : JsonSerializer.Deserialize<string[]>(d.Opciones)!;
                    return v.ValueKind == JsonValueKind.String && opciones.Contains(v.GetString())
                        ? Resultado.Correcto(v.GetString()!)
                        : v.ValueKind == JsonValueKind.String ? Resultado.Fallo<string>(ErroresTransversales.ParametroFueraDeRango(d.Codigo)) : invalido;
                }

            default:
                return v.ValueKind == JsonValueKind.String && v.GetString()!.Length <= 400 ? Resultado.Correcto(v.GetString()!) : invalido;
        }
    }
}
