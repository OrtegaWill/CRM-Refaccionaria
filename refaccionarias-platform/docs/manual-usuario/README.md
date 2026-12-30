# Manual de usuario de la sucursal

Este manual explica, paso a paso, cómo se trabaja en la sucursal con el sistema: desde que usted entra al equipo y abre su turno hasta el corte de caja, las compras, el inventario y la administración. Cada capítulo describe lo que usted ve en pantalla, con el nombre exacto de cada botón y de cada mensaje.

## Cómo leer este manual

- **Capítulos por tarea.** Cada capítulo responde a una tarea del día («Abrir el turno», «Cobrar una venta», «Recibir una compra»). Siguen el orden en que ocurren en el mostrador: empiece por el primero si es su primer día.
- **Referencia por pantalla.** Al final de cada capítulo hay una referencia con todas las pantallas del módulo: cada botón u opción, qué hace, cuándo se usa, qué permiso necesita y qué pasa si falla. Consúltela cuando tenga una duda puntual.
- **Los nombres en negritas** son los de la pantalla, tal como usted los ve: **Cobrar**, **Abrir turno**, **Guardar**.
- **Los mensajes entre comillas** «así» son los que muestra el sistema, letra por letra.
- **Los permisos** se nombran como aparecen en **Administración > Roles**. Si una opción no le aparece, lo más probable es que su rol no tenga ese permiso: pida a quien administra la sucursal que lo revise.
- **Las imágenes** muestran la pantalla en tema claro, en una PC de mostrador.

## Capítulos por tarea, en el orden del día

Cada capítulo se enlaza aquí cuando se publica.

<!-- Los capítulos se agregan con su enlace al fusionarse su ficha; la carpeta prevista va entre paréntesis. -->

1. Primeros pasos y pantalla común: entrar, el encabezado, el menú, los avisos, bloquear y salir. <!-- IT-1151, carpeta primeros-pasos/ -->
2. Caja: abrir el turno, cobrar, registrar entradas y salidas de efectivo y hacer el corte. <!-- IT-1154, carpeta caja/ -->
3. Venta de mostrador, ventas en espera y documentos de venta. <!-- IT-1152, carpeta mostrador/ -->
4. Cotizaciones. <!-- IT-1153, carpeta cotizaciones/ -->
5. Anticipos. <!-- IT-1156, carpeta anticipos/ -->
6. Cancelaciones y devoluciones. <!-- IT-1155, carpeta devoluciones/ -->
7. Facturación. <!-- IT-1157, carpeta facturacion/ -->
8. Existencias: consulta, almacenes, mínimos y resurtido. <!-- IT-1158, carpeta existencias/ -->
9. Conteos físicos, ajustes, mermas y traspasos entre almacenes. <!-- IT-1159, carpeta conteos-y-ajustes/ -->
10. Compras, órdenes, recepciones y proveedores. <!-- IT-1160, carpeta compras/ -->
11. Catálogo de productos y precios. <!-- IT-1161, carpeta catalogo/ -->
12. Búsqueda de partes por vehículo y compatibilidad. <!-- IT-1162, carpeta busqueda-por-vehiculo/ -->
13. Clientes, proveedores y unidades. <!-- IT-1163, carpeta clientes/ -->
14. Crédito de clientes y cuentas por cobrar. <!-- IT-1164, carpeta credito-y-cobranza/ -->
15. Cuentas por pagar y pagos a proveedores. <!-- IT-1165, carpeta cuentas-por-pagar/ -->
16. Seguimiento comercial. <!-- IT-1166, carpeta seguimiento/ -->
17. Reportes y exportaciones. <!-- IT-1167, carpeta reportes/ -->
18. Administración: usuarios, roles, PCs, autorizaciones y bitácora. <!-- IT-1168, carpeta administracion/ -->
19. Configuración de la sucursal. <!-- IT-1169, carpeta configuracion/ -->
20. [Taller](taller/README.md): recibir la unidad, diagnosticar, presupuestar, ejecutar el trabajo, surtir refacciones, cerrar y entregar. <!-- IT-1327, carpeta taller/ -->
21. [Traspasos entre sucursales](traspasos-entre-sucursales/README.md): pedir mercancía a otra sucursal, enviarla e imprimir su hoja, recibirla, darle seguimiento hasta cerrarla y consultar qué tienen las demás sucursales. <!-- IT-1331, carpeta traspasos-entre-sucursales/ -->

## Referencia por pantalla

Cada capítulo trae su archivo `referencia.md` con una sección por pantalla. Se enlaza aquí junto con su capítulo.

- [Referencia de Taller](taller/referencia.md)
- [Referencia de traspasos entre sucursales](traspasos-entre-sucursales/referencia.md)

## Hoja de atajos de teclado

| Tecla    | Qué hace                                        |
| -------- | ----------------------------------------------- |
| `Ctrl K` | Abre **Comandos** para ir a cualquier pantalla. |

Los demás atajos de cada pantalla se agregan con su capítulo, tal como los muestra la pantalla.

## Después, al congelar pantallas

Estos capítulos se escriben cuando sus pantallas queden terminadas. No tienen enlace todavía:

- **Teléfonos y tabletas.** <!-- IT-854, IT-855 e IT-1118 -->

## Para quien escribe el manual

- [Guía de estilo](GUIA-DE-ESTILO.md): tono, palabras que no se usan, cómo nombrar botones, mensajes, permisos e imágenes.
- [Plantilla de capítulo](PLANTILLA-CAPITULO.md) y [plantilla de pantalla](PLANTILLA-PANTALLA.md).
- [Glosario](glosario.md): las palabras de mostrador que usa el manual.
- [Estado del rediseño por capítulo](estado-rediseno.md): ningún capítulo captura pantallas mientras su fila no diga «sí».
- Antes de entregar un capítulo, desde `refaccionarias-platform/src/frontend`: `node herramientas/manual/comprobar-manual.mjs ../../docs/manual-usuario`.
