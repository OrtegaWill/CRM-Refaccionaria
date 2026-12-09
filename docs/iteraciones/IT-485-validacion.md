# IT-485 — Validación

Tamaño de página que se pide al servidor = `FilasServicio.tamano()` (apagado: filas que caben, `floor((alto - 38) / 36)`; encendido: 50). Mecanismo único en `bibliotecas/ui/tabla/ajuste-filas.ts`; `ListaInv` (40 pantallas de inventarios) lo usa igual.

| Módulo | Ruta | Archivo | Ubicación del interruptor | Pide el tamaño al interruptor |
|---|---|---|---|---|
| CAT | /catalogo/conceptos | catalogo/conceptos.ts | herramientas | si |
| CAT | /catalogo/clasificaciones | clasificaciones.ts | herramientas | si |
| CAT | /catalogo/impuestos | impuestos.ts | barra propia | si |
| CAT | /catalogo/margenes | margenes.ts | barra propia | si |
| CAT | /catalogo/listas | listas.ts | barra propia | si |
| CAT | /catalogo/precios | precios.ts | barra propia | si |
| TER | /clientes/terceros | terceros/terceros.ts | herramientas | si |
| TER | /clientes/unidades | unidades.ts | herramientas | si |
| TER | /clientes/clasificaciones | clasificaciones-ter.ts | herramientas | si |
| CRM | /seguimiento/cotizaciones | crm/cotizaciones.ts | herramientas | si |
| CRM | /seguimiento/oportunidades | oportunidades.ts | herramientas | si |
| CRM | /seguimiento/tareas | tareas.ts | herramientas | si |
| CRM | /seguimiento/indicadores | indicadores.ts | barra propia sobre «Clientes sin compra» (única tabla paginada) | si (esa tabla; sin medir alto: estimación por la ventana) |
| TAL | /taller/ordenes | taller/ordenes.ts | barra propia | si |
| ADM | /administracion/catalogos | administracion/catalogos/catalogos.ts | herramientas | si |
| ADM | /administracion/series | series/series.ts | barra propia | si |
| ADM | /administracion/bitacora | bitacora/bitacora.ts | herramientas (formulario) | si |
| ADM | /administracion/parametros | parametros/parametros.ts | herramientas | si (la búsqueda con filtro sigue pidiendo 200: lista completa, excepción de IT-481) |
| ADM | /administracion/autorizaciones | autorizaciones/autorizaciones.ts | herramientas | si |

## No llevan interruptor (con motivo)
- `/seguimiento/etapas` (`crm/etapas.ts`): lista completa y corta de etapas, sin paginación; no hay tamaño de página que decidir.
- `automotriz/resultados-de-partes.ts`: componente que solo pinta filas que le pasa la pantalla padre (`busqueda-mostrador`, `AUT`), que pagina con su propia constante; ese archivo no está en la reserva. Queda para una ficha aparte.
- `/administracion/sucursales`: sin cambio (PR 316, IT-480).

## Comprobación
- Automatizada: `ajuste-filas.spec.ts` (cálculo, interruptor, axe, recarga solo al cambiar el tamaño); pantallas CAT (`impuestos.spec.ts`) y administración (`series.spec.ts`) piden `tamano=13` al medir y `tamano=50` al encender; `lista-inv-filas.spec.ts` sigue verde. ng test 3892/3892, lint, build, test:herramientas 1483/1483.
- Mutación (cálculo compartido): `ALTO_FUERA_DEL_CUERPO` 38 -> 0 mata 3 pruebas (servicio y pantalla).
- Por verificar en navegador (todo lo visual): interruptor a la derecha de la fila de controles en cada pantalla, sin franja vacía al apagarlo, recálculo al redimensionar, página con 50 filas al encenderlo.
