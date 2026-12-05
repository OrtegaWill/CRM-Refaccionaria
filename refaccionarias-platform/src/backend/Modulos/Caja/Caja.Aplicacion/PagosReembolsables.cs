using Plataforma.Caja.Dominio;
using Plataforma.Compartido;
using Plataforma.Compartido.Datos;
using Plataforma.Core.Contratos;
using Plataforma.Ventas.Contratos;

namespace Plataforma.Caja.Aplicacion;

/// <summary>Un pago original con lo que ya se le devolvió y lo que aún se puede devolver (<c>importe - cambio - reembolsado</c>). Sin nada del esperado del turno.</summary>
public sealed record PagoReembolsableDto(Guid PagoId, string FormaPagoId, string Descripcion, decimal Importe, decimal Cambio, decimal Reembolsado, decimal Reembolsable, Guid TurnoId, string? Referencia);

/// <summary>El turno de quien consulta: si tiene uno abierto y si es de un día anterior (en cuyo caso no se reembolsa hasta cortar).</summary>
public sealed record TurnoActualDto(bool Abierto, bool DeDiaAnterior);

public sealed record PagosReembolsablesDto(IReadOnlyList<PagoReembolsableDto> Pagos, TurnoActualDto TurnoActual);

/// <summary>
/// <c>GET /pos/reembolsos/pagos-reembolsables?documentoTipo&amp;documentoId</c> (SPEC-VEN-003 §5.1; <c>fin.abono</c> para la reversa de un abono, SPEC-FIN-001 §5.1): lo que la terminal muestra para armar <c>reembolsos</c>. Solo lectura, de la empresa y la
/// sucursal de la sesión (un documento ajeno es 404), sin el efectivo esperado ni montos del corte (corte ciego).
/// </summary>
public sealed class ConsultarPagosReembolsables(IConexionOperacion operacion, ComandosSql sql, IConsultaDeDocumentos documentos, RegistroDePagos pagos, AccesoATurnos acceso, IFormasDePago formas)
{
    public Task<Resultado<PagosReembolsablesDto>> ObtenerAsync(SesionActual sesion, string? documentoTipo, Guid? documentoId, CancellationToken cancelacion)
    {
        ArgumentNullException.ThrowIfNull(sesion);
        var errores = new List<DetalleError>();
        if (documentoTipo is not (RegistroDePagos.DocumentoDeVenta or CobrarAnticipos.DocumentoDeAnticipo or CobrarAbonos.DocumentoDeAbono))
        {
            errores.Add(new DetalleError("documentoTipo", "Debe ser ven.documento, ven.anticipo o fin.abono."));
        }

        if (documentoId is null || documentoId == Guid.Empty)
        {
            errores.Add(new DetalleError("documentoId", "Es obligatorio."));
        }

        if (errores.Count > 0)
        {
            return Task.FromResult(Resultado.Fallo<PagosReembolsablesDto>(ErroresCaja.DatosInvalidos(errores)));
        }

        return operacion.EjecutarAsync(
            async ct =>
            {
                var id = documentoId!.Value;
                // Un anticipo y un abono solo nacen con sus pagos en caja (POS es quien los recibe): sin pagos en esta empresa y sucursal, aquí no existen (IT-283).
                var esAnticipo = documentoTipo is CobrarAnticipos.DocumentoDeAnticipo or CobrarAbonos.DocumentoDeAbono;
                if (!esAnticipo && await documentos.ObtenerAsync(id, ct) is null)
                {
                    return Resultado.Fallo<PagosReembolsablesDto>(ErroresCaja.NoExiste());
                }

                var originales = await pagos.DeDocumentoAsync(sesion, documentoTipo!, id, ct);

                if (esAnticipo && originales.Count == 0)
                {
                    return Resultado.Fallo<PagosReembolsablesDto>(ErroresCaja.NoExiste());
                }

                var devuelto = (await sql.ListarAsync(
                    "SELECT c.compensa_a_id, SUM(-c.importe) FROM pos_pago c JOIN pos_pago o ON o.id = c.compensa_a_id WHERE o.pagado_tipo = @t AND o.pagado_id = @d AND c.importe < 0 AND c.empresa_id = @e AND c.sucursal_id = @s GROUP BY c.compensa_a_id",
                    l => (Pago: l.GetGuid(0), Suma: l.GetDecimal(1)), ct, ("@t", documentoTipo), ("@d", id), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId)))
                    .ToDictionary(x => x.Pago, x => x.Suma);
                var lista = new List<PagoReembolsableDto>(originales.Count);
                foreach (var p in originales)
                {
                    var reembolsado = devuelto.GetValueOrDefault(p.Id);
                    var forma = await formas.ObtenerAsync(sesion.EmpresaId, p.FormaPagoId, ct);
                    lista.Add(new PagoReembolsableDto(
                        p.Id, p.FormaPagoId, forma?.Descripcion ?? p.FormaPagoId, p.Importe + 0.00m, p.Cambio + 0.00m, reembolsado + 0.00m, Math.Max(0m, p.Importe - p.Cambio - reembolsado) + 0.00m, p.TurnoId, p.Referencia));
                }

                var ids = await sql.ListarAsync(
                    "SELECT id FROM pos_turno WHERE usuario_abierto_id = @u AND empresa_id = @e AND sucursal_id = @s", l => l.GetGuid(0), ct, ("@u", sesion.UsuarioId), ("@e", sesion.EmpresaId), ("@s", sesion.SucursalId));
                var turno = ids.Count > 0 ? await acceso.LeerAsync(sesion, ids[0], null, ct) : null;
                var abierto = turno is not null && turno.Estado == "abierto" && turno.UsuarioId == sesion.UsuarioId;
                var anterior = abierto && await acceso.DeDiaAnteriorAsync(turno!.AbiertoEn, ct);
                return Resultado.Correcto(new PagosReembolsablesDto(lista, new TurnoActualDto(abierto, anterior)));
            },
            cancelacion);
    }
}
