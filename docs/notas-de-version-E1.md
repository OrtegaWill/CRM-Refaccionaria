# Notas de la versión: primera entrega (E1) — BORRADOR

Borrador del 2026-12-04 contra `main` en `43e71d32` (hasta el pull request 125). No es una liberación: no tiene número de versión ni fecha, y E1 **no está aceptada**. El dueño del producto aceptó las olas (DEC-203) con sus condiciones abiertas; la aceptación del representante del cliente sigue pendiente. Cubre el punto 9.6 de la lista de liberación.

## Qué incluye

Flujo comercial de una sucursal, en servidor propio. El uso por puesto está en la [guía por rol](guia-de-usuario-por-rol.md).

| Área | Contenido |
|---|---|
| Administración | Usuarios, roles, sucursales, PCs con par de claves, autorizaciones, bitácora (sin costos para quien no puede verlos), parámetros, catálogos, series, módulos, respaldo con aviso de tareas con falla |
| Clientes y catálogo | Terceros, unidades, historial; conceptos, precios, impuestos, margen mínimo, importación de catálogo; búsqueda por número, texto o vehículo |
| Existencias y compras | Existencias, kardex, reservas, conteos, ajustes, traspasos, mínimos, resurtido; compras, recepción, devolución a proveedor, sugerencia de compra |
| Ventas y caja | Venta, espera, cotizaciones, descuentos, cancelación y devolución, saldo a favor, **anticipos** (encendidos, DEC-204), turnos, cobro, arqueo, corte, comprobantes a 80 o 58 mm |
| Crédito, seguimiento y reportes | Crédito, abonos, estado de cuenta; tareas y seguimiento; reportes y exportación; en reportes de toda la empresa, el costo pide el permiso en todas las sucursales cubiertas |
| Seguridad de operación | Ajustes, traspasos y envíos de dinero sin respuesta se reintentan o consultan; sin espacio en el navegador no se mueve dinero (DEC-195). Las respuestas que llegan tarde, tras descartar un envío o cambiar la sesión, no reviven la operación ni se muestran a otra persona |
| Instalación | Instalador de sucursal y comando `verificar-datos`; flujo de liberación que, con una etiqueta `v*`, exige el instalador completo en verde y archiva los paquetes con su suma (lista 11.5; aún no hay etiqueta) |

## Cambios integrados el 2026-12-04, pull requests 113 a 125

| PR | Cambio |
|---|---|
| 113 y 115 | Ajustes y traspasos sin respuesta no se duplican (IT-167, IT-174) |
| 116 | «Ventas y devoluciones» de la ficha del cliente más rápida; migración `ven/0012` (índice). En la prueba de volumen de IT-173, la primera página del caso mayor bajó de unos 6 s a menos de 0.2 s |
| 117 y 118 | Prueba del instalador en Windows estabilizada; flujo de liberación (IT-186, IT-187) |
| 120 y 123 | Pruebas de caja y finanzas con su identificador de caso (IT-191, IT-195) |
| 121 | Prueba en Windows de un servicio que no arranca al actualizar; la liberación reutiliza el instalador (IT-196) |
| 122 | Factura a quien la pide en venta a «público en general», D-06 (IT-183; `fis` sigue apagada) |
| 124 | Respuestas tardías de envíos en caja, abonos, reversa, pendientes y anticipos (IT-182, IT-184, IT-185, IT-192; reúne lo de los pull requests 114 y 119, que no se fusionaron) |
| 125 | Permiso de costo por sucursal en reportes y exportaciones (IT-204) |

También entraron, solo como documentos: trazabilidad, catálogo de API y catálogo de tablas; auditorías de seguimiento, de consultas y de las áreas restantes (`docs/aceptacion/`); plan y especificaciones del taller; y respuestas de la documentación pública del proveedor de timbrado.

## Qué no incluye

| Qué | Estado |
|---|---|
| **Facturación (CFDI)** | Construida contra simulador; bandera `fis` **apagada**. Falta la especificación del adaptador del proveedor (borrador SPEC-FIS-002), construir D-07 (SPEC-FIS-001 §6.1), los valores del contador, sitio y custodia del certificado y la certificación |
| Taller | Segunda entrega (E2) |
| Multisucursal y sincronización central, compras completas, CRM comercial | V1 y V2 |
| Tienda en línea, IA por foto o voz, contabilidad completa, nómina, aplicación nativa, Mini Rack | Fuera de alcance |
| Apertura del cajón e impresión directa sin diálogo | No construidas; se imprime por el diálogo del navegador |

## Pasos al instalar o actualizar

1. **Permiso de anticipos en copias de roles.** Las copias existentes de Administrador, Gerente y Supervisor no reciben `ven.anticipo.autorizar`: hay que agregarlo en **Administración → Roles**, o copiar de nuevo el rol y reasignarlo. La autorización de origen no tiene tope de importe; si se quiere uno, va en la copia.
2. Correr `verificar-datos` y exigir «Resultado: PASA».
3. Usar un paquete construido desde esta versión: las banderas se fijan al compilar. Los paquetes que archiva el flujo de liberación no llevan los catálogos del SAT: el que se entrega se arma como indica «Cómo cumplir 11.5» de la lista de liberación.
4. La actualización aplica la migración `ven/0012`.
5. Con `fis` encendida en pruebas: no capturar datos fiscales en el «público en general» (corrección pendiente, IT-214).

## Pendientes conocidos

**En construcción (no están en `main` en `43e71d32`):** importación de clientes y proveedores y ficha con módulo apagado (IT-200, IT-203; D-11, D-12); vehículo de la búsqueda en la cotización (IT-201, IT-208; D-13); parámetros de organización, bandeja de autorizaciones y apertura de inventario (IT-202, IT-213; D-20); marca de copia en reembolsos (IT-209); instalar sobre una base con datos (IT-210; D-23); bitácora de finanzas, aviso de vencidos y última actividad de la PC (IT-211, IT-212); datos fiscales del público en general (IT-214); permiso del margen mínimo (IT-215); seguimiento por sucursal en la vista del cliente (IT-216).

**Aceptado y sin integrar ni iteración en curso:** saldos iniciales de cartera (D-10; en cola; la lista de liberación pide la cartera cargada y conciliada); la especificación del adaptador de timbrado (D-15) sigue en borrador; la lista de rutas de lectura con módulo apagado está en preparación para que la decida el dueño (IT-218). El estado del resto de D-17 a D-22 está **sin verificar** en esta revisión.

**Hallazgos de auditoría:** hay hallazgos abiertos, entre ellos de gravedad alta, en `docs/aceptacion/AUDITORIA-*-2026-12-04.md`. Varios están en las iteraciones de arriba; no se dan por corregidos hasta integrarse. Además, IT-204 dejó anotados dos puntos: una bitácora de reposición (RP-1) y los valores reservados del reporte de excepciones con alcance de empresa.

**Condiciones abiertas de las actas** (detalle en `docs/aceptacion/`): equipo real sin probar (impresora, lector, cajón; D-08 sin fecha); trazabilidad de pruebas incompleta (avanzó con IT-190, IT-191 e IT-195; la matriz de ventas y finanzas se revisa en IT-220); una segunda devolución imprime los reembolsos anteriores sin marca de copia (IT-209, en curso); medida de búsqueda de catálogo con el volumen pedido (CP-CAT-52) y demostración de facturación completa: estado **sin verificar** en esta revisión. No se dan por cerradas.

**Datos que debe entregar el negocio antes de operar** (hoja de decisiones, CL-01 a CL-14): catálogo, precios y márgenes, motivos y formas de pago, tolerancia de caja, vigencia de cotización, política de devoluciones, existencia de apertura, proveedores y costos, límites de crédito y saldos, datos del comprobante, equipo y destino del respaldo. Ninguno va en este repositorio.

**Antes de abrir:** el [procedimiento de caída del servidor](procedimiento-caida-del-servidor.md) es borrador.
