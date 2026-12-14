using System.Globalization;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Core.Aplicacion.Transversales;
using Plataforma.Core.Dominio;
using Plataforma.Core.Dominio.Licencias;

namespace Plataforma.Core.Aplicacion.Licencias;

/// <summary>Resultado de instalar: el número que quedó y si algo cambió (el mismo archivo otra vez no cambia nada, D5).</summary>
public sealed record InstalacionDeLicencia(long Numero, bool Cambio);

/// <summary>
/// Instalar y comprobar una licencia desde archivo (SPEC-SYN-004 §9.1; IT-599, punto 3). Instalar corre en una transacción con la fila de la organización
/// bloqueada: verifica contra lo guardado (número mayor y llaves anuladas conocidas), marca la activa como <c>sustituida</c>, inserta la nueva, registra su
/// hora de emisión como hora confiable y deja bitácora. Si algo falla no se escribe nada: sigue la anterior. El mismo número con los mismos bytes
/// responde sin cambios; con otro contenido, 409 (D5). Orden de bloqueos: organización, licencias, tiempo. Tras confirmar (también con el mismo archivo
/// otra vez) se guarda la copia buena en disco (IT-627); comprobar o una licencia rechazada no la tocan.
/// </summary>
public sealed class InstalarLicencia(
    IConexionOperacion operacion, ComandosSql sql, IContextoOperacion contexto, IReloj reloj, IGeneradorIdentificador identificadores, IBitacora bitacora,
    IRelojMonotonico monotonico, IOptions<OpcionesDeLicencia> opciones, IOptions<OpcionesDeArchivos> archivos, ILogger<InstalarLicencia> registro)
{
    /// <summary>Con la sesión: organización e instalador salen de ella, nunca del cliente.</summary>
    public async Task<Resultado<InstalacionDeLicencia>> InstalarAsync(string? archivo, CancellationToken cancelacion)
    {
        var sesion = contexto.SesionRequerida;
        var resultado = await operacion.EjecutarAsync(
            ct => InstalarEnLaTransaccionAsync(sesion.OrganizacionId, archivo, sesion.UsuarioId, sesion.DispositivoId == Guid.Empty ? null : sesion.DispositivoId, ct),
            cancelacion);
        GuardarCopia(resultado, sesion.OrganizacionId, archivo);
        return resultado;
    }

    /// <summary>
    /// El comando <c>instalar-licencia</c> del servidor: sin sesión, para la organización de la instalación (debe haber una sola). Sin instalador en la fila.
    /// </summary>
    public async Task<Resultado<InstalacionDeLicencia>> InstalarDesdeElServidorAsync(string? archivo, CancellationToken cancelacion)
    {
        Guid? organizacion = null;
        var resultado = await operacion.EjecutarAsync(
            async ct =>
            {
                var organizaciones = await sql.ListarAsync("SELECT id FROM core_organizacion ORDER BY id LIMIT 2", l => l.GetGuid(0), ct);
                if (organizaciones.Count != 1)
                {
                    return Resultado.Fallo<InstalacionDeLicencia>(ErroresCore.LicenciaNoValida("La instalación no tiene una sola organización: no se sabe a cuál instalarla."));
                }

                organizacion = organizaciones[0];
                return await InstalarEnLaTransaccionAsync(organizaciones[0], archivo, null, null, ct);
            },
            cancelacion);
        if (organizacion is { } o)
        {
            GuardarCopia(resultado, o, archivo);
        }

        return resultado;
    }

    // Solo tras confirmar la transacción con éxito: la copia nunca adelanta a la base (IT-627, puntos 1 y 2). Un fallo de disco se registra y se sigue.
    private void GuardarCopia(Resultado<InstalacionDeLicencia> resultado, Guid organizacion, string? archivo)
    {
        if (resultado.EsCorrecto && archivo is not null)
        {
            CopiaDeLicencia.Guardar(archivos.Value, organizacion, archivo, registro);
        }
    }

    /// <summary>Verifica sin instalar ni escribir nada; mismas reglas y errores que instalar.</summary>
    public Task<Resultado<ComprobacionDeLicenciaDto>> ComprobarAsync(string? archivo, CancellationToken cancelacion) =>
        operacion.EjecutarAsync(
            async ct =>
            {
                var organizacion = contexto.SesionRequerida.OrganizacionId;
                var (licencia, error, _, _) = await VerificarAsync(organizacion, archivo, ct);
                if (licencia is null)
                {
                    return Resultado.Fallo<ComprobacionDeLicenciaDto>(error!);
                }

                var zona = await ConsultarLicencia.ZonaAsync(sql, organizacion, ct);
                var tiempo = await new RelojDeLicencia(sql, reloj, monotonico, opciones.Value).CargarAsync(organizacion, ct, bloquear: false);
                var efectivos = new DerechosEfectivos(licencia, Math.Max(opciones.Value.DiasDeAviso, 0), new Dictionary<string, IReadOnlyCollection<string>>());
                var hoy = ConsultarLicencia.Hoy(tiempo.Tiempo, zona, reloj.Ahora);
                return Resultado.Correcto(new ComprobacionDeLicenciaDto(
                    licencia.Numero, licencia.OrganizacionId, licencia.EmitidaEn, [.. efectivos.Estados(hoy).Select(e => ConsultarLicencia.Dto(e.Derecho, e.Estado, null))], licencia.Contacto));
            },
            cancelacion);

    private async Task<Resultado<InstalacionDeLicencia>> InstalarEnLaTransaccionAsync(Guid organizacion, string? archivo, Guid? usuario, Guid? dispositivo, CancellationToken ct)
    {
        if (await sql.EscalarAsync("SELECT id FROM core_organizacion WHERE id = @o FOR UPDATE", ct, ("@o", organizacion)) is null)
        {
            return Resultado.Fallo<InstalacionDeLicencia>(ErroresCore.NoExiste("Organización"));
        }

        var (licencia, error, repetida, anterior) = await VerificarAsync(organizacion, archivo, ct);
        if (licencia is null)
        {
            return Resultado.Fallo<InstalacionDeLicencia>(error!);
        }

        if (repetida)
        {
            return Resultado.Correcto(new InstalacionDeLicencia(licencia.Numero, false));
        }

        var ahora = reloj.Ahora;
        _ = await sql.EjecutarAsync(
            "UPDATE core_licencia SET estado = 'sustituida', actualizado_en = @a, version = version + 1 WHERE organizacion_id = @o AND estado = 'activa'",
            ct, ("@o", organizacion), ("@a", ahora));
        var id = identificadores.Nuevo();
        _ = await sql.EjecutarAsync(
            "INSERT INTO core_licencia (id, organizacion_id, numero, archivo, resumen, emitida_en, estado, recibida_por, instalada_por, instalada_en, dispositivo_id, version) "
            + "VALUES (@id, @o, @n, @ar, @r, @e, 'activa', 'archivo', @u, @a, @d, 1)",
            ct, ("@id", id), ("@o", organizacion), ("@n", licencia.Numero), ("@ar", archivo), ("@r", LicenciaVigente.Resumen(archivo!)), ("@e", licencia.EmitidaEn),
            ("@u", usuario), ("@a", ahora), ("@d", dispositivo));
        await new RelojDeLicencia(sql, reloj, monotonico, opciones.Value).ConHoraConfiableAsync(organizacion, licencia.HoraDeEmision, ct);
        await bitacora.RegistrarAsync(
            new EntradaDeBitacora(
                "licencia",
                id,
                "instalar",
                anterior is null ? null : new Dictionary<string, object?> { ["numero"] = anterior },
                new Dictionary<string, object?> { ["numero"] = licencia.Numero, ["licenciaId"] = licencia.LicenciaId, ["recibidaPor"] = "archivo" }),
            ct);
        return Resultado.Correcto(new InstalacionDeLicencia(licencia.Numero, true));
    }

    // La licencia verificada contra lo guardado, o el error. «Repetida»: ya está guardada con los mismos bytes. «Anterior»: el número que regía.
    private async Task<(Licencia? Licencia, ErrorRegla? Error, bool Repetida, long? Anterior)> VerificarAsync(Guid organizacion, string? archivo, CancellationToken ct)
    {
        var verificador = ConsultarLicencia.Verificador(opciones.Value);
        var vigente = await LicenciaVigente.CargarAsync(sql, verificador, organizacion, () => CopiaDeLicencia.Leer(archivos.Value, organizacion, registro), ct);
        var verificacion = verificador.Verificar(archivo ?? string.Empty, new ContextoDeVerificacion(organizacion, vigente.NumeroMayor, vigente.Anuladas));
        if (verificacion.Licencia is not { } licencia)
        {
            var explicacion = verificacion.Explicacion ?? "La licencia no es válida.";
            return (null, verificacion.Motivo == MotivoDeRechazo.NumeroAnterior ? ErroresCore.LicenciaNumeroAnterior(explicacion) : ErroresCore.LicenciaNoValida(explicacion), false, null);
        }

        // Una fila con el mismo número (verifique o no): los mismos bytes no cambian nada; otro contenido no se instala (D5).
        if (vigente.Guardadas.FirstOrDefault(g => g.NumeroGuardado == licencia.Numero) is { } mismaFila)
        {
            return string.Equals(LicenciaVigente.Resumen(mismaFila.Archivo), LicenciaVigente.Resumen(archivo!), StringComparison.Ordinal)
                ? (licencia, null, true, vigente.Actual?.Numero)
                : (null, ErroresCore.LicenciaNumeroAnterior(
                    $"Ya hay una licencia {licencia.Numero.ToString(CultureInfo.InvariantCulture)} instalada con otro contenido."), false, null);
        }

        return (licencia, null, false, vigente.Actual?.Numero);
    }
}
