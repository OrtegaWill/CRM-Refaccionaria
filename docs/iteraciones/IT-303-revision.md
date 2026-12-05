# IT-303 — Revisión acotada (2026-12-05)

**Veredicto: PASA** (por lectura de `a9a90ad4` y `3f8df259`). Sin compilar ni correr pruebas por mi parte (servidor cargado, candado ocupado): la integración AUT 61/61, unitarias y Arquitectura son del reporte del programador; falta la CI en verde antes de fusionar.

- **Exclusividad:** los 7 archivos son de AUT, sus pruebas y la ficha. Sin secretos ni datos reales.
- **H1 (BR-AUT-002):** `CargaDePaquete.cs` valida el motor con el tipo guardado. El rechazo de una fila que cambia el tipo (`CargaDePaquete.cs:211-214`) no contradice SPEC-AUT-001: el cambio de tipo no está entre lo que se aplica al activar (DEC-213), la spec parte de que una parte tiene un solo tipo (duda 9) y usa un código por fila ya previsto. Antes se ignoraba sin aviso.
- **H5 (BR-AUT-002):** `BusquedaDePartes.cs:201` y `:209-219` dan `aut.motor_requerido` por modelo, año y región, en búsqueda y partes por vehículo. La spec pide el aviso en ambas rutas; no cambia qué partes se listan ni la compatibilidad (BR-AUT-001).
- **H6:** `BusquedaDePartes.cs:411-414` y `FichaDeParte.cs:152` descartan inactivos; las alternativas de la ficha ya filtraban.
- **H10 (BR-AUT-003, BR-AUT-004):** `FichaDeParte.cs:96-97` agrega solo el original sin regla; la dirección de sustitución no cambia.
- **Pruebas:** una por hallazgo, con límite de tiempo.

## Observaciones (no bloquean)

1. `CargaDePaquete.cs:211`: las filas de parte se crean al cargar y descartar no las retira (pendiente del dueño en la spec). Si una versión descartada creó una parte con tipo equivocado, el paquete corregido se rechaza; solo carga declarando el tipo guardado. Antes cargaba, pero conservaba el tipo equivocado.
2. Conviene anotar en SPEC-AUT-001 §5.1 las dos precisiones (rechazo por cambio de tipo y alcance de `tipoParteIds`).
3. H4 y H8 siguen abiertos, fuera de la reserva.
