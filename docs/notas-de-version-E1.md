# Notas de la versión: primera entrega (E1) — BORRADOR

Borrador del 2026-12-04 contra `main` en `be36b55c` (hasta el pull request 135). No es una liberación: no tiene número de versión ni fecha, y E1 **no está aceptada**. El dueño del producto aceptó las olas (DEC-203) con sus condiciones abiertas; la aceptación del representante del cliente sigue pendiente. Cubre el punto 9.6 de la lista de liberación.

## Qué incluye

Flujo comercial de una sucursal, en servidor propio. El uso por puesto está en la [guía por rol](guia-de-usuario-por-rol.md).

| Área | Contenido |
|---|---|
| Administración | Usuarios, roles, sucursales, PCs con par de claves, autorizaciones, bitácora (sin costos para quien no puede verlos), parámetros, catálogos, series, módulos, respaldo con aviso de tareas con falla |
| Clientes y catálogo | Terceros, unidades, historial, importación de clientes y proveedores; conceptos, precios, impuestos, margen mínimo, importación de catálogo; búsqueda por número, texto o vehículo, y paso del vehículo buscado a la cotización |
| Existencias y compras | Existencias, kardex, reservas, conteos, ajustes, traspasos, mínimos, resurtido; compras, recepción, devolución a proveedor, sugerencia de compra |
| Ventas y caja | Venta, espera, cotizaciones, descuentos, cancelación y devolución, saldo a favor, **anticipos** (encendidos, DEC-204), turnos, cobro, arqueo, corte, comprobantes a 80 o 58 mm |
| Crédito, seguimiento y reportes | Crédito, abonos, estado de cuenta; tareas y seguimiento; reportes y exportación; en reportes de toda la empresa, el costo pide el permiso en todas las sucursales cubiertas |
| Seguridad de operación | Ajustes, traspasos y envíos de dinero sin respuesta se reintentan o consultan; sin espacio en el navegador no se mueve dinero (DEC-195). Las respuestas que llegan tarde, tras descartar un envío o cambiar la sesión, no reviven la operación ni se muestran a otra persona |
| Instalación | Instalador de sucursal (con negativa o confirmación sobre una base con datos) y comando `verificar-datos`; flujo de liberación que, con una etiqueta `v*`, exige el instalador completo en verde y archiva los paquetes con su suma (lista 11.5; aún no hay etiqueta) |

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

## Cambios integrados el 2026-12-04, pull requests 126 a 135

| PR | Cambio |
|---|---|
| 126 y 135 | El vehículo de la búsqueda llega a la cotización, servidor y pantalla (IT-201, IT-208; D-13; CP-VEN-54); migración `ven/0013`. El PDF imprime el texto sin leyenda |
| 127 y 130 | Nivel organización de los parámetros con alcance de organización (en pantalla solo se lee); la bandeja de autorizaciones oculta al excluido que no podría aprobar; correcciones a la apertura de inventario (IT-202, IT-213; D-20); migración `core/0015` |
| 128 | La sección «Seguimiento» de la ficha del cliente se limita a la sucursal de la sesión; «Crédito» es de empresa (IT-216; DEC-209, H5) |
| 129 | Instalar sobre una base con datos (D-23); al actualizar se conservan puerto y opciones de respaldo (R5) y quedan 3 respaldos previos (R6) (IT-210) |
| 131 | Importación de clientes y proveedores y ficha en solo lectura con módulo apagado (IT-200, IT-203; D-11, D-12); migración `ter/0002` |
| 132 | Bitácora de saldos a favor y de la reducción por devolución; el aviso de vencidos sigue aunque falle un cliente (IT-211) |
| 133 | En Linux, la confianza en las PCs instala solo un certificado verificado; vigencia y renovación documentadas (IT-226) |
| 134 | Marca de copia en los reembolsos anteriores (IT-209; DEC-207) |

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
4. La actualización aplica las migraciones `ven/0012`, `ven/0013`, `core/0015` y `ter/0002`.
5. Con `fis` encendida en pruebas: no capturar datos fiscales en el «público en general» (corrección pendiente, IT-214).
6. La importación de clientes y proveedores pide `ter.tercero.importar` (de origen, solo Administrador de empresa): revisar en **Administración → Roles** que la copia asignada lo tenga.
7. Instalar sobre una base con datos de la misma sucursal pide confirmación y **no respalda antes de migrar**: respaldar primero.
8. En las PCs con Linux, `confiar-pc.sh` exige un archivo con exactamente un certificado PEM; uno en formato DER se rechaza. Anotar la fecha de vencimiento del certificado del servidor: no hay aviso.

## Pendientes conocidos

**En construcción o sin integrar (no están en `main` en `be36b55c`):** última actividad de la PC (IT-212); datos fiscales del público en general (IT-214); permiso del margen mínimo (IT-215); no apagar Inventarios, Finanzas ni Caja con operaciones abiertas (IT-224, IT-232); saldos iniciales de cartera, pantalla y servidor (IT-225, IT-231; D-10; la lista de liberación pide la cartera cargada y conciliada; los motivos de reversa, P-SI-7, los debe dar el negocio); aislamiento en terceros, catálogo y compatibilidad (IT-227); ruta propia de la importación (IT-228); menores del POS (IT-230); costo oculto en la bitácora general (IT-233).

**Aceptado o propuesto y sin construir:** la especificación del adaptador de timbrado (D-15) sigue en borrador; la lista de rutas de lectura con módulo apagado quedó como propuesta (IT-218). El estado del resto de D-17 a D-22 está **sin verificar** en esta revisión, salvo D-20.

**Límites de lo integrado:** el comprobante original de una misma operación de reembolso puede volver a pedirse (aceptado, DEC-211); leyenda del PDF de la cotización con vehículo, pendiente; el paso del vehículo a la cotización quedó sin revisión visual a 1280 px en su revisión; en la importación de terceros falta la medición con 50,000 filas (caso 19 de SPEC-TER-001 §14.12); el respaldo previo al confirmar sobre una base con datos espera decisión; en Windows, `confiar-pc.ps1` no rechaza un archivo con varios certificados.

**Hallazgos de auditoría:** hay hallazgos abiertos, entre ellos de gravedad alta, en `docs/aceptacion/AUDITORIA-*-2026-12-04.md`. Varios están en las iteraciones de arriba; no se dan por corregidos hasta integrarse. Además, IT-204 dejó anotados dos puntos: una bitácora de reposición (RP-1, en IT-224) y los valores reservados del reporte de excepciones con alcance de empresa.

**Condiciones abiertas de las actas** (detalle en `docs/aceptacion/`): equipo real sin probar (impresora, lector, cajón; D-08 sin fecha); trazabilidad de pruebas incompleta (avanzó con IT-190, IT-191, IT-195 e IT-220); medida de búsqueda de catálogo con el volumen pedido (CP-CAT-52) y demostración de facturación completa: estado **sin verificar** en esta revisión. No se dan por cerradas. La marca de copia (C7 del acta del POS) ya está en `main`; su cierre formal lo decide el coordinador.

**Datos que debe entregar el negocio antes de operar** (hoja de decisiones, CL-01 a CL-14): catálogo, precios y márgenes, motivos y formas de pago, tolerancia de caja, vigencia de cotización, política de devoluciones, existencia de apertura, proveedores y costos, límites de crédito y saldos, datos del comprobante, equipo y destino del respaldo. Ninguno va en este repositorio.

**Antes de abrir:** el [procedimiento de caída del servidor](procedimiento-caida-del-servidor.md) es borrador.
