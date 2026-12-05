using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Terceros.Dominio;

namespace Plataforma.Terceros.Aplicacion;

/// <summary>
/// Escribe el plan dentro de la transacción de quien llama (SPEC-TER-001 §14.8): cada tercero creado o cambiado deja bitácora con los valores
/// anteriores y nuevos y publica un solo evento, con la forma de las operaciones en pantalla. La fila sin cambio no toca nada.
/// </summary>
public sealed class AplicadorDeImportacion(ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores)
{
    /// <returns>Nulo si se aplicó todo; si otra operación tomó antes una llave única, la fila que chocó (la transacción se debe revertir).</returns>
    internal async Task<ErrorDeFila?> AplicarAsync(SesionActual sesion, string nombreArchivo, PlanDeImportacion plan, Func<int, Task>? avance, CancellationToken ct)
    {
        var hechas = 0;
        var paso = Math.Max(plan.Filas.Count / 100, 1);
        var motivo = "Importación: " + nombreArchivo;
        foreach (var fila in plan.Filas)
        {
            if (avance is not null && hechas > 0 && hechas % paso == 0)
            {
                await avance(Math.Min(hechas * 100 / plan.Filas.Count, 99));
            }

            hechas++;
            if (fila.SinCambio)
            {
                continue;
            }

            try
            {
                await AplicarFilaAsync(sesion, fila, motivo, ct);
            }
            catch (Exception ex) when (RespuestasApi.EsLlaveRepetida(ex))
            {
                return ex.ToString().Contains("identificador_fiscal", StringComparison.Ordinal)
                    ? new ErrorDeFila(fila.Fila, "identificador_fiscal", ErroresTerceros.CodigoIdentificadorRepetido, "El identificador fiscal es de otra ficha.")
                    : new ErrorDeFila(fila.Fila, "clave_externa", ErroresTerceros.CodigoImportacionAmbigua, "Otra operación tomó la clave mientras se aplicaba: simule otra vez.");
            }
        }

        return null;
    }

    private async Task AplicarFilaAsync(SesionActual sesion, PlanDeFila fila, string motivo, CancellationToken ct)
    {
        var ahora = reloj.Ahora;
        var origen = Utiles.Origen(sesion, ahora);
        var id = fila.TerceroId ?? identificadores.Nuevo();
        (string, object?)[] ficha =
        [
            ("@id", id), ("@e", sesion.EmpresaId), ("@tp", fila.TipoPersona), ("@n", fila.Nombre), ("@nc", fila.NombreComercial), ("@if", fila.Identificador),
            ("@ifc", fila.ClaveDeIdentificador), ("@cl", fila.ClasificacionId), ("@inc", fila.Incompleto), ("@nb", TextoDeBusqueda.Normalizar(fila.Nombre)), ("@ce", fila.ClaveExterna),
        ];
        if (fila.Nuevo)
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, nombre_comercial, identificador_fiscal, identificador_fiscal_clave, clave_externa, clasificacion_id, estado, incompleto, nombre_busqueda, "
                + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, @tp, @n, @nc, @if, @ifc, @ce, @cl, 'activo', @inc, @nb, " + Utiles.ValoresDeCreacion + ")",
                ct, origen.Con(ficha));
        }
        else
        {
            // La llave del identificador solo se recalcula si el identificador cambia.
            _ = await sql.EjecutarAsync(
                "UPDATE ter_tercero SET tipo_persona = @tp, nombre = @n, nombre_comercial = @nc, identificador_fiscal_clave = IF(@cambia, @ifc, identificador_fiscal_clave), identificador_fiscal = @if, "
                + "clave_externa = @ce, clasificacion_id = @cl, incompleto = @inc, nombre_busqueda = @nb, " + Utiles.AsignacionDeCambio + " WHERE id = @id AND empresa_id = @e",
                ct, origen.Con(ficha).Con(("@cambia", fila.Identificador != fila.Actual!.IdentificadorFiscal)));
        }

        foreach (var rol in fila.RolesNuevos)
        {
            _ = await sql.EjecutarAsync(
                $"INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, {Utiles.ColumnasDeCreacion}) VALUES (@r, @e, @t, @rol, @ahora, {Utiles.ValoresDeCreacion})",
                ct, origen.Con(("@r", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@t", id), ("@rol", rol)));
        }

        if (fila.Contacto is { } contacto)
        {
            await ContactoAsync(sesion, id, contacto.Antes, contacto.Despues, origen, ct);
        }

        if (fila.Direccion is { } direccion)
        {
            await DireccionAsync(sesion, id, direccion.Antes, direccion.Despues, origen, ct);
        }

        if (fila.Cliente is not null || fila.Proveedor is not null)
        {
            await CondicionesAsync(sesion, id, fila, motivo, origen, ct);
        }

        var despues = AdministrarTerceros.Foto((await new LectorDeTerceros(sql).UnoAsync(sesion.EmpresaId, id, ct))!);
        if (fila.Nuevo)
        {
            despues["motivo"] = motivo;
            await registro.BitacoraAsync("ter_tercero", id, "alta", null, despues, ct);
        }
        else
        {
            var (antes, nuevos) = RegistroDeCambios.Diferencia(AdministrarTerceros.Foto(fila.Actual!), despues);
            if (nuevos.Count > 0)
            {
                nuevos["motivo"] = motivo;
                await registro.BitacoraAsync("ter_tercero", id, "cambio", antes, nuevos, ct);
            }
        }

        await registro.EventoAsync(
            sesion, fila.Nuevo ? EventosDeTerceros.TerceroCreado : EventosDeTerceros.TerceroActualizado,
            await FotoDeRegistro.TerceroAsync(sql, sesion.EmpresaId, id, fila.Actual?.Version, ct), ct);
    }

    private async Task ContactoAsync(SesionActual sesion, Guid terceroId, ContactoDto? antes, ContactoDto c, (string, object?)[] origen, CancellationToken ct)
    {
        var id = antes?.Id ?? identificadores.Nuevo();
        (string, object?)[] p = [("@c", id), ("@e", sesion.EmpresaId), ("@t", terceroId), ("@n", c.Nombre), ("@pu", c.Puesto), ("@te", c.Telefono), ("@ta", c.TelefonoAlterno), ("@co", c.Correo)];
        // El consentimiento de un contacto nuevo queda en falso y el de uno existente no se toca (IMP-P6).
        _ = await sql.EjecutarAsync(
            antes is null
                ? "INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, puesto, telefono, telefono_alterno, correo, es_principal, activo, " + Utiles.ColumnasDeCreacion
                    + ") VALUES (@c, @e, @t, @n, @pu, @te, @ta, @co, 1, 1, " + Utiles.ValoresDeCreacion + ")"
                : "UPDATE ter_contacto SET nombre = @n, puesto = @pu, telefono = @te, telefono_alterno = @ta, correo = @co, " + Utiles.AsignacionDeCambio
                    + " WHERE id = @c AND empresa_id = @e AND tercero_id = @t",
            ct, origen.Con(p));
        var despues = AdministrarContactosYDirecciones.FotoContacto(c with { Id = id }, terceroId);
        if (antes is null)
        {
            await registro.BitacoraAsync("ter_contacto", id, "alta", null, despues, ct);
        }
        else
        {
            var (a, d) = RegistroDeCambios.Diferencia(AdministrarContactosYDirecciones.FotoContacto(antes, terceroId), despues);
            await registro.BitacoraAsync("ter_contacto", id, "cambio", a, d, ct);
        }
    }

    private async Task DireccionAsync(SesionActual sesion, Guid terceroId, DireccionDto? antes, DireccionDto n, (string, object?)[] origen, CancellationToken ct)
    {
        var id = antes?.Id ?? identificadores.Nuevo();
        (string, object?)[] p =
        [
            ("@d", id), ("@e", sesion.EmpresaId), ("@t", terceroId), ("@tipo", n.Tipo), ("@ca", n.Calle), ("@ne", n.NumeroExterior), ("@ni", n.NumeroInterior), ("@co", n.Colonia),
            ("@mu", n.Municipio), ("@es", n.Estado), ("@cp", n.CodigoPostal), ("@pa", n.Pais), ("@re", n.Referencias),
        ];
        _ = await sql.EjecutarAsync(
            antes is null
                ? "INSERT INTO ter_direccion (id, empresa_id, tercero_id, tipo, calle, numero_exterior, numero_interior, colonia, municipio, estado, codigo_postal, pais, referencias, activo, " + Utiles.ColumnasDeCreacion
                    + ") VALUES (@d, @e, @t, @tipo, @ca, @ne, @ni, @co, @mu, @es, @cp, @pa, @re, 1, " + Utiles.ValoresDeCreacion + ")"
                : "UPDATE ter_direccion SET calle = @ca, numero_exterior = @ne, numero_interior = @ni, colonia = @co, municipio = @mu, estado = @es, codigo_postal = @cp, pais = @pa, referencias = @re, "
                    + Utiles.AsignacionDeCambio + " WHERE id = @d AND empresa_id = @e AND tercero_id = @t",
            ct, origen.Con(p));
        var despues = AdministrarContactosYDirecciones.FotoDireccion(n with { Id = id }, terceroId);
        if (antes is null)
        {
            await registro.BitacoraAsync("ter_direccion", id, "alta", null, despues, ct);
        }
        else
        {
            var (a, d) = RegistroDeCambios.Diferencia(AdministrarContactosYDirecciones.FotoDireccion(antes, terceroId), despues);
            await registro.BitacoraAsync("ter_direccion", id, "cambio", a, d, ct);
        }
    }

    private async Task CondicionesAsync(SesionActual sesion, Guid terceroId, PlanDeFila fila, string motivo, (string, object?)[] origen, CancellationToken ct)
    {
        if (fila.Cliente is { } cliente)
        {
            var c = cliente.Despues;
            (string, object?)[] p =
            [
                ("@e", sesion.EmpresaId), ("@t", terceroId), ("@l", c.ListaPrecioId), ("@dp", c.DescuentoPorcentaje), ("@dd", c.DescuentoDesde), ("@dh", c.DescuentoHasta),
                ("@dt", c.DescuentoTope), ("@v", c.VendedorId),
            ];
            _ = await sql.EjecutarAsync(
                cliente.Antes.Version == 0
                    ? "INSERT INTO ter_condicion_cliente (id, empresa_id, tercero_id, lista_precio_id, descuento_porcentaje, descuento_desde, descuento_hasta, descuento_tope, vendedor_id, " + Utiles.ColumnasDeCreacion
                        + ") VALUES (@id, @e, @t, @l, @dp, @dd, @dh, @dt, @v, " + Utiles.ValoresDeCreacion + ")"
                    : "UPDATE ter_condicion_cliente SET lista_precio_id = @l, descuento_porcentaje = @dp, descuento_desde = @dd, descuento_hasta = @dh, descuento_tope = @dt, vendedor_id = @v, "
                        + Utiles.AsignacionDeCambio + " WHERE tercero_id = @t AND empresa_id = @e",
                ct, origen.Con(p).Con(("@id", identificadores.Nuevo())));
        }

        if (fila.Proveedor is { } proveedor)
        {
            var c = proveedor.Despues;
            (string, object?)[] p = [("@e", sesion.EmpresaId), ("@t", terceroId), ("@cp", c.CondicionesPago), ("@pl", c.PlazoEntregaDias), ("@mo", c.MonedaId)];
            _ = await sql.EjecutarAsync(
                proveedor.Antes.Version == 0
                    ? "INSERT INTO ter_condicion_proveedor (id, empresa_id, tercero_id, condiciones_pago, plazo_entrega_dias, moneda_id, " + Utiles.ColumnasDeCreacion
                        + ") VALUES (@id, @e, @t, @cp, @pl, @mo, " + Utiles.ValoresDeCreacion + ")"
                    : "UPDATE ter_condicion_proveedor SET condiciones_pago = @cp, plazo_entrega_dias = @pl, moneda_id = @mo, " + Utiles.AsignacionDeCambio
                        + " WHERE tercero_id = @t AND empresa_id = @e",
                ct, origen.Con(p).Con(("@id", identificadores.Nuevo())));
        }

        var (antes, despues) = RegistroDeCambios.Diferencia(
            AdministrarCondiciones.Foto(new CondicionesDto(fila.Cliente?.Antes, fila.Proveedor?.Antes)),
            AdministrarCondiciones.Foto(new CondicionesDto(fila.Cliente?.Despues, fila.Proveedor?.Despues)));
        despues["motivo"] = motivo;
        await registro.BitacoraAsync("ter_tercero", terceroId, "condiciones", antes, despues, ct);
    }
}
