using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion.Cola;
using Plataforma.Fiscal.Aplicacion.Proveedores;

namespace Plataforma.Fiscal.Aplicacion.Comprobantes;

public sealed record PeticionDeResolver(string? Resultado, string? Uuid, string? Observaciones, int? Version);

/// <summary>
/// <c>POST /comprobantes/{id}/resolver</c> (SPEC-FIS-001 §6.1 punto 8, caso 4): la única puerta manual para un comprobante <c>porConfirmar</c> que pide atención. <c>timbrado</c> exige el folio
/// fiscal, descarga el XML del proveedor del comprobante y lo verifica como cualquier respuesta; <c>noTimbrado</c> declara que una persona comprobó que no existe y lo vuelve a armar. Exige
/// <c>fis.factura.cancelar</c> (en la ruta), observaciones, versión y bitácora. La descarga ocurre antes de bloquear; después se bloquea el comprobante y su entrada y se vuelve a comprobar.
/// </summary>
public sealed class ResolverComprobante(
    ComandosSql sql,
    IReloj reloj,
    IEnumerable<IProveedorTimbrado> proveedores,
    ProcesadorDeCola cola,
    RegistroFiscal registro,
    IGeneradorIdentificador identificadores,
    LecturaDeComprobantes lectura)
{
    public const string Timbrado = "timbrado";
    public const string NoTimbrado = "noTimbrado";
    public const int MaximoDeObservaciones = 500;

    public async Task<Resultado<ComprobanteDto>> ResolverAsync(SesionActual sesion, Guid id, PeticionDeResolver p, CancellationToken ct)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        ArgumentNullException.ThrowIfNull(p);
        var errores = new List<DetalleError>();
        var resultado = p.Resultado;
        if (resultado is not (Timbrado or NoTimbrado))
        {
            errores.Add(new DetalleError("resultado", "Debe ser «timbrado» o «noTimbrado»."));
        }

        var uuid = p.Uuid?.Trim();
        if (resultado == Timbrado && (uuid is null || !Guid.TryParseExact(uuid, "D", out _)))
        {
            errores.Add(new DetalleError("uuid", "Es obligatorio con «timbrado»: el folio fiscal de 36 caracteres."));
        }

        var observaciones = p.Observaciones?.Trim();
        if (string.IsNullOrEmpty(observaciones) || observaciones.Length > MaximoDeObservaciones)
        {
            errores.Add(new DetalleError("observaciones", $"Es obligatorio: qué se comprobó y dónde (hasta {MaximoDeObservaciones} caracteres)."));
        }

        if (p.Version is null)
        {
            errores.Add(new DetalleError("version", "Es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.DatosInvalidos(errores));
        }

        // 1. Sin bloquear: estado y, si se declara timbrado, la descarga (nunca con bloqueos tomados, punto 3).
        var previo = await LeerAsync(sesion, id, bloquear: false, ct);
        if (Comprobar(previo, p.Version!.Value) is { } error)
        {
            return Resultado.Fallo<ComprobanteDto>(error);
        }

        byte[]? descargado = null;
        if (resultado == Timbrado)
        {
            var adaptador = proveedores.FirstOrDefault(x => string.Equals(x.Clave, previo!.Proveedor, StringComparison.Ordinal));
            if (adaptador is null)
            {
                return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.ProveedorNoConfigurado());
            }

            // La descarga no lleva referencia: la llave es la de la empresa de la sesión, nunca la de otra (IT-592).
            ResultadoDeDescarga descarga;
            using (Proveedores.CfdiExpress.EmpresaDeLaLlamada.Fijar(sesion.EmpresaId))
            {
                descarga = await new ProveedorProtegido(adaptador, cola.TiempoMaximo).DescargarAsync(uuid!, TipoDeArchivo.Xml, ct);
            }

            if (descarga is not ResultadoDeDescarga.Archivo archivo)
            {
                return Resultado.Fallo<ComprobanteDto>(ErroresFiscales.NoDescargado(descarga switch
                {
                    ResultadoDeDescarga.NoExiste => "el proveedor dice que no existe.",
                    ResultadoDeDescarga.NoDisponibleAun => "el proveedor aún no lo tiene disponible.",
                    _ => "el proveedor no contestó.",
                }));
            }

            descargado = archivo.Bytes.ToArray();
        }

        // 2. Bloqueados el comprobante y su entrada (mismo orden que la cola), se vuelve a comprobar.
        var actual = await LeerAsync(sesion, id, bloquear: true, ct);
        if (Comprobar(actual, p.Version!.Value) is { } cambio)
        {
            return Resultado.Fallo<ComprobanteDto>(cambio);
        }

        var ahora = Utiles.Truncar(reloj.Ahora);
        if (descargado is not null)
        {
            await cola.ResolverConXmlAsync(actual!.ColaId, sesion.EmpresaId, sesion.SucursalId, id, descargado, uuid!, ahora, ct);
        }
        else
        {
            var rearmado = await cola.ResolverNoTimbradoAsync(actual!.ColaId, sesion.EmpresaId, sesion.SucursalId, id, ahora, ct);
            if (!rearmado.EsCorrecto)
            {
                return Resultado.Fallo<ComprobanteDto>(rearmado.Error!);
            }
        }

        var quedo = (await lectura.ObtenerAsync(sesion.EmpresaId, sesion.SucursalId, id, ct))!;
        var anotado = resultado == NoTimbrado ? NoTimbrado : string.Equals(quedo.Estado, Timbrado, StringComparison.Ordinal) ? Timbrado : "noReconocido";
        _ = await sql.EjecutarAsync(
            "INSERT INTO fis_bitacora (id, empresa_id, sucursal_id, comprobante_id, operacion, resultado, mensaje, referencia, creado_en, creado_por, dispositivo_id) " +
            "VALUES (@id, @e, @s, @c, 'resolver', @r, @m, @ref, @ahora, @u, @d)",
            ct, ("@id", identificadores.Nuevo()), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId), ("@c", id), ("@r", anotado), ("@m", observaciones),
            ("@ref", ReferenciaDeEnvio.De(id).Valor), ("@ahora", ahora), ("@u", sesion.UsuarioId), ("@d", sesion.DispositivoId));
        await registro.BitacoraAsync(
            "fis_comprobante",
            id,
            "resolver",
            new Dictionary<string, object?> { ["estado"] = "porConfirmar", ["version"] = actual.Version },
            new Dictionary<string, object?> { ["resultado"] = anotado, ["uuid"] = resultado == Timbrado ? uuid : null, ["estado"] = quedo.Estado, ["observaciones"] = observaciones },
            ct);
        return Resultado.Correcto(quedo);
    }

    private static ErrorRegla? Comprobar(Fila? f, int version)
    {
        if (f is null)
        {
            return ErroresFiscales.NoExiste("Comprobante");
        }

        if (f.Version != version)
        {
            return ErroresFiscales.VersionObsoleta("Comprobante");
        }

        return f is { Estado: "porConfirmar", RequiereAtencion: true, EstadoCola: "porConfirmar" }
            ? null
            : ErroresFiscales.TransicionNoValida("Solo se resuelve a mano un comprobante por confirmar que pide atención");
    }

    private async Task<Fila?> LeerAsync(SesionActual sesion, Guid id, bool bloquear, CancellationToken ct) =>
        Utiles.Primero(await sql.ListarAsync(
            "SELECT c.estado, c.requiere_atencion, c.version, c.proveedor, q.id, q.estado FROM fis_comprobante c " +
            "JOIN fis_cola q ON q.comprobante_id = c.id AND q.empresa_id = c.empresa_id AND q.sucursal_id = c.sucursal_id AND q.operacion = 'timbrar' " +
            "WHERE c.id = @c AND c.empresa_id = @e AND c.sucursal_id = @s ORDER BY q.secuencia DESC LIMIT 1" + (bloquear ? " FOR UPDATE" : string.Empty),
            l => new Fila(l.GetString(0), l.GetBoolean(1), l.GetInt32(2), l.GetString(3), l.GetGuid(4), l.GetString(5)),
            ct, ("@c", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)));

    private sealed record Fila(string Estado, bool RequiereAtencion, int Version, string Proveedor, Guid ColaId, string EstadoCola);
}
