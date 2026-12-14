using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Plataforma.Compartido.Modulos;
using Plataforma.Compartido.Rutas;
using Plataforma.Core.Contratos;
using Plataforma.Fiscal.Aplicacion;
using Plataforma.Fiscal.Aplicacion.Comprobantes;
using Plataforma.Fiscal.Aplicacion.Globales;
using Plataforma.Fiscal.Aplicacion.Impresion;
using Plataforma.Fiscal.Aplicacion.NotasDeCredito;
using Plataforma.Fiscal.Contratos;

namespace Plataforma.Fiscal.Api;

/// <summary>
/// Rutas de configuración y de comprobantes de FIS (SPEC-FIS-001 §6.1 punto 6). Ninguna acepta empresa ni sucursal, no existe <c>DELETE</c>, toda escritura es idempotente y todas responden
/// <c>Cache-Control: no-store</c>. Ninguna respuesta lleva llave, contraseña ni credencial (punto 14).
/// </summary>
internal static class RutasDeFiscal
{
    public static void Mapear(IEndpointRouteBuilder raiz)
    {
        var limite = new RequestSizeLimitAttribute(RespuestasApi.LimiteDeCuerpo);
        var limiteDeArchivos = new RequestSizeLimitAttribute((3 * AdministrarCertificados.MaximoDeArchivo) + 4096);
        var grupo = raiz.MapGroup(string.Empty).AddEndpointFilter(async (contexto, siguiente) =>
        {
            contexto.HttpContext.Response.Headers.CacheControl = "no-store";
            return await siguiente(contexto);
        });
        const string Emisor = PermisosDeFiscal.EmisorAdministrar;
        const string Claves = PermisosDeFiscal.ClaveAdministrar;

        // Revisar antes de facturar (punto 6): solo lectura, sin idempotencia porque no escribe.
        grupo.MapPost("/comprobantes/revisar", async (HttpContext http, IContextoOperacion c, SolicitarComprobante caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeRevision>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.RevisarAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(PermisosDeFiscal.FacturaEmitir).WithMetadata(limite);

        // Facturar (punto 6): 201 en pendiente sin esperar al proveedor; 200 si ya existía para el mismo receptor; 409 BR-FIS-002 si lo ampara otro.
        grupo.MapPost("/comprobantes", async (HttpContext http, IContextoOperacion c, SolicitarComprobante caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeComprobante>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.SolicitarAsync(c.SesionRequerida, p, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo == ErroresFiscales.CodigoYaAmparado
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            return r.Valor.YaExistia
                ? RespuestasApi.Json(new { yaExistia = true, comprobante = r.Valor.Comprobante })
                : RespuestasApi.Creado($"/api/v1/fis/comprobantes/{r.Valor.Comprobante.Id}", r.Valor.Comprobante);
        }).ConPermiso(PermisosDeFiscal.FacturaEmitir).Idempotente().WithMetadata(limite);

        // Factura consolidada (SPEC-VEN-004 §5, IT-613): 201 en pendiente; 200 si ya existía con los mismos documentos; 409 BR-FIS-002 si alguno ya está facturado.
        grupo.MapPost("/comprobantes/consolidado", async (HttpContext http, IContextoOperacion c, SolicitarComprobante caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeConsolidado>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.SolicitarConsolidadoAsync(c.SesionRequerida, p, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo is ErroresFiscales.CodigoYaAmparado or ErroresFiscales.CodigoComprobanteYaRegistrado
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            return r.Valor.YaExistia
                ? RespuestasApi.Json(new { yaExistia = true, comprobante = r.Valor.Comprobante })
                : RespuestasApi.Creado($"/api/v1/fis/comprobantes/{r.Valor.Comprobante.Id}", r.Valor.Comprobante);
        }).ConPermiso(PermisosDeFiscal.FacturaEmitir).Idempotente().WithMetadata(limite);

        // Descartar (punto 6): retira de la cola lo que consta que no se envió y libera la venta.
        grupo.MapPost("/comprobantes/{id:guid}/descartar", async (Guid id, HttpContext http, IContextoOperacion c, DescartarComprobante caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeDescarte>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.DescartarAsync(c.SesionRequerida, id, p, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo is ErroresFiscales.CodigoYaEnviado or ErroresFiscales.CodigoTransicionNoValida
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            return RespuestasApi.Json(r.Valor);
        }).ConPermiso(PermisosDeFiscal.FacturaEmitir).Idempotente().WithMetadata(limite);

        // Volver a emitir la nota de crédito (enmienda de DEC-195): 201 con el egreso nuevo en pendiente; nunca llama al proveedor ni se repite sola.
        grupo.MapPost("/comprobantes/{id:guid}/reintentar", async (Guid id, HttpContext http, IContextoOperacion c, ReintentarNotaDeCredito caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeReintento>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.ReintentarAsync(c.SesionRequerida, id, p, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo is ErroresFiscales.CodigoTransicionNoValida or ErroresFiscales.CodigoNotaYaReintentada or ErroresFiscales.CodigoNotaYaViva
                    or ErroresFiscales.CodigoComprobanteYaRegistrado
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            return r.Valor.YaExistia
                ? RespuestasApi.Json(new { yaExistia = true, comprobante = r.Valor.Comprobante })
                : RespuestasApi.Creado($"/api/v1/fis/comprobantes/{r.Valor.Comprobante.Id}", r.Valor.Comprobante);
        }).ConPermiso(PermisosDeFiscal.FacturaEmitir).Idempotente().WithMetadata(limite);

        // Verificar (punto 6): consulta al proveedor un comprobante incierto; nunca envía.
        grupo.MapPost("/comprobantes/{id:guid}/verificar", async (Guid id, HttpContext http, IContextoOperacion c, VerificarComprobante caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeVerificacion>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.VerificarAsync(c.SesionRequerida, id, p, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo is ErroresFiscales.CodigoYaEnviado or ErroresFiscales.CodigoTransicionNoValida
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            return RespuestasApi.Json(r.Valor);
        }).ConPermiso(PermisosDeFiscal.FacturaCancelar).Idempotente().WithMetadata(limite);

        // Resolver a mano un comprobante por confirmar que pide atención (punto 8, caso 4): la única puerta manual.
        grupo.MapPost("/comprobantes/{id:guid}/resolver", async (Guid id, HttpContext http, IContextoOperacion c, ResolverComprobante caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeResolver>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.ResolverAsync(c.SesionRequerida, id, p, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo == ErroresFiscales.CodigoTransicionNoValida
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            return RespuestasApi.Json(r.Valor);
        }).ConPermiso(PermisosDeFiscal.FacturaCancelar).Idempotente().WithMetadata(limite);

        // Cancelar (punto 13): motivo 02 o 03; pasa a cancelacionEnProceso y la cola cancela después. 428 sobre el límite del rol.
        grupo.MapPost("/comprobantes/{id:guid}/cancelar", async (Guid id, HttpContext http, IContextoOperacion c, CancelarComprobante caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeCancelacion>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.CancelarAsync(c.SesionRequerida, id, p, ct);
            return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : ErrorDeCancelacion(http, r.Error!);
        }).ConPermiso(PermisosDeFiscal.FacturaCancelar).Idempotente().WithMetadata(limite);

        // Corregir y sustituir (punto 13, motivo 01): 201 con el sustituto en pendiente; el original no se toca hasta que el sustituto se timbra.
        grupo.MapPost("/comprobantes/{id:guid}/sustituir", async (Guid id, HttpContext http, IContextoOperacion c, SustituirComprobante caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeSustitucion>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.SustituirAsync(c.SesionRequerida, id, p, ct);
            if (!r.EsCorrecto)
            {
                return ErrorDeCancelacion(http, r.Error!);
            }

            return r.Valor.YaExistia
                ? RespuestasApi.Json(new { yaExistia = true, comprobante = r.Valor.Comprobante })
                : RespuestasApi.Creado($"/api/v1/fis/comprobantes/{r.Valor.Comprobante.Id}", r.Valor.Comprobante);
        }).ConPermiso(PermisosDeFiscal.FacturaCancelar).Idempotente().WithMetadata(limite);

        const string Consultar = PermisosDeFiscal.ComprobanteConsultar;

        // Consultas y descarga (punto 6): solo lo de la empresa y la sucursal de la sesión.
        grupo.MapGet("/comprobantes", async (HttpContext http, IContextoOperacion c, LecturaDeComprobantes lectura, CancellationToken ct) =>
        {
            var tipo = ParametrosDeConsulta.Texto(http, "tipo");
            var estado = ParametrosDeConsulta.Texto(http, "estado");
            if (!RespuestasApi.TryLeerPagina(http, out var pagina)
                || !ParametrosDeConsulta.TryBooleano(http, "requiereAtencion", out var atencion)
                || !ParametrosDeConsulta.TryBooleano(http, "reintentable", out var reintentable)
                || !TryLimite(http, "desde", out var desde, out var desdeDia)
                || !TryLimite(http, "hasta", out var hasta, out var hastaDia)
                || !ParametrosDeConsulta.TryGuid(http, "documentoId", out var documento)
                || !ParametrosDeConsulta.TryGuid(http, "terceroId", out var tercero)
                || (tipo is not null && !FiltroDeComprobantes.Tipos.Contains(tipo, StringComparer.Ordinal))
                || (estado is not null && !FiltroDeComprobantes.Estados.Contains(estado, StringComparer.Ordinal)))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var filtro = new FiltroDeComprobantes(ParametrosDeConsulta.Texto(http, "q"), tipo, estado, atencion, desde, hasta, documento, tercero) { DesdeDia = desdeDia, HastaDia = hastaDia, Reintentable = reintentable };
            return RespuestasApi.Json(await lectura.ListarAsync(c.SesionRequerida.EmpresaId, c.SesionRequerida.SucursalId, filtro, pagina, ct));
        }).ConPermiso(Consultar).LecturaHistorica();

        grupo.MapGet("/comprobantes/{id:guid}", async (Guid id, HttpContext http, IContextoOperacion c, LecturaDeComprobantes lectura, CancellationToken ct) =>
            await lectura.ObtenerAsync(c.SesionRequerida.EmpresaId, c.SesionRequerida.SucursalId, id, ct) is { } comprobante
                ? RespuestasApi.Json(comprobante)
                : RespuestasApi.ErrorDeRegla(http, ErroresFiscales.NoExiste("Comprobante"))).ConPermiso(Consultar).LecturaHistorica();

        grupo.MapGet("/comprobantes/{id:guid}/xml", async (Guid id, HttpContext http, IContextoOperacion c, LecturaDeComprobantes lectura, CancellationToken ct) =>
        {
            var r = await lectura.XmlAsync(c.SesionRequerida.EmpresaId, c.SesionRequerida.SucursalId, id, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo == ErroresFiscales.CodigoSinTimbrar
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            http.Response.Headers.XContentTypeOptions = "nosniff";
            return Results.File(r.Valor.Contenido, "application/xml", $"{r.Valor.Uuid}.xml");
        }).ConPermiso(Consultar).LecturaHistorica();

        // Representación impresa (punto 16): del XML timbrado, al pedirla; en línea para imprimir o descargar en la PC.
        grupo.MapGet("/comprobantes/{id:guid}/pdf", async (Guid id, HttpContext http, IContextoOperacion c, ImprimirComprobante caso, CancellationToken ct) =>
        {
            var r = await caso.GenerarAsync(c.SesionRequerida.EmpresaId, c.SesionRequerida.SucursalId, id, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo == ErroresFiscales.CodigoSinTimbrar
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            http.Response.Headers.XContentTypeOptions = "nosniff";
            http.Response.Headers.ContentDisposition = $"inline; filename=\"{r.Valor.Uuid}.pdf\"";
            return Results.Bytes(r.Valor.Contenido, "application/pdf");
        }).ConPermiso(Consultar).LecturaHistorica();

        grupo.MapGet("/documentos/{documentoId:guid}", async (Guid documentoId, IContextoOperacion c, LecturaDeComprobantes lectura, CancellationToken ct) =>
            RespuestasApi.Json(await lectura.EstadoDeDocumentoAsync(c.SesionRequerida.EmpresaId, c.SesionRequerida.SucursalId, documentoId, ct))).ConPermiso(Consultar).LecturaHistorica();

        // Factura global y ventas sin comprobante (punto 12): solo de la sucursal de la sesión.
        const string Global = PermisosDeFiscal.GlobalEmitir;
        grupo.MapGet("/globales/propuesta", async (HttpContext http, IContextoOperacion c, FacturaGlobal caso, CancellationToken ct) =>
        {
            if (!TryPeriodo(http, out var desde, out var hasta))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.PropuestaAsync(c.SesionRequerida, desde, hasta, ct);
            return r.EsCorrecto ? RespuestasApi.Json(r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Global);

        grupo.MapPost("/globales", async (HttpContext http, IContextoOperacion c, FacturaGlobal caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeGlobal>(http, ct);
            if (p is null)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var r = await caso.EmitirAsync(c.SesionRequerida, p, ct);
            if (!r.EsCorrecto)
            {
                return r.Error!.Codigo == ErroresDeGlobal.CodigoPropuestaDesactualizada
                    ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, r.Error)
                    : RespuestasApi.ErrorDeRegla(http, r.Error);
            }

            var cuerpo = new { globalId = r.Valor.GlobalId, yaExistia = r.Valor.YaExistia, partes = r.Valor.Partes };
            return r.Valor.YaExistia ? RespuestasApi.Json(cuerpo) : RespuestasApi.Creado($"/api/v1/fis/comprobantes/{r.Valor.GlobalId}", cuerpo);
        }).ConPermiso(Global).Idempotente().WithMetadata(limite);

        grupo.MapGet("/globales", async (HttpContext http, IContextoOperacion c, LecturaDeComprobantes lectura, CancellationToken ct) =>
        {
            if (!RespuestasApi.TryLeerPagina(http, out var pagina))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var filtro = new FiltroDeComprobantes(null, FacturaGlobal.Tipo, null, null, null, null, null, null);
            return RespuestasApi.Json(await lectura.ListarAsync(c.SesionRequerida.EmpresaId, c.SesionRequerida.SucursalId, filtro, pagina, ct));
        }).ConPermiso(Global).LecturaHistorica();

        grupo.MapGet("/documentos-sin-comprobante", async (HttpContext http, IContextoOperacion c, FacturaGlobal caso, CancellationToken ct) =>
            TryPeriodo(http, out var desde, out var hasta)
                ? RespuestasApi.Json(new { datos = await caso.SinComprobanteAsync(c.SesionRequerida, desde, hasta, ct) })
                : RespuestasApi.PeticionMalFormada(http)).ConPermiso(Global);

        // Cola detenida (punto 8, «Avisos»): quitar la detención después de corregir la causa.
        grupo.MapPost("/cola/reanudar", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeVersion>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.ReanudarColaAsync(c.SesionRequerida, p.Version, ct));
        }).ConPermiso(Emisor).Idempotente().WithMetadata(limite);

        grupo.MapGet("/cola", async (HttpContext http, IContextoOperacion c, LecturaDeComprobantes lectura, CancellationToken ct) =>
            RespuestasApi.TryLeerPagina(http, out var pagina)
                ? RespuestasApi.Json(await lectura.ColaAsync(c.SesionRequerida.EmpresaId, c.SesionRequerida.SucursalId, pagina, ct))
                : RespuestasApi.PeticionMalFormada(http)).ConPermiso(Consultar);

        grupo.MapGet("/emisor", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida.EmpresaId, ct))).ConPermiso(Emisor);

        grupo.MapPut("/emisor", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeEmisor>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Emisor).Idempotente().WithMetadata(limite);

        grupo.MapGet("/sucursal", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerSucursalAsync(c.SesionRequerida, ct))).ConPermiso(Emisor);

        grupo.MapPut("/sucursal", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeSucursalFiscal>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarSucursalAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Emisor).Idempotente().WithMetadata(limite);

        // Credencial del proveedor (SPEC-FIS-002 §5.2): solo escritura; probar no timbra, no guarda y no lleva clave de idempotencia (repetirla debe probar de nuevo).
        grupo.MapPut("/emisor/proveedor", async (HttpContext http, IContextoOperacion c, Plataforma.Fiscal.Aplicacion.Proveedores.AdministrarProveedor caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<Plataforma.Fiscal.Aplicacion.Proveedores.PeticionDeProveedor>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Emisor).Idempotente().WithMetadata(limite);

        grupo.MapPost("/emisor/proveedor/probar", async (HttpContext http, IContextoOperacion c, Plataforma.Fiscal.Aplicacion.Proveedores.AdministrarProveedor caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<Plataforma.Fiscal.Aplicacion.Proveedores.PeticionDePrueba>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.ProbarAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Emisor).WithMetadata(limite);

        grupo.MapGet("/emisor/certificados", async (HttpContext http, IContextoOperacion c, AdministrarCertificados caso, CancellationToken ct) =>
            RespuestasApi.Json(new { datos = await caso.ListarAsync(c.SesionRequerida.EmpresaId, ct) })).ConPermiso(Emisor);

        grupo.MapPost("/emisor/certificados", async (HttpContext http, IContextoOperacion c, AdministrarCertificados caso, CancellationToken ct) =>
        {
            if (!http.Request.HasFormContentType)
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            var forma = await http.Request.ReadFormAsync(ct);
            var cer = await LeerArchivoAsync(forma.Files.GetFile("cer"), ct);
            var llave = await LeerArchivoAsync(forma.Files.GetFile("key"), ct);
            var esDeSello = string.Equals(forma["esDeSello"].ToString(), "true", StringComparison.OrdinalIgnoreCase);
            var r = await caso.RegistrarAsync(c.SesionRequerida, cer, llave, forma["contrasena"].ToString(), esDeSello, ct);
            return r.EsCorrecto ? RespuestasApi.Creado($"/api/v1/fis/emisor/certificados/{r.Valor.Id}", r.Valor) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Emisor).Idempotente().WithMetadata(limiteDeArchivos).DisableAntiforgery();

        grupo.MapPost("/emisor/certificados/{id:guid}/retirar", async (Guid id, HttpContext http, IContextoOperacion c, AdministrarCertificados caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeVersion>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.RetirarAsync(c.SesionRequerida, id, p.Version, ct));
        }).ConPermiso(Emisor).Idempotente().WithMetadata(limite);

        grupo.MapGet("/preparacion", async (HttpContext http, IContextoOperacion c, AdministrarEmisor caso, AvisosDeGlobal avisos, Plataforma.Fiscal.Aplicacion.Cola.AvisosDeCola deCola, ApoyoFiscal apoyo, CancellationToken ct) =>
        {
            if (await apoyo.ExigirAlgunoAsync(ct) is { } sinPermiso)
            {
                return RespuestasApi.ErrorDeRegla(http, sinPermiso);
            }

            var sesion = c.SesionRequerida;
            var preparacion = await caso.PrepararAsync(sesion, ct);
            return RespuestasApi.Json(preparacion with
            {
                CertificadoAlertaDias = await deCola.UmbralDeCertificadoAsync(sesion.SucursalId, ct),
                Avisos = [.. await avisos.DeSucursalAsync(sesion.EmpresaId, sesion.SucursalId, ct), .. await deCola.DeSucursalAsync(sesion.EmpresaId, sesion.SucursalId, ct)],
            });
        }).ConSesion();

        grupo.MapGet("/catalogos", async (HttpContext http, ConsultarCatalogos caso, CancellationToken ct) => RespuestasApi.Respuesta(http, await caso.ResumenAsync(ct))).ConSesion();

        grupo.MapGet("/catalogos/{catalogo}", async (string catalogo, HttpContext http, ConsultarCatalogos caso, CancellationToken ct) =>
        {
            if (!RespuestasApi.TryLeerPagina(http, out var pagina) || !TryLeerDia(http, "vigenteEn", out var vigenteEn))
            {
                return RespuestasApi.PeticionMalFormada(http);
            }

            return RespuestasApi.Respuesta(http, await caso.BuscarAsync(catalogo, ParametrosDeConsulta.Texto(http, "q"), vigenteEn, pagina, ct));
        }).ConSesion();

        grupo.MapGet("/claves-concepto", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
            RespuestasApi.Json(new { datos = await caso.ListarClavesAsync(c.SesionRequerida.EmpresaId, ct) })).ConPermiso(Claves);

        grupo.MapPut("/claves-concepto", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeClaveConcepto>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarClaveAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Claves).Idempotente().WithMetadata(limite);

        grupo.MapGet("/claves-concepto/faltantes", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
        {
            var r = await caso.FaltantesAsync(c.SesionRequerida.EmpresaId, ct);
            return r.EsCorrecto ? RespuestasApi.Json(new { faltantes = r.Valor }) : RespuestasApi.ErrorDeRegla(http, r.Error!);
        }).ConPermiso(Claves);

        grupo.MapGet("/unidades", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
            RespuestasApi.Json(new { datos = await caso.ListarUnidadesAsync(c.SesionRequerida.EmpresaId, ct) })).ConPermiso(Claves);

        grupo.MapPut("/unidades", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeUnidad>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarUnidadAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Claves).Idempotente().WithMetadata(limite);

        grupo.MapGet("/impuestos", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
            RespuestasApi.Json(new { datos = await caso.ListarImpuestosAsync(c.SesionRequerida.EmpresaId, ct) })).ConPermiso(Claves);

        grupo.MapPut("/impuestos", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeImpuesto>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarImpuestoAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Claves).Idempotente().WithMetadata(limite);

        grupo.MapGet("/formas-pago", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
            RespuestasApi.Json(new { datos = await caso.ListarFormasAsync(c.SesionRequerida.EmpresaId, ct) })).ConPermiso(Claves);

        grupo.MapPut("/formas-pago", async (HttpContext http, IContextoOperacion c, AdministrarClaves caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeFormaPago>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarFormaAsync(c.SesionRequerida, p, ct));
        }).ConPermiso(Claves).Idempotente().WithMetadata(limite);

        grupo.MapGet("/receptores/{terceroId:guid}", async (Guid terceroId, HttpContext http, IContextoOperacion c, AdministrarReceptores caso, CancellationToken ct) =>
            RespuestasApi.Respuesta(http, await caso.ObtenerAsync(c.SesionRequerida.EmpresaId, terceroId, ct))).ConPermiso(PermisosDeFiscal.FacturaEmitir);

        grupo.MapPut("/receptores/{terceroId:guid}", async (Guid terceroId, HttpContext http, IContextoOperacion c, AdministrarReceptores caso, CancellationToken ct) =>
        {
            var p = await RespuestasApi.LeerAsync<PeticionDeReceptor>(http, ct);
            return p is null ? RespuestasApi.PeticionMalFormada(http) : RespuestasApi.Respuesta(http, await caso.GuardarAsync(c.SesionRequerida, terceroId, p, ct));
        }).ConPermiso(PermisosDeFiscal.FacturaEmitir).Idempotente().WithMetadata(limite);
    }

    /// <summary>Una fecha de calendario <c>AAAA-MM-DD</c>; ausente es válida, ilegible no.</summary>
    private static bool TryLeerDia(HttpContext http, string nombre, out DateOnly? valor)
    {
        valor = null;
        var texto = ParametrosDeConsulta.Texto(http, nombre);
        if (texto is null)
        {
            return true;
        }

        if (!DateOnly.TryParseExact(texto, "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var dia))
        {
            return false;
        }

        valor = dia;
        return true;
    }

    /// <summary>Lee el archivo en memoria, sin tocar el disco. Más de 64 KB se trata como vacío: el caso de uso responde 422 (punto 14).</summary>
    private static async Task<byte[]> LeerArchivoAsync(IFormFile? archivo, CancellationToken cancelacion)
    {
        if (archivo is null || archivo.Length == 0 || archivo.Length > AdministrarCertificados.MaximoDeArchivo)
        {
            return archivo is { Length: > AdministrarCertificados.MaximoDeArchivo } ? new byte[AdministrarCertificados.MaximoDeArchivo + 1] : [];
        }

        using var memoria = new MemoryStream();
        await archivo.CopyToAsync(memoria, cancelacion);
        return memoria.ToArray();
    }

    /// <summary>Un límite de <c>GET /comprobantes</c>: día <c>AAAA-MM-DD</c> de la zona de la sucursal, o un instante.</summary>
    private static bool TryLimite(HttpContext http, string nombre, out DateTimeOffset? instante, out DateOnly? dia)
    {
        instante = null;
        dia = null;
        if (DateOnly.TryParseExact(ParametrosDeConsulta.Texto(http, nombre), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out var d))
        {
            dia = d;
            return d < DateOnly.MaxValue;
        }

        return ParametrosDeConsulta.TryFecha(http, nombre, out instante);
    }

    /// <summary><c>desde</c> y <c>hasta</c> obligatorios, como días <c>AAAA-MM-DD</c> de la zona de la sucursal, y en orden.</summary>
    private static bool TryPeriodo(HttpContext http, out DateOnly desde, out DateOnly hasta)
    {
        hasta = default;
        return DateOnly.TryParseExact(ParametrosDeConsulta.Texto(http, "desde"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out desde)
            && DateOnly.TryParseExact(ParametrosDeConsulta.Texto(http, "hasta"), "yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture, System.Globalization.DateTimeStyles.None, out hasta)
            && desde <= hasta;
    }

    /// <summary>409 para el estado que no admite la acción y el identificador repetido (punto 6); lo demás, como cualquier error de regla.</summary>
    private static IResult ErrorDeCancelacion(HttpContext http, Plataforma.Compartido.ErrorRegla error) =>
        error.Codigo is ErroresFiscales.CodigoTransicionNoValida or ErroresFiscales.CodigoComprobanteYaRegistrado
            ? RespuestasApi.Error(http, StatusCodes.Status409Conflict, RespuestasApi.TipoConflicto, error)
            : RespuestasApi.ErrorDeRegla(http, error);
}

public sealed record PeticionDeVersion(int? Version);
