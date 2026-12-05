using System.Text.Json;
using Plataforma.Automotriz.Dominio;
using Plataforma.Catalogo.Contratos;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;

namespace Plataforma.Automotriz.Aplicacion;

/// <summary>
/// Carga en segundo plano de un paquete de más de 5,000 filas (SPEC-AUT-001 §5.1; DEC-116 punto 10; DEC-156). Una a la vez, en orden de llegada.
/// <b>Tres fases:</b> (1) validar, solo lectura y sin bloqueos; (2) aplicar por lotes de <see cref="LimitesDePaquete.FilasPorLote"/> filas, cada uno en su propia
/// transacción que toma los cerrojos en el orden <c>version</c>, <c>sustitucion</c> (solo en el lote de referencias) y filas, y que deja en la misma transacción hasta
/// dónde llegó (<c>filas_procesadas</c>) y el avance; (3) pasar a «validada». Los bloqueos duran lo que un lote, no lo que la carga: una captura manual o una revisión
/// espera, como mucho, un lote. Lo cargado no es efectivo hasta activar (rango por versión), así que las búsquedas no ven nada a medias.
/// <b>Reinicio:</b> un paro deja la versión «cargando» con <c>filas_procesadas</c> en el último lote confirmado; al volver se retoma en el lote siguiente (los lotes son
/// deterministas) y no se repite ninguno. Tras <see cref="IntentosMaximos"/> fallos seguidos sin avanzar queda «incompleta»: se reanuda reenviando el mismo archivo (<see cref="AdministrarVersiones"/>) o se descarta (BR-AUT-005).
/// Los ciclos de sustitución con lo que se capture a mano durante la carga los vuelve a comprobar la activación, bajo el cerrojo.
/// </summary>
public sealed class CargaEnSegundoPlano(
    IConexionOperacion operacion, ComandosSql sql, RegistroDeCambios registro, IReloj reloj, IGeneradorIdentificador identificadores, IConceptos conceptos, LimitesDePaquete limites)
{
    public const int IntentosMaximos = 3;

    private sealed record Pendiente(Guid Id, Guid EmpresaId, Guid? SucursalId, Guid? UsuarioId, Guid? DispositivoId, int Numero, int Intentos, int Total, int Procesadas, string Nombre);

    private sealed record Lote(SeccionDePaquete Seccion, bool Ultimo, int Hasta);

    private enum ResultadoDeLote { Aplicado, YaAplicado, Detener }

    /// <summary>¿Hay algo en cola? Consulta mínima, sin construir el resto de los servicios.</summary>
    public async Task<bool> HayPendientesAsync(CancellationToken cancelacion) =>
        await sql.ContarAsync("SELECT COUNT(*) FROM aut_version_catalogo WHERE estado = 'cargando' AND contenido IS NOT NULL", cancelacion) > 0;

    /// <summary>
    /// Toma la versión más antigua «cargando» y la lleva adelante. <paramref name="maximoDeLotes"/> (solo las pruebas) detiene la corrida tras ese número de lotes confirmados,
    /// como lo haría un paro del servidor. Devuelve falso si no había ninguna.
    /// </summary>
    public async Task<bool> ProcesarSiguienteAsync(CancellationToken cancelacion, int? maximoDeLotes = null)
    {
        var p = await sql.PrimeroAsync(
            "SELECT id, empresa_id, sucursal_id, creado_por, dispositivo_id, numero, intentos, total_filas, filas_procesadas, nombre_archivo FROM aut_version_catalogo WHERE estado = 'cargando' AND contenido IS NOT NULL ORDER BY creado_en, id LIMIT 1",
            l => new Pendiente(l.GetGuid(0), l.GetGuid(1), Lectura.GuidONulo(l, 2), Lectura.GuidONulo(l, 3), Lectura.GuidONulo(l, 4), l.GetInt32(5), l.GetInt32(6), l.GetInt32(7), l.GetInt32(8), l.GetString(9)), cancelacion);
        if (p is null)
        {
            return false;
        }

        var auditoria = operacion.Auditoria;
        auditoria.UsuarioId = p.UsuarioId;
        auditoria.DispositivoId = p.DispositivoId;
        auditoria.EmpresaId = p.EmpresaId;
        auditoria.SucursalId = p.SucursalId;
        var sesion = new SesionActual(Guid.Empty, p.UsuarioId ?? Guid.Empty, Guid.Empty, p.EmpresaId, p.SucursalId ?? Guid.Empty, p.DispositivoId ?? Guid.Empty, false);
        try
        {
            await CorrerAsync(p, sesion, maximoDeLotes, cancelacion);
        }
#pragma warning disable CA1031 // Un fallo inesperado se reintenta desde el último lote confirmado y, agotados los intentos, la versión queda «incompleta».
        catch (Exception ex) when (ex is not OperationCanceledException)
#pragma warning restore CA1031
        {
            await FallarAsync(p, ex.GetType().Name, cancelacion);
        }

        return true;
    }

    private async Task CorrerAsync(Pendiente p, SesionActual sesion, int? maximoDeLotes, CancellationToken cancelacion)
    {
        var contenido = (byte[]?)await sql.EscalarAsync("SELECT contenido FROM aut_version_catalogo WHERE id = @i", cancelacion, ("@i", p.Id));
        var leido = LectorDePaquete.Leer(contenido ?? [], limites, Math.Max(limites.Filas, limites.FilasEnSegundoPlano));
        if (!leido.EsCorrecto)
        {
            await CerrarConErrorAsync(p, leido.Error!.Mensaje, cancelacion);
            return;
        }

        var secciones = leido.Valor.ToDictionary(s => s.Nombre, StringComparer.Ordinal);
        var reglas = await sql.ListarAsync(
            $"SELECT r.marca_parte, r.tipo_regla FROM aut_regla_normalizacion r WHERE {SqlDeAutomotriz.Visible("r")} AND r.activa = 1 ORDER BY r.marca_parte, r.id",
            l => new ReglaDeMarca(l.GetString(0), l.GetString(1) == "quitarCerosIzquierda"), cancelacion, ("@e", p.EmpresaId));

        // Fase 1: validar, solo lectura. Si ya se aplicó algún lote, la validación ya pasó.
        if (p.Procesadas == 0)
        {
            var errores = new List<ErrorFila>();
            _ = await operacion.EjecutarAsync(
                async ct =>
                {
                    errores = await new ValidadorDePaquete(sql, p.EmpresaId, reglas, conceptos).ValidarAsync([.. leido.Valor], ct);
                    return Resultado.Correcto();
                },
                cancelacion);
            if (errores.Count > 0)
            {
                await GuardarErroresAsync(p, errores, cancelacion);
                return;
            }
        }

        // Fase 2: lotes. Se salta lo ya confirmado (filas_procesadas), que siempre cae en frontera de lote.
        var hecho = 0;
        var acumulado = 0;
        foreach (var lote in Lotes(secciones))
        {
            acumulado = lote.Hasta;
            if (acumulado <= p.Procesadas)
            {
                continue;
            }

            if (maximoDeLotes is { } tope && hecho >= tope)
            {
                return;
            }

            var resultado = await AplicarLoteAsync(p, sesion, reglas, lote, cancelacion);
            if (resultado == ResultadoDeLote.Detener)
            {
                return; // Otro procesador lleva la versión por otro camino o ya la cerró: este se retira sin contar nada.
            }

            if (resultado == ResultadoDeLote.Aplicado)
            {
                hecho++;
            }
        }

        // Fase 3: validada. El avance llega a 100 solo aquí.
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                await Cerrojos.TomarAsync(sql, reloj, p.EmpresaId, Cerrojos.Version, ct);
                var actual = await LeerAvanceAsync(p.Id, ct);
                if (actual is not { Estado: "cargando" } || actual.Procesadas < acumulado)
                {
                    return Resultado.Correcto(); // Ya la cerró otro procesador, o faltan lotes por aplicar.
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                var cambiadas = await sql.EjecutarAsync(
                    "UPDATE aut_version_catalogo SET estado = 'validada', validada_en = @ahora, avance = 100, filas_procesadas = total_filas, contenido = NULL, detalle = NULL, intentos = 0 WHERE id = @i AND estado = 'cargando'",
                    ct, ("@ahora", ahora), ("@i", p.Id));
                if (cambiadas > 0)
                {
                    await registro.BitacoraAsync(
                        "aut_version_catalogo", p.Id, "validar", new Dictionary<string, object?> { ["estado"] = "cargando" },
                        new Dictionary<string, object?> { ["estado"] = "validada", ["numero"] = p.Numero, ["totalFilas"] = p.Total }, ct);
                }

                return Resultado.Correcto();
            },
            cancelacion);
    }

    /// <summary>Los lotes en su orden fijo: secciones en <see cref="AplicadorDePaquete.OrdenDeSecciones"/>, cada una en trozos de <see cref="LimitesDePaquete.FilasPorLote"/> filas.</summary>
    private IEnumerable<Lote> Lotes(Dictionary<string, SeccionDePaquete> secciones)
    {
        var tamano = Math.Max(limites.FilasPorLote, 1);
        var hasta = 0;
        foreach (var nombre in AplicadorDePaquete.OrdenDeSecciones)
        {
            if (!secciones.TryGetValue(nombre, out var s))
            {
                continue;
            }

            if (nombre == LectorDePaquete.TiposParte || s.Filas.Count <= tamano)
            {
                hasta += s.Filas.Count;
                yield return new Lote(s, true, hasta);
                continue;
            }

            for (var desde = 0; desde < s.Filas.Count; desde += tamano)
            {
                var trozo = s.Filas.Skip(desde).Take(tamano).ToList();
                hasta += trozo.Count;
                yield return new Lote(new SeccionDePaquete(s.Nombre, s.Columnas, trozo), desde + tamano >= s.Filas.Count, hasta);
            }
        }
    }

    private sealed record Avance(string Estado, int Procesadas);

    /// <summary>Estado y avance de la versión con bloqueo de fila: se llama dentro de la transacción y bajo el cerrojo de versión.</summary>
    private Task<Avance?> LeerAvanceAsync(Guid id, CancellationToken ct) =>
        sql.PrimeroAsync("SELECT estado, filas_procesadas FROM aut_version_catalogo WHERE id = @i FOR UPDATE", l => new Avance(l.GetString(0), l.GetInt32(1)), ct, ("@i", id));

    private async Task<ResultadoDeLote> AplicarLoteAsync(Pendiente p, SesionActual sesion, IReadOnlyList<ReglaDeMarca> reglas, Lote lote, CancellationToken cancelacion)
    {
        var resultado = ResultadoDeLote.Aplicado;
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                resultado = ResultadoDeLote.Aplicado;
                // Orden de cerrojos: version, sustitucion (solo si el lote agrega sustituciones) y filas.
                await Cerrojos.TomarAsync(sql, reloj, p.EmpresaId, Cerrojos.Version, ct);
                if (lote.Seccion.Nombre == LectorDePaquete.ReferenciasCruzadas)
                {
                    await Cerrojos.TomarAsync(sql, reloj, p.EmpresaId, Cerrojos.Sustitucion, ct);
                }

                var actual = await LeerAvanceAsync(p.Id, ct);
                if (actual is not { Estado: "cargando" })
                {
                    resultado = ResultadoDeLote.Detener;
                    return Resultado.Correcto();
                }

                if (actual.Procesadas >= lote.Hasta)
                {
                    resultado = ResultadoDeLote.YaAplicado;
                    return Resultado.Correcto();
                }

                if (actual.Procesadas != lote.Hasta - lote.Seccion.Filas.Count)
                {
                    resultado = ResultadoDeLote.Detener;
                    return Resultado.Correcto();
                }

                var carga = new Carga(sesion, p.Id, p.Numero, reloj.Ahora, reglas);
                var delta = await new AplicadorDePaquete(sql, identificadores, carga, conceptos).AplicarLoteAsync(lote.Seccion, lote.Ultimo, ct);
                var texto = (string?)await sql.EscalarAsync("SELECT resumen FROM aut_version_catalogo WHERE id = @i", ct, ("@i", p.Id));
                var acumulado = string.IsNullOrWhiteSpace(texto) ? [] : JsonSerializer.Deserialize<Dictionary<string, Dictionary<string, int>>>(texto) ?? [];
                if (!acumulado.TryGetValue(lote.Seccion.Nombre, out var cuentas))
                {
                    acumulado[lote.Seccion.Nombre] = cuentas = new Dictionary<string, int> { ["creados"] = 0, ["actualizados"] = 0, ["sinCambio"] = 0, ["retirados"] = 0 };
                }

                foreach (var (clave, valor) in delta)
                {
                    cuentas[clave] = cuentas.GetValueOrDefault(clave) + valor;
                }

                var avance = Math.Min(99, (int)((long)lote.Hasta * 100 / Math.Max(p.Total, 1)));
                _ = await sql.EjecutarAsync(
                    "UPDATE aut_version_catalogo SET resumen = @r, filas_procesadas = @h, avance = @a, intentos = 0 WHERE id = @i",
                    ct, ("@r", JsonSerializer.Serialize(acumulado)), ("@h", lote.Hasta), ("@a", avance), ("@i", p.Id));
                return Resultado.Correcto();
            },
            cancelacion);
        return resultado;
    }

    private async Task GuardarErroresAsync(Pendiente p, List<ErrorFila> errores, CancellationToken cancelacion) =>
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                await Cerrojos.TomarAsync(sql, reloj, p.EmpresaId, Cerrojos.Version, ct);
                if (await LeerAvanceAsync(p.Id, ct) is not { Estado: "cargando", Procesadas: 0 })
                {
                    return Resultado.Correcto(); // Otro procesador ya guardó los errores o ya empezó a aplicar.
                }

                var ahora = Utiles.Truncar(reloj.Ahora);
                foreach (var e in errores.Take(1000))
                {
                    _ = await sql.EjecutarAsync(
                        "INSERT INTO aut_version_error (id, version_catalogo_id, seccion, fila, columna, codigo, mensaje, creado_en) VALUES (@id, @v, @s, @f, @c, @co, @m, @ahora)",
                        ct, ("@id", identificadores.Nuevo()), ("@v", p.Id), ("@s", e.Seccion), ("@f", e.Fila), ("@c", e.Columna), ("@co", e.Codigo), ("@m", e.Mensaje), ("@ahora", ahora));
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE aut_version_catalogo SET estado = 'conErrores', filas_con_error = @fe, avance = 100, contenido = NULL WHERE id = @i AND estado = 'cargando'",
                    ct, ("@fe", errores.Select(e => (e.Seccion, e.Fila)).Distinct().Count()), ("@i", p.Id));
                await registro.BitacoraAsync(
                    "aut_version_catalogo", p.Id, "validar", new Dictionary<string, object?> { ["estado"] = "cargando" },
                    new Dictionary<string, object?> { ["estado"] = "conErrores", ["numero"] = p.Numero, ["errores"] = errores.Count }, ct);
                return Resultado.Correcto();
            },
            cancelacion);

    private async Task CerrarConErrorAsync(Pendiente p, string detalle, CancellationToken cancelacion) =>
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                _ = await sql.EjecutarAsync(
                    "UPDATE aut_version_catalogo SET estado = 'incompleta', detalle = @d, contenido = NULL WHERE id = @i AND estado = 'cargando'", ct, ("@d", detalle.Length > 500 ? detalle[..500] : detalle), ("@i", p.Id));
                return Resultado.Correcto();
            },
            cancelacion);

    private async Task FallarAsync(Pendiente p, string detalle, CancellationToken cancelacion) =>
        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                // El conteo de fallos seguidos se suma en la base, bajo el cerrojo: dos procesadores no se pisan el contador.
                await Cerrojos.TomarAsync(sql, reloj, p.EmpresaId, Cerrojos.Version, ct);
                _ = await sql.EjecutarAsync(
                    "UPDATE aut_version_catalogo SET intentos = intentos + 1, detalle = @d, estado = IF(intentos >= @max, 'incompleta', estado), contenido = IF(intentos >= @max, NULL, contenido) WHERE id = @i AND estado = 'cargando'",
                    ct, ("@max", IntentosMaximos), ("@d", detalle), ("@i", p.Id));
                return Resultado.Correcto();
            },
            cancelacion);
}
