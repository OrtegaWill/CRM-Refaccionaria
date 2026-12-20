using Plataforma.Compartido;
using Plataforma.Compartido.Datos;

namespace Plataforma.Sincronizacion.Aplicacion;

/// <summary>Lo que hizo el comando <c>nueva-epoca</c>: nada sin enlace; rechazo si <c>--epoca</c> no sube; o la época anterior, la nueva y los renumerados.</summary>
public sealed record ResultadoDeEpocaNueva(bool SinEnlace, bool EpocaNoMayor, int Anterior, int Nueva, long Renumerados);

/// <summary>
/// Comando <c>nueva-epoca [--epoca N]</c> del servidor de la sucursal (SPEC-SYN-002 §8.9 punto 1; IT-618). Lo corre el guion de restauración tras
/// cargar la base, sin red. En UNA transacción: bloquea el enlace vigente y el contador de la bandeja, sube la época de los dos a la misma (por
/// omisión la mayor de las dos más uno; con <c>--epoca</c>, esa, que debe ser mayor: restaurar dos veces el mismo respaldo repetiría la época, D3),
/// pasa los eventos <c>pendiente</c> a la época nueva renumerados desde 1 en el mismo orden (D2), deja <c>recibido_hasta</c>, <c>aplicado_hasta</c> y
/// <c>purgable_hasta</c> en cero, quita <c>envio_detenido</c> y la espera (salvo la retención <c>linea_base_pendiente</c> de IT-727b, que se conserva: IT-733), y deja bitácora. Sin enlace no hace nada.
/// </summary>
public sealed class AbrirEpocaNueva(IConexionOperacion operacion, IReloj reloj)
{
    public const string AccionDeBitacora = "epoca_nueva";

    public async Task<ResultadoDeEpocaNueva> EjecutarAsync(int? epocaPedida, CancellationToken cancelacion) =>
        (await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                var ahora = reloj.Ahora;
                var enlaces = await sql.ListarAsync(
                    "SELECT id, empresa_id, sucursal_id, epoca FROM syn_enlace WHERE vigente = 1 FOR UPDATE",
                    l => (Id: l.GetGuid(0), Empresa: l.GetGuid(1), Sucursal: l.GetGuid(2), Epoca: l.GetInt32(3)), ct);
                if (enlaces.Count == 0)
                {
                    return Resultado.Correcto(new ResultadoDeEpocaNueva(true, false, 0, 0, 0));
                }

                var enlace = enlaces[0];

                _ = await sql.EjecutarAsync("INSERT IGNORE INTO syn_bandeja_contador (sucursal_id, ultima_secuencia) VALUES (@s, 0)", ct, ("@s", enlace.Sucursal));
                var contador = (await sql.ListarAsync(
                    "SELECT epoca, ultima_secuencia FROM syn_bandeja_contador WHERE sucursal_id = @s FOR UPDATE",
                    l => (Epoca: l.GetInt32(0), Ultima: l.GetInt64(1)), ct, ("@s", enlace.Sucursal)))[0];
                var anterior = Math.Max(enlace.Epoca, contador.Epoca);
                var nueva = epocaPedida ?? anterior + 1;
                if (nueva <= anterior)
                {
                    return Resultado.Correcto(new ResultadoDeEpocaNueva(false, true, anterior, nueva, 0));
                }

                // Los pendientes, en su orden de siempre, pasan a la época nueva desde 1 (la llave única es por época: syn/0019). Única excepción a la secuencia
                // inmutable (DEC-272): Arquitectura admite esta sentencia exacta y solo en este archivo.
                var renumerados = await sql.EjecutarAsync(
                    "UPDATE syn_bandeja_salida b JOIN (SELECT id, ROW_NUMBER() OVER (ORDER BY epoca, secuencia) AS n FROM syn_bandeja_salida "
                    + "WHERE sucursal_id = @s AND estado = 'pendiente' AND epoca < @nueva) r ON r.id = b.id SET b.epoca = @nueva, b.secuencia = r.n",
                    ct, ("@s", enlace.Sucursal), ("@nueva", nueva));
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_bandeja_contador SET epoca = @nueva, ultima_secuencia = @n WHERE sucursal_id = @s",
                    ct, ("@nueva", nueva), ("@n", renumerados), ("@s", enlace.Sucursal));
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_enlace SET epoca = @nueva, recibido_hasta = 0, aplicado_hasta = 0, purgable_hasta = 0, envio_detenido = CASE WHEN envio_detenido = @retencion THEN envio_detenido ELSE NULL END, fallos_seguidos = 0, "
                    + "reintentar_en = NULL, version = version + 1, actualizado_en = @ahora WHERE id = @id",
                    ct, ("@nueva", nueva), ("@ahora", ahora), ("@id", enlace.Id), ("@retencion", MotivosDeEnvioDetenido.LineaBasePendiente));
                await EscritorDeBitacora.EscribirAsync(
                    operacion, ReglasDelEnlace.EntidadDeBitacora, enlace.Id, AccionDeBitacora,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["epoca"] = anterior, ["ultimaSecuencia"] = contador.Ultima }),
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["epoca"] = nueva, ["renumerados"] = renumerados }),
                    null, null, null, ct, enlace.Empresa, enlace.Sucursal, ahora);
                return Resultado.Correcto(new ResultadoDeEpocaNueva(false, false, anterior, nueva, renumerados));
            },
            cancelacion)).Valor;
}

/// <summary>
/// Época en el central (SPEC-SYN-002 §8.9 punto 2; IT-618, D1). Un lote o latido con la época vigente más uno la adopta: en una transacción propia,
/// con la fila de la sucursal bloqueada primero (el mismo orden que la recepción) y después el enlace, sube la época del enlace, deja lo recibido,
/// lo aplicado y lo purgable de la sucursal en cero (la época nueva empieza en la secuencia 1) y deja bitácora. Una época menor o un salto de dos o
/// más no cambian nada: quien llama responde 409 <c>syn.lote.epoca</c> al comparar con <see cref="VigenteAsync"/>.
/// </summary>
internal static class EpocaDelCentral
{
    public const string AccionDeBitacora = "epoca_nueva";

    /// <summary>Adopta <paramref name="pedida"/> si es la vigente más uno. Dos llamadas a la vez: la segunda ve la época ya adoptada y no hace nada.</summary>
    public static async Task AdoptarSiSigueAsync(IConexionOperacion operacion, IdentidadDelEnlace identidad, int pedida, DateTimeOffset ahora, CancellationToken cancelacion)
    {
        if (pedida != identidad.Epoca + 1)
        {
            return;
        }

        _ = await operacion.EjecutarAsync(
            async ct =>
            {
                var sql = new ComandosSql(operacion);
                _ = await sql.ListarAsync("SELECT epoca FROM syn_estado_sucursal WHERE sucursal_id = @s FOR UPDATE", l => l.GetInt32(0), ct, ("@s", identidad.SucursalId));
                var vigente = (await sql.ListarAsync("SELECT epoca FROM syn_sucursal_enlace WHERE id = @id FOR UPDATE", l => l.GetInt32(0), ct, ("@id", identidad.EnlaceId)))[0];
                if (pedida != vigente + 1)
                {
                    return Resultado.Correcto();
                }

                _ = await sql.EjecutarAsync(
                    "UPDATE syn_sucursal_enlace SET epoca = @nueva, version = version + 1, actualizado_en = @ahora WHERE id = @id",
                    ct, ("@nueva", pedida), ("@ahora", ahora), ("@id", identidad.EnlaceId));
                _ = await sql.EjecutarAsync(
                    "UPDATE syn_estado_sucursal SET epoca = @nueva, recibido_hasta = 0, aplicado_hasta = 0, purgable_hasta = 0, actualizado_en = @ahora WHERE sucursal_id = @s",
                    ct, ("@nueva", pedida), ("@ahora", ahora), ("@s", identidad.SucursalId));
                await EscritorDeBitacora.EscribirAsync(
                    operacion, ReglasDelEnlace.EntidadDeBitacora, identidad.EnlaceId, AccionDeBitacora,
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["epoca"] = vigente }),
                    EscritorDeBitacora.Serializar(new Dictionary<string, object?> { ["epoca"] = pedida }),
                    null, null, null, ct, identidad.EmpresaId, identidad.SucursalId, ahora);
                return Resultado.Correcto();
            },
            cancelacion);
    }

    /// <summary>
    /// La época vigente del enlace, leída con bloqueo compartido DENTRO de la transacción de quien llama y después de bloquear la fila de la sucursal:
    /// así ve una adopción ya confirmada aunque el token se haya verificado antes (el servidor viejo no entra por una ventana).
    /// </summary>
    public static async Task<int> VigenteAsync(ComandosSql sql, IdentidadDelEnlace identidad, CancellationToken ct) =>
        (await sql.ListarAsync("SELECT epoca FROM syn_sucursal_enlace WHERE id = @id FOR SHARE", l => l.GetInt32(0), ct, ("@id", identidad.EnlaceId)))[0];
}
