using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Terceros.Contratos;
using Plataforma.Terceros.Dominio;

namespace Plataforma.Terceros.Aplicacion;

/// <summary>
/// <see cref="IRolesDeTercero"/> (SPEC-CRM-002 §5, §6.1; BR-TER-001, BR-CRM-001; T-05). Corre en la transacción ambiente de quien llama y con su sesión.
/// Las altas se serializan por empresa bloqueando la ficha «público en general»: la segunda lee con bloqueo, ve la primera ya confirmada y devuelve el duplicado.
/// </summary>
public sealed class RolesDeTerceroEnProceso(
    IConexionOperacion operacion,
    ComandosSql sql,
    RegistroDeCambios registro,
    IContextoOperacion contexto,
    IReloj reloj,
    IGeneradorIdentificador identificadores,
    PublicoEnGeneral publico) : IRolesDeTercero
{
    private static readonly string[] RolesAdmitidos = ["cliente", "prospecto"];
    private readonly LectorDeTerceros _lector = new(sql);

    public Task<Resultado<ResultadoDeProspecto>> RegistrarProspectoAsync(Guid empresaId, DatosMinimosDeProspecto datos, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(datos);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var sesion = contexto.SesionRequerida;
                if (empresaId != sesion.EmpresaId)
                {
                    return Resultado.Fallo<ResultadoDeProspecto>(ErroresTerceros.NoExiste("Empresa"));
                }

                var errores = new List<DetalleError>();
                var nombre = Validacion.Texto("nombre", datos.Nombre, 200, errores);
                var telefono = Validacion.TextoOpcional("telefono", datos.Telefono, 30, errores);
                var correo = Validacion.TextoOpcional("correo", datos.Correo, 200, errores);
                if (telefono is null && correo is null && errores.All(e => e.Campo is not ("telefono" or "correo")))
                {
                    errores.Add(new DetalleError("telefono", "Indique un teléfono o un correo."));
                }

                var clave = SoloDigitos(telefono ?? string.Empty);
                if (telefono is not null && clave.Length == 0)
                {
                    errores.Add(new DetalleError("telefono", "Debe llevar al menos un dígito."));
                }

                if (errores.Count > 0)
                {
                    return Resultado.Fallo<ResultadoDeProspecto>(ErroresTerceros.DatosInvalidos(errores));
                }

                if (clave.Length > 0)
                {
                    // Un solo alta por empresa a la vez; después, lectura con bloqueo: ve lo ya confirmado por quien nos precedió.
                    var ficha = await publico.AsegurarAsync(empresaId, ct);
                    _ = await sql.ContarAsync("SELECT COUNT(*) FROM ter_tercero WHERE id = @i AND empresa_id = @e FOR UPDATE", ct, ("@i", ficha), ("@e", empresaId));
                    var existente = await sql.ListarAsync(
                        "SELECT t.id FROM ter_tercero t JOIN ter_contacto c ON c.tercero_id = t.id AND c.empresa_id = t.empresa_id AND c.activo = 1 "
                        + "WHERE t.empresa_id = @e AND (c.telefono_clave = @t OR c.telefono_alterno_clave = @t) ORDER BY t.creado_en, t.id LIMIT 1 FOR SHARE",
                        l => l.GetGuid(0), ct, ("@e", empresaId), ("@t", clave));
                    if (existente.Count > 0)
                    {
                        return Resultado.Correcto(new ResultadoDeProspecto(existente[0], true));
                    }
                }

                var id = identificadores.Nuevo();
                var origen = Utiles.Origen(sesion, reloj.Ahora);
                _ = await sql.EjecutarAsync(
                    "INSERT INTO ter_tercero (id, empresa_id, tipo_persona, nombre, estado, incompleto, nombre_busqueda, "
                    + Utiles.ColumnasDeCreacion + ") VALUES (@id, @e, 'fisica', @n, 'activo', 1, @nb, " + Utiles.ValoresDeCreacion + ")",
                    ct, origen.Con(("@id", id), ("@e", empresaId), ("@n", nombre), ("@nb", TextoDeBusqueda.Normalizar(nombre))));
                await InsertarRolAsync(empresaId, id, "prospecto", origen, ct);
                _ = await sql.EjecutarAsync(
                    $"INSERT INTO ter_contacto (id, empresa_id, tercero_id, nombre, telefono, correo, es_principal, activo, {Utiles.ColumnasDeCreacion}) VALUES (@c, @e, @id, @n, @t, @co, 1, 1, {Utiles.ValoresDeCreacion})",
                    ct, origen.Con(("@c", identificadores.Nuevo()), ("@e", empresaId), ("@id", id), ("@n", nombre), ("@t", telefono), ("@co", correo)));
                var creado = (await _lector.UnoAsync(empresaId, id, ct))!;
                await registro.BitacoraAsync("ter_tercero", id, "alta", null, AdministrarTerceros.Foto(creado), ct);
                await registro.EventoAsync(sesion, EventosDeTerceros.TerceroCreado, await FotoDeRegistro.TerceroAsync(sql, empresaId, id, null, ct), ct);
                return Resultado.Correcto(new ResultadoDeProspecto(id, false));
            },
            cancelacion);
    }

    public Task<Resultado<IReadOnlyList<string>>> AgregarRolAsync(Guid empresaId, Guid terceroId, string? rol, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var sesion = contexto.SesionRequerida;
                if (empresaId != sesion.EmpresaId
                    || await sql.ContarAsync("SELECT COUNT(*) FROM ter_tercero WHERE id = @i AND empresa_id = @e FOR UPDATE", ct, ("@i", terceroId), ("@e", empresaId)) == 0)
                {
                    return Resultado.Fallo<IReadOnlyList<string>>(ErroresTerceros.NoExiste("Tercero"));
                }

                if (rol is null || !RolesAdmitidos.Contains(rol))
                {
                    return Resultado.Fallo<IReadOnlyList<string>>(ErroresTerceros.RolNoValido("Debe ser «cliente» o «prospecto»."));
                }

                var actual = (await _lector.UnoAsync(empresaId, terceroId, ct))!;
                if (actual.Roles.Contains(rol))
                {
                    return Resultado.Correcto<IReadOnlyList<string>>([.. actual.Roles]);
                }

                if (actual.EsPublicoGeneral)
                {
                    return Resultado.Fallo<IReadOnlyList<string>>(ErroresTerceros.RolNoValido("El público en general solo admite el rol «cliente»."));
                }

                var origen = Utiles.Origen(sesion, reloj.Ahora);
                await InsertarRolAsync(empresaId, terceroId, rol, origen, ct);
                _ = await sql.EjecutarAsync(
                    $"UPDATE ter_tercero SET {Utiles.AsignacionDeCambio} WHERE id = @id AND empresa_id = @e", ct, origen.Con(("@id", terceroId), ("@e", empresaId)));
                var cambiado = (await _lector.UnoAsync(empresaId, terceroId, ct))!;
                var (antes, despues) = RegistroDeCambios.Diferencia(AdministrarTerceros.Foto(actual), AdministrarTerceros.Foto(cambiado));
                despues["rol"] = rol;
                await registro.BitacoraAsync("ter_tercero", terceroId, "rol_alta", antes, despues, ct);
                await registro.EventoAsync(sesion, EventosDeTerceros.TerceroActualizado, await FotoDeRegistro.TerceroAsync(sql, empresaId, terceroId, actual.Version, ct), ct);
                return Resultado.Correcto<IReadOnlyList<string>>([.. cambiado.Roles]);
            },
            cancelacion);

    public async Task<IReadOnlyList<string>?> RolesAsync(Guid empresaId, Guid terceroId, CancellationToken cancelacion) =>
        empresaId == contexto.SesionRequerida.EmpresaId && await _lector.UnoAsync(empresaId, terceroId, cancelacion) is { } t ? [.. t.Roles] : null;

    private static string SoloDigitos(string texto) => new([.. texto.Where(char.IsAsciiDigit)]);

    private async Task InsertarRolAsync(Guid empresaId, Guid terceroId, string rol, (string, object?)[] origen, CancellationToken ct) =>
        _ = await sql.EjecutarAsync(
            $"INSERT INTO ter_tercero_rol (id, empresa_id, tercero_id, rol, desde, {Utiles.ColumnasDeCreacion}) VALUES (@r, @e, @t, @rol, @ahora, {Utiles.ValoresDeCreacion})",
            ct, origen.Con(("@r", identificadores.Nuevo()), ("@e", empresaId), ("@t", terceroId), ("@rol", rol)));
}
