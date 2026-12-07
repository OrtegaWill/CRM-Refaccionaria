using System.Text.Json;
using MySqlConnector;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Dominio;

namespace Plataforma.Core.Aplicacion.Transversales;

/// <summary>Validaciones de un aviso antes de guardarlo (SPEC-CORE-003 §7). Puras: no tocan la base.</summary>
public static class ValidacionDeAviso
{
    public const int TituloMaximo = 120;
    public const int MensajeMaximo = 500;
    public const int TipoMaximo = 100;
    public const int ClaveMaxima = 160;
    public const int EnlaceTipoMaximo = 60;

    public static IReadOnlyList<DetalleError> Validar(PublicarAviso aviso)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        var errores = new List<DetalleError>();
        if ((aviso.UsuarioId is null) == (aviso.RolId is null))
        {
            errores.Add(new DetalleError("destino", "Debe indicar un usuario o un rol, y solo uno."));
        }

        if (aviso.UsuarioId == Guid.Empty || aviso.RolId == Guid.Empty)
        {
            errores.Add(new DetalleError("destino", "El identificador del destino no es válido."));
        }

        if (aviso.EmpresaId == Guid.Empty || aviso.SucursalId == Guid.Empty)
        {
            errores.Add(new DetalleError("sucursalId", "La empresa y la sucursal son obligatorias."));
        }

        Texto(errores, "tipo", aviso.Tipo, TipoMaximo);
        Texto(errores, "titulo", aviso.Titulo, TituloMaximo);
        Texto(errores, "mensaje", aviso.Mensaje, MensajeMaximo);
        if (aviso.Severidad is not (null or SeveridadDeAviso.Info or SeveridadDeAviso.Atencion or SeveridadDeAviso.Critica))
        {
            errores.Add(new DetalleError("severidad", "Debe ser info, atencion o critica."));
        }

        if ((aviso.EnlaceTipo is null) != (aviso.EnlaceId is null))
        {
            errores.Add(new DetalleError("enlace", "El tipo y el identificador del enlace van juntos."));
        }
        else if (aviso.EnlaceTipo is not null && (string.IsNullOrWhiteSpace(aviso.EnlaceTipo) || aviso.EnlaceTipo.Length > EnlaceTipoMaximo || aviso.EnlaceId == Guid.Empty))
        {
            errores.Add(new DetalleError("enlace", "El enlace no es válido."));
        }

        if (aviso.ClaveUnica is not null && (string.IsNullOrWhiteSpace(aviso.ClaveUnica) || aviso.ClaveUnica.Length > ClaveMaxima))
        {
            errores.Add(new DetalleError("claveUnica", $"Debe tener entre 1 y {ClaveMaxima} caracteres."));
        }

        return errores;
    }

    /// <summary>El módulo emisor es el primer segmento de <paramref name="tipo"/>: así lo reconoce DEC-204 sin que CORE conozca a los módulos.</summary>
    public static string ModuloEmisor(string tipo)
    {
        var punto = tipo.IndexOf('.', StringComparison.Ordinal);
        return punto < 0 ? tipo : tipo[..punto];
    }

    private static void Texto(List<DetalleError> errores, string campo, string? valor, int maximo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            errores.Add(new DetalleError(campo, "Es obligatorio."));
        }
        else if (valor.Length > maximo)
        {
            errores.Add(new DetalleError(campo, $"No puede pasar de {maximo} caracteres."));
        }
    }
}

/// <summary>
/// Implementa <see cref="IAvisos"/> con SQL directo sobre la conexión y la transacción de la operación que llama (SC-035, T-03 a): el aviso y su evento
/// se confirman o se revierten con el hecho que los causa (regla 11). Empresa y sucursal son las del aviso, no las de una sesión.
/// </summary>
public sealed class ServicioDeAvisos(IConexionOperacion operacion, ComandosSql sql, IEventos eventos, IReloj reloj, IGeneradorIdentificador identificadores) : IAvisos
{
    private static readonly JsonSerializerOptions OpcionesDelEvento = new(JsonSerializerDefaults.Web);

    public async Task<Resultado> PublicarAsync(PublicarAviso aviso, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(aviso);
        if (operacion.Transaccion is null)
        {
            throw new InvalidOperationException("Publicar un aviso exige una transacción en curso: se guarda con el hecho que lo causa (SPEC-CORE-003 §8).");
        }

        var errores = ValidacionDeAviso.Validar(aviso);
        if (errores.Count > 0)
        {
            return Resultado.Fallo(ErroresCore.DatosInvalidos(errores));
        }

        // DEC-204: un módulo deshabilitado para la empresa no publica; lo que publicó antes se sigue viendo. Sin fila, el módulo está habilitado.
        var estado = await sql.ListarAsync(
            "SELECT habilitado FROM core_modulo_habilitado WHERE empresa_id = @e AND modulo = @m", l => l.GetBoolean(0), cancelacion,
            ("@e", aviso.EmpresaId), ("@m", ValidacionDeAviso.ModuloEmisor(aviso.Tipo)));
        if (estado.Count > 0 && !estado[0])
        {
            return Resultado.Correcto();
        }

        if (aviso.ClaveUnica is not null && await ExisteAsync(aviso, cancelacion))
        {
            return Resultado.Correcto();
        }

        // Un rol que no existe no tiene a quién llegar (SPEC-CORE-003 §7): no hay nada que guardar ni que avisar.
        if (aviso.RolId is { } rolId
            && await sql.EscalarAsync("SELECT 1 FROM core_rol WHERE id = @r", cancelacion, ("@r", rolId)) is null)
        {
            return Resultado.Correcto();
        }

        var id = identificadores.Nuevo();
        var ahora = reloj.Ahora;
        var severidad = aviso.Severidad ?? SeveridadDeAviso.Info;
        try
        {
            _ = await sql.EjecutarAsync(
                "INSERT INTO core_aviso (id, empresa_id, sucursal_id, tipo, titulo, mensaje, destino_usuario_id, destino_rol_id, enlace_tipo, enlace_id, clave_unica, severidad, creado_en, vence_en) "
                + "VALUES (@id, @e, @s, @tipo, @titulo, @mensaje, @u, @r, @et, @ei, @clave, @sev, @ahora, @vence)",
                cancelacion,
                ("@id", id), ("@e", aviso.EmpresaId), ("@s", aviso.SucursalId), ("@tipo", aviso.Tipo), ("@titulo", aviso.Titulo), ("@mensaje", aviso.Mensaje),
                ("@u", aviso.UsuarioId), ("@r", aviso.RolId), ("@et", aviso.EnlaceTipo), ("@ei", aviso.EnlaceId), ("@clave", aviso.ClaveUnica),
                ("@sev", severidad), ("@ahora", ahora), ("@vence", aviso.VenceEn));
        }
        catch (MySqlException ex) when (aviso.ClaveUnica is not null && ex.ErrorCode == MySqlErrorCode.DuplicateKeyEntry)
        {
            // Otra operación publicó la misma clave entre la consulta y la inserción: es el mismo hecho, un éxito sin efecto.
            return Resultado.Correcto();
        }

        var cuerpo = new
        {
            avisoId = id,
            tipo = aviso.Tipo,
            titulo = aviso.Titulo,
            mensaje = aviso.Mensaje,
            severidad,
            usuarioId = aviso.UsuarioId,
            rolId = aviso.RolId,
            enlaceTipo = aviso.EnlaceTipo,
            enlaceId = aviso.EnlaceId,
            claveUnica = aviso.ClaveUnica,
            venceEn = aviso.VenceEn,
            creadoEn = ahora,
        };
        _ = await eventos.PublicarAsync(
            new EventoNuevo(aviso.EmpresaId, aviso.SucursalId, EventosDeAvisos.Publicado, EventosDeAvisos.VersionPublicado, JsonSerializer.Serialize(cuerpo, OpcionesDelEvento), ahora),
            cancelacion);
        return Resultado.Correcto();
    }

    private async Task<bool> ExisteAsync(PublicarAviso aviso, CancellationToken cancelacion) =>
        await sql.EscalarAsync(
            "SELECT 1 FROM core_aviso WHERE empresa_id = @e AND clave_unica = @c", cancelacion, ("@e", aviso.EmpresaId), ("@c", aviso.ClaveUnica)) is not null;
}
