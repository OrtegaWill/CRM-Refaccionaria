using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Dominio;

namespace Plataforma.Terceros.Aplicacion;

/// <summary>Condiciones de cliente (FR-TER-006). <c>Version</c> en cero significa que aún no se guardan; el tope es un porcentaje (DEC-116 punto 11).</summary>
public sealed record CondicionDeClienteDto(
    Guid? ListaPrecioId, decimal? DescuentoPorcentaje, DateTimeOffset? DescuentoDesde, DateTimeOffset? DescuentoHasta, decimal? DescuentoTope, Guid? VendedorId, int Version, bool ExigeUnidad = false);

public sealed record CondicionDeProveedorDto(string? CondicionesPago, int? PlazoEntregaDias, Guid? MonedaId, int Version);

public sealed record CondicionesDto(CondicionDeClienteDto? Cliente, CondicionDeProveedorDto? Proveedor);

public sealed record PeticionDeCondicionesDeCliente(
    Guid? ListaPrecioId, decimal? DescuentoPorcentaje, DateTimeOffset? DescuentoDesde, DateTimeOffset? DescuentoHasta, decimal? DescuentoTope, Guid? VendedorId, int? Version, bool? ExigeUnidad = null);

public sealed record PeticionDeCondicionesDeProveedor(string? CondicionesPago, int? PlazoEntregaDias, Guid? MonedaId, int? Version);

/// <summary>
/// Cuerpo del <c>PUT</c>: reemplaza el bloque que se envía. <c>Motivo</c> es obligatorio y queda en la bitácora. Excepción: <c>cliente.exigeUnidad</c> ausente (o nulo)
/// conserva la marca guardada, para que una pantalla que no lo envía no la apague al editar un descuento (SPEC-VEN-004; IT-598 D2).
/// </summary>
public sealed record PeticionDeCondiciones(PeticionDeCondicionesDeCliente? Cliente, PeticionDeCondicionesDeProveedor? Proveedor, string? Motivo);

/// <summary>
/// Condiciones comerciales de un tercero (SPEC-TER-001 §5.1; FR-TER-006, 007), solo con <c>ter.tercero.condiciones</c>. El descuento es un dato: que
/// gane el mayor y que no se sumen lo decide VEN (regla dura 7). La lista de precios se valida con el contrato de CAT; sin CAT no se acepta ninguna.
/// </summary>
public sealed class AdministrarCondiciones(
    IConexionOperacion operacion,
    ComandosSql sql,
    RegistroDeCambios registro,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    IUsuarios usuarios,
    IMonedasPorClave monedas,
    IServiceProvider proveedor)
{
    public async Task<Resultado<CondicionesDto>> ObtenerAsync(SesionActual sesion, Guid terceroId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var roles = await RolesAsync(sesion.EmpresaId, terceroId, cancelacion);
        if (roles is null)
        {
            return Resultado.Fallo<CondicionesDto>(ErroresTerceros.NoExiste("Tercero"));
        }

        return Resultado.Correcto(await LeerAsync(sesion.EmpresaId, terceroId, roles, cancelacion));
    }

    public Task<Resultado<CondicionesDto>> ReemplazarAsync(SesionActual sesion, Guid terceroId, PeticionDeCondiciones datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                if (string.IsNullOrWhiteSpace(datos.Motivo))
                {
                    return Resultado.Fallo<CondicionesDto>(ErroresTerceros.MotivoRequerido());
                }

                if (datos.Cliente is null && datos.Proveedor is null)
                {
                    return Resultado.Fallo<CondicionesDto>(ErroresTerceros.DatoInvalido("cliente", "Envíe al menos un bloque: «cliente» o «proveedor»."));
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM ter_tercero WHERE id = @i AND empresa_id = @e FOR UPDATE", ct, ("@i", terceroId), ("@e", sesion.EmpresaId)) == 0)
                {
                    return Resultado.Fallo<CondicionesDto>(ErroresTerceros.NoExiste("Tercero"));
                }

                var roles = (await RolesAsync(sesion.EmpresaId, terceroId, ct))!;
                var antes = await LeerAsync(sesion.EmpresaId, terceroId, roles, ct);
                var motivo = string.IsNullOrWhiteSpace(datos.Motivo) ? null : datos.Motivo.Trim();
                var ahora = reloj.Ahora;
                if (datos.Cliente is { } cliente)
                {
                    if (!roles.Contains("cliente"))
                    {
                        return Resultado.Fallo<CondicionesDto>(ErroresTerceros.CondicionRolNoAsignado("cliente"));
                    }

                    if (await ValidarClienteAsync(sesion, cliente, ct) is { } error)
                    {
                        return Resultado.Fallo<CondicionesDto>(error);
                    }

                    if ((cliente.Version ?? 0) != antes.Cliente!.Version)
                    {
                        return Resultado.Fallo<CondicionesDto>(ErroresTerceros.VersionObsoleta("Condiciones de cliente"));
                    }

                    var origen = Utiles.Origen(sesion, ahora);
                    var exigeUnidad = cliente.ExigeUnidad ?? antes.Cliente.ExigeUnidad;
                    var valores = new (string, object?)[]
                    {
                        ("@l", cliente.ListaPrecioId), ("@dp", cliente.DescuentoPorcentaje), ("@dd", cliente.DescuentoDesde), ("@dh", cliente.DescuentoHasta), ("@dt", cliente.DescuentoTope), ("@v", cliente.VendedorId),
                        ("@xu", exigeUnidad),
                    };
                    if (antes.Cliente.Version == 0)
                    {
                        _ = await sql.EjecutarAsync(
                            "INSERT INTO ter_condicion_cliente (id, empresa_id, tercero_id, lista_precio_id, descuento_porcentaje, descuento_desde, descuento_hasta, descuento_tope, vendedor_id, exige_unidad, "
                            + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @t, @l, @dp, @dd, @dh, @dt, @v, @xu, " + Utiles.ValoresDeCreacion + ")",
                            ct, origen.Con(("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@t", terceroId)).Con(valores));
                    }
                    else
                    {
                        _ = await sql.EjecutarAsync(
                            "UPDATE ter_condicion_cliente SET lista_precio_id = @l, descuento_porcentaje = @dp, descuento_desde = @dd, descuento_hasta = @dh, descuento_tope = @dt, vendedor_id = @v, exige_unidad = @xu, "
                            + Utiles.AsignacionDeCambio + " WHERE tercero_id = @t AND empresa_id = @e",
                            ct, origen.Con(("@t", terceroId), ("@e", sesion.EmpresaId)).Con(valores));
                    }
                }

                if (datos.Proveedor is { } proveedorDatos)
                {
                    if (!roles.Contains("proveedor"))
                    {
                        return Resultado.Fallo<CondicionesDto>(ErroresTerceros.CondicionRolNoAsignado("proveedor"));
                    }

                    var errores = new List<DetalleError>();
                    var pago = Validacion.TextoOpcional("proveedor.condicionesPago", proveedorDatos.CondicionesPago, 500, errores);
                    if (proveedorDatos.PlazoEntregaDias is < 0)
                    {
                        errores.Add(new DetalleError("proveedor.plazoEntregaDias", "No puede ser negativo."));
                    }

                    if (errores.Count > 0)
                    {
                        return Resultado.Fallo<CondicionesDto>(ErroresTerceros.DatosInvalidos(errores));
                    }

                    // La llave foránea no distingue empresa ni estado: la moneda la valida CORE (BR-CORE-001).
                    if (proveedorDatos.MonedaId is { } moneda && !await monedas.ExisteActivaAsync(sesion.EmpresaId, moneda, ct))
                    {
                        return Resultado.Fallo<CondicionesDto>(ErroresTerceros.CondicionMoneda());
                    }

                    if ((proveedorDatos.Version ?? 0) != antes.Proveedor!.Version)
                    {
                        return Resultado.Fallo<CondicionesDto>(ErroresTerceros.VersionObsoleta("Condiciones de proveedor"));
                    }

                    var origen = Utiles.Origen(sesion, ahora);
                    if (antes.Proveedor.Version == 0)
                    {
                        _ = await sql.EjecutarAsync(
                            "INSERT INTO ter_condicion_proveedor (id, empresa_id, tercero_id, condiciones_pago, plazo_entrega_dias, moneda_id, " + Utiles.ColumnasDeCreacion
                            + ") VALUES (@id, @e, @t, @cp, @pl, @mo, " + Utiles.ValoresDeCreacion + ")",
                            ct, origen.Con(("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@t", terceroId), ("@cp", pago), ("@pl", proveedorDatos.PlazoEntregaDias), ("@mo", proveedorDatos.MonedaId)));
                    }
                    else
                    {
                        _ = await sql.EjecutarAsync(
                            "UPDATE ter_condicion_proveedor SET condiciones_pago = @cp, plazo_entrega_dias = @pl, moneda_id = @mo, " + Utiles.AsignacionDeCambio + " WHERE tercero_id = @t AND empresa_id = @e",
                            ct, origen.Con(("@t", terceroId), ("@e", sesion.EmpresaId), ("@cp", pago), ("@pl", proveedorDatos.PlazoEntregaDias), ("@mo", proveedorDatos.MonedaId)));
                    }
                }

                var despues = await LeerAsync(sesion.EmpresaId, terceroId, roles, ct);
                var (a, d) = RegistroDeCambios.Diferencia(Foto(antes), Foto(despues));
                if (motivo is not null)
                {
                    d["motivo"] = motivo;
                }

                await registro.BitacoraAsync("ter_tercero", terceroId, "condiciones", a, d, ct);
                await AdministrarTerceros.AvisarCambioAsync(sql, registro, sesion, terceroId, ahora, ct);
                return Resultado.Correcto(despues);
            },
            cancelacion);
    }

    private async Task<ErrorRegla?> ValidarClienteAsync(SesionActual sesion, PeticionDeCondicionesDeCliente c, CancellationToken ct)
    {
        if (c.DescuentoPorcentaje is { } p && (p < 0m || p > 100m || System.Math.Round(p, 4) != p))
        {
            return ErroresTerceros.CondicionPorcentaje();
        }

        if (c.DescuentoTope is { } t && (t <= 0m || t > 100m || System.Math.Round(t, 4) != t))
        {
            return ErroresTerceros.CondicionTope();
        }

        if ((c.DescuentoDesde is not null || c.DescuentoHasta is not null) && c.DescuentoPorcentaje is null)
        {
            return ErroresTerceros.CondicionVigencia();
        }

        if (c.DescuentoDesde is { } desde && c.DescuentoHasta is { } hasta && hasta < desde)
        {
            return ErroresTerceros.CondicionVigencia();
        }

        if (c.ListaPrecioId is { } lista)
        {
            var listas = (IListasPrecio?)proveedor.GetService(typeof(IListasPrecio));
            if (listas is null || !await listas.ExisteActivaAsync(sesion.EmpresaId, lista, ct))
            {
                return ErroresTerceros.CondicionLista();
            }
        }

        if (c.VendedorId is { } vendedor && !await usuarios.ExisteActivoEnEmpresaAsync(sesion.EmpresaId, vendedor, ct))
        {
            return ErroresTerceros.CondicionVendedor();
        }

        return null;
    }

    private async Task<List<string>?> RolesAsync(Guid empresaId, Guid terceroId, CancellationToken ct)
    {
        if (await sql.ContarAsync("SELECT COUNT(*) FROM ter_tercero WHERE id = @i AND empresa_id = @e", ct, ("@i", terceroId), ("@e", empresaId)) == 0)
        {
            return null;
        }

        return [.. await sql.ListarAsync("SELECT rol FROM ter_tercero_rol WHERE tercero_id = @t AND empresa_id = @e", l => l.GetString(0), ct, ("@t", terceroId), ("@e", empresaId))];
    }

    private async Task<CondicionesDto> LeerAsync(Guid empresaId, Guid terceroId, List<string> roles, CancellationToken ct)
    {
        CondicionDeClienteDto? cliente = null;
        if (roles.Contains("cliente"))
        {
            cliente = await sql.PrimeroAsync(
                "SELECT lista_precio_id, descuento_porcentaje, descuento_desde, descuento_hasta, descuento_tope, vendedor_id, version, exige_unidad FROM ter_condicion_cliente WHERE tercero_id = @t AND empresa_id = @e",
                l => new CondicionDeClienteDto(
                    Lectura.GuidONulo(l, 0), Lectura.DecimalONulo(l, 1), ComandosSql.FechaONula(l, 2), ComandosSql.FechaONula(l, 3), Lectura.DecimalONulo(l, 4), Lectura.GuidONulo(l, 5), l.GetInt32(6), l.GetBoolean(7)),
                ct, ("@t", terceroId), ("@e", empresaId)) ?? new CondicionDeClienteDto(null, null, null, null, null, null, 0);
        }

        CondicionDeProveedorDto? proveedorDto = null;
        if (roles.Contains("proveedor"))
        {
            proveedorDto = await sql.PrimeroAsync(
                "SELECT condiciones_pago, plazo_entrega_dias, moneda_id, version FROM ter_condicion_proveedor WHERE tercero_id = @t AND empresa_id = @e",
                l => new CondicionDeProveedorDto(Lectura.TextoONulo(l, 0), Lectura.EnteroONulo(l, 1), Lectura.GuidONulo(l, 2), l.GetInt32(3)), ct, ("@t", terceroId), ("@e", empresaId))
                ?? new CondicionDeProveedorDto(null, null, null, 0);
        }

        return new CondicionesDto(cliente, proveedorDto);
    }

    internal static Dictionary<string, object?> Foto(CondicionesDto c) => new()
    {
        ["clienteListaPrecioId"] = c.Cliente?.ListaPrecioId,
        ["clienteDescuentoPorcentaje"] = c.Cliente?.DescuentoPorcentaje,
        ["clienteDescuentoDesde"] = c.Cliente?.DescuentoDesde,
        ["clienteDescuentoHasta"] = c.Cliente?.DescuentoHasta,
        ["clienteDescuentoTope"] = c.Cliente?.DescuentoTope,
        ["clienteVendedorId"] = c.Cliente?.VendedorId,
        ["clienteExigeUnidad"] = c.Cliente?.ExigeUnidad,
        ["proveedorCondicionesPago"] = c.Proveedor?.CondicionesPago,
        ["proveedorPlazoEntregaDias"] = c.Proveedor?.PlazoEntregaDias,
        ["proveedorMonedaId"] = c.Proveedor?.MonedaId,
    };
}
