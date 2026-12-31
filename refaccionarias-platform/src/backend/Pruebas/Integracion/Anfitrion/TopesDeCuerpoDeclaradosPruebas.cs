using System.Net;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using Microsoft.AspNetCore.Http.Metadata;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Plataforma.Compartido.Modulos;
using Plataforma.Pruebas.Integracion.Base;
using Plataforma.Pruebas.Integracion.Core;
using Plataforma.Pruebas.Integracion.Sincronizacion.Central;
using Xunit;

namespace Plataforma.Pruebas.Integracion.Anfitrion;

/// <summary>
/// IT-1098 (ADR-011; SPEC-CORE-002 §5.1): inventario del tope de cuerpo de TODA ruta de escritura (POST, PUT, PATCH, DELETE) de la sucursal y del central, contra una tabla literal
/// de esta prueba (L4: los bytes están escritos aquí, no leídos del código), y corte en 413 por módulo. Una ruta nueva sin fila, o con otro tope, hace fallar la prueba con su nombre.
/// <c>Sin</c> = la ruta no declara tope: solo la acota el 1 MB del middleware de idempotencia si lleva <c>Idempotency-Key</c>; sin ella queda con el máximo por omisión del servidor web.
/// El 413 por módulo se prueba en el servidor de pruebas, donde el que corta es el middleware de idempotencia con el tope declarado de la ruta (el servidor de pruebas no aplica
/// <c>RequestSizeLimit</c>; el corte de Kestrel de las rutas del portal lo prueban <c>TopesDeCuerpoConKestrelPruebas</c> y las demás del central). Datos ficticios.
/// </summary>
public sealed class TopesDeCuerpoDeclaradosPruebas(MySqlDesechable mysql) : PruebaDeIntegracion(mysql)
{
    private const long Sin = -1;
    private const long K16 = 16 * 1024;
    private const long K1 = 1024;
    private const long K4 = 4 * 1024;
    private const long K8 = 8 * 1024;
    private const long K64 = 64 * 1024;
    private const long K256 = 256 * 1024;
    private const long K512 = 512 * 1024;
    private const long M1 = 1024 * 1024;

    private static readonly string[] Escrituras = ["POST", "PUT", "PATCH", "DELETE"];
    private static readonly JsonSerializerOptions SinEscapar = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    /// <summary>Anfitrión de sucursal: ruta de escritura a bytes declarados (<see cref="Sin"/> si no declara).</summary>
    private static readonly Dictionary<string, long> TablaDeSucursal = new(StringComparer.Ordinal)
    {
        ["DELETE /api/v1/core/sesiones"] = K64,
        ["DELETE /api/v1/core/usuarios/{id:guid}/asignaciones/{asignacionId:guid}"] = K64,
        ["DELETE /api/v1/pos/ventas-espera/{id:guid}"] = K64,
        ["DELETE /api/v1/syn/dispositivos/{id:guid}/codigo"] = K16,
        ["DELETE /api/v1/tal/ordenes/{id:guid}/lineas/{lineaId:guid}"] = K64,
        ["DELETE /api/v1/tal/recepciones-borrador/{id:guid}"] = K64,
        ["DELETE /api/v1/ter/terceros/{id:guid}/contactos/{contactoId:guid}"] = K64,
        ["DELETE /api/v1/ter/terceros/{id:guid}/direcciones/{direccionId:guid}"] = K64,
        ["DELETE /api/v1/ter/terceros/{id:guid}/roles/{rol}"] = K64,
        ["PATCH /api/v1/syn/dispositivos/{id:guid}"] = K16,
        ["POST /api/v1/aut/aplicaciones"] = K64,
        ["POST /api/v1/aut/aplicaciones/{id:guid}/revisar"] = K64,
        ["POST /api/v1/aut/numeros-alternos"] = K64,
        ["POST /api/v1/aut/referencias-cruzadas"] = K64,
        ["POST /api/v1/aut/versiones"] = 16777216,
        ["POST /api/v1/aut/versiones/{id:guid}/activar"] = K64,
        ["POST /api/v1/aut/versiones/{id:guid}/descartar"] = K64,
        ["POST /api/v1/aut/vinculos"] = K64,
        ["POST /api/v1/cat/categorias"] = K64,
        ["POST /api/v1/cat/conceptos"] = K64,
        ["POST /api/v1/cat/conceptos/alta-urgente"] = K64,
        ["POST /api/v1/cat/conceptos/{id:guid}/desactivar"] = K64,
        ["POST /api/v1/cat/conceptos/{id:guid}/equivalencias"] = K64,
        ["POST /api/v1/cat/conceptos/{id:guid}/reactivar"] = K64,
        ["POST /api/v1/cat/importaciones"] = 5246976,
        ["POST /api/v1/cat/impuestos"] = K64,
        ["POST /api/v1/cat/listas-precio"] = K64,
        ["POST /api/v1/cat/marcas"] = K64,
        ["POST /api/v1/cat/precios"] = K64,
        ["POST /api/v1/cat/precios-sucursal"] = K64,
        ["POST /api/v1/cat/precios-sucursal/{id:guid}/cancelar"] = K64,
        ["POST /api/v1/cat/precios/cambio-masivo"] = K64,
        ["POST /api/v1/cat/precios/{id:guid}/cancelar"] = K64,
        ["POST /api/v1/cat/unidades"] = K64,
        ["POST /api/v1/com/compras"] = M1,
        ["POST /api/v1/com/compras/{id:guid}/cancelar"] = K64,
        ["POST /api/v1/com/compras/{id:guid}/cerrar"] = K64,
        ["POST /api/v1/com/compras/{id:guid}/recepciones"] = M1,
        ["POST /api/v1/com/cotizaciones-proveedor"] = M1,
        ["POST /api/v1/com/cotizaciones-proveedor/{id:guid}/descartar"] = K64,
        ["POST /api/v1/com/devoluciones"] = M1,
        ["POST /api/v1/com/documentos-proveedor"] = K64,
        ["POST /api/v1/com/documentos-proveedor/{id:guid}/cancelar"] = K64,
        ["POST /api/v1/com/ordenes"] = M1,
        ["POST /api/v1/com/ordenes/{id:guid}/cancelar"] = K64,
        ["POST /api/v1/com/ordenes/{id:guid}/cerrar"] = K64,
        ["POST /api/v1/com/ordenes/{id:guid}/confirmar"] = K64,
        ["POST /api/v1/com/ordenes/{id:guid}/enviar"] = K64,
        ["POST /api/v1/com/productos-proveedor"] = K64,
        ["POST /api/v1/com/recepciones/{id:guid}/corregir"] = M1,
        ["POST /api/v1/com/requisiciones"] = M1,
        ["POST /api/v1/com/requisiciones/{id:guid}/cancelar"] = K64,
        ["POST /api/v1/com/requisiciones/{id:guid}/rechazar"] = K64,
        ["POST /api/v1/core/archivos"] = 105906176,
        ["POST /api/v1/core/autorizaciones/{id:guid}/aprobar"] = K64,
        ["POST /api/v1/core/autorizaciones/{id:guid}/rechazar"] = K64,
        ["POST /api/v1/core/avisos/leer-todos"] = K64,
        ["POST /api/v1/core/avisos/{id:guid}/leer"] = K64,
        ["POST /api/v1/core/catalogos/{nombre}"] = K64,
        ["POST /api/v1/core/empresas"] = K64,
        ["POST /api/v1/core/licencia"] = M1 + K64,
        ["POST /api/v1/core/licencia/comprobar"] = M1 + K64,
        ["POST /api/v1/core/modulos/{codigo}/deshabilitar"] = K64,
        ["POST /api/v1/core/modulos/{codigo}/habilitar"] = K64,
        ["POST /api/v1/core/roles"] = K64,
        ["POST /api/v1/core/roles/{id:guid}/copiar"] = K64,
        ["POST /api/v1/core/series"] = K64,
        ["POST /api/v1/core/sesiones"] = 4096,
        ["POST /api/v1/core/sesiones/contrasena"] = 4096,
        ["POST /api/v1/core/sesiones/renovar"] = 4096,
        ["POST /api/v1/core/sesiones/verificar"] = 4096,
        ["POST /api/v1/core/sucursales"] = K64,
        ["POST /api/v1/core/sucursales/{id:guid}/baja"] = K64,
        ["POST /api/v1/core/sucursales/{id:guid}/reactivar"] = K64,
        ["POST /api/v1/core/sucursales/{id:guid}/suspender"] = K64,
        ["POST /api/v1/core/usuarios"] = K64,
        ["POST /api/v1/core/usuarios/{id:guid}/asignaciones"] = K64,
        ["POST /api/v1/core/usuarios/{id:guid}/bloquear"] = K64,
        ["POST /api/v1/core/usuarios/{id:guid}/desactivar"] = K64,
        ["POST /api/v1/core/usuarios/{id:guid}/desbloquear"] = K64,
        ["POST /api/v1/core/usuarios/{id:guid}/reactivar"] = K64,
        ["POST /api/v1/core/usuarios/{id:guid}/restablecer-contrasena"] = K64,
        ["POST /api/v1/crm/etapas"] = K64,
        ["POST /api/v1/crm/interacciones"] = K64,
        ["POST /api/v1/crm/oportunidades"] = K64,
        ["POST /api/v1/crm/oportunidades/{id:guid}/avanzar"] = K64,
        ["POST /api/v1/crm/oportunidades/{id:guid}/ganar"] = K64,
        ["POST /api/v1/crm/oportunidades/{id:guid}/perder"] = K64,
        ["POST /api/v1/crm/prospectos"] = K64,
        ["POST /api/v1/crm/prospectos/{id:guid}/convertir"] = K64,
        ["POST /api/v1/crm/segmentos"] = K64,
        ["POST /api/v1/crm/tareas"] = K64,
        ["POST /api/v1/crm/tareas/{id:guid}/cerrar"] = K64,
        ["POST /api/v1/crm/tareas/{id:guid}/reasignar"] = K64,
        ["POST /api/v1/fin/pagos-proveedor"] = K64,
        ["POST /api/v1/fin/pagos-proveedor/{id:guid}/revertir"] = K64,
        ["POST /api/v1/fin/saldos-favor-proveedor/aplicaciones/{id:guid}/revertir"] = K64,
        ["POST /api/v1/fin/saldos-favor-proveedor/aplicar"] = K64,
        ["POST /api/v1/fin/saldos-iniciales"] = 5308416,
        ["POST /api/v1/fin/saldos-iniciales/partidas/{partidaId:guid}/revertir"] = K64,
        ["POST /api/v1/fin/saldos-iniciales/{id:guid}/revertir"] = K64,
        ["POST /api/v1/fis/cola/reanudar"] = K64,
        ["POST /api/v1/fis/comprobantes"] = K64,
        ["POST /api/v1/fis/comprobantes/consolidado"] = K64,
        ["POST /api/v1/fis/comprobantes/revisar"] = K64,
        ["POST /api/v1/fis/comprobantes/{id:guid}/cancelar"] = K64,
        ["POST /api/v1/fis/comprobantes/{id:guid}/descartar"] = K64,
        ["POST /api/v1/fis/comprobantes/{id:guid}/reintentar"] = K64,
        ["POST /api/v1/fis/comprobantes/{id:guid}/resolver"] = K64,
        ["POST /api/v1/fis/comprobantes/{id:guid}/sustituir"] = K64,
        ["POST /api/v1/fis/comprobantes/{id:guid}/verificar"] = K64,
        ["POST /api/v1/fis/emisor/certificados"] = 200704,
        ["POST /api/v1/fis/emisor/certificados/{id:guid}/retirar"] = K64,
        ["POST /api/v1/fis/emisor/proveedor/probar"] = K64,
        ["POST /api/v1/fis/globales"] = K64,
        ["POST /api/v1/inv/ajustes"] = K64,
        ["POST /api/v1/inv/ajustes/{id:guid}/autorizar"] = K64,
        ["POST /api/v1/inv/ajustes/{id:guid}/rechazar"] = K64,
        ["POST /api/v1/inv/almacenes"] = K64,
        ["POST /api/v1/inv/aperturas"] = 2101248,
        ["POST /api/v1/inv/conteos"] = K64,
        ["POST /api/v1/inv/conteos/{id:guid}/autorizar"] = K64,
        ["POST /api/v1/inv/conteos/{id:guid}/cancelar"] = K64,
        ["POST /api/v1/inv/conteos/{id:guid}/capturar"] = M1,
        ["POST /api/v1/inv/conteos/{id:guid}/cerrar"] = K64,
        ["POST /api/v1/inv/movimientos"] = K64,
        ["POST /api/v1/inv/reservas/{id:guid}/liberar"] = K64,
        ["POST /api/v1/inv/solicitudes-red"] = K64,
        ["POST /api/v1/inv/solicitudes-red/{id:guid}/cancelar"] = K64,
        ["POST /api/v1/inv/solicitudes-red/{id:guid}/rechazar"] = K64,
        ["POST /api/v1/inv/traspasos"] = K64,
        ["POST /api/v1/inv/traspasos-entrantes/{id:guid}/recibir"] = K64,
        ["POST /api/v1/inv/traspasos/{id:guid}/autorizar"] = K64,
        ["POST /api/v1/inv/traspasos/{id:guid}/cerrar"] = K64,
        ["POST /api/v1/inv/traspasos/{id:guid}/enviar"] = K64,
        ["POST /api/v1/inv/traspasos/{id:guid}/rechazar"] = K64,
        ["POST /api/v1/inv/traspasos/{id:guid}/recibir"] = K64,
        ["POST /api/v1/inv/ubicaciones"] = K64,
        ["POST /api/v1/inv/verificaciones"] = K64,
        ["POST /api/v1/inv/verificaciones/recalcular"] = K64,
        ["POST /api/v1/pos/cajas"] = K64,
        ["POST /api/v1/pos/cobros"] = K256,
        ["POST /api/v1/pos/reembolsos"] = K256,
        ["POST /api/v1/pos/turnos"] = K64,
        ["POST /api/v1/pos/turnos/{id:guid}/arqueo"] = K64,
        ["POST /api/v1/pos/turnos/{id:guid}/corte"] = K64,
        ["POST /api/v1/pos/turnos/{id:guid}/movimientos"] = K64,
        ["POST /api/v1/pos/turnos/{id:guid}/reabrir"] = K64,
        ["POST /api/v1/pos/ventas"] = K256,
        ["POST /api/v1/pos/ventas-espera"] = K256,
        ["POST /api/v1/syn/activacion"] = 4096,
        ["POST /api/v1/syn/activacion/equipo"] = 4096,
        ["POST /api/v1/syn/activacion/movil"] = 4096,
        ["POST /api/v1/syn/desafios"] = 4096,
        ["POST /api/v1/syn/dispositivos"] = K16,
        ["POST /api/v1/syn/dispositivos/{id:guid}/codigo"] = K16,
        ["POST /api/v1/syn/dispositivos/{id:guid}/reactivar"] = K16,
        ["POST /api/v1/syn/dispositivos/{id:guid}/revocar"] = K16,
        ["POST /api/v1/syn/dispositivos/{id:guid}/suspender"] = K16,
        ["POST /api/v1/syn/saltos-de-folios/{id:guid}/firma"] = K16,
        ["POST /api/v1/syn/versiones/{ambito}/{numero:long}/confirmar"] = K16,
        ["POST /api/v1/syn/versiones/{ambito}/{numero:long}/rechazar"] = K16,
        ["POST /api/v1/tal/bahias"] = K64,
        ["POST /api/v1/tal/hallazgos/{hallazgoId:guid}/atender"] = K64,
        ["POST /api/v1/tal/listas-verificacion"] = K256,
        ["POST /api/v1/tal/ordenes"] = K512,
        ["POST /api/v1/tal/ordenes/{id:guid}/actividades"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/actividades/{actId:guid}/cancelar"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/actividades/{actId:guid}/iniciar"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/actividades/{actId:guid}/pausar"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/actividades/{actId:guid}/terminar"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/actividades/{actId:guid}/tramos/{tramoId:guid}/corregir"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/asignaciones"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/asignaciones/{asignacionId:guid}/retirar"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/autorizaciones"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/calidad"] = M1,
        ["POST /api/v1/tal/ordenes/{id:guid}/cancelar"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/cerrar"] = M1,
        ["POST /api/v1/tal/ordenes/{id:guid}/clasificar-consumo"] = M1,
        ["POST /api/v1/tal/ordenes/{id:guid}/cobro-complementario"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/completar-reservas"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/entregar"] = M1,
        ["POST /api/v1/tal/ordenes/{id:guid}/hallazgos"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/hallazgos/{hallazgoId:guid}/descartar"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/incidencias"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/lineas"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/lineas/{lineaId:guid}/ajustar-requerido"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/lineas/{lineaId:guid}/cancelar"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/lineas/{lineaId:guid}/devoluciones"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/lineas/{lineaId:guid}/entregas"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/lineas/{lineaId:guid}/sustituir"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/pasar-a-credito"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/presupuestos"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/presupuestos/{version}/calcular"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/presupuestos/{version}/descartar"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/presupuestos/{version}/enviar"] = K64,
        ["POST /api/v1/tal/ordenes/{id:guid}/recepcion/aceptacion"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/reingresos"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/solicitudes-surtido"] = K256,
        ["POST /api/v1/tal/ordenes/{id:guid}/terminar-trabajo"] = K64,
        ["POST /api/v1/tal/tecnicos"] = K64,
        ["POST /api/v1/ter/clasificaciones"] = K64,
        ["POST /api/v1/ter/importaciones"] = 5246976,
        ["POST /api/v1/ter/terceros"] = K64,
        ["POST /api/v1/ter/terceros/buscar-duplicados"] = K64,
        ["POST /api/v1/ter/terceros/{id:guid}/bloquear"] = K64,
        ["POST /api/v1/ter/terceros/{id:guid}/contactos"] = K64,
        ["POST /api/v1/ter/terceros/{id:guid}/direcciones"] = K64,
        ["POST /api/v1/ter/terceros/{id:guid}/inactivar"] = K64,
        ["POST /api/v1/ter/terceros/{id:guid}/reactivar"] = K64,
        ["POST /api/v1/ter/terceros/{id:guid}/roles"] = K64,
        ["POST /api/v1/ter/tipos-unidad"] = K64,
        ["POST /api/v1/ter/unidades"] = K64,
        ["POST /api/v1/ter/unidades/{id:guid}/cambiar-propietario"] = K64,
        ["POST /api/v1/ven/anticipos/{id:guid}/aplicar"] = K64,
        ["POST /api/v1/ven/anticipos/{id:guid}/devolver"] = K64,
        ["POST /api/v1/ven/cotizaciones"] = K256,
        ["POST /api/v1/ven/cotizaciones/{id:guid}/convertir"] = K256,
        ["POST /api/v1/ven/cotizaciones/{id:guid}/perder"] = K256,
        ["POST /api/v1/ven/devoluciones"] = K256,
        ["POST /api/v1/ven/devoluciones/calcular"] = K256,
        ["POST /api/v1/ven/documentos"] = K256,
        ["POST /api/v1/ven/documentos/{id:guid}/aplicar-saldo-favor"] = K256,
        ["POST /api/v1/ven/documentos/{id:guid}/cancelar"] = K256,
        ["POST /api/v1/ven/precios/calcular"] = K256,
        ["POST /api/v1/ven/reglas-descuento"] = K64,
        ["PUT /api/v1/aut/aplicaciones/{id:guid}"] = K64,
        ["PUT /api/v1/aut/numeros-alternos/{id:guid}"] = K64,
        ["PUT /api/v1/aut/referencias-cruzadas/{id:guid}"] = K64,
        ["PUT /api/v1/aut/unidades/{unidadId:guid}/vehiculo"] = K64,
        ["PUT /api/v1/aut/vinculos/{id:guid}"] = K64,
        ["PUT /api/v1/cat/categorias/{id:guid}"] = K64,
        ["PUT /api/v1/cat/conceptos/{id:guid}"] = K64,
        ["PUT /api/v1/cat/conceptos/{id:guid}/equivalencias/{equivalenciaId:guid}"] = K64,
        ["PUT /api/v1/cat/impuestos/{id:guid}"] = K64,
        ["PUT /api/v1/cat/listas-precio/{id:guid}"] = K64,
        ["PUT /api/v1/cat/marcas/{id:guid}"] = K64,
        ["PUT /api/v1/cat/margenes-minimos"] = K64,
        ["PUT /api/v1/cat/politicas-precio-sucursal"] = K64,
        ["PUT /api/v1/cat/unidades/{id:guid}"] = K64,
        ["PUT /api/v1/com/compras/{id:guid}"] = M1,
        ["PUT /api/v1/com/ordenes/{id:guid}"] = M1,
        ["PUT /api/v1/com/productos-proveedor/{id:guid}"] = K64,
        ["PUT /api/v1/com/requisiciones/{id:guid}"] = M1,
        ["PUT /api/v1/core/catalogos/{nombre}/{id:guid}"] = K64,
        ["PUT /api/v1/core/empresas/{id:guid}"] = K64,
        ["PUT /api/v1/core/parametros/{codigo}"] = K64,
        ["PUT /api/v1/core/roles/{id:guid}"] = K64,
        ["PUT /api/v1/core/series/{id:guid}"] = K64,
        ["PUT /api/v1/core/sucursales/{id:guid}"] = K64,
        ["PUT /api/v1/core/usuarios/{id:guid}"] = K64,
        ["PUT /api/v1/crm/etapas/{id:guid}"] = K64,
        ["PUT /api/v1/crm/oportunidades/{id:guid}"] = K64,
        ["PUT /api/v1/crm/prospectos/{id:guid}"] = K64,
        ["PUT /api/v1/crm/segmentos/{id:guid}"] = K64,
        ["PUT /api/v1/crm/tareas/{id:guid}"] = K64,
        ["PUT /api/v1/fin/creditos/{terceroId:guid}"] = K64,
        ["PUT /api/v1/fin/por-pagar/{id:guid}/programacion"] = K64,
        ["PUT /api/v1/fis/claves-concepto"] = K64,
        ["PUT /api/v1/fis/emisor"] = K64,
        ["PUT /api/v1/fis/emisor/proveedor"] = K64,
        ["PUT /api/v1/fis/formas-pago"] = K64,
        ["PUT /api/v1/fis/impuestos"] = K64,
        ["PUT /api/v1/fis/receptores/{terceroId:guid}"] = K64,
        ["PUT /api/v1/fis/sucursal"] = K64,
        ["PUT /api/v1/fis/unidades"] = K64,
        ["PUT /api/v1/inv/almacenes/{id:guid}"] = K64,
        ["PUT /api/v1/inv/productos-almacen"] = K64,
        ["PUT /api/v1/inv/ubicaciones/{id:guid}"] = K64,
        ["PUT /api/v1/pos/cajas/{id:guid}"] = K64,
        ["PUT /api/v1/tal/bahias/{id:guid}"] = K64,
        ["PUT /api/v1/tal/campos-recepcion/{tipoUnidadId:guid}"] = K256,
        ["PUT /api/v1/tal/listas-verificacion/{id:guid}"] = K256,
        ["PUT /api/v1/tal/ordenes/{id:guid}"] = K256,
        ["PUT /api/v1/tal/ordenes/{id:guid}/hallazgos/{hallazgoId:guid}"] = K64,
        ["PUT /api/v1/tal/ordenes/{id:guid}/lineas/{lineaId:guid}"] = K256,
        ["PUT /api/v1/tal/ordenes/{id:guid}/recepcion"] = K512,
        ["PUT /api/v1/tal/recepciones-borrador/{id:guid}"] = K256,
        ["PUT /api/v1/tal/tecnicos/{id:guid}"] = K64,
        ["PUT /api/v1/ter/clasificaciones/{id:guid}"] = K64,
        ["PUT /api/v1/ter/terceros/{id:guid}"] = K64,
        ["PUT /api/v1/ter/terceros/{id:guid}/condiciones"] = K64,
        ["PUT /api/v1/ter/terceros/{id:guid}/contactos/{contactoId:guid}"] = K64,
        ["PUT /api/v1/ter/terceros/{id:guid}/direcciones/{direccionId:guid}"] = K64,
        ["PUT /api/v1/ter/tipos-unidad/{id:guid}"] = K64,
        ["PUT /api/v1/ter/unidades/{id:guid}"] = K64,
        ["PUT /api/v1/ven/cotizaciones/{id:guid}"] = K256,
        ["PUT /api/v1/ven/reglas-descuento/{id:guid}"] = K64,
    };

    /// <summary>Anfitrión central: ruta de escritura a bytes declarados.</summary>
    private static readonly Dictionary<string, long> TablaDelCentral = new(StringComparer.Ordinal)
    {
        ["DELETE /api/v1/portal/invitaciones/{id:guid}"] = K1,
        ["DELETE /api/v1/portal/ordenes/{id:guid}"] = K1,
        ["DELETE /api/v1/portal/sesiones/actual"] = K1,
        ["DELETE /api/v1/portal/sucursales/{id:guid}/credenciales-emergencia/{usuarioId:guid}"] = K1,
        ["DELETE /api/v1/portal/yo/sesiones/{id:guid}"] = K1,
        ["POST /api/v1/portal/cat/altas-urgentes/{id:guid}/adoptar"] = K8,
        ["POST /api/v1/portal/cat/altas-urgentes/{id:guid}/unir"] = K8,
        ["POST /api/v1/portal/emergencias/{id:guid}/cerrar"] = K4,
        ["POST /api/v1/portal/empresas"] = K8,
        ["POST /api/v1/portal/invitaciones"] = K4,
        ["POST /api/v1/portal/invitaciones/aceptar"] = K4,
        ["POST /api/v1/portal/pcs/{id:guid}/codigo"] = K1,
        ["POST /api/v1/portal/pcs/{id:guid}/reactivar"] = K1,
        ["POST /api/v1/portal/pcs/{id:guid}/reasignar-sucursal"] = K1,
        ["POST /api/v1/portal/pcs/{id:guid}/reasignar"] = K1,
        ["POST /api/v1/portal/pcs/{id:guid}/renombrar"] = K1,
        ["POST /api/v1/portal/pcs/{id:guid}/revocar"] = K1,
        ["POST /api/v1/portal/pcs/{id:guid}/suspender"] = K1,
        ["POST /api/v1/portal/revisiones/{id:guid}/reintentar"] = K4,
        ["POST /api/v1/portal/revisiones/{id:guid}/resolver"] = K4,
        ["POST /api/v1/portal/sesiones"] = K4,
        ["POST /api/v1/portal/sesiones/segundo-factor"] = K4,
        ["POST /api/v1/portal/sucursales"] = K8,
        ["POST /api/v1/portal/sucursales/adoptar"] = K8,
        ["POST /api/v1/portal/sucursales/{id:guid}/codigo-enlace"] = K1,
        ["POST /api/v1/portal/sucursales/{id:guid}/emergencia"] = K4,
        ["POST /api/v1/portal/sucursales/{id:guid}/pcs"] = K1,
        ["POST /api/v1/portal/sucursales/{id:guid}/revocar-enlace"] = K1,
        ["POST /api/v1/portal/sucursales/{id:guid}/suspender-enlace"] = K1,
        ["POST /api/v1/portal/versiones"] = K8,
        ["POST /api/v1/portal/versiones/{numero:long}/restaurar"] = K8,
        ["POST /api/v1/portal/yo/codigos-recuperacion"] = K4,
        ["POST /api/v1/syn/emergencia/sesion"] = K4,
        ["POST /api/v1/syn/emergencia/sesion/desafio"] = K4,
        ["POST /api/v1/syn/enlace/accesos"] = K4,
        ["POST /api/v1/syn/enlace/alta"] = K4,
        ["POST /api/v1/syn/enlace/conciliaciones"] = 1048576,
        ["POST /api/v1/syn/enlace/desafios"] = K4,
        ["POST /api/v1/syn/enlace/eventos"] = M1,
        ["POST /api/v1/syn/enlace/latido"] = K4,
        ["POST /api/v1/syn/enlace/linea-base"] = 1048576,
        ["POST /api/v1/syn/enlace/linea-base/{id:guid}/cerrar"] = K4,
        ["POST /api/v1/syn/enlace/ordenes/{id:guid}/resultado"] = K4,
        ["PUT /api/v1/portal/cat/politicas-precio-sucursal"] = 65536,
        ["PUT /api/v1/portal/empresas/{id:guid}"] = K8,
        ["PUT /api/v1/portal/sucursales/{id:guid}"] = K8,
        ["PUT /api/v1/portal/sucursales/{id:guid}/credenciales-emergencia/{usuarioId:guid}"] = K4,
        ["PUT /api/v1/syn/enlace/linea-base/{id:guid}/partes/{n:int}"] = 67108864,
    };

    private static Dictionary<string, long> Actuales(IServiceProvider servicios) =>
        servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => (e.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Any(m => Escrituras.Contains(m)))
            .ToDictionary(
                e => string.Join(",", e.Metadata.GetMetadata<IHttpMethodMetadata>()!.HttpMethods) + " " + e.RoutePattern.RawText,
                e => e.Metadata.GetMetadata<IRequestSizeLimitMetadata>()?.MaxRequestBodySize ?? Sin,
                StringComparer.Ordinal);

    private static string Fila(string ruta, long bytes) => $"        [\"{ruta}\"] = {(bytes == Sin ? "Sin" : bytes.ToString(System.Globalization.CultureInfo.InvariantCulture))},";

    private static void Comparar(string anfitrion, Dictionary<string, long> esperada, Dictionary<string, long> actual)
    {
        var sinFila = actual.Where(a => !esperada.ContainsKey(a.Key)).Select(a => Fila(a.Key, a.Value)).Order(StringComparer.Ordinal).ToList();
        var sobran = esperada.Keys.Where(k => !actual.ContainsKey(k)).Order(StringComparer.Ordinal).ToList();
        var distintas = esperada.Where(p => actual.TryGetValue(p.Key, out var v) && v != p.Value).Select(p => $"{p.Key}: tabla {p.Value}, ruta {actual[p.Key]}").Order(StringComparer.Ordinal).ToList();
        Assert.True(
            sinFila.Count == 0 && sobran.Count == 0 && distintas.Count == 0,
            $"{anfitrion}: rutas de escritura sin fila en la tabla: {string.Join(Environment.NewLine, sinFila)} | filas sin ruta: {string.Join("; ", sobran)} | tope distinto: {string.Join("; ", distintas)}");
    }

    [Fact(Timeout = 180_000)]
    public async Task IT1098_1_toda_ruta_de_escritura_de_la_sucursal_esta_en_la_tabla_con_su_tope()
    {
        await Task.Yield();
        using var fabrica = new FabricaAnfitrion();
        using var cliente = fabrica.CreateClient();
        var actual = Actuales(fabrica.Services);
        Assert.True(actual.Count > 250, $"Se esperaban todas las escrituras de la sucursal y se encontraron {actual.Count}.");
        Comparar("sucursal", TablaDeSucursal, actual);
    }

    [Fact(Timeout = 400_000)]
    public async Task IT1098_2_toda_ruta_de_escritura_del_central_esta_en_la_tabla_con_su_tope()
    {
        await using var central = await EscenarioCentral.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        Comparar("central", TablaDelCentral, Actuales(central.Servicios));
    }

    [Fact]
    public void IT1171_1_ninguna_ruta_de_escritura_queda_sin_tope()
    {
        var sinTope = TablaDeSucursal.Where(p => p.Value == Sin).Select(p => "sucursal " + p.Key)
            .Concat(TablaDelCentral.Where(p => p.Value == Sin).Select(p => "central " + p.Key))
            .Order(StringComparer.Ordinal).ToList();
        Assert.True(sinTope.Count == 0, "Rutas de escritura sin tope de cuerpo (ADR-011): " + string.Join("; ", sinTope));
    }

    /// <summary>Un módulo con tope: la ruta representativa (idempotente), su tope y la tabla de su módulo.</summary>
    private static readonly (string Modulo, string Ruta, long Tope, string Tabla)[] Modulos =
    [
        ("aut", "/api/v1/aut/aplicaciones", K64, "aut_aplicacion"),
        ("cat", "/api/v1/cat/conceptos", K64, "cat_concepto"),
        ("com", "/api/v1/com/compras", M1, "com_compra"),
        ("core", "/api/v1/core/series", K64, "core_serie_folio"),
        ("crm", "/api/v1/crm/etapas", K64, "crm_etapa"),
        ("fin", "/api/v1/fin/pagos-proveedor", K64, "fin_pago_proveedor"),
        ("fis", "/api/v1/fis/globales", K64, "fis_comprobante"),
        ("inv", "/api/v1/inv/ajustes", K64, "inv_ajuste"),
        ("pos", "/api/v1/pos/turnos", K64, "pos_turno"),
        ("syn", "/api/v1/syn/versiones/sucursal/1/confirmar", K16, "syn_bandeja_salida"),
        ("tal", "/api/v1/tal/ordenes", K512, "tal_orden"),
        ("ter", "/api/v1/ter/terceros", K64, "ter_tercero"),
        ("ven", "/api/v1/ven/documentos", K256, "ven_documento"),
        ("tal acción sin cuerpo grande (cancelar)", "/api/v1/tal/ordenes/00000000-0000-7000-8000-0000000a1098/cancelar", K64, "tal_orden"),
    ];

    [Fact(Timeout = 400_000)]
    public async Task IT1098_3_el_cuerpo_de_tope_mas_uno_da_413_sin_efecto_y_el_del_tope_no()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await TokenConTodasLasEscriturasAsync(e, "tope-1098");
        var fallas = new List<string>();
        foreach (var (modulo, ruta, tope, tabla) in Modulos)
        {
            await ProbarAsync(e, token, fallas, modulo, ruta, tope, tabla);
        }

        Assert.True(fallas.Count == 0, string.Join(" | ", fallas));
    }

    // El permiso se comprueba antes del middleware de idempotencia: el usuario lleva todos los que declaran las rutas de escritura de la sucursal.
    private static async Task<string> TokenConTodasLasEscriturasAsync(EscenarioDeSesion e, string usuario)
    {
        var permisos = e.Servicios.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(r => (r.Metadata.GetMetadata<IHttpMethodMetadata>()?.HttpMethods ?? []).Any(m => Escrituras.Contains(m)))
            .Select(r => r.Metadata.GetMetadata<MetadatoAcceso>()?.Acceso.Permiso)
            .OfType<string>().Distinct(StringComparer.Ordinal).ToList();
        _ = await e.CrearUsuarioConRolAsync(usuario, permisos);
        return await e.TokenDeAsync(usuario);
    }

    /// <summary>
    /// IT-1171, lote C: el cuerpo válido grande de las escrituras de TAL con listas de texto no da 413. Los máximos van como literales (L4). Calidad admite 100 respuestas de 500 con
    /// nota de 500, 100 pruebas de 300 + 100 + 500, 50 retrabajos de 300 y 4000 de observaciones. Entrega, cierre y clasificación no limitan cuántas líneas reciben: se prueba con 200
    /// garantías de 1000 y 500 consumos de 300. El texto es «ñ» (2 bytes en UTF-8, sin escapar, como lo manda la pantalla). La orden no existe: el 404 dice que el cuerpo pasó el
    /// middleware y sus validaciones de forma.
    /// </summary>
    [Fact(Timeout = 400_000)]
    public async Task IT1171_C_el_cuerpo_valido_grande_de_las_listas_de_taller_no_da_413()
    {
        using var e = await EscenarioDeSesion.CrearAsync(MySql, RutaDeMigracionesDelProducto);
        var token = await TokenConTodasLasEscriturasAsync(e, "tope-1171");
        static string T(int n) => new('ñ', n);
        var cuerpos = new (string Ruta, object Cuerpo)[]
        {
            ("calidad", new
            {
                controlId = Guid.NewGuid(), resultado = "noPasa", listaId = Guid.NewGuid(), motivo = T(300), observaciones = T(4000), version = 1,
                respuestas = Enumerable.Range(0, 100).Select(_ => new { puntoId = Guid.NewGuid(), respuesta = T(500), nota = T(500) }),
                pruebas = Enumerable.Range(0, 100).Select(_ => new { descripcion = T(300), resultado = "correcta", medicion = T(100), nota = T(500) }),
                retrabajos = Enumerable.Range(0, 50).Select(_ => new { actividadId = Guid.NewGuid(), lineaId = Guid.NewGuid(), descripcion = T(300), tecnicoId = Guid.NewGuid() }),
            }),
            ("entregar", new
            {
                entregaId = Guid.NewGuid(), recibioNombre = T(200), sinAceptacionMotivo = T(300), version = 1,
                garantias = Enumerable.Range(0, 200).Select(_ => new { lineaId = Guid.NewGuid(), dias = 30, uso = 1000.5m, condiciones = T(1000) }),
            }),
            ("cerrar", new
            {
                cierreId = Guid.NewGuid(), totalEsperado = 2417.63m, version = 1,
                consumosNoCobrados = Enumerable.Range(0, 500).Select(_ => new { lineaId = Guid.NewGuid(), cantidad = 1.5m, clasificacion = "cortesia", motivo = T(300) }),
            }),
            ("clasificar-consumo", new
            {
                version = 1,
                consumos = Enumerable.Range(0, 500).Select(_ => new { lineaId = Guid.NewGuid(), cantidad = 1.5m, clasificacion = "cortesia", motivo = T(300) }),
            }),
        };
        var fallas = new List<string>();
        foreach (var (ruta, cuerpo) in cuerpos)
        {
            var texto = JsonSerializer.Serialize(cuerpo, SinEscapar);
            using var peticion = new HttpRequestMessage(HttpMethod.Post, $"/api/v1/tal/ordenes/{Guid.NewGuid()}/{ruta}") { Content = new StringContent(texto, Encoding.UTF8, "application/json") };
            peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            peticion.Headers.Add("Idempotency-Key", "tope-1171-" + ruta);
            using var respuesta = await e.Cliente.SendAsync(peticion);
            if (respuesta.StatusCode != HttpStatusCode.NotFound)
            {
                fallas.Add($"{ruta}: {Encoding.UTF8.GetByteCount(texto)} bytes dieron {(int)respuesta.StatusCode} y debían dar 404.");
            }
        }

        Assert.True(fallas.Count == 0, string.Join(" | ", fallas));
    }

    private static async Task ProbarAsync(EscenarioDeSesion e, string token, List<string> fallas, string modulo, string ruta, long tope, string tabla)
    {
        string[] observadas = [tabla, "syn_bandeja_salida", "core_idempotencia", "core_bitacora"];

        async Task<HttpStatusCode> EnviarAsync(long bytes, string clave)
        {
            using var peticion = new HttpRequestMessage(HttpMethod.Post, ruta) { Content = new ByteArrayContent(Encoding.ASCII.GetBytes(new string(' ', (int)bytes))) };
            peticion.Content.Headers.ContentType = new System.Net.Http.Headers.MediaTypeHeaderValue("application/json");
            peticion.Headers.Add("X-Dispositivo", EscenarioDeSesion.TokenDeDispositivo);
            peticion.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
            peticion.Headers.Add("Idempotency-Key", clave);
            using var respuesta = await e.Cliente.SendAsync(peticion);
            return respuesta.StatusCode;
        }

        async Task<long[]> ConteosAsync()
        {
            var r = new long[observadas.Length];
            for (var i = 0; i < r.Length; i++)
            {
                r[i] = await e.ContarAsync(observadas[i]);
            }

            return r;
        }

        var antes = await ConteosAsync();
        var estadoDeMas = await EnviarAsync(tope + 1, "tope-mas-uno-1098");
        if (estadoDeMas != HttpStatusCode.RequestEntityTooLarge)
        {
            fallas.Add($"{modulo}: tope+1 ({tope + 1} bytes) en {ruta} dio {(int)estadoDeMas} y debía dar 413.");
        }

        var despues = await ConteosAsync();
        if (!antes.AsEnumerable().SequenceEqual(despues))
        {
            fallas.Add($"{modulo}: el cuerpo de tope+1 en {ruta} cambió el conteo de {string.Join(", ", observadas)}.");
        }

        var estadoExacto = await EnviarAsync(tope, "tope-exacto-1098");
        if (estadoExacto == HttpStatusCode.RequestEntityTooLarge)
        {
            fallas.Add($"{modulo}: el tope exacto ({tope} bytes) en {ruta} dio 413.");
        }
    }
}
