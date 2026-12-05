# Hoja de decisiones — 2026-12-04, cierre

Cuatro casos que salieron de las auditorías y revisiones de la noche. Nada de esto se programa sin
decisión.

**Corrección:** el historial del tercero en Finanzas (FI-5, IT-254) se anunció como pendiente y no lo
es: DEC-209 (H5) ya decidió que la sección «Crédito» es de empresa, y está escrito en SPEC-FIN-001.
En su lugar entra CO-5 (IT-238).

## C-01. Cargar una versión de catálogo cambia datos antes de activarla (AU-2, media)

Al cargar, se crean o reactivan vínculos, números alternos y sinónimos, y cambian marca, modelo,
tipo de parte (incluido «depende del motor») y descripción. Descartar la versión solo revierte
aplicaciones y referencias cruzadas. Una descripción vacía en el paquete borra la que había.

- **A (recomendada):** esos cambios se aplican solo al activar; descartar no deja rastro. Un campo
  vacío del paquete no borra el valor.
- B: se aplican al cargar y descartar los revierte (hay que guardar los valores anteriores).
- C: se deja como está; se enmienda la especificación y la pantalla lo avisa.

Por qué A: nadie ve compatibilidades de un catálogo que no aprobó, y es lo que ya promete
SPEC-AUT-001 («lo cargado queda inactivo e ignorado»). Requiere ajustar DEC-123 punto 1.

## C-02. La mercancía dañada entra a inventario sin tope (RC-1, media)

Solo con el parámetro `com.danados_destino = noVendible`. En una compra de 10 se pueden recibir 1000
dañadas sin autorización, y repetirlo; entran a existencia y costo promedio.

- **A (recomendada):** en cada recepción, buenas más dañadas no pasan de lo pendiente, y las dañadas
  acumuladas de la línea no pasan de lo comprado. Pasarse exige la misma autorización que el exceso.
- B: tope estricto, sin posibilidad de autorizar.
- C: se deja como está.

Por qué A: cierra el error de captura sin impedir un caso real, que queda autorizado y en bitácora
(BR-CORE-004).

## C-03. Desactivar un almacén con un negativo pendiente (revisión de IT-247, baja)

Un almacén con existencia en cero puede tener un negativo sin regularizar. Se deja desactivar y luego
inventario no se puede apagar hasta reactivarlo y capturar una entrada sin sentido físico.

- **A (recomendada):** no se permite desactivar con negativos pendientes; el mensaje dice cuáles son.
- B: se permite desactivar y los negativos de almacenes inactivos no impiden apagar.
- C: se deja como está.

Por qué A: el negativo se resuelve cuando todavía se puede, y no se pierde de vista.

## C-04. El último costo por proveedor mira todas las sucursales (CO-5, baja; efecto desde V1)

El permiso de costo se revisa en la sucursal de la sesión, pero el dato puede venir de otra. El
historial de costos sí filtra por sucursal.

- **A (recomendada):** se filtra por la sucursal de la sesión, igual que el historial.
- B: es dato de la empresa y se deja escrito.

Por qué A: no muestra costos de una sucursal donde la persona no tiene el permiso. Si compras es
central, conviene B.
