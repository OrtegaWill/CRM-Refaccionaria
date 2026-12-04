# Notas de la versión: primera entrega (E1) — BORRADOR

Borrador del 2026-12-04 contra `main` en `a7e81d00`. No es una liberación: no tiene número de versión ni fecha, y E1 **no está aceptada**. El dueño del producto aceptó las olas (DEC-203) con sus condiciones abiertas; la aceptación del representante del cliente sigue pendiente. Cubre el punto 9.6 de la lista de liberación.

## Qué incluye

Flujo comercial de una sucursal, en servidor propio. El uso por puesto está en la [guía por rol](guia-de-usuario-por-rol.md).

| Área | Contenido |
|---|---|
| Administración | Usuarios, roles, sucursales, PCs con par de claves, autorizaciones, bitácora (sin costos para quien no puede verlos), parámetros, catálogos, series, módulos, respaldo con aviso de tareas con falla |
| Clientes y catálogo | Terceros, unidades, historial; conceptos, precios, impuestos, margen mínimo, importación de catálogo; búsqueda por número, texto o vehículo |
| Existencias y compras | Existencias, kardex, reservas, conteos, ajustes, traspasos, mínimos, resurtido; compras, recepción, devolución a proveedor, sugerencia de compra |
| Ventas y caja | Venta, espera, cotizaciones, descuentos, cancelación y devolución, saldo a favor, **anticipos** (encendidos, DEC-204), turnos, cobro, arqueo, corte, comprobantes a 80 o 58 mm |
| Crédito, seguimiento y reportes | Crédito, abonos, estado de cuenta; tareas y seguimiento; reportes y exportación |
| Seguridad de operación | Ajustes, traspasos y envíos de dinero sin respuesta se reintentan o consultan; sin espacio en el navegador no se mueve dinero (DEC-195) |
| Instalación | Instalador de sucursal y comando `verificar-datos` |

## Qué no incluye

| Qué | Estado |
|---|---|
| **Facturación (CFDI)** | Construida contra simulador; bandera `fis` **apagada**. Falta la especificación del adaptador del proveedor (borrador SPEC-FIS-002), los valores del contador, sitio y custodia del certificado y la certificación |
| Taller | Segunda entrega (E2) |
| Multisucursal y sincronización central, compras completas, CRM comercial | V1 y V2 |
| Tienda en línea, IA por foto o voz, contabilidad completa, nómina, aplicación nativa, Mini Rack | Fuera de alcance |
| Apertura del cajón e impresión directa sin diálogo | No construidas; se imprime por el diálogo del navegador |

## Pasos al instalar o actualizar

1. **Permiso de anticipos en copias de roles.** Las copias existentes de Administrador, Gerente y Supervisor no reciben `ven.anticipo.autorizar`: hay que agregarlo en **Administración → Roles**, o copiar de nuevo el rol y reasignarlo. La autorización de origen no tiene tope de importe; si se quiere uno, va en la copia.
2. Correr `verificar-datos` y exigir «Resultado: PASA».
3. Usar un paquete construido desde esta versión: las banderas se fijan al compilar.

## Pendientes conocidos

**En construcción o en integración (no están en `main` en `a7e81d00`):** historial «Ventas y devoluciones» de la ficha del cliente (IT-172, IT-173); respuestas tardías de envíos de caja (IT-182, IT-184, IT-185, IT-192); factura a quien la pide en venta a público en general (IT-183, D-06); liberación con etiqueta y paquetes archivados (IT-187); documentos, trazabilidad y pruebas de caja (IT-188, IT-190, IT-191).

**Aceptado y sin programar o sin aprobar su texto (DEC-204):** saldos iniciales de cartera (D-10; la lista de liberación pide la cartera cargada y conciliada); importación de clientes y proveedores (D-11); vehículo de la búsqueda hasta la cotización (D-13); especificación del adaptador de timbrado (D-15); lo que reste de D-07, D-12 y D-17 a D-23.

**Condiciones abiertas de las actas** (detalle en `docs/aceptacion/`): equipo real sin probar (impresora, lector, cajón; D-08 sin fecha); trazabilidad de pruebas incompleta; una segunda devolución imprime los reembolsos anteriores sin marca de copia; medida de búsqueda de catálogo con el volumen pedido (CP-CAT-52) y demostración de facturación completa: estado **sin verificar** en esta revisión. No se dan por cerradas.

**Datos que debe entregar el negocio antes de operar** (hoja de decisiones, CL-01 a CL-14): catálogo, precios y márgenes, motivos y formas de pago, tolerancia de caja, vigencia de cotización, política de devoluciones, existencia de apertura, proveedores y costos, límites de crédito y saldos, datos del comprobante, equipo y destino del respaldo. Ninguno va en este repositorio.

**Antes de abrir:** el [procedimiento de caída del servidor](procedimiento-caida-del-servidor.md) es borrador.
