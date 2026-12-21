# Auditoría de selección de fila en grids y tablas (IT-747, fase A)

Fecha: 2026-12-21. Alcance: `src/frontend/aplicacion`, `src/frontend/portal` y `src/frontend/bibliotecas`. Método: búsqueda de
`<ui-tabla>`, `<app-lista-inv>`, `<table>`, `role=grid|table|listbox` y listas `ul.lista`, y lectura de los componentes con
interacción de fila. Las rutas son relativas a `refaccionarias-platform/`.

## Causa raíz (componente compartido `ui-tabla`)
1. La fila activa era un **índice** (`activa = signal(-1)`): al cambiar `filas` (orden, filtro, página) apuntaba a otro registro,
   y si la lista se acortaba se recortaba por posición.
2. Con `seleccionable='ninguna'` (valor por defecto, el de la mayoría) el clic solo movía el índice y no se veía nada:
   `.fila.activa` se dibujaba únicamente con `.interior:focus-visible`, es decir, solo con el foco de teclado en la rejilla.
3. No existía `aria-current`; sin selección tampoco `aria-selected`: la fila activa era invisible para lector de pantalla.
4. El componente no tiene zebra; el único competidor visual era `:hover`, que ahora no la tapa.

## Clasificación

Clave: **A** usa `ui-tabla` (arreglado en esta fase, sin tocar la pantalla). **B** tabla propia con interacción de fila
(requiere fase B). **C** tabla propia solo de lectura o detalle (no hay selección de fila que persistir). **D** tabla propia con
campos editables por fila (la fila en edición no es una «selección»). **E** listas no tabulares. **F** emergentes.

### A1. `ui-tabla` directo (33 archivos): corregidos por la fase A
Con acción de fila (`(activar)`: Enter o doble clic): 25. Sin acción de fila: 7
(ahora la fila clicada queda marcada, sin más cambio de comportamiento): `pcs.ts`, `fuera-de-politica.ts`, `politicas-sucursal.ts`, `precios-sucursal.ts`, `precios.ts`, `indicadores.ts`, `segmento-terceros.ts`.

| Archivo | `<ui-tabla>` |
|---|---|
| `src/frontend/aplicacion/src/app/administracion/autorizaciones/autorizaciones.ts` | 1 |
| `src/frontend/aplicacion/src/app/administracion/bitacora/bitacora.ts` | 1 |
| `src/frontend/aplicacion/src/app/administracion/catalogos/catalogos.ts` | 1 |
| `src/frontend/aplicacion/src/app/administracion/parametros/parametros.ts` | 1 |
| `src/frontend/aplicacion/src/app/administracion/pcs/pcs.ts` | 1 |
| `src/frontend/aplicacion/src/app/administracion/roles/roles.ts` | 1 |
| `src/frontend/aplicacion/src/app/administracion/series/series.ts` | 1 |
| `src/frontend/aplicacion/src/app/administracion/sucursales/sucursales.ts` | 1 |
| `src/frontend/aplicacion/src/app/administracion/usuarios/usuarios.ts` | 1 |
| `src/frontend/aplicacion/src/app/automotriz/resultados-de-partes.ts` | 1 |
| `src/frontend/aplicacion/src/app/catalogo/clasificaciones.ts` | 1 |
| `src/frontend/aplicacion/src/app/catalogo/conceptos.ts` | 1 |
| `src/frontend/aplicacion/src/app/catalogo/fuera-de-politica.ts` | 1 |
| `src/frontend/aplicacion/src/app/catalogo/impuestos.ts` | 1 |
| `src/frontend/aplicacion/src/app/catalogo/listas.ts` | 1 |
| `src/frontend/aplicacion/src/app/catalogo/margenes.ts` | 1 |
| `src/frontend/aplicacion/src/app/catalogo/politicas-sucursal.ts` | 1 |
| `src/frontend/aplicacion/src/app/catalogo/precios-sucursal.ts` | 1 |
| `src/frontend/aplicacion/src/app/catalogo/precios.ts` | 1 |
| `src/frontend/aplicacion/src/app/crm/cotizaciones.ts` | 1 |
| `src/frontend/aplicacion/src/app/crm/etapas.ts` | 1 |
| `src/frontend/aplicacion/src/app/crm/indicadores.ts` | 3 |
| `src/frontend/aplicacion/src/app/crm/oportunidades.ts` | 1 |
| `src/frontend/aplicacion/src/app/crm/prospectos.ts` | 1 |
| `src/frontend/aplicacion/src/app/crm/segmento-terceros.ts` | 1 |
| `src/frontend/aplicacion/src/app/crm/segmentos.ts` | 1 |
| `src/frontend/aplicacion/src/app/crm/tareas.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/lista-inv.ts` | 1 |
| `src/frontend/aplicacion/src/app/muestra/muestra.ts` | 1 |
| `src/frontend/aplicacion/src/app/taller/ordenes.ts` | 1 |
| `src/frontend/aplicacion/src/app/terceros/clasificaciones-ter.ts` | 1 |
| `src/frontend/aplicacion/src/app/terceros/terceros.ts` | 1 |
| `src/frontend/aplicacion/src/app/terceros/unidades.ts` | 1 |

(`muestra` es la página de demostración del Design System.)

### A2. `app-lista-inv` (envoltorio de `ui-tabla` de inventarios): 46 pantallas, corregidas por la fase A
Componente: `src/frontend/aplicacion/src/app/inventarios/lista-inv.ts` (envuelve `<ui-tabla>`; no requiere cambio).

- `src/frontend/aplicacion/src/app/automotriz/aplicaciones.ts`
- `src/frontend/aplicacion/src/app/automotriz/referencias-cruzadas.ts`
- `src/frontend/aplicacion/src/app/automotriz/versiones.ts`
- `src/frontend/aplicacion/src/app/compras/compras.ts`
- `src/frontend/aplicacion/src/app/compras/costos-historial.ts`
- `src/frontend/aplicacion/src/app/compras/cotizaciones.ts`
- `src/frontend/aplicacion/src/app/compras/documentos-proveedor.ts`
- `src/frontend/aplicacion/src/app/compras/ordenes.ts`
- `src/frontend/aplicacion/src/app/compras/productos-proveedor.ts`
- `src/frontend/aplicacion/src/app/compras/requisiciones.ts`
- `src/frontend/aplicacion/src/app/compras/sugerencia.ts`
- `src/frontend/aplicacion/src/app/credito/abonos.ts`
- `src/frontend/aplicacion/src/app/credito/pago-proveedor.ts`
- `src/frontend/aplicacion/src/app/credito/por-cobrar.ts`
- `src/frontend/aplicacion/src/app/credito/por-pagar.ts`
- `src/frontend/aplicacion/src/app/credito/saldos-favor-proveedor.ts`
- `src/frontend/aplicacion/src/app/credito/saldos-favor.ts`
- `src/frontend/aplicacion/src/app/credito/saldos-iniciales.ts`
- `src/frontend/aplicacion/src/app/fiscal/cola-fiscal.ts`
- `src/frontend/aplicacion/src/app/fiscal/factura-global.ts`
- `src/frontend/aplicacion/src/app/fiscal/facturas.ts`
- `src/frontend/aplicacion/src/app/inventarios/ajustes.ts`
- `src/frontend/aplicacion/src/app/inventarios/almacenes.ts`
- `src/frontend/aplicacion/src/app/inventarios/cierre-red.ts`
- `src/frontend/aplicacion/src/app/inventarios/conteos.ts`
- `src/frontend/aplicacion/src/app/inventarios/existencias.ts`
- `src/frontend/aplicacion/src/app/inventarios/minimos.ts`
- `src/frontend/aplicacion/src/app/inventarios/negativos.ts`
- `src/frontend/aplicacion/src/app/inventarios/recepcion-red.ts`
- `src/frontend/aplicacion/src/app/inventarios/reservas.ts`
- `src/frontend/aplicacion/src/app/inventarios/resurtido.ts`
- `src/frontend/aplicacion/src/app/inventarios/sin-movimiento.ts`
- `src/frontend/aplicacion/src/app/inventarios/solicitud-red.ts`
- `src/frontend/aplicacion/src/app/inventarios/traspaso-red.ts`
- `src/frontend/aplicacion/src/app/inventarios/traspasos.ts`
- `src/frontend/aplicacion/src/app/inventarios/valuacion.ts`
- `src/frontend/aplicacion/src/app/terceros/consumos-por-unidad.ts`
- `src/frontend/aplicacion/src/app/ventas/anticipos.ts`
- `src/frontend/aplicacion/src/app/ventas/cajas.ts`
- `src/frontend/aplicacion/src/app/ventas/cotizaciones.ts`
- `src/frontend/aplicacion/src/app/ventas/devoluciones.ts`
- `src/frontend/aplicacion/src/app/ventas/documentos.ts`
- `src/frontend/aplicacion/src/app/ventas/en-espera.ts`
- `src/frontend/aplicacion/src/app/ventas/pendientes.ts`
- `src/frontend/aplicacion/src/app/ventas/reglas.ts`
- `src/frontend/aplicacion/src/app/ventas/turnos.ts`

### B. Tablas propias con interacción de fila (fase B: migrar a `ui-tabla` o reproducir la clave activa)
| Archivo | Qué falla |
|---|---|
| `src/frontend/aplicacion/src/app/reportes/tabla-reporte.ts` | `<table>` propia con `activa = signal(0)` por **índice** y `tabindex` itinerante; la fila activa solo existe con foco (`(focus)`), sin clic que la deje marcada y sin estilo persistente; al reordenar o paginar el índice apunta a otro registro. Doble clic abre. |
| `src/frontend/aplicacion/src/app/ventas/venta-mostrador.ts` (resultados de búsqueda) | `marcada = signal<number \| null>` por **índice** (`[class.marcada]`, `aria-current`); una búsqueda nueva o el reordenamiento mueve la marca de registro. Es una lista de resultados transitoria con flechas y Enter: revisar si debe guardar por `conceptoId`. |

### C. Tablas propias de solo lectura o detalle (22 archivos): sin selección de fila
Filas simples (`<tr>` sin atributos ni `click`); no hay nada que persistir. Si el negocio pide resaltar la fila bajo el cursor o
la fila origen de un enlace, se pide por separado.

| `src/frontend/aplicacion/src/app/administracion/bitacora/bitacora-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/automotriz/detalle-de-version.ts` | 1 |
| `src/frontend/aplicacion/src/app/automotriz/ficha-parte.ts` | 3 |
| `src/frontend/aplicacion/src/app/automotriz/tabla-de-resumen.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/cotizacion-comparacion.ts` | 2 |
| `src/frontend/aplicacion/src/app/compras/cotizacion-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/documento-proveedor-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/orden-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/orden-impresion.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/requisicion-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/credito/saldo-inicial-detalle.ts` | 4 |
| `src/frontend/aplicacion/src/app/credito/saldos-favor-proveedor-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/fiscal/seccion-certificados.ts` | 1 |
| `src/frontend/aplicacion/src/app/fiscal/seccion-claves.ts` | 1 |
| `src/frontend/aplicacion/src/app/fiscal/seccion-correspondencias.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/ajuste-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/existencia-red.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/solicitud-red-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/traspaso-red-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/terceros/ficha-duplicados.ts` | 1 |
| `src/frontend/aplicacion/src/app/terceros/ficha-historial.ts` | 1 |
| `src/frontend/aplicacion/src/app/ventas/devolucion-detalle.ts` | 1 |

### D. Tablas propias con campos por fila (líneas de formulario o captura, 41 archivos)
La fila contiene `<input>`, `<select>` o campos de captura; el foco lo lleva el control, no la fila. No se convierten a
selección persistente; la fase B solo decide si conviene un resaltado de la fila con foco dentro (`:focus-within`).

| `src/frontend/aplicacion/src/app/administracion/licencia/licencia.ts` | 1 |
| `src/frontend/aplicacion/src/app/automotriz/versiones.ts` | 1 |
| `src/frontend/aplicacion/src/app/automotriz/vinculos-y-numeros.ts` | 2 |
| `src/frontend/aplicacion/src/app/catalogo/cambio-masivo.ts` | 1 |
| `src/frontend/aplicacion/src/app/catalogo/importacion.ts` | 2 |
| `src/frontend/aplicacion/src/app/compras/compra-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/compra-formulario.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/correccion-formulario.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/cotizacion-formulario.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/devolucion-formulario.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/orden-formulario.ts` | 1 |
| `src/frontend/aplicacion/src/app/compras/requisicion-formulario.ts` | 1 |
| `src/frontend/aplicacion/src/app/credito/abono-formulario.ts` | 2 |
| `src/frontend/aplicacion/src/app/credito/estado-cuenta-proveedor.ts` | 4 |
| `src/frontend/aplicacion/src/app/credito/estado-cuenta.ts` | 4 |
| `src/frontend/aplicacion/src/app/credito/por-pagar-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/credito/reversa-abono.ts` | 1 |
| `src/frontend/aplicacion/src/app/credito/saldos-iniciales.ts` | 1 |
| `src/frontend/aplicacion/src/app/fiscal/factura-consolidada.ts` | 1 |
| `src/frontend/aplicacion/src/app/fiscal/facturar-dialogo.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/ajuste-formulario.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/apertura.ts` | 2 |
| `src/frontend/aplicacion/src/app/inventarios/cierre-red-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/conteo-detalle.ts` | 2 |
| `src/frontend/aplicacion/src/app/inventarios/kardex.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/recepcion-red-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/solicitud-red-formulario.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/traspaso-detalle.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/traspaso-formulario.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/traspaso-red-formulario.ts` | 2 |
| `src/frontend/aplicacion/src/app/inventarios/ubicaciones.ts` | 1 |
| `src/frontend/aplicacion/src/app/inventarios/verificacion.ts` | 2 |
| `src/frontend/aplicacion/src/app/terceros/importacion-terceros.ts` | 2 |
| `src/frontend/aplicacion/src/app/ventas/cotizaciones.ts` | 1 |
| `src/frontend/aplicacion/src/app/ventas/devolucion-panel.ts` | 1 |
| `src/frontend/aplicacion/src/app/ventas/documentos.ts` | 1 |
| `src/frontend/aplicacion/src/app/ventas/turno-dialogos.ts` | 1 |
| `src/frontend/bibliotecas/portal/pantallas/auditoria.ts` | 1 |
| `src/frontend/bibliotecas/portal/pantallas/emergencia.ts` | 2 |
| `src/frontend/bibliotecas/portal/pantallas/pcs-y-ordenes.ts` | 2 |
| `src/frontend/bibliotecas/portal/pantallas/politica-de-precios.ts` | 1 |

### E. Listas no tabulares con filas clicables
- Portal (`src/frontend/bibliotecas/portal/pantallas/`): `ul.lista` en `altas-urgentes.ts`, `empresas.ts`, `estado-de-sucursales.ts`, `mis-sesiones.ts`, `revisiones.ts`, `sucursales.ts`, `versiones.ts`. Cada elemento es una tarjeta con
  botones propios; no hay fila «seleccionada» definida. Fuera de la fase A; la fase B debe decidir si alguna es en realidad un grid
  maestro (por ejemplo `sucursales`, `empresas`).
- `src/frontend/aplicacion/src/app/taller/tablero.ts`, `src/frontend/aplicacion/src/app/avisos/bandeja-de-avisos.ts`: tablero de
  tarjetas y bandeja; no son tabla.

### F. Emergentes (no se tocan)
- `src/frontend/aplicacion/src/app/paleta/paleta-comandos.html` y `src/frontend/bibliotecas/ui/selector/selector.html`: `listbox` transitorio; el elemento
  activo es el resaltado de teclado y se descarta al cerrar, por diseño.

## Qué cambió en el componente (fase A)
`src/frontend/bibliotecas/ui/tabla/tabla.ts`, `tabla.html`, `tabla.css`, `tabla.spec.ts`:
- `claveActiva` (clave de `claveFila`) en lugar del índice; `activa` es el índice derivado. Sobrevive a reordenar, filtrar y
  paginar mientras el registro siga en `filas`; si desaparece se limpia, y no reaparece al volver. Durante `cargando` con la
  lista vacía se conserva la clave.
- El clic deja la fila activa aunque la tabla no sea seleccionable; el teclado continúa desde el registro activo.
- Estilo `.cuerpo .fila.activa` (y `:hover`): fondo `--primary-soft`, franja izquierda de 3 px y marco interior de 1 px en `--primary`
  (no depende solo del color), visible sin foco; después de `:hover` y de `.seleccionada` en la hoja. Texto `--text` sobre `--primary-soft` y marco `--primary` contra `--surface` (6.8:1 claro): superan AA y 3:1 de componente.
- `aria-current="true"` en la fila activa; `aria-selected` sigue ligado a la selección.

## Pendiente para fase B (propuesta, la ordena el coordinador)
Lote 1: B (`tabla-reporte`, `venta-mostrador`, pero esta última en IT con PR abierto: esperar). Lote 2: decisión de producto sobre
E del portal. C y D no requieren migración.
