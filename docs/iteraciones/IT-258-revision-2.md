# IT-258 — Segunda revisión (DEC-170, inventario)

Commits revisados: 2bc4781b y 81ae0be7. Decisión C-03, opción A (DEC-213). Revisor en sesión distinta, solo lectura.

**Veredicto: PASA.**

- PASA exclusividad: los 7 archivos del cambio están en la reserva de la ficha.
- PASA carrera desactivar/negativo: `Almacenes.cs:167` bloquea la fila con `FOR UPDATE`; todo negativo nace solo en `Libro.cs:354`, después de `BloquearAsync`, que lee el almacén `activo = 1 ... FOR SHARE` (`Libro.cs:162`; `Saldo()` exige el bloqueo, `Libro.cs:119`). Con `READ COMMITTED` (`Compartido/Datos/ConexionOperacion.cs:109`), la cuenta de `Almacenes.cs:209` ve el negativo ya confirmado; el movimiento que espera, al soltarse, ya no encuentra el almacén activo.
- PASA aislamiento: empresa y sucursal de la sesión (`Almacenes.cs:209-212`), nombres por `IConceptos` con la empresa de la sesión; la prueba trae filas de otra empresa y otra sucursal que harían fallar el primer 200.
- PASA sin almacén sin salida: la única escritura de `activo` es `Almacenes.cs:196`; reactivar no tiene candado; un negativo se regulariza con una entrada (R-C03-3). Los inactivos previos se reactivan (LEEME).
- PASA datos sensibles: el error lleva concepto, código, nombre y pendiente; sin costos.
- PASA prueba: `AlmacenConNegativosPruebas` y `AlmacenesPruebas`, 2/2 en local (MySQL compartido, con `Timeout`).
- PASA rama: sin marcadores de conflicto contra `main`; va encadenada sobre IT-247.
- Observación (no bloquea): no hay prueba concurrente de la carrera; la conclusión es por lectura del código. Mutaciones no corridas (solo lectura); el reporte declara las 2 de la ficha muertas y la prueba las cubre.

Limpieza: sin procesos ni contenedores propios.
