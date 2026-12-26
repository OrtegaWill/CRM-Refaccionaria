using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Portal;

namespace Plataforma.Core.Aplicacion.Portal;

// SPEC-SYN-003 §6 (fila «Mis sesiones y factores»), §8.3 y §8.6; DEC-086 (IT-805). Sin migración: la tabla ya tiene nombre y confirmado_en.

/// <summary>Un factor del usuario de la sesión. Nunca lleva el secreto.</summary>
public sealed record FactorDelPortalDto(Guid Id, string Tipo, string Nombre, DateTimeOffset? ConfirmadoEn, DateTimeOffset? UltimoUsoEn, DateTimeOffset CreadoEn);

/// <summary>Un factor recién creado, sin confirmar: el secreto y el enlace se entregan esta única vez.</summary>
public sealed record FactorAgregado(Guid Id, string Secreto, string Enlace);

/// <summary>
/// Mis factores del portal: listar, agregar (sin confirmar), confirmar con un código de ese factor y quitar. Todo se hace sobre el usuario de la sesión. Antes de
/// contar (tope, último confirmado) se bloquean las filas de factores del usuario, así dos operaciones a la vez no se saltan la regla. Confirmar o quitar uno
/// confirmado cierra las demás sesiones del usuario (§8.2) y deja bitácora (§8.6); el secreto nunca va a la bitácora.
/// </summary>
public sealed class FactoresDelPortal(
    IConexionOperacion operacion, ComandosSql sql, IReloj reloj, IGeneradorIdentificador identificadores, IOptions<OpcionesDelPortal> opciones)
{
    public const int Tope = 5;
    public const int LongitudNombre = 80;
    private const string Columnas = "id, tipo, nombre, confirmado_en, ultimo_uso_en, creado_en";

    public async Task<IReadOnlyList<FactorDelPortalDto>> ListarAsync(SesionDePortal sesion, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return await sql.ListarAsync(
            $"SELECT {Columnas} FROM core_segundo_factor WHERE usuario_id = @u ORDER BY creado_en, id", Leer, cancelacion, ("@u", sesion.UsuarioId));
    }

    public Task<Resultado<FactorAgregado>> AgregarAsync(SesionDePortal sesion, string? nombre, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(async ct =>
        {
            var o = opciones.Value;
            var llave = o.Llave();
            var ahora = Hora.Truncar(reloj.Ahora);
            var limpio = (nombre ?? string.Empty).Trim();
            if (limpio.Length is 0 or > LongitudNombre)
            {
                return Resultado.Fallo<FactorAgregado>(ErroresCore.DatosInvalidos([new DetalleError("nombre", "Obligatorio, 80 caracteres como máximo.")]));
            }

            var existentes = await BloquearAsync(sesion.UsuarioId, ct);
            if (existentes.Any(f => string.Equals(f.Nombre, limpio, StringComparison.OrdinalIgnoreCase)))
            {
                return Resultado.Fallo<FactorAgregado>(ErroresCore.DatosInvalidos([new DetalleError("nombre", "Ya tiene un factor con ese nombre.")]));
            }

            if (existentes.Count >= Tope)
            {
                return Resultado.Fallo<FactorAgregado>(ErroresDelPortal.TopeDeFactores);
            }

            var correo = (string?)await sql.EscalarAsync("SELECT correo FROM core_acceso_portal WHERE usuario_id = @u", ct, ("@u", sesion.UsuarioId));
            if (correo is null)
            {
                return Resultado.Fallo<FactorAgregado>(ErroresCore.NoExiste("Factor"));
            }

            var id = identificadores.Nuevo();
            var secreto = Totp.NuevoSecreto();
            _ = await sql.EjecutarAsync(
                "INSERT INTO core_segundo_factor (id, usuario_id, tipo, secreto_cifrado, nombre, creado_en) VALUES (@id, @u, 'aplicacion', @s, @n, @t)",
                ct, ("@id", id), ("@u", sesion.UsuarioId), ("@s", CifradoDeSecretos.Cifrar(llave, secreto, id.ToByteArray())), ("@n", limpio), ("@t", ahora));
            return Resultado.Correcto(new FactorAgregado(id, Base32.Codificar(secreto), Totp.Enlace(o.Emisor, correo, secreto)));
        }, cancelacion);
    }

    public Task<Resultado<FactorDelPortalDto>> ConfirmarAsync(SesionDePortal sesion, Guid id, string? codigo, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(async ct =>
        {
            var llave = opciones.Value.Llave();
            var ahora = Hora.Truncar(reloj.Ahora);
            var factores = await BloquearAsync(sesion.UsuarioId, ct);
            var factor = factores.FirstOrDefault(f => f.Id == id);
            if (factor is null)
            {
                return Resultado.Fallo<FactorDelPortalDto>(ErroresCore.NoExiste("Factor"));
            }

            if (factor.ConfirmadoEn is not null)
            {
                return Resultado.Fallo<FactorDelPortalDto>(ErroresDelPortal.FactorConfirmado);
            }

            // Solo el secreto de este factor: un código de otro factor del usuario no lo confirma.
            var fila = await sql.PrimeroAsync(
                "SELECT secreto_cifrado, ultimo_paso FROM core_segundo_factor WHERE id = @id AND usuario_id = @u AND secreto_cifrado IS NOT NULL",
                l => new { Cifrado = (byte[])l.GetValue(0), Ultimo = l.IsDBNull(1) ? (long?)null : l.GetInt64(1) }, ct, ("@id", id), ("@u", sesion.UsuarioId));
            if (fila is null)
            {
                return Resultado.Fallo<FactorDelPortalDto>(ErroresDelPortal.Codigo);
            }

            var secreto = CifradoDeSecretos.Descifrar(llave, fila.Cifrado, id.ToByteArray());
            if (Totp.Verificar(secreto, codigo, ahora, fila.Ultimo) is not { } paso)
            {
                return Resultado.Fallo<FactorDelPortalDto>(ErroresDelPortal.Codigo);
            }

            var cambiadas = await sql.EjecutarAsync(
                "UPDATE core_segundo_factor SET confirmado_en = @t, ultimo_paso = @p, ultimo_uso_en = @t, version = version + 1 "
                + "WHERE id = @id AND usuario_id = @u AND confirmado_en IS NULL",
                ct, ("@t", ahora), ("@p", paso), ("@id", id), ("@u", sesion.UsuarioId));
            if (cambiadas != 1)
            {
                return Resultado.Fallo<FactorDelPortalDto>(ErroresDelPortal.FactorConfirmado);
            }

            await CerrarLasDemasAsync(sesion, ahora, ct);
            await EscritorDeBitacora.EscribirAsync(
                operacion, "core_segundo_factor", id, "agregar", null,
                EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["tipo"] = "aplicacion", ["nombre"] = factor.Nombre }), sesion.UsuarioId, null, null, ct, ahora: ahora);
            var actual = await sql.PrimeroAsync($"SELECT {Columnas} FROM core_segundo_factor WHERE id = @id", Leer, ct, ("@id", id));
            return Resultado.Correcto(actual!);
        }, cancelacion);
    }

    public Task<Resultado> QuitarAsync(SesionDePortal sesion, Guid id, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        return operacion.EjecutarAsync(async ct =>
        {
            var ahora = Hora.Truncar(reloj.Ahora);
            var factores = await BloquearAsync(sesion.UsuarioId, ct);
            var factor = factores.FirstOrDefault(f => f.Id == id);
            if (factor is null)
            {
                return Resultado.Fallo(ErroresCore.NoExiste("Factor"));
            }

            var estabaConfirmado = factor.ConfirmadoEn is not null;
            if (estabaConfirmado && factores.Count(f => f.ConfirmadoEn is not null) <= 1)
            {
                return Resultado.Fallo(ErroresDelPortal.UltimoFactor);
            }

            _ = await sql.EjecutarAsync("DELETE FROM core_segundo_factor WHERE id = @id AND usuario_id = @u", ct, ("@id", id), ("@u", sesion.UsuarioId));
            if (estabaConfirmado)
            {
                await CerrarLasDemasAsync(sesion, ahora, ct);
            }

            await EscritorDeBitacora.EscribirAsync(
                operacion, "core_segundo_factor", id, "quitar",
                EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["tipo"] = factor.Tipo, ["nombre"] = factor.Nombre, ["confirmado"] = estabaConfirmado }),
                null, sesion.UsuarioId, null, null, ct, ahora: ahora);
            return Resultado.Correcto();
        }, cancelacion);
    }

    /// <summary>Lee y bloquea todos los factores del usuario antes de contar o decidir.</summary>
    private Task<IReadOnlyList<FactorDelPortalDto>> BloquearAsync(Guid usuarioId, CancellationToken ct) =>
        sql.ListarAsync($"SELECT {Columnas} FROM core_segundo_factor WHERE usuario_id = @u ORDER BY id FOR UPDATE", Leer, ct, ("@u", usuarioId));

    /// <summary>§8.2: cambiar un factor cierra las demás sesiones del usuario; la actual sigue.</summary>
    private async Task CerrarLasDemasAsync(SesionDePortal sesion, DateTimeOffset ahora, CancellationToken ct) =>
        _ = await sql.EjecutarAsync(
            "UPDATE core_sesion_portal SET cerrada_en = @t, motivo_cierre = 'factores_cambiados', version = version + 1 WHERE usuario_id = @u AND id <> @actual AND cerrada_en IS NULL",
            ct, ("@t", ahora), ("@u", sesion.UsuarioId), ("@actual", sesion.SesionId));

    private static FactorDelPortalDto Leer(System.Data.Common.DbDataReader l) =>
        new(l.GetGuid(0), l.GetString(1), l.GetString(2), ComandosSql.FechaONula(l, 3), ComandosSql.FechaONula(l, 4), ComandosSql.Fecha(l, 5));
}
