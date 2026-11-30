# SPEC-FIS-001 — Facturación CFDI 4.0

| | |
|---|---|
| Módulo | FIS |
| Entrega | E1 (factura de orden de servicio en E2) |
| Estado | Borrador — pendiente de aprobación del dueño del producto |
| Depende de | SPEC-VEN-001, SPEC-VEN-003, SPEC-TER-001, SPEC-CAT-001 |
| Decisiones | ADR-013. **Bloqueada por DP-15: sin PAC elegido no puede aprobarse** |

## 1. Objetivo

Emitir comprobantes fiscales válidos a partir de documentos de venta, sin detener nunca la venta.

## 2. Alcance

Incluye: Emisor y sus secretos; datos fiscales del receptor; claves fiscales por concepto; factura individual; cola de timbrado; factura global; nota de crédito por devolución; cancelación con motivo; bitácora fiscal.

No incluye: Autofacturación y complemento de pago (V1); factura consolidada de flotilla (V2). Todo lo que dependa del proveedor concreto de timbrado queda como interfaz hasta elegirlo.

## 3. Requisitos, reglas e historias

| Tipo | Identificadores |
|---|---|
| Requisitos | FR-FIS-001 a 008, 011, 013 |
| Reglas | BR-FIS-001 a 005; BR-CAT-006 |
| Historias | US-FIS-001 a 006 |
| Casos de uso | UC-FIS-01, 02, 03 |
| Criterios de aceptación | AC-FIS-01, 02, 03; CP-FIS-50 a 54 |

## 4. Entidades y modelo de datos

`fis_emisor`, `fis_receptor`, `fis_clave_concepto`, `fis_comprobante`, `fis_comprobante_documento`, `fis_comprobante_relacion`, `fis_cola`, `fis_bitacora`. Responsabilidad de cada tabla en `05-data-model/catalogo-tablas.md`; convenciones en `05-data-model/modelo-fisico.md`.

## 5. Contratos de API

Convenciones en `04-architecture/catalogo-api.md` §1.

| Operación | Ruta | Permiso |
|---|---|---|
| Emisor | `GET`, `PUT /fis/emisor`; `POST /fis/emisor/certificados` | `core.parametro.editar` |
| Receptor | `GET`, `PUT /fis/receptores/{terceroId}` | `fis.factura.emitir` |
| Claves | `GET`, `PUT /fis/claves-concepto` | `cat.producto.administrar` |
| Facturar | `POST /fis/comprobantes` (documento de venta, uso) | `fis.factura.emitir` |
| Consultar y descargar | `GET /fis/comprobantes`, `/{id}/pdf`, `/{id}/xml` | `fis.factura.emitir` |
| Cancelar | `POST /fis/comprobantes/{id}/cancelar` (motivo, sustituto) | `fis.factura.cancelar` |
| Global | `POST /fis/globales` (periodo); `GET` | `fis.global.emitir` |
| Cola | `GET /fis/cola` | `fis.factura.emitir` |

## 6. Flujos

1. Facturar: valida que el documento no tenga comprobante vigente; valida datos del receptor y claves de los conceptos; crea el comprobante en estado pendiente y una entrada en la cola; responde de inmediato.
2. Procesador de la cola: en orden, arma y sella (o delega en el proveedor, según el PAC), llama al adaptador con una referencia propia, guarda el XML timbrado y pasa a timbrado; ante falla de conexión, reintenta con espera creciente; ante rechazo por datos, pasa a rechazado con el motivo.
3. Antes de reintentar un envío sin respuesta, consulta al proveedor si la referencia ya quedó timbrada.
4. Global: reúne los documentos confirmados del periodo sin comprobante individual ni global; genera un comprobante al público en general.
5. Nota de crédito: al registrarse la devolución de un documento facturado, crea el comprobante de egreso relacionado y lo encola.

## 7. Validaciones

- Un comprobante de ingreso vigente por documento de venta.
- Receptor con los datos que exige la versión vigente del estándar; la lista exacta de campos y catálogos la valida el contador.
- Concepto con clave de producto o servicio y clave de unidad, directa o heredada de su categoría.
- Total del comprobante igual al del documento.
- Documento incluido en una global no admite factura individual sin el procedimiento fiscal correspondiente (por definir con el contador).

## 8. Excepciones y recuperación

- Sin internet: la cola espera; el cliente se lleva su comprobante de venta.
- Rechazo por datos: no se reintenta; se corrige y se vuelve a solicitar.
- Cancelación que requiere aceptación del receptor: estado "en proceso" visible hasta resolverse.
- Proveedor caído por tiempo prolongado: alerta al administrativo.

## 9. Seguridad

Certificados, llave y credenciales cifrados con una llave fuera de la base; nunca se devuelven por la API ni aparecen en registros. Ambientes de prueba con el adaptador simulado o el ambiente de pruebas del proveedor; jamás con datos fiscales reales en el repositorio.

## 10. Pruebas

Unitarias: armado del comprobante contra casos validados por el contador; redondeo. Integración con adaptador simulado: una factura por documento ante reintentos; cola en orden; rechazo; nota de crédito; global sin duplicar documentos. Certificación: conjunto de casos en el ambiente de pruebas del PAC antes de liberar. Aceptación: AC-FIS-01, 02, 03.

## 11. Plan técnico

| Elemento | Detalle |
|---|---|
| Entidades | `Emisor`, `Receptor`, `ClaveConcepto`, `Comprobante`, `ComprobanteDocumento`, `RelacionComprobante`, `SolicitudCola`, `RegistroFiscal` |
| Contratos | `Fiscal.Contratos.IEstadoFiscal`; interfaz interna `IProveedorTimbrado` con implementación simulada y, después, la del PAC elegido |
| Casos de uso | `ConfigurarEmisor`, `GuardarDatosReceptor`, `SolicitarFactura`, `ProcesarCola`, `EmitirGlobal`, `EmitirNotaCredito`, `CancelarComprobante`, manejador de `ven.devolucion.registrada` |
| Controladores | `EmisorController`, `ReceptoresController`, `ClavesController`, `ComprobantesController`, `GlobalesController`, `ColaController` |
| Eventos | `fis.comprobante.timbrado`, `.cancelado`, `.rechazado` |
| Migraciones | Ocho tablas; catálogos fiscales oficiales como datos de referencia; llave única de comprobante vigente por documento |
| Interfaz | Captura de datos fiscales al facturar; botón de facturar en la venta y en el comprobante; cola visible; emisión de global; representación impresa |
| Orden | 1) interfaz del proveedor y adaptador simulado; 2) emisor y secretos; 3) receptor y claves; 4) solicitud y cola; 5) representación impresa y correo; 6) global; 7) nota de crédito; 8) cancelación; 9) adaptador real y certificación |

## 12. Preguntas abiertas

1. PAC (DP-15): proveedor, quién sella, ambiente de pruebas, costo.
2. Validación del contador de: campos del receptor, claves por concepto, periodicidad y reglas de la factura global, motivos de cancelación y tratamiento de devoluciones de ventas incluidas en una global.
3. La skill de las fuentes [D-07] resume las reglas; su detalle debe verificarse contra la normativa vigente en la fecha de construcción.

## 13. Aprobación

| Aprobador | Fecha | Decisión |
|---|---|---|
| Dueño del producto | Pendiente | Pendiente |
