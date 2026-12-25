using System.Globalization;
using System.Text.Json;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Sincronizacion.Dominio;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>
/// Respuesta del alta de PC y de «otro código» (IT-693; contrato igual a IT-697): el código en claro va SOLO aquí, una vez, con <c>no-store</c>. No se
/// guarda en ninguna tabla, bitácora ni registro: a la orden y a la sucursal solo viaja su SHA-256.
/// </summary>
public sealed record AltaDePcDto(Guid DispositivoId, string Codigo, DateTimeOffset VenceEn, OrdenEmitidaDto Orden);

/// <summary>
/// Alta de PC desde el portal y «otro código» (IT-693; enmienda de PCs, Alta y fila C; SPEC-SYN-001 §5 y §7, SPEC-SYN-002 §10, SPEC-SYN-003 §6 y §8.3).
/// El central genera el <c>dispositivoId</c> y el código (<see cref="CodigoActivacion.GenerarTexto"/>, CSPRNG) y emite <c>altaPc</c>
/// <c>{ dispositivoId, nombre, tipo, resumen (hex SHA-256), venceEn }</c> con vigencia de 15 minutos: la orden y el código vencen a la vez. La sucursal
/// tiene la última palabra (licencia, nombre, tipo). Lee solo tablas de SYN; la bitácora <c>orden</c>/<c>emitir</c> la escribe <see cref="EmitirOrden"/>
/// sin el cuerpo.
/// </summary>
public sealed class AltaDePcDelPortal(
    IConexionOperacion operacion, EmitirOrden emitir, NombresDePc nombres, IReloj reloj, IGeneradorIdentificador identificadores)
{
    /// <summary>
    /// <c>POST /sucursales/{id}/pcs</c>. Idempotencia sin guardar la respuesta (syn/0026): la clave se apunta primero, en la misma transacción; si ya
    /// existía, 409 <c>syn.pc.alta_repetida</c> con el <c>dispositivoId</c> y sin código. Si el alta se rechaza, la clave no queda.
    /// </summary>
    public Task<Resultado<AltaDePcDto>> AltaAsync(SesionDelPortal sesion, Guid sucursalId, Guid clave, string? nombre, string? tipo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var dispositivoId = identificadores.Nuevo();
        var ahora = reloj.Ahora;

        // La forma del nombre y del tipo la dice el dominio de la PC (la misma regla que en la sucursal).
        var forma = Dispositivo.Registrar(dispositivoId, sesion.EmpresaId, sucursalId, nombre, tipo, ahora, OrigenDelCambio.Servidor);
        if (!forma.EsCorrecto)
        {
            return Task.FromResult(Resultado.Fallo<AltaDePcDto>(forma.Error!));
        }

        if (clave == Guid.Empty)
        {
            return Task.FromResult(Resultado.Fallo<AltaDePcDto>(ClaveNoValida()));
        }

        var pc = forma.Valor;
        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);

                // INSERT IGNORE espera a una alta en curso con la misma clave (READ COMMITTED) y, si se confirmó, no inserta: una sola gana.
                var apuntada = await sql.EjecutarAsync(
                    "INSERT IGNORE INTO syn_alta_de_pc_clave (id, organizacion_id, usuario_id, clave, empresa_id, sucursal_id, dispositivo_id, creado_en) "
                    + "VALUES (@id, @o, @u, @k, @e, @s, @d, @ahora)",
                    ct, ("@id", identificadores.Nuevo()), ("@o", sesion.OrganizacionId), ("@u", sesion.UsuarioId), ("@k", clave), ("@e", sesion.EmpresaId),
                    ("@s", sucursalId), ("@d", dispositivoId), ("@ahora", ahora));
                if (apuntada == 0)
                {
                    var previa = await sql.ListarAsync(
                        "SELECT dispositivo_id FROM syn_alta_de_pc_clave WHERE organizacion_id = @o AND usuario_id = @u AND clave = @k",
                        l => l.GetGuid(0), ct, ("@o", sesion.OrganizacionId), ("@u", sesion.UsuarioId), ("@k", clave));
                    return Resultado.Fallo<AltaDePcDto>(previa.Count == 1 ? ErroresSincronizacion.AltaRepetida(previa[0]) : ErroresSincronizacion.NoExiste("Sucursal"));
                }

                if (await sql.ContarAsync("SELECT COUNT(*) FROM syn_tipo_dispositivo WHERE codigo = @t", ct, ("@t", pc.Tipo)) == 0)
                {
                    return Resultado.Fallo<AltaDePcDto>(ErroresSincronizacion.TipoNoValido());
                }

                if (await nombres.EnUsoAsync(sesion.EmpresaId, sucursalId, pc.Nombre, null, ct))
                {
                    return Resultado.Fallo<AltaDePcDto>(ErroresSincronizacion.NombreRepetido());
                }

                return await EmitirAsync(sql, sesion, sucursalId, dispositivoId, pc.Nombre, pc.Tipo, ct);
            },
            cancelacion);
    }

    /// <summary>
    /// <c>POST /pcs/{id}/codigo</c>: PC <c>pendiente</c> en la copia o «por crear» (su <c>altaPc</c> pendiente y vigente en <c>syn_orden</c>). Cancela
    /// las <c>altaPc</c> de esa PC aún no entregadas (bitácora <c>cancelar</c>) y emite otra con resumen nuevo. Una ya entregada la resuelve la sucursal:
    /// al ejecutar la nueva anula los códigos vigentes. IT-852: también <c>activa</c> y <c>revocada</c> (esta, con su nombre libre); <c>suspendida</c>: 409 <c>syn.dispositivo.transicion_invalida</c>.
    /// </summary>
    public Task<Resultado<AltaDePcDto>> OtroCodigoAsync(SesionDelPortal sesion, Guid sucursalId, Guid pcId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var ahora = reloj.Ahora;
                var copias = await sql.ListarAsync(
                    "SELECT nombre, tipo, estado FROM syn_dispositivo WHERE id = @d AND empresa_id = @e AND sucursal_id = @s FOR UPDATE",
                    l => (Nombre: l.GetString(0), Tipo: l.GetString(1), Estado: l.GetString(2)), ct, ("@d", pcId), ("@e", sesion.EmpresaId), ("@s", sucursalId));
                var deLaPc = ("@d", (object?)pcId.ToString("D", CultureInfo.InvariantCulture));
                var altas = await sql.ListarAsync(
                    "SELECT id, CAST(cuerpo AS CHAR), entregada_en IS NOT NULL FROM syn_orden WHERE empresa_id = @e AND organizacion_id = @o AND sucursal_id = @s "
                    + "AND tipo = 'altaPc' AND estado = 'pendiente' AND vence_en > @ahora AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = @d "
                    + "ORDER BY creado_en DESC, id DESC FOR UPDATE",
                    l => (Id: l.GetGuid(0), Cuerpo: l.GetString(1), Entregada: l.GetInt64(2) == 1), ct,
                    ("@e", sesion.EmpresaId), ("@o", sesion.OrganizacionId), ("@s", sucursalId), ("@ahora", ahora), deLaPc);

                string nombre;
                string tipo;
                if (copias.Count == 1)
                {
                    var enCopia = copias[0];
                    // IT-852 (DEC-314 decisión 2): también una PC activa o revocada se autoriza de nuevo (nombre y tipo de la copia); solo la suspendida se rechaza.
                    if (enCopia.Estado is not ("pendiente" or "activa" or "revocada"))
                    {
                        return Resultado.Fallo<AltaDePcDto>(ErroresSincronizacion.TransicionInvalida("generar otro código para", enCopia.Estado));
                    }

                    // La revocada deja libre su nombre: si otra PC lo tomó, 422 (la sucursal vuelve a comprobar y tiene la última palabra).
                    if (enCopia.Estado == "revocada" && await nombres.EnUsoAsync(sesion.EmpresaId, sucursalId, enCopia.Nombre, pcId, ct))
                    {
                        return Resultado.Fallo<AltaDePcDto>(ErroresSincronizacion.NombreRepetido());
                    }

                    (nombre, tipo) = (enCopia.Nombre, enCopia.Tipo);
                }
                else if (altas.Count > 0)
                {
                    var cuerpo = JsonElement.Parse(altas[0].Cuerpo);
                    (nombre, tipo) = (cuerpo.GetProperty("nombre").GetString()!, cuerpo.GetProperty("tipo").GetString()!);
                }
                else
                {
                    return Resultado.Fallo<AltaDePcDto>(ErroresSincronizacion.NoExiste("PC"));
                }

                foreach (var anterior in altas.Where(a => !a.Entregada))
                {
                    await CancelarOrden.CancelarAsync(sql, operacion, sesion, sucursalId, anterior.Id, TiposDeOrden.AltaPc, ahora, ct);
                }

                return await EmitirAsync(sql, sesion, sucursalId, pcId, nombre, tipo, ct);
            },
            cancelacion);
    }

    /// <summary>La sucursal de una PC «por crear» (con <c>altaPc</c> pendiente y vigente), buscada solo entre las sucursales dadas; fuera de ellas, nulo.</summary>
    public async Task<Guid?> SucursalDePcPorCrearAsync(IReadOnlyCollection<(Guid EmpresaId, Guid SucursalId)> sucursales, Guid pcId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sucursales);
        var sql = new ComandosSql(operacion);
        foreach (var (empresaId, sucursalId) in sucursales.Distinct())
        {
            if (await sql.ContarAsync(
                    "SELECT COUNT(*) FROM syn_orden WHERE empresa_id = @e AND sucursal_id = @s AND tipo = 'altaPc' AND estado = 'pendiente' AND vence_en > @ahora "
                    + "AND JSON_UNQUOTE(JSON_EXTRACT(cuerpo, '$.dispositivoId')) = @d",
                    cancelacion, ("@e", empresaId), ("@s", sucursalId), ("@ahora", reloj.Ahora), ("@d", pcId.ToString("D", CultureInfo.InvariantCulture))) > 0)
            {
                return sucursalId;
            }
        }

        return null;
    }

    /// <summary>La clave de idempotencia falta o no es un UUID (D2): 422 <c>syn.datos_invalidos</c>.</summary>
    public static ErrorRegla ClaveNoValida() =>
        ErroresSincronizacion.DatosInvalidos([new DetalleError("Idempotency-Key", "El alta de PC exige una clave de idempotencia UUID (SPEC-SYN-003 §6).")]);

    /// <summary>
    /// Genera el código, emite <c>altaPc</c> con 15 minutos y deja en el cuerpo el <c>venceEn</c> exacto de la orden (orden y código vencen a la vez).
    /// El código sale solo en el resultado.
    /// </summary>
    private async Task<Resultado<AltaDePcDto>> EmitirAsync(
        ComandosSql sql, SesionDelPortal sesion, Guid sucursalId, Guid dispositivoId, string nombre, string tipo, CancellationToken ct)
    {
        var codigo = CodigoActivacion.GenerarTexto();
        var resumen = Convert.ToHexStringLower(CodigoActivacion.Resumir(codigo));
        var emitida = await emitir.EjecutarAsync(sesion, sucursalId, TiposDeOrden.AltaPc, new { dispositivoId, nombre, tipo, resumen }, CodigoActivacion.Vigencia, ct);
        if (!emitida.EsCorrecto)
        {
            return Resultado.Fallo<AltaDePcDto>(emitida.Error!);
        }

        var orden = emitida.Valor;
        _ = await sql.EjecutarAsync(
            "UPDATE syn_orden SET cuerpo = JSON_SET(cuerpo, '$.venceEn', @v) WHERE id = @id AND empresa_id = @e AND sucursal_id = @s",
            ct, ("@v", JsonSerializer.Serialize(orden.VenceEn).Trim('"')), ("@id", orden.Id), ("@e", sesion.EmpresaId), ("@s", sucursalId));
        return Resultado.Correcto(new AltaDePcDto(dispositivoId, codigo, orden.VenceEn, orden));
    }
}
