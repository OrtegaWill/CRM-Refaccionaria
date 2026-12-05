# IT-260 — segunda revisión (DEC-170, permisos)

- **Fecha:** 2026-12-04. **Revisor:** segunda revisión, sesión distinta de la del programador. Solo lectura, sin correr pruebas (modo acotado).
- **Alcance:** commits 36947b08, e790afe9 y 2a2be0c0 sobre `iter/IT-260-c2b-lectura-apagado`.

## Veredicto: PASA

## Comprobaciones
1. **Exclusividad: PASA.** 12 archivos: los 5 `Rutas*.cs` de la fila C2-b, las 3 pruebas nuevas, 3 `LEEME.md` y la ficha. Todos en la reserva.
2. **Lista marcada = lista aprobada: PASA.** Las 17 marcas coinciden ruta a ruta con las «Sí» de `docs/borradores/rutas-lectura-modulo-apagado.md` (POS 5, FIN 7, CRM 5). Quedan sin marca `/cajas` (P5), `/pendientes-cobro`, `/turnos/actual`, `/pendientes`, `/responsables`, `/indicadores` y `/fin/saldos-iniciales*` (P1). Ninguna marca está en una ruta que no sea `GET`.
3. **Ningún GET marcado escribe: PASA.** Revisados `Cobros.cs:310` (pago), `Turnos.cs:114-140`, `Movimientos.cs:155-170`, `Finanzas.Aplicacion/Consultas.cs` (sin `EjecutarAsync`, `INSERT`, `UPDATE`, `DELETE`, bitácora ni eventos), `Lineas.cs:24-35` (solo lee; las escrituras están en `GuardarAsync`, no marcada), `Interacciones.cs:164-230`, `Tareas.cs:150-275` y `Seguimiento.cs:30-122` (solo lecturas). La única escritura es la bitácora de reimpresión con `copia=true` (`Comprobantes.cs:140`, H2 y P3), sin cambios en ese archivo.
4. **Permisos del manejador siguen: PASA.** Las marcas solo se agregan a la cadena `ConSesion()`/`ConPermiso(...)`. Los permisos internos (`permisos.TieneAsync` en FIN, `ExigirAlgunoAsync` en CRM, `VeTodosAsync`/`PuedeVerAsync` en turnos y el propietario del pago) no cambian. Las pruebas nuevas comprueban 403 `core.permiso.denegado` sin permiso (Caja `:92`, Finanzas `:82`, Crm `:74`), 404 en lo ajeno (`:116`, `:104`, `:96`) y la bitácora H2 (0 sin copia, 1 con copia; Caja `:121-128`). Todas tienen `Timeout`.

## Notas de conducta vigente (no bloquean)
- **Turnos solo con sesión:** conforme con SPEC-POS-001 §5.1 (`:76`, duda T5). El cajero ve solo lo suyo y lo ajeno responde 404. Sin permiso, la lista vacía no filtra nada. Aceptable.
- **FIN acotado por empresa:** conforme con SPEC-FIN-001 `:56` y R12 (crédito y saldos de la empresa, BR-FIN-001). Empresa y sucursal salen siempre de la sesión (BR-CORE-002 se cumple). Con una sucursal, BR-CORE-001 se cumple en la práctica. Aviso para V1: las listas de documentos por cobrar y abonos no filtran por la sucursal que los originó. Que eso sea lo deseado lo debe confirmar la spec al escribir la sincronización de FIN (T-SI-5). No es materia de IT-260.
- **CRM, interacciones por empresa:** lo dice expresamente SPEC-CRM-001 `:308`. Las tareas van por empresa y sucursal (`Tareas.cs` `empresa_id = @e AND sucursal_id = @s`). Conforme.

## Sin verificar en esta pasada
No se corrieron pruebas: se confía en la corrida filtrada del programador (66/66) y en la CI. No hay secretos ni datos reales en el diff.

Limpieza: sin procesos ni contenedores propios.
